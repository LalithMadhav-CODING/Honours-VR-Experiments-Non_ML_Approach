#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the Milestone 3 test environment (Tools ▸ Head Pose ▸ Build
/// Milestone 3 Test Scene) and the importance table it uses.
///
///  HS_Saliency  Four stations 30° apart in front of the viewer (azimuth
///               −45, −15, +15, +45°), each a pair of spheres 3 m away, one
///               above the other (elevation +6° / −6°), in front of a grey
///               back wall. The two spheres of a pair differ in ONE factor:
///                 SIZE        SZ_SMALL 0.15 m   vs SZ_LARGE 0.45 m
///                 CONTRAST    CT_LOW wall-grey  vs CT_HIGH emissive yellow
///                 MOTION      MO_STILL          vs MO_MOVING (3 s moving, 3 s still)
///                 IMPORTANCE  IM_LOW "decor"    vs IM_HIGH "key" (look identical)
///               so each factor can be checked on its own in the headset.
/// </summary>
public static class SaliencySceneBuilder
{
    public const string ScenePath = "Assets/Scenes/HS_Saliency.unity";
    public const string TablePath = "Assets/Settings/TargetImportance.asset";

    public const float Distance = 3f;
    public const float PairElevation = 6f;
    public const float Diameter = 0.3f;
    public const float SmallDiameter = 0.15f, LargeDiameter = 0.45f;
    public static readonly float[] StationAzimuths = { -45f, -15f, 15f, 45f };

    public static readonly Color WallColour = new Color(0.50f, 0.50f, 0.52f);
    public static readonly Color NeutralColour = new Color(0.35f, 0.55f, 0.75f);
    public static readonly Color LowContrastColour = new Color(0.52f, 0.52f, 0.54f);
    public static readonly Color HighContrastColour = new Color(1.00f, 0.80f, 0.15f);
    public static readonly Color HighContrastEmission = new Color(1.2f, 0.9f, 0.2f);

    [MenuItem("Tools/Head Pose/Build Milestone 3 Test Scene")]
    public static void BuildFromMenu()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string previous = SceneManager.GetActiveScene().path;
        BuildAll();
        if (!string.IsNullOrEmpty(previous) && !Application.isBatchMode)
            EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        Debug.Log("[Saliency] Built " + ScenePath);
    }

    /// <summary>Batch-mode entry: -executeMethod SaliencySceneBuilder.BuildAll</summary>
    public static void BuildAll()
    {
        TargetImportanceTable table = GetOrCreateTable();
        BuildScene(table);
        AddToBuildSettings();
        AssetDatabase.SaveAssets();
    }

    /// <summary>The shared importance table, created with the default values if missing.</summary>
    public static TargetImportanceTable GetOrCreateTable()
    {
        var table = AssetDatabase.LoadAssetAtPath<TargetImportanceTable>(TablePath);
        if (table != null) return table;
        HeadPoseTestSceneBuilder.EnsureFolder("Assets", "Settings");
        table = ScriptableObject.CreateInstance<TargetImportanceTable>();
        table.entries = TargetImportanceTable.Defaults.ToList();
        AssetDatabase.CreateAsset(table, TablePath);
        return table;
    }

    private static void BuildScene(TargetImportanceTable table)
    {
        Scene scene = HeadSignalSceneBuilder.NewScene();

        // Back wall: the background every pair is seen against. Not a target.
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Back Wall";
        wall.transform.position = new Vector3(0f, 2.5f, 6.5f);
        wall.transform.localScale = new Vector3(16f, 6f, 0.2f);
        wall.GetComponent<Renderer>().sharedMaterial = HeadPoseTestSceneBuilder.GetMaterial("SAL_Wall", WallColour);
        wall.isStatic = true;

        Material neutral = HeadPoseTestSceneBuilder.GetMaterial("SAL_Neutral", NeutralColour);
        Material low = HeadPoseTestSceneBuilder.GetMaterial("SAL_LowContrast", LowContrastColour);
        Material high = GetEmissiveMaterial("SAL_HighContrast", HighContrastColour, HighContrastEmission);

        var root = new GameObject("Saliency Targets");
        Station(root.transform, 0, "SIZE", "small / large",
            ("SZ_SMALL", SmallDiameter, neutral, "neutral"), ("SZ_LARGE", LargeDiameter, neutral, "neutral"));
        Station(root.transform, 1, "CONTRAST", "low / high",
            ("CT_LOW", Diameter, low, "neutral"), ("CT_HIGH", Diameter, high, "neutral"));
        GameObject[] motion = Station(root.transform, 2, "MOTION", "still / moving",
            ("MO_STILL", Diameter, neutral, "neutral"), ("MO_MOVING", Diameter, neutral, "neutral"));
        Station(root.transform, 3, "IMPORTANCE", "decor / key",
            ("IM_LOW", Diameter, neutral, "decor"), ("IM_HIGH", Diameter, neutral, "key"));

        SaliencyMover mover = motion[1].AddComponent<SaliencyMover>();
        mover.axis = Vector3.right;
        mover.amplitude = 0.35f; // ±6.7° at 3 m, peak ≈ 14°/s
        mover.period = 3f;
        mover.moveSeconds = 3f;
        mover.pauseSeconds = 3f;

        HeadSignalSceneBuilder.CreateInfoBoard(HeadSignalSceneBuilder.AtAngle(0f, 30f, 3.2f), 1.9f, 0.55f,
            "SALIENCY  -  each pair differs in one factor (top / bottom)\n" +
            "Debug view (G / Y): S and z size, c contrast, m motion, i importance\n" + ControlHints.Both);

        GameObject rig = HeadSignalSceneBuilder.CreateHeadSignalRig(HeadSignalSceneBuilder.AtAngle(-78f, 12f, 3.0f), "",
            repeats: 1, holdSeconds: 4f, settleSeconds: 1.5f);
        SaliencySignal saliency = rig.AddComponent<SaliencySignal>();
        saliency.importanceTable = table;

        HeadSignalSceneBuilder.Save(scene, ScenePath);
    }

    /// <summary>One station: label above, first target on top, second below.</summary>
    private static GameObject[] Station(Transform parent, int index, string title, string subtitle,
        (string id, float diameter, Material m, string category) top,
        (string id, float diameter, Material m, string category) bottom)
    {
        float az = StationAzimuths[index];
        var result = new GameObject[2];
        int i = 0;
        foreach (var (id, diameter, m, category) in new[] { top, bottom })
        {
            float el = i == 0 ? PairElevation : -PairElevation;
            GameObject t = HeadSignalSceneBuilder.CreateSphereTarget(id, HeadSignalSceneBuilder.AtAngle(az, el, Distance),
                diameter, m, parent);
            AttentionTarget target = t.GetComponent<AttentionTarget>();
            target.category = category;
            target.includeInTasks = true;
            result[i++] = t;
        }
        // Well clear of both spheres so it never falls in their contrast ring.
        HeadPoseTestSceneBuilder.CreateLabel(title, HeadSignalSceneBuilder.AtAngle(az, 16f, Distance),
            title + "\n" + subtitle, 0.016f);
        return result;
    }

    internal static Material GetEmissiveMaterial(string name, Color colour, Color emission)
    {
        Material m = HeadPoseTestSceneBuilder.GetMaterial(name, colour);
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(m);
        }
        return m;
    }

    private static void AddToBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.All(s => s.path != ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
#endif
