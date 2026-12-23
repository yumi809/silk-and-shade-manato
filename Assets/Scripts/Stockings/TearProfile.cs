using UnityEngine;

// The mask and the lifted yarn share one outline in metres on the unwrapped leg.
internal readonly struct TearProfile
{
    // Nominal half dimensions of a completed rupture, in bind-space metres.
    // Apply these after every size modifier, without increasing tear severity.
    const float MinOpeningHalfWidth = .014f;
    const float MinOpeningHalfLength = .028f;

    public readonly Vector4 point;
    // These are conservative envelopes, not the symmetric radii of an ellipse.
    public readonly float width, height, circumference, lean, phase, strength;
    // seed identifies the tear in history; noiseSeed only describes its geometry.
    public readonly int seed, noiseSeed;
    public readonly KnitPattern pattern;
    readonly float openingWidth, upperHeight, lowerHeight, centerLimit;
    readonly float curve, twist, originNoise, originFine;
    readonly float leftShoulder, rightShoulder, upperSharpness, lowerSharpness;
    readonly float sideBias, roughness, runScale, runBias;

    public TearProfile(Vector4 anchor, Vector2 pull, float strain, int id, float scale = 1,
        KnitPattern pattern = KnitPattern.Stars, int noiseSeed = 0)
    {
        this.pattern = pattern;
        point = anchor;
        seed = id;
        this.noiseSeed = noiseSeed == 0 ? id : noiseSeed;
        strength = Mathf.Clamp01(strain);
        float severity = Mathf.SmoothStep(0, 1, strength);
        pull = pull.sqrMagnitude > .00001f ? pull.normalized : Vector2.up;
        float horizontal = Mathf.Abs(pull.x), vertical = Mathf.Abs(pull.y);
        float size = Mathf.Max(.05f, scale);
        phase = 2 * Mathf.PI * Random01(11, this.noiseSeed);
        circumference = 2 * Mathf.PI * Mathf.Clamp(StockingDamage.Radial(anchor).magnitude, .029f, .095f);

        // Force and direction still vary the opening. Once the cloth has torn,
        // even a slow pull keeps a readable hole after style and seed scaling.
        openingWidth = Mathf.Clamp(1.20f * size * (.0042f + .0215f * severity) *
            (.62f + .60f * horizontal) * (.84f + .32f * Random01(23, this.noiseSeed)),
            MinOpeningHalfWidth, .032f);
        float length = Mathf.Max(MinOpeningHalfLength, 1.15f * size * (.013f + .027f * severity) *
            (.87f + .40f * vertical) * (.84f + .30f * Random01(37, this.noiseSeed)));
        float lead = vertical > .28f ? Mathf.Sign(pull.y) :
            (Random01(41, this.noiseSeed) < .5f ? -1 : 1);
        float imbalance = lead * (.18f + .24f * Random01(43, this.noiseSeed));
        float longest = length * (1 + Mathf.Abs(imbalance));
        float fit = Mathf.Min(1, .052f / longest);
        upperHeight = length * (1 + imbalance) * fit;
        lowerHeight = length * (1 - imbalance) * fit;
        height = Mathf.Max(upperHeight, lowerHeight);

        float diagonal = 2 * horizontal * vertical;
        lean = (.12f + .38f * diagonal) * pull.x * (pull.y < 0 ? -1 : 1) +
            .10f * (Random01(53, this.noiseSeed) - .5f);
        curve = .56f * (Random01(59, this.noiseSeed) - .5f);
        twist = .66f * (Random01(61, this.noiseSeed) - .5f);
        // Center is bounded even for a very large style scale. Include the
        // largest possible side lobe and the net's half-cell snapping error.
        centerLimit = Mathf.Min(.016f, Mathf.Abs(lean) * height +
            openingWidth * (Mathf.Abs(curve) + .385f * Mathf.Abs(twist) + .26f));
        width = 1.35f * openingWidth + centerLimit +
            (pattern == KnitPattern.Net ? circumference / 48f : 0);

        leftShoulder = -.34f + .68f * Random01(67, this.noiseSeed);
        rightShoulder = -.34f + .68f * Random01(71, this.noiseSeed);
        upperSharpness = .58f + .86f * Random01(73, this.noiseSeed);
        lowerSharpness = .58f + .86f * Random01(79, this.noiseSeed);
        sideBias = .12f * pull.x + .22f * (Random01(83, this.noiseSeed) - .5f);
        roughness = .15f + .28f * severity;
        runScale = (.14f + .86f * severity) * Mathf.Min(1.14f, .8f + .2f * size);
        runBias = .12f * pull.y + .30f * (Random01(89, this.noiseSeed) - .5f);
        // Do not call instance methods until every readonly field is assigned.
        originNoise = 0;
        originFine = 0;
        originNoise = Noise(phase, 17);
        originFine = Noise(phase, 39);
    }

    public static float Random01(int x, int seed)
    {
        uint h = unchecked((uint)(x * 374761393 + seed * 668265263));
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        return ((h ^ (h >> 16)) & 65535) / 65535f;
    }

    // Correlated notches keep the mask and physical lip on the same torn
    // stitch boundary. Hashing is deterministic and allocates no sample data.
    float Noise(float t, int salt)
    {
        int k = Mathf.FloorToInt(t);
        int key = unchecked(noiseSeed + salt);
        return Mathf.Lerp(Random01(k, key), Random01(k + 1, key),
            Mathf.SmoothStep(0, 1, t - k)) * 2 - 1;
    }

    public float TipHeight(int sign) => sign < 0 ? lowerHeight : upperHeight;

    public float Center(float y)
    {
        float v = Mathf.Clamp(y / TipHeight(y < 0 ? -1 : 1), -1, 1);
        float bend = curve * v * v + twist * v * (1 - v * v) +
            .095f * (Noise(v * 3.1f + phase, 17) - originNoise) +
            .035f * (Noise(v * 8.7f + phase, 39) - originFine);
        // Clamping y to the actual tip also keeps the ladder attachment fixed.
        float localY = v * TipHeight(y < 0 ? -1 : 1);
        return Mathf.Clamp(lean * localY + openingWidth * bend, -centerLimit, centerLimit);
    }

    public float HalfWidth(float y, int side)
    {
        float tip = TipHeight(y < 0 ? -1 : 1);
        if (Mathf.Abs(y) >= tip)
            return 0;
        float v = y / tip;
        float shoulder = side < 0 ? leftShoulder : rightShoulder;
        float distance = v < shoulder ? (shoulder - v) / (1 + shoulder) :
            (v - shoulder) / (1 - shoulder);
        float sharpness = (v < shoulder ? lowerSharpness : upperSharpness) +
            .10f * side + .16f * (1 - strength);
        float cap = Mathf.Pow(Mathf.Max(0, 1 - distance), sharpness);

        // Each lip has its own broad lobes and deep missing-stitch bites.
        // Normalized noise changes the silhouette even on a tiny snag; the
        // finer noise stays at the physical stitch scale on a larger opening.
        float lobes = (.94f + .32f * Noise(v * 2.7f + phase, side * 23 + 101) +
            .17f * Noise(v * 6.3f + phase, side * 41 + 151)) * (1 + side * sideBias);
        float bites = roughness * Mathf.Max(0, Noise(v * 10.7f + phase, side * 59 + 211));
        float stitches = .10f * Noise(y * 380 + phase, side * 13 + 263) +
            .045f * Noise(y * 810 + phase, side * 67 + 307);
        float span = openingWidth * cap * Mathf.Clamp(lobes - bites + stitches, .12f, 1.35f);
        if (pattern != KnitPattern.Net || span <= 0)
            return span;

        // Quantize each side to a strand of the same crossed lattice used by
        // the shader. The public width includes the maximum snapping error.
        float center = Center(y);
        float u = (StockingDamage.U(point) + (center + side * span) / circumference) * 24;
        float row = (point.y + y) * 64;
        float a = Mathf.Round(u + row) - row;
        float b = Mathf.Round(u - row) + row;
        float strand = Mathf.Abs(a - u) < Mathf.Abs(b - u) ? a : b;
        return Mathf.Max(0, span + side * (strand - u) * circumference / 24);
    }

    public float Border(float y, int side) => Center(y) + side * HalfWidth(y, side);

    public float RunLength(int lane, int sign)
    {
        if (pattern == KnitPattern.Net)
            return 0;
        float x = lane * .00165f / openingWidth;
        float mainCenter = .16f * Mathf.Sin(phase + sign);
        float branchSide = Random01(97, noiseSeed) < .5f ? -1 : 1;
        float branchCenter = branchSide * (.40f + .16f * Random01(sign, unchecked(noiseSeed + 109)));
        float main = Mathf.Clamp01(1 - Mathf.Abs(x - mainCenter) / (.22f + .18f * strength));
        float branch = Mathf.Clamp01(1 - Mathf.Abs(x - branchCenter) / (.11f + .17f * strength)) *
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.20f, .72f, strength));
        float fork = Mathf.Clamp01(1 - Mathf.Abs(x + .84f * branchCenter) / (.10f + .10f * strength)) *
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.62f, .96f, strength));
        float spread = Mathf.Max(main, Mathf.Max(.86f * branch, .68f * fork));
        if (spread <= 0)
            return 0;
        // Neighbouring lanes fail in bundles, with gaps and different terminal
        // rows. Heavy tears split into several ladders instead of one curtain.
        float random = Random01(lane, unchecked(noiseSeed + sign * 31));
        if (random < .06f + .09f * (1 - strength))
            return 0;
        float bundle = Random01(Mathf.FloorToInt(lane / 3f), unchecked(noiseSeed + sign * 137));
        float reach = .35f * random + .65f * bundle;
        return Mathf.Min(.110f, Mathf.Pow(spread, .55f) * (.028f + .102f * reach * reach) *
            runScale * (1 + sign * runBias));
    }
}
