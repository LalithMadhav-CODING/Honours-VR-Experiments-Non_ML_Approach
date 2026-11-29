using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using InputSystemTrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

/// <summary>
/// Opens the committed test scenes and checks they are wired correctly and
/// that the head signal picks the right target when the head points at each one.
/// </summary>
public class TestSceneTests
{
    private const string Room = "Assets/Scenes/HeadPoseTest.unity";
    private const string Grid = "Assets/Scenes/HS_AngularGrid.unity";
    private const string Spacing = "Assets/Scenes/HS_Spacing.unity";
    private const string Saliency = "Assets/Scenes/HS_Saliency.unity";
    private static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);

    private static IEnumerable<string> AllScenes() => new[] { Room, Grid, Spacing, Saliency };

    private static T One<T>() where T : Object
    {
        T[] found = Object.FindObjectsByType<T>(FindObjectsInactive.Include);
        Assert.AreEqual(1, found.Length, "expected exactly one " + typeof(T).Name);
        return found[0];
    }

    private static HeadSignal OpenWithSignal(string path)
    {
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        Physics.SyncTransforms();
        HeadSignal signal = One<HeadSignal>();
        signal.reportAsEstimate = false;
        return signal;
    }

    private static void Look(HeadSignal signal, Vector3 eye, Vector3 point)
    {
        // Fresh tracking each time: no head speed between unrelated poses.
        signal.ResetTracking();
        signal.Evaluate(eye, Quaternion.LookRotation(point - eye), 1.0);
    }

    [Test, TestCaseSource(nameof(AllScenes))]
    public void Scene_HasTheFullRig(string path)
    {
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

        Camera[] mains = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include)
            .Where(c => c.CompareTag("MainCamera")).ToArray();
        Assert.AreEqual(1, mains.Length, "one MainCamera");
        Assert.IsNotNull(mains[0].GetComponent<InputSystemTrackedPoseDriver>(), "camera uses the Input System TrackedPoseDriver");

        One<HeadPoseBootstrap>();
        One<HeadPoseHud>();
        One<SessionLogger>();
        One<HeadSignal>();
        One<HeadSignalDebugView>();
        InstructedTargetTask task = One<InstructedTargetTask>();
        Assert.IsNotNull(task.statusText, "task has a status board");

        AttentionTarget[] targets = Object.FindObjectsByType<AttentionTarget>(FindObjectsInactive.Include);
        Assert.GreaterOrEqual(targets.Length, 6);
        var ids = targets.Select(t => t.Id).ToList();
        Assert.AreEqual(ids.Count, ids.Distinct().Count(), "target ids are unique");
        if (!string.IsNullOrEmpty(task.fixationTargetId))
            CollectionAssert.Contains(ids, task.fixationTargetId, "fixation target exists");
        Assert.Greater(targets.Count(t => t.includeInTasks && t.Id != task.fixationTargetId), 3, "task has targets");
    }

    [Test]
    public void Grid_TargetsSitAtTheirNamedAngles()
    {
        EditorSceneManager.OpenScene(Grid, OpenSceneMode.Single);
        AttentionTarget[] targets = Object.FindObjectsByType<AttentionTarget>(FindObjectsInactive.Include);
        Assert.AreEqual(17, targets.Length);
        foreach (AttentionTarget t in targets)
        {
            Vector3 d = t.AimPoint - Eye;
            float az = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float el = Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            string id = t.Id;
            float expectedAz = 0f, expectedEl = 0f;
            if (id.StartsWith("UL") || id.StartsWith("UR") || id.StartsWith("DL") || id.StartsWith("DR"))
            {
                float n = float.Parse(id.Substring(2));
                expectedAz = id[1] == 'L' ? -n : n;
                expectedEl = id[0] == 'U' ? n : -n;
            }
            else if (id != "C0")
            {
                float n = float.Parse(id.Substring(1));
                switch (id[0])
                {
                    case 'L': expectedAz = -n; break;
                    case 'R': expectedAz = n; break;
                    case 'U': expectedEl = n; break;
                    case 'D': expectedEl = -n; break;
                }
            }
            Assert.AreEqual(expectedAz, az, 0.1f, id + " azimuth");
            Assert.AreEqual(expectedEl, el, 0.1f, id + " elevation");
            Assert.AreEqual(3f, d.magnitude, 0.01f, id + " distance");
        }
    }

    [Test]
    public void Grid_PointingAtEachTargetMakesItTheHeadTarget()
    {
        HeadSignal signal = OpenWithSignal(Grid);
        foreach (AttentionTarget t in Object.FindObjectsByType<AttentionTarget>(FindObjectsInactive.Exclude))
        {
            Look(signal, Eye, t.AimPoint);
            Assert.IsNotNull(signal.HeadTarget, "nothing selected looking at " + t.Id);
            Assert.AreEqual(t.Id, signal.HeadTarget.Id);
            Assert.AreEqual(1f, signal.HeadTarget.H, 1e-3f, t.Id);
        }
    }

    [Test]
    public void Grid_HalfwayBetweenL10AndL20_NeighboursAreInTheCone()
    {
        HeadSignal signal = OpenWithSignal(Grid);
        Look(signal, Eye, Eye + Quaternion.Euler(0f, -15f, 0f) * Vector3.forward);
        Assert.IsTrue(signal.Find("L10").InCone);
        Assert.IsTrue(signal.Find("L20").InCone);
        Assert.IsTrue(signal.Find("C0").InCone);
        Assert.IsTrue(signal.Find("L30").InCone, "L30 is 15° away less its 2.9° radius: inside");
        Assert.IsFalse(signal.Find("L45").InCone, "L45 is 30° away");
        Assert.AreEqual(signal.Find("L10").H, signal.Find("L20").H, 1e-3f, "equidistant");
    }

    [Test]
    public void Spacing_EachPairMemberIsSelectedWhenPointedAt()
    {
        HeadSignal signal = OpenWithSignal(Spacing);
        foreach (float sep in HeadSignalSceneBuilderAccess.PairSeparations)
        {
            string tag = "S" + sep.ToString("0");
            foreach (string side in new[] { "_A", "_B" })
            {
                AttentionTarget t = Object.FindObjectsByType<AttentionTarget>(FindObjectsInactive.Exclude)
                    .Single(x => x.Id == tag + side);
                Look(signal, Eye, t.AimPoint);
                Assert.AreEqual(tag + side, signal.HeadTarget?.Id, "pointing at " + tag + side);
                // With a 15° cone the other member is a competing candidate only
                // when the pair is 15° apart or closer.
                string other = tag + (side == "_A" ? "_B" : "_A");
                Assert.AreEqual(sep <= signal.coneHalfAngle, signal.Find(other).InCone,
                    other + " in cone while pointing at " + tag + side);
            }
        }
    }

    [Test]
    public void Spacing_OcclusionAndRange()
    {
        HeadSignal signal = OpenWithSignal(Spacing);
        AttentionTarget Get(string id) => Object.FindObjectsByType<AttentionTarget>(FindObjectsInactive.Exclude).Single(x => x.Id == id);

        Look(signal, Eye, Get("BEHIND").AimPoint);
        Assert.IsTrue(signal.Find("BEHIND").Occluded, "BEHIND is hidden by NEAR");
        Assert.AreEqual(0f, signal.Find("BEHIND").H);
        Assert.AreEqual("NEAR", signal.HeadTarget?.Id);

        Look(signal, Eye, Get("PEEK").AimPoint);
        Assert.IsFalse(signal.Find("PEEK").Occluded, "half of PEEK is visible");
        Assert.AreEqual("PEEK", signal.HeadTarget?.Id);

        Look(signal, Eye, Get("FAR").AimPoint);
        Assert.IsFalse(signal.Find("FAR").InRange, "FAR is beyond 10 m");
        Assert.AreNotEqual("FAR", signal.HeadTarget?.Id);
    }

    [Test]
    public void Room_EachOfTheSixObjectsIsSelectedWhenPointedAt()
    {
        HeadSignal signal = OpenWithSignal(Room);
        foreach (string id in new[] { "FIXED BOX", "LEFT", "RIGHT", "BACK", "UP", "DOWN" })
        {
            AttentionTarget t = Object.FindObjectsByType<AttentionTarget>(FindObjectsInactive.Exclude).Single(x => x.Id == id);
            Look(signal, Eye, t.AimPoint);
            Assert.AreEqual(id, signal.HeadTarget?.Id, "pointing at " + id);
        }
    }

    // Editor assembly types are not visible to the test assembly; mirror the constants.
    private static class HeadSignalSceneBuilderAccess
    {
        public static readonly float[] PairSeparations = { 30f, 20f, 15f, 10f, 5f };
    }
    [Test]
    public void Saliency_EachPairDiffersInItsOwnFactor()
    {
        EditorSceneManager.OpenScene(Saliency, OpenSceneMode.Single);
        Physics.SyncTransforms();
        SaliencySignal signal = One<SaliencySignal>();
        Assert.IsNotNull(signal.importanceTable, "scene uses the importance table");
        signal.contrastMethod = ContrastMethod.Material;
        signal.Evaluate(Eye, Quaternion.identity, 1.0);

        SaliencySignal.TargetState S(string id)
        {
            SaliencySignal.TargetState st = signal.Find(id);
            Assert.IsNotNull(st, id);
            Assert.IsTrue(st.Visible, id + " visible from the start pose");
            return st;
        }

        var small = S("SZ_SMALL"); var large = S("SZ_LARGE");
        Assert.Greater(large.Size, small.Size + 0.3f, "SIZE pair differs in size");
        Assert.AreEqual(small.Contrast, large.Contrast, 0.02f, "SIZE pair: same contrast");
        Assert.AreEqual(small.Importance, large.Importance, 1e-6f);

        var low = S("CT_LOW"); var high = S("CT_HIGH");
        Assert.Greater(high.Contrast, low.Contrast + 0.4f, "CONTRAST pair differs in contrast");
        Assert.Less(low.Contrast, 0.1f, "CT_LOW is close to the wall colour");
        Assert.AreEqual(low.Size, high.Size, 0.01f, "CONTRAST pair: same size");

        var still = S("MO_STILL"); var moving = S("MO_MOVING");
        Assert.AreEqual(still.Size, moving.Size, 0.01f);
        Assert.AreEqual(still.Contrast, moving.Contrast, 0.02f, "MOTION pair looks the same");
        Assert.IsNotNull(GameObject.Find("MO_MOVING").GetComponent<SaliencyMover>());

        var decor = S("IM_LOW"); var key = S("IM_HIGH");
        Assert.AreEqual(0.1f, decor.Importance, 1e-6f);
        Assert.AreEqual(0.8f, key.Importance, 1e-6f);
        Assert.AreEqual(decor.Size, key.Size, 0.01f);
        Assert.AreEqual(decor.Contrast, key.Contrast, 0.02f, "IMPORTANCE pair looks the same");
    }
}
