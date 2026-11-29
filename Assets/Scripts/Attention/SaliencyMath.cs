using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pure functions behind the saliency signal S (Milestone 3). No scene
/// access, so every formula is unit-tested on its own.
///
/// Colours are linear RGB (the project uses the linear colour space).
/// Angles are degrees, speeds degrees per second.
/// </summary>
public static class SaliencyMath
{
    // ---------------- shared ----------------

    /// <summary>
    /// Maps x ≥ 0 to [0, 1): 1 − exp(−x / reference). x = reference gives 0.63.
    /// A fixed scale, so an object's score does not depend on what else is in view.
    /// </summary>
    public static float Saturate(float x, float reference)
    {
        if (float.IsNaN(x) || x <= 0f) return 0f;
        if (reference <= 0f) return 1f;
        return 1f - Mathf.Exp(-x / reference);
    }

    /// <summary>
    /// Weighted mean of the four factors: S = Σ wₖ·sₖ / Σ wₖ, so the weights
    /// always act as if they summed to 1. Negative weights count as 0; all
    /// weights 0 gives 0.
    /// </summary>
    public static float Combine(float size, float contrast, float motion, float importance,
        float wSize, float wContrast, float wMotion, float wImportance)
    {
        wSize = Mathf.Max(0f, wSize);
        wContrast = Mathf.Max(0f, wContrast);
        wMotion = Mathf.Max(0f, wMotion);
        wImportance = Mathf.Max(0f, wImportance);
        float sum = wSize + wContrast + wMotion + wImportance;
        if (sum <= 0f) return 0f;
        return (wSize * size + wContrast * contrast + wMotion * motion + wImportance * importance) / sum;
    }

    /// <summary>
    /// True if a target whose centre lies along localDirection (head space:
    /// +z forward, +x right, +y up) overlaps the visible region, given its
    /// angular radius (deg) and the region's half-angles.
    /// </summary>
    public static bool InView(Vector3 localDirection, float angularRadius, float horizontalHalfAngle, float verticalHalfAngle)
    {
        if (localDirection.sqrMagnitude < 1e-10f) return true; // the head is inside it
        float az = Mathf.Atan2(localDirection.x, localDirection.z) * Mathf.Rad2Deg;
        float horizontal = Mathf.Sqrt(localDirection.x * localDirection.x + localDirection.z * localDirection.z);
        float el = Mathf.Atan2(localDirection.y, horizontal) * Mathf.Rad2Deg;
        return Mathf.Abs(az) - angularRadius <= horizontalHalfAngle &&
               Mathf.Abs(el) - angularRadius <= verticalHalfAngle;
    }

    // ---------------- 1. size ----------------

    /// <summary>S_size from the angular diameter (deg) of the target.</summary>
    public static float SizeScore(float angularDiameter, float reference) => Saturate(angularDiameter, reference);

    // ---------------- 2. contrast ----------------

    /// <summary>Relative luminance (Rec. 709) of a linear RGB colour. HDR values above 1 are kept.</summary>
    public static float Luminance(Color linear) =>
        0.2126f * Mathf.Max(0f, linear.r) + 0.7152f * Mathf.Max(0f, linear.g) + 0.0722f * Mathf.Max(0f, linear.b);

    /// <summary>Michelson contrast |a − b| / (a + b), in [0, 1]. 0 when both are black.</summary>
    public static float Michelson(float a, float b)
    {
        a = Mathf.Max(0f, a);
        b = Mathf.Max(0f, b);
        float sum = a + b;
        return sum < 1e-6f ? 0f : Mathf.Abs(a - b) / sum;
    }

    /// <summary>CIE L*a*b* (D65) of a linear RGB colour, clamped to [0, 1] first.</summary>
    public static Vector3 LinearToLab(Color linear)
    {
        float r = Mathf.Clamp01(linear.r), g = Mathf.Clamp01(linear.g), b = Mathf.Clamp01(linear.b);
        float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
        float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
        float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
        float fx = LabF(x), fy = LabF(y), fz = LabF(z);
        return new Vector3(116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
    }

    private static float LabF(float t) =>
        t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;

    /// <summary>Colour difference ΔE*ab (CIE76) between two linear RGB colours. Black–white is 100.</summary>
    public static float DeltaE(Color a, Color b) => Vector3.Distance(LinearToLab(a), LinearToLab(b));

    /// <summary>
    /// S_contrast = max(luminance contrast, colour contrast), where luminance
    /// contrast is Michelson and colour contrast is ΔE / 100 (clamped to 1).
    /// The max lets a red object on a grey wall of the same brightness still stand out.
    /// </summary>
    public static float ContrastScore(Color objectLinear, Color backgroundLinear, out float luminanceContrast, out float colourContrast)
    {
        luminanceContrast = Michelson(Luminance(objectLinear), Luminance(backgroundLinear));
        colourContrast = Mathf.Clamp01(DeltaE(objectLinear, backgroundLinear) / 100f);
        return Mathf.Max(luminanceContrast, colourContrast);
    }

    public static float ContrastScore(Color objectLinear, Color backgroundLinear) =>
        ContrastScore(objectLinear, backgroundLinear, out _, out _);

    // ---------------- 2b. contrast from a rendered image ----------------

    /// <summary>
    /// Projects a world point into an image rendered by a camera at
    /// (cameraPosition, cameraRotation) with the given vertical field of view
    /// (deg) and aspect (width / height). Pixel (0, 0) is the bottom-left
    /// corner. Returns false behind the camera.
    /// </summary>
    public static bool ProjectToImage(Vector3 world, Vector3 cameraPosition, Quaternion cameraRotation,
        float verticalFov, float aspect, int width, int height, out Vector2 pixel)
    {
        pixel = default;
        Vector3 local = Quaternion.Inverse(cameraRotation) * (world - cameraPosition);
        if (local.z <= 1e-4f) return false;
        float t = Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad);
        float ndcX = local.x / local.z / (t * aspect);
        float ndcY = local.y / local.z / t;
        pixel = new Vector2((ndcX + 1f) * 0.5f * width, (ndcY + 1f) * 0.5f * height);
        return true;
    }

    /// <summary>Radius in pixels of a disc with the given angular radius (deg), at the image centre.</summary>
    public static float AngularRadiusToPixels(float angularRadius, float verticalFov, int height)
    {
        float t = Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad);
        return Mathf.Tan(Mathf.Clamp(angularRadius, 0f, 89f) * Mathf.Deg2Rad) / t * height * 0.5f;
    }

    public struct ImageSample
    {
        public bool Valid;
        public Color Object;
        public Color Background;
        public int ObjectPixels;
        public int BackgroundPixels;
    }

    /// <summary>
    /// Mean colour of a target and of its surroundings in a rendered image
    /// (row-major, bottom row first). Object pixels: the inner disc
    /// (coreFraction × radius); background: the ring between ringInner and
    /// ringOuter × radius, at least 2 px wide. If the target is smaller than a
    /// pixel the pixel under its centre is used. Not valid when either part
    /// falls completely outside the image.
    /// </summary>
    public static ImageSample SampleImage(IReadOnlyList<Color> pixels, int width, int height, Vector2 centre,
        float radiusPx, float coreFraction = 0.7f, float ringInner = 1.5f, float ringOuter = 2.2f)
    {
        var result = new ImageSample();
        if (pixels == null || width <= 0 || height <= 0 || pixels.Count < width * height) return result;

        float core = Mathf.Max(0.5f, radiusPx * coreFraction);
        float inner = Mathf.Max(core + 0.5f, radiusPx * ringInner);
        float outer = Mathf.Max(inner + 2f, radiusPx * ringOuter);
        float core2 = core * core, inner2 = inner * inner, outer2 = outer * outer;

        int x0 = Mathf.Max(0, Mathf.FloorToInt(centre.x - outer));
        int x1 = Mathf.Min(width - 1, Mathf.CeilToInt(centre.x + outer));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(centre.y - outer));
        int y1 = Mathf.Min(height - 1, Mathf.CeilToInt(centre.y + outer));

        Color obj = Color.clear, bg = Color.clear;
        for (int y = y0; y <= y1; y++)
        {
            float dy = y + 0.5f - centre.y;
            for (int x = x0; x <= x1; x++)
            {
                float dx = x + 0.5f - centre.x;
                float d2 = dx * dx + dy * dy;
                Color c = pixels[y * width + x];
                if (d2 <= core2) { obj += c; result.ObjectPixels++; }
                else if (d2 >= inner2 && d2 <= outer2) { bg += c; result.BackgroundPixels++; }
            }
        }

        if (result.ObjectPixels == 0)
        {
            int cx = Mathf.FloorToInt(centre.x), cy = Mathf.FloorToInt(centre.y);
            if (cx >= 0 && cx < width && cy >= 0 && cy < height)
            {
                obj = pixels[cy * width + cx];
                result.ObjectPixels = 1;
            }
        }
        if (result.ObjectPixels == 0 || result.BackgroundPixels == 0) return result;

        result.Object = obj / result.ObjectPixels;
        result.Background = bg / result.BackgroundPixels;
        result.Valid = true;
        return result;
    }

    // ---------------- 3. motion ----------------

    /// <summary>
    /// Splits an object's world velocity (m/s) into how fast it crosses the
    /// view (sideways, deg/s) and how fast it closes in on the head
    /// (approach, deg/s; 0 when moving away). Uses the object's own velocity,
    /// so turning the head never makes an object "move".
    /// </summary>
    public static void MotionComponents(Vector3 velocity, Vector3 headPosition, Vector3 objectPosition,
        out float sidewaysSpeed, out float approachSpeed)
    {
        Vector3 r = objectPosition - headPosition;
        float distance = r.magnitude;
        if (distance < 1e-4f)
        {
            sidewaysSpeed = approachSpeed = 0f;
            return;
        }
        Vector3 dir = r / distance;
        float radial = Vector3.Dot(velocity, dir); // + moving away
        Vector3 sideways = velocity - radial * dir;
        sidewaysSpeed = sideways.magnitude / distance * Mathf.Rad2Deg;
        approachSpeed = Mathf.Max(0f, -radial) / distance * Mathf.Rad2Deg;
    }

    /// <summary>Motion strength (deg/s) with approach weighted: sideways + approachWeight × approach.</summary>
    public static float MotionStrength(float sidewaysSpeed, float approachSpeed, float approachWeight) =>
        sidewaysSpeed + Mathf.Max(0f, approachWeight) * approachSpeed;

    /// <summary>Onset boost: 1 at the onset, decaying as exp(−t / decay). 0 before any onset.</summary>
    public static float Onset(float secondsSinceOnset, float decay)
    {
        if (float.IsNaN(secondsSinceOnset) || float.IsInfinity(secondsSinceOnset) || secondsSinceOnset < 0f) return 0f;
        if (decay <= 0f) return secondsSinceOnset == 0f ? 1f : 0f;
        return Mathf.Exp(-secondsSinceOnset / decay);
    }

    /// <summary>S_motion = max(saturated motion strength, onset boost).</summary>
    public static float MotionScore(float motionStrength, float reference, float onset) =>
        Mathf.Max(Saturate(motionStrength, reference), Mathf.Clamp01(onset));
}
