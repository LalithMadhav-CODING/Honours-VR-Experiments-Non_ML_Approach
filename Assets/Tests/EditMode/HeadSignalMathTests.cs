using NUnit.Framework;
using UnityEngine;

public class HeadSignalMathTests
{
    private const float Eps = 1e-3f;

    [Test]
    public void AngleTo_MeasuresAngleFromForward()
    {
        Vector3 eye = new Vector3(0f, 1.6f, 0f);
        Assert.AreEqual(0f, HeadSignalMath.AngleTo(eye, Vector3.forward, eye + Vector3.forward * 3f), Eps);
        Vector3 at20 = eye + Quaternion.Euler(0f, 20f, 0f) * Vector3.forward * 3f;
        Assert.AreEqual(20f, HeadSignalMath.AngleTo(eye, Vector3.forward, at20), Eps);
        Assert.AreEqual(90f, HeadSignalMath.AngleTo(eye, Vector3.forward, eye + Vector3.left), Eps);
        Assert.AreEqual(0f, HeadSignalMath.AngleTo(eye, Vector3.forward, eye), Eps, "point at the eye");
    }

    [Test]
    public void AngularRadius_IsAsinOfRadiusOverDistance()
    {
        Assert.AreEqual(Mathf.Asin(0.5f / 2f) * Mathf.Rad2Deg, HeadSignalMath.AngularRadius(0.5f, 2f), Eps);
        Assert.AreEqual(30f, HeadSignalMath.AngularRadius(1f, 2f), Eps);
        Assert.AreEqual(90f, HeadSignalMath.AngularRadius(1f, 0.5f), Eps, "inside the object");
        Assert.AreEqual(0f, HeadSignalMath.AngularRadius(0f, 3f), Eps);
    }

    [Test]
    public void Alignment_IsOneAtCentre_FallsLinearly_ZeroAtEdge()
    {
        Assert.AreEqual(1f, HeadSignalMath.Alignment(0f, 15f), Eps);
        Assert.AreEqual(0.5f, HeadSignalMath.Alignment(7.5f, 15f), Eps);
        Assert.AreEqual(0f, HeadSignalMath.Alignment(15f, 15f), Eps);
        Assert.AreEqual(0f, HeadSignalMath.Alignment(40f, 15f), Eps);
        Assert.AreEqual(0f, HeadSignalMath.Alignment(1f, 0f), Eps, "zero cone");
    }

    [Test]
    public void EffectiveAngle_SubtractsSize_NeverNegative()
    {
        Assert.AreEqual(7f, HeadSignalMath.EffectiveAngle(10f, 3f), Eps);
        Assert.AreEqual(0f, HeadSignalMath.EffectiveAngle(2f, 3f), Eps);
    }

    [Test]
    public void Stability_OneWhenSlow_FloorWhenFast_LinearBetween()
    {
        Assert.AreEqual(1f, HeadSignalMath.Stability(0f, 10f, 120f, 0.5f), Eps);
        Assert.AreEqual(1f, HeadSignalMath.Stability(10f, 10f, 120f, 0.5f), Eps);
        Assert.AreEqual(0.75f, HeadSignalMath.Stability(65f, 10f, 120f, 0.5f), Eps);
        Assert.AreEqual(0.5f, HeadSignalMath.Stability(120f, 10f, 120f, 0.5f), Eps);
        Assert.AreEqual(0.5f, HeadSignalMath.Stability(500f, 10f, 120f, 0.5f), Eps);
        Assert.AreEqual(0f, HeadSignalMath.Stability(500f, 10f, 120f, -1f), Eps, "floor clamped to 0");
    }

    [Test]
    public void AngularVelocity_YawOf90DegreesInOneSecond()
    {
        Vector3 w = HeadSignalMath.AngularVelocity(Quaternion.identity, Quaternion.Euler(0f, 90f, 0f), 1f);
        Assert.AreEqual(0f, w.x, 0.01f);
        Assert.AreEqual(90f, w.y, 0.01f);
        Assert.AreEqual(0f, w.z, 0.01f);
    }

    [Test]
    public void AngularVelocity_TakesShortestArc_AndHandlesZero()
    {
        // 350° -> 10° is +20°, not -340°.
        Vector3 w = HeadSignalMath.AngularVelocity(Quaternion.Euler(0f, 350f, 0f), Quaternion.Euler(0f, 10f, 0f), 0.5f);
        Assert.AreEqual(40f, w.y, 0.01f);
        Assert.AreEqual(Vector3.zero, HeadSignalMath.AngularVelocity(Quaternion.identity, Quaternion.identity, 0.1f));
        Assert.AreEqual(Vector3.zero, HeadSignalMath.AngularVelocity(Quaternion.identity, Quaternion.Euler(0, 10, 0), 0f));
    }

    [Test]
    public void EmaAlpha_Bounds()
    {
        Assert.AreEqual(1f, HeadSignalMath.EmaAlpha(0.01f, 0f), Eps);
        Assert.AreEqual(0f, HeadSignalMath.EmaAlpha(0f, 0.1f), Eps);
        Assert.AreEqual(1f - Mathf.Exp(-1f), HeadSignalMath.EmaAlpha(0.1f, 0.1f), Eps);
    }
}
