using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Milestone 2: the head signal H_i for every <see cref="AttentionTarget"/>.
///
/// Each frame, for each target: the angle from head forward to the target
/// (less its angular size), whether it is within the attention cone, in range
/// and not hidden behind other objects, and how long it has stayed in the cone
/// (dwell). H_i = alignment × head-stability; see <see cref="HeadSignalMath"/>.
///
/// The target with the highest H is the head target. With
/// <see cref="reportAsEstimate"/> it is also written as est_target / est_conf,
/// which makes this component the head-only estimator of experiment E1.
///
/// Logged columns (when a SessionLogger records): est_head_speed,
/// est_head_target, est_head_target_dwell, then est_H_, est_theta_ and
/// est_dwell_ for each target present when the recording started.
/// </summary>
[DefaultExecutionOrder(9000)] // after head tracking, before SessionLogger (10000)
[DisallowMultipleComponent]
public class HeadSignal : MonoBehaviour, ISessionLogColumns
{
    [Header("Attention cone")]
    [Tooltip("Half-angle of the cone around head forward, degrees. Head direction is typically " +
             "within 10–15° of where the eyes look.")]
    [Range(1f, 60f)] public float coneHalfAngle = 15f;
    [Tooltip("Targets further than this (metres, to their surface) are ignored. 0 = no limit.")]
    public float maxDistance = 10f;
    [Tooltip("Subtract each target's angular radius, so pointing anywhere at a large or near object counts.")]
    public bool useAngularSize = true;
    [Tooltip("Targets fully hidden behind other colliders score 0.")]
    public bool checkOcclusion = true;
    public LayerMask occlusionMask = ~0;

    [Header("Head stability")]
    [Tooltip("At or below this head speed (deg/s) H is not reduced.")]
    public float slowSpeed = 10f;
    [Tooltip("At or above this head speed (deg/s) H is multiplied by Moving Floor.")]
    public float fastSpeed = 120f;
    [Tooltip("Weight while the head moves fast (0 = ignore targets during head turns).")]
    [Range(0f, 1f)] public float movingFloor = 0.5f;
    [Tooltip("Time constant (s) of the head-speed smoothing.")]
    public float speedSmoothing = 0.1f;

    [Header("Output")]
    [Tooltip("Lowest H that can make a target the head target.")]
    [Range(0f, 1f)] public float minimumH = 0.01f;
    [Tooltip("Write the head target as est_target / est_conf (head-only estimator, experiment E1).")]
    public bool reportAsEstimate = true;
    [Tooltip("Head transform. Empty: the MainCamera.")]
    public Transform head;

    /// <summary>Per-target result, updated every frame.</summary>
    public sealed class TargetState
    {
        public AttentionTarget Target;
        public string Id;
        public string ColumnId;
        /// <summary>Angle from head forward to the target centre (deg).</summary>
        public float Angle;
        /// <summary>Angle minus angular radius (deg); 0 while the head ray is on the target.</summary>
        public float EffectiveAngle;
        /// <summary>Distance from the head to the target's surface (m).</summary>
        public float Distance;
        public bool InRange;
        public bool Occluded;
        public bool InCone;
        public float Alignment;
        public float H;
        /// <summary>Seconds continuously in the cone (resets when it leaves).</summary>
        public float Dwell;
    }

    public static HeadSignal Instance { get; private set; }

    public IReadOnlyList<TargetState> States => states;
    /// <summary>Smoothed head angular speed (deg/s).</summary>
    public float HeadSpeed { get; private set; }
    public float RawHeadSpeed { get; private set; }
    /// <summary>Stability weight applied to every H this frame.</summary>
    public float StabilityWeight { get; private set; } = 1f;
    /// <summary>Target with the highest H (at least minimumH), or null.</summary>
    public TargetState HeadTarget { get; private set; }
    /// <summary>Seconds the current head target has continuously been the head target.</summary>
    public float HeadTargetDwell { get; private set; }
    public Vector3 HeadPosition { get; private set; }
    public Vector3 HeadForward { get; private set; } = Vector3.forward;

    private readonly List<TargetState> states = new List<TargetState>();
    private readonly Dictionary<AttentionTarget, TargetState> byTarget = new Dictionary<AttentionTarget, TargetState>();
    private readonly List<TargetState> loggedStates = new List<TargetState>();
    private readonly List<string> loggedColumns = new List<string>();
    private readonly HashSet<string> usedIds = new HashSet<string>();

    private bool havePrevious;
    private Quaternion previousRotation;
    private double previousTime;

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
        Evaluate(head.position, head.rotation, Time.unscaledTimeAsDouble);
    }

    /// <summary>Restart speed and dwell tracking (e.g. after a teleport).</summary>
    public void ResetTracking()
    {
        havePrevious = false;
        HeadSpeed = RawHeadSpeed = 0f;
        HeadTarget = null;
        HeadTargetDwell = 0f;
        foreach (TargetState s in states) s.Dwell = 0f;
    }

    // ---------------- core ----------------

    /// <summary>
    /// Scores every target for a head pose at time t (seconds). Called from
    /// LateUpdate; public so tests and offline tools can drive it directly.
    /// </summary>
    public void Evaluate(Vector3 headPosition, Quaternion headRotation, double t)
    {
        float dt = havePrevious && t > previousTime ? (float)(t - previousTime) : 0f;
        if (dt > 0f)
        {
            RawHeadSpeed = HeadSignalMath.AngularVelocity(previousRotation, headRotation, dt).magnitude;
            HeadSpeed = Mathf.Lerp(HeadSpeed, RawHeadSpeed, HeadSignalMath.EmaAlpha(dt, speedSmoothing));
        }
        previousRotation = headRotation;
        previousTime = t;
        havePrevious = true;

        StabilityWeight = HeadSignalMath.Stability(HeadSpeed, slowSpeed, fastSpeed, movingFloor);
        HeadPosition = headPosition;
        HeadForward = headRotation * Vector3.forward;
        Vector3 up = headRotation * Vector3.up;
        Vector3 right = headRotation * Vector3.right;

        SyncTargets();

        TargetState best = null;
        foreach (TargetState s in states)
        {
            Score(s, headPosition, HeadForward, up, right);
            s.Dwell = s.InCone ? s.Dwell + dt : 0f;
            if (s.H < minimumH || s.H <= 0f) continue;
            if (best == null || s.H > best.H || (Mathf.Approximately(s.H, best.H) && s.Angle < best.Angle))
                best = s;
        }

        HeadTargetDwell = best != null && best == HeadTarget ? HeadTargetDwell + dt : 0f;
        HeadTarget = best;

        if (reportAsEstimate)
            SessionLogger.SetEstimate(best != null ? best.Id : "", best != null ? best.H : 0f);
    }

    private void Score(TargetState s, Vector3 headPos, Vector3 forward, Vector3 up, Vector3 right)
    {
        AttentionTarget target = s.Target;
        Vector3 centre = target.AimPoint;
        float radius = target.Radius;
        float centreDistance = Vector3.Distance(headPos, centre);

        s.Angle = HeadSignalMath.AngleTo(headPos, forward, centre);
        float rho = useAngularSize ? HeadSignalMath.AngularRadius(radius, centreDistance) : 0f;
        s.EffectiveAngle = HeadSignalMath.EffectiveAngle(s.Angle, rho);
        s.Distance = Mathf.Max(0f, centreDistance - radius);
        s.InRange = maxDistance <= 0f || s.Distance <= maxDistance;

        float alignment = s.InRange ? HeadSignalMath.Alignment(s.EffectiveAngle, coneHalfAngle) : 0f;
        // Occlusion rays only for targets that could score.
        s.Occluded = alignment > 0f && checkOcclusion && IsOccluded(target, headPos, centre, radius, up, right);
        s.InCone = alignment > 0f && !s.Occluded;
        s.Alignment = s.InCone ? alignment : 0f;
        s.H = s.Alignment * StabilityWeight;
    }

    // Visible if a ray from the head reaches the target at its centre or at
    // any of four points around it (so a half-hidden target still counts).
    private bool IsOccluded(AttentionTarget target, Vector3 headPos, Vector3 centre, float radius, Vector3 up, Vector3 right)
    {
        float r = radius * 0.7f;
        if (RayReaches(target, headPos, centre)) return false;
        if (r <= 0f) return true;
        return !(RayReaches(target, headPos, centre + up * r) ||
                 RayReaches(target, headPos, centre - up * r) ||
                 RayReaches(target, headPos, centre + right * r) ||
                 RayReaches(target, headPos, centre - right * r));
    }

    private bool RayReaches(AttentionTarget target, Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        float length = d.magnitude;
        if (length < 1e-4f) return true;
        if (!Physics.Raycast(from, d / length, out RaycastHit hit, length + 0.01f, occlusionMask, QueryTriggerInteraction.Ignore))
            return true; // nothing in the way (target has no collider, or ray passes the edge)
        return target.Owns(hit.collider);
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
        // Forget destroyed / disabled targets.
        var gone = new List<AttentionTarget>();
        foreach (AttentionTarget key in byTarget.Keys)
            if (key == null || !next.Contains(byTarget[key])) gone.Add(key);
        foreach (AttentionTarget key in gone) byTarget.Remove(key);

        states.Clear();
        states.AddRange(next);
        if (HeadTarget != null && !states.Contains(HeadTarget)) HeadTarget = null;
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

    // ---------------- logging ----------------

    /// <summary>Read by SessionLogger when a recording starts; fixes the logged targets.</summary>
    public IReadOnlyList<string> ColumnNames
    {
        get
        {
            SyncTargets();
            loggedStates.Clear();
            loggedStates.AddRange(states);
            loggedColumns.Clear();
            loggedColumns.Add("est_head_speed");
            loggedColumns.Add("est_head_target");
            loggedColumns.Add("est_head_target_dwell");
            foreach (TargetState s in loggedStates)
            {
                loggedColumns.Add("est_H_" + s.ColumnId);
                loggedColumns.Add("est_theta_" + s.ColumnId);
                loggedColumns.Add("est_dwell_" + s.ColumnId);
            }
            return loggedColumns;
        }
    }

    public void WriteValues(SessionLogRow row)
    {
        row.Add(HeadSpeed);
        row.Add(HeadTarget != null ? HeadTarget.Id : "");
        row.Add(HeadTarget != null ? HeadTargetDwell : 0f);
        foreach (TargetState s in loggedStates)
        {
            if (s.Target == null || !states.Contains(s))
            {
                row.AddBlank(3); // target removed during the recording
                continue;
            }
            row.Add(s.H);
            row.Add(s.Angle);
            row.Add(s.Dwell);
        }
    }

    // ---------------- scene view ----------------

    private void OnDrawGizmos()
    {
        Transform h = head;
        if (h == null && Camera.main != null) h = Camera.main.transform;
        if (h == null) return;

        // Cone outline, 3 m long.
        const float length = 3f;
        Vector3 p = h.position;
        Vector3 f = h.forward;
        float radius = Mathf.Tan(coneHalfAngle * Mathf.Deg2Rad) * length;
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
        const int segments = 32;
        Vector3 prev = Vector3.zero;
        for (int i = 0; i <= segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            Vector3 rim = p + f * length + (h.right * Mathf.Cos(a) + h.up * Mathf.Sin(a)) * radius;
            if (i > 0) Gizmos.DrawLine(prev, rim);
            if (i % 8 == 0) Gizmos.DrawLine(p, rim);
            prev = rim;
        }

        if (!Application.isPlaying) return;
        foreach (TargetState s in states)
        {
            if (s.Target == null) continue;
            Gizmos.color = s == HeadTarget ? Color.green
                : s.InCone ? Color.Lerp(new Color(1f, 0.6f, 0.1f), Color.green, s.H)
                : s.Occluded ? new Color(0.6f, 0.2f, 0.8f, 0.6f)
                : new Color(0.5f, 0.5f, 0.5f, 0.25f);
            Gizmos.DrawLine(p, s.Target.AimPoint);
        }
    }
}
