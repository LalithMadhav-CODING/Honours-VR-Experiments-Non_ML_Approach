using UnityEngine;

/// <summary>
/// Minimal game state for the Milestone 4 room, so interactions have visible
/// consequences and game importance changes with play:
///
///  - using the KEY takes it (it spins while held) or puts it back; while it is
///    held the door matters more (importance 1.0) and the key less (0.2);
///  - using the DOOR opens / closes it while the key is held, else it rattles (locked).
///
/// Events: key_taken, key_returned, door_open, door_close, door_locked.
/// </summary>
[DisallowMultipleComponent]
public class RoomGameState : MonoBehaviour
{
    public AttentionTarget key;
    public AttentionTarget door;
    [Tooltip("Child of the door that swings open (rotates about its local Y).")]
    public Transform doorHinge;
    [Range(0f, 150f)] public float doorOpenAngle = 100f;
    [Min(0.05f)] public float doorSwingSeconds = 0.6f;
    [Tooltip("Degrees per second the key spins while held.")]
    public float keySpinSpeed = 90f;

    public bool KeyHeld { get; private set; }
    public bool DoorOpen { get; private set; }

    private float doorAngle;
    private float rattleUntil;
    private Quaternion keyRestRotation;
    private bool haveKeyRest;

    private void Start()
    {
        if (key != null) { keyRestRotation = key.transform.localRotation; haveKeyRest = true; }
    }

    /// <summary>Called by <see cref="HandInteraction"/> after a use.</summary>
    public void OnUsed(AttentionTarget target)
    {
        if (target == null) return;
        if (target == key) ToggleKey();
        else if (target == door) UseDoor();
    }

    private void ToggleKey()
    {
        KeyHeld = !KeyHeld;
        SessionLogger.LogEvent(KeyHeld ? "key_taken" : "key_returned");
        if (KeyHeld)
        {
            if (door != null) door.SetImportance(1f);
            key.SetImportance(0.2f);
        }
        else
        {
            if (door != null) door.ClearImportance();
            key.ClearImportance();
            if (haveKeyRest) key.transform.localRotation = keyRestRotation;
        }
    }

    private void UseDoor()
    {
        if (!KeyHeld)
        {
            rattleUntil = Time.time + 0.4f;
            SessionLogger.LogEvent("door_locked");
            return;
        }
        DoorOpen = !DoorOpen;
        SessionLogger.LogEvent(DoorOpen ? "door_open" : "door_close");
    }

    private void Update()
    {
        if (KeyHeld && key != null)
            key.transform.Rotate(Vector3.up, keySpinSpeed * Time.deltaTime, Space.World);

        if (doorHinge == null) return;
        float targetAngle = DoorOpen ? doorOpenAngle : 0f;
        doorAngle = Mathf.MoveTowards(doorAngle, targetAngle, doorOpenAngle / doorSwingSeconds * Time.deltaTime);
        float rattle = Time.time < rattleUntil ? Mathf.Sin(Time.time * 60f) * 3f : 0f;
        doorHinge.localRotation = Quaternion.Euler(0f, -(doorAngle + rattle), 0f);
    }
}
