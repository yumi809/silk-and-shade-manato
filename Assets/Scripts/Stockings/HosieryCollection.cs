using System;
using System.Collections.Generic;
using UnityEngine;

public enum KnitPattern
{
    Stars,
    Plain,
    Gradient,
    Lace,
    Diamond,
    Net,
    ThighHigh
}

// Appearance variants share the same ThighHigh coverage and interaction chart.
public enum ThighHighDesign
{
    Lace,
    Satin,
    DoubleStripe,
    Gradient,
    Diamond,
    Dots
}

[Serializable]
public sealed class HosieryStyle
{
    public string title;
    public KnitPattern pattern;
    public ThighHighDesign thighHighDesign;
    public Color dye, trim;
    [Range(0, 1)]
    public float density, gloss, roughness;
    public float elasticity, tearSize;
    public Texture2D weave;
    public Texture2D preview;
    public bool HasHem => pattern == KnitPattern.ThighHigh;
    // Reference welt height for a 1.7 m rig, in bind-space metres.
    public const float ThighHem = .666f;
    // A short character needs the welt lower in absolute terms. Wardrobes that
    // wrap a scaled rig overwrite this on their own copy of the presets, so the
    // shared asset stays untouched and legacy presets fall back to the constant.
    [NonSerialized] public float hemTop;
    public float Top => HasHem ? (hemTop > 0 ? hemTop : ThighHem) : 1f;
    // Presets are plain serializable data, so a wardrobe can own a scaled copy
    // without touching the shared collection asset.
    public HosieryStyle Clone() => (HosieryStyle)MemberwiseClone();
    internal float HemHeight(float side, Vector2 offsets) =>
        HasHem ? Top + (side > 0 ? offsets.y : offsets.x) : Top;

    // Same smooth angular falloff as the material. U wraps at the back seam.
    internal static float HemArc(float side, float u, Vector4 grip)
    {
        if (side * grip.y <= 0) return 0;
        float distance = Mathf.Abs(Mathf.Repeat(u - grip.x + .5f, 1f) - .5f);
        return 1f - Mathf.SmoothStep(0f, 1f, distance / .34f);
    }

    internal static float GripOffset(float side, float u, Vector4 grip) =>
        grip.z == 0 ? 0 : grip.z * HemArc(side, u, grip);

    // Folds store length in the narrow band below the moving welt. These two
    // chart conversions are exact inverses of each other and of Stocking.hlsl.
    internal static float FoldWidth(float drop) =>
        .028f + .026f * Mathf.SmoothStep(0, 1, drop / .16f) +
        .020f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .45f, drop));

    // The whole lace welt must transmit a new grab before its length packs
    // into the narrow roll. Shrinking support joins the mature fold smoothly.
    internal static float MaterialFoldWidth(float drop) =>
        Mathf.Lerp(.120f, FoldWidth(drop), Mathf.SmoothStep(0, 1, drop / .22f));

    internal static float MaterialHeight(float y, float top, float hem)
    {
        if (hem < 0 || hem == top) return y;
        if (y >= hem) return top + (y - hem);
        float drop = top - hem;
        float width = MaterialFoldWidth(drop);
        float baseY = Mathf.Min(hem, top) - width;
        if (y <= baseY) return y;
        float q = (y - baseY) / (hem - baseY);
        return drop > 0 ? y + drop * q * q : baseY + width * q;
    }

    internal static float WornHeight(float m, float top, float hem)
    {
        if (hem < 0 || hem == top) return m;
        if (m >= top) return hem + (m - top);
        float drop = top - hem;
        float width = MaterialFoldWidth(drop);
        float baseY = Mathf.Min(hem, top) - width;
        if (m <= baseY) return m;
        float t = m - baseY, span = hem - baseY;
        return drop > 0 ? baseY + 2 * t / (1 + Mathf.Sqrt(1 + 4 * drop * t / (span * span))) :
            baseY + t * span / width;
    }

    internal static float FoldOverlap(float y, float top, float hem)
    {
        float drop = top - hem;
        if (hem < 0 || drop <= 0 || y > hem) return 0;
        float q = (hem - y) / FoldWidth(drop);
        if (q >= 1) return 0;
        return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.004f, .065f, drop)) *
            (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.58f, 1, q)));
    }

    internal static float FoldInnerHeight(float m, float top, float hem) =>
        Mathf.Max(hem - FoldWidth(top - hem), m - Mathf.Min(.120f, .65f * (top - hem)));

    internal static float RollRelief(float y, float top, float hem)
    {
        float drop = top - hem;
        if (hem < 0 || drop <= 0 || y > hem) return 0;
        float q = (hem - y) / FoldWidth(drop);
        if (q >= 1) return 0;
        float mass = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.006f, .155f, drop)) *
            (1 + .65f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.10f, .45f, drop)));
        return mass * (.0048f * HemBell(q - .25f, .25f) + .0033f * HemBell(q - .68f, .28f)
            - .0010f * HemBell(q - .47f, .14f));
    }

    static float HemBell(float x, float width) => 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(x) / width);

    // Match HoseHemRelief in Stocking.hlsl so the ray meets the displaced silhouette.
    internal static float HemRelief(float depth, float y, float gather, float arc, float tension)
    {
        if (depth < -.068f || depth > .078f) return 0;
        float taut = arc * tension;
        float shoulder = 4 * taut * (1 - arc);
        float soft = Mathf.Lerp(.44f, 1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.42f, .59f, y)));
        // A low, broad shoulder preserves the leg curve around the shallow
        // elastic contact. Gathered fabric remains on the covered side.
        float shoulderWidth = depth < -.018f ? .045f : .029f;
        float skin = soft * ((.00110f + .00035f * taut) * HemBell(depth + .018f, shoulderWidth)
                          - (.00155f + .00050f * taut) * HemBell(depth - .003f, .027f));
        float cloth = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.001f, .012f, depth));
        float lip = (.00045f + .0028f * gather + .0020f * taut) * HemBell(depth - .011f, .011f + .003f * gather);
        float tent = .0056f * taut * arc * HemBell(depth - .012f, .033f);
        float folds = .0022f * (HemBell(depth - .015f - .022f * (1 - arc), .006f)
                        + .55f * HemBell(depth - .033f - .034f * (1 - arc), .008f));
        return skin + cloth * (lip + tent) + shoulder * folds;
    }

    // Open mesh carries tension only along its strands.
    public float Compression => .8f * (pattern == KnitPattern.Net ? .34f : Mathf.Lerp(.76f, 1f, density));
    public float Rise => (.0064f + .004f * density) * Compression;

    // A pinch spans several strands, including the gaps in a fishnet weave.
    // StockingSurface checks the garment mask and actual tears separately.
    public bool Covers(Vector4 p, Vector2 offsets = default) => p.y <= HemHeight(p.w, offsets);
}

[CreateAssetMenu(menuName = "Character/Hosiery collection")]
public sealed class HosieryCollection : ScriptableObject
{
    public HosieryStyle[] styles;
}

public static class HosieryDefaults
{
    // The authored StarRail rigs open on the plain black pair. Every character
    // that wraps this wardrobe resolves its opening preset through here, so a
    // new model never invents a rule of its own.
    public static int Resolve(HosieryStyle[] styles, string title)
    {
        if (!string.IsNullOrEmpty(title))
        {
            int named = System.Array.FindIndex(styles, style => style.title == title);
            if (named >= 0) return named;
            Debug.LogWarning("Hosiery preset \"" + title + "\" is not in the wardrobe, using the shared default");
        }
        int plain = System.Array.FindIndex(styles, style => style.pattern == KnitPattern.Plain && style.title == "经典黑丝");
        return Mathf.Max(0, plain);
    }
}

public sealed class Wardrobe
{
    readonly StockingDamage damage;
    readonly StockingPatch patch;
    readonly List<TearProfile>[] tears;
    readonly float[] gloss;
    readonly Vector2[] hems;
    internal const float AnkleHemReference = .15f, HighHemReference = .74f;
    // Scaled per character so the same drag range works on a short rig.
    internal readonly float AnkleHem = AnkleHemReference, HighHem = HighHemReference;
    internal Vector2 HemOffsets => hems[Index];
    internal float HemHeight(float side) => Current.HemHeight(side, HemOffsets);
    public readonly HosieryStyle[] styles;
    public int Index { get; private set; }
    public float Gloss => gloss[Index];
    public HosieryStyle Current => styles[Index];

    public Wardrobe(StockingDamage damage, StockingPatch patch, float hemScale = 1f)
    {
        this.damage = damage;
        this.patch = patch;
        styles = Resources.Load<HosieryCollection>("Stockings/Wardrobe").styles;
        if (hemScale != 1f)
        {
            // The welt is authored against a 1.7 m rig. A shorter character owns
            // private copies so the shared preset asset keeps its reference values.
            var scaled = new HosieryStyle[styles.Length];
            for (int i = 0; i < styles.Length; i++)
            {
                scaled[i] = styles[i].Clone();
                if (scaled[i].HasHem) scaled[i].hemTop = HosieryStyle.ThighHem * hemScale;
            }
            styles = scaled;
            AnkleHem = AnkleHemReference * hemScale;
            HighHem = HighHemReference * hemScale;
        }
        tears = new List<TearProfile>[styles.Length];
        gloss = new float[styles.Length];
        hems = new Vector2[styles.Length];
        for (int i = 0; i < styles.Length; i++)
        {
            tears[i] = new List<TearProfile>();
            gloss[i] = styles[i].gloss;
        }

        Apply();
    }

    public void Select(int index)
    {
        if (index == Index)
        {
            // Reselecting the worn pair puts back only a fully removed stocking.
            Vector2 offsets = HemOffsets;
            if (offsets.x == -1f) offsets.x = 0;
            if (offsets.y == -1f) offsets.y = 0;
            hems[Index] = offsets;
            patch?.SetHemState(offsets, Vector4.zero);
            return;
        }
        tears[Index].Clear();
        tears[Index].AddRange(damage.Tears);
        Index = index;
        damage.Style = Current;
        damage.Load(tears[index]);
        Apply();
    }

    internal void SlideHem(float side, float height)
    {
        SetHemOffset(side, Mathf.Clamp(height, AnkleHem, HighHem) - Current.Top);
    }

    internal void RemoveStocking(float side) => SetHemOffset(side, -1f);

    void SetHemOffset(float side, float offset)
    {
        if (!Current.HasHem) return;
        Vector2 offsets = HemOffsets;
        if (side > 0) offsets.y = offset;
        else offsets.x = offset;
        // The solver may take several substeps. Upload the final height and
        // local elastic stretch together before rendering the frame.
        hems[Index] = offsets;
    }

    public void SetGloss(float value)
    {
        gloss[Index] = Mathf.Clamp01(value);
        Apply();
    }

    void Apply()
    {
        damage.Style = Current;
        patch?.Sync(Gloss, HemOffsets); // null on the UI host (no default actor)
    }
}
