#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// One-click scene builder for Milestone 1. Creates a calm, readable VR test
/// room with an XR Origin, a fixed reference box, five direction targets, a
/// tasks board, the head-locked HUD and a bootstrap object.
/// </summary>
public static class HeadPoseTestSceneBuilder
{
    private const string SceneFolder = "Assets/Scenes";
    private const string MaterialFolder = "Assets/Materials";
    private const string ScenePath = SceneFolder + "/HeadPoseTest.unity";

    // Assumed standing eye height; labels and the board are angled toward it.
    private static readonly Vector3 Viewer = new Vector3(0f, 1.6f, 0f);
    private static readonly Color BoardTextColour = new Color(0.92f, 0.96f, 0.98f);
    private static readonly Color LabelColour = new Color(0.13f, 0.18f, 0.22f);

    [MenuItem("Tools/Head Pose Tracking/Create Milestone 1 Test Scene")]
    public static void CreateScene()
    {
        if (!Application.isBatchMode &&
            !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        EnsureFolder("Assets", "Scenes");
        EnsureFolder("Assets", "Materials");

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.72f, 0.76f, 0.78f);
        RenderSettings.skybox = null;

        CreateLight();
        CreateFloor();
        CreateFixedBox();
        CreateTargets();
        CreateTasksBoard();
        CreateXROrigin();

        GameObject bootstrap = new GameObject("Head Pose Bootstrap");
        bootstrap.AddComponent<HeadPoseBootstrap>();
        new GameObject("Head Pose HUD").AddComponent<HeadPoseHud>();
        new GameObject("Session Logger").AddComponent<SessionLogger>(); // records only when L is pressed in Play
        HeadSignalSceneBuilder.CreateHeadSignalRig(HeadSignalSceneBuilder.RoomBoardPosition, "FIXED BOX", 2,
                holdSeconds: 6f, settleSeconds: 2.5f); // BACK is 180° away

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddToBuildSettings();
        AssetDatabase.SaveAssets();
        Debug.Log("[HeadPose] Created " + ScenePath + ". Press Play with Quest Link running.");
    }

    /// <summary>Makes the test scene the first scene of any build, once.</summary>
    private static void AddToBuildSettings()
    {
        var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
        scenes.AddRange(EditorBuildSettings.scenes.Where(s => s.path != ScenePath));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    internal static void CreateLight()
    {
        GameObject go = new GameObject("Soft Directional Light");
        Light light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.97f, 0.92f);
        light.intensity = 1.1f;
        light.shadows = LightShadows.Soft;
        go.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
    }

    internal static void CreateFloor()
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(4f, 1f, 4f);
        floor.GetComponent<Renderer>().sharedMaterial =
            GetMaterial("Floor_Sage", new Color(0.43f, 0.50f, 0.47f));
        floor.isStatic = true;
    }

    private static void CreateFixedBox()
    {
        // Centred near eye height so the head-locked panel does not cover it.
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "FIXED BOX";
        box.transform.position = new Vector3(0f, 1.45f, 3f);
        box.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
        box.GetComponent<Renderer>().sharedMaterial =
            GetMaterial("FixedBox_SoftBlue", new Color(0.50f, 0.65f, 0.78f));
        box.AddComponent<AttentionTarget>(); // not static: tinted per object

        GameObject stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
        stand.name = "FIXED BOX Stand";
        stand.transform.position = new Vector3(0f, 0.525f, 3f);
        stand.transform.localScale = new Vector3(0.25f, 1.05f, 0.25f);
        stand.GetComponent<Renderer>().sharedMaterial =
            GetMaterial("Board_Dark", new Color(0.12f, 0.16f, 0.20f));
        stand.isStatic = true;

        CreateLabel("FIXED BOX", new Vector3(0f, 2.1f, 3f), "FIXED BOX");
    }

    private static void CreateTargets()
    {
        // LEFT/RIGHT/BACK are 90/90/180 degrees from forward at eye height;
        // UP/DOWN are about 45 degrees above and below it.
        CreateTarget("LEFT", PrimitiveType.Cube, new Vector3(-3f, 1.4f, 0f),
            new Vector3(0.7f, 0.7f, 0.7f), "Target_Rose", new Color(0.78f, 0.61f, 0.63f));
        CreateTarget("RIGHT", PrimitiveType.Cube, new Vector3(3f, 1.4f, 0f),
            new Vector3(0.7f, 0.7f, 0.7f), "Target_Sage", new Color(0.66f, 0.78f, 0.61f));
        CreateTarget("BACK", PrimitiveType.Cube, new Vector3(0f, 1.4f, -3f),
            new Vector3(0.7f, 0.7f, 0.7f), "Target_Sand", new Color(0.85f, 0.77f, 0.55f));
        CreateTarget("UP", PrimitiveType.Sphere, new Vector3(0f, 3.6f, 2f),
            new Vector3(0.5f, 0.5f, 0.5f), "Target_Lavender", new Color(0.70f, 0.65f, 0.79f));
        CreateTarget("DOWN", PrimitiveType.Sphere, new Vector3(0f, 0.15f, 1.5f),
            new Vector3(0.3f, 0.3f, 0.3f), "Target_Teal", new Color(0.56f, 0.72f, 0.70f));
    }

    private static void CreateTarget(string label, PrimitiveType type, Vector3 position,
        Vector3 scale, string materialName, Color colour)
    {
        GameObject target = GameObject.CreatePrimitive(type);
        target.name = label;
        target.transform.position = position;
        target.transform.localScale = scale;
        target.GetComponent<Renderer>().sharedMaterial = GetMaterial(materialName, colour);
        target.AddComponent<AttentionTarget>(); // not static: may move, tinted per object
        CreateLabel(label, position + Vector3.up * (scale.y * 0.5f + 0.25f), label);
    }

    /// <summary>
    /// XR Origin → Camera Offset → Main Camera. simulatorEyeHeight is the
    /// Camera Offset height used when there is no XR tracking origin (XR
    /// Interaction Simulator); on a headset, floor tracking sets it to 0.
    /// </summary>
    internal static Camera CreateXROrigin(float simulatorEyeHeight = 0f)
    {
        GameObject originGo = new GameObject("XR Origin");
        XROrigin origin = originGo.AddComponent<XROrigin>();

        GameObject offsetGo = new GameObject("Camera Offset");
        offsetGo.transform.SetParent(originGo.transform, false);
        offsetGo.transform.localPosition = new Vector3(0f, simulatorEyeHeight, 0f);
        if (simulatorEyeHeight > 0f) origin.CameraYOffset = simulatorEyeHeight;
        origin.CameraFloorOffsetObject = offsetGo;
        // Floor origin: POS y is the real headset height and the virtual floor
        // matches the real one. XR Origin falls back if it is unsupported.
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;

        GameObject cameraGo = new GameObject("Main Camera");
        cameraGo.tag = "MainCamera";
        cameraGo.transform.SetParent(offsetGo.transform, false);

        Camera camera = cameraGo.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.85f, 0.89f, 0.91f);
        camera.nearClipPlane = 0.1f;
        cameraGo.AddComponent<AudioListener>();

        // Input System driver: follows a real headset and the XR Interaction Simulator.
        HeadPoseSceneSetup.AddHeadDriver(cameraGo);

        origin.Camera = camera;
        return camera;
    }

    private static void CreateTasksBoard()
    {
        GameObject board = new GameObject("Test Tasks Board");
        board.transform.position = new Vector3(-1.9f, 1.65f, 2.4f);
        // +Z away from the viewer: the readable side of Quad and TextMesh.
        board.transform.rotation = Quaternion.LookRotation(board.transform.position - Viewer);

        GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        bg.name = "Board Background";
        bg.transform.SetParent(board.transform, false);
        bg.transform.localScale = new Vector3(1.5f, 1.15f, 1f);
        bg.GetComponent<Renderer>().sharedMaterial =
            GetMaterial("Board_Dark", new Color(0.12f, 0.16f, 0.20f));

        GameObject textGo = new GameObject("Tasks");
        textGo.transform.SetParent(board.transform, false);
        textGo.transform.localPosition = new Vector3(-0.66f, 0.50f, -0.01f);
        AddText(textGo, 0.015f, TextAnchor.UpperLeft, BoardTextColour,
            "TEST TASKS\n" +
            "1 Look at FIXED BOX\n" +
            "2 Turn left -> LEFT\n" +
            "3 Turn right -> RIGHT\n" +
            "4 Look up -> UP\n" +
            "5 Look down -> DOWN\n" +
            "6 Tilt head (roll)\n" +
            "7 Step closer / away");
    }

    internal static void CreateLabel(string name, Vector3 position, string text, float characterSize = 0.035f)
    {
        GameObject label = new GameObject(name + " Label");
        label.transform.position = position;
        label.transform.rotation = Quaternion.LookRotation(position - Viewer);
        AddText(label, characterSize, TextAnchor.MiddleCenter, LabelColour, text);
    }

    internal static void AddText(GameObject go, float characterSize, TextAnchor anchor,
        Color colour, string text)
    {
        TextMesh mesh = go.AddComponent<TextMesh>();
        mesh.font = HeadPoseText.LoadFont();
        mesh.fontSize = 64;
        mesh.characterSize = characterSize;
        mesh.anchor = anchor;
        mesh.text = text;

        HeadPoseText style = go.AddComponent<HeadPoseText>();
        style.colour = colour;
        style.Apply();
    }

    internal static Material GetMaterial(string name, Color colour)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader) { name = name };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", colour);
            material.color = colour;
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.2f);
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    internal static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, child);
    }
}
#endif
