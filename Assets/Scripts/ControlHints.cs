/// <summary>
/// One place for the control hints shown on in-scene boards, so the Quest
/// buttons and keyboard keys stay in step with the scripts that read them
/// (SessionLogger, InstructedTargetTask, HeadSignalDebugView, HeadPoseHud,
/// HandInteraction, TaskSelector).
/// </summary>
public static class ControlHints
{
    /// <summary>Quest 2 controller buttons.</summary>
    public const string Quest =
        "QUEST:  A record on/off   B task   Y head-signal view   L-trigger HUD   R-trigger quit";

    /// <summary>Keyboard (editor / simulator).</summary>
    public const string Keys =
        "KEYS:   L record   T task   G head-signal view   U HUD";

    /// <summary>Both lines.</summary>
    public const string Both = Quest + "\n" + Keys;

    /// <summary>Extra controls in the Milestone 4 room (HandInteraction, TaskSelector).</summary>
    public const string Room =
        "ROOM:   grip = use what your hand touches (point + grip = try)   X / N next task   F use attended object";
}
