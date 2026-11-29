using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Marks an object as a candidate for attention. The head signal, the
/// saliency signal (and later behaviour) score every enabled AttentionTarget.
///
/// Its size and centre come from its renderers (or colliders), so large or
/// nearby objects count as "looked at" as soon as the head points anywhere at
/// them, not only at their exact centre.
/// </summary>
[ExecuteAlways] // registers in edit mode too, for scene gizmos and edit-mode tests
[DisallowMultipleComponent]
public class AttentionTarget : MonoBehaviour
{
    [Tooltip("Name used in logs (est_H_<id>) and tasks. Empty: the GameObject name.")]
    public string targetId = "";
    [Tooltip("Optional point to aim at. Empty: centre of the object's bounds.")]
    public Transform aimPoint;
    [Tooltip("Can be chosen as the instructed target by a task runner.")]
    public bool includeInTasks = true;

    [Header("Game importance (saliency)")]
    [Tooltip("Object category, looked up in the Saliency Signal's importance table (e.g. key, door, enemy, decor).")]
    public string category = "";
    [Tooltip("Importance used when the category is not in the table (0 = irrelevant, 1 = most important).")]
    [Range(0f, 1f)] public float importance = 0.5f;

    private float importanceOverride = float.NaN;

    /// <summary>True while game code has set the importance with <see cref="SetImportance"/>.</summary>
    public bool HasImportanceOverride => !float.IsNaN(importanceOverride);
    public float ImportanceOverride => importanceOverride;

    /// <summary>
    /// Changes the importance from game state (e.g. the door matters more once
    /// the key is held). Wins over the table until <see cref="ClearImportance"/>.
    /// Logged as the event importance:&lt;id&gt;=&lt;value&gt;.
    /// </summary>
    public void SetImportance(float value)
    {
        value = Mathf.Clamp01(value);
        if (Mathf.Approximately(value, importanceOverride)) return;
        importanceOverride = value;
        SessionLogger.LogEvent("importance:" + Id + "=" + value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Back to the table / default importance.</summary>
    public void ClearImportance()
    {
        if (!HasImportanceOverride) return;
        importanceOverride = float.NaN;
        SessionLogger.LogEvent("importance:" + Id + "=default");
    }

    private static readonly List<AttentionTarget> Registry = new List<AttentionTarget>();

    /// <summary>All enabled targets, in the order they were enabled.</summary>
    public static IReadOnlyList<AttentionTarget> All => Registry;

    private Renderer[] renderers;
    private Collider[] colliders;

    public string Id => string.IsNullOrWhiteSpace(targetId) ? gameObject.name : targetId.Trim();

    private void OnEnable()
    {
        if (!Registry.Contains(this)) Registry.Add(this);
        CacheParts();
    }

    private void OnDisable() => Registry.Remove(this);

    /// <summary>Call after adding or removing renderers / colliders at runtime.</summary>
    public void CacheParts()
    {
        renderers = GetComponentsInChildren<Renderer>(false);
        colliders = GetComponentsInChildren<Collider>(false);
    }

    /// <summary>World-space bounds of the visible object (renderers, else colliders).</summary>
    public Bounds WorldBounds
    {
        get
        {
            if (renderers == null) CacheParts();
            bool any = false;
            Bounds b = new Bounds(transform.position, Vector3.zero);
            foreach (Renderer r in renderers)
            {
                // Labels and debug text are not part of the object's body.
                if (r == null || !r.enabled || r is ParticleSystemRenderer || r.GetComponent<TextMesh>() != null) continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            if (any) return b;
            foreach (Collider c in colliders)
            {
                if (c == null || !c.enabled) continue;
                if (!any) { b = c.bounds; any = true; }
                else b.Encapsulate(c.bounds);
            }
            return b;
        }
    }

    /// <summary>Point the head is compared against.</summary>
    public Vector3 AimPoint => aimPoint != null ? aimPoint.position : WorldBounds.center;

    /// <summary>
    /// Radius used for angular size: the largest half-extent of the object
    /// (a cube of side s gives s/2, a sphere its radius). Taken from a single
    /// collider when there is one (unaffected by rotation and by static
    /// batching, which rewrites renderer meshes in Play mode), else from a
    /// single non-batched renderer's own bounds, else the world bounds.
    /// </summary>
    public float Radius
    {
        get
        {
            if (renderers == null) CacheParts();
            Collider onlyCollider = null;
            int colliderCount = 0;
            foreach (Collider c in colliders)
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                onlyCollider = c;
                colliderCount++;
            }
            if (colliderCount == 1)
            {
                float fromCollider = ColliderRadius(onlyCollider);
                if (fromCollider > 0f) return fromCollider;
            }

            Renderer single = null;
            int count = 0;
            foreach (Renderer r in renderers)
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer || r.GetComponent<TextMesh>() != null) continue;
                single = r;
                count++;
            }
            if (count == 1 && !single.isPartOfStaticBatch)
            {
                Vector3 s = single.transform.lossyScale;
                Vector3 e = single.localBounds.extents;
                e = new Vector3(Mathf.Abs(e.x * s.x), Mathf.Abs(e.y * s.y), Mathf.Abs(e.z * s.z));
                return Mathf.Max(e.x, Mathf.Max(e.y, e.z));
            }
            Vector3 w = WorldBounds.extents;
            return Mathf.Max(w.x, Mathf.Max(w.y, w.z));
        }
    }

    private static float ColliderRadius(Collider c)
    {
        Vector3 s = c.transform.lossyScale;
        s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        float maxScale = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
        switch (c)
        {
            case BoxCollider box:
            {
                Vector3 e = Vector3.Scale(box.size, s) * 0.5f;
                return Mathf.Max(e.x, Mathf.Max(e.y, e.z));
            }
            case SphereCollider sphere:
                return sphere.radius * maxScale;
            case CapsuleCollider capsule:
            {
                float along = capsule.direction == 0 ? s.x : capsule.direction == 1 ? s.y : s.z;
                return Mathf.Max(capsule.radius * maxScale, capsule.height * along * 0.5f);
            }
            case MeshCollider mesh when mesh.sharedMesh != null:
            {
                Vector3 e = Vector3.Scale(mesh.sharedMesh.bounds.extents, s);
                return Mathf.Max(e.x, Mathf.Max(e.y, e.z));
            }
            default:
                return 0f;
        }
    }

    /// <summary>True if the collider is part of this target (itself or a child).</summary>
    public bool Owns(Collider c) => c != null && c.transform.IsChildOf(transform);

    /// <summary>Safe for CSV headers: letters, digits and '_' only.</summary>
    public static string ToColumnId(string id)
    {
        if (string.IsNullOrEmpty(id)) return "target";
        var sb = new StringBuilder(id.Length);
        foreach (char ch in id.Trim())
            sb.Append(char.IsLetterOrDigit(ch) ? ch : '_');
        return sb.ToString();
    }
}
