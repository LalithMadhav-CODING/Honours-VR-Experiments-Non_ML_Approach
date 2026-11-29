using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

/// <summary>
/// Takes the small image used by the rendered contrast method: a hidden,
/// non-XR camera renders the scene from the head pose into a square float
/// texture, which is read back to the CPU asynchronously (a few frames
/// later). One image in flight at a time; the pose it was taken from is kept
/// with it so targets are projected with the right head pose.
///
/// While the image is rendered, debug and instruction visuals are hidden
/// (everything under the head camera, every LineRenderer, anything marked
/// <see cref="ExcludeFromSaliency"/>) and the debug view's tint
/// (MaterialPropertyBlocks on targets) is lifted, then everything is put back.
/// </summary>
public sealed class RenderedContrastCamera : IDisposable
{
    public int Resolution { get; private set; }
    public float FieldOfView { get; private set; }

    /// <summary>Latest image, row-major, bottom row first, linear HDR colour.</summary>
    public Color[] Pixels { get; private set; }
    public bool HasImage { get; private set; }
    public bool Pending { get; private set; }
    public Vector3 ImagePosition { get; private set; }
    public Quaternion ImageRotation { get; private set; } = Quaternion.identity;
    public double ImageTime { get; private set; }
    /// <summary>Number of images received so far.</summary>
    public int ImageCount { get; private set; }

    /// <summary>A graphics device that can render and read back (not -nographics).</summary>
    public static bool Supported =>
        SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && SystemInfo.supportsAsyncGPUReadback;

    private GameObject cameraObject;
    private Camera camera;
    private RenderTexture texture;
    private AsyncGPUReadbackRequest request;
    private Vector3 pendingPosition;
    private Quaternion pendingRotation;
    private double pendingTime;
    private bool disposed;

    private readonly List<Renderer> hidden = new List<Renderer>();
    private readonly List<Renderer> unblocked = new List<Renderer>();
    private readonly List<MaterialPropertyBlock> savedBlocks = new List<MaterialPropertyBlock>();
    private readonly List<MaterialPropertyBlock> blockPool = new List<MaterialPropertyBlock>();

    /// <summary>
    /// Renders an image from (position, rotation) and starts reading it back.
    /// With waitForReadback the image is available when this returns (tests).
    /// Returns false if an image is still in flight or rendering is unsupported.
    /// </summary>
    public bool Capture(Camera source, Vector3 position, Quaternion rotation, double time,
        int resolution, float fieldOfView, bool waitForReadback)
    {
        if (disposed || !Supported) return false;
        Poll();
        if (Pending) return false;

        Ensure(Mathf.Clamp(resolution, 16, 512));
        FieldOfView = Mathf.Clamp(fieldOfView, 10f, 170f);

        camera.transform.SetPositionAndRotation(position, rotation);
        camera.fieldOfView = FieldOfView;
        camera.aspect = 1f;
        if (source != null)
        {
            camera.clearFlags = source.clearFlags;
            camera.backgroundColor = source.backgroundColor;
            camera.cullingMask = source.cullingMask;
            camera.nearClipPlane = source.nearClipPlane;
            camera.farClipPlane = source.farClipPlane;
        }

        HideOverlays(source != null ? source.transform : null);
        try
        {
            var standard = new RenderPipeline.StandardRequest { destination = texture };
            if (GraphicsSettings.currentRenderPipeline != null && RenderPipeline.SupportsRenderRequest(camera, standard))
                RenderPipeline.SubmitRenderRequest(camera, standard);
            else
                camera.Render();
        }
        finally
        {
            RestoreOverlays();
        }

        pendingPosition = position;
        pendingRotation = rotation;
        pendingTime = time;
        request = AsyncGPUReadback.Request(texture);
        Pending = true;
        if (waitForReadback) request.WaitForCompletion();
        Poll();
        return true;
    }

    /// <summary>Collects a finished readback. Returns true when a new image arrived.</summary>
    public bool Poll()
    {
        if (!Pending) return false;
        request.Update();
        if (!request.done) return false;
        Pending = false;
        if (request.hasError) return false;

        var data = request.GetData<Color>();
        if (data.Length < Resolution * Resolution) return false;
        if (Pixels == null || Pixels.Length != Resolution * Resolution) Pixels = new Color[Resolution * Resolution];
        Unity.Collections.NativeArray<Color>.Copy(data, Pixels, Pixels.Length);
        ImagePosition = pendingPosition;
        ImageRotation = pendingRotation;
        ImageTime = pendingTime;
        HasImage = true;
        ImageCount++;
        return true;
    }

    private void Ensure(int resolution)
    {
        if (cameraObject == null)
        {
            cameraObject = new GameObject("Saliency Contrast Camera") { hideFlags = HideFlags.HideAndDontSave };
            camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false; // rendered on request only
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.allowHDR = true;
            camera.allowMSAA = false;
            camera.useOcclusionCulling = false;
        }
        if (texture == null || Resolution != resolution)
        {
            ReleaseTexture();
            Resolution = resolution;
            var desc = new RenderTextureDescriptor(resolution, resolution)
            {
                graphicsFormat = GraphicsFormat.R32G32B32A32_SFloat,
                depthStencilFormat = GraphicsFormat.D24_UNorm_S8_UInt,
                msaaSamples = 1,
                sRGB = false,
                useMipMap = false,
            };
            texture = new RenderTexture(desc) { name = "Saliency Contrast Image", hideFlags = HideFlags.HideAndDontSave };
            texture.Create();
            HasImage = false;
        }
        camera.targetTexture = texture;
    }

    private void HideOverlays(Transform head)
    {
        hidden.Clear();
        unblocked.Clear();
        savedBlocks.Clear();

        if (head != null)
            foreach (Renderer r in head.GetComponentsInChildren<Renderer>()) Hide(r);
        foreach (LineRenderer r in UnityEngine.Object.FindObjectsByType<LineRenderer>(FindObjectsInactive.Exclude)) Hide(r);
        foreach (ExcludeFromSaliency e in ExcludeFromSaliency.All)
            if (e != null)
                foreach (Renderer r in e.GetComponentsInChildren<Renderer>()) Hide(r);

        // The debug view tints targets with property blocks: render their own materials.
        int used = 0;
        foreach (AttentionTarget t in AttentionTarget.All)
        {
            if (t == null) continue;
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.HasPropertyBlock()) continue;
                if (used == blockPool.Count) blockPool.Add(new MaterialPropertyBlock());
                MaterialPropertyBlock b = blockPool[used++];
                b.Clear();
                r.GetPropertyBlock(b);
                r.SetPropertyBlock(null);
                unblocked.Add(r);
                savedBlocks.Add(b);
            }
        }
    }

    private void Hide(Renderer r)
    {
        if (r == null || !r.enabled) return;
        r.enabled = false;
        hidden.Add(r);
    }

    private void RestoreOverlays()
    {
        foreach (Renderer r in hidden)
            if (r != null) r.enabled = true;
        for (int i = 0; i < unblocked.Count; i++)
            if (unblocked[i] != null) unblocked[i].SetPropertyBlock(savedBlocks[i]);
        hidden.Clear();
        unblocked.Clear();
        savedBlocks.Clear();
    }

    private void ReleaseTexture()
    {
        if (texture == null) return;
        if (camera != null) camera.targetTexture = null;
        texture.Release();
        DestroyObject(texture);
        texture = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (Pending) request.WaitForCompletion();
        Pending = false;
        ReleaseTexture();
        if (cameraObject != null) DestroyObject(cameraObject);
        cameraObject = null;
        camera = null;
    }

    private static void DestroyObject(UnityEngine.Object o)
    {
        if (Application.isPlaying) UnityEngine.Object.Destroy(o);
        else UnityEngine.Object.DestroyImmediate(o);
    }
}
