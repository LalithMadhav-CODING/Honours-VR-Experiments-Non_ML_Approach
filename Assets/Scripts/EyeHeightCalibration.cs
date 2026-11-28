using System.Globalization;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Puts the eyes at the height the test scenes were designed for
/// (<see cref="designEyeHeight"/>, 1.6 m), so every target sits at its
/// intended angle whether the participant stands or sits, and whatever the
/// headset's floor level says.
///
/// Once a headset is tracking (and again whenever <see cref="Recalibrate"/> is
/// called, e.g. at the start of the instructed-look task) it moves the XR
/// Origin vertically so the camera ends up at the design height. Only the
/// height changes; position and facing are left to the headset's recenter.
/// Without a tracked headset (batch tests, no XR) it does nothing.
///
/// Logged as the event <c>eye_height_calibrated:head=…,shift=…</c>.
/// Added at runtime by <see cref="HeadPoseBootstrap"/>.
/// </summary>
[DisallowMultipleComponent]
public class EyeHeightCalibration : MonoBehaviour
{
    [Tooltip("Eye height the scenes are laid out for (metres above the scene floor).")]
    public float designEyeHeight = 1.6f;
    [Tooltip("Seconds of tracking before the first calibration, so the pose has settled.")]
    public float settleSeconds = 0.5f;
    [Tooltip("Turn off to keep the headset's own floor height.")]
    public bool calibrate = true;

    public static EyeHeightCalibration Instance { get; private set; }

    /// <summary>Vertical shift applied to the XR Origin by the last calibration (metres).</summary>
    public float AppliedShift { get; private set; }
    public bool Calibrated { get; private set; }

    private Transform head;
    private Transform origin;
    private float trackedSince = -1f;

    public void Initialise(Transform headTransform)
    {
        head = headTransform;
        origin = headTransform != null ? headTransform.root : null; // XR Origin (top of the rig)
    }

    private void OnEnable() => Instance = this;

    private void OnDisable()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Re-measure now (if a headset is tracking).</summary>
    public static void Recalibrate()
    {
        if (Instance != null) Instance.Apply();
    }

    private void Update()
    {
        if (Calibrated || !calibrate) return;
        if (!HeadsetTracked())
        {
            trackedSince = -1f;
            return;
        }
        if (trackedSince < 0f) trackedSince = Time.unscaledTime;
        if (Time.unscaledTime - trackedSince >= settleSeconds) Apply();
    }

    private void Apply()
    {
        if (!calibrate || head == null || origin == null || origin == head || !HeadsetTracked()) return;
        float shift = designEyeHeight - head.position.y;
        origin.position += Vector3.up * shift;
        AppliedShift = shift;
        Calibrated = true;

        CultureInfo c = CultureInfo.InvariantCulture;
        float measured = head.position.y - shift;
        SessionLogger.LogEvent(string.Format(c, "eye_height_calibrated:head={0:F2},shift={1:F2}", measured, shift));
        Debug.Log(string.Format(c, "[HeadPose] Eye height {0:F2} m -> {1:F2} m (XR Origin moved {2:+0.00;-0.00} m).",
            measured, designEyeHeight, shift));
    }

    private static bool HeadsetTracked()
    {
        InputDevice hmd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        return hmd.isValid && hmd.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked;
    }
}
