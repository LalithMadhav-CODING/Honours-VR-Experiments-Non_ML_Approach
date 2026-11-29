using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>How S_contrast is measured. Chosen before a run (Inspector); see <see cref="SaliencySignal"/>.</summary>
public enum ContrastMethod
{
    /// <summary>Material colour of the target vs. the surface behind it (ray cast). Ignores lighting.</summary>
    Material = 0,
    /// <summary>Pixels of a small image rendered from the head: target disc vs. a ring around it. Includes lighting.</summary>
    Rendered = 1,
}

/// <summary>
/// Milestone 3: the object-level visual saliency S_i of every
/// <see cref="AttentionTarget"/>, from four factors, each in [0, 1]:
///
///  size        S_size = 1 − exp(−angular diameter / sizeReference)
///  contrast    S_contrast = max(Michelson luminance contrast, ΔE/100) against the
///              background, measured by <see cref="contrastMethod"/>
///  motion      S_motion = max(1 − exp(−(sideways + approachWeight·approach) / motionReference), onset)
///              from the object's own world velocity; onset = exp(−t/onsetDecay) after the
///              object starts moving, appears or jumps
///  importance  S_importance from the importance table (by category), else the target's value;
///              game code can change it with AttentionTarget.SetImportance
///
///  S_i = (w_size·S_size + w_contrast·S_contrast + w_motion·S_motion + w_importance·S_importance) / Σw
///
/// Every visible target is scored, not only those in the head cone: a target
/// is visible when it overlaps the visible region (half-angles around head
/// forward), is in range and is not hidden. Hidden or out-of-view targets
/// score 0 on every factor.
///
/// Logged columns: est_S_top, est_S_contrast_method, then per target est_S_,
/// est_S_visible_, est_S_size_, est_S_contrast_, est_S_motion_,
/// est_S_importance_. At recording start the event saliency_config:… records
/// the method, weights and scales.
/// </summary>
[DefaultExecutionOrder(9100)] // after HeadSignal (9000), before the debug view (9500) and SessionLogger (10000)
[DisallowMultipleComponent]
public class SaliencySignal : MonoBehaviour, ISessionLogColumns
{
    [Header("Contrast method (choose before running)")]
    [Tooltip("Material: object material colour vs. the surface behind it; ignores lighting, exact and repeatable.\n" +
             "Rendered: pixels of a small image rendered from the head; includes lighting and shading. " +
             "Needs a GPU (falls back to Material under -nographics).")]
    public ContrastMethod contrastMethod = ContrastMethod.Material;

    [Header("Weights (normalised to sum to 1)")]
    [Min(0f)] public float sizeWeight = 0.2f;
    [Min(0f)] public float contrastWeight = 0.3f;
    [Min(0f)] public float motionWeight = 0.3f;
    [Min(0f)] public float importanceWeight = 0.2f;

    [Header("Visible region")]
    [Tooltip("Half-angle left/right of head forward (deg). Quest 2 ≈ 97° wide.")]
    [Range(10f, 90f)] public float horizontalHalfAngle = 50f;
    [Tooltip("Half-angle up/down of head forward (deg). Quest 2 ≈ 93° high.")]
    [Range(10f, 90f)] public float verticalHalfAngle = 47f;
    [Tooltip("Targets further than this (metres, to their surface) are not scored. 0 = no limit.")]
    public float maxDistance = 10f;
    public bool checkOcclusion = true;
    public LayerMask occlusionMask = ~0;

    [Header("1. Size")]
    [Tooltip("Angular diameter (deg) that gives S_size = 0.63.")]
    [Min(0.1f)] public float sizeReference = 10f;

    [Header("2. Contrast")]
    [Tooltip("Background when nothing is behind the target and there is no camera (linear-space colour is derived from it).")]
    public Color fallbackBackground = new Color(0.85f, 0.89f, 0.91f);
    [Tooltip("Rendered: image size in pixels (square).")]
    [Range(32, 256)] public int renderResolution = 128;
    [Tooltip("Rendered: field of view of the image (deg). Should cover the visible region.")]
    [Range(60f, 140f)] public float renderFieldOfView = 110f;
    [Tooltip("Rendered: take a new image every N frames (3 at 72 Hz = 24 images/s).")]
    [Range(1, 30)] public int renderEveryNFrames = 3;
    [Tooltip("Rendered: images are ignored (Material values used) until this many have arrived AND Warmup Seconds " +
             "have passed. In the editor, shaders not yet in the cache are drawn in placeholder colours for the first frames.")]
    [Min(0)] public int warmupImages = 4;
    [Min(0f)] public float warmupSeconds = 0.5f;
    [Tooltip("Rendered: wait for each image in the same frame (tests only; stalls the GPU).")]
    public bool waitForReadback = false;

    [Header("3. Motion")]
    [Tooltip("Motion strength (deg/s) that gives S_motion = 0.63.")]
    [Min(0.1f)] public float motionReference = 15f;
    [Tooltip("Approaching the viewer counts this many times more than crossing the view.")]
    [Min(0f)] public float approachWeight = 2f;
    [Tooltip("Time constant (s) of the velocity smoothing.")]
    [Min(0f)] public float velocitySmoothing = 0.1f;
    [Tooltip("Motion strength (deg/s) above which a target counts as moving.")]
    [Min(0f)] public float onsetSpeed = 5f;
    [Tooltip("A start of movement is an onset only after this long (s) below Onset Speed.")]
    [Min(0f)] public float onsetQuietTime = 0.5f;
    [Tooltip("Decay time constant (s) of the onset boost.")]
    [Min(0.01f)] public float onsetDecay = 0.7f;
    [Tooltip("Faster than this (m/s) is a jump (teleport): no velocity spike, counted as an appearance.")]
    [Min(0.1f)] public float teleportSpeed = 20f;
    [Tooltip("Also give an onset when a target enters the visible region because the head turned. Off: only the object's own changes.")]
    public bool onsetOnEnterView = false;

    [Header("4. Importance")]
    [Tooltip("Importance per category. Targets whose category is not listed use their own Importance.")]
    public TargetImportanceTable importanceTable;

    [Header("Input")]
    [Tooltip("Head transform. Empty: the MainCamera.")]
    public Transform head;

    /// <summary>Per-target result, updated every frame.</summary>
    public sealed class TargetState
    {
        public AttentionTarget Target;
        public string Id;
        public string ColumnId;

        public bool InView;
        public bool InRange;
        public bool Occluded;
        /// <summary>In view, in range and not hidden; all scores are 0 otherwise.</summary>
        public bool Visible;
        public float Distance;

        public float AngularDiameter;
        public float Size;

        public float LuminanceContrast;
        public float ColourContrast;
        public float Contrast;
        /// <summary>True when Contrast came from the rendered image this frame.</summary>
        public bool ContrastFromImage;

        public Vector3 Velocity;
        public float SidewaysSpeed;
        public float ApproachSpeed;
        public float OnsetBoost;
        public float Motion;

        public float Importance;
        public float S;

        // tracking
        internal bool HavePrevious;
        internal Vector3 PreviousPosition;
        internal bool Moving;
        internal double QuietSince = double.NaN;
        internal double LastOnset = double.NaN;
        internal bool WasInView;
        internal bool Seen;
        internal bool ImageValid;
        internal float ImageLuminance, ImageColour, ImageContrast;
        internal Vector3 SnapshotCentre;
        internal float SnapshotRadius;
    }

    public static SaliencySignal Instance { get; private set; }

    public IReadOnlyList<TargetState> States => states;
    /// <summary>Visible target with the highest S, or null.</summary>
    public TargetState MostSalient { get; private set; }
    /// <summary>The method actually used: Rendered falls back to Material when the GPU cannot render.</summary>
    public ContrastMethod ActiveContrastMethod { get; private set; }
    /// <summary>Rendered method is selected but no image has arrived yet (Material values are used meanwhile).</summary>
    public bool WaitingForImage { get; private set; }
    public RenderedContrastCamera ContrastCamera => contrastCamera;

    private readonly List<TargetState> states = new List<TargetState>();
    private readonly Dictionary<AttentionTarget, TargetState> byTarget = new Dictionary<AttentionTarget, TargetState>();
    private readonly List<TargetState> loggedStates = new List<TargetState>();
    private readonly List<string> loggedColumns = new List<string>();
    private readonly HashSet<string> usedIds = new HashSet<string>();
    private readonly List<Renderer> rendererBuffer = new List<Renderer>();
    private readonly RaycastHit[] hits = new RaycastHit[32];

    private RenderedContrastCamera contrastCamera;
    private bool havePreviousTime;
    private double previousTime;
    private int evaluations;
    private int lastCaptureEvaluation = -1000000; // not int.MinValue: evaluations − it would overflow
    private int processedImages;
    private bool haveUsableImage;
    private double renderStartTime = double.NaN;
    private ContrastMethod? announcedMethod;
    private bool warnedUnsupported;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------------- lifecycle ----------------

    private void OnEnable()
    {
        if (Instance == null) Instance = this;
        SessionLogger.RegisterColumns(this);
    }

    private void OnDisable()
    {
        SessionLogger.UnregisterColumns(this);
        if (Instance == this) Instance = null;
        contrastCamera?.Dispose();
        contrastCamera = null;
        processedImages = 0;
        haveUsableImage = false;
        renderStartTime = double.NaN;
    }

    private void LateUpdate()
    {
        if (head == null)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            head = cam.transform;
        }
        Evaluate(head.position, head.rotation, Time.unscaledTimeAsDouble);
    }

    /// <summary>Forget velocities and onsets (e.g. after a scene reset).</summary>
    public void ResetTracking()
    {
        havePreviousTime = false;
        foreach (TargetState s in states)
        {
            s.HavePrevious = false;
            s.Velocity = Vector3.zero;
            s.Moving = false;
            s.QuietSince = double.NaN;
            s.LastOnset = double.NaN;
            s.Seen = false;
            s.ImageValid = false;
        }
    }

    // ---------------- core ----------------

    /// <summary>
    /// Scores every target for a head pose at time t (seconds). Called from
    /// LateUpdate; public so tests and offline tools can drive it directly.
    /// </summary>
    public void Evaluate(Vector3 headPosition, Quaternion headRotation, double t)
    {
        float dt = havePreviousTime && t > previousTime ? (float)(t - previousTime) : 0f;
        previousTime = t;
        havePreviousTime = true;
        evaluations++;

        UpdateContrastMethod();
        SyncTargets();

        Quaternion inverse = Quaternion.Inverse(headRotation);
        Vector3 up = headRotation * Vector3.up;
        Vector3 right = headRotation * Vector3.right;
        Color background = CameraBackground();

        bool useImage = ActiveContrastMethod == ContrastMethod.Rendered;
        if (useImage) CollectImage();
        WaitingForImage = useImage && !haveUsableImage;

        TargetState best = null;
        foreach (TargetState s in states)
        {
            AttentionTarget target = s.Target;
            Vector3 centre = target.AimPoint;
            float radius = target.Radius;
            float centreDistance = Vector3.Distance(headPosition, centre);
            float rho = HeadSignalMath.AngularRadius(radius, centreDistance);

            UpdateMotion(s, headPosition, centre, dt, t);

            s.Distance = Mathf.Max(0f, centreDistance - radius);
            s.InRange = maxDistance <= 0f || s.Distance <= maxDistance;
            s.InView = SaliencyMath.InView(inverse * (centre - headPosition), rho, horizontalHalfAngle, verticalHalfAngle);
            s.Occluded = s.InView && s.InRange && checkOcclusion &&
                         AttentionVisibility.IsOccluded(target, headPosition, centre, radius, up, right, occlusionMask);
            s.Visible = s.InView && s.InRange && !s.Occluded;

            if (onsetOnEnterView && s.InView && !s.WasInView && s.Seen) MarkOnset(s, t, "enter_view");
            s.WasInView = s.InView;
            s.Seen = true;

            s.AngularDiameter = 2f * rho;
            s.Importance = ImportanceOf(target);
            if (!s.Visible)
            {
                s.Size = s.Contrast = s.LuminanceContrast = s.ColourContrast = s.Motion = 0f;
                s.ContrastFromImage = false;
                s.S = 0f;
                continue;
            }

            s.Size = SaliencyMath.SizeScore(s.AngularDiameter, sizeReference);

            if (useImage && s.ImageValid)
            {
                s.LuminanceContrast = s.ImageLuminance;
                s.ColourContrast = s.ImageColour;
                s.Contrast = s.ImageContrast;
                s.ContrastFromImage = true;
            }
            else
            {
                Color obj = MaterialColour(target);
                Color bg = BackgroundBehind(target, headPosition, centre, background);
                s.Contrast = SaliencyMath.ContrastScore(obj, bg, out s.LuminanceContrast, out s.ColourContrast);
                s.ContrastFromImage = false;
            }

            float strength = SaliencyMath.MotionStrength(s.SidewaysSpeed, s.ApproachSpeed, approachWeight);
            s.Motion = SaliencyMath.MotionScore(strength, motionReference, s.OnsetBoost);

            s.S = SaliencyMath.Combine(s.Size, s.Contrast, s.Motion, s.Importance,
                sizeWeight, contrastWeight, motionWeight, importanceWeight);

            if (best == null || s.S > best.S) best = s;
        }
        MostSalient = best;

        if (useImage && evaluations - lastCaptureEvaluation >= renderEveryNFrames)
            RequestImage(headPosition, headRotation, t);
    }

    // ---------------- 3. motion ----------------

    private void UpdateMotion(TargetState s, Vector3 headPosition, Vector3 centre, float dt, double t)
    {
        if (!s.HavePrevious)
        {
            s.HavePrevious = true;
            s.PreviousPosition = centre;
            s.Velocity = Vector3.zero;
            // A target that appears after the first frame (spawned / enabled) is an onset.
            if (evaluations > 1) MarkOnset(s, t, "appear");
        }
        else if (dt > 0f)
        {
            Vector3 instant = (centre - s.PreviousPosition) / dt;
            s.PreviousPosition = centre;
            if (instant.magnitude > teleportSpeed)
            {
                s.Velocity = Vector3.zero;
                MarkOnset(s, t, "appear");
            }
            else
            {
                s.Velocity = Vector3.Lerp(s.Velocity, instant, HeadSignalMath.EmaAlpha(dt, velocitySmoothing));
            }
        }

        SaliencyMath.MotionComponents(s.Velocity, headPosition, centre, out s.SidewaysSpeed, out s.ApproachSpeed);
        float strength = SaliencyMath.MotionStrength(s.SidewaysSpeed, s.ApproachSpeed, approachWeight);

        if (strength < onsetSpeed)
        {
            if (s.Moving || double.IsNaN(s.QuietSince)) s.QuietSince = t;
            s.Moving = false;
        }
        else if (!s.Moving)
        {
            s.Moving = true;
            bool wasQuietLongEnough = !double.IsNaN(s.QuietSince) && t - s.QuietSince >= onsetQuietTime;
            if (wasQuietLongEnough) MarkOnset(s, t, "motion_onset");
            s.QuietSince = double.NaN;
        }

        s.OnsetBoost = double.IsNaN(s.LastOnset) ? 0f : SaliencyMath.Onset((float)(t - s.LastOnset), onsetDecay);
    }

    private static void MarkOnset(TargetState s, double t, string kind)
    {
        s.LastOnset = t;
        SessionLogger.LogEvent(kind + ":" + s.Id);
    }

    // ---------------- 4. importance ----------------

    /// <summary>Game code override, else the table entry for the category, else the target's own value.</summary>
    public float ImportanceOf(AttentionTarget target)
    {
        if (target == null) return 0f;
        if (target.HasImportanceOverride) return target.ImportanceOverride;
        if (importanceTable != null && importanceTable.TryGet(target.category, out float v)) return v;
        return Mathf.Clamp01(target.importance);
    }

    // ---------------- 2. contrast: material ----------------

    /// <summary>
    /// Mean linear colour of the target's own renderers: base colour plus
    /// emission (when enabled). Reads the shared material, so the debug
    /// view's tint does not count. Textures are not sampled.
    /// </summary>
    public Color MaterialColour(AttentionTarget target)
    {
        rendererBuffer.Clear();
        target.GetComponentsInChildren(false, rendererBuffer);
        Color sum = Color.black;
        int n = 0;
        foreach (Renderer r in rendererBuffer)
        {
            if (r == null || !r.enabled || r is LineRenderer || r is ParticleSystemRenderer || r.GetComponent<TextMesh>() != null) continue;
            sum += SurfaceColour(r.sharedMaterial);
            n++;
        }
        if (n == 0) return Color.grey.linear;
        Color c = sum / n;
        c.a = 1f;
        return c;
    }

    /// <summary>Linear base colour + emission of a material (white if it has no colour).</summary>
    public static Color SurfaceColour(Material m)
    {
        if (m == null) return Color.white.linear;
        Color c = m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId)
            : m.HasProperty(ColorId) ? m.GetColor(ColorId) : Color.white;
        Color linear = c.linear;
        if (m.HasProperty(EmissionColorId) && m.IsKeywordEnabled("_EMISSION"))
        {
            Color e = m.GetColor(EmissionColorId); // HDR, already linear
            linear += new Color(e.r, e.g, e.b, 0f);
        }
        linear.a = 1f;
        return linear;
    }

    /// <summary>
    /// Linear colour of the first surface behind the target along the line
    /// from the head through its centre, or the camera background.
    /// </summary>
    public Color BackgroundBehind(AttentionTarget target, Vector3 headPosition, Vector3 centre, Color background)
    {
        Vector3 d = centre - headPosition;
        float distance = d.magnitude;
        if (distance < 1e-4f) return background;
        Vector3 dir = d / distance;
        float far = maxDistance > 0f ? Mathf.Max(maxDistance * 3f, distance + 10f) : 1000f;
        int count = Physics.RaycastNonAlloc(headPosition, dir, hits, far, occlusionMask, QueryTriggerInteraction.Ignore);
        float bestDistance = float.MaxValue;
        Collider best = null;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = hits[i];
            if (target.Owns(h.collider)) continue;
            if (h.distance < distance) continue; // in front of the target (occluder), not background
            if (h.distance < bestDistance) { bestDistance = h.distance; best = h.collider; }
        }
        if (best == null) return background;
        Renderer r = best.GetComponent<Renderer>();
        if (r == null) r = best.GetComponentInParent<Renderer>();
        return r != null ? SurfaceColour(r.sharedMaterial) : background;
    }

    private Color CameraBackground()
    {
        Camera cam = head != null ? head.GetComponent<Camera>() : null;
        if (cam == null) cam = Camera.main;
        Color c;
        if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor) c = cam.backgroundColor;
        else if (cam != null && cam.clearFlags == CameraClearFlags.Skybox && RenderSettings.skybox == null) c = cam.backgroundColor;
        else if (cam != null && RenderSettings.skybox != null) c = RenderSettings.ambientSkyColor;
        else c = fallbackBackground;
        Color linear = c.linear;
        linear.a = 1f;
        return linear;
    }

    // ---------------- 2. contrast: rendered ----------------

    private void UpdateContrastMethod()
    {
        ContrastMethod wanted = contrastMethod;
        if (wanted == ContrastMethod.Rendered && !RenderedContrastCamera.Supported)
        {
            if (!warnedUnsupported)
            {
                warnedUnsupported = true;
                Debug.LogWarning("[Saliency] Rendered contrast needs a graphics device; using Material contrast.");
                SessionLogger.LogEvent("contrast_method_unavailable:rendered");
            }
            wanted = ContrastMethod.Material;
        }
        ActiveContrastMethod = wanted;
        if (announcedMethod != wanted)
        {
            if (announcedMethod.HasValue) SessionLogger.LogEvent("contrast_method:" + MethodName(wanted));
            announcedMethod = wanted;
        }
        if (wanted != ContrastMethod.Rendered && contrastCamera != null)
        {
            contrastCamera.Dispose();
            contrastCamera = null;
            processedImages = 0;
            haveUsableImage = false;
            renderStartTime = double.NaN;
            foreach (TargetState s in states) s.ImageValid = false;
        }
    }

    private void RequestImage(Vector3 headPosition, Quaternion headRotation, double t)
    {
        contrastCamera ??= new RenderedContrastCamera();
        if (double.IsNaN(renderStartTime)) renderStartTime = t;
        if (contrastCamera.Pending) return;
        Camera source = head != null ? head.GetComponent<Camera>() : null;
        if (source == null) source = Camera.main;

        // Where each target is when the image is taken (it may move before it arrives).
        foreach (TargetState s in states)
        {
            s.SnapshotCentre = s.Target.AimPoint;
            s.SnapshotRadius = s.Target.Radius;
        }
        if (contrastCamera.Capture(source, headPosition, headRotation, t, renderResolution, renderFieldOfView, waitForReadback))
        {
            lastCaptureEvaluation = evaluations;
            if (waitForReadback) CollectImage();
        }
    }

    private void CollectImage()
    {
        if (contrastCamera == null) return;
        contrastCamera.Poll();
        if (!contrastCamera.HasImage || contrastCamera.ImageCount == processedImages) return;
        processedImages = contrastCamera.ImageCount;
        // Warm-up: the first images may show shaders still compiling (placeholder colours).
        if (!haveUsableImage &&
            (contrastCamera.ImageCount <= warmupImages || contrastCamera.ImageTime - renderStartTime < warmupSeconds))
            return;
        haveUsableImage = true;

        int n = contrastCamera.Resolution;
        float fov = contrastCamera.FieldOfView;
        Vector3 p = contrastCamera.ImagePosition;
        Quaternion q = contrastCamera.ImageRotation;
        foreach (TargetState s in states)
        {
            s.ImageValid = false;
            if (!SaliencyMath.ProjectToImage(s.SnapshotCentre, p, q, fov, 1f, n, n, out Vector2 px)) continue;
            float rho = HeadSignalMath.AngularRadius(s.SnapshotRadius, Vector3.Distance(p, s.SnapshotCentre));
            float rpx = SaliencyMath.AngularRadiusToPixels(rho, fov, n);
            SaliencyMath.ImageSample sample = SaliencyMath.SampleImage(contrastCamera.Pixels, n, n, px, rpx);
            if (!sample.Valid) continue;
            s.ImageContrast = SaliencyMath.ContrastScore(sample.Object, sample.Background, out s.ImageLuminance, out s.ImageColour);
            s.ImageValid = true;
        }
    }

    private static string MethodName(ContrastMethod m) => m == ContrastMethod.Rendered ? "rendered" : "material";

    // ---------------- targets ----------------

    private void SyncTargets()
    {
        IReadOnlyList<AttentionTarget> all = AttentionTarget.All;
        bool changed = all.Count != states.Count;
        if (!changed)
            for (int i = 0; i < all.Count; i++)
                if (states[i].Target != all[i]) { changed = true; break; }
        if (!changed) return;

        var next = new List<TargetState>(all.Count);
        usedIds.Clear();
        foreach (AttentionTarget target in all)
        {
            if (!byTarget.TryGetValue(target, out TargetState s))
            {
                s = new TargetState { Target = target };
                byTarget[target] = s;
            }
            s.Id = target.Id;
            s.ColumnId = UniqueColumnId(AttentionTarget.ToColumnId(s.Id));
            next.Add(s);
        }
        var gone = new List<AttentionTarget>();
        foreach (AttentionTarget key in byTarget.Keys)
            if (key == null || !next.Contains(byTarget[key])) gone.Add(key);
        foreach (AttentionTarget key in gone) byTarget.Remove(key);

        states.Clear();
        states.AddRange(next);
        if (MostSalient != null && !states.Contains(MostSalient)) MostSalient = null;
    }

    private string UniqueColumnId(string id)
    {
        string candidate = id;
        for (int n = 2; usedIds.Contains(candidate); n++) candidate = id + "_" + n;
        usedIds.Add(candidate);
        return candidate;
    }

    /// <summary>State for a target id, or null.</summary>
    public TargetState Find(string id)
    {
        foreach (TargetState s in states)
            if (s.Id == id) return s;
        return null;
    }

    /// <summary>State for a target, or null.</summary>
    public TargetState Get(AttentionTarget target) =>
        target != null && byTarget.TryGetValue(target, out TargetState s) ? s : null;

    /// <summary>One-line description of the settings, as logged at recording start.</summary>
    public string ConfigSummary()
    {
        float sum = Mathf.Max(0f, sizeWeight) + Mathf.Max(0f, contrastWeight) + Mathf.Max(0f, motionWeight) + Mathf.Max(0f, importanceWeight);
        float N(float w) => sum > 0f ? Mathf.Max(0f, w) / sum : 0f;
        return string.Format(Inv,
            "saliency_config:contrast={0};weights(size/contrast/motion/importance)={1:0.###}/{2:0.###}/{3:0.###}/{4:0.###};" +
            "size_ref={5:0.##}deg;motion_ref={6:0.##}deg/s;approach_w={7:0.##};onset_decay={8:0.##}s;view={9:0}x{10:0}deg;" +
            "render={11}px/{12:0}deg/every{13}f/warmup{15}img+{16:0.##}s;importance_table={14}",
            MethodName(contrastMethod), N(sizeWeight), N(contrastWeight), N(motionWeight), N(importanceWeight),
            sizeReference, motionReference, approachWeight, onsetDecay, horizontalHalfAngle * 2f, verticalHalfAngle * 2f,
            renderResolution, renderFieldOfView, renderEveryNFrames, importanceTable != null ? importanceTable.name : "none",
            warmupImages, warmupSeconds);
    }

    // ---------------- logging ----------------

    public IReadOnlyList<string> ColumnNames
    {
        get
        {
            SyncTargets();
            loggedStates.Clear();
            loggedStates.AddRange(states);
            loggedColumns.Clear();
            loggedColumns.Add("est_S_top");
            loggedColumns.Add("est_S_contrast_method");
            foreach (TargetState s in loggedStates)
            {
                loggedColumns.Add("est_S_" + s.ColumnId);
                loggedColumns.Add("est_S_visible_" + s.ColumnId);
                loggedColumns.Add("est_S_size_" + s.ColumnId);
                loggedColumns.Add("est_S_contrast_" + s.ColumnId);
                loggedColumns.Add("est_S_motion_" + s.ColumnId);
                loggedColumns.Add("est_S_importance_" + s.ColumnId);
            }
            // Read once at recording start: record the settings with it.
            SessionLogger.LogEvent(ConfigSummary());
            return loggedColumns;
        }
    }

    public void WriteValues(SessionLogRow row)
    {
        row.Add(MostSalient != null ? MostSalient.Id : "");
        // rendered_pending: Rendered chosen, no usable image yet (warm-up), Material values used this frame.
        row.Add(ActiveContrastMethod == ContrastMethod.Rendered
            ? (WaitingForImage ? "rendered_pending" : "rendered")
            : contrastMethod == ContrastMethod.Rendered ? "material_fallback" : "material");
        foreach (TargetState s in loggedStates)
        {
            if (s.Target == null || !states.Contains(s))
            {
                row.AddBlank(6);
                continue;
            }
            row.Add(s.S);
            row.Add(s.Visible);
            row.Add(s.Size);
            row.Add(s.Contrast);
            row.Add(s.Motion);
            row.Add(s.Importance);
        }
    }
}
