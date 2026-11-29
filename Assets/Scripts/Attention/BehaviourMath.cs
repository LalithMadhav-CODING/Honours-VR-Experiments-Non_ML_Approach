using UnityEngine;

/// <summary>
/// The maths behind the behaviour signal B, kept free of scene state so it can
/// be unit-tested. Angles in degrees, distances in metres, speeds in m/s.
/// Every score is in [0, 1].
///
///   ray      controller pointing ray alignment: 1 − θ_eff / θ_ray (as H, with a narrower cone)
///   hand     max(proximity, closing × reach gate) for the nearest-scoring hand
///              proximity = 1 − d / reach                 d = hand to the object's bounds
///              closing   = 1 − exp(−v / v_ref)           v = rate the distance shrinks
///              gate      = 1 − d / approachRange         reaching for something far counts less
///   walk     walking-direction alignment × speed factor (horizontal head velocity)
///   history  1 − Π(1 − w_k · exp(−age_k / τ)) over recent interactions
/// </summary>
public static class BehaviourMath
{
    /// <summary>Alignment of a pointing ray with a target of the given radius (same form as H).</summary>
    public static float RayScore(Vector3 origin, Vector3 direction, Vector3 centre, float radius, float coneHalfAngle)
    {
        if (direction.sqrMagnitude < 1e-10f) return 0f;
        float angle = HeadSignalMath.AngleTo(origin, direction, centre);
        float rho = HeadSignalMath.AngularRadius(radius, Vector3.Distance(origin, centre));
        return HeadSignalMath.Alignment(HeadSignalMath.EffectiveAngle(angle, rho), coneHalfAngle);
    }

    /// <summary>1 when touching, falling linearly to 0 at <paramref name="reach"/>.</summary>
    public static float Proximity(float distance, float reach)
    {
        if (reach <= 0f) return 0f;
        return Mathf.Clamp01(1f - Mathf.Max(0f, distance) / reach);
    }

    /// <summary>0 when the hand is still or moving away, towards 1 as it closes in faster.</summary>
    public static float Closing(float closingSpeed, float referenceSpeed)
    {
        if (closingSpeed <= 0f || referenceSpeed <= 0f) return 0f;
        return 1f - Mathf.Exp(-closingSpeed / referenceSpeed);
    }

    /// <summary>Hand score for one hand and one object.</summary>
    public static float HandScore(float distance, float closingSpeed, float reach, float approachRange, float referenceSpeed)
    {
        float proximity = Proximity(distance, reach);
        float gate = Proximity(distance, approachRange);
        return Mathf.Max(proximity, Closing(closingSpeed, referenceSpeed) * gate);
    }

    /// <summary>
    /// Speed factor of walking: 0 below <paramref name="minSpeed"/> (leaning, head
    /// sway), 1 at <paramref name="fullSpeed"/> and above.
    /// </summary>
    public static float WalkSpeedFactor(float speed, float minSpeed, float fullSpeed)
    {
        if (speed <= minSpeed) return 0f;
        if (fullSpeed <= minSpeed || speed >= fullSpeed) return 1f;
        return (speed - minSpeed) / (fullSpeed - minSpeed);
    }

    /// <summary>
    /// Walking towards the object: alignment of the horizontal velocity with the
    /// horizontal direction to it (linear in angle, 0 at the cone edge) × speed factor.
    /// </summary>
    public static float WalkScore(Vector3 velocity, Vector3 toTarget, float coneHalfAngle, float minSpeed, float fullSpeed)
    {
        velocity.y = 0f;
        toTarget.y = 0f;
        float factor = WalkSpeedFactor(velocity.magnitude, minSpeed, fullSpeed);
        if (factor <= 0f || toTarget.sqrMagnitude < 1e-6f) return 0f;
        float angle = Vector3.Angle(velocity, toTarget);
        return HeadSignalMath.Alignment(angle, coneHalfAngle) * factor;
    }

    /// <summary>Weight of one past interaction, decaying with age (s).</summary>
    public static float Recency(float age, float decay, float weight)
    {
        if (age < 0f || decay <= 0f) return 0f;
        return Mathf.Clamp01(weight) * Mathf.Exp(-age / decay);
    }

    /// <summary>Probabilistic OR: combines evidence so that repeats add up but never pass 1.</summary>
    public static float CombineAny(float a, float b) => 1f - (1f - Mathf.Clamp01(a)) * (1f - Mathf.Clamp01(b));
}
