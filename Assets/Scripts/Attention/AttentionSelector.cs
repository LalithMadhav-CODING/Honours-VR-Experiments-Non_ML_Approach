using System.Collections.Generic;
using UnityEngine;

/// <summary>What changed in one <see cref="AttentionSelector{TKey}.Update"/>.</summary>
public enum SelectionChange
{
    None = 0,
    /// <summary>A target was chosen while there was none.</summary>
    Selected = 1,
    /// <summary>The current target was replaced by another.</summary>
    Switched = 2,
    /// <summary>The current target was dropped and there is none now.</summary>
    Released = 3,
}

/// <summary>
/// Turns per-object scores into one stable choice (Milestone 4, PLAN.md §2
/// "Target selection"), free of scene state so it can be unit-tested:
///
///  1. smooth every score with an EMA (time constant <see cref="Smoothing"/>);
///  2. with no current target, the best smoothed score must stay at or above
///     <see cref="Threshold"/> for <see cref="MinimumDwell"/> to be selected;
///  3. a challenger replaces the current target only if it beats it by
///     <see cref="SwitchMargin"/> (hysteresis) for <see cref="MinimumDwell"/>,
///     and not within <see cref="Cooldown"/> of the previous change;
///  4. the current target is released after <see cref="ReleaseSeconds"/> below
///     the threshold.
/// </summary>
public sealed class AttentionSelector<TKey> where TKey : class
{
    public float Smoothing = 0.15f;
    public float Threshold = 0.25f;
    public float MinimumDwell = 0.15f;
    public float SwitchMargin = 0.10f;
    public float Cooldown = 0.30f;
    public float ReleaseSeconds = 0.30f;

    private readonly Dictionary<TKey, float> smoothed = new Dictionary<TKey, float>();
    private readonly HashSet<TKey> seen = new HashSet<TKey>();
    private readonly List<TKey> forget = new List<TKey>();
    private double lastChange = double.NegativeInfinity;
    private float candidateTime;
    private float belowTime;

    /// <summary>Selected target, or null.</summary>
    public TKey Current { get; private set; }
    /// <summary>Target before the last change (for Switched / Released), or null.</summary>
    public TKey Previous { get; private set; }
    /// <summary>Smoothed score of the current target (0 without one).</summary>
    public float CurrentScore => Current != null && smoothed.TryGetValue(Current, out float v) ? v : 0f;
    /// <summary>Seconds the current target has been selected.</summary>
    public float CurrentDwell { get; private set; }
    /// <summary>Object with the highest smoothed score this update (may differ from Current).</summary>
    public TKey Best { get; private set; }
    public float BestScore { get; private set; }
    /// <summary>Challenger waiting for its dwell / cooldown, or null.</summary>
    public TKey Candidate { get; private set; }

    /// <summary>Smoothed score of a key (0 if unknown).</summary>
    public float Smoothed(TKey key) => key != null && smoothed.TryGetValue(key, out float v) ? v : 0f;

    public void Reset()
    {
        smoothed.Clear();
        Current = Previous = Best = Candidate = null;
        BestScore = 0f;
        CurrentDwell = candidateTime = belowTime = 0f;
        lastChange = double.NegativeInfinity;
    }

    /// <summary>
    /// One step: raw scores for every candidate this frame (same order and
    /// length), dt seconds since the last step, t the current time (s).
    /// The first time a key is seen its smoothed score starts at its raw score.
    /// </summary>
    public SelectionChange Update(IReadOnlyList<TKey> keys, IReadOnlyList<float> raw, float dt, double t)
    {
        float alpha = HeadSignalMath.EmaAlpha(dt, Smoothing);
        seen.Clear();
        Best = null;
        BestScore = 0f;
        for (int i = 0; i < keys.Count; i++)
        {
            TKey key = keys[i];
            if (key == null) continue;
            float value = Mathf.Clamp01(raw[i]);
            float s = smoothed.TryGetValue(key, out float old) ? Mathf.Lerp(old, value, alpha) : value;
            smoothed[key] = s;
            seen.Add(key);
            if (Best == null || s > BestScore) { Best = key; BestScore = s; }
        }
        forget.Clear();
        foreach (TKey key in smoothed.Keys)
            if (!seen.Contains(key)) forget.Add(key);
        foreach (TKey key in forget) smoothed.Remove(key);

        // Current target removed from the scene.
        if (Current != null && !seen.Contains(Current))
            return Change(null, SelectionChange.Released, t);

        if (Current != null) CurrentDwell += dt;
        bool coolingDown = t - lastChange < Cooldown;

        if (Current == null)
        {
            if (Best == null || BestScore < Threshold) { ClearCandidate(); return SelectionChange.None; }
            Track(Best, dt);
            if (candidateTime >= MinimumDwell && !coolingDown) return Change(Best, SelectionChange.Selected, t);
            return SelectionChange.None;
        }

        // Release when the current target stays below the threshold.
        float current = CurrentScore;
        belowTime = current < Threshold ? belowTime + dt : 0f;

        bool challenger = Best != null && Best != Current && BestScore >= Threshold && BestScore >= current + SwitchMargin;
        if (challenger)
        {
            Track(Best, dt);
            if (candidateTime >= MinimumDwell && !coolingDown) return Change(Best, SelectionChange.Switched, t);
        }
        else ClearCandidate();

        if (belowTime >= ReleaseSeconds && !challenger) return Change(null, SelectionChange.Released, t);
        return SelectionChange.None;
    }

    private void Track(TKey key, float dt)
    {
        if (Candidate == key) candidateTime += dt;
        else
        {
            Candidate = key;
            candidateTime = 0f;
        }
    }

    private void ClearCandidate()
    {
        Candidate = null;
        candidateTime = 0f;
    }

    private SelectionChange Change(TKey next, SelectionChange kind, double t)
    {
        Previous = Current;
        Current = next;
        CurrentDwell = 0f;
        belowTime = 0f;
        lastChange = t;
        ClearCandidate();
        return kind;
    }
}
