using System.Text;
using UnityEngine;

/// <summary>
/// Head-locked info panel: a large, high-contrast readout that stays in view
/// no matter where the player looks. Attach to a scene root; it parents itself
/// to the XR camera at runtime.
/// </summary>
[DisallowMultipleComponent]
public class HeadPoseHud : MonoBehaviour
{
    [Header("Head-locked panel")]
    [Tooltip("Metres in front of the headset camera.")]
    public float distance = 2.0f;
    public float panelWidth = 1.8f;
    public float panelHeight = 1.0f;
    [Tooltip("Seconds between text refreshes.")]
    public float updateInterval = 0.1f;

    [Header("Colours (easy on the eyes)")]
    public Color background = new Color(0.10f, 0.14f, 0.18f, 1f);
    public Color foreground = new Color(0.92f, 0.96f, 0.98f, 1f);

    private Transform head;
    private TextMesh readout;
    private float nextUpdate;
    private readonly StringBuilder sb = new StringBuilder(256);

    public void Initialise(Transform headTransform)
    {
        head = headTransform;
        transform.SetParent(head, false);
        // Camera forward is local -Z, so the panel must sit at negative Z.
        transform.localPosition = new Vector3(0f, 0f, -distance);
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;
        BuildPanel();
        Refresh();
    }

    private void Start()
    {
        if (readout != null || head != null) return;

        Transform target = Camera.main != null ? Camera.main.transform : transform.parent;
        if (target == null) return; // HeadPoseBootstrap will initialise us.

        Initialise(target);
    }

    private void BuildPanel()
    {
        GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        bg.name = "Info Background";
        bg.transform.SetParent(transform, false);
        bg.transform.localPosition = Vector3.zero;
        bg.transform.localScale = new Vector3(panelWidth, panelHeight, 1f);
        bg.GetComponent<Renderer>().sharedMaterial = MakeUnlitMaterial(background);

        GameObject textGo = new GameObject("Live Values");
        textGo.transform.SetParent(transform, false);
        // Closer to the camera than the background (+Z is toward the camera here).
        textGo.transform.localPosition = new Vector3(
            -panelWidth * 0.5f + 0.07f,
            panelHeight * 0.5f - 0.07f,
            0.01f);

        readout = textGo.AddComponent<TextMesh>();
        readout.font = LoadFont();
        readout.fontSize = 96;
        readout.characterSize = 0.055f;
        readout.anchor = TextAnchor.UpperLeft;
        readout.alignment = TextAlignment.Left;
        readout.color = foreground;
        readout.richText = false;
    }

    private void Update()
    {
        if (readout == null || head == null) return;
        if (Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + updateInterval;
        Refresh();
    }

    private void Refresh()
    {
        Vector3 p = head.position;
        Quaternion q = head.rotation;
        Vector3 e = q.eulerAngles;
        Vector3 f = head.forward;

        sb.Clear();
        sb.Append("HEAD POSE  (live)\n");
        sb.Append("POS  ").Append(Format(p)).Append('\n');
        sb.Append("YPR  ").Append(Format(e)).Append('\n');
        sb.Append("FWD  ").Append(Format(f)).Append('\n');
        sb.Append("QUAT ").Append(Format(new Vector4(q.x, q.y, q.z, q.w)));
        readout.text = sb.ToString();
    }

    private static string Format(Vector3 v)
    {
        return $"({v.x:F2}, {v.y:F2}, {v.z:F2})";
    }

    private static string Format(Vector4 v)
    {
        return $"({v.x:F2}, {v.y:F2}, {v.z:F2}, {v.w:F2})";
    }

    private static Material MakeUnlitMaterial(Color colour)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        Material material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", colour);
        material.color = colour;
        return material;
    }

    private static Font LoadFont()
    {
        Font font = null;
        try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
        catch { /* handled by the fallback below */ }
        if (font == null)
        {
            try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
            catch { /* built-in font unavailable */ }
        }
        if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 64);
        return font;
    }
}
