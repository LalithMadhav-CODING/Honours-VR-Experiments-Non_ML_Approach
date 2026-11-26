#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

/// <summary>
/// Configures OpenXR for Windows standalone once, so the committed project
/// runs through Meta Quest Link without any manual toggles.
/// </summary>
public static class HeadPoseProjectSetup
{
    private const string SettingsPath = "Assets/XR/XRGeneralSettings.asset";

    [MenuItem("Tools/Head Pose Tracking/Configure OpenXR (Windows)")]
    public static void Configure()
    {
        if (!AssetDatabase.IsValidFolder("Assets/XR"))
            AssetDatabase.CreateFolder("Assets", "XR");

        XRGeneralSettingsPerBuildTarget perTarget =
            AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(SettingsPath);
        if (perTarget == null)
        {
            perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(perTarget, SettingsPath);
        }

        // Register the asset so XR Plug-in Management actually uses it.
        EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, perTarget, true);

        BuildTargetGroup group = BuildTargetGroup.Standalone;
        if (!perTarget.HasSettingsForBuildTarget(group))
            perTarget.CreateDefaultSettingsForBuildTarget(group);
        if (!perTarget.HasManagerSettingsForBuildTarget(group))
            perTarget.CreateDefaultManagerSettingsForBuildTarget(group);

        XRManagerSettings manager = perTarget.ManagerSettingsForBuildTarget(group);
        bool assigned = XRPackageMetadataStore.AssignLoader(
            manager, "UnityEngine.XR.OpenXR.OpenXRLoader", group);
        Debug.Log("[HeadPose] OpenXR loader assigned: " + assigned);

        OpenXRSettings settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
        if (settings == null)
        {
            Debug.LogWarning("[HeadPose] OpenXRSettings not created yet; OpenXR may need an Editor restart.");
        }
        else
        {
            FeatureHelpers.RefreshFeatures(group);
            settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);

            OculusTouchControllerProfile profile = settings.GetFeature<OculusTouchControllerProfile>();
            if (profile != null) profile.enabled = true;
            if (profile != null) EditorUtility.SetDirty(profile);

            EditorUtility.SetDirty(settings);
        }

        // Keep Play mode running while the Link app or another window has focus.
        PlayerSettings.runInBackground = true;

        EditorUtility.SetDirty(perTarget);
        EditorUtility.SetDirty(manager);
        AssetDatabase.SaveAssets();
    }

    public static void ConfigureAndBuildScene()
    {
        Configure();
        HeadPoseTestSceneBuilder.CreateScene();
    }
}
#endif
