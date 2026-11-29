using UnityEngine;

/// <summary>
/// Moves a test object back and forth along an axis, with optional pauses,
/// so the motion factor sees steady motion and repeated onsets:
/// position = start + axis · amplitude · sin(2π · phase / period), where the
/// phase only advances during the moving part of each move/pause cycle.
/// </summary>
[DisallowMultipleComponent]
public class SaliencyMover : MonoBehaviour
{
    [Tooltip("Direction of travel, world space.")]
    public Vector3 axis = Vector3.right;
    [Tooltip("Metres either side of the start position.")]
    [Min(0f)] public float amplitude = 0.35f;
    [Tooltip("Seconds for one full back-and-forth.")]
    [Min(0.1f)] public float period = 3f;
    [Tooltip("Seconds of movement in each cycle (0 = never pause).")]
    [Min(0f)] public float moveSeconds = 3f;
    [Tooltip("Seconds standing still in each cycle.")]
    [Min(0f)] public float pauseSeconds = 3f;

    private Vector3 start;
    private bool started;
    private float clock;

    /// <summary>True while in the moving part of the cycle.</summary>
    public bool IsMoving { get; private set; }

    private void OnEnable()
    {
        if (!started)
        {
            start = transform.position;
            started = true;
        }
    }

    private void Update()
    {
        clock += Time.deltaTime;
        transform.position = PositionAt(clock);
    }

    /// <summary>Position after t seconds of running.</summary>
    public Vector3 PositionAt(float t)
    {
        float cycle = moveSeconds + pauseSeconds;
        float phase;
        if (moveSeconds <= 0f || pauseSeconds <= 0f || cycle <= 0f)
        {
            phase = t;
            IsMoving = true;
        }
        else
        {
            int n = Mathf.FloorToInt(t / cycle);
            float inCycle = t - n * cycle;
            IsMoving = inCycle < moveSeconds;
            phase = n * moveSeconds + Mathf.Min(inCycle, moveSeconds);
        }
        Vector3 dir = axis.sqrMagnitude > 0f ? axis.normalized : Vector3.right;
        return (started ? start : transform.position) + dir * (amplitude * Mathf.Sin(2f * Mathf.PI * phase / period));
    }
}
