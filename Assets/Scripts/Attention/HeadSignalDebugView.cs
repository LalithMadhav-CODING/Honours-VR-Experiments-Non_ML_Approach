using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// In-headset view of the head signal, toggled with <see cref="toggleKey"/>:
///  - a faint head-locked ring marking the edge of the attention cone,
///  - targets in the cone tinted by H (the head target strongest, green),
///  - a small readout above each nearby target: H, angle and dwell, and (with a
///    SaliencySignal) S and its factors: z size, c contrast, m motion, i importance,
///    (with a BehaviourSignal) B and its cues: r ray, h hand, w walk, x history, and
///    (with an AttentionEstimator) the fused A, raw and smoothed.
/// With an AttentionEstimator the attended object is the one tinted green and
/// marked "(attention)"; otherwise the head target is.
/// For development and pilots; switch it off for real participant sessions.
/// </summary>
[DefaultExecutionOrder(9500)] // after HeadSignal
[DisallowMultipleComponent]
public class HeadSignalDebugView : MonoBehaviour
{
    public bool showOnStart = true;
    public Key toggleKey = Key.G;
    [Tooltip("Left secondary button (Y on Quest) also shows / hides the view.")]
    public bool controllerControls = true;

    [Header("Parts")]
    public bool showConeRing = true;
    public bool tintTargets = true;
    public bool showReadouts = true;
    [Tooltip("Readouts appear for targets within this many cone half-angles of head forward.")]
    public float readoutRange = 1.6f;

    [Header("Colours")]
    public Color headTargetColour = new Color(0.30f, 0.85f, 0.45f);
    public Color inConeColour = new Color(1.00f, 0.70f, 0.25f);
    public Color ringColour = new Color(1f, 1f, 1f, 0.35f);
    public Color readoutColour = new Color(0.10f, 0.13f, 0.16f);

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private const float RingDistance = 1.2f;

    private sealed class Overlay
    {
        public Renderer[] Renderers;
        public Color[] Original;
        public TextMesh Readout;
        public bool Tinted;
    }

    private readonly Dictionary<AttentionTarget, Overlay> overlays = new Dictionary<AttentionTarget, Overlay>();
    private readonly List<AttentionTarget> stale = new List<AttentionTarget>();
    private MaterialPropertyBlock block; // created in Awake: not allowed in a field initializer
    private LineRenderer ring;
    private Material ringMaterial;
    private float ringAngle = -1f;
    private bool visible;

    public bool Visible
    {
        get => visible;
        set
        {
            visible = value;
            if (!visible) ClearAll();
            if (ring != null) ring.enabled = visible && showConeRing;
        }
    }

    private void Awake() => block = new MaterialPropertyBlock();

    private void Start() => Visible = showOnStart;

    private InputAction controllerToggleAction;

    private void OnEnable()
    {
        if (!controllerControls) return;
        // Bound by usage: works with OpenXR controllers and the XR Interaction Simulator.
        controllerToggleAction ??= new InputAction("Toggle Head Signal View", InputActionType.Button,
            "<XRController>{LeftHand}/secondaryButton");
        controllerToggleAction.Enable();
    }

    private void OnDisable()
    {
        ClearAll();
        controllerToggleAction?.Disable();
    }

    private void OnDestroy()
    {
        controllerToggleAction?.Dispose();
        ClearAll();
        foreach (Overlay o in overlays.Values)
            if (o.Readout != null) Destroy(o.Readout.gameObject);
        if (ringMaterial != null) Destroy(ringMaterial);
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        bool pressed = kb != null && kb[toggleKey].wasPressedThisFrame;
        if (controllerControls && controllerToggleAction != null && controllerToggleAction.WasPressedThisFrame())
            pressed = true;
        if (pressed) Visible = !Visible;
    }

    private void LateUpdate()
    {
        HeadSignal signal = HeadSignal.Instance;
        if (!visible || signal == null) return;

        UpdateRing(signal);

        AttentionEstimator estimator = AttentionEstimator.Instance;
        foreach (HeadSignal.TargetState s in signal.States)
        {
            if (s.Target == null) continue;
            Overlay o = GetOverlay(s.Target);
            bool isHead = s == signal.HeadTarget;
            bool chosen = estimator != null ? estimator.EstimatedAttentionTarget == s.Target : isHead;
            ApplyTint(o, s, chosen);
            UpdateReadout(o, s, signal, isHead, chosen, estimator);
        }

        // Targets that disappeared.
        stale.Clear();
        foreach (var kv in overlays)
            if (kv.Key == null || signal.Find(kv.Key.Id) == null) stale.Add(kv.Key);
        foreach (AttentionTarget t in stale)
        {
            Overlay o = overlays[t];
            if (o.Readout != null) Destroy(o.Readout.gameObject);
            overlays.Remove(t);
        }
    }

    // ---------------- cone ring ----------------

    private void UpdateRing(HeadSignal signal)
    {
        Transform head = signal.head;
        if (head == null) return;
        if (ring == null)
        {
            var go = new GameObject("Head Signal Cone Ring");
            go.transform.SetParent(head, false);
            ring = go.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.widthMultiplier = 0.003f;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ringMaterial = HeadPoseText.CreateMaterial(ringColour, false, 0);
            ring.sharedMaterial = ringMaterial;
        }
        ring.enabled = showConeRing;
        if (Mathf.Approximately(ringAngle, signal.coneHalfAngle)) return;

        ringAngle = signal.coneHalfAngle;
        const int segments = 64;
        float r = Mathf.Tan(ringAngle * Mathf.Deg2Rad) * RingDistance;
        ring.positionCount = segments;
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, RingDistance));
        }
    }

    // ---------------- tint ----------------

    private Overlay GetOverlay(AttentionTarget target)
    {
        if (overlays.TryGetValue(target, out Overlay o)) return o;
        var renderers = new List<Renderer>();
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
            if (r.GetComponent<TextMesh>() == null && !(r is LineRenderer)) renderers.Add(r);
        o = new Overlay { Renderers = renderers.ToArray(), Original = new Color[renderers.Count] };
        for (int i = 0; i < o.Renderers.Length; i++)
        {
            Material m = o.Renderers[i].sharedMaterial;
            o.Original[i] = m == null ? Color.white
                : m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId)
                : m.HasProperty(ColorId) ? m.GetColor(ColorId) : Color.white;
        }
        overlays[target] = o;
        return o;
    }

    private void ApplyTint(Overlay o, HeadSignal.TargetState s, bool isHead)
    {
        if (!tintTargets || (!s.InCone && !isHead))
        {
            if (o.Tinted) Untint(o);
            return;
        }
        Color towards = isHead ? headTargetColour : inConeColour;
        float amount = isHead ? 0.65f : 0.15f + 0.35f * s.H;
        for (int i = 0; i < o.Renderers.Length; i++)
        {
            if (o.Renderers[i] == null) continue;
            Color c = Color.Lerp(o.Original[i], towards, amount);
            o.Renderers[i].GetPropertyBlock(block);
            block.SetColor(BaseColorId, c);
            block.SetColor(ColorId, c);
            o.Renderers[i].SetPropertyBlock(block);
        }
        o.Tinted = true;
    }

    private static void Untint(Overlay o)
    {
        foreach (Renderer r in o.Renderers)
            if (r != null) r.SetPropertyBlock(null);
        o.Tinted = false;
    }

    // ---------------- readouts ----------------

    private void UpdateReadout(Overlay o, HeadSignal.TargetState s, HeadSignal signal, bool isHead, bool chosen,
        AttentionEstimator estimator)
    {
        bool show = showReadouts && (chosen || (s.InRange && s.Angle <= signal.coneHalfAngle * readoutRange + 5f));
        if (!show)
        {
            if (o.Readout != null) o.Readout.gameObject.SetActive(false);
            return;
        }
        if (o.Readout == null) o.Readout = CreateReadout(s.Target);
        o.Readout.gameObject.SetActive(true);

        Bounds b = s.Target.WorldBounds;
        Vector3 pos = b.center + Vector3.up * (b.extents.y + 0.08f);
        Transform t = o.Readout.transform;
        t.position = pos;
        Vector3 away = pos - signal.HeadPosition;
        if (away.sqrMagnitude > 1e-6f) t.rotation = Quaternion.LookRotation(away, Vector3.up);
        // Constant angular size (about 1° per line) at any distance.
        o.Readout.characterSize = 0.003f * Mathf.Max(0.5f, away.magnitude);

        CultureInfo c = CultureInfo.InvariantCulture;
        string state = s.Occluded ? " hidden" : "";
        if (estimator != null && chosen) state += " (attention)";
        if (isHead) state += " (head)";
        string text = string.Format(c, "{0}{1}\nH {2:F2} {3:F0}° {4:F1}s",
            s.Id, state, s.H, s.Angle, s.Dwell);
        SaliencySignal saliency = SaliencySignal.Instance;
        SaliencySignal.TargetState sal = saliency != null ? saliency.Find(s.Id) : null;
        if (sal != null)
            text += string.Format(c, "\nS {0:F2}  z{1:F2} c{2:F2} m{3:F2} i{4:F2}",
                sal.S, sal.Size, sal.Contrast, sal.Motion, sal.Importance);
        BehaviourSignal behaviour = BehaviourSignal.Instance;
        BehaviourSignal.TargetState beh = behaviour != null ? behaviour.Get(s.Target) : null;
        if (beh != null)
            text += string.Format(c, "\nB {0:F2}  r{1:F2} h{2:F2} w{3:F2} x{4:F2}",
                beh.B, beh.Ray, beh.Hand, beh.Walk, beh.History);
        AttentionEstimator.TargetState fused = estimator != null ? estimator.Get(s.Target) : null;
        if (fused != null)
        {
            text += string.Format(c, "\nA {0:F2} (raw {1:F2})", fused.A, fused.RawA);
            if (chosen && estimator.EstimatedIntent.HasIntent)
                text += "  intent: " + estimator.EstimatedIntent.Action;
        }
        o.Readout.text = text;
        o.Readout.GetComponent<HeadPoseText>().colour = chosen ? new Color(0.05f, 0.35f, 0.12f) : readoutColour;
        o.Readout.GetComponent<HeadPoseText>().Apply();
    }

    private static TextMesh CreateReadout(AttentionTarget target)
    {
        var go = new GameObject(target.Id + " H readout");
        TextMesh text = go.AddComponent<TextMesh>();
        text.font = HeadPoseText.LoadFont();
        text.fontSize = 64;
        text.anchor = TextAnchor.LowerCenter;
        text.alignment = TextAlignment.Center;
        text.richText = false;
        go.AddComponent<HeadPoseText>();
        go.AddComponent<ExcludeFromSaliency>(); // never part of the rendered-contrast image
        return text;
    }

    private void ClearAll()
    {
        foreach (Overlay o in overlays.Values)
        {
            if (o.Tinted) Untint(o);
            if (o.Readout != null) o.Readout.gameObject.SetActive(false);
        }
    }
}
