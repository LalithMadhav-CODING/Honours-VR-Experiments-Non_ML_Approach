using UnityEngine;

public class HeadPoseTracker : MonoBehaviour
{
    [Header("Tracking")]
    public float rayLength = 5f;
    public bool showDebugRay = true;

    [Header("Logging")]
    public bool logPose = true;
    public float logInterval = 1f;

    private float nextLogTime;

    void Update()
    {
        // 1. Get headset position
        Vector3 headPosition = transform.position;

        // 2. Get headset rotation
        Quaternion headRotation = transform.rotation;

        // 3. Convert rotation to Euler angles
        Vector3 euler = headRotation.eulerAngles;

        // 4. Get headset forward direction
        Vector3 forward = transform.forward;

        // 5. Visualize head direction
        if (showDebugRay)
        {
            Debug.DrawRay(
                headPosition,
                forward * rayLength,
                Color.green
            );
        }

        // 6. Log data once per interval
        if (logPose && Time.time >= nextLogTime)
        {
            Debug.Log(
                $"HEAD POSE | " +
                $"Position: {headPosition:F3} | " +
                $"Pitch: {euler.x:F2} | " +
                $"Yaw: {euler.y:F2} | " +
                $"Roll: {euler.z:F2} | " +
                $"Forward: {forward:F3}"
            );

            nextLogTime = Time.time + logInterval;
        }
    }
}
