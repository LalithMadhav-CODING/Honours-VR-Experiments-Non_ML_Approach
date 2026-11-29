#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Management;

/// <summary>
/// Play without a headset, with no setting to remember: about a second after
/// Play starts, if no headset is active, the XR Interaction Simulator is
/// added (hold right mouse to look, WASD/QE to move). With the Quest
/// connected over Link nothing is added, so the simulator can never take
/// over the real headset (the "camera stuck facing one way" bug).
///
/// Off switch: Tools ▸ Head Pose ▸ Simulator When No Headset (per user, kept
/// in EditorPrefs). Skipped in batch mode and test runs. If XRI's own
/// "Automatically Instantiate Simulator Prefab" is ticked, XRI spawns it
/// itself and this does nothing.
/// </summary>
[InitializeOnLoad]
public static class SimulatorAutoSpawn
{
    public const string SimulatorPrefabPath =
        "Assets/Samples/XR Interaction Toolkit/3.7.0/XR Interaction Simulator/XR Interaction Simulator.prefab";
    private const string MenuPath = "Tools/Head Pose/Simulator When No Headset";
    private const string PrefKey = "HeadPose.SimulatorWhenNoHeadset";

    /// <summary>Seconds after entering Play before deciding (OpenXR starts before the scene loads).</summary>
    public const double DecisionDelay = 1.0;

    public static bool Enabled
    {
        get => EditorPrefs.GetBool(PrefKey, true);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    private static double decideAt = -1;

    static SimulatorAutoSpawn()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem(MenuPath)]
    private static void Toggle()
    {
        Enabled = !Enabled;
        Debug.Log("[HeadPose] Simulator when no headset: " + (Enabled ? "on" : "off"));
    }

    [MenuItem(MenuPath, true)]
    private static bool ToggleValidate()
    {
        Menu.SetChecked(MenuPath, Enabled);
        return true;
    }

    private static void OnPlayModeChanged(PlayModeStateChange change)
    {
        EditorApplication.update -= WaitThenDecide;
        if (change != PlayModeStateChange.EnteredPlayMode || Application.isBatchMode || !Enabled) return;
        decideAt = EditorApplication.timeSinceStartup + DecisionDelay;
        EditorApplication.update += WaitThenDecide;
    }

    private static void WaitThenDecide()
    {
        if (!EditorApplication.isPlaying)
        {
            EditorApplication.update -= WaitThenDecide;
            return;
        }
        if (EditorApplication.timeSinceStartup < decideAt) return;
        EditorApplication.update -= WaitThenDecide;

        if (HeadsetActive(out string reason))
        {
            Debug.Log("[HeadPose] Headset active (" + reason + "): XR Interaction Simulator not added.");
            return;
        }
        Spawn(reason);
    }

    /// <summary>
    /// True when an XR loader is running a display and a head device is
    /// reported. reason says what was found (or missing).
    /// </summary>
    public static bool HeadsetActive(out string reason)
    {
        XRManagerSettings manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
        XRLoader loader = manager != null ? manager.activeLoader : null;
        if (loader == null)
        {
            reason = "no XR loader running — Link not connected or OpenXR failed to start";
            return false;
        }
        var display = loader.GetLoadedSubsystem<XRDisplaySubsystem>();
        if (display == null || !display.running)
        {
            reason = "XR loader " + loader.name + " has no running display";
            return false;
        }
        var heads = new List<InputDevice>();
        InputDevices.GetDevicesAtXRNode(XRNode.Head, heads);
        foreach (InputDevice d in heads)
        {
            if (!d.isValid) continue;
            // Ignore a simulated head (e.g. left over from XRI's own simulator).
            if (d.name != null && d.name.Contains("Simulated")) continue;
            reason = loader.name + ", " + d.name;
            return true;
        }
        reason = "display running but no head device";
        return false;
    }

    private static void Spawn(string reason)
    {
        if (XRInteractionSimulator.instance != null) return; // XRI's setting already added one
        if (IsTestScene()) return;

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SimulatorPrefabPath);
        if (prefab == null)
        {
            Debug.LogWarning("[HeadPose] No headset, and the XR Interaction Simulator prefab is missing at " +
                             SimulatorPrefabPath + ". Import it via Package Manager ▸ XR Interaction Toolkit ▸ Samples.");
            return;
        }
        GameObject sim = Object.Instantiate(prefab);
        sim.name = prefab.name;
        Object.DontDestroyOnLoad(sim);
        Debug.Log("[HeadPose] No headset (" + reason + "): XR Interaction Simulator added. " +
                  "Hold right mouse to look, WASD/QE to move. Turn off: " + MenuPath.Replace("/", " ▸ "));
    }

    private static bool IsTestScene()
    {
        Scene s = SceneManager.GetActiveScene();
        return s.IsValid() && s.name.StartsWith("InitTestScene");
    }
}
#endif
