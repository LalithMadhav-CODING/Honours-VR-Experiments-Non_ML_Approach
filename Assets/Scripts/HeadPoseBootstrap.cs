using UnityEngine;

/// <summary>
/// Wires the scene together on Play: finds the XR camera, guarantees a
/// HeadPoseTracker on it, and gives the head-locked HUD its live target.
/// </summary>
[DisallowMultipleComponent]
public class HeadPoseBootstrap : MonoBehaviour
{
    private void Start()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            Debug.LogError("[HeadPose] No camera tagged MainCamera. Add XR Origin (VR) before pressing Play.");
            return;
        }

        if (cam.GetComponent<HeadPoseTracker>() == null)
            cam.gameObject.AddComponent<HeadPoseTracker>();

        HeadPoseHud hud = FindAnyObjectByType<HeadPoseHud>();
        if (hud == null) hud = gameObject.AddComponent<HeadPoseHud>();
        hud.Initialise(cam.transform);
    }
}
