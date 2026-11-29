using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Opens the committed AttentionRoom scene and checks it is wired correctly and
/// that the fused estimator picks each object when the head points at it.
/// </summary>
public class AttentionRoomTests
{
    private const string Room = "Assets/Scenes/AttentionRoom.unity";
    private static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);
    private static readonly string[] Objects = { "DOOR", "KEY", "NEUTRAL", "BRIGHT", "MOVING" };

    private static T One<T>() where T : Object
    {
        T[] found = Object.FindObjectsByType<T>(FindObjectsInactive.Include);
        Assert.AreEqual(1, found.Length, "expected exactly one " + typeof(T).Name);
        return found[0];
    }

    private static AttentionTarget Target(string id) =>
        Object.FindObjectsByType<AttentionTarget>(FindObjectsInactive.Include).Single(t => t.Id == id);

    [Test]
    public void Room_HasTheFullEstimator_AndThreeTasks()
    {
        EditorSceneManager.OpenScene(Room, OpenSceneMode.Single);
        One<SessionLogger>();
        One<HeadPoseBootstrap>();
        HeadSignal head = One<HeadSignal>();
        SaliencySignal saliency = One<SaliencySignal>();
        BehaviourSignal behaviour = One<BehaviourSignal>();
        AttentionEstimator estimator = One<AttentionEstimator>();
        Assert.AreSame(head, estimator.headSignal);
        Assert.AreSame(saliency, estimator.saliencySignal);
        Assert.AreSame(behaviour, estimator.behaviourSignal);
        Assert.AreEqual(FusionTerms.HeadSaliencyBehaviour, estimator.terms);
        Assert.IsNotNull(saliency.importanceTable);

        RoomGameState game = One<RoomGameState>();
        Assert.AreEqual("KEY", game.key.Id);
        Assert.AreEqual("DOOR", game.door.Id);
        Assert.IsNotNull(game.doorHinge);
        Assert.AreSame(game, One<HandInteraction>().gameState);

        TaskSelector selector = One<TaskSelector>();
        CollectionAssert.AreEqual(new[] { "look_and_reach", "look_no_act", "eyes_only" },
            selector.tasks.Select(t => t.taskName).ToArray());
        Assert.IsTrue(selector.tasks.All(t => t.scoreWith == TaskScoring.AttentionEstimate));
        Assert.IsTrue(selector.tasks.All(t => t.fixationTargetId == "FIX"));
        Assert.AreEqual(1, selector.tasks.Count(t => t.enabled), "only the first task is enabled");
        TextMesh board = selector.tasks[0].statusText;
        Assert.IsNotNull(board);
        Assert.IsTrue(selector.tasks.All(t => t.statusText == board), "one shared board");
    }

    [Test]
    public void Room_FiveObjects_WithinReach_WithTheirCategories()
    {
        EditorSceneManager.OpenScene(Room, OpenSceneMode.Single);
        var ids = Object.FindObjectsByType<AttentionTarget>(FindObjectsInactive.Include).Select(t => t.Id).ToList();
        CollectionAssert.AreEquivalent(Objects.Append("FIX"), ids);
        Assert.AreEqual("door", Target("DOOR").category);
        Assert.AreEqual("key", Target("KEY").category);
        Assert.IsNotNull(Target("MOVING").GetComponent<SaliencyMover>());
        Assert.IsFalse(Target("FIX").includeInTasks);
        foreach (string id in Objects)
        {
            Vector3 d = Target(id).AimPoint - Eye;
            float horizontal = new Vector2(d.x, d.z).magnitude;
            Assert.AreEqual(0.6f, horizontal, 0.02f, id + " is at arm's length");
            Assert.Less(Mathf.Atan2(d.y, horizontal) * Mathf.Rad2Deg, -20f, id + " is below eye level");
            Assert.IsTrue(Target(id).includeInTasks);
        }
    }

    [Test]
    public void Room_PointingAtEachObject_MakesItTheAttendedObject()
    {
        EditorSceneManager.OpenScene(Room, OpenSceneMode.Single);
        Physics.SyncTransforms();
        HeadSignal head = One<HeadSignal>();
        head.reportAsEstimate = false;
        SaliencySignal saliency = One<SaliencySignal>();
        BehaviourSignal behaviour = One<BehaviourSignal>();
        behaviour.readControllers = false;
        AttentionEstimator estimator = One<AttentionEstimator>();
        estimator.reportAsEstimate = false;

        double t = 0;
        foreach (string id in Objects.Append("FIX"))
        {
            Quaternion look = Quaternion.LookRotation(Target(id).AimPoint - Eye);
            head.ResetTracking();
            estimator.ResetTracking();
            for (int i = 0; i < 40; i++) // 0.55 s at 72 Hz
            {
                t += 1.0 / 72.0;
                head.Evaluate(Eye, look, t);
                saliency.Evaluate(Eye, look, t);
                behaviour.Evaluate(Eye, look, BehaviourSignal.HandSample.Untracked, BehaviourSignal.HandSample.Untracked, t);
                estimator.Evaluate(t);
            }
            Assert.IsNotNull(estimator.EstimatedAttentionTarget, "nothing attended looking at " + id);
            Assert.AreEqual(id, estimator.EstimatedAttentionTarget.Id);
        }
    }
}
