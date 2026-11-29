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
/// Runs HS_Saliency in Play mode with the camera driven by the test: the
/// mover, the saliency signal in LateUpdate, both contrast methods, the debug
/// view and the session logger together.
/// </summary>
public class SaliencyPlayTests
{
    private readonly List<string> exceptions = new List<string>();
    private string tempLogs;

    [SetUp]
    public void SetUp()
    {
        LogAssert.ignoreFailingMessages = true; // no XR runtime in CI
        exceptions.Clear();
        Application.logMessageReceived += OnLog;
        tempLogs = Path.Combine(Path.GetTempPath(), "saliency-tests-" + System.Guid.NewGuid().ToString("N"));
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
        AsyncOperation op = SceneManager.LoadSceneAsync("HS_Saliency", LoadSceneMode.Single);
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
        return cam.transform;
    }

    private static void AimAtStation(Transform head, int index)
    {
        Vector3 point = HeadSignalSceneBuilderPoint(SaliencySceneBuilderAzimuth(index));
        head.rotation = Quaternion.LookRotation(point - head.position);
    }

    // The station centre, 3 m away at eye height (mirrors SaliencySceneBuilder, which is editor-only).
    private static float SaliencySceneBuilderAzimuth(int index) => new[] { -45f, -15f, 15f, 45f }[index];

    private static Vector3 HeadSignalSceneBuilderPoint(float azimuth) =>
        new Vector3(0f, 1.6f, 0f) + Quaternion.Euler(0f, azimuth, 0f) * Vector3.forward * 3f;

    [UnityTest]
    public IEnumerator MovingTarget_ScoresMotion_AndEverythingIsLogged()
    {
        yield return Load();
        Transform head = TakeOverCamera();
        SaliencySignal signal = SaliencySignal.Instance;
        Assert.IsNotNull(signal, "SaliencySignal.Instance");
        signal.contrastMethod = ContrastMethod.Material;
        AimAtStation(head, 2);

        SessionLogger logger = SessionLogger.Instance;
        logger.loggingRate = SessionLogger.LogRate.EveryFrame;
        logger.participantId = "TEST";
        logger.StartRecording();
        string folder = SessionLogger.CurrentFolder;
        Assert.IsNotNull(folder);

        float maxMoving = 0f, maxStill = 0f;
        float end = Time.unscaledTime + 2.5f;
        while (Time.unscaledTime < end)
        {
            yield return null;
            maxMoving = Mathf.Max(maxMoving, signal.Find("MO_MOVING").Motion);
            maxStill = Mathf.Max(maxStill, signal.Find("MO_STILL").Motion);
        }
        logger.StopRecording();
        Assert.Greater(maxMoving, 0.4f, "MO_MOVING moves at up to ≈14°/s");
        Assert.Less(maxStill, 0.01f, "MO_STILL does not");

        string[] lines = File.ReadAllLines(Path.Combine(folder, "frames.csv"));
        string[] header = lines[0].Split(',');
        int Col(string n) { int i = System.Array.IndexOf(header, n); Assert.GreaterOrEqual(i, 0, "column " + n); return i; }
        Col("est_S_top"); int cMethod = Col("est_S_contrast_method");
        foreach (string id in new[] { "SZ_SMALL", "SZ_LARGE", "CT_LOW", "CT_HIGH", "MO_STILL", "MO_MOVING", "IM_LOW", "IM_HIGH" })
        {
            Col("est_S_" + id); Col("est_S_visible_" + id); Col("est_S_size_" + id);
            Col("est_S_contrast_" + id); Col("est_S_motion_" + id); Col("est_S_importance_" + id);
        }
        Col("est_H_MO_MOVING"); // head signal still there
        int cEvent = Col("event");
        var rows = lines.Skip(1).Select(l => l.Split(',')).ToList();
        Assert.IsTrue(rows.All(r => r.Length == header.Length), "every row has every column");
        Assert.IsTrue(rows[0][cEvent].Contains("saliency_config:contrast=material;"), rows[0][cEvent]);
        Assert.IsTrue(rows.All(r => r[cMethod] == "material"));
        AssertNoExceptions();
    }

    [UnityTest]
    public IEnumerator RenderedContrast_InPlay_HighBeatsLow_AndOverlaysComeBack()
    {
        if (!RenderedContrastCamera.Supported) Assert.Ignore("no graphics device (-nographics)");
        yield return Load();
        Transform head = TakeOverCamera();
        SaliencySignal signal = SaliencySignal.Instance;
        signal.contrastMethod = ContrastMethod.Rendered;
        AimAtStation(head, 1);
        HeadSignalDebugView view = Object.FindAnyObjectByType<HeadSignalDebugView>();
        view.Visible = true;

        float timeout = Time.unscaledTime + 3f;
        while ((signal.WaitingForImage || !signal.Find("CT_HIGH").ContrastFromImage) && Time.unscaledTime < timeout)
            yield return null;
        int images = signal.ContrastCamera.ImageCount;
        for (int i = 0; i < 30; i++) yield return null; // frames, not seconds: the editor can stall while compiling shaders

        Assert.AreEqual(ContrastMethod.Rendered, signal.ActiveContrastMethod);
        Assert.IsFalse(signal.WaitingForImage, "warm-up over");
        Assert.Greater(signal.ContrastCamera.ImageCount, images + 3, "images keep coming (every 3rd frame)");
        SaliencySignal.TargetState high = signal.Find("CT_HIGH"), low = signal.Find("CT_LOW");
        Assert.IsTrue(high.ContrastFromImage && low.ContrastFromImage);
        Assert.Greater(high.Contrast, low.Contrast + 0.2f, $"high {high.Contrast:F2} low {low.Contrast:F2}");

        // Hidden only while the image is taken: the HUD and the debug readouts are still drawn.
        HeadPoseHud hud = Object.FindAnyObjectByType<HeadPoseHud>();
        Assert.IsTrue(hud.GetComponentsInChildren<Renderer>().All(r => r.enabled), "HUD renderers re-enabled");
        Assert.IsTrue(Object.FindObjectsByType<ExcludeFromSaliency>(FindObjectsInactive.Exclude)
            .SelectMany(e => e.GetComponentsInChildren<Renderer>()).All(r => r.enabled), "readouts re-enabled");

        // Switching back to Material mid-run works.
        signal.contrastMethod = ContrastMethod.Material;
        yield return null;
        yield return null;
        Assert.AreEqual(ContrastMethod.Material, signal.ActiveContrastMethod);
        Assert.IsFalse(signal.Find("CT_HIGH").ContrastFromImage);
        Assert.IsNull(signal.ContrastCamera);
        AssertNoExceptions();
    }
}
