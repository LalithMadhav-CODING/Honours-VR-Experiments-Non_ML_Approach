using UnityEngine;

/// <summary>
/// Line-of-sight test shared by the head signal and the saliency signal.
/// A target counts as visible if a ray from the head reaches it at its centre
/// or at any of four points around it, so a half-hidden target still counts.
/// </summary>
public static class AttentionVisibility
{
    public static bool IsOccluded(AttentionTarget target, Vector3 headPos, Vector3 centre, float radius,
        Vector3 up, Vector3 right, LayerMask mask)
    {
        float r = radius * 0.7f;
        if (RayReaches(target, headPos, centre, mask)) return false;
        if (r <= 0f) return true;
        return !(RayReaches(target, headPos, centre + up * r, mask) ||
                 RayReaches(target, headPos, centre - up * r, mask) ||
                 RayReaches(target, headPos, centre + right * r, mask) ||
                 RayReaches(target, headPos, centre - right * r, mask));
    }

    private static bool RayReaches(AttentionTarget target, Vector3 from, Vector3 to, LayerMask mask)
    {
        Vector3 d = to - from;
        float length = d.magnitude;
        if (length < 1e-4f) return true;
        if (!Physics.Raycast(from, d / length, out RaycastHit hit, length + 0.01f, mask, QueryTriggerInteraction.Ignore))
            return true; // nothing in the way (target has no collider, or ray passes the edge)
        return target.Owns(hit.collider);
    }
}
