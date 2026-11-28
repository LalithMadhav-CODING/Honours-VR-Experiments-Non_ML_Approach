#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Meta;
using UnityEngine.SceneManagement;
using InputSystemTrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;
using LegacyTrackedPoseDriver = UnityEngine.SpatialTracking.TrackedPoseDriver;

/// <summary>
/// Keeps the committed test scene and settings up to date without rebuilding
/// the scene. Runs once automatically after scripts compile, and again from
/// Tools ▸ Head Pose ▸ Update Test Scene. It:
///  1. Keeps the XR Interaction Simulator opt-in: it must NOT auto-spawn while
///     a headset is connected, because the simulator removes the real OpenXR
///     HMD and leaves the camera stuck on a static simulated pose. Enable
///     Project Settings ▸ XR Plug-in Management ▸ XR Interaction Toolkit ▸
///     "Automatically Instantiate Simulator Prefab" only for no-headset testing.
///  2. Replaces the camera's legacy SpatialTracking TrackedPoseDriver with the
///     Input System TrackedPoseDriver. The simulator creates Input System
///     devices, which the legacy driver cannot see; the new driver reads both
///     the simulated HMD and a real headset over OpenXR.
///  3. Adds a "Session Logger" object (Milestone 1b); it records only when L is pressed.
///  4. Enables Meta Quest Display Utilities (Windows) so the logger can request a refresh rate.
/// </summary>
[InitializeOnLoad]
public static class HeadPoseSceneSetup
{
    private const string ScenePath = "Assets/Scenes/HeadPoseTest.unity";
    private const string SettingsPath = "Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset";
    private const string SimulatorPrefabPath =
        "Assets/Samples/XR Interaction Toolkit/3.7.0/XR Interaction Simulator/XR Interaction Simulator.prefab";

    static HeadPoseSceneSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                Run(false);
        };
    }

    [MenuItem("Tools/Head Pose/Update Test Scene")]
    private static void RunFromMenu() => Run(true);

    private static void Run(bool verbose)
    {
        bool settingsChanged = ConfigureSimulatorSettings(verbose);
        bool sceneChanged = UpgradeScene();
        settingsChanged |= EnableDisplayUtilities();
        if (settingsChanged || sceneChanged)
            Debug.Log("[HeadPose] Test scene updated. For no-headset testing, enable " +
                      "Project Settings ▸ XR Plug-in Management ▸ XR Interaction Toolkit ▸ " +
                      "Automatically Instantiate Simulator Prefab, then hold right mouse to look, WASD/QE to move. " +
                      "Logging: press L in Play to record (rate and frame rate: select 'Session Logger').");
        else if (verbose)
            Debug.Log("[HeadPose] Test scene already up to date.");
    }

    private static bool ConfigureSimulatorSettings(bool verbose)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SimulatorPrefabPath);
        if (prefab == null)
        {
            if (verbose)
                Debug.LogWarning("[HeadPose] Simulator prefab not found at " + SimulatorPrefabPath +
                                 ". Import it via Package Manager ▸ XR Interaction Toolkit ▸ Samples ▸ XR Interaction Simulator.");
            return false;
        }

        Object settings = AssetDatabase.LoadMainAssetAtPath(SettingsPath);
        if (settings == null)
        {
            if (verbose) Debug.LogWarning("[HeadPose] " + SettingsPath + " not found.");
            return false;
        }

        // The settings' C# properties are internal, so set the serialized fields.
        SerializedObject so = new SerializedObject(settings);
        SerializedProperty auto = so.FindProperty("m_AutomaticallyInstantiateSimulatorPrefab");
        SerializedProperty editorOnly = so.FindProperty("m_AutomaticallyInstantiateInEditorOnly");
        SerializedProperty classic = so.FindProperty("m_UseClassic");
        SerializedProperty prefabProp = so.FindProperty("m_SimulatorPrefab");
        if (auto == null || editorOnly == null || classic == null || prefabProp == null)
        {
            Debug.LogWarning("[HeadPose] XRDeviceSimulatorSettings fields have changed; set them by hand in " +
                             "Project Settings ▸ XR Plug-in Management ▸ XR Interaction Toolkit.");
            return false;
        }

        if (!auto.boolValue && editorOnly.boolValue && !classic.boolValue &&
            prefabProp.objectReferenceValue == prefab)
            return false;

        // Opt-in only: auto-spawning the simulator in Play mode removes the real
        // OpenXR HMD, leaving the camera on a static simulated head pose.
        // Enable it in Project Settings manually when testing without a headset.
        auto.boolValue = false;
        editorOnly.boolValue = true; // keep the simulator out of headset builds
        classic.boolValue = false;
        prefabProp.objectReferenceValue = prefab;
        so.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssetIfDirty(settings);
        return true;
    }

    private static bool EnableDisplayUtilities()
    {
        OpenXRSettings settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
        DisplayUtilitiesFeature feature = settings != null ? settings.GetFeature<DisplayUtilitiesFeature>() : null;
        if (feature == null || feature.enabled) return false;
        feature.enabled = true; // harmless if the runtime lacks XR_FB_display_refresh_rate: it disables itself
        EditorUtility.SetDirty(feature);
        AssetDatabase.SaveAssets();
        return true;
    }

    private static bool UpgradeScene()
    {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool openedHere = false;
        if (!scene.IsValid() || !scene.isLoaded)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) return false;
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            openedHere = true;
        }

        if (scene.isDirty && !openedHere && NeedsUpgrade(scene))
        {
            Debug.LogWarning("[HeadPose] Save HeadPoseTest first, then run Tools ▸ Head Pose ▸ Update Test Scene.");
            return false;
        }

        bool changed = false;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
            {
                if (!cam.CompareTag("MainCamera")) continue;
                if (cam.GetComponent<InputSystemTrackedPoseDriver>() != null) continue;

                LegacyTrackedPoseDriver legacy = cam.GetComponent<LegacyTrackedPoseDriver>();
                if (legacy != null) Object.DestroyImmediate(legacy, true);
                AddHeadDriver(cam.gameObject);
                changed = true;
            }
        }

        if (!HasLogger(scene))
        {
            GameObject loggerGo = new GameObject("Session Logger");
            SceneManager.MoveGameObjectToScene(loggerGo, scene);
            loggerGo.AddComponent<SessionLogger>();
            changed = true;
        }

        if (changed) EditorSceneManager.SaveScene(scene);
        if (openedHere) EditorSceneManager.CloseScene(scene, true);
        return changed;
    }

    private static bool HasLogger(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<SessionLogger>(true) != null) return true;
        return false;
    }

    private static bool NeedsUpgrade(Scene scene)
    {
        if (!HasLogger(scene)) return true;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
                if (cam.CompareTag("MainCamera") && cam.GetComponent<InputSystemTrackedPoseDriver>() == null)
                    return true;
        return false;
    }

    /// <summary>
    /// Input System TrackedPoseDriver bound to the generic XR HMD centre eye.
    /// Works for a real headset over OpenXR and for the simulated HMD.
    /// </summary>
    public static InputSystemTrackedPoseDriver AddHeadDriver(GameObject cameraGo)
    {
        InputSystemTrackedPoseDriver driver = cameraGo.AddComponent<InputSystemTrackedPoseDriver>();
        driver.trackingType = InputSystemTrackedPoseDriver.TrackingType.RotationAndPosition;
        driver.updateType = InputSystemTrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
        driver.positionInput = new InputActionProperty(new InputAction(
            "Head Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
        driver.rotationInput = new InputActionProperty(new InputAction(
            "Head Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
        driver.trackingStateInput = new InputActionProperty(new InputAction(
            "Head Tracking State", InputActionType.Value, "<XRHMD>/trackingState", expectedControlType: "Integer"));
        return driver;
    }
}
#endif
