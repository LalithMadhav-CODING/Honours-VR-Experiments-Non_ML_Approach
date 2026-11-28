using UnityEngine;

/// <summary>
/// Keeps a TextMesh inside a width × height box (metres, in the text's local
/// space) by shrinking its character size whenever the text changes. Used for
/// boards whose text is set at runtime (task status, results).
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(TextMesh))]
public class FitTextToBox : MonoBehaviour
{
    public float width = 1f;
    public float height = 0.5f;
    [Tooltip("Largest character size used when the text fits easily.")]
    public float maxCharacterSize = 0.012f;

    private TextMesh text;
    private string fitted;

    private void OnEnable()
    {
        text = GetComponent<TextMesh>();
        fitted = null;
    }

    private void LateUpdate()
    {
        if (text != null && text.text != fitted) Fit();
    }

    public void Fit()
    {
        if (text == null) text = GetComponent<TextMesh>();
        fitted = text.text;
        if (string.IsNullOrEmpty(fitted)) return;

        const float probe = 0.01f;
        text.characterSize = probe;
        Vector3 size = GetComponent<MeshRenderer>().localBounds.size;
        if (size.x <= 0f || size.y <= 0f)
        {
            text.characterSize = maxCharacterSize;
            return;
        }
        float scale = Mathf.Min(width / size.x, height / size.y);
        text.characterSize = Mathf.Min(maxCharacterSize, probe * scale);
    }
}
