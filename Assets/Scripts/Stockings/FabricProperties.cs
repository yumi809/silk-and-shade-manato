#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Random = System.Random;

// Keep in Assembly-CSharp to exercise the internal math without a character or scene.
// Unity -batchmode -executeMethod FabricProperties.Run -quit
public static class FabricProperties
{
    const int Seed = 174291;
    const int Samples = 4096;

    // The interactive generator intentionally varies the outline on each pull.
    // Use the same two saved profiles for repeatable rendering comparisons.
    public static void LoadReliefPair(StockingDamage damage, Vector4 upper, Vector4 lower)
    {
        var style = damage.Style;
        damage.Load(new System.Collections.Generic.List<TearProfile>
        {
            new TearProfile(upper, new Vector2(1, .54f), .84f, 1, style.tearSize, style.pattern, 42),
            new TearProfile(lower, new Vector2(-1, .27f), .91f, 2, style.tearSize, style.pattern, 43)
        });
    }

    static void Check(bool ok, string property, int sample)
    {
        if (!ok) throw new InvalidOperationException($"PROPERTY_FAILED {property} seed={Seed} sample={sample}");
    }

    public static void Run()
    {
        var random = new Random(Seed);
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        for (int i = 0; i < Samples; i++)
        {
            var rotation = Quaternion.Euler(Range(-180, 180), Range(-90, 90), Range(-180, 180));
            var rest = new Vector3(Range(-1, 1), Range(0, 1), Range(-1, 1));
            var normal = rotation * Vector3.up;
            var tangent = rotation * Vector3.right;
            var authored = (normal + tangent * Range(-3, 3)).normalized;
            var face = normal * (i % 2 == 0 ? 1 : -1) * Range(.000001f, .01f);
            float lateral = Range(-.09f, .09f), height = Range(-.02f, .02f);
            var pad = rest + authored * StockingPatch.SkinGap;
            var p = pad + tangent * lateral + normal * height;
            // 4b95b07: sliding along a smoothed normal can enter the posed surface.
            StockingPatch.ResolveContact(ref p, rest, authored, face);
            var expected = pad + tangent * lateral + normal * Mathf.Max(height, Mathf.Min(.002f, .08f * Mathf.Abs(lateral)));
            Check(Vector3.Distance(p, expected) < 1e-6f, "minimum outward contact, tangent preserved", i);
            var again = p;
            StockingPatch.ResolveContact(ref again, rest, authored, face);
            Check(Vector3.Distance(p, again) < 1e-6f, "contact idempotence", i);
            StockingPatch.ResolveContact(ref pad, rest, authored, Vector3.zero);
            Check(pad.Equals(rest + authored * StockingPatch.SkinGap), "degenerate face", i);

            const float top = .666f;
            float hem = i % 8 == 0 ? -1 : i % 8 == 1 ? top : Range(.137f, .75f);
            float y = i % 3 == 0 ? hem : Range(0, 1);
            float m = HosieryStyle.MaterialHeight(y, top, hem);
            Check(Mathf.Abs(HosieryStyle.WornHeight(m, top, hem) - y) < 2e-6f, "worn round trip", i);
            float worn = HosieryStyle.WornHeight(y, top, hem);
            Check(Mathf.Abs(HosieryStyle.MaterialHeight(worn, top, hem) - y) < 2e-6f, "material round trip", i);
            Check(HosieryStyle.MaterialHeight(y + .001f, top, hem) >= m, "course ordering", i);
            float overlap = HosieryStyle.FoldOverlap(y, top, hem);
            Check(overlap >= 0 && overlap <= 1 && (overlap == 0 || (hem >= 0 && hem < top && y <= hem)), "fold support", i);
            float u = Range(0, 1);
            var grip = new Vector4(Range(0, 1), i % 2 == 0 ? 1 : -1, .05f, 1);
            Check(HosieryStyle.HemArc(-grip.y, u, grip) == 0 &&
                  Mathf.Abs(HosieryStyle.HemArc(grip.y, u, grip) - HosieryStyle.HemArc(grip.y, u + 1, grip)) < 2e-6f,
                  "seam periodicity and opposite leg isolation", i);

            var pattern = (KnitPattern)(i % 7);
            var point = new Vector4(rest.x, rest.y, rest.z, grip.y);
            var pull = new Vector2(tangent.x, tangent.y);
            float force = Range(-.5f, 1.5f), scale = Range(.01f, 3);
            int seed = random.Next(1, int.MaxValue);
            var tear = new TearProfile(point, pull, force, 1, scale, pattern, seed);
            var replay = new TearProfile(point, pull, force, 2, scale, pattern, seed);
            Check(tear.height > 0 && tear.height <= .052001f && tear.Center(0) == 0, "tear envelope", i);
            float row = Range(-tear.height, tear.height);
            for (int side = -1; side <= 1; side += 2)
            {
                float border = tear.Border(row, side);
                Check(Mathf.Abs(border) <= tear.width + 1e-6f && tear.HalfWidth(side * tear.TipHeight(side), side) == 0,
                      "bounded and closed lips", i);
                Check(border == replay.Border(row, side), "shape independent of history index", i);
                float run = tear.RunLength(i % 47 - 23, side);
                Check(run >= 0 && run <= .110f && (pattern != KnitPattern.Net || run == 0), "ladder reach", i);
            }
        }
        CheckGrid();
        CheckSchedule(random);
        CheckLighting(random);
        CheckCapsules();
        Debug.Log($"PROPERTY_PASS seed={Seed} cases={Samples} plus grid, lighting and capsule boundaries");
    }

    static void CheckSchedule(Random random)
    {
        double pending = 0;
        Check(StockingPatch.ConsumeSteps(ref pending, .05f, true) == 3, "50 ms hold", 0);
        Check(StockingPatch.ConsumeSteps(ref pending, .05f, false) == 6, "50 ms recoil", 1);
        double total = 0;
        pending = 0;
        for (int i = 0; i < Samples; i++)
        {
            float dt = i % 11 == 0 ? 1f / 120 : (float)random.NextDouble() * .05f;
            bool held = i % 2 == 0;
            double before = Math.Floor(total);
            total += 120.0 * dt;
            int steps = StockingPatch.ConsumeSteps(ref pending, dt, held);
            Check(steps == Math.Min(held ? 3 : 6, Math.Floor(total) - before) &&
                  pending >= 0 && pending < 1, "fixed-step budget and fractional carry", i);
        }
    }

    static void CheckGrid()
    {
        // Two adjacent faces on one leg and an ineligible mixed-side boundary.
        var points = new[] { new Vector4(0, 0, 0, 1), new Vector4(1, 0, 0, 1),
            new Vector4(0, 1, 0, 1), new Vector4(1, 1, 0, 1), new Vector4(0, 0, 1, -1) };
        int[] source = { 0, 1, 2, 2, 1, 3, 0, 1, 4 };
        for (int n = -1; n <= 32; ++n)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            try { StockingGrid.Bake(writer, n, points, source); }
            catch (ArgumentOutOfRangeException e) when (n <= 0 && e.ParamName == "divisions")
            {
                Check(stream.Length == 0, "invalid division wrote partial grid", n);
                continue;
            }
            Check(n > 0, "accepted nonpositive divisions", n);
            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            var grid = new StockingGrid(reader, points, source);
            Check(grid.TileCount == 2 && grid.WeldCount == (n + 1) * (n + 1), "seam weld and boundary exclusion", n);
            Check(grid.indices.Length == 3 * n * n && grid.weights.Length == (n + 1) * (n + 2) / 2, "tile cardinality", n);
            foreach (var w in grid.weights)
                Check(w.x >= 0 && w.y >= 0 && w.z >= 0 && Mathf.Abs(w.x + w.y + w.z - 1) < 1e-6f, "barycentric simplex", n);
            for (int k = 0; k < grid.indices.Length; k += 3)
            {
                var a = grid.weights[grid.indices[k]];
                var b = grid.weights[grid.indices[k + 1]];
                var c = grid.weights[grid.indices[k + 2]];
                Check(Mathf.Abs(Vector3.Cross(b - a, c - a).x * n * n - 1) < .00001f, "equal positive tile areas", n);
            }
        }
    }

    static void CheckLighting(Random random)
    {
        // b8f271b: the standard pipeline folds exposure into intensity exactly once.
        var go = new GameObject("Light property fixture");
        go.SetActive(false);
        var data = ScriptableObject.CreateInstance<UniversalRendererData>();
        var outline = ScriptableObject.CreateInstance<miHoYoFeature>();
        var other = ScriptableObject.CreateInstance<miHoYoFeature>();
        try
        {
            var light = go.AddComponent<CharacterLight>();
            light.volume = go.AddComponent<Volume>();
            var bloom = light.volume.profile.Add<Bloom>();
            var events = go.AddComponent<UIEvents>();
            outline.name = "Outline";
            other.name = "Unrelated";
            data.rendererFeatures.Add(outline);
            data.rendererFeatures.Add(other);
            typeof(UIEvents).GetField("outlineRenderer", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).SetValue(events, data);
            for (int i = 0; i < 128; ++i)
            {
                float t = (float)random.NextDouble() * 2, e = .1f + (float)random.NextDouble() * 4.9f;
                float value = (float)random.NextDouble() * 5;
                light.BloomThreshold = t;
                if ((i & 1) == 0) light.BloomExpossure = e;
                light.BloomIntensity = value;
                if ((i & 1) != 0) light.BloomExpossure = e;
#if SILK_CUSTOM_URP
                Check(bloom.threshold.value == t && bloom.intensity.value == value && bloom.mhyBloomExpossure.value == e, "custom Bloom", i);
#else
                Check(bloom.threshold.value == Mathf.LinearToGammaSpace(t) && bloom.intensity.value == value * e, "stock Bloom", i);
#endif
                bool active = random.Next(2) != 0;
                events.OnOutlineSwitch(active);
                Check(outline.isActive == active && other.isActive, "only toggle outline", i);
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(data);
            UnityEngine.Object.DestroyImmediate(outline);
            UnityEngine.Object.DestroyImmediate(other);
        }
    }

    static void CheckCapsules()
    {
        for (int segment = 0; segment < 2; segment++)
        for (int i = 0; i <= 100; i++)
        {
            float t = i * .01f;
            var center = Vector3.up * t;
            float r = segment == 0 ? .057f - .023f * t : .033f - .015f * t + .048f * t * (1 - t);
            var p = StockingPatch.OutsideLeg(center + Vector3.right * (i % 2 * 1e-6f), Vector3.zero, Vector3.up, segment);
            Check(Vector3.Distance(p, center) >= r - 1e-6f && Mathf.Abs(p.y - t) < 1e-6f, "capsule axis", i);
            var sphere = StockingPatch.OutsideLeg(center, center, center, segment);
            Check(Vector3.Distance(sphere, center) > .032f, "collapsed segment", i);
        }
    }
}
#endif
