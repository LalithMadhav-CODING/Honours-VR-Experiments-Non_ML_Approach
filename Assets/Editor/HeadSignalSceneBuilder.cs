#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the Milestone 2 test environments (Tools ▸ Head Pose ▸ Build
/// Milestone 2 Test Scenes). Both stand the viewer at the origin, eye height
/// 1.6 m, facing +Z, and contain the full rig: XR Origin, HUD, Session Logger,
/// Head Signal + debug view + instructed-target task.
///
///  HS_AngularGrid  17 small spheres 3 m away at known head angles: centre,
///                  ±10/20/30/45° left-right, ±15/25° up-down and four 20°
///                  diagonals. Checks that the head target and angles match
///                  where the head points (E1 "fixed-target looking").
///
///  HS_Spacing      Six stations 60° apart around the viewer. Five hold a
///                  pair of spheres 30/20/15/10/5° apart (how close can two
///                  targets be and still be told apart?). The sixth tests
///                  occlusion and range: a near block, a block hidden behind
///                  it, a half-hidden block, and one beyond the 10 m range.
/// </summary>
public static class HeadSignalSceneBuilder
{
    public const string GridScenePath = "Assets/Scenes/HS_AngularGrid.unity";
    public const string SpacingScenePath = "Assets/Scenes/HS_Spacing.unity";
    public static readonly string[] ScenePaths = { GridScenePath, SpacingScenePath };

    internal static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);
    internal static readonly Vector3 RoomBoardPosition = new Vector3(1.9f, 1.65f, 2.4f);

    private const float GridDistance = 3f;
    private const float GridSphereDiameter = 0.3f; // ≈5.7° across at 3 m

    [MenuItem("Tools/Head Pose/Build Milestone 2 Test Scenes")]
    public static void BuildFromMenu()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string previous = SceneManager.GetActiveScene().path;
        BuildAll();
        if (!string.IsNullOrEmpty(previous) && !Application.isBatchMode)
            EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        Debug.Log("[HeadSignal] Built " + string.Join(", ", ScenePaths));
    }

    /// <summary>Batch-mode entry: -executeMethod HeadSignalSceneBuilder.BuildAll</summary>
    public static void BuildAll()
    {
        BuildGridScene();
        BuildSpacingScene();
        AddToBuildSettings();
        AssetDatabase.SaveAssets();
    }

    /// <summary>Builds any Milestone 2 scene that does not exist yet.</summary>
    public static bool BuildMissing()
    {
        bool built = false;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(GridScenePath) == null) { BuildGridScene(); built = true; }
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SpacingScenePath) == null) { BuildSpacingScene(); built = true; }
        if (built)
        {
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
        }
        return built;
    }

    // ---------------- angular grid ----------------

    /// <summary>(id, azimuth°, elevation°) of every grid target. Left/down are negative.</summary>
    public static readonly (string id, float az, float el)[] GridTargets =
    {
        ("C0", 0f, 0f),
        ("L10", -10f, 0f), ("R10", 10f, 0f),
        ("L20", -20f, 0f), ("R20", 20f, 0f),
        ("L30", -30f, 0f), ("R30", 30f, 0f),
        ("L45", -45f, 0f), ("R45", 45f, 0f),
        ("U15", 0f, 15f), ("U25", 0f, 25f),
        ("D15", 0f, -15f), ("D25", 0f, -25f),
        ("UL20", -20f, 20f), ("UR20", 20f, 20f),
        ("DL20", -20f, -20f), ("DR20", 20f, -20f),
    };

    /// <summary>World position at a head angle (azimuth right +, elevation up +) and distance from the eye.</summary>
    public static Vector3 AtAngle(float azimuth, float elevation, float distance) =>
        Eye + Quaternion.Euler(-elevation, azimuth, 0f) * Vector3.forward * distance;

    private static void BuildGridScene()
    {
        Scene scene = NewScene();
        Material centre = HeadPoseTestSceneBuilder.GetMaterial("HS_Centre", new Color(0.55f, 0.75f, 1.0f));
        Material horizontal = HeadPoseTestSceneBuilder.GetMaterial("Target_Rose", new Color(0.78f, 0.61f, 0.63f));
        Material vertical = HeadPoseTestSceneBuilder.GetMaterial("Target_Lavender", new Color(0.70f, 0.65f, 0.79f));
        Material diagonal = HeadPoseTestSceneBuilder.GetMaterial("Target_Sand", new Color(0.85f, 0.77f, 0.55f));

        var root = new GameObject("Angular Grid Targets");
        foreach (var (id, az, el) in GridTargets)
        {
            Material m = id == "C0" ? centre : el == 0f ? horizontal : az == 0f ? vertical : diagonal;
            Vector3 pos = AtAngle(az, el, GridDistance);
            GameObject t = CreateSphereTarget(id, pos, GridSphereDiameter, m, root.transform);
            HeadPoseTestSceneBuilder.CreateLabel(id, pos + Vector3.down * 0.24f, id == "C0" ? "CENTRE" : id, 0.014f);
            t.GetComponent<AttentionTarget>().includeInTasks = true;
        }

        CreateInfoBoard(AtAngle(0f, 40f, 3.2f), 1.9f, 0.55f,
            "ANGULAR GRID  -  targets 3 m away at the angles shown\n" + ControlHints.Both);
        CreateHeadSignalRig(AtAngle(-38f, 30f, 3.0f), "C0", repeats: 2);
        Save(scene, GridScenePath);
    }

    // ---------------- spacing + occlusion ----------------

    /// <summary>Separation (°) of the pair at each of the first five stations.</summary>
    public static readonly float[] PairSeparations = { 30f, 20f, 15f, 10f, 5f };
    public const float StationStep = 60f;
    private const float PairDistance = 3f;
    private const float PairSphereDiameter = 0.24f; // ≈4.6° across at 3 m
    public const float OcclusionAzimuth = 300f;     // sixth station
    public const float NearDistance = 2f, BackDistance = 5f, FarDistance = 12f;
    public const float BlockSize = 0.5f;

    private static void BuildSpacingScene()
    {
        Scene scene = NewScene();
        Material a = HeadPoseTestSceneBuilder.GetMaterial("Target_Sage", new Color(0.66f, 0.78f, 0.61f));
        Material b = HeadPoseTestSceneBuilder.GetMaterial("Target_Teal", new Color(0.56f, 0.72f, 0.70f));
        Material block = HeadPoseTestSceneBuilder.GetMaterial("HS_Block", new Color(0.62f, 0.52f, 0.42f));
        Material blockBack = HeadPoseTestSceneBuilder.GetMaterial("HS_BlockBack", new Color(0.80f, 0.62f, 0.45f));

        var root = new GameObject("Spacing Targets");
        for (int i = 0; i < PairSeparations.Length; i++)
        {
            float sep = PairSeparations[i];
            float centreAz = i * StationStep;
            string tag = "S" + sep.ToString("0", CultureInfo.InvariantCulture);
            Vector3 pa = AtAngle(centreAz - sep / 2f, 0f, PairDistance);
            Vector3 pb = AtAngle(centreAz + sep / 2f, 0f, PairDistance);
            CreateSphereTarget(tag + "_A", pa, PairSphereDiameter, a, root.transform);
            CreateSphereTarget(tag + "_B", pb, PairSphereDiameter, b, root.transform);
            HeadPoseTestSceneBuilder.CreateLabel(tag + " pair", AtAngle(centreAz, 8f, PairDistance),
                sep.ToString("0", CultureInfo.InvariantCulture) + "° apart", 0.022f);
            HeadPoseTestSceneBuilder.CreateLabel(tag + "_A", pa + Vector3.down * 0.22f, "A", 0.016f);
            HeadPoseTestSceneBuilder.CreateLabel(tag + "_B", pb + Vector3.down * 0.22f, "B", 0.016f);
        }

        // Occlusion / range station.
        float az = OcclusionAzimuth;
        GameObject near = CreateBlockTarget("NEAR", AtAngle(az, 0f, NearDistance), BlockSize, block, root.transform);
        // Directly behind NEAR: always hidden, never a valid target.
        GameObject behind = CreateBlockTarget("BEHIND", AtAngle(az, 0f, BackDistance), BlockSize, blockBack, root.transform);
        behind.GetComponent<AttentionTarget>().includeInTasks = false;
        // Offset by NEAR's angular half-width so about half of it peeks out.
        float nearHalf = Mathf.Atan((BlockSize / 2f) / NearDistance) * Mathf.Rad2Deg;
        CreateBlockTarget("PEEK", AtAngle(az + nearHalf, 0f, BackDistance), BlockSize, blockBack, root.transform);
        // Visible but beyond HeadSignal.maxDistance (10 m).
        GameObject far = CreateBlockTarget("FAR", AtAngle(az, 9f, FarDistance), 1.0f, block, root.transform);
        far.GetComponent<AttentionTarget>().includeInTasks = false;
        HeadPoseTestSceneBuilder.CreateLabel("Occlusion", AtAngle(az - 22f, 6f, 3f),
            "OCCLUSION + RANGE\nNEAR hides BEHIND\nPEEK is half hidden\nFAR is beyond 10 m", 0.016f);
        HeadPoseTestSceneBuilder.CreateLabel("NEAR", AtAngle(az, -10f, NearDistance), "NEAR", 0.012f);
        HeadPoseTestSceneBuilder.CreateLabel("PEEK", AtAngle(az + nearHalf + 1.5f, -5.5f, BackDistance), "PEEK", 0.025f);
        HeadPoseTestSceneBuilder.CreateLabel("FAR", AtAngle(az, 13.5f, FarDistance), "FAR", 0.06f);

        CreateInfoBoard(AtAngle(30f, 28f, 3.2f), 1.9f, 0.55f,
            "SPACING  -  pairs 30/20/15/10/5° apart, turn to each station\n" +
            "Behind-left: occlusion and range.\n" + ControlHints.Both);
        // Stations surround the viewer (up to 180° away), so allow time to find each cue.
        CreateHeadSignalRig(AtAngle(-30f, 22f, 3.0f), "", repeats: 1, holdSeconds: 6f, settleSeconds: 2.5f);
        Save(scene, SpacingScenePath);
    }

    // ---------------- shared pieces ----------------

    /// <summary>
    /// "Head Signal" object: HeadSignal, its debug view and an instructed
    /// target task whose status board sits at boardPosition (facing the eye).
    /// </summary>
    public static GameObject CreateHeadSignalRig(Vector3 boardPosition, string fixationId, int repeats,
        float holdSeconds = 3f, float settleSeconds = 1f)
    {
        var go = new GameObject("Head Signal");
        go.AddComponent<HeadSignal>();
        go.AddComponent<HeadSignalDebugView>();
        InstructedTargetTask task = go.AddComponent<InstructedTargetTask>();
        task.fixationTargetId = fixationId;
        task.repeats = repeats;
        task.holdSeconds = holdSeconds;
        task.settleSeconds = settleSeconds;

        GameObject board = CreateInfoBoard(boardPosition, 1.25f, 0.85f, "", go.transform);
        board.name = "Task Status Board";
        task.statusText = board.GetComponentInChildren<TextMesh>();
        return go;
    }

    /// <summary>Dark board with light text, facing the eye. Returns the board root.</summary>
    internal static GameObject CreateInfoBoard(Vector3 position, float width, float height, string text, Transform parent = null)
    {
        var board = new GameObject("Info Board");
        if (parent != null) board.transform.SetParent(parent, false);
        board.transform.position = position;
        board.transform.rotation = Quaternion.LookRotation(position - Eye);

        GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        bg.name = "Board Background";
        Object.DestroyImmediate(bg.GetComponent<Collider>()); // boards never block attention rays
        bg.transform.SetParent(board.transform, false);
        bg.transform.localScale = new Vector3(width, height, 1f);
        bg.GetComponent<Renderer>().sharedMaterial =
            HeadPoseTestSceneBuilder.GetMaterial("Board_Dark", new Color(0.12f, 0.16f, 0.20f));

        var textGo = new GameObject("Text");
        textGo.transform.SetParent(board.transform, false);
        textGo.transform.localPosition = new Vector3(-width / 2f + 0.06f, height / 2f - 0.06f, -0.01f);
        HeadPoseTestSceneBuilder.AddText(textGo, 0.012f, TextAnchor.UpperLeft, new Color(0.92f, 0.96f, 0.98f), text);
        FitTextToBox fit = textGo.AddComponent<FitTextToBox>();
        fit.width = width - 0.12f;
        fit.height = height - 0.12f;
        fit.maxCharacterSize = 0.012f;
        fit.Fit();
        return board;
    }

    internal static GameObject CreateSphereTarget(string id, Vector3 position, float diameter, Material m, Transform parent)
    {
        GameObject t = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        t.name = id;
        t.transform.SetParent(parent, false);
        t.transform.position = position;
        t.transform.localScale = Vector3.one * diameter;
        t.GetComponent<Renderer>().sharedMaterial = m;
        // Not static: attention targets may move (Milestone 3) and are tinted per object.
        t.AddComponent<AttentionTarget>();
        return t;
    }

    private static GameObject CreateBlockTarget(string id, Vector3 position, float size, Material m, Transform parent)
    {
        GameObject t = GameObject.CreatePrimitive(PrimitiveType.Cube);
        t.name = id;
        t.transform.SetParent(parent, false);
        t.transform.position = position;
        // Face the viewer so "half hidden" is exact.
        t.transform.rotation = Quaternion.LookRotation(new Vector3(position.x, 0f, position.z));
        t.transform.localScale = Vector3.one * size;
        t.GetComponent<Renderer>().sharedMaterial = m;
        // Not static: attention targets may move (Milestone 3) and are tinted per object.
        t.AddComponent<AttentionTarget>();
        return t;
    }

    internal static Scene NewScene()
    {
        HeadPoseTestSceneBuilder.EnsureFolder("Assets", "Scenes");
        HeadPoseTestSceneBuilder.EnsureFolder("Assets", "Materials");
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.72f, 0.76f, 0.78f);
        RenderSettings.skybox = null;

        HeadPoseTestSceneBuilder.CreateLight();
        HeadPoseTestSceneBuilder.CreateFloor();
        Camera cam = HeadPoseTestSceneBuilder.CreateXROrigin(Eye.y);
        cam.backgroundColor = new Color(0.85f, 0.89f, 0.91f);

        new GameObject("Head Pose Bootstrap").AddComponent<HeadPoseBootstrap>();
        new GameObject("Head Pose HUD").AddComponent<HeadPoseHud>();
        new GameObject("Session Logger").AddComponent<SessionLogger>();
        return scene;
    }

    internal static void Save(Scene scene, string path)
    {
        EditorSceneManager.SaveScene(scene, path);
    }

    private static void AddToBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        foreach (string path in ScenePaths)
            if (scenes.All(s => s.path != path)) scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
#endif
