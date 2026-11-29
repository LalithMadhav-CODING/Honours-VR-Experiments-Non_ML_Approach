using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>SaliencySignal on hand-built scenes, driven directly through Evaluate().</summary>
public class SaliencySignalTests
{
    private static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);
    private static readonly Color WallColour = new Color(0.5f, 0.5f, 0.5f);
    private SaliencySignal signal;
    private double t;

    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        signal = new GameObject("Saliency").AddComponent<SaliencySignal>();
        signal.velocitySmoothing = 0f; // exact velocities in tests
        signal.contrastMethod = ContrastMethod.Material;
        t = 0;
    }

    private static Vector3 At(float azimuth, float elevation, float distance) =>
        Eye + Quaternion.Euler(-elevation, azimuth, 0f) * Vector3.forward * distance;

    private static Material Mat(Color c)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.color = c;
        return m;
    }

    private static AttentionTarget Sphere(string id, Vector3 pos, float diameter, Color colour)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = id;
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * diameter;
        go.GetComponent<Renderer>().sharedMaterial = Mat(colour);
        return go.AddComponent<AttentionTarget>();
    }

    private static GameObject Wall(float z, Color colour)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Wall";
        go.transform.position = new Vector3(0f, 1.6f, z);
        go.transform.localScale = new Vector3(20f, 10f, 0.2f);
        go.GetComponent<Renderer>().sharedMaterial = Mat(colour);
        return go;
    }

    private void Look(float azimuth = 0f, float elevation = 0f, float dt = 0.1f)
    {
        Physics.SyncTransforms();
        t += dt;
        signal.Evaluate(Eye, Quaternion.Euler(-elevation, azimuth, 0f), t);
    }

    // ---------------- visibility ----------------

    [Test]
    public void ScoresTargetsAcrossTheView_NotOnlyTheCone()
    {
        Sphere("A", At(40, 0, 3), 0.3f, Color.red);
        Look();
        SaliencySignal.TargetState s = signal.Find("A");
        Assert.IsTrue(s.Visible, "40° off forward is outside the head cone but inside the view");
        Assert.Greater(s.S, 0f);
    }

    [Test]
    public void BehindTheViewer_OrHidden_ScoresZero()
    {
        Sphere("BEHIND", At(150, 0, 3), 0.3f, Color.red);
        AttentionTarget hidden = Sphere("HIDDEN", At(0, 0, 5), 0.3f, Color.red);
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.transform.position = At(0, 0, 2);
        block.transform.localScale = Vector3.one * 0.8f;
        Look();
        SaliencySignal.TargetState behind = signal.Find("BEHIND");
        Assert.IsFalse(behind.InView);
        Assert.AreEqual(0f, behind.S);
        SaliencySignal.TargetState h = signal.Find(hidden.Id);
        Assert.IsTrue(h.InView);
        Assert.IsTrue(h.Occluded);
        Assert.AreEqual(0f, h.S);
        Assert.AreEqual(0f, h.Contrast);
    }

    // ---------------- 1. size ----------------

    [Test]
    public void Size_FollowsAngularDiameter()
    {
        Sphere("SMALL", At(-10, 0, 3), 0.15f, Color.red);
        Sphere("LARGE", At(10, 0, 3), 0.45f, Color.red);
        Sphere("FARLARGE", At(25, 0, 9), 0.45f, Color.red);
        Look();
        SaliencySignal.TargetState small = signal.Find("SMALL"), large = signal.Find("LARGE"), far = signal.Find("FARLARGE");
        float expected = 2f * Mathf.Asin(0.225f / 3f) * Mathf.Rad2Deg;
        Assert.AreEqual(expected, large.AngularDiameter, 0.01f);
        Assert.AreEqual(SaliencyMath.SizeScore(expected, signal.sizeReference), large.Size, 1e-4f);
        Assert.Greater(large.Size, small.Size);
        Assert.Less(far.Size, large.Size, "same object further away is smaller");
    }

    // ---------------- 2. contrast (material) ----------------

    [Test]
    public void MaterialContrast_AgainstTheWallBehind()
    {
        Wall(6f, WallColour);
        Sphere("SAME", At(-10, 0, 3), 0.3f, WallColour);
        Sphere("RED", At(10, 0, 3), 0.3f, Color.red);
        Look();
        SaliencySignal.TargetState same = signal.Find("SAME"), red = signal.Find("RED");
        Assert.AreEqual(0f, same.Contrast, 1e-4f, "same colour as the wall");
        Assert.AreEqual(SaliencyMath.ContrastScore(Color.red.linear, WallColour.linear), red.Contrast, 1e-4f);
        Assert.Greater(red.Contrast, 0.5f);
        Assert.IsFalse(red.ContrastFromImage);
    }

    [Test]
    public void MaterialContrast_UsesCameraBackgroundWhenNothingIsBehind()
    {
        signal.fallbackBackground = Color.black;
        Sphere("WHITE", At(0, 0, 3), 0.3f, Color.white);
        Look();
        Assert.AreEqual(1f, signal.Find("WHITE").Contrast, 1e-4f, "white on black");
    }

    [Test]
    public void MaterialContrast_IgnoresTheDebugTint()
    {
        Wall(6f, WallColour);
        AttentionTarget a = Sphere("A", At(0, 0, 3), 0.3f, WallColour);
        Look();
        float before = signal.Find("A").Contrast;

        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", Color.green);
        block.SetColor("_Color", Color.green);
        a.GetComponent<Renderer>().SetPropertyBlock(block);
        Look();
        Assert.AreEqual(before, signal.Find("A").Contrast, 1e-6f);
    }

    [Test]
    public void MaterialContrast_CountsEmission()
    {
        Wall(6f, WallColour);
        AttentionTarget a = Sphere("GLOW", At(0, 0, 3), 0.3f, WallColour);
        Look();
        Assert.AreEqual(0f, signal.Find("GLOW").Contrast, 1e-4f);

        Material m = a.GetComponent<Renderer>().sharedMaterial;
        if (!m.HasProperty("_EmissionColor")) Assert.Ignore("shader has no emission");
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", new Color(1f, 1f, 1f));
        Look();
        Assert.Greater(signal.Find("GLOW").LuminanceContrast, 0.4f, "emissive object is brighter than the wall");
    }

    [Test]
    public void RenderedMethod_FallsBackToMaterial_WithoutAGpu()
    {
        if (RenderedContrastCamera.Supported) Assert.Ignore("a graphics device is present; see the rendered tests");
        signal.contrastMethod = ContrastMethod.Rendered;
        Wall(6f, WallColour);
        Sphere("RED", At(0, 0, 3), 0.3f, Color.red);
        Look();
        Assert.AreEqual(ContrastMethod.Material, signal.ActiveContrastMethod);
        Assert.Greater(signal.Find("RED").Contrast, 0.5f);
    }

    // ---------------- 2b. contrast (rendered; needs a GPU) ----------------

    private void UseRendered()
    {
        if (!RenderedContrastCamera.Supported) Assert.Ignore("no graphics device (-nographics)");
        signal.contrastMethod = ContrastMethod.Rendered;
        signal.waitForReadback = true;
        signal.renderEveryNFrames = 1;
        signal.fallbackBackground = WallColour;
        var light = new GameObject("Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(30f, 0f, 0f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Color.white * 0.5f;
    }

    /// <summary>Evaluate (with editor frames in between, so shader compilation can finish) until images are used.</summary>
    private IEnumerator LookUntilRendered()
    {
        for (int i = 0; i < 300 && (signal.WaitingForImage || i < 2); i++)
        {
            Look();
            yield return null;
        }
        Assert.IsFalse(signal.WaitingForImage, "rendered images are used after the warm-up");
        Look();
        Look(); // two more images after the warm-up
    }

    [UnityTest]
    public IEnumerator RenderedContrast_HighContrastObjectScoresHigher()
    {
        UseRendered();
        Wall(6f, WallColour);
        Sphere("SAME", At(-12, 0, 3), 0.4f, WallColour);
        Sphere("WHITE", At(12, 0, 3), 0.4f, Color.white);
        Sphere("UP", At(0, 20, 3), 0.4f, Color.white);
        Look();
        Assert.IsTrue(signal.WaitingForImage, "warm-up: material values first");
        Assert.IsFalse(signal.Find("WHITE").ContrastFromImage);
        yield return LookUntilRendered();
        Assert.AreEqual(ContrastMethod.Rendered, signal.ActiveContrastMethod);
        SaliencySignal.TargetState same = signal.Find("SAME"), white = signal.Find("WHITE"), up = signal.Find("UP");
        Assert.IsTrue(white.ContrastFromImage);
        string values = $"same {same.Contrast:F3} white {white.Contrast:F3} up {up.Contrast:F3}";
        Assert.Greater(white.Contrast, same.Contrast + 0.1f, values);
        // Orientation check: a target above centre is found where it is (not mirrored).
        Assert.IsTrue(up.ContrastFromImage);
        Assert.Greater(up.Contrast, same.Contrast + 0.1f, "image rows are bottom-up as assumed; " + values);
    }

    [UnityTest]
    public IEnumerator RenderedContrast_IgnoresTheDebugTint_AndRestoresIt()
    {
        UseRendered();
        Wall(6f, WallColour);
        AttentionTarget a = Sphere("A", At(0, 0, 3), 0.4f, WallColour);
        yield return LookUntilRendered();
        Assert.IsTrue(signal.Find("A").ContrastFromImage);
        float before = signal.Find("A").Contrast;

        Renderer r = a.GetComponent<Renderer>();
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", Color.green);
        block.SetColor("_Color", Color.green);
        r.SetPropertyBlock(block);
        Look();
        Look();
        Assert.AreEqual(before, signal.Find("A").Contrast, 0.02f, "tint not in the image");
        Assert.IsTrue(r.HasPropertyBlock(), "tint put back after the image");
    }

    // ---------------- 3. motion ----------------

    [Test]
    public void Motion_FromObjectVelocity_NotFromHeadTurns()
    {
        AttentionTarget a = Sphere("A", At(0, 0, 3), 0.3f, Color.red);
        Look(0, 0);
        Look(10, 0);
        Look(-10, 0);
        Assert.AreEqual(0f, signal.Find("A").Motion, 1e-5f, "head turning does not move the object");

        // 0.5 m/s sideways at 3 m ≈ 9.5 deg/s.
        for (int i = 0; i < 5; i++)
        {
            a.transform.position += Vector3.right * 0.05f;
            Look(0, 0, 0.1f);
        }
        SaliencySignal.TargetState s = signal.Find("A");
        Assert.AreEqual(0.5f / 3f * Mathf.Rad2Deg, s.SidewaysSpeed, 0.6f);
        Assert.Greater(s.Motion, 0.4f);
    }

    [Test]
    public void Motion_ApproachCountsMoreThanCrossing()
    {
        AttentionTarget cross = Sphere("CROSS", At(-15, 0, 3), 0.3f, Color.red);
        AttentionTarget near = Sphere("NEAR", At(15, 0, 3), 0.3f, Color.red);
        signal.onsetDecay = 0.01f; // no onset boost in the comparison
        Look();
        Vector3 towards = (Eye - near.transform.position).normalized;
        for (int i = 0; i < 20; i++)
        {
            cross.transform.position += Vector3.right * 0.02f;
            near.transform.position += towards * 0.02f;
            Look(0, 0, 0.1f);
        }
        Assert.Greater(signal.Find("NEAR").Motion, signal.Find("CROSS").Motion);
    }

    [Test]
    public void Motion_OnsetAfterStillness_ThenDecays()
    {
        AttentionTarget a = Sphere("A", At(0, 0, 3), 0.3f, Color.red);
        for (int i = 0; i < 8; i++) Look(); // 0.8 s still
        a.transform.position += Vector3.right * 0.1f; // starts moving (1 m/s)
        Look();
        SaliencySignal.TargetState s = signal.Find("A");
        Assert.AreEqual(1f, s.OnsetBoost, 1e-5f, "onset when it starts moving");
        Assert.AreEqual(1f, s.Motion, 1e-5f);

        for (int i = 0; i < 20; i++) Look(); // stops; boost decays
        Assert.Less(s.OnsetBoost, 0.1f);
        Assert.Less(s.Motion, 0.1f);
    }

    [Test]
    public void Motion_TeleportIsNotASpeedSpike()
    {
        AttentionTarget a = Sphere("A", At(0, 0, 3), 0.3f, Color.red);
        Look();
        a.transform.position += Vector3.right * 5f; // 50 m/s
        Look();
        SaliencySignal.TargetState s = signal.Find("A");
        Assert.AreEqual(0f, s.SidewaysSpeed, 1e-5f);
        Assert.AreEqual(1f, s.OnsetBoost, 1e-5f, "a jump counts as appearing");
    }

    [Test]
    public void Motion_TargetSpawnedLater_IsAnOnset()
    {
        Sphere("FIRST", At(-10, 0, 3), 0.3f, Color.red);
        Look();
        Look();
        Assert.AreEqual(0f, signal.Find("FIRST").OnsetBoost, "present from the start: no onset");
        Sphere("LATER", At(10, 0, 3), 0.3f, Color.red);
        Look();
        Assert.AreEqual(1f, signal.Find("LATER").OnsetBoost, 1e-5f);
    }

    // ---------------- 4. importance ----------------

    [Test]
    public void Importance_TableThenTargetValue_OverrideWins()
    {
        var table = ScriptableObject.CreateInstance<TargetImportanceTable>();
        table.entries.AddRange(TargetImportanceTable.Defaults);
        signal.importanceTable = table;

        AttentionTarget key = Sphere("KEY", At(-10, 0, 3), 0.3f, Color.red);
        key.category = "Key"; // case-insensitive
        AttentionTarget other = Sphere("OTHER", At(10, 0, 3), 0.3f, Color.red);
        other.category = "unlisted";
        other.importance = 0.42f;
        Look();
        Assert.AreEqual(0.8f, signal.Find("KEY").Importance, 1e-6f);
        Assert.AreEqual(0.42f, signal.Find("OTHER").Importance, 1e-6f);

        key.SetImportance(0.95f);
        Look();
        Assert.AreEqual(0.95f, signal.Find("KEY").Importance, 1e-6f);
        key.ClearImportance();
        Look();
        Assert.AreEqual(0.8f, signal.Find("KEY").Importance, 1e-6f);
        Object.DestroyImmediate(table);
    }

    // ---------------- combination ----------------

    [Test]
    public void S_IsTheNormalisedWeightedMean_AndTopIsTheHighest()
    {
        Wall(6f, WallColour);
        AttentionTarget a = Sphere("A", At(-10, 0, 3), 0.3f, Color.red);
        Sphere("B", At(10, 0, 3), 0.3f, WallColour);
        signal.sizeWeight = 2f;
        signal.contrastWeight = 3f;
        signal.motionWeight = 3f;
        signal.importanceWeight = 2f;
        Look();
        SaliencySignal.TargetState s = signal.Find("A");
        float expected = (0.2f * s.Size + 0.3f * s.Contrast + 0.3f * s.Motion + 0.2f * s.Importance);
        Assert.AreEqual(expected, s.S, 1e-5f);
        Assert.AreSame(s, signal.MostSalient);

        signal.sizeWeight = signal.contrastWeight = signal.motionWeight = 0f;
        signal.importanceWeight = 1f;
        a.importance = 0.9f;
        Look();
        Assert.AreEqual(0.9f, signal.Find("A").S, 1e-6f, "importance only");
    }

    [Test]
    public void ConfigSummary_RecordsMethodAndNormalisedWeights()
    {
        signal.contrastMethod = ContrastMethod.Rendered;
        signal.sizeWeight = 1f;
        signal.contrastWeight = 1f;
        signal.motionWeight = 1f;
        signal.importanceWeight = 1f;
        string summary = signal.ConfigSummary();
        StringAssert.StartsWith("saliency_config:contrast=rendered;", summary);
        StringAssert.Contains("=0.25/0.25/0.25/0.25;", summary);
        Assert.IsFalse(summary.Contains(","), "no commas: safe inside the CSV event column");
    }
}
