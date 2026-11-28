using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Head-locked info panel: a large, high-contrast readout that stays in view
/// no matter where the player looks. It sits just below the line of sight so
/// the reference objects remain visible. It parents itself to the XR camera at
/// runtime.
/// </summary>
[DisallowMultipleComponent]
public class HeadPoseHud : MonoBehaviour
{
    [Header("Head-locked panel")]
    [Tooltip("Metres in front of the headset camera.")]
    public float distance = 2.0f;
    [Tooltip("Metres above (+) or below (-) the line of sight.")]
    public float verticalOffset = -0.62f;
    public float panelWidth = 1.6f;
    public float panelHeight = 0.75f;
    [Tooltip("Blank border around the text, in metres.")]
    public float margin = 0.06f;
    [Tooltip("Seconds between text refreshes.")]
    public float updateInterval = 0.1f;
    [Tooltip("Shows / hides the panel (it can cover low targets).")]
    public Key toggleKey = Key.U;
    [Tooltip("Left trigger also shows / hides the panel.")]
    public bool controllerControls = true;

    [Header("Colours (easy on the eyes)")]
    public Color background = new Color(0.10f, 0.14f, 0.18f, 1f);
    public Color foreground = new Color(0.92f, 0.96f, 0.98f, 1f);

    // Widest values each line can show; used to size the text to the panel.
    private const string WidestText =
        "HEAD POSE  (live)\n" +
        "POS   x -00.00   y -00.00   z -00.00\n" +
        "PITCH -180.0   YAW -180.0   ROLL -180.0\n" +
        "FWD   x -0.00   y -0.00   z -0.00\n" +
        "QUAT  -0.000   -0.000   -0.000   -0.000\n" +
        "HEAD TARGET ABCDEFGHIJ H 0.00 000 d/s";

    private const int FontSize = 96;

    private Transform head;
    private TextMesh readout;
    private Material backgroundMaterial;
    private float nextUpdate;
    private readonly StringBuilder sb = new StringBuilder(256);

    /// <summary>Attaches the panel to the head. Safe to call more than once.</summary>
    public void Initialise(Transform headTransform)
    {
        head = headTransform;
        transform.SetParent(head, false);
        // Unity cameras look along local +Z. The panel's own +Z points away
        // from the eye, which is the side TextMesh and Quad are readable from.
        Vector3 offset = new Vector3(0f, verticalOffset, distance);
        transform.localPosition = offset;
        transform.localRotation = Quaternion.LookRotation(offset);
        transform.localScale = Vector3.one;
        if (readout == null) BuildPanel();
        Refresh();
    }

    private void BuildPanel()
    {
        GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        bg.name = "Info Background";
        Destroy(bg.GetComponent<Collider>());
        bg.transform.SetParent(transform, false);
        bg.transform.localScale = new Vector3(panelWidth, panelHeight, 1f);
        backgroundMaterial = HeadPoseText.CreateMaterial(background, true, 4000);
        bg.GetComponent<Renderer>().sharedMaterial = backgroundMaterial;

        GameObject textGo = new GameObject("Live Values");
        textGo.transform.SetParent(transform, false);
        // Slightly toward the eye (-Z) so it is in front of the background.
        textGo.transform.localPosition = new Vector3(
            -panelWidth * 0.5f + margin,
            panelHeight * 0.5f - margin,
            -0.005f);

        readout = textGo.AddComponent<TextMesh>();
        readout.font = HeadPoseText.LoadFont();
        readout.fontSize = FontSize;
        readout.anchor = TextAnchor.UpperLeft;
        readout.alignment = TextAlignment.Left;
        readout.richText = false;

        HeadPoseText style = textGo.AddComponent<HeadPoseText>();
        style.colour = foreground;
        style.drawOnTop = true;
        style.Apply();

        FitText();
    }

    /// <summary>Picks the largest character size that keeps all text on the panel.</summary>
    private void FitText()
    {
        const float probeSize = 0.01f;
        readout.characterSize = probeSize;
        readout.text = WidestText;

        Vector3 size = readout.GetComponent<MeshRenderer>().localBounds.size;
        if (size.x <= 0f || size.y <= 0f) return;

        readout.characterSize = probeSize * Mathf.Min(
            (panelWidth - 2f * margin) / size.x,
            (panelHeight - 2f * margin) / size.y);
    }

    // LateUpdate: the Tracked Pose Driver has already applied this frame's pose.
    private void Update()
    {
        Keyboard kb = Keyboard.current;
        bool pressed = kb != null && kb[toggleKey].wasPressedThisFrame;
        if (controllerControls && controllerToggleAction != null && controllerToggleAction.WasPressedThisFrame())
            pressed = true;
        if (pressed)
            foreach (Transform child in transform) child.gameObject.SetActive(!child.gameObject.activeSelf);
    }

    private InputAction controllerToggleAction;

    private void OnEnable()
    {
        if (!controllerControls) return;
        // Bound by usage: works with OpenXR controllers and the XR Interaction Simulator.
        controllerToggleAction ??= new InputAction("Toggle HUD", InputActionType.Button,
            "<XRController>{LeftHand}/triggerButton");
        controllerToggleAction.Enable();
    }

    private void OnDisable() => controllerToggleAction?.Disable();

    private void LateUpdate()
    {
        if (readout == null || head == null) return;
        if (Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + updateInterval;
        Refresh();
    }

    private void OnDestroy()
    {
        if (backgroundMaterial != null) Destroy(backgroundMaterial);
        controllerToggleAction?.Dispose();
    }

    private void Refresh()
    {
        Vector3 p = head.position;
        Quaternion q = head.rotation;
        Vector3 e = q.eulerAngles;
        Vector3 f = head.forward;
        CultureInfo c = CultureInfo.InvariantCulture; // always "1.60", never "1,60"

        sb.Clear();
        sb.Append("HEAD POSE  (live)");
        AppendRecordingStatus();
        sb.Append('\n');
        sb.AppendFormat(c, "POS   x {0:F2}   y {1:F2}   z {2:F2}\n", p.x, p.y, p.z);
        // Signed angles (-180..180) so small movements do not jump to 359.
        sb.AppendFormat(c, "PITCH {0:F1}   YAW {1:F1}   ROLL {2:F1}\n",
            Signed(e.x), Signed(e.y), Signed(e.z));
        sb.AppendFormat(c, "FWD   x {0:F2}   y {1:F2}   z {2:F2}\n", f.x, f.y, f.z);
        sb.AppendFormat(c, "QUAT  {0:F3}   {1:F3}   {2:F3}   {3:F3}", q.x, q.y, q.z, q.w);
        HeadSignal signal = HeadSignal.Instance;
        if (signal != null)
        {
            HeadSignal.TargetState t = signal.HeadTarget;
            string id = t == null ? "-" : t.Id.Length > 10 ? t.Id.Substring(0, 10) : t.Id;
            sb.AppendFormat(c, "\nHEAD TARGET {0} H {1:F2} {2:F0} d/s", id, t != null ? t.H : 0f, signal.HeadSpeed);
        }
        readout.text = sb.ToString();
    }

    // Fits on the title line without shrinking the text (the PITCH line is wider).
    private void AppendRecordingStatus()
    {
        SessionLogger logger = SessionLogger.Instance;
        if (logger == null || !logger.LoggingEnabled) return;
        if (SessionLogger.IsRecording)
        {
            int s = (int)SessionLogger.RecordingSeconds;
            sb.AppendFormat(CultureInfo.InvariantCulture, "   REC {0:00}:{1:00}", s / 60, s % 60);
            if (logger.controllerControls) sb.Append("  X stop");
        }
        else
        {
            sb.Append("   ");
            if (logger.controllerControls) sb.Append("A / ");
            sb.Append(logger.toggleKey.ToString().ToUpperInvariant()).Append(" = record");
        }
    }

    private static float Signed(float degrees)
    {
        return Mathf.DeltaAngle(0f, degrees);
    }
}
