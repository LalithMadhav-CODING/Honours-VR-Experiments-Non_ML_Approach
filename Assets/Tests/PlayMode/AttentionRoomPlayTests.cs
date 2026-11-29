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
/// Runs AttentionRoom in Play mode with the camera driven by the test: all
/// three signals and the estimator in LateUpdate, interactions, game state,
/// the task selector and the session logger together.
/// </summary>
public class AttentionRoomPlayTests
{
    private readonly List<string> exceptions = new List<string>();
    private string tempLogs;

    [SetUp]
    public void SetUp()
    {
        LogAssert.ignoreFailingMessages = true; // no XR runtime in CI
        exceptions.Clear();
        Application.logMessageReceived += OnLog;
        tempLogs = Path.Combine(Path.GetTempPath(), "room-tests-" + System.Guid.NewGuid().ToString("N"));
        SessionLogger.RootOverride = tempLogs;
    }

    [TearDown]
    public void TearDown()
    {
        Application.logMessageReceived -= OnLog;
        if (SessionLogger.Instance != null) SessionLogger.Instance.StopRecording();
        SessionLogger.RootOverride = null;
        if (Directory.Exists(tempLogs)) Directory.Delete(tempLogs, true);
    }

    private void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Exception) exceptions.Add(message + "\n" + stack);
    }

    private void AssertNoExceptions() =>
        Assert.IsEmpty(exceptions, "exceptions during play:\n" + string.Join("\n", exceptions));

    private static IEnumerator Load()
    {
        AsyncOperation op = SceneManager.LoadSceneAsync("AttentionRoom", LoadSceneMode.Single);
        while (!op.isDone) yield return null;
        yield return null;
        yield return null;
    }

    private static Transform TakeOverCamera()
    {
        Camera cam = Camera.main;
        Assert.IsNotNull(cam, "MainCamera");
        var driver = cam.GetComponent<InputSystemTrackedPoseDriver>();
        if (driver != null) driver.enabled = false;
        // Eye at the design height, whatever the simulator / calibration did.
        cam.transform.position = new Vector3(0f, 1.6f, 0f);
        return cam.transform;
    }

    private static AttentionTarget Target(string id) => AttentionTarget.All.Single(t => t.Id == id);

    private static IEnumerator LookAt(Transform head, string id, float seconds)
    {
        float end = Time.unscaledTime + seconds;
        while (Time.unscaledTime < end)
        {
            head.rotation = Quaternion.LookRotation(Target(id).AimPoint - head.position);
            yield return null;
        }
    }

    [UnityTest]
    public IEnumerator LookingAround_SelectsEachObject_InteractionsReact_AndEverythingIsLogged()
    {
        yield return Load();
        Transform head = TakeOverCamera();
        AttentionEstimator estimator = AttentionEstimator.Instance;
        Assert.IsNotNull(estimator, "AttentionEstimator.Instance");
        Assert.IsNotNull(BehaviourSignal.Instance, "BehaviourSignal.Instance");

        SessionLogger logger = SessionLogger.Instance;
        logger.loggingRate = SessionLogger.LogRate.EveryFrame;
        logger.participantId = "TEST";
        logger.StartRecording();
        string folder = SessionLogger.CurrentFolder;
        Assert.IsNotNull(folder);

        foreach (string id in new[] { "NEUTRAL", "BRIGHT", "KEY", "DOOR" })
        {
            yield return LookAt(head, id, 0.8f);
            Assert.IsNotNull(estimator.EstimatedAttentionTarget, "nothing attended looking at " + id);
            Assert.AreEqual(id, estimator.EstimatedAttentionTarget.Id);
        }

        // Take the key, open the door (as a grip on each would).
        HandInteraction hands = Object.FindAnyObjectByType<HandInteraction>();
        RoomGameState game = Object.FindAnyObjectByType<RoomGameState>();
        hands.Use(Target("DOOR"), "test");
        Assert.IsFalse(game.DoorOpen, "locked without the key");
        hands.Use(Target("KEY"), "test");
        Assert.IsTrue(game.KeyHeld);
        Assert.IsTrue(Target("DOOR").HasImportanceOverride, "the door matters more once the key is held");
        yield return LookAt(head, "DOOR", 0.3f);
        hands.Use(Target("DOOR"), "test");
        Assert.IsTrue(game.DoorOpen);
        yield return null;
        Assert.AreEqual("interact", estimator.EstimatedIntent.Action, "a use of the attended object");
        Assert.Greater(BehaviourSignal.Instance.Find("DOOR").History, 0.5f);
        yield return LookAt(head, "DOOR", 0.7f); // let the door swing
        logger.StopRecording();

        string[] lines = File.ReadAllLines(Path.Combine(folder, "frames.csv"));
        string[] header = lines[0].Split(',');
        int Col(string n) { int i = System.Array.IndexOf(header, n); Assert.GreaterOrEqual(i, 0, "column " + n); return i; }
        int cTarget = Col("est_target");
        Col("est_attention_target"); Col("est_intent_action"); Col("est_B_top");
        foreach (string id in new[] { "DOOR", "KEY", "NEUTRAL", "BRIGHT", "MOVING", "FIX" })
        {
            Col("est_A_" + id); Col("est_Araw_" + id); Col("est_H_" + id); Col("est_S_" + id);
            Col("est_B_" + id); Col("est_B_ray_" + id); Col("est_B_hand_" + id); Col("est_B_walk_" + id); Col("est_B_history_" + id);
        }
        int cEvent = Col("event");
        var rows = lines.Skip(1).Select(l => l.Split(',')).ToList();
        Assert.IsTrue(rows.All(r => r.Length == header.Length), "every row has every column");
        string events = string.Join("|", rows.Select(r => r[cEvent]));
        foreach (string e in new[] { "fusion_config:terms=H+S+B", "behaviour_config:", "saliency_config:", "attention_select:NEUTRAL",
                     "attention_switch:", "interaction:used:KEY:test", "key_taken", "door_locked", "door_open", "intent:interact:DOOR" })
            StringAssert.Contains(e, events);
        Assert.IsTrue(rows.Any(r => r[cTarget] == "BRIGHT"), "est_target is the attended object");
        AssertNoExceptions();
    }

    [UnityTest]
    public IEnumerator TaskSelector_EnablesOneTaskAtATime()
    {
        yield return Load();
        TaskSelector selector = Object.FindAnyObjectByType<TaskSelector>();
        Assert.AreEqual(0, selector.Index);
        selector.Select(2);
        yield return null;
        Assert.IsTrue(selector.tasks[2].enabled);
        Assert.IsFalse(selector.tasks[0].enabled || selector.tasks[1].enabled);
        StringAssert.StartsWith("EYES ONLY", selector.tasks[2].statusText.text);

        // A task scored with the estimator runs and ends cleanly.
        InstructedTargetTask task = selector.tasks[2];
        task.repeats = 1;
        task.holdSeconds = 0.2f;
        task.settleSeconds = 0.05f;
        task.restSeconds = 0.05f;
        task.recordWhileRunning = false;
        task.StartTask();
        float timeout = Time.unscaledTime + 10f;
        while (task.IsRunning && Time.unscaledTime < timeout) yield return null;
        Assert.IsFalse(task.IsRunning);
        Assert.AreEqual(5, task.Results.Count, "one trial per room object");
        StringAssert.Contains("Attended object correct", task.statusText.text);
        AssertNoExceptions();
    }
}
