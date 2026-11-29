using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Marks debug and instruction visuals (readouts, cue rings, arrows) whose
/// renderers are hidden while the rendered-contrast image is taken, so they
/// never change an object's contrast. Everything parented to the head
/// camera (HUD, cone ring) and every LineRenderer is hidden as well, without
/// this marker.
/// </summary>
[DisallowMultipleComponent]
public class ExcludeFromSaliency : MonoBehaviour
{
    private static readonly List<ExcludeFromSaliency> Registry = new List<ExcludeFromSaliency>();
    public static IReadOnlyList<ExcludeFromSaliency> All => Registry;

    private void OnEnable()
    {
        if (!Registry.Contains(this)) Registry.Add(this);
    }

    private void OnDisable() => Registry.Remove(this);
}
