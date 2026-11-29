using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>AttentionEstimator fusing real HeadSignal / SaliencySignal / BehaviourSignal, driven frame by frame.</summary>
public class AttentionEstimatorTests
{
    private static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);
    private HeadSignal head;
    private SaliencySignal saliency;
    private BehaviourSignal behaviour;
    private AttentionEstimator estimator;
    private double t;
    private const float Dt = 1f / 72f;

    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Estimator");
        head = go.AddComponent<HeadSignal>();
        head.reportAsEstimate = false;
        head.speedSmoothing = 0f;
        saliency = go.AddComponent<SaliencySignal>();
        saliency.contrastMethod = ContrastMethod.Material;
        behaviour = go.AddComponent<BehaviourSignal>();
        behaviour.readControllers = false;
        estimator = go.AddComponent<AttentionEstimator>();
        estimator.reportAsEstimate = false;
        t = 0;
    }

    private static Vector3 At(float azimuth, float elevation, float distance) =>
        Eye + Quaternion.Euler(-elevation, azimuth, 0f) * Vector3.forward * distance;

    private static AttentionTarget Sphere(string id, Vector3 pos, float diameter = 0.3f)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = id;
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * diameter;
        AttentionTarget target = go.AddComponent<AttentionTarget>();
        target.category = "neutral";
        return target;
    }

    /// <summary>Runs every signal and the estimator for some seconds with a fixed head and hands.</summary>
    private void Run(float seconds, Quaternion look, BehaviourSignal.HandSample right = default)
    {
        Physics.SyncTransforms();
        int frames = Mathf.Max(1, Mathf.RoundToInt(seconds / Dt));
        for (int i = 0; i < frames; i++)
        {
            t += Dt;
            head.Evaluate(Eye, look, t);
            saliency.Evaluate(Eye, look, t);
            behaviour.Evaluate(Eye, look, BehaviourSignal.HandSample.Untracked, right, t);
            estimator.Evaluate(t);
        }
    }

    private static Quaternion Toward(Vector3 p) => Quaternion.LookRotation(p - Eye);

    [Test]
    public void LookingAtAnObject_SelectsIt_AfterTheDwell()
    {
        AttentionTarget a = Sphere("A", At(-20, 0, 3));
        Sphere("B", At(20, 0, 3));
        Run(Dt, Toward(a.AimPoint));
        Assert.IsNull(estimator.EstimatedAttentionTarget, "not on the first frame");
        Run(0.3f, Toward(a.AimPoint));
        Assert.AreEqual(a, estimator.EstimatedAttentionTarget);
        Assert.Greater(estimator.AttentionConfidence, estimator.confidenceThreshold);
        Assert.Greater(estimator.AttentionDwell, 0f);
        Assert.Greater(estimator.Find("A").A, estimator.Find("B").A);
    }

    [Test]
    public void TurningToAnother_Switches()
    {
        AttentionTarget a = Sphere("A", At(-20, 0, 3));
        AttentionTarget b = Sphere("B", At(20, 0, 3));
        Run(0.5f, Toward(a.AimPoint));
        Run(1f, Toward(b.AimPoint));
        Assert.AreEqual(b, estimator.EstimatedAttentionTarget);
    }

    [Test]
    public void LookingAtNothing_ReleasesTheTarget()
    {
        AttentionTarget a = Sphere("A", At(0, 0, 3));
        Run(0.5f, Toward(a.AimPoint));
        Assert.AreEqual(a, estimator.EstimatedAttentionTarget);
        Run(1f, Quaternion.Euler(0f, 120f, 0f));
        Assert.IsNull(estimator.EstimatedAttentionTarget);
    }

    [Test]
    public void Weights_DropUnusedTerms_AndNormalise()
    {
        estimator.terms = FusionTerms.HeadSaliencyBehaviour;
        Run(Dt, Quaternion.identity);
        Vector3 w = estimator.EffectiveWeights;
        Assert.AreEqual(0.6f, w.x, 1e-5f);
        Assert.AreEqual(0.2f, w.y, 1e-5f);
        Assert.AreEqual(0.2f, w.z, 1e-5f);
        estimator.terms = FusionTerms.HeadSaliency;
        Assert.AreEqual(0.75f, estimator.Weights().x, 1e-5f);
        Assert.AreEqual(0f, estimator.Weights().z);
        estimator.terms = FusionTerms.HeadOnly;
        Assert.AreEqual(1f, estimator.Weights().x, 1e-6f);
        Assert.AreEqual(0f, estimator.Weights().y);
    }

    [Test]
    public void HeadOnly_AEqualsH()
    {
        estimator.terms = FusionTerms.HeadOnly;
        estimator.smoothing = 0f;
        AttentionTarget a = Sphere("A", At(5, 0, 3));
        Run(0.2f, Quaternion.identity);
        Assert.AreEqual(head.Get(a).H, estimator.Get(a).A, 1e-5f);
    }

    [Test]
    public void Saliency_BreaksATie_TowardsTheMoreImportantObject()
    {
        // Head exactly between two identical spheres: H ties; importance decides.
        AttentionTarget low = Sphere("LOW", At(-6, 0, 3));
        AttentionTarget high = Sphere("HIGH", At(6, 0, 3));
        high.importance = 1f;
        low.importance = 0f;
        high.category = low.category = "";
        Run(0.5f, Quaternion.identity);
        Assert.AreEqual(head.Get(low).H, head.Get(high).H, 1e-4f);
        Assert.AreEqual(high, estimator.EstimatedAttentionTarget);
        Assert.Greater(estimator.Get(high).A, estimator.Get(low).A + 0.03f, "0.2 (w_s) × 0.2 (w_importance) × Δimportance 1");
    }

    [Test]
    public void Behaviour_BreaksATie_TowardsTheObjectTheHandReachesFor()
    {
        AttentionTarget left = Sphere("LEFT", At(-10, -30, 0.7f), 0.12f);
        AttentionTarget right = Sphere("RIGHT", At(10, -30, 0.7f), 0.12f);
        var hand = BehaviourSignal.HandSample.At(right.AimPoint + new Vector3(0f, 0.08f, 0f), Vector3.back);
        Run(0.5f, Quaternion.Euler(30f, 0f, 0f), hand);
        Assert.AreEqual(head.Get(left).H, head.Get(right).H, 1e-3f);
        Assert.AreEqual(right, estimator.EstimatedAttentionTarget);

        // The hand on the attended object is a 'reach' intent.
        IntentEstimate intent = estimator.EstimatedIntent;
        Assert.IsTrue(intent.HasIntent);
        Assert.AreEqual(right, intent.Target);
        Assert.AreEqual("reach", intent.Action);
        Assert.AreEqual("behaviour", intent.Source);
    }

    [Test]
    public void Intent_LookingAlone_IsNoIntent_UseIsInteract()
    {
        AttentionTarget a = Sphere("A", At(0, 0, 3));
        Run(0.5f, Toward(a.AimPoint));
        Assert.AreEqual(a, estimator.EstimatedAttentionTarget);
        Assert.IsFalse(estimator.EstimatedIntent.HasIntent, "attending is not intending");

        behaviour.RecordInteraction(a, InteractionKind.Used, t);
        Run(Dt, Toward(a.AimPoint));
        Assert.AreEqual("interact", estimator.EstimatedIntent.Action);
        Run(estimator.interactWindow + 0.1f, Toward(a.AimPoint));
        Assert.IsFalse(estimator.EstimatedIntent.HasIntent, "only within the interact window");
        Assert.AreEqual(a, estimator.EstimatedAttentionTarget, "still attended");
    }

    [Test]
    public void LoggedColumns_MatchValues()
    {
        Sphere("A", At(0, 0, 3));
        Sphere("B", At(30, 0, 3));
        var cols = estimator.ColumnNames;
        CollectionAssert.AreEqual(new[]
        {
            "est_attention_target", "est_attention_conf", "est_attention_dwell", "est_A_top", "est_A_candidate",
            "est_intent_target", "est_intent_action", "est_intent_conf",
            "est_A_A", "est_Araw_A", "est_A_B", "est_Araw_B",
        }, cols);
        Run(0.3f, Quaternion.identity);
        var row = new SessionLogRow();
        estimator.WriteValues(row);
        Assert.AreEqual(cols.Count, row.Count);
        StringAssert.StartsWith("A,", row.Text);
        StringAssert.StartsWith("fusion_config:terms=H+S+B;weights(h/s/b)=0.6/0.2/0.2;", estimator.ConfigSummary());
    }
}
