using UnityEngine;

/// <summary>
/// The maths behind the head signal H, kept free of scene state so it can be
/// unit-tested. All angles are in degrees.
///
///   θ      angle between head forward and the direction to the target centre
///   ρ      angular radius of the target = asin(r / d)
///   θ_eff  max(0, θ − ρ): 0 while the head ray is anywhere on the target
///   align  1 − θ_eff / θ_cone inside the cone, else 0
///   stab   1 when the head is slow, falling linearly to a floor when fast
///   H      align × stab
/// </summary>
public static class HeadSignalMath
{
    /// <summary>Angle (deg) between the head forward and the direction to a point.</summary>
    public static float AngleTo(Vector3 headPosition, Vector3 headForward, Vector3 point)
    {
        Vector3 dir = point - headPosition;
        if (dir.sqrMagnitude < 1e-10f) return 0f;
        return Vector3.Angle(headForward, dir);
    }

    /// <summary>Angular radius (deg) of a sphere of radius r at distance d; 90 when inside it.</summary>
    public static float AngularRadius(float radius, float distance)
    {
        if (radius <= 0f) return 0f;
        if (distance <= radius) return 90f;
        return Mathf.Asin(radius / distance) * Mathf.Rad2Deg;
    }

    public static float EffectiveAngle(float centreAngle, float angularRadius) =>
        Mathf.Max(0f, centreAngle - angularRadius);

    /// <summary>1 at the centre of the cone, falling linearly to 0 at its edge.</summary>
    public static float Alignment(float effectiveAngle, float coneHalfAngle)
    {
        if (coneHalfAngle <= 0f || effectiveAngle >= coneHalfAngle) return 0f;
        return 1f - effectiveAngle / coneHalfAngle;
    }

    /// <summary>
    /// Head stability weight: 1 at or below slowSpeed (deg/s), falling linearly
    /// to floor at fastSpeed and above.
    /// </summary>
    public static float Stability(float speed, float slowSpeed, float fastSpeed, float floor)
    {
        floor = Mathf.Clamp01(floor);
        if (speed <= slowSpeed) return 1f;
        if (speed >= fastSpeed || fastSpeed <= slowSpeed) return floor;
        float t = (speed - slowSpeed) / (fastSpeed - slowSpeed);
        return Mathf.Lerp(1f, floor, t);
    }

    /// <summary>World-axis angular velocity (deg/s) between two orientations dt seconds apart.</summary>
    public static Vector3 AngularVelocity(Quaternion from, Quaternion to, float dt)
    {
        if (dt <= 0f) return Vector3.zero;
        Quaternion delta = to * Quaternion.Inverse(from);
        if (delta.w < 0f) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w); // shortest arc
        delta.ToAngleAxis(out float angle, out Vector3 axis);
        if (float.IsNaN(axis.x) || float.IsInfinity(axis.x) || angle < 1e-4f) return Vector3.zero;
        return axis.normalized * (angle / dt);
    }

    /// <summary>Weight of the new sample in an exponential moving average with time constant tau.</summary>
    public static float EmaAlpha(float dt, float tau)
    {
        if (tau <= 0f) return 1f;
        if (dt <= 0f) return 0f;
        return 1f - Mathf.Exp(-dt / tau);
    }
}
