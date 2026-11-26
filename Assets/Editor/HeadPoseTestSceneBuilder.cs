#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.SpatialTracking;

/// <summary>
/// One-click scene builder for Milestone 1. Creates a calm, readable VR test
/// room with a fixed reference box, six direction targets, a tasks board and
/// a bootstrap object. XR Origin is added manually after running this menu.
/// </summary>
public static class HeadPoseTestSceneBuilder
{
    private const string SceneFolder = "Assets/Scenes";
    private const string MaterialFolder = "Assets/Materials";
    private const string ScenePath = SceneFolder + "/HeadPoseTest.unity";

    [MenuItem("Tools/Head Pose Tracking/Create Milestone 1 Test Scene")]
    public static void CreateScene()
    {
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

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("[HeadPose] Created " + ScenePath + ". Add XR Origin (VR), then press Play.");
    }

    private static void CreateLight()
    {
        GameObject go = new GameObject("Soft Directional Light");
        Light light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.97f, 0.92f);
        light.intensity = 1.1f;
        light.shadows = LightShadows.Soft;
        go.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
    }

    private static void CreateFloor()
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
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "FIXED BOX";
        box.transform.position = new Vector3(0f, 0.6f, 3f);
        box.transform.localScale = new Vector3(1.2f, 1.2f, 1.2f);
        box.GetComponent<Renderer>().sharedMaterial =
            GetMaterial("FixedBox_SoftBlue", new Color(0.50f, 0.65f, 0.78f));
        box.isStatic = true;

        CreateLabel("FIXED BOX", new Vector3(0f, 1.45f, 3f), "FIXED BOX");
    }

    private static void CreateTargets()
    {
        CreateTarget("LEFT", PrimitiveType.Cube, new Vector3(-3f, 0.5f, 3f),
            new Vector3(0.9f, 0.9f, 0.9f), "Target_Rose", new Color(0.78f, 0.61f, 0.63f));
        CreateTarget("RIGHT", PrimitiveType.Cube, new Vector3(3f, 0.5f, 3f),
            new Vector3(0.9f, 0.9f, 0.9f), "Target_Sage", new Color(0.66f, 0.78f, 0.61f));
        CreateTarget("BACK", PrimitiveType.Cube, new Vector3(0f, 0.5f, -3f),
            new Vector3(0.9f, 0.9f, 0.9f), "Target_Sand", new Color(0.85f, 0.77f, 0.55f));
        CreateTarget("UP", PrimitiveType.Sphere, new Vector3(0f, 2.6f, 4f),
            new Vector3(0.8f, 0.8f, 0.8f), "Target_Lavender", new Color(0.70f, 0.65f, 0.79f));
        CreateTarget("DOWN", PrimitiveType.Sphere, new Vector3(0f, 0.35f, 4f),
            new Vector3(0.8f, 0.8f, 0.8f), "Target_Teal", new Color(0.56f, 0.72f, 0.70f));
    }

    private static void CreateTarget(string label, PrimitiveType type, Vector3 position,
        Vector3 scale, string materialName, Color colour)
    {
        GameObject target = GameObject.CreatePrimitive(type);
        target.name = label;
        target.transform.position = position;
        target.transform.localScale = scale;
        target.GetComponent<Renderer>().sharedMaterial = GetMaterial(materialName, colour);
        target.isStatic = true;
        CreateLabel(label, position + Vector3.up * (scale.y * 0.5f + 0.25f), label);
    }

    private static void CreateXROrigin()
    {
        GameObject originGo = new GameObject("XR Origin");
        XROrigin origin = originGo.AddComponent<XROrigin>();

        GameObject offsetGo = new GameObject("Camera Offset");
        offsetGo.transform.SetParent(originGo.transform, false);
        origin.CameraFloorOffsetObject = offsetGo;

        GameObject cameraGo = new GameObject("Main Camera");
        cameraGo.tag = "MainCamera";
        cameraGo.transform.SetParent(offsetGo.transform, false);

        Camera camera = cameraGo.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.85f, 0.89f, 0.91f);
        camera.nearClipPlane = 0.1f;
        cameraGo.AddComponent<AudioListener>();

        TrackedPoseDriver driver = cameraGo.AddComponent<TrackedPoseDriver>();
        driver.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRDevice, TrackedPoseDriver.TrackedPose.Center);
        driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;

        origin.Camera = camera;
    }

    private static void CreateTasksBoard()
    {
        GameObject board = new GameObject("Test Tasks Board");
        board.transform.position = new Vector3(-2.4f, 1.7f, 3.2f);
        board.transform.rotation = Quaternion.LookRotation(
            new Vector3(0f, 1.6f, 0f) - board.transform.position);

        GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        bg.name = "Board Background";
        bg.transform.SetParent(board.transform, false);
        bg.transform.localScale = new Vector3(1.5f, 1.05f, 1f);
        bg.GetComponent<Renderer>().sharedMaterial =
            GetMaterial("Board_Dark", new Color(0.12f, 0.16f, 0.20f));

        GameObject textGo = new GameObject("Tasks");
        textGo.transform.SetParent(board.transform, false);
        textGo.transform.localPosition = new Vector3(-0.67f, 0.45f, 0.01f);
        TextMesh text = textGo.AddComponent<TextMesh>();
        text.font = LoadFont();
        text.fontSize = 64;
        text.characterSize = 0.03f;
        text.anchor = TextAnchor.UpperLeft;
        text.color = new Color(0.92f, 0.96f, 0.98f);
        text.text =
            "TEST TASKS\n" +
            "1 Look at FIXED BOX\n" +
            "2 Turn left -> LEFT\n" +
            "3 Turn right -> RIGHT\n" +
            "4 Look up -> UP\n" +
            "5 Look down -> DOWN\n" +
            "6 Tilt head (roll)\n" +
            "7 Step closer / away";
    }

    private static void CreateLabel(string name, Vector3 position, string text)
    {
        GameObject label = new GameObject(name + " Label");
        label.transform.position = position;
        label.transform.rotation = Quaternion.LookRotation(
            new Vector3(-position.x, 0f, -position.z));
        TextMesh mesh = label.AddComponent<TextMesh>();
        mesh.font = LoadFont();
        mesh.fontSize = 64;
        mesh.characterSize = 0.04f;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.color = new Color(0.13f, 0.18f, 0.22f);
        mesh.text = text;
    }

    private static Material GetMaterial(string name, Color colour)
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

    private static Font LoadFont()
    {
        Font font = null;
        try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
        catch { /* fallback below */ }
        if (font == null)
        {
            try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
            catch { /* built-in font unavailable */ }
        }
        if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 64);
        return font;
    }

    private static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, child);
    }
}
#endif
