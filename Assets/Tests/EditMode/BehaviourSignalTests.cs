using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>BehaviourMath, and BehaviourSignal on hand-built scenes driven through Evaluate().</summary>
public class BehaviourSignalTests
{
    private static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);
    private BehaviourSignal signal;
    private double t;

    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        signal = new GameObject("Behaviour").AddComponent<BehaviourSignal>();
        signal.readControllers = false;
        signal.approachSmoothing = 0f; // exact speeds in tests
        signal.walkSmoothing = 0f;
        t = 0;
    }

    private static AttentionTarget Sphere(string id, Vector3 pos, float diameter = 0.12f)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = id;
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * diameter;
        return go.AddComponent<AttentionTarget>();
    }

    private void Step(BehaviourSignal.HandSample left, BehaviourSignal.HandSample right, Vector3? head = null, float dt = 0.1f)
    {
        t += dt;
        signal.Evaluate(head ?? Eye, Quaternion.identity, left, right, t);
    }

    private void Step(float dt = 0.1f) => Step(BehaviourSignal.HandSample.Untracked, BehaviourSignal.HandSample.Untracked, null, dt);

    private static BehaviourSignal.HandSample Hand(Vector3 p, Vector3? pointing = null) =>
        BehaviourSignal.HandSample.At(p, pointing ?? Vector3.back); // pointing back at the viewer: no ray score

    // ---------------- maths ----------------

    [Test]
    public void Math_Ray_FullOnAxis_ZeroOutsideTheCone()
    {
        Vector3 o = Vector3.zero;
        Assert.AreEqual(1f, BehaviourMath.RayScore(o, Vector3.forward, new Vector3(0, 0, 2), 0.05f, 10f), 1e-4f);
        Vector3 at20 = Quaternion.Euler(0, 20, 0) * Vector3.forward * 2f;
        Assert.AreEqual(0f, BehaviourMath.RayScore(o, Vector3.forward, at20, 0.05f, 10f));
        Assert.AreEqual(0f, BehaviourMath.RayScore(o, Vector3.zero, at20, 0.05f, 10f), "no direction");
    }

    [Test]
    public void Math_Hand_ProximityAndClosing()
    {
        Assert.AreEqual(1f, BehaviourMath.Proximity(0f, 0.45f));
        Assert.AreEqual(0.5f, BehaviourMath.Proximity(0.225f, 0.45f), 1e-4f);
        Assert.AreEqual(0f, BehaviourMath.Proximity(0.6f, 0.45f));
        Assert.AreEqual(0f, BehaviourMath.Closing(-0.5f, 0.3f), "moving away");
        Assert.AreEqual(1f - Mathf.Exp(-1f), BehaviourMath.Closing(0.3f, 0.3f), 1e-4f);
        // Out of reach but moving towards it: closing × gate.
        float far = BehaviourMath.HandScore(0.8f, 0.6f, 0.45f, 1.2f, 0.3f);
        Assert.Greater(far, 0.2f);
        Assert.AreEqual(0f, BehaviourMath.HandScore(1.5f, 0.6f, 0.45f, 1.2f, 0.3f), "beyond approach range");
    }

    [Test]
    public void Math_Walk_NeedsSpeedAndDirection()
    {
        Vector3 ahead = new Vector3(0, -0.5f, 3f); // height difference ignored
        Assert.AreEqual(0f, BehaviourMath.WalkScore(new Vector3(0, 0, 0.2f), ahead, 30f, 0.25f, 0.8f), "below walking speed");
        Assert.AreEqual(1f, BehaviourMath.WalkScore(new Vector3(0, 0, 1f), ahead, 30f, 0.25f, 0.8f), 1e-4f);
        Assert.AreEqual(0f, BehaviourMath.WalkScore(new Vector3(0, 0, -1f), ahead, 30f, 0.25f, 0.8f), "walking away");
        Assert.AreEqual(0.5f, BehaviourMath.WalkScore(Quaternion.Euler(0, 15, 0) * Vector3.forward, ahead, 30f, 0.25f, 0.8f), 1e-3f);
    }

    [Test]
    public void Math_History_DecaysAndRepeatsAddUp()
    {
        Assert.AreEqual(0.6f, BehaviourMath.Recency(0f, 4f, 0.6f), 1e-5f);
        Assert.AreEqual(Mathf.Exp(-1f), BehaviourMath.Recency(4f, 4f, 1f), 1e-5f);
        float twice = BehaviourMath.CombineAny(0.6f, 0.6f);
        Assert.AreEqual(0.84f, twice, 1e-5f);
        Assert.LessOrEqual(BehaviourMath.CombineAny(1f, 1f), 1f);
    }

    // ---------------- signal ----------------

    [Test]
    public void NoHands_NoWalking_NoHistory_BIsZero()
    {
        Sphere("A", new Vector3(0, 1.2f, 0.6f));
        Step();
        Step();
        BehaviourSignal.TargetState s = signal.Find("A");
        Assert.AreEqual(0f, s.B);
        Assert.IsNull(signal.Strongest);
        Assert.IsTrue(float.IsPositiveInfinity(s.HandDistance));
    }

    [Test]
    public void HandTouchingObject_HandIsFull_OthersNot()
    {
        AttentionTarget a = Sphere("A", new Vector3(-0.2f, 1.2f, 0.6f));
        Sphere("B", new Vector3(0.4f, 1.2f, 0.6f));
        var right = Hand(a.transform.position + new Vector3(0, 0.07f, 0)); // just above its surface
        Step(BehaviourSignal.HandSample.Untracked, right);
        Step(BehaviourSignal.HandSample.Untracked, right);
        Assert.AreEqual(1f, signal.Find("A").Hand, 0.05f);
        Assert.AreEqual(0f, signal.Find("B").Hand, 0.01f, "0.6 m away and the hand is still");
        Assert.AreEqual("A", signal.Strongest.Id);
        Assert.AreEqual(signal.handWeight / (signal.rayWeight + signal.handWeight + signal.walkWeight + signal.historyWeight),
            signal.Find("A").B, 0.03f);
    }

    [Test]
    public void HandMovingTowardsObject_ScoresBeforeItIsInReach()
    {
        AttentionTarget a = Sphere("A", new Vector3(0, 1.2f, 0.9f));
        Vector3 start = new Vector3(0, 1.2f, 0f);
        Step(BehaviourSignal.HandSample.Untracked, Hand(start));
        float still = signal.Find("A").Hand;
        Step(BehaviourSignal.HandSample.Untracked, Hand(start + new Vector3(0, 0, 0.05f))); // 0.5 m/s towards it
        BehaviourSignal.TargetState s = signal.Find("A");
        Assert.Greater(s.ClosingSpeed, 0.4f);
        Assert.Greater(s.Hand, still + 0.2f, "approach counts before the hand arrives");
        Assert.Greater(s.HandDistance, signal.reachDistance, "still out of reach");
        Assert.IsNotNull(a);
    }

    [Test]
    public void EitherHandCounts_LeftAlone()
    {
        AttentionTarget a = Sphere("A", new Vector3(0, 1.2f, 0.6f));
        Step(Hand(a.transform.position + new Vector3(0, 0.08f, 0)), BehaviourSignal.HandSample.Untracked);
        Assert.Greater(signal.Find("A").Hand, 0.9f);
    }

    [Test]
    public void PointingRay_ScoresTheObjectPointedAt()
    {
        Sphere("A", new Vector3(0, 1.2f, 2f));
        Sphere("B", new Vector3(1.5f, 1.2f, 2f));
        var right = BehaviourSignal.HandSample.At(new Vector3(0, 1.2f, 0.3f), Vector3.forward);
        Step(BehaviourSignal.HandSample.Untracked, right);
        Assert.AreEqual(1f, signal.Find("A").Ray, 1e-3f);
        Assert.AreEqual(0f, signal.Find("B").Ray);
    }

    [Test]
    public void WalkingTowardsAnObject_ScoresIt()
    {
        Sphere("AHEAD", new Vector3(0, 1.2f, 4f));
        Sphere("BEHIND", new Vector3(0, 1.2f, -4f));
        Step(BehaviourSignal.HandSample.Untracked, BehaviourSignal.HandSample.Untracked, Eye);
        Step(BehaviourSignal.HandSample.Untracked, BehaviourSignal.HandSample.Untracked, Eye + new Vector3(0, 0, 0.1f)); // 1 m/s
        Assert.AreEqual(1f, signal.Find("AHEAD").Walk, 1e-3f);
        Assert.AreEqual(0f, signal.Find("BEHIND").Walk);
        Assert.AreEqual(1f, signal.WalkVelocity.magnitude, 1e-3f);
    }

    [Test]
    public void Teleport_IsNotWalking()
    {
        Sphere("AHEAD", new Vector3(0, 1.2f, 6f));
        Step(BehaviourSignal.HandSample.Untracked, BehaviourSignal.HandSample.Untracked, Eye);
        Step(BehaviourSignal.HandSample.Untracked, BehaviourSignal.HandSample.Untracked, Eye + new Vector3(0, 0, 2f)); // 20 m/s
        Assert.AreEqual(0f, signal.Find("AHEAD").Walk);
    }

    [Test]
    public void History_UsedThenDecays_AttemptsAddUp()
    {
        AttentionTarget a = Sphere("A", new Vector3(0, 1.2f, 0.6f));
        AttentionTarget b = Sphere("B", new Vector3(0.5f, 1.2f, 0.6f));
        Step();
        signal.RecordInteraction(a, InteractionKind.Used, t);
        signal.RecordInteraction(b, InteractionKind.Attempted, t);
        Step(0.001f);
        Assert.AreEqual(1f, signal.Find("A").History, 0.01f);
        Assert.AreEqual(signal.attemptedWeight, signal.Find("B").History, 0.01f);

        signal.RecordInteraction(b, InteractionKind.Attempted, t);
        Step(0.001f);
        Assert.AreEqual(BehaviourMath.CombineAny(signal.attemptedWeight, signal.attemptedWeight), signal.Find("B").History, 0.01f,
            "a repeated attempt raises it");

        Step(signal.historyDecay);
        Assert.AreEqual(Mathf.Exp(-1f), signal.Find("A").History, 0.01f, "one time constant later");
        Assert.AreEqual(signal.historyDecay, signal.SecondsSince(a, InteractionKind.Used), 0.01f);
        Assert.IsTrue(float.IsPositiveInfinity(signal.SecondsSince(a, InteractionKind.Attempted)));

        Step(signal.historyDecay * 5f);
        Assert.AreEqual(0f, signal.Find("A").History, "forgotten");
        Assert.AreEqual(0, signal.Find("A").RecentInteractions);
    }

    [Test]
    public void ConfigSummary_ListsNormalisedWeights()
    {
        string c = signal.ConfigSummary();
        StringAssert.StartsWith("behaviour_config:weights(ray/hand/walk/history)=0.15/0.45/0.1/0.3;", c);
    }

    [Test]
    public void LoggedColumns_FivePerTarget()
    {
        Sphere("A", new Vector3(0, 1.2f, 0.6f));
        Sphere("B c", new Vector3(0.5f, 1.2f, 0.6f));
        var cols = signal.ColumnNames;
        CollectionAssert.AreEqual(new[]
        {
            "est_B_top", "est_B_walk_speed",
            "est_B_A", "est_B_ray_A", "est_B_hand_A", "est_B_walk_A", "est_B_history_A",
            "est_B_B_c", "est_B_ray_B_c", "est_B_hand_B_c", "est_B_walk_B_c", "est_B_history_B_c",
        }, cols);
        Step();
        var row = new SessionLogRow();
        signal.WriteValues(row);
        Assert.AreEqual(cols.Count, row.Count);
    }
}
