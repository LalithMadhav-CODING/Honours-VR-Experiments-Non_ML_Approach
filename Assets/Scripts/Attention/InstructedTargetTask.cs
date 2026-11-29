using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = System.Random;

/// <summary>What a trial is scored against.</summary>
public enum TaskScoring
{
    /// <summary>HeadSignal's head target (head-only, E1).</summary>
    HeadTarget = 0,
    /// <summary>AttentionEstimator's attended object (fused, Milestone 4); falls back to the head target without one.</summary>
    AttentionEstimate = 1,
}

/// <summary>
/// Instructed-target task (PLAN.md §5, "fixed-target looking"): cues one
/// target at a time with a ring, the participant turns to look at it, and the
/// trial is scored by how often the head target matched it.
///
/// Press <see cref="startKey"/> or the right controller's secondary button
/// (B on Quest) to start or abort. With
/// <see cref="recordWhileRunning"/> the SessionLogger records exactly the
/// task. Logged: trial_id / task, instructed_target, and events
/// task_start, rest_on, cue_on:&lt;id&gt;, cue_off:&lt;id&gt;, task_end:&lt;accuracy&gt;.
///
/// Score per trial = fraction of frames after <see cref="settleSeconds"/>
/// where the estimate (<see cref="scoreWith"/>: HeadSignal's head target, the
/// head-only E1 accuracy, or the AttentionEstimator's attended object) was the
/// instructed target. With the estimator, the head-only accuracy and the
/// fraction of frames with an intent on the cued object are also reported
/// (the look-without-acting task expects none).
/// </summary>
// Several tasks may share one object (and its board); a TaskSelector enables one at a time.
public class InstructedTargetTask : MonoBehaviour
{
    [Header("Task")]
    public string taskName = "instructed_look";
    public Key startKey = Key.T;
    [Tooltip("Right secondary button (B on Quest) also starts / aborts the task.")]
    public bool controllerControls = true;
    [Tooltip("Rounds through all task targets, each in a new random order.")]
    [Min(1)] public int repeats = 2;
    [Tooltip("Seconds each target stays cued.")]
    public float holdSeconds = 3f;
    [Tooltip("Seconds at the start of each cue left out of the score (time to turn).")]
    public float settleSeconds = 1f;
    [Tooltip("Seconds between cues. With a fixation target, it is cued during the rest.")]
    public float restSeconds = 1.5f;
    [Tooltip("Target id cued between trials and excluded from trials (e.g. a centre point). Empty: none.")]
    public string fixationTargetId = "";
    [Tooltip("0 = different order every run.")]
    public int randomSeed = 0;
    [Tooltip("Start the SessionLogger recording with the task and stop it at the end (if logging is not Off).")]
    public bool recordWhileRunning = true;
    [Tooltip("HeadTarget: head-only (E1). AttentionEstimate: the fused AttentionEstimator (Milestone 4).")]
    public TaskScoring scoreWith = TaskScoring.HeadTarget;

    [Header("Instructions")]
    public string title = "INSTRUCTED LOOK TASK";
    [Tooltip("Shown while idle, under the start prompt.")]
    [TextArea(2, 5)] public string idleInstruction = "Turn your head to the object with the orange ring\nand keep looking until the ring moves.";
    [Tooltip("Shown during each cue.")]
    [TextArea(1, 3)] public string cueInstruction = "Look at the orange ring\n(follow the orange arrow)";
    [Tooltip("Extra line on the idle board (e.g. how to choose another task). Empty: none.")]
    public string extraIdleLine = "";

    [Header("Display")]
    [Tooltip("World-space text showing instructions, progress and results.")]
    public TextMesh statusText;
    public Color cueColour = new Color(1f, 0.55f, 0.15f);
    [Tooltip("Head-locked arrow that points to the cued ring while it is away from where you are looking.")]
    public bool showDirectionArrow = true;
    [Tooltip("The arrow appears when the cued target is more than this many degrees from head forward.")]
    public float arrowShowAngle = 20f;
    public Color fixationColour = new Color(0.55f, 0.75f, 1f);

    /// <summary>Per-trial outcome.</summary>
    public sealed class TrialResult
    {
        public string TrialId;
        public string TargetId;
        public int ScoredFrames;
        public int CorrectFrames;
        /// <summary>Scored frames where the head target alone was correct.</summary>
        public int HeadCorrectFrames;
        /// <summary>Scored frames with an estimated intent on the cued object.</summary>
        public int IntentFrames;
        public float MeanAngle;
        /// <summary>Seconds from cue to first frame the head target was correct (NaN: never).</summary>
        public float Latency = float.NaN;
        public float Accuracy => ScoredFrames > 0 ? (float)CorrectFrames / ScoredFrames : 0f;
        public float HeadAccuracy => ScoredFrames > 0 ? (float)HeadCorrectFrames / ScoredFrames : 0f;
        public float IntentRate => ScoredFrames > 0 ? (float)IntentFrames / ScoredFrames : 0f;
    }

    public bool IsRunning => routine != null;
    /// <summary>Target currently cued for a trial, or null between trials.</summary>
    public AttentionTarget CurrentTarget { get; private set; }
    /// <summary>Fixation target while it is cued, or null.</summary>
    public AttentionTarget CurrentFixation { get; private set; }
    public IReadOnlyList<TrialResult> Results => results;
    public float OverallAccuracy { get; private set; }
    public event Action<InstructedTargetTask> Finished;

    private readonly List<TrialResult> results = new List<TrialResult>();
    private Coroutine routine;
    private LineRenderer cueRing;
    private Material cueMaterial;
    private LineRenderer arrow;
    private Material arrowMaterial;
    private bool startedRecording;
    private InputAction controllerStartAction;

    private bool started;

    private void Start()
    {
        started = true;
        SetStatus(IdleText);
    }

    /// <summary>Board text while no task is running.</summary>
    public string IdleText =>
        title + "\n" +
        "Press " + StartPrompt + " to start.\n" +
        idleInstruction + "\n" +
        (string.IsNullOrEmpty(extraIdleLine) ? "" : extraIdleLine + "\n") + "\n" +
        ControlHints.Both;

    /// <summary>The estimator used for scoring, or null (head target).</summary>
    private AttentionEstimator Estimator =>
        scoreWith == TaskScoring.AttentionEstimate ? AttentionEstimator.Instance : null;

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        bool pressed = kb != null && kb[startKey].wasPressedThisFrame;
        if (controllerControls && controllerStartAction != null && controllerStartAction.WasPressedThisFrame())
            pressed = true;
        if (!pressed) return;
        if (IsRunning) Abort();
        else StartTask();
    }

    private string StartPrompt => controllerControls
        ? startKey.ToString().ToUpperInvariant() + " or B (right controller)"
        : startKey.ToString().ToUpperInvariant();

    private void OnEnable()
    {
        if (started) SetStatus(IdleText); // re-enabled (e.g. chosen by a task selector)
        if (!controllerControls) return;
        // Bound by usage: works with OpenXR controllers and the XR Interaction Simulator.
        controllerStartAction ??= new InputAction("Start / Abort Task", InputActionType.Button,
            "<XRController>{RightHand}/secondaryButton");
        controllerStartAction.Enable();
    }

    private void LateUpdate()
    {
        AttentionTarget cued = CurrentTarget != null ? CurrentTarget : CurrentFixation;
        if (cueRing == null) return;
        cueRing.enabled = cued != null;
        if (cued == null)
        {
            if (arrow != null) arrow.enabled = false;
            return;
        }
        Color colour = CurrentTarget != null ? cueColour : fixationColour;
        PlaceRing(cued, colour);
        PlaceArrow(cued, colour);
    }

    private void OnDisable()
    {
        Abort();
        controllerStartAction?.Disable();
    }

    private void OnDestroy()
    {
        if (cueMaterial != null) Destroy(cueMaterial);
        if (arrowMaterial != null) Destroy(arrowMaterial);
        controllerStartAction?.Dispose();
    }

    // ---------------- control ----------------

    public void StartTask()
    {
        if (IsRunning) return;
        List<AttentionTarget> pool = TaskTargets();
        if (pool.Count == 0)
        {
            Debug.LogWarning("[Task] No AttentionTargets with Include In Tasks in the scene.");
            SetStatus("No task targets in this scene.");
            return;
        }
        routine = StartCoroutine(Run(pool));
    }

    public void Abort()
    {
        if (routine == null) return;
        StopCoroutine(routine);
        routine = null;
        SessionLogger.LogEvent("task_abort");
        EndTask(aborted: true);
    }

    public List<AttentionTarget> TaskTargets() =>
        AttentionTarget.All.Where(t => t != null && t.includeInTasks && t.Id != fixationTargetId).ToList();

    private AttentionTarget FixationTarget() =>
        string.IsNullOrEmpty(fixationTargetId) ? null
            : AttentionTarget.All.FirstOrDefault(t => t != null && t.Id == fixationTargetId);

    // ---------------- sequence ----------------

    private IEnumerator Run(List<AttentionTarget> pool)
    {
        results.Clear();
        OverallAccuracy = 0f;
        EnsureRing();
        EyeHeightCalibration.Recalibrate(); // participant may have sat down / stood up since Play

        SessionLogger logger = SessionLogger.Instance;
        startedRecording = false;
        if (recordWhileRunning && logger != null && logger.LoggingEnabled && !SessionLogger.IsRecording)
        {
            logger.StartRecording();
            startedRecording = SessionLogger.IsRecording;
        }

        var rng = randomSeed != 0 ? new Random(randomSeed) : new Random();
        var order = new List<AttentionTarget>();
        for (int r = 0; r < repeats; r++)
            order.AddRange(pool.OrderBy(_ => rng.Next()));

        SessionLogger.LogEvent("task_start:" + taskName);
        AttentionTarget fixation = FixationTarget();

        for (int i = 0; i < order.Count; i++)
        {
            AttentionTarget target = order[i];
            if (target == null) continue;
            string trialId = "T" + (i + 1).ToString("00", CultureInfo.InvariantCulture);

            // Rest: look back at the fixation point (if any).
            CurrentTarget = null;
            CurrentFixation = fixation;
            SessionLogger.SetTrial("rest", taskName);
            SessionLogger.SetInstructedTarget(fixation != null ? fixation.Id : "");
            SessionLogger.LogEvent("rest_on");
            SetStatus(string.Format(CultureInfo.InvariantCulture, "Trial {0}/{1}\n{2}",
                i + 1, order.Count, fixation != null ? "Look at the blue ring" : "Get ready"));
            yield return Wait(restSeconds);

            // Cue.
            CurrentFixation = null;
            CurrentTarget = target;
            SessionLogger.SetTrial(trialId, taskName);
            SessionLogger.SetInstructedTarget(target.Id);
            SessionLogger.LogEvent("cue_on:" + target.Id);
            SetStatus(string.Format(CultureInfo.InvariantCulture, "Trial {0}/{1}\n{2}", i + 1, order.Count, cueInstruction));

            var result = new TrialResult { TrialId = trialId, TargetId = target.Id };
            float start = Time.unscaledTime;
            double angleSum = 0;
            while (Time.unscaledTime - start < holdSeconds)
            {
                yield return null;
                if (target == null) break;
                HeadSignal signal = HeadSignal.Instance;
                if (signal == null) continue;
                bool headCorrect = signal.HeadTarget != null && signal.HeadTarget.Target == target;
                AttentionEstimator estimator = Estimator;
                bool correct = estimator != null ? estimator.EstimatedAttentionTarget == target : headCorrect;
                float elapsed = Time.unscaledTime - start;
                if (correct && float.IsNaN(result.Latency)) result.Latency = elapsed;
                if (elapsed < settleSeconds) continue;
                result.ScoredFrames++;
                if (correct) result.CorrectFrames++;
                if (headCorrect) result.HeadCorrectFrames++;
                if (estimator != null && estimator.EstimatedIntent.HasIntent && estimator.EstimatedIntent.Target == target)
                    result.IntentFrames++;
                HeadSignal.TargetState s = signal.Find(target.Id);
                if (s != null) angleSum += s.Angle;
            }
            result.MeanAngle = result.ScoredFrames > 0 ? (float)(angleSum / result.ScoredFrames) : float.NaN;
            results.Add(result);
            SessionLogger.LogEvent("cue_off:" + target.Id);
        }

        routine = null;
        EndTask(aborted: false);
    }

    private static IEnumerator Wait(float seconds)
    {
        float end = Time.unscaledTime + seconds;
        while (Time.unscaledTime < end) yield return null;
    }

    private void EndTask(bool aborted)
    {
        CurrentTarget = null;
        CurrentFixation = null;
        if (cueRing != null) cueRing.enabled = false;
        if (arrow != null) arrow.enabled = false;
        SessionLogger.SetTrial("", taskName);
        SessionLogger.SetInstructedTarget("");

        int scored = results.Sum(r => r.ScoredFrames);
        OverallAccuracy = scored > 0 ? (float)results.Sum(r => r.CorrectFrames) / scored : 0f;
        string summary = Summary(aborted);
        if (!aborted)
        {
            string evt = "task_end:accuracy=" + OverallAccuracy.ToString("F3", CultureInfo.InvariantCulture);
            if (Estimator != null && scored > 0)
                evt += ";head_accuracy=" + ((float)results.Sum(r => r.HeadCorrectFrames) / scored).ToString("F3", CultureInfo.InvariantCulture) +
                       ";intent_rate=" + ((float)results.Sum(r => r.IntentFrames) / scored).ToString("F3", CultureInfo.InvariantCulture);
            SessionLogger.LogEvent(evt);
        }
        Debug.Log("[Task] " + summary.Replace("\n", " | "));
        SetStatus(summary + "\n\nPress " + StartPrompt + " to run again." +
                  (string.IsNullOrEmpty(extraIdleLine) ? "" : "\n" + extraIdleLine));

        if (startedRecording && SessionLogger.Instance != null)
        {
            // Let the final event row be written before closing.
            if (isActiveAndEnabled) StartCoroutine(StopRecordingNextFrame());
            else
            {
                SessionLogger.Instance.StopRecording();
                startedRecording = false;
            }
        }
        if (!aborted) Finished?.Invoke(this);
    }

    private IEnumerator StopRecordingNextFrame()
    {
        yield return null;
        if (SessionLogger.Instance != null) SessionLogger.Instance.StopRecording();
        startedRecording = false;
    }

    /// <summary>Overall and per-target results as text.</summary>
    public string Summary(bool aborted = false)
    {
        var sb = new StringBuilder();
        CultureInfo c = CultureInfo.InvariantCulture;
        sb.Append(aborted ? "TASK ABORTED" : "TASK COMPLETE").Append('\n');
        if (Estimator != null)
        {
            int scored = results.Sum(r => r.ScoredFrames);
            float head = scored > 0 ? (float)results.Sum(r => r.HeadCorrectFrames) / scored : 0f;
            float intent = scored > 0 ? (float)results.Sum(r => r.IntentFrames) / scored : 0f;
            sb.AppendFormat(c, "Attended object correct: {0:P0} of scored frames ({1} trials)\n", OverallAccuracy, results.Count);
            sb.AppendFormat(c, "Head target alone: {0:P0}   Intent on cued object: {1:P0}", head, intent);
        }
        else
            sb.AppendFormat(c, "Head target correct: {0:P0} of scored frames ({1} trials)", OverallAccuracy, results.Count);
        var latencies = results.Where(r => !float.IsNaN(r.Latency)).Select(r => r.Latency).ToList();
        if (latencies.Count > 0) sb.AppendFormat(c, "\nMedian time to correct: {0:F2} s", Median(latencies));
        int n = 0;
        foreach (var g in results.GroupBy(r => r.TargetId).OrderBy(g => g.Key))
        {
            int s = g.Sum(r => r.ScoredFrames);
            float acc = s > 0 ? (float)g.Sum(r => r.CorrectFrames) / s : 0f;
            sb.Append(n++ % 4 == 0 ? "\n" : "   ");
            sb.AppendFormat(c, "{0} {1:P0}", g.Key, acc);
        }
        return sb.ToString();
    }

    private static float Median(List<float> v)
    {
        v.Sort();
        int n = v.Count;
        return n % 2 == 1 ? v[n / 2] : 0.5f * (v[n / 2 - 1] + v[n / 2]);
    }

    // ---------------- visuals ----------------

    private void SetStatus(string text)
    {
        if (statusText != null) statusText.text = text;
    }

    private void EnsureRing()
    {
        if (cueRing != null) return;
        var go = new GameObject("Task Cue Ring");
        go.transform.SetParent(transform, false);
        cueRing = go.AddComponent<LineRenderer>();
        cueRing.useWorldSpace = false;
        cueRing.loop = true;
        cueRing.positionCount = 48;
        cueRing.widthMultiplier = 0.02f;
        cueRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        cueRing.receiveShadows = false;
        cueMaterial = HeadPoseText.CreateMaterial(cueColour, false, 0);
        cueRing.sharedMaterial = cueMaterial;
        for (int i = 0; i < cueRing.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / cueRing.positionCount;
            cueRing.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
        }
        cueRing.enabled = false;
    }

    private void PlaceRing(AttentionTarget target, Color colour)
    {
        Transform head = Head();
        Vector3 centre = target.AimPoint;
        Transform t = cueRing.transform;
        t.position = centre;
        if (head != null)
        {
            Vector3 away = centre - head.position;
            if (away.sqrMagnitude > 1e-6f) t.rotation = Quaternion.LookRotation(away, Vector3.up);
            // Pull the ring slightly toward the viewer so it is not hidden inside the object.
            t.position = centre - away.normalized * target.Radius;
        }
        float radius = target.Radius * 1.45f + 0.03f;
        t.localScale = new Vector3(radius, radius, 1f);
        cueRing.widthMultiplier = 0.015f + 0.004f * Mathf.Sin(Time.unscaledTime * 6f); // gentle pulse
        cueMaterial.SetColor("_Color", colour);
    }

    private static Transform Head() =>
        HeadSignal.Instance != null && HeadSignal.Instance.head != null
            ? HeadSignal.Instance.head
            : Camera.main != null ? Camera.main.transform : null;

    /// <summary>True while the arrow is showing (tests).</summary>
    public bool ArrowVisible => arrow != null && arrow.enabled;

    // Head-locked chevron, slightly off-centre on the side of the cued target,
    // pointing towards it. Drawn on top so walls and targets never hide it.
    private void PlaceArrow(AttentionTarget target, Color colour)
    {
        Transform head = Head();
        if (!showDirectionArrow || head == null)
        {
            if (arrow != null) arrow.enabled = false;
            return;
        }

        Vector3 toTarget = target.AimPoint - head.position;
        float angle = Vector3.Angle(head.forward, toTarget);
        if (angle <= arrowShowAngle)
        {
            if (arrow != null) arrow.enabled = false;
            return;
        }

        if (arrow == null)
        {
            var go = new GameObject("Task Direction Arrow");
            go.transform.SetParent(transform, false);
            arrow = go.AddComponent<LineRenderer>();
            arrow.useWorldSpace = true;
            arrow.positionCount = 3;
            arrow.numCapVertices = 2;
            arrow.numCornerVertices = 2;
            arrow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            arrow.receiveShadows = false;
            arrowMaterial = HeadPoseText.CreateMaterial(colour, true, 4002); // above the HUD
            arrow.sharedMaterial = arrowMaterial;
        }

        // Direction to the target in the head's view plane; straight behind -> turn right.
        Vector3 local = head.InverseTransformDirection(toTarget);
        Vector2 dir = new Vector2(local.x, local.y);
        dir = dir.sqrMagnitude < 1e-6f ? Vector2.right : dir.normalized;

        const float distance = 1.5f;   // metres ahead of the eyes
        const float offset = 0.30f;    // from view centre, towards the target (~11°)
        const float size = 0.09f;      // chevron arm length
        Vector3 right = head.right, up = head.up;
        Vector3 along = (right * dir.x + up * dir.y).normalized;
        Vector3 side = Vector3.Cross(head.forward, along).normalized;
        Vector3 tip = head.position + head.forward * distance + along * (offset + size);
        Vector3 back = tip - along * size;
        arrow.SetPosition(0, back + side * size * 0.8f);
        arrow.SetPosition(1, tip);
        arrow.SetPosition(2, back - side * size * 0.8f);
        arrow.widthMultiplier = 0.018f + 0.004f * Mathf.Sin(Time.unscaledTime * 6f);
        arrowMaterial.SetColor("_Color", colour);
        arrow.enabled = true;
    }
}
