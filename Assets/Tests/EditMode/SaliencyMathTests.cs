using NUnit.Framework;
using UnityEngine;

public class SaliencyMathTests
{
    [Test]
    public void Saturate_IsZeroAtZero_063AtReference_AndBelowOne()
    {
        Assert.AreEqual(0f, SaliencyMath.Saturate(0f, 10f));
        Assert.AreEqual(0f, SaliencyMath.Saturate(-3f, 10f));
        Assert.AreEqual(1f - Mathf.Exp(-1f), SaliencyMath.Saturate(10f, 10f), 1e-5f);
        Assert.Less(SaliencyMath.Saturate(1000f, 10f), 1.0001f);
        Assert.Greater(SaliencyMath.Saturate(20f, 10f), SaliencyMath.Saturate(10f, 10f));
    }

    [Test]
    public void SizeScore_MatchesTheDocumentedValues()
    {
        Assert.AreEqual(0.39f, SaliencyMath.SizeScore(5f, 10f), 0.01f);
        Assert.AreEqual(0.63f, SaliencyMath.SizeScore(10f, 10f), 0.01f);
        Assert.AreEqual(0.95f, SaliencyMath.SizeScore(30f, 10f), 0.01f);
    }

    [Test]
    public void Combine_NormalisesWeights()
    {
        // Weights 2/0/0/0 act as 1/0/0/0.
        Assert.AreEqual(0.4f, SaliencyMath.Combine(0.4f, 1f, 1f, 1f, 2f, 0f, 0f, 0f), 1e-6f);
        // Equal weights: plain mean.
        Assert.AreEqual(0.5f, SaliencyMath.Combine(0.2f, 0.4f, 0.6f, 0.8f, 1f, 1f, 1f, 1f), 1e-6f);
        // Weights not summing to 1 give the same as their normalised version.
        float a = SaliencyMath.Combine(0.1f, 0.9f, 0.3f, 0.5f, 0.2f, 0.3f, 0.3f, 0.2f);
        float b = SaliencyMath.Combine(0.1f, 0.9f, 0.3f, 0.5f, 2f, 3f, 3f, 2f);
        Assert.AreEqual(a, b, 1e-6f);
        Assert.AreEqual(0f, SaliencyMath.Combine(1f, 1f, 1f, 1f, 0f, 0f, 0f, 0f));
        Assert.AreEqual(0.4f, SaliencyMath.Combine(0.4f, 1f, 1f, 1f, 1f, -5f, 0f, 0f), 1e-6f, "negative weight = 0");
    }

    [Test]
    public void Luminance_AndMichelson()
    {
        Assert.AreEqual(1f, SaliencyMath.Luminance(Color.white), 1e-4f);
        Assert.AreEqual(0f, SaliencyMath.Luminance(Color.black), 1e-6f);
        Assert.AreEqual(0.7152f, SaliencyMath.Luminance(Color.green), 1e-4f);
        Assert.AreEqual(1f, SaliencyMath.Michelson(1f, 0f), 1e-6f);
        Assert.AreEqual(0f, SaliencyMath.Michelson(0.3f, 0.3f), 1e-6f);
        Assert.AreEqual(0f, SaliencyMath.Michelson(0f, 0f));
        Assert.AreEqual(0.5f, SaliencyMath.Michelson(0.3f, 0.1f), 1e-6f);
    }

    [Test]
    public void Lab_AndDeltaE_KnownValues()
    {
        Vector3 white = SaliencyMath.LinearToLab(Color.white);
        Assert.AreEqual(100f, white.x, 0.1f);
        Assert.AreEqual(0f, white.y, 0.3f);
        Assert.AreEqual(0f, white.z, 0.3f);
        Assert.AreEqual(0f, SaliencyMath.LinearToLab(Color.black).x, 0.01f);
        Assert.AreEqual(100f, SaliencyMath.DeltaE(Color.white, Color.black), 0.2f);
        // sRGB red: L* ≈ 53.2, a* ≈ 80.1, b* ≈ 67.2
        Vector3 red = SaliencyMath.LinearToLab(Color.red);
        Assert.AreEqual(53.2f, red.x, 0.3f);
        Assert.AreEqual(80.1f, red.y, 0.6f);
        Assert.AreEqual(67.2f, red.z, 0.6f);
    }

    [Test]
    public void Contrast_ColourCountsAtEqualLuminance()
    {
        // Grey with the same luminance as red: no luminance contrast, strong colour contrast.
        float l = SaliencyMath.Luminance(Color.red);
        Color grey = new Color(l, l, l);
        float s = SaliencyMath.ContrastScore(Color.red, grey, out float lum, out float col);
        Assert.AreEqual(0f, lum, 1e-4f);
        Assert.Greater(col, 0.5f);
        Assert.AreEqual(col, s, 1e-6f);
        Assert.AreEqual(0f, SaliencyMath.ContrastScore(grey, grey), 1e-5f);
        Assert.AreEqual(1f, SaliencyMath.ContrastScore(Color.white, Color.black), 1e-4f);
    }

    [Test]
    public void InView_UsesHalfAnglesAndAngularRadius()
    {
        Vector3 Dir(float az, float el) => Quaternion.Euler(-el, az, 0f) * Vector3.forward;
        Assert.IsTrue(SaliencyMath.InView(Dir(0, 0), 0f, 50f, 47f));
        Assert.IsTrue(SaliencyMath.InView(Dir(49, 0), 0f, 50f, 47f));
        Assert.IsFalse(SaliencyMath.InView(Dir(55, 0), 0f, 50f, 47f));
        Assert.IsTrue(SaliencyMath.InView(Dir(55, 0), 6f, 50f, 47f), "its edge overlaps the region");
        Assert.IsFalse(SaliencyMath.InView(Dir(0, 50), 0f, 50f, 47f));
        Assert.IsFalse(SaliencyMath.InView(Dir(180, 0), 0f, 50f, 47f));
        Assert.IsTrue(SaliencyMath.InView(Vector3.zero, 0f, 50f, 47f));
    }

    [Test]
    public void Motion_SidewaysAndApproach()
    {
        Vector3 head = Vector3.zero, obj = new Vector3(0f, 0f, 3f);
        // 1 m/s sideways at 3 m ≈ 19.1 deg/s.
        SaliencyMath.MotionComponents(Vector3.right, head, obj, out float side, out float approach);
        Assert.AreEqual(Mathf.Rad2Deg / 3f, side, 0.01f);
        Assert.AreEqual(0f, approach, 1e-5f);
        // Approaching at 1 m/s.
        SaliencyMath.MotionComponents(Vector3.back, head, obj, out side, out approach);
        Assert.AreEqual(0f, side, 1e-4f);
        Assert.AreEqual(Mathf.Rad2Deg / 3f, approach, 0.01f);
        // Moving away does not count as approach.
        SaliencyMath.MotionComponents(Vector3.forward, head, obj, out side, out approach);
        Assert.AreEqual(0f, approach);
        Assert.Greater(SaliencyMath.MotionStrength(0f, 10f, 2f), SaliencyMath.MotionStrength(10f, 0f, 2f),
            "approach weighted above crossing");
    }

    [Test]
    public void Onset_DecaysFromOne_AndMotionScoreTakesTheMax()
    {
        Assert.AreEqual(1f, SaliencyMath.Onset(0f, 0.7f), 1e-6f);
        Assert.AreEqual(Mathf.Exp(-1f), SaliencyMath.Onset(0.7f, 0.7f), 1e-5f);
        Assert.AreEqual(0f, SaliencyMath.Onset(float.NaN, 0.7f));
        Assert.AreEqual(0f, SaliencyMath.Onset(-1f, 0.7f));
        Assert.AreEqual(0.9f, SaliencyMath.MotionScore(0f, 15f, 0.9f), 1e-6f);
        Assert.AreEqual(SaliencyMath.Saturate(30f, 15f), SaliencyMath.MotionScore(30f, 15f, 0.1f), 1e-6f);
    }

    [Test]
    public void ProjectToImage_CentreAndEdges()
    {
        Vector3 cam = new Vector3(0f, 1.6f, 0f);
        Assert.IsTrue(SaliencyMath.ProjectToImage(cam + Vector3.forward * 3f, cam, Quaternion.identity, 90f, 1f, 100, 100, out Vector2 px));
        Assert.AreEqual(50f, px.x, 1e-3f);
        Assert.AreEqual(50f, px.y, 1e-3f);
        // 45° up with a 90° vertical FOV = top edge; up is +y (bottom row first).
        SaliencyMath.ProjectToImage(cam + new Vector3(0f, 3f, 3f), cam, Quaternion.identity, 90f, 1f, 100, 100, out px);
        Assert.AreEqual(100f, px.y, 1e-2f);
        SaliencyMath.ProjectToImage(cam + new Vector3(-3f, 0f, 3f), cam, Quaternion.identity, 90f, 1f, 100, 100, out px);
        Assert.AreEqual(0f, px.x, 1e-2f);
        Assert.IsFalse(SaliencyMath.ProjectToImage(cam + Vector3.back, cam, Quaternion.identity, 90f, 1f, 100, 100, out _));
        Assert.AreEqual(50f, SaliencyMath.AngularRadiusToPixels(45f, 90f, 100), 1e-3f);
    }

    [Test]
    public void SampleImage_SeparatesDiscFromRing()
    {
        const int n = 64;
        var pixels = new Color[n * n];
        Vector2 c = new Vector2(20f, 40f);
        const float r = 6f;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
            pixels[y * n + x] = d <= r ? Color.red : new Color(0.2f, 0.2f, 0.2f);
        }
        SaliencyMath.ImageSample s = SaliencyMath.SampleImage(pixels, n, n, c, r);
        Assert.IsTrue(s.Valid);
        Assert.Greater(s.ObjectPixels, 20);
        Assert.Greater(s.BackgroundPixels, 50);
        Assert.AreEqual(1f, s.Object.r, 1e-5f, "core is all object");
        Assert.AreEqual(0.2f, s.Background.r, 1e-5f, "ring is all background");

        // Sub-pixel target still gets its centre pixel.
        s = SaliencyMath.SampleImage(pixels, n, n, c, 0.1f);
        Assert.IsTrue(s.Valid);
        Assert.AreEqual(1, s.ObjectPixels);

        // Entirely outside the image.
        Assert.IsFalse(SaliencyMath.SampleImage(pixels, n, n, new Vector2(-50f, -50f), r).Valid);
    }
}
