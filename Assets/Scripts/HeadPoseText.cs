using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Renders a TextMesh with the HeadPose/Unlit shader. The built-in font
/// material is not written for URP stereo rendering or depth testing, so this
/// swaps in a material that is, and keeps it pointed at the font atlas.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(TextMesh))]
public class HeadPoseText : MonoBehaviour
{
    public Color colour = Color.white;
    [Tooltip("Draw over all scene geometry (used by the head-locked panel).")]
    public bool drawOnTop;

    private Material material;

    private void OnEnable()
    {
        Font.textureRebuilt += OnFontTextureRebuilt;
        Apply();
    }

    private void OnDisable()
    {
        Font.textureRebuilt -= OnFontTextureRebuilt;
    }

    private void OnDestroy()
    {
        if (material == null) return;
        if (Application.isPlaying) Destroy(material);
        else DestroyImmediate(material);
    }

    /// <summary>Call after changing the font, colour or drawOnTop.</summary>
    public void Apply()
    {
        TextMesh text = GetComponent<TextMesh>();
        if (text.font == null) text.font = LoadFont();

        if (material == null) material = CreateMaterial(colour, drawOnTop, 4001);
        if (material == null) return;
        material.SetColor("_Color", colour);
        // Re-applied on every call: OnEnable runs during AddComponent, before
        // callers get a chance to set drawOnTop. 4001 draws after the HUD
        // background (4000); -1 restores the shader's Transparent queue.
        material.SetFloat("_ZTest", (float)(drawOnTop ? CompareFunction.Always : CompareFunction.LessEqual));
        material.renderQueue = drawOnTop ? 4001 : -1;
        material.mainTexture = text.font.material.mainTexture;

        // Colour comes from the material, so vertex colour stays neutral.
        text.color = Color.white;
        GetComponent<MeshRenderer>().sharedMaterial = material;
    }

    private void OnFontTextureRebuilt(Font font)
    {
        if (material != null && GetComponent<TextMesh>().font == font)
            material.mainTexture = font.material.mainTexture;
    }

    /// <summary>
    /// Creates a HeadPose/Unlit material. overlayQueue is only used when onTop
    /// is set, to order the panel background before its text.
    /// </summary>
    public static Material CreateMaterial(Color colour, bool onTop, int overlayQueue)
    {
        Shader shader = Resources.Load<Shader>("HeadPoseUnlit");
        if (shader == null)
        {
            Debug.LogError("[HeadPose] Missing shader Assets/Resources/HeadPoseUnlit.shader.");
            return null;
        }

        Material result = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        result.SetColor("_Color", colour);
        if (onTop)
        {
            result.SetFloat("_ZTest", (float)CompareFunction.Always);
            result.renderQueue = overlayQueue;
        }
        return result;
    }

    public static Font LoadFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return font != null ? font : Font.CreateDynamicFontFromOSFont("Arial", 64);
    }
}
