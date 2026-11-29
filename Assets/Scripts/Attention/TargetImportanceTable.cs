using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Game importance (0–1) per object category, the fourth saliency factor.
/// One table for the whole study so every object of a category gets the same
/// value and the table can be reported as it is. A target whose category is
/// not listed uses its own <see cref="AttentionTarget.importance"/>.
/// </summary>
[CreateAssetMenu(fileName = "TargetImportance", menuName = "Head Pose/Target Importance Table")]
public class TargetImportanceTable : ScriptableObject
{
    [Serializable]
    public struct Entry
    {
        public string category;
        [Range(0f, 1f)] public float importance;
    }

    public List<Entry> entries = new List<Entry>();

    /// <summary>The doc's illustrative values.</summary>
    public static readonly Entry[] Defaults =
    {
        new Entry { category = "enemy", importance = 1.0f },
        new Entry { category = "key", importance = 0.8f },
        new Entry { category = "door", importance = 0.6f },
        new Entry { category = "neutral", importance = 0.3f },
        new Entry { category = "decor", importance = 0.1f },
    };

    /// <summary>Importance of a category (case-insensitive), or false if not listed.</summary>
    public bool TryGet(string category, out float importance)
    {
        importance = 0f;
        if (string.IsNullOrWhiteSpace(category) || entries == null) return false;
        string key = category.Trim();
        foreach (Entry e in entries)
        {
            if (string.Equals(e.category?.Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                importance = Mathf.Clamp01(e.importance);
                return true;
            }
        }
        return false;
    }
}
