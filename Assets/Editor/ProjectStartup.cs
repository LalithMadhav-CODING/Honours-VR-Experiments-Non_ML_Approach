using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// When the project is opened, shows every test scene in the Hierarchy:
/// <c>HeadPoseTest</c> is opened and active, and the other scenes in Build
/// Settings (<c>HS_AngularGrid</c>, <c>HS_Spacing</c>) are listed beneath it
/// as <b>unloaded</b>. Each scene has its own XR rig, so only one should be
/// loaded at a time: right-click a scene in the Hierarchy ▸ Load Scene / Unload
/// Scene, or Set Active Scene, to switch.
///
/// Runs once per editor launch (not after every recompile) and never in batch
/// mode. If you are already working in a scene that is not one of the test
/// scenes, it leaves your scenes alone. Tools ▸ Head Pose ▸ Show All Test Scenes
/// does the same on demand.
/// </summary>
[InitializeOnLoad]
public static class ProjectStartup
{
    private const string DefaultScenePath = "Assets/Scenes/HeadPoseTest.unity";
    private const string ShownKey = "HeadPose.ProjectStartup.shownScenes";

    static ProjectStartup()
    {
        if (Application.isBatchMode) return;
        if (SessionState.GetBool(ShownKey, false)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetBool(ShownKey, true);
            ShowTestScenes(false);
        };
    }

    [MenuItem("Tools/Head Pose/Show All Test Scenes")]
    private static void ShowFromMenu() => ShowTestScenes(true);

    private static void ShowTestScenes(bool fromMenu)
    {
        string[] testScenes = EditorBuildSettings.scenes
            .Select(s => s.path)
            .Where(p => !string.IsNullOrEmpty(p) && AssetDatabase.LoadAssetAtPath<SceneAsset>(p) != null)
            .ToArray();
        if (testScenes.Length == 0) return;

        Scene active = SceneManager.GetActiveScene();
        bool untitled = string.IsNullOrEmpty(active.path);

        if (untitled)
        {
            // Fresh project / nothing open: open the main test room.
            if (active.isDirty && !fromMenu) return; // never throw away unsaved work
            if (active.isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string first = testScenes.Contains(DefaultScenePath) ? DefaultScenePath : testScenes[0];
            EditorSceneManager.OpenScene(first, OpenSceneMode.Single);
        }
        else if (!fromMenu && !testScenes.Contains(active.path))
        {
            return; // working in some other scene: leave it as it is
        }

        // List the rest beneath it, unloaded (no second XR rig in the scene).
        foreach (string path in testScenes)
        {
            Scene s = SceneManager.GetSceneByPath(path);
            if (s.IsValid()) continue; // already in the Hierarchy (loaded or not)
            EditorSceneManager.OpenScene(path, OpenSceneMode.AdditiveWithoutLoading);
        }

        Debug.Log("[HeadPose] Test scenes are listed in the Hierarchy. Load one at a time " +
                  "(right-click ▸ Load Scene / Unload Scene). Project guide: select Assets/Readme.");
    }
}
