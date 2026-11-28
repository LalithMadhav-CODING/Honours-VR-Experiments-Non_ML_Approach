using System.Globalization;
using System.Threading;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>HeadSignal on hand-built scenes, driven directly through Evaluate().</summary>
public class HeadSignalTests
{
    private static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);
    private HeadSignal signal;
    private double t;

    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        signal = new GameObject("Head Signal").AddComponent<HeadSignal>();
        signal.coneHalfAngle = 15f;
        signal.speedSmoothing = 0f; // exact speeds in tests
        signal.reportAsEstimate = false;
        t = 0;
    }

    private static Vector3 At(float azimuth, float elevation, float distance) =>
        Eye + Quaternion.Euler(-elevation, azimuth, 0f) * Vector3.forward * distance;

    private static AttentionTarget Sphere(string id, Vector3 pos, float diameter)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = id;
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * diameter;
        return go.AddComponent<AttentionTarget>();
    }

    private static GameObject Cube(string name, Vector3 pos, float size)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * size;
        return go;
    }

    /// <summary>Evaluate with the head looking along (azimuth, elevation), dt seconds after the last call.</summary>
    private void Look(float azimuth, float elevation, float dt = 0.1f)
    {
        Physics.SyncTransforms();
        t += dt;
        signal.Evaluate(Eye, Quaternion.Euler(-elevation, azimuth, 0f), t);
    }

    [Test]
    public void StraightAhead_IsHeadTarget_WithFullH()
    {
        Sphere("A", At(0, 0, 3), 0.3f);
        Look(0, 0);
        HeadSignal.TargetState s = signal.Find("A");
        Assert.IsTrue(s.InCone);
        Assert.AreEqual(1f, s.H, 1e-4f);
        Assert.AreEqual(0f, s.Angle, 0.01f);
        Assert.AreSame(s, signal.HeadTarget);
    }

    [Test]
    public void InsideCone_FallsLinearlyWithAngleLessSize()
    {
        Sphere("A", At(6, 0, 3), 0.1f);
        Look(0, 0);
        float rho = Mathf.Asin(0.05f / 3f) * Mathf.Rad2Deg;
        HeadSignal.TargetState s = signal.Find("A");
        Assert.AreEqual(6f, s.Angle, 0.01f);
        Assert.AreEqual(1f - (6f - rho) / 15f, s.H, 0.002f);
    }

    [Test]
    public void OutsideCone_ScoresZero_AndIsNotHeadTarget()
    {
        Sphere("A", At(20, 0, 3), 0.1f);
        Look(0, 0);
        HeadSignal.TargetState s = signal.Find("A");
        Assert.IsFalse(s.InCone);
        Assert.AreEqual(0f, s.H);
        Assert.IsNull(signal.HeadTarget);
    }

    [Test]
    public void AngularSize_PointingAtTheEdgeOfALargeNearObjectCounts()
    {
        GameObject cube = Cube("BIG", At(0, 0, 2), 1f);
        cube.AddComponent<AttentionTarget>();
        Look(12, 0); // 12° off centre, still on the cube's face (half-width ≈ 14°)
        Assert.AreEqual(1f, signal.Find("BIG").H, 1e-4f);

        signal.useAngularSize = false;
        Look(12, 0);
        Assert.AreEqual(1f - 12f / 15f, signal.Find("BIG").H, 0.002f);
    }

    [Test]
    public void Occlusion_FullyHiddenTargetScoresZero()
    {
        Sphere("HIDDEN", At(0, 0, 4), 0.2f);
        Cube("Wall", At(0, 0, 1.5f), 0.6f); // not a target, just in the way
        Look(0, 0);
        HeadSignal.TargetState s = signal.Find("HIDDEN");
        Assert.IsTrue(s.Occluded);
        Assert.IsFalse(s.InCone);
        Assert.AreEqual(0f, s.H);
        Assert.IsNull(signal.HeadTarget);
    }

    [Test]
    public void Occlusion_TargetWithOnlyItsCentreCoveredStillCounts()
    {
        Sphere("BIGBALL", At(0, 0, 4), 0.6f);
        Cube("Post", At(0, 0, 1.5f), 0.1f); // covers the centre ray only
        Look(0, 0);
        HeadSignal.TargetState s = signal.Find("BIGBALL");
        Assert.IsFalse(s.Occluded);
        Assert.IsTrue(s.InCone);
    }

    [Test]
    public void Occlusion_CanBeSwitchedOff()
    {
        Sphere("HIDDEN", At(0, 0, 4), 0.2f);
        Cube("Wall", At(0, 0, 1.5f), 0.6f);
        signal.checkOcclusion = false;
        Look(0, 0);
        Assert.IsTrue(signal.Find("HIDDEN").InCone);
    }

    [Test]
    public void NearTargetHidesTheOneBehindIt()
    {
        GameObject near = Cube("NEAR", At(0, 0, 2), 0.5f);
        near.AddComponent<AttentionTarget>();
        Sphere("BEHIND", At(0, 0, 5), 0.3f);
        Look(0, 0);
        Assert.AreEqual("NEAR", signal.HeadTarget.Id);
        Assert.IsTrue(signal.Find("BEHIND").Occluded);
    }

    [Test]
    public void MaxDistance_ExcludesFarTargets()
    {
        Sphere("FAR", At(0, 0, 12), 1f);
        Look(0, 0);
        Assert.IsFalse(signal.Find("FAR").InRange);
        Assert.AreEqual(0f, signal.Find("FAR").H);

        signal.maxDistance = 0f; // no limit
        Look(0, 0);
        Assert.IsTrue(signal.Find("FAR").InCone);
    }

    [Test]
    public void FastHeadTurn_ScalesHDownToTheFloor()
    {
        Sphere("A", At(30, 0, 3), 0.3f);
        Look(0, 0);
        Look(30, 0, 0.1f); // 300 deg/s
        Assert.AreEqual(300f, signal.HeadSpeed, 0.5f);
        Assert.AreEqual(signal.movingFloor, signal.StabilityWeight, 1e-4f);
        Assert.AreEqual(signal.movingFloor, signal.Find("A").H, 1e-3f);

        Look(30, 0, 0.1f); // still
        Assert.AreEqual(0f, signal.HeadSpeed, 0.01f);
        Assert.AreEqual(1f, signal.Find("A").H, 1e-3f);
    }

    [Test]
    public void SpeedSmoothing_LagsBehindRawSpeed()
    {
        signal.speedSmoothing = 0.1f;
        Sphere("A", At(0, 0, 3), 0.3f);
        Look(0, 0);
        Look(30, 0, 0.1f);
        Assert.AreEqual(300f, signal.RawHeadSpeed, 0.5f);
        Assert.AreEqual(300f * (1f - Mathf.Exp(-1f)), signal.HeadSpeed, 0.5f);
    }

    [Test]
    public void Dwell_AccumulatesInCone_ResetsWhenLeaving()
    {
        Sphere("A", At(0, 0, 3), 0.3f);
        for (int i = 0; i < 11; i++) Look(0, 0); // first call has no elapsed time
        Assert.AreEqual(1.0f, signal.Find("A").Dwell, 1e-3f);
        Assert.AreEqual(1.0f, signal.HeadTargetDwell, 1e-3f);

        Look(90, 0);
        Assert.AreEqual(0f, signal.Find("A").Dwell);
        Assert.IsNull(signal.HeadTarget);
        Assert.AreEqual(0f, signal.HeadTargetDwell);
    }

    [Test]
    public void HeadTarget_IsTheBetterAlignedOfTwo_AndSwitches()
    {
        Sphere("L", At(-6, 0, 3), 0.2f);
        Sphere("R", At(6, 0, 3), 0.2f);
        Look(-4, 0);
        Assert.AreEqual("L", signal.HeadTarget.Id);
        Assert.Greater(signal.Find("R").H, 0f, "R is still in the cone");
        Look(4, 0);
        Assert.AreEqual("R", signal.HeadTarget.Id);
        Assert.AreEqual(0f, signal.HeadTargetDwell, "dwell restarts on a switch");
    }

    [Test]
    public void Logging_ColumnsAndValuesLineUp()
    {
        Sphere("A", At(0, 0, 3), 0.3f);
        Sphere("B", At(10, 0, 3), 0.3f);
        Look(0, 0);
        var names = signal.ColumnNames;
        CollectionAssert.AreEqual(new[]
        {
            "est_head_speed", "est_head_target", "est_head_target_dwell",
            "est_H_A", "est_theta_A", "est_dwell_A",
            "est_H_B", "est_theta_B", "est_dwell_B",
        }, names);

        var row = new SessionLogRow();
        signal.WriteValues(row);
        Assert.AreEqual(names.Count, row.Count);
        string[] v = row.Text.Split(',');
        Assert.AreEqual("A", v[1]);
        Assert.AreEqual("1", v[3]);
    }

    [Test]
    public void Logging_UnsafeAndDuplicateIdsBecomeUniqueColumns()
    {
        Sphere("my box", At(0, 0, 3), 0.3f);
        Sphere("my,box", At(5, 0, 3), 0.3f);
        Look(0, 0);
        var names = signal.ColumnNames;
        CollectionAssert.Contains(names, "est_H_my_box");
        CollectionAssert.Contains(names, "est_H_my_box_2");
    }

    [Test]
    public void Logging_TargetRemovedDuringRecording_WritesBlanks()
    {
        Sphere("A", At(0, 0, 3), 0.3f);
        AttentionTarget b = Sphere("B", At(10, 0, 3), 0.3f);
        Look(0, 0);
        int count = signal.ColumnNames.Count;
        Object.DestroyImmediate(b.gameObject);
        Look(0, 0);
        var row = new SessionLogRow();
        signal.WriteValues(row);
        Assert.AreEqual(count, row.Count);
        StringAssert.EndsWith(",,,", row.Text);
    }

    [Test]
    public void SessionLogRow_IsCultureInvariant_AndQuotesText()
    {
        CultureInfo old = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            var row = new SessionLogRow();
            row.Add(1.5f);
            row.Add("a,b");
            row.Add("say \"hi\"");
            row.AddBlank();
            row.Add(float.NaN);
            row.Add(true);
            Assert.AreEqual("1.5,\"a,b\",\"say \"\"hi\"\"\",,,1", row.Text);
            Assert.AreEqual(6, row.Count);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = old;
        }
    }
}
