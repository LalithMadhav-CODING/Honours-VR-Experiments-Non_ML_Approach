#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the Milestone 4 room (Tools ▸ Head Pose ▸ Build Milestone 4 Room).
///
///  AttentionRoom  Five objects within arm's reach on pedestals in an arc in
///                 front of the viewer (0.6 m away horizontally, about 30° below
///                 eye level, azimuth −40 / −20 / 0 / +20 / +40°):
///                   DOOR     a small cabinet whose door opens (category door)
///                   KEY      small and plain (category key)
///                   NEUTRAL  plain sphere
///                   BRIGHT   emissive yellow sphere (high contrast)
///                   MOVING   plain sphere moving side to side, with pauses
///                 FIX, a small sphere 2.5 m ahead and 15° down, is the rest /
///                 fixation point. Grip uses what the hand touches (the key is
///                 taken, then the door opens). The full estimator runs:
///                 H, S, B and the AttentionEstimator; tasks are scored
///                 against the attended object.
///                 Three tasks, chosen with X / N: look and reach, look without
///                 acting, eyes only.
/// </summary>
public static class AttentionRoomBuilder
{
    public const string ScenePath = "Assets/Scenes/AttentionRoom.unity";

    public const float ObjectRadius = 0.6f;     // horizontal distance from the eye (m)
    public const float PedestalTop = 1.15f;     // m
    public const float SphereDiameter = 0.12f;
    public static readonly (string id, float azimuth)[] Layout =
    {
        ("DOOR", -40f), ("KEY", -20f), ("NEUTRAL", 0f), ("BRIGHT", 20f), ("MOVING", 40f),
    };
    public const string FixationId = "FIX";

    public static readonly Color PedestalColour = new Color(0.40f, 0.41f, 0.44f);
    public static readonly Color CabinetColour = new Color(0.36f, 0.26f, 0.18f);
    public static readonly Color DoorPanelColour = new Color(0.55f, 0.40f, 0.27f);
    public static readonly Color KeyColour = new Color(0.62f, 0.58f, 0.46f);
    public static readonly Color FixationColour = new Color(0.30f, 0.45f, 0.70f);

    [MenuItem("Tools/Head Pose/Build Milestone 4 Room")]
    public static void BuildFromMenu()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string previous = SceneManager.GetActiveScene().path;
        BuildAll();
        if (!string.IsNullOrEmpty(previous) && !Application.isBatchMode)
            EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        Debug.Log("[Room] Built " + ScenePath);
    }

    /// <summary>Batch-mode entry: -executeMethod AttentionRoomBuilder.BuildAll</summary>
    public static void BuildAll()
    {
        TargetImportanceTable table = SaliencySceneBuilder.GetOrCreateTable();
        BuildScene(table);
        AddToBuildSettings();
        AssetDatabase.SaveAssets();
    }

    /// <summary>Position on the arc at an azimuth, at a height.</summary>
    public static Vector3 OnArc(float azimuth, float height)
    {
        Vector3 flat = Quaternion.Euler(0f, azimuth, 0f) * Vector3.forward * ObjectRadius;
        return new Vector3(flat.x, height, flat.z);
    }

    // Faces the viewer: +Z points away from the eye, horizontally.
    private static Quaternion Facing(Vector3 position) =>
        Quaternion.LookRotation(new Vector3(position.x, 0f, position.z));

    private static void BuildScene(TargetImportanceTable table)
    {
        Scene scene = HeadSignalSceneBuilder.NewScene();

        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Back Wall";
        wall.transform.position = new Vector3(0f, 2f, 3.4f);
        wall.transform.localScale = new Vector3(8f, 4f, 0.2f);
        wall.GetComponent<Renderer>().sharedMaterial =
            HeadPoseTestSceneBuilder.GetMaterial("SAL_Wall", SaliencySceneBuilder.WallColour);
        wall.isStatic = true;

        Material pedestal = HeadPoseTestSceneBuilder.GetMaterial("ROOM_Pedestal", PedestalColour);
        Material neutral = HeadPoseTestSceneBuilder.GetMaterial("SAL_Neutral", SaliencySceneBuilder.NeutralColour);
        Material bright = SaliencySceneBuilder.GetEmissiveMaterial("SAL_HighContrast",
            SaliencySceneBuilder.HighContrastColour, SaliencySceneBuilder.HighContrastEmission);

        var root = new GameObject("Room Objects");
        foreach (var (id, az) in Layout)
        {
            GameObject p = GameObject.CreatePrimitive(PrimitiveType.Cube);
            p.name = id + " Pedestal";
            p.transform.SetParent(root.transform, false);
            p.transform.position = OnArc(az, PedestalTop / 2f);
            p.transform.rotation = Facing(p.transform.position);
            p.transform.localScale = new Vector3(0.16f, PedestalTop, 0.16f);
            p.GetComponent<Renderer>().sharedMaterial = pedestal;
            p.isStatic = true;
        }

        AttentionTarget door = null, key = null;
        Transform hinge = null;
        foreach (var (id, az) in Layout)
        {
            switch (id)
            {
                case "DOOR":
                    door = CreateCabinet(root.transform, az, out hinge);
                    break;
                case "KEY":
                    key = CreateKey(root.transform, az);
                    break;
                case "NEUTRAL":
                    Sphere(root.transform, id, az, neutral);
                    break;
                case "BRIGHT":
                    Sphere(root.transform, id, az, bright);
                    break;
                case "MOVING":
                {
                    GameObject m = Sphere(root.transform, id, az, neutral);
                    SaliencyMover mover = m.AddComponent<SaliencyMover>();
                    mover.axis = Quaternion.Euler(0f, az, 0f) * Vector3.right; // across the view
                    mover.amplitude = 0.05f; // ±4.8° at 0.6 m, peak ≈ 15°/s
                    mover.period = 2f;
                    mover.moveSeconds = 3f;
                    mover.pauseSeconds = 3f;
                    break;
                }
            }
        }

        GameObject fix = HeadSignalSceneBuilder.CreateSphereTarget(FixationId,
            HeadSignalSceneBuilder.AtAngle(0f, -15f, 2.5f), 0.08f,
            HeadPoseTestSceneBuilder.GetMaterial("ROOM_Fixation", FixationColour), root.transform);
        AttentionTarget fixTarget = fix.GetComponent<AttentionTarget>();
        fixTarget.includeInTasks = false;
        fixTarget.category = "neutral";

        HeadSignalSceneBuilder.CreateInfoBoard(HeadSignalSceneBuilder.AtAngle(62f, 8f, 2.2f), 1.25f, 0.85f,
            "ATTENTION ROOM  -  Milestone 4\n" +
            "Attention = head (H) + saliency (S) + behaviour (B), fused into A.\n" +
            "Green = attended object. Debug view (G / Y): H, S, B, A per object.\n" +
            "Grip with your hand on an object to use it:\n" +
            "take the KEY, then open the DOOR.\n\n" +
            ControlHints.Room);

        // Rig: head signal, debug view, first task and its board.
        GameObject rig = HeadSignalSceneBuilder.CreateHeadSignalRig(HeadSignalSceneBuilder.AtAngle(-62f, 8f, 2.2f),
            FixationId, repeats: 2, holdSeconds: 5f, settleSeconds: 1.5f);
        rig.name = "Attention Estimator";
        SaliencySignal saliency = rig.AddComponent<SaliencySignal>();
        saliency.importanceTable = table;
        BehaviourSignal behaviour = rig.AddComponent<BehaviourSignal>();
        AttentionEstimator estimator = rig.AddComponent<AttentionEstimator>();
        estimator.headSignal = rig.GetComponent<HeadSignal>();
        estimator.saliencySignal = saliency;
        estimator.behaviourSignal = behaviour;

        RoomGameState game = rig.AddComponent<RoomGameState>();
        game.key = key;
        game.door = door;
        game.doorHinge = hinge;
        HandInteraction hands = rig.AddComponent<HandInteraction>();
        hands.gameState = game;

        InstructedTargetTask reach = rig.GetComponent<InstructedTargetTask>();
        TextMesh board = reach.statusText;
        ConfigureTask(reach, "look_and_reach", "LOOK AND REACH",
            "Look at the object with the orange ring and reach out\nto touch it with either hand. Keep looking at it\nuntil the ring moves, then lower your hand.",
            "Look at it and reach for it", arrow: true);

        InstructedTargetTask noAct = rig.AddComponent<InstructedTargetTask>();
        CopyTiming(reach, noAct, holdSeconds: 4f, settleSeconds: 1f);
        noAct.statusText = board;
        ConfigureTask(noAct, "look_no_act", "LOOK WITHOUT ACTING",
            "Look at the object with the orange ring.\nDo NOT reach for it or press anything:\nkeep both hands resting by your sides.",
            "Just look - keep your hands still", arrow: true);

        InstructedTargetTask eyes = rig.AddComponent<InstructedTargetTask>();
        CopyTiming(reach, eyes, holdSeconds: 4f, settleSeconds: 1f);
        eyes.statusText = board;
        ConfigureTask(eyes, "eyes_only", "EYES ONLY",
            "Keep your head pointing at the blue ball (FIX).\nMove only your EYES to the object with the orange ring.",
            "Eyes only - keep your head on the blue ball", arrow: false);

        TaskSelector selector = rig.AddComponent<TaskSelector>();
        selector.tasks = new[] { reach, noAct, eyes };
        noAct.enabled = false;
        eyes.enabled = false;

        HeadSignalSceneBuilder.Save(scene, ScenePath);
    }

    private static void ConfigureTask(InstructedTargetTask task, string name, string title, string idle, string cue, bool arrow)
    {
        task.taskName = name;
        task.title = title;
        task.idleInstruction = idle;
        task.cueInstruction = cue;
        task.extraIdleLine = "X (left controller) or N: next task";
        task.scoreWith = TaskScoring.AttentionEstimate;
        task.showDirectionArrow = arrow;
    }

    private static void CopyTiming(InstructedTargetTask from, InstructedTargetTask to, float holdSeconds, float settleSeconds)
    {
        to.fixationTargetId = from.fixationTargetId;
        to.repeats = from.repeats;
        to.restSeconds = from.restSeconds;
        to.holdSeconds = holdSeconds;
        to.settleSeconds = settleSeconds;
    }

    private static GameObject Sphere(Transform parent, string id, float az, Material m)
    {
        GameObject s = HeadSignalSceneBuilder.CreateSphereTarget(id, OnArc(az, PedestalTop + SphereDiameter / 2f + 0.01f),
            SphereDiameter, m, parent);
        s.GetComponent<AttentionTarget>().category = "neutral";
        return s;
    }

    private static AttentionTarget CreateKey(Transform parent, float az)
    {
        GameObject k = GameObject.CreatePrimitive(PrimitiveType.Cube);
        k.name = "KEY";
        k.transform.SetParent(parent, false);
        k.transform.position = OnArc(az, PedestalTop + 0.03f);
        k.transform.rotation = Facing(k.transform.position);
        k.transform.localScale = new Vector3(0.14f, 0.035f, 0.05f); // long side across the view
        k.GetComponent<Renderer>().sharedMaterial = HeadPoseTestSceneBuilder.GetMaterial("ROOM_Key", KeyColour);
        AttentionTarget t = k.AddComponent<AttentionTarget>();
        t.category = "key";
        return t;
    }

    // Cabinet: one box collider on the root (its size), body and a hinged door panel as children.
    private static AttentionTarget CreateCabinet(Transform parent, float az, out Transform hinge)
    {
        Vector3 size = new Vector3(0.20f, 0.22f, 0.16f);
        var root = new GameObject("DOOR");
        root.transform.SetParent(parent, false);
        root.transform.position = OnArc(az, PedestalTop + size.y / 2f);
        root.transform.rotation = Facing(root.transform.position);
        BoxCollider box = root.AddComponent<BoxCollider>();
        box.size = size;

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        Object.DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(root.transform, false);
        body.transform.localScale = size;
        body.GetComponent<Renderer>().sharedMaterial = HeadPoseTestSceneBuilder.GetMaterial("ROOM_Cabinet", CabinetColour);

        // Hinge on the front-left edge (front = towards the viewer = local −Z).
        var hingeGo = new GameObject("Hinge");
        hingeGo.transform.SetParent(root.transform, false);
        hingeGo.transform.localPosition = new Vector3(-size.x / 2f, 0f, -size.z / 2f);
        GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        panel.name = "Door Panel";
        Object.DestroyImmediate(panel.GetComponent<Collider>());
        panel.transform.SetParent(hingeGo.transform, false);
        panel.transform.localPosition = new Vector3(size.x / 2f, 0f, -0.006f);
        panel.transform.localScale = new Vector3(size.x * 0.94f, size.y * 0.9f, 0.012f);
        panel.GetComponent<Renderer>().sharedMaterial = HeadPoseTestSceneBuilder.GetMaterial("ROOM_DoorPanel", DoorPanelColour);
        hinge = hingeGo.transform;

        AttentionTarget t = root.AddComponent<AttentionTarget>();
        t.category = "door";
        return t;
    }

    private static void AddToBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.All(s => s.path != ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
#endif
