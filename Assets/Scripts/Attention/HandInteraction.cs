using UnityEngine;
using UnityEngine.InputSystem;
using XRController = UnityEngine.InputSystem.XR.XRController;

/// <summary>
/// Turns controller presses into interaction evidence for the behaviour
/// signal's history cue (Milestone 4):
///
///  - grip on either controller with the hand within <see cref="touchDistance"/>
///    of a target: <b>used</b> (the nearest one);
///  - grip with no target in reach but the controller pointing at one: <b>attempted</b>;
///  - keyboard <see cref="useKey"/> (editor / simulator, no real hands): uses the
///    currently attended object (<see cref="AttentionEstimator"/>), logged with source "keyboard".
///
/// Each use is passed to <see cref="RoomGameState"/> (if present) so the room
/// reacts: the key is taken, the door opens.
/// </summary>
[DisallowMultipleComponent]
public class HandInteraction : MonoBehaviour
{
    [Tooltip("Hand-to-object distance (m, to its bounds) that counts as touching.")]
    [Min(0.01f)] public float touchDistance = 0.12f;
    [Tooltip("Pointing within this angle (deg) of an out-of-reach object counts as an attempt.")]
    [Range(1f, 45f)] public float attemptConeHalfAngle = 10f;
    [Tooltip("Grip buttons of both controllers.")]
    public bool controllerControls = true;
    [Tooltip("Uses the attended object (no hands needed).")]
    public Key useKey = Key.F;
    public RoomGameState gameState;

    private InputAction leftGrip, rightGrip;

    private void OnEnable()
    {
        if (gameState == null) gameState = GetComponent<RoomGameState>();
        if (!controllerControls) return;
        // Bound by usage: works with OpenXR controllers and the XR Interaction Simulator.
        leftGrip ??= new InputAction("Interact (left)", InputActionType.Button, "<XRController>{LeftHand}/gripButton");
        rightGrip ??= new InputAction("Interact (right)", InputActionType.Button, "<XRController>{RightHand}/gripButton");
        leftGrip.Enable();
        rightGrip.Enable();
    }

    private void OnDisable()
    {
        leftGrip?.Disable();
        rightGrip?.Disable();
    }

    private void OnDestroy()
    {
        leftGrip?.Dispose();
        rightGrip?.Dispose();
    }

    private void Update()
    {
        Transform space = Camera.main != null ? Camera.main.transform.parent : null;
        if (leftGrip != null && leftGrip.WasPressedThisFrame())
            Interact(BehaviourSignal.ReadController(XRController.leftHand, space), "left");
        if (rightGrip != null && rightGrip.WasPressedThisFrame())
            Interact(BehaviourSignal.ReadController(XRController.rightHand, space), "right");

        Keyboard kb = Keyboard.current;
        if (kb != null && kb[useKey].wasPressedThisFrame)
        {
            AttentionTarget attended = AttentionEstimator.Instance != null ? AttentionEstimator.Instance.EstimatedAttentionTarget : null;
            if (attended != null) Use(attended, "keyboard");
        }
    }

    /// <summary>A grip press by one hand: use what it touches, else attempt what it points at.</summary>
    public AttentionTarget Interact(BehaviourSignal.HandSample hand, string source)
    {
        if (!hand.Tracked) return null;
        AttentionTarget touched = Nearest(hand.Position, out float distance);
        if (touched != null && distance <= touchDistance)
        {
            Use(touched, source);
            return touched;
        }
        AttentionTarget pointed = PointedAt(hand);
        if (pointed != null)
        {
            BehaviourSignal.ReportInteraction(pointed, InteractionKind.Attempted, source);
            return pointed;
        }
        return null;
    }

    public void Use(AttentionTarget target, string source)
    {
        BehaviourSignal.ReportInteraction(target, InteractionKind.Used, source);
        if (gameState != null) gameState.OnUsed(target);
    }

    /// <summary>Target whose bounds are nearest to a point.</summary>
    public static AttentionTarget Nearest(Vector3 point, out float distance)
    {
        AttentionTarget best = null;
        distance = float.PositiveInfinity;
        foreach (AttentionTarget t in AttentionTarget.All)
        {
            if (t == null) continue;
            float d = Mathf.Sqrt(t.WorldBounds.SqrDistance(point));
            if (d < distance) { distance = d; best = t; }
        }
        return best;
    }

    private AttentionTarget PointedAt(BehaviourSignal.HandSample hand)
    {
        AttentionTarget best = null;
        float bestScore = 0f;
        foreach (AttentionTarget t in AttentionTarget.All)
        {
            if (t == null) continue;
            float s = BehaviourMath.RayScore(hand.RayOrigin, hand.RayDirection, t.AimPoint, t.Radius, attemptConeHalfAngle);
            if (s > bestScore) { bestScore = s; best = t; }
        }
        return best;
    }
}
