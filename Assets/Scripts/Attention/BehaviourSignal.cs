using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using XRController = UnityEngine.InputSystem.XR.XRController;

/// <summary>Kinds of interaction evidence fed into the behaviour signal's history cue.</summary>
public enum InteractionKind
{
    /// <summary>The game selected the object (e.g. an action was carried out on it).</summary>
    Selected = 0,
    /// <summary>The player tried to interact but could not (out of reach, locked…).</summary>
    Attempted = 1,
    /// <summary>The player used / touched / grabbed the object.</summary>
    Used = 2,
}

/// <summary>
/// Milestone 4: the behaviour signal B_i of every <see cref="AttentionTarget"/>,
/// from four cues, each in [0, 1] (see <see cref="BehaviourMath"/>):
///
///  ray      controller pointing ray within <see cref="rayConeHalfAngle"/> of the object (low weight:
///           people rarely point at what they look at unless they mean to act)
///  hand     a hand near the object (within <see cref="reachDistance"/>) or moving towards it
///  walk     walking towards the object (horizontal head velocity, room-scale or locomotion)
///  history  recent interactions with it: used, attempted (repeats add up), selected by the game;
///           reported with <see cref="ReportInteraction"/>, decaying with <see cref="historyDecay"/>
///
///  B_i = (w_ray·ray + w_hand·hand + w_walk·walk + w_history·history) / Σw
///
/// Hands are the controllers' poses (pointer pose for the ray when the device
/// has one, else grip), converted to world space through the camera's parent.
///
/// Logged columns: est_B_top, est_B_walk_speed, then per target est_B_,
/// est_B_ray_, est_B_hand_, est_B_walk_, est_B_history_. Interactions are
/// logged as events interaction:&lt;kind&gt;:&lt;id&gt;[:&lt;source&gt;]; settings as
/// behaviour_config:… at recording start.
/// </summary>
[DefaultExecutionOrder(9200)] // after HeadSignal (9000) and SaliencySignal (9100), before AttentionEstimator (9300)
[DisallowMultipleComponent]
public class BehaviourSignal : MonoBehaviour, ISessionLogColumns
{
    [Header("Weights (normalised to sum to 1)")]
    [Min(0f)] public float rayWeight = 0.15f;
    [Min(0f)] public float handWeight = 0.45f;
    [Min(0f)] public float walkWeight = 0.10f;
    [Min(0f)] public float historyWeight = 0.30f;

    [Header("1. Controller ray")]
    [Tooltip("Half-angle (deg) of the cone around the controller's pointing direction.")]
    [Range(1f, 45f)] public float rayConeHalfAngle = 10f;
    [Tooltip("Objects further than this (m) from the controller get no ray score. 0 = no limit.")]
    public float rayMaxDistance = 10f;

    [Header("2. Hand approach")]
    [Tooltip("Hand-to-object distance (m, to its bounds) at which proximity reaches 0. Arm's length ≈ 0.6 m.")]
    [Min(0.01f)] public float reachDistance = 0.45f;
    [Tooltip("Beyond this distance (m) moving a hand towards an object no longer counts.")]
    [Min(0.01f)] public float approachRange = 1.2f;
    [Tooltip("Closing speed (m/s) that gives a closing score of 0.63.")]
    [Min(0.01f)] public float approachReferenceSpeed = 0.3f;
    [Tooltip("Time constant (s) of the closing-speed smoothing.")]
    [Min(0f)] public float approachSmoothing = 0.1f;

    [Header("3. Walking direction")]
    [Tooltip("Half-angle (deg) around the walking direction.")]
    [Range(5f, 90f)] public float walkConeHalfAngle = 30f;
    [Tooltip("Below this horizontal head speed (m/s) the player is not walking (leaning, sway).")]
    [Min(0f)] public float walkMinSpeed = 0.25f;
    [Tooltip("At this speed (m/s) and above the walk cue is at full strength.")]
    [Min(0.01f)] public float walkFullSpeed = 0.8f;
    [Tooltip("Time constant (s) of the walking-velocity smoothing.")]
    [Min(0f)] public float walkSmoothing = 0.3f;
    [Tooltip("Objects further than this (m) get no walk score. 0 = no limit.")]
    public float walkMaxDistance = 10f;

    [Header("4. Interaction history")]
    [Tooltip("Decay time constant (s): how long an interaction keeps counting.")]
    [Min(0.1f)] public float historyDecay = 4f;
    [Range(0f, 1f)] public float usedWeight = 1f;
    [Range(0f, 1f)] public float attemptedWeight = 0.6f;
    [Range(0f, 1f)] public float selectedWeight = 0.8f;

    [Header("Input")]
    [Tooltip("Head transform. Empty: the MainCamera.")]
    public Transform head;
    [Tooltip("Read the controllers from the Input System. Off: only Evaluate() with explicit hands (tests).")]
    public bool readControllers = true;

    /// <summary>One controller this frame, in world space.</summary>
    public struct HandSample
    {
        public bool Tracked;
        public Vector3 Position;
        /// <summary>Pointing ray origin and direction (pointer pose, else grip forward).</summary>
        public Vector3 RayOrigin;
        public Vector3 RayDirection;

        public static HandSample Untracked => new HandSample();

        public static HandSample At(Vector3 position, Vector3 pointing) => new HandSample
        {
            Tracked = true, Position = position, RayOrigin = position,
            RayDirection = pointing.sqrMagnitude > 0f ? pointing.normalized : Vector3.forward,
        };
    }

    /// <summary>Per-target result, updated every frame.</summary>
    public sealed class TargetState
    {
        public AttentionTarget Target;
        public string Id;
        public string ColumnId;

        public float Ray;
        public float Hand;
        public float Walk;
        public float History;
        public float B;

        /// <summary>Distance (m) from the nearer tracked hand to the object's bounds; +∞ without hands.</summary>
        public float HandDistance = float.PositiveInfinity;
        /// <summary>Smoothed closing speed (m/s) of the hand that gives the hand score.</summary>
        public float ClosingSpeed;
        /// <summary>Number of interactions still counting in the history cue.</summary>
        public int RecentInteractions;

        internal readonly float[] PreviousDistance = { float.NaN, float.NaN };
        internal readonly float[] Closing = new float[2];
        internal readonly List<(double time, InteractionKind kind)> Events = new List<(double, InteractionKind)>();
    }

    public static BehaviourSignal Instance { get; private set; }

    public IReadOnlyList<TargetState> States => states;
    /// <summary>Target with the highest B (above 0), or null.</summary>
    public TargetState Strongest { get; private set; }
    /// <summary>Smoothed horizontal head velocity (m/s, world).</summary>
    public Vector3 WalkVelocity { get; private set; }
    public HandSample LeftHand { get; private set; }
    public HandSample RightHand { get; private set; }

    private readonly List<TargetState> states = new List<TargetState>();
    private readonly Dictionary<AttentionTarget, TargetState> byTarget = new Dictionary<AttentionTarget, TargetState>();
    private readonly List<TargetState> loggedStates = new List<TargetState>();
    private readonly List<string> loggedColumns = new List<string>();
    private readonly HashSet<string> usedIds = new HashSet<string>();

    private bool havePrevious;
    private double previousTime;
    private Vector3 previousHead;
    private double lastEvaluation;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const float TeleportSpeed = 5f; // m/s: faster changes are jumps (tracking glitch, locomotion snap)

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

    private void LateUpdate()
    {
        if (head == null)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            head = cam.transform;
        }
        HandSample left = readControllers ? ReadController(XRController.leftHand, head.parent) : HandSample.Untracked;
        HandSample right = readControllers ? ReadController(XRController.rightHand, head.parent) : HandSample.Untracked;
        Evaluate(head.position, head.rotation, left, right, Time.unscaledTimeAsDouble);
    }

    /// <summary>Forget velocities and interaction history (e.g. between participants).</summary>
    public void ResetTracking()
    {
        havePrevious = false;
        WalkVelocity = Vector3.zero;
        foreach (TargetState s in states)
        {
            s.PreviousDistance[0] = s.PreviousDistance[1] = float.NaN;
            s.Closing[0] = s.Closing[1] = 0f;
            s.Events.Clear();
        }
    }

    /// <summary>
    /// Pose of an Input System XR controller in world space. Device poses are in
    /// tracking space; <paramref name="trackingSpace"/> (the camera's parent) is that space.
    /// </summary>
    public static HandSample ReadController(XRController controller, Transform trackingSpace)
    {
        if (controller == null || !controller.added || !controller.isTracked.isPressed) return HandSample.Untracked;
        Vector3 grip = controller.devicePosition.ReadValue();
        Quaternion gripRotation = controller.deviceRotation.ReadValue();
        Vector3 rayOrigin = grip;
        Quaternion rayRotation = gripRotation;
        // Oculus Touch (OpenXR) has a separate aim pose; the grip pose points down the handle.
        if (controller.TryGetChildControl("pointerRotation") is QuaternionControl pr &&
            controller.TryGetChildControl("pointerPosition") is Vector3Control pp)
        {
            rayRotation = pr.ReadValue();
            rayOrigin = pp.ReadValue();
        }
        if (trackingSpace != null)
        {
            grip = trackingSpace.TransformPoint(grip);
            rayOrigin = trackingSpace.TransformPoint(rayOrigin);
            rayRotation = trackingSpace.rotation * rayRotation;
        }
        return new HandSample
        {
            Tracked = true, Position = grip, RayOrigin = rayOrigin, RayDirection = rayRotation * Vector3.forward,
        };
    }

    // ---------------- interaction history ----------------

    /// <summary>
    /// Game / interaction code reports that the player interacted with a target.
    /// Logged as interaction:&lt;kind&gt;:&lt;id&gt;[:&lt;source&gt;]. Does nothing without a BehaviourSignal.
    /// </summary>
    public static void ReportInteraction(AttentionTarget target, InteractionKind kind, string source = "")
    {
        if (Instance != null) Instance.RecordInteraction(target, kind, Time.unscaledTimeAsDouble, source);
    }

    /// <summary>Records an interaction at time t (same clock as Evaluate).</summary>
    public void RecordInteraction(AttentionTarget target, InteractionKind kind, double t, string source = "")
    {
        if (target == null) return;
        if (!byTarget.TryGetValue(target, out TargetState s))
        {
            SyncTargets();
            if (!byTarget.TryGetValue(target, out s)) return;
        }
        s.Events.Add((t, kind));
        string evt = "interaction:" + KindName(kind) + ":" + s.Id;
        if (!string.IsNullOrEmpty(source)) evt += ":" + source;
        SessionLogger.LogEvent(evt);
    }

    public static string KindName(InteractionKind kind) =>
        kind == InteractionKind.Used ? "used" : kind == InteractionKind.Attempted ? "attempted" : "selected";

    private float KindWeight(InteractionKind kind) =>
        kind == InteractionKind.Used ? usedWeight : kind == InteractionKind.Attempted ? attemptedWeight : selectedWeight;

    /// <summary>Seconds since the last interaction of this kind with the target (+∞: none recorded).</summary>
    public float SecondsSince(AttentionTarget target, InteractionKind kind)
    {
        if (target == null || !byTarget.TryGetValue(target, out TargetState s)) return float.PositiveInfinity;
        for (int i = s.Events.Count - 1; i >= 0; i--)
            if (s.Events[i].kind == kind) return (float)(lastEvaluation - s.Events[i].time);
        return float.PositiveInfinity;
    }

    // ---------------- core ----------------

    /// <summary>
    /// Scores every target for a head pose, two hands and time t (seconds).
    /// Called from LateUpdate; public so tests and offline tools can drive it.
    /// </summary>
    public void Evaluate(Vector3 headPosition, Quaternion headRotation, HandSample left, HandSample right, double t)
    {
        float dt = havePrevious && t > previousTime ? (float)(t - previousTime) : 0f;
        if (dt > 0f)
        {
            Vector3 v = (headPosition - previousHead) / dt;
            v.y = 0f;
            if (v.magnitude > TeleportSpeed) v = WalkVelocity; // a jump, not walking
            WalkVelocity = Vector3.Lerp(WalkVelocity, v, HeadSignalMath.EmaAlpha(dt, walkSmoothing));
        }
        previousHead = headPosition;
        previousTime = t;
        havePrevious = true;
        lastEvaluation = t;
        LeftHand = left;
        RightHand = right;

        SyncTargets();

        float sum = Mathf.Max(0f, rayWeight) + Mathf.Max(0f, handWeight) + Mathf.Max(0f, walkWeight) + Mathf.Max(0f, historyWeight);
        TargetState best = null;
        foreach (TargetState s in states)
        {
            AttentionTarget target = s.Target;
            Bounds bounds = target.WorldBounds;
            Vector3 centre = target.AimPoint;
            float radius = target.Radius;

            s.Ray = Mathf.Max(RayFor(left, centre, radius), RayFor(right, centre, radius));

            s.Hand = 0f;
            s.HandDistance = float.PositiveInfinity;
            s.ClosingSpeed = 0f;
            UpdateHand(s, 0, left, bounds, dt);
            UpdateHand(s, 1, right, bounds, dt);

            Vector3 toTarget = centre - headPosition;
            bool walkInRange = walkMaxDistance <= 0f || toTarget.magnitude <= walkMaxDistance;
            s.Walk = walkInRange
                ? BehaviourMath.WalkScore(WalkVelocity, toTarget, walkConeHalfAngle, walkMinSpeed, walkFullSpeed)
                : 0f;

            s.History = History(s, t);

            s.B = sum > 0f
                ? (Mathf.Max(0f, rayWeight) * s.Ray + Mathf.Max(0f, handWeight) * s.Hand +
                   Mathf.Max(0f, walkWeight) * s.Walk + Mathf.Max(0f, historyWeight) * s.History) / sum
                : 0f;
            if (s.B > 0f && (best == null || s.B > best.B)) best = s;
        }
        Strongest = best;
    }

    private float RayFor(HandSample hand, Vector3 centre, float radius)
    {
        if (!hand.Tracked) return 0f;
        if (rayMaxDistance > 0f && Vector3.Distance(hand.RayOrigin, centre) - radius > rayMaxDistance) return 0f;
        return BehaviourMath.RayScore(hand.RayOrigin, hand.RayDirection, centre, radius, rayConeHalfAngle);
    }

    private void UpdateHand(TargetState s, int index, HandSample hand, Bounds bounds, float dt)
    {
        if (!hand.Tracked)
        {
            s.PreviousDistance[index] = float.NaN;
            s.Closing[index] = 0f;
            return;
        }
        float d = Mathf.Sqrt(bounds.SqrDistance(hand.Position));
        float previous = s.PreviousDistance[index];
        if (dt > 0f && !float.IsNaN(previous))
        {
            float closing = (previous - d) / dt;
            if (Mathf.Abs(closing) <= TeleportSpeed)
                s.Closing[index] = Mathf.Lerp(s.Closing[index], closing, HeadSignalMath.EmaAlpha(dt, approachSmoothing));
        }
        s.PreviousDistance[index] = d;

        float score = BehaviourMath.HandScore(d, s.Closing[index], reachDistance, approachRange, approachReferenceSpeed);
        if (d < s.HandDistance) s.HandDistance = d;
        if (score >= s.Hand)
        {
            s.Hand = score;
            s.ClosingSpeed = s.Closing[index];
        }
    }

    private float History(TargetState s, double t)
    {
        // Forget interactions that no longer count (< 1 % left).
        double horizon = historyDecay * 4.6;
        s.Events.RemoveAll(e => t - e.time > horizon);
        float h = 0f;
        foreach ((double time, InteractionKind kind) in s.Events)
            h = BehaviourMath.CombineAny(h, BehaviourMath.Recency((float)(t - time), historyDecay, KindWeight(kind)));
        s.RecentInteractions = s.Events.Count;
        return h;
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
        if (Strongest != null && !states.Contains(Strongest)) Strongest = null;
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

    /// <summary>One-line description of the settings, as logged at recording start.</summary>
    public string ConfigSummary()
    {
        float sum = Mathf.Max(0f, rayWeight) + Mathf.Max(0f, handWeight) + Mathf.Max(0f, walkWeight) + Mathf.Max(0f, historyWeight);
        float N(float w) => sum > 0f ? Mathf.Max(0f, w) / sum : 0f;
        return string.Format(Inv,
            "behaviour_config:weights(ray/hand/walk/history)={0:0.###}/{1:0.###}/{2:0.###}/{3:0.###};" +
            "ray_cone={4:0.#}deg;reach={5:0.##}m;approach_range={6:0.##}m;approach_ref={7:0.##}m/s;" +
            "walk_cone={8:0.#}deg;walk_speed={9:0.##}-{10:0.##}m/s;history_decay={11:0.##}s;" +
            "history_w(used/attempted/selected)={12:0.##}/{13:0.##}/{14:0.##}",
            N(rayWeight), N(handWeight), N(walkWeight), N(historyWeight),
            rayConeHalfAngle, reachDistance, approachRange, approachReferenceSpeed,
            walkConeHalfAngle, walkMinSpeed, walkFullSpeed, historyDecay, usedWeight, attemptedWeight, selectedWeight);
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
            loggedColumns.Add("est_B_top");
            loggedColumns.Add("est_B_walk_speed");
            foreach (TargetState s in loggedStates)
            {
                loggedColumns.Add("est_B_" + s.ColumnId);
                loggedColumns.Add("est_B_ray_" + s.ColumnId);
                loggedColumns.Add("est_B_hand_" + s.ColumnId);
                loggedColumns.Add("est_B_walk_" + s.ColumnId);
                loggedColumns.Add("est_B_history_" + s.ColumnId);
            }
            SessionLogger.LogEvent(ConfigSummary());
            return loggedColumns;
        }
    }

    public void WriteValues(SessionLogRow row)
    {
        row.Add(Strongest != null ? Strongest.Id : "");
        row.Add(WalkVelocity.magnitude);
        foreach (TargetState s in loggedStates)
        {
            if (s.Target == null || !states.Contains(s))
            {
                row.AddBlank(5);
                continue;
            }
            row.Add(s.B);
            row.Add(s.Ray);
            row.Add(s.Hand);
            row.Add(s.Walk);
            row.Add(s.History);
        }
    }
}
