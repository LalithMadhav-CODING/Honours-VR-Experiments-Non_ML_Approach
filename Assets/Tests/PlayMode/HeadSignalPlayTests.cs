using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using InputSystemTrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

/// <summary>
/// Runs the Milestone 2 scenes in Play mode with the camera driven by the
/// test (tracking driver off), so the whole runtime is exercised: HeadSignal
/// in LateUpdate, the debug view, the task runner and the session logger.
/// </summary>
public class HeadSignalPlayTests
{
    private readonly List<string> exceptions = new List<string>();
    private string tempLogs;

    [SetUp]
    public void SetUp()
    {
        // No XR runtime in CI: OpenXR may log errors on start. Fail only on exceptions.
        LogAssert.ignoreFailingMessages = true;
        exceptions.Clear();
        Application.logMessageReceived += OnLog;
        // HEADSIGNAL_TEST_LOGS=<dir> keeps the recordings there for inspection.
        string keep = System.Environment.GetEnvironmentVariable("HEADSIGNAL_TEST_LOGS");
        tempLogs = !string.IsNullOrEmpty(keep) ? keep
            : Path.Combine(Path.GetTempPath(), "headsignal-tests-" + System.Guid.NewGuid().ToString("N"));
        SessionLogger.RootOverride = tempLogs;
    }

    [TearDown]
    public void TearDown()
    {
        Application.logMessageReceived -= OnLog;
        // A scene with Record On Play leaves frames.csv open; close it before deleting
        // (Windows refuses to delete a file that is still open).
        if (SessionLogger.Instance != null) SessionLogger.Instance.StopRecording();
        SessionLogger.RootOverride = null;
        if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HEADSIGNAL_TEST_LOGS")) && Directory.Exists(tempLogs))
            Directory.Delete(tempLogs, true);
    }

    private void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Exception) exceptions.Add(message + "\n" + stack);
    }

    private void AssertNoExceptions() =>
        Assert.IsEmpty(exceptions, "exceptions during play:\n" + string.Join("\n", exceptions));

    private static IEnumerator Load(string sceneName)
    {
        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        while (!op.isDone) yield return null;
        yield return null; // Start() of everything
        yield return null;
    }

    private static Transform TakeOverCamera()
    {
        Camera cam = Camera.main;
        Assert.IsNotNull(cam, "MainCamera");
        var driver = cam.GetComponent<InputSystemTrackedPoseDriver>();
        if (driver != null) driver.enabled = false;
        return cam.transform;
    }

    private static void Aim(Transform head, Vector3 point) =>
        head.rotation = Quaternion.LookRotation(point - head.position);

    private static AttentionTarget Target(string id) =>
        Object.FindObjectsByType<AttentionTarget>(FindObjectsInactive.Exclude).Single(t => t.Id == id);

    [UnityTest]
    public IEnumerator Grid_HeadTargetFollowsTheCamera_AndSpeedLowersH()
    {
        yield return Load("HS_AngularGrid");
        Transform head = TakeOverCamera();
        HeadSignal signal = HeadSignal.Instance;
        Assert.IsNotNull(signal, "HeadSignal.Instance");

        Aim(head, Target("L20").AimPoint); // a 20° snap in one frame
        yield return null;
        yield return null;
        Assert.AreEqual("L20", signal.HeadTarget?.Id);
        Assert.Less(signal.HeadTarget.H, 0.9f, "right after the snap the head is still 'moving'");
        float still = Time.unscaledTime;
        while (Time.unscaledTime - still < 0.6f) yield return null;
        Assert.AreEqual(1f, signal.HeadTarget.H, 0.02f, "full H once the head has been still");

        // Sweep 50° to R30 over 0.25 s (~200 deg/s): H must drop while moving.
        Quaternion from = head.rotation;
        Quaternion to = Quaternion.LookRotation(Target("R30").AimPoint - head.position);
        float minStability = 1f;
        float start = Time.unscaledTime;
        while (Time.unscaledTime - start < 0.25f)
        {
            head.rotation = Quaternion.Slerp(from, to, (Time.unscaledTime - start) / 0.25f);
            yield return null;
            minStability = Mathf.Min(minStability, signal.StabilityWeight);
        }
        head.rotation = to;
        Assert.Less(minStability, 0.9f, "fast head turn reduces the stability weight");

        float settle = Time.unscaledTime;
        while (Time.unscaledTime - settle < 0.6f) yield return null;
        Assert.AreEqual("R30", signal.HeadTarget?.Id);
        Assert.Greater(signal.HeadTargetDwell, 0.3f, "dwell grows while looking at R30");
        Assert.Greater(signal.StabilityWeight, 0.95f, "still head: full weight");
        AssertNoExceptions();
    }

    [UnityTest]
    public IEnumerator Grid_TaskWithAutoLooker_ScoresHigh_AndLogsEverything()
    {
        yield return Load("HS_AngularGrid");
        Transform head = TakeOverCamera();
        InstructedTargetTask task = Object.FindAnyObjectByType<InstructedTargetTask>();
        SessionLogger logger = SessionLogger.Instance;
        Assert.IsNotNull(task);
        Assert.IsNotNull(logger);

        logger.loggingRate = SessionLogger.LogRate.EveryFrame;
        logger.participantId = "TEST";
        task.repeats = 1;
        task.holdSeconds = 0.6f;
        task.settleSeconds = 0.3f;
        task.restSeconds = 0.25f;
        task.randomSeed = 7;
        int trials = task.TaskTargets().Count;
        Assert.AreEqual(16, trials, "17 grid targets minus the C0 fixation");

        task.StartTask();
        Assert.IsTrue(task.IsRunning);
        Assert.IsTrue(SessionLogger.IsRecording, "task starts the recording");
        string folder = SessionLogger.CurrentFolder;

        // Auto-looker: turn quickly (but not instantly) toward whatever is cued.
        float timeout = Time.unscaledTime + 60f;
        while (task.IsRunning && Time.unscaledTime < timeout)
        {
            AttentionTarget cued = task.CurrentTarget != null ? task.CurrentTarget : task.CurrentFixation;
            if (cued != null)
            {
                Quaternion want = Quaternion.LookRotation(cued.AimPoint - head.position);
                head.rotation = Quaternion.RotateTowards(head.rotation, want, 400f * Time.unscaledDeltaTime);
            }
            yield return null;
        }
        Assert.IsFalse(task.IsRunning, "task finished in time");
        for (int i = 0; i < 5; i++) yield return null; // recording closes a frame later

        Assert.AreEqual(trials, task.Results.Count);
        Assert.Greater(task.OverallAccuracy, 0.95f, task.Summary());
        Assert.IsTrue(task.Results.All(r => !float.IsNaN(r.Latency)), "every target was reached");
        Assert.IsFalse(SessionLogger.IsRecording, "task stops the recording");

        // ---- the log ----
        string csv = Path.Combine(folder, "frames.csv");
        Assert.IsTrue(File.Exists(csv), csv);
        Assert.IsTrue(File.Exists(Path.Combine(folder, "session.json")));
        string[] lines = File.ReadAllLines(csv);
        string[] header = lines[0].Split(',');
        int Col(string n) { int i = System.Array.IndexOf(header, n); Assert.GreaterOrEqual(i, 0, "column " + n); return i; }
        int cEvent = Col("event"), cInstr = Col("instructed_target"), cEst = Col("est_target"),
            cHead = Col("est_head_target"), cTrial = Col("trial_id");
        Col("est_H_L20"); Col("est_theta_UR20"); Col("est_dwell_C0"); Col("est_head_speed");

        var rows = lines.Skip(1).Select(l => l.Split(',')).ToList();
        Assert.IsTrue(rows.All(r => r.Length == header.Length), "every row has every column");
        Assert.AreEqual(trials, rows.Count(r => r[cEvent].Contains("cue_on:")), "one cue_on per trial");
        Assert.AreEqual(trials, rows.Count(r => r[cEvent].Contains("cue_off:")));
        Assert.AreEqual(1, rows.Count(r => r[cEvent].Contains("task_end:")));
        Assert.IsTrue(rows[0][cEvent].Contains("recording_start"));

        var cueRows = rows.Where(r => r[cTrial].StartsWith("T")).ToList();
        Assert.Greater(cueRows.Count, trials * 10);
        float agree = cueRows.Count(r => r[cHead] == r[cInstr]) / (float)cueRows.Count;
        Assert.Greater(agree, 0.75f, "head target matches the instructed target in most cue frames (incl. turning)");
        Assert.IsTrue(rows.All(r => r[cEst] == r[cHead]), "est_target is the head target (E1 estimator)");
        AssertNoExceptions();
    }

    [UnityTest]
    public IEnumerator Grid_TargetSizeIsRightInPlay_AndCueRingSurroundsTheTarget()
    {
        yield return Load("HS_AngularGrid");
        TakeOverCamera();
        AttentionTarget l20 = Target("L20");
        Assert.AreEqual(0.15f, l20.Radius, 0.005f, "grid spheres are 0.3 m across");

        InstructedTargetTask task = Object.FindAnyObjectByType<InstructedTargetTask>();
        SessionLogger.Instance.loggingRate = SessionLogger.LogRate.Off;
        task.restSeconds = 0.05f;
        task.StartTask();
        while (task.CurrentTarget == null) yield return null;
        yield return null;
        LineRenderer ring = task.GetComponentsInChildren<LineRenderer>().Single(r => r.name == "Task Cue Ring");
        Assert.IsTrue(ring.enabled && ring.gameObject.activeInHierarchy);
        float ringRadius = ring.transform.lossyScale.x;
        Assert.Greater(ringRadius, task.CurrentTarget.Radius * 1.3f, "ring is drawn outside the target");
        Vector3 head = Camera.main.transform.position;
        Assert.Less(Vector3.Distance(head, ring.transform.position), Vector3.Distance(head, task.CurrentTarget.AimPoint),
            "ring sits in front of the target");
        task.Abort();
        AssertNoExceptions();
    }

    [UnityTest]
    public IEnumerator Spacing_ArrowPointsToAnOffscreenCue_AndHidesWhenLookingAtIt()
    {
        yield return Load("HS_Spacing");
        Transform head = TakeOverCamera();
        InstructedTargetTask task = Object.FindAnyObjectByType<InstructedTargetTask>();
        Assert.Greater(task.holdSeconds, 3f, "spacing cues are held longer (targets surround the viewer)");
        SessionLogger.Instance.loggingRate = SessionLogger.LogRate.Off;
        task.restSeconds = 0.05f;
        task.StartTask();
        while (task.CurrentTarget == null) yield return null;
        AttentionTarget cued = task.CurrentTarget;

        // Look the opposite way: the arrow appears, on the side of the target.
        Aim(head, head.position - (cued.AimPoint - head.position));
        yield return null;
        yield return null;
        Assert.IsTrue(task.ArrowVisible, "arrow shows when the cue is behind");

        // Look at the cue: the arrow goes away.
        Aim(head, cued.AimPoint);
        yield return null;
        yield return null;
        Assert.IsFalse(task.ArrowVisible, "arrow hides when the cue is in view");
        task.Abort();
        Assert.IsFalse(task.ArrowVisible, "arrow hides when the task ends");
        AssertNoExceptions();
    }

    [UnityTest]
    public IEnumerator Spacing_RunsAndRespectsOcclusion()
    {
        yield return Load("HS_Spacing");
        Transform head = TakeOverCamera();
        HeadSignal signal = HeadSignal.Instance;

        Aim(head, Target("BEHIND").AimPoint);
        for (int i = 0; i < 5; i++) yield return null;
        Assert.AreEqual("NEAR", signal.HeadTarget?.Id);
        Assert.IsTrue(signal.Find("BEHIND").Occluded);

        Aim(head, Target("S5_B").AimPoint);
        for (int i = 0; i < 5; i++) yield return null;
        Assert.AreEqual("S5_B", signal.HeadTarget?.Id);
        Assert.IsTrue(signal.Find("S5_A").InCone, "5° neighbour competes");
        AssertNoExceptions();
    }

    [UnityTest]
    public IEnumerator Room_LookingLeftSelectsLEFT_AndDebugViewToggles()
    {
        yield return Load("HeadPoseTest");
        Transform head = TakeOverCamera();
        HeadSignal signal = HeadSignal.Instance;
        HeadSignalDebugView view = Object.FindAnyObjectByType<HeadSignalDebugView>();
        Assert.IsTrue(view.Visible, "debug view on by default");

        Aim(head, Target("LEFT").AimPoint);
        for (int i = 0; i < 5; i++) yield return null;
        Assert.AreEqual("LEFT", signal.HeadTarget?.Id);

        view.Visible = false;
        yield return null;
        view.Visible = true;
        for (int i = 0; i < 3; i++) yield return null;
        AssertNoExceptions();
    }
}
