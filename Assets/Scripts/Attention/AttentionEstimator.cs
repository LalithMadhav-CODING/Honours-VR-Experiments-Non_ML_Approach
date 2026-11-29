using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>Which terms feed the fusion: the experiment conditions E1–E3 (PLAN.md §5).</summary>
public enum FusionTerms
{
    /// <summary>E1: A = H.</summary>
    HeadOnly = 0,
    /// <summary>E2: A = (w_h·H + w_s·S) / (w_h + w_s).</summary>
    HeadSaliency = 1,
    /// <summary>E3: A = (w_h·H + w_s·S + w_b·B) / Σw.</summary>
    HeadSaliencyBehaviour = 2,
}

/// <summary>
/// What the player probably intends to do, kept separate from what they attend
/// to (PLAN.md §2). Until EEG (Milestone 6) it comes from interaction evidence
/// only: a recent use / attempt, or a hand reaching for the attended object.
/// </summary>
public struct IntentEstimate
{
    public AttentionTarget Target;
    /// <summary>"interact", "reach", or empty for none.</summary>
    public string Action;
    public float Confidence;
    /// <summary>"behaviour" now; "eeg" / "eeg+behaviour" from Milestone 6.</summary>
    public string Source;

    public bool HasIntent => Target != null && !string.IsNullOrEmpty(Action);
    public static IntentEstimate None => new IntentEstimate { Action = "", Source = "" };
}

/// <summary>
/// Milestone 4: fuses the head, saliency and behaviour signals into one score
/// per object and picks the attended object:
///
///   A_i = (w_h·H_i + w_s·S_i + w_b·B_i) / Σw     (terms left out by <see cref="terms"/>, or
///                                                 whose signal is missing, are dropped from Σw)
///
/// then <see cref="AttentionSelector{TKey}"/>: EMA smoothing, confidence threshold,
/// minimum dwell, switch margin (hysteresis), cooldown after a change, release
/// below the threshold.
///
/// Outputs: <see cref="EstimatedAttentionTarget"/> (also written as est_target /
/// est_conf, replacing the head-only estimate) and <see cref="EstimatedIntent"/>.
///
/// Logged columns: est_attention_target, est_attention_conf, est_attention_dwell,
/// est_A_top, est_A_candidate, est_intent_target, est_intent_action, est_intent_conf,
/// then per target est_A_ (smoothed) and est_Araw_. Events: attention_select:&lt;id&gt;,
/// attention_switch:&lt;from&gt;&gt;&lt;to&gt;, attention_release:&lt;id&gt;, intent:&lt;action&gt;:&lt;id&gt;
/// (intent:none when it ends), and fusion_config:… at recording start.
/// </summary>
[DefaultExecutionOrder(9300)] // after the three signals, before the debug view (9500) and SessionLogger (10000)
[DisallowMultipleComponent]
public class AttentionEstimator : MonoBehaviour, ISessionLogColumns
{
    [Header("Fusion")]
    [Tooltip("Terms used: HeadOnly = E1, HeadSaliency = E2, HeadSaliencyBehaviour = E3. " +
             "All signals are logged whatever is chosen, so other combinations can be scored offline.")]
    public FusionTerms terms = FusionTerms.HeadSaliencyBehaviour;
    [Tooltip("Hand-set starting weights, head-dominant. Normalised over the terms in use.")]
    [Min(0f)] public float headWeight = 0.6f;
    [Min(0f)] public float saliencyWeight = 0.2f;
    [Min(0f)] public float behaviourWeight = 0.2f;

    [Header("Selection")]
    [Tooltip("Time constant (s) of the per-object score smoothing (EMA).")]
    [Min(0f)] public float smoothing = 0.15f;
    [Tooltip("Lowest smoothed A that can be selected.")]
    [Range(0f, 1f)] public float confidenceThreshold = 0.25f;
    [Tooltip("A new target must lead for this long (s) before it is selected.")]
    [Min(0f)] public float minimumDwell = 0.15f;
    [Tooltip("A challenger must beat the current target's smoothed A by this much (hysteresis).")]
    [Range(0f, 1f)] public float switchMargin = 0.10f;
    [Tooltip("No new selection for this long (s) after a change.")]
    [Min(0f)] public float switchCooldown = 0.30f;
    [Tooltip("The current target is dropped after this long (s) below the threshold.")]
    [Min(0f)] public float releaseSeconds = 0.30f;

    [Header("Intent (placeholder until EEG, Milestone 6)")]
    [Tooltip("A use or attempt on the attended object within this many seconds is an 'interact' intent.")]
    [Min(0f)] public float interactWindow = 1f;
    [Tooltip("Hand cue of the attended object at or above this is a 'reach' intent.")]
    [Range(0f, 1f)] public float reachThreshold = 0.6f;

    [Header("Signals (empty: found on this object, else the scene's instance)")]
    public HeadSignal headSignal;
    public SaliencySignal saliencySignal;
    public BehaviourSignal behaviourSignal;
    [Tooltip("Write the attended object as est_target / est_conf (replaces the head-only estimate).")]
    public bool reportAsEstimate = true;

    /// <summary>Per-target fusion result.</summary>
    public sealed class TargetState
    {
        public AttentionTarget Target;
        public string Id;
        public string ColumnId;
        public float H, S, B;
        /// <summary>Fused score this frame, before smoothing.</summary>
        public float RawA;
        /// <summary>Smoothed score used for selection.</summary>
        public float A;
    }

    public static AttentionEstimator Instance { get; private set; }

    /// <summary>The object the player is probably attending to, or null.</summary>
    public AttentionTarget EstimatedAttentionTarget => selector.Current?.Target;
    /// <summary>Smoothed A of the attended object (0 without one).</summary>
    public float AttentionConfidence => selector.CurrentScore;
    /// <summary>Seconds the attended object has been selected.</summary>
    public float AttentionDwell => selector.Current != null ? selector.CurrentDwell : 0f;
    public IntentEstimate EstimatedIntent { get; private set; } = IntentEstimate.None;
    public IReadOnlyList<TargetState> States => states;
    public TargetState Current => selector.Current;
    /// <summary>Highest smoothed A this frame (may not be selected yet).</summary>
    public TargetState Best => selector.Best;
    public TargetState Candidate => selector.Candidate;
    /// <summary>Weights actually applied this frame (0 for terms not used), summing to 1.</summary>
    public Vector3 EffectiveWeights { get; private set; }

    private readonly AttentionSelector<TargetState> selector = new AttentionSelector<TargetState>();
    private readonly List<TargetState> states = new List<TargetState>();
    private readonly Dictionary<AttentionTarget, TargetState> byTarget = new Dictionary<AttentionTarget, TargetState>();
    private readonly List<TargetState> keys = new List<TargetState>();
    private readonly List<float> raw = new List<float>();
    private readonly List<TargetState> loggedStates = new List<TargetState>();
    private readonly List<string> loggedColumns = new List<string>();
    private readonly HashSet<string> usedIds = new HashSet<string>();

    private bool havePrevious;
    private double previousTime;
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
    }

    private void LateUpdate() => Evaluate(Time.unscaledTimeAsDouble);

    /// <summary>Forget the selection and smoothed scores.</summary>
    public void ResetTracking()
    {
        selector.Reset();
        havePrevious = false;
        EstimatedIntent = IntentEstimate.None;
    }

    private void ResolveSignals()
    {
        // No '??': a missing component is a Unity "fake null" in the editor.
        if (headSignal == null) headSignal = GetComponent<HeadSignal>();
        if (headSignal == null) headSignal = HeadSignal.Instance;
        if (saliencySignal == null) saliencySignal = GetComponent<SaliencySignal>();
        if (saliencySignal == null) saliencySignal = SaliencySignal.Instance;
        if (behaviourSignal == null) behaviourSignal = GetComponent<BehaviourSignal>();
        if (behaviourSignal == null) behaviourSignal = BehaviourSignal.Instance;
    }

    // ---------------- core ----------------

    /// <summary>
    /// Fuses the signals' current values and updates the selection at time t
    /// (s). Run after the signals have evaluated this frame. Public so tests can drive it.
    /// </summary>
    public void Evaluate(double t)
    {
        ResolveSignals();
        float dt = havePrevious && t > previousTime ? (float)(t - previousTime) : 0f;
        previousTime = t;
        havePrevious = true;

        SyncTargets();
        Vector3 w = Weights();
        EffectiveWeights = w;

        keys.Clear();
        raw.Clear();
        foreach (TargetState s in states)
        {
            HeadSignal.TargetState h = headSignal != null ? headSignal.Get(s.Target) : null;
            SaliencySignal.TargetState sal = saliencySignal != null ? saliencySignal.Get(s.Target) : null;
            BehaviourSignal.TargetState b = behaviourSignal != null ? behaviourSignal.Get(s.Target) : null;
            s.H = h != null ? h.H : 0f;
            s.S = sal != null ? sal.S : 0f;
            s.B = b != null ? b.B : 0f;
            s.RawA = w.x * s.H + w.y * s.S + w.z * s.B;
            keys.Add(s);
            raw.Add(s.RawA);
        }

        selector.Smoothing = smoothing;
        selector.Threshold = confidenceThreshold;
        selector.MinimumDwell = minimumDwell;
        selector.SwitchMargin = switchMargin;
        selector.Cooldown = switchCooldown;
        selector.ReleaseSeconds = releaseSeconds;
        SelectionChange change = selector.Update(keys, raw, dt, t);
        foreach (TargetState s in states) s.A = selector.Smoothed(s);
        LogChange(change);

        UpdateIntent();

        if (reportAsEstimate)
        {
            AttentionTarget target = EstimatedAttentionTarget;
            SessionLogger.SetEstimate(target != null ? Current.Id : "", AttentionConfidence);
        }
    }

    /// <summary>Weights (h, s, b) after dropping unused / missing terms, normalised to sum to 1.</summary>
    public Vector3 Weights()
    {
        float h = headSignal != null ? Mathf.Max(0f, headWeight) : 0f;
        float s = terms != FusionTerms.HeadOnly && saliencySignal != null ? Mathf.Max(0f, saliencyWeight) : 0f;
        float b = terms == FusionTerms.HeadSaliencyBehaviour && behaviourSignal != null ? Mathf.Max(0f, behaviourWeight) : 0f;
        float sum = h + s + b;
        return sum > 0f ? new Vector3(h, s, b) / sum : Vector3.zero;
    }

    private void LogChange(SelectionChange change)
    {
        switch (change)
        {
            case SelectionChange.Selected:
                SessionLogger.LogEvent("attention_select:" + selector.Current.Id);
                break;
            case SelectionChange.Switched:
                SessionLogger.LogEvent("attention_switch:" + selector.Previous.Id + ">" + selector.Current.Id);
                break;
            case SelectionChange.Released:
                SessionLogger.LogEvent("attention_release:" + (selector.Previous != null ? selector.Previous.Id : ""));
                break;
        }
    }

    private void UpdateIntent()
    {
        IntentEstimate previous = EstimatedIntent;
        IntentEstimate next = IntentEstimate.None;
        AttentionTarget target = EstimatedAttentionTarget;
        BehaviourSignal.TargetState b = behaviourSignal != null ? behaviourSignal.Get(target) : null;
        if (target != null && b != null)
        {
            float sinceUse = Mathf.Min(behaviourSignal.SecondsSince(target, InteractionKind.Used),
                                       behaviourSignal.SecondsSince(target, InteractionKind.Attempted));
            if (sinceUse <= interactWindow)
                next = new IntentEstimate { Target = target, Action = "interact", Confidence = Mathf.Max(b.History, b.Hand), Source = "behaviour" };
            else if (b.Hand >= reachThreshold)
                next = new IntentEstimate { Target = target, Action = "reach", Confidence = b.Hand, Source = "behaviour" };
        }
        EstimatedIntent = next;

        bool changed = previous.Target != next.Target || previous.Action != next.Action;
        if (!changed) return;
        SessionLogger.LogEvent(next.HasIntent ? "intent:" + next.Action + ":" + next.Target.Id : "intent:none");
    }

    // Keep one state per enabled target, in registration order.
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

    public static string TermsName(FusionTerms t) =>
        t == FusionTerms.HeadOnly ? "H" : t == FusionTerms.HeadSaliency ? "H+S" : "H+S+B";

    /// <summary>One-line description of the settings, as logged at recording start.</summary>
    public string ConfigSummary()
    {
        ResolveSignals();
        Vector3 w = Weights();
        return string.Format(Inv,
            "fusion_config:terms={0};weights(h/s/b)={1:0.###}/{2:0.###}/{3:0.###};ema={4:0.###}s;threshold={5:0.###};" +
            "min_dwell={6:0.###}s;margin={7:0.###};cooldown={8:0.###}s;release={9:0.###}s;" +
            "intent_window={10:0.##}s;intent_reach={11:0.##}",
            TermsName(terms), w.x, w.y, w.z, smoothing, confidenceThreshold, minimumDwell, switchMargin,
            switchCooldown, releaseSeconds, interactWindow, reachThreshold);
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
            loggedColumns.Add("est_attention_target");
            loggedColumns.Add("est_attention_conf");
            loggedColumns.Add("est_attention_dwell");
            loggedColumns.Add("est_A_top");
            loggedColumns.Add("est_A_candidate");
            loggedColumns.Add("est_intent_target");
            loggedColumns.Add("est_intent_action");
            loggedColumns.Add("est_intent_conf");
            foreach (TargetState s in loggedStates)
            {
                loggedColumns.Add("est_A_" + s.ColumnId);
                loggedColumns.Add("est_Araw_" + s.ColumnId);
            }
            SessionLogger.LogEvent(ConfigSummary());
            return loggedColumns;
        }
    }

    public void WriteValues(SessionLogRow row)
    {
        TargetState current = selector.Current;
        row.Add(current != null ? current.Id : "");
        row.Add(AttentionConfidence);
        row.Add(AttentionDwell);
        row.Add(selector.Best != null ? selector.Best.Id : "");
        row.Add(selector.Candidate != null ? selector.Candidate.Id : "");
        IntentEstimate intent = EstimatedIntent;
        row.Add(intent.HasIntent ? intent.Target.Id : "");
        row.Add(intent.HasIntent ? intent.Action : "");
        row.Add(intent.HasIntent ? intent.Confidence : 0f);
        foreach (TargetState s in loggedStates)
        {
            if (s.Target == null || !states.Contains(s))
            {
                row.AddBlank(2);
                continue;
            }
            row.Add(s.A);
            row.Add(s.RawA);
        }
    }
}
