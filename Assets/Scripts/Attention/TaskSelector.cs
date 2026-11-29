using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Several <see cref="InstructedTargetTask"/>s in one scene sharing one status
/// board: only the chosen one is enabled (so only it answers T / B). Left
/// primary (X on Quest) or <see cref="nextKey"/> moves to the next task while
/// none is running. Logs task_selected:&lt;taskName&gt;.
/// </summary>
[DisallowMultipleComponent]
public class TaskSelector : MonoBehaviour
{
    public InstructedTargetTask[] tasks = new InstructedTargetTask[0];
    public Key nextKey = Key.N;
    [Tooltip("Left primary button (X on Quest) also chooses the next task.")]
    public bool controllerControls = true;
    [Min(0)] public int startIndex = 0;

    public int Index { get; private set; } = -1;
    public InstructedTargetTask Selected => Index >= 0 && Index < tasks.Length ? tasks[Index] : null;

    private InputAction nextAction;

    private void Awake() => Select(Mathf.Clamp(startIndex, 0, Mathf.Max(0, tasks.Length - 1)), log: false);

    private void OnEnable()
    {
        if (!controllerControls) return;
        nextAction ??= new InputAction("Next Task", InputActionType.Button, "<XRController>{LeftHand}/primaryButton");
        nextAction.Enable();
    }

    private void OnDisable() => nextAction?.Disable();

    private void OnDestroy() => nextAction?.Dispose();

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        bool pressed = kb != null && kb[nextKey].wasPressedThisFrame;
        if (controllerControls && nextAction != null && nextAction.WasPressedThisFrame()) pressed = true;
        if (!pressed || tasks.Length == 0) return;
        if (Selected != null && Selected.IsRunning) return; // finish or abort (B / T) first
        Select((Index + 1) % tasks.Length);
    }

    /// <summary>Enables task i and disables the others.</summary>
    public void Select(int i, bool log = true)
    {
        if (tasks.Length == 0) return;
        i = Mathf.Clamp(i, 0, tasks.Length - 1);
        for (int k = 0; k < tasks.Length; k++)
            if (tasks[k] != null && k != i) tasks[k].enabled = false;
        Index = i;
        if (tasks[i] != null)
        {
            tasks[i].enabled = true;
            if (log) SessionLogger.LogEvent("task_selected:" + tasks[i].taskName);
        }
    }
}
