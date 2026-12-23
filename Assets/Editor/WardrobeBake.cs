using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class WardrobeBake
{
    const string Folder = "Assets/Resources/Stockings/";
    internal static T Save<T>(T asset, string path)
        where T : UnityEngine.Object
    {
        var existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!existing)
        {
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        if (asset is Mesh src && existing is Mesh dst)
        {
            dst.ClearBlendShapes();
            dst.Clear(false);
            dst.indexFormat = src.indexFormat;
            dst.vertices = src.vertices;
            dst.normals = src.normals;
            if (src.tangents.Length > 0)
                dst.tangents = src.tangents;
            if (src.colors32.Length > 0)
                dst.colors32 = src.colors32;
            dst.uv = src.uv;
            if (src.uv2.Length > 0)
                dst.uv2 = src.uv2;
            var coords = new List<Vector4>();
            src.GetUVs(2, coords);
            if (coords.Count > 0)
                dst.SetUVs(2, coords);
            dst.bindposes = src.bindposes;
            dst.boneWeights = src.boneWeights;
            dst.triangles = src.triangles;
            for (int i = 0; i < src.blendShapeCount; i++)
            {
                var v = new Vector3[src.vertexCount];
                var n = new Vector3[v.Length];
                var t = new Vector3[v.Length];
                for (int j = 0; j < src.GetBlendShapeFrameCount(i); j++)
                {
                    src.GetBlendShapeFrameVertices(i, j, v, n, t);
                    dst.AddBlendShapeFrame(src.GetBlendShapeName(i), src.GetBlendShapeFrameWeight(i, j), v, n, t);
                }
            }
        }
        else
            EditorUtility.CopySerialized(asset, existing);
        EditorUtility.SetDirty(existing);
        AssetDatabase.SaveAssetIfDirty(existing);
        UnityEngine.Object.DestroyImmediate(asset);
        return existing;
    }

    static Color ColorOf(string hex)
    {
        if (!ColorUtility.TryParseHtmlString("#" + hex, out var color))
            throw new ArgumentException(hex);
        return color;
    }

    static float Line(float d, float w) => 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(w - .003f, w + .003f, Mathf.Abs(d)));
    static float Period(float t) => Mathf.Repeat(t + .5f, 1) - .5f;
    static float Flower(float x, float y)
    {
        x = Period(x);
        y = Period(y);
        float r = Mathf.Sqrt(x*x + y*y);
        float a = Mathf.Atan2(y,x) + .32f*r;
        float petal = .085f + .17f*Mathf.Pow(.5f + .5f*Mathf.Cos(5*a), .52f);
        float inner = .063f + .103f*(.5f + .5f*Mathf.Cos(5*a + 2.65f));
        float thread = Line(r-petal,.008f);
        thread = Mathf.Max(thread,.76f*Line(r-.83f*petal,.004f));
        thread = Mathf.Max(thread,Line(r-inner,.006f));
        if (r < petal)
        {
            float rib = Line(Period(37*r + 1.9f*Mathf.Sin(5*a)),.16f);
            thread = Mathf.Max(thread,.23f+.46f*rib);
        }
        float seed = Mathf.Sqrt((r-.043f)*(r-.043f) + .001f*Mathf.Pow(Mathf.Sin(5*a),2));
        return Mathf.Max(thread,Mathf.Max(Line(seed,.010f),Line(r,.024f)));
    }

    static float Lace(float x, float y)
    {
        const float tau = Mathf.PI*2;
        float vine = Period(x-.22f*Mathf.Sin(y*tau));
        float flower = Mathf.Max(Flower(x,y),Flower(.5f-x,y-.5f));
        float stem = Mathf.Max(Line(vine,.009f),Line(Mathf.Abs(vine)-.024f,.004f));
        float leafY = Period(2*y-.5f);
        float leafX = Period(x-.5f+.16f*leafY);
        float leaf = Mathf.Sqrt(leafX*leafX+leafY*leafY*.24f);
        float leaves = Mathf.Max(Line(leaf-.087f,.006f),Line(leaf-.062f,.004f));
        float mesh = Mathf.Max(Line(Period((x+y)*16),.095f),Line(Period((x-y)*16),.095f));
        return Mathf.Max(Mathf.Max(flower,stem),Mathf.Max(leaves,.19f*mesh));
    }

    // One repeat of the embroidered border, in millimetres. Bake coverage
    // and thread relief together so distant stitches filter in a single lookup.
    internal static Texture2D LaceBorder()
    {
        const int size = 512;
        var tile = new Texture2D(size,size,TextureFormat.RGBA32,true,true)
        {
            name = "LaceBorder", wrapModeU = TextureWrapMode.Repeat,
            wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4
        };
        float Cord(float d,float width) => 1-Mathf.SmoothStep(0,1,(Mathf.Abs(d)-width*.55f)/(width*.65f));
        float Periodic(float u) => Mathf.Abs(u-Mathf.Round(u));
        var pixels = new Color32[size*size];
        for (int j=0; j<size; j++)
        for (int i=0; i<size; i++)
        {
            float x = Mathf.Abs((i+.5f)*32/size-16), y = (j+.5f)*24/size;
            float wave = Mathf.Cos(x*Mathf.PI/16);
            float border = 19+2.7f*wave;
            float backing = Mathf.SmoothStep(0,1,(y-border+.24f)/.48f);
            float net = Cord(Mathf.Min(Periodic(x*.625f+y*.48f),Periodic(x*.625f-y*.48f)),.067f);
            float cord = Mathf.Max(Cord(y-1,.47f),Cord(y-border,.42f));
            cord = Mathf.Max(cord,.68f*Cord(y-border+1.08f,.15f));
            // Small looped stitches connect the scallop to the backing.
            float loopX = Periodic(x/2)*2;
            float loopY = y-border+1.14f;
            float loop = Mathf.Sqrt(loopX*loopX+loopY*loopY);
            cord = Mathf.Max(cord,.86f*Cord(loop-.71f,.13f));
            float vine = 9-4.1f*wave;
            cord = Mathf.Max(cord,Cord(y-vine,.27f));
            float bead = loopX;
            cord = Mathf.Max(cord,Cord(Mathf.Sqrt(bead*bead+(y-2.15f)*(y-2.15f)),.28f));

            float dy = y-12;
            float angle = Mathf.Atan2(x,dy);
            float radius = Mathf.Sqrt(x*x+dy*dy);
            float petal = radius-4.55f-1.95f*Mathf.Cos(5*angle);
            float fill = 1-Mathf.SmoothStep(0,1,(petal+.2f)/.4f);
            float ribs = Periodic(2.4f*radius+.52f*Mathf.Cos(5*angle));
            float satin = fill*(.40f+.51f*Cord(ribs,.18f));
            float vein = radius*Mathf.Sin(2.5f*angle);
            cord = Mathf.Max(cord,.8f*fill*Cord(vein,.26f)*Mathf.Clamp01((4.8f-radius)*2));
            cord = Mathf.Max(cord,Cord(petal,.37f));
            cord = Mathf.Max(cord,Mathf.Max(Cord(radius-1.48f,.26f),Cord(radius,.77f)));

            // Opposing leaves grow out of the connecting vine.
            for (int side=-1; side<=1; side+=2)
            {
                float dx = x-(side>0?9.1f:12.2f);
                float h = y-(side>0?13.3f:6.7f);
                float u = (.66f*dx-.75f*h*side)/4.25f;
                float v = (.75f*dx+.66f*h*side)/1.62f;
                float leaf = u*u+Mathf.Abs(v)-1;
                cord = Mathf.Max(cord,Cord(leaf,.16f));
                if (leaf<0)
                {
                    satin = Mathf.Max(satin,.43f+.32f*Cord(Periodic(8*u+Mathf.Abs(v)),.19f));
                    cord = Mathf.Max(cord,.83f*Cord(v,.09f));
                }
            }

            float open = (1-backing)*Mathf.SmoothStep(0,1,y/1.3f);
            float stitch = Mathf.Max(cord,satin);
            float alpha = Mathf.Lerp(.81f,.23f+.45f*net,open);
            alpha = Mathf.Lerp(alpha,.99f,stitch);
            pixels[j*size+i] = new Color(.56f*cord+.22f*satin,stitch,open*net,alpha);
        }
        tile.SetPixels32(pixels);
        tile.Apply();
        return Save(tile,Folder+"LaceBorder.asset");
    }

    static Texture2D Tile(string name, KnitPattern type)
    {
        const int size = 512;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
        {
            name = name,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4
        };
        var pixels = new Color32[size * size];
        for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = (i + .5f) / size, y = (j + .5f) / size;
                float d = Mathf.Min(Mathf.Abs(Period(x + y)), Mathf.Abs(Period(x - y)));
                float v;
                if (type == KnitPattern.Net)
                    v = Line(d, .030f);
                else if (type == KnitPattern.Diamond)
                {
                    float alternate = Mathf.Repeat(Mathf.Floor(2*(x+y))+Mathf.Floor(2*(x-y)),2);
                    float twill = Line(Period((x+(alternate*2-1)*y)*38),.22f);
                    v = Mathf.Max(Line(d,.010f),Mathf.Max(.62f*Line(d-.036f,.004f),alternate*(.075f+.12f*twill)));
                }
                else
                    v = Lace(x,y);

                byte b = (byte)Mathf.RoundToInt(255 * v);
                pixels[j * size + i] = new Color32(b, b, b, 255);
            }

        tex.SetPixels32(pixels);
        tex.Apply();
        return Save(tex, Folder + name + ".asset");
    }

    // One periodic, mip-filtered tile. R is the interlocking yarn, G is
    // filament variation, B is low-frequency dye variation, A is fine grain.
    public static void BakeFiber()
    {
        const int size = 512;
        const float tau = 2 * Mathf.PI;
        var tile = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
        {
            name = "Fiber",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4
        };
        var pixels = new Color32[size * size];
        var random = new System.Random(273);
        for (int j = 0; j < size; j++)
        {
            float v = (j + .5f) / size;
            float course = tau * 46 * v;
            for (int i = 0; i < size; i++)
            {
                float u = (i + .5f) / size;
                float grain = (float)random.NextDouble();
                float wale = 38 * u + .028f * Mathf.Sin(tau * (3*u + 2*v));
                float bend = .21f * Mathf.Cos(course);
                float a = Period(wale + bend), b = Period(wale - bend + .5f);
                float knit = Mathf.Exp(-62 * Mathf.Min(a*a, b*b));
                float filament = .5f + .32f * Mathf.Sin(tau*2*(wale + bend)) + .18f * (grain*2-1);
                float variation = .5f + .19f*Mathf.Sin(tau*(3*u+v)) * Mathf.Cos(tau*(u-4*v))
                    + .14f*Mathf.Sin(tau*(9*u-7*v)) + .09f*Mathf.Cos(tau*(17*u+11*v));
                pixels[j*size+i] = new Color(knit, filament, variation, grain);
            }
        }
        tile.SetPixels32(pixels);
        tile.Apply(true, false);
        Save(tile, Folder + "Fiber.asset");
    }

    static void AppendThighHighStyles(List<HosieryStyle> list, Texture2D diamond)
    {
        void Add(string title, ThighHighDesign design, string dye, string trim,
            float density, float gloss, float roughness, float elasticity, float tearSize, Texture2D weave = null)
        {
            // Keep existing indices, previews and any authored preset changes.
            if (list.Exists(style => style.title == title)) return;
            list.Add(new HosieryStyle {
                title = title, pattern = KnitPattern.ThighHigh, thighHighDesign = design,
                dye = ColorOf(dye), trim = ColorOf(trim), density = density, gloss = gloss,
                roughness = roughness, elasticity = elasticity, tearSize = tearSize, weave = weave,
                preview = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Look" + list.Count + ".png")
            });
        }

        Add("曜黑过膝", ThighHighDesign.Satin, "171921", "11131b", .55f, .73f, .30f, 1.02f, .96f);
        Add("雪绒双线", ThighHighDesign.DoubleStripe, "f0edf2", "4e4c67", .82f, .28f, .72f, 1.08f, .88f);
        Add("紫晶渐变", ThighHighDesign.Gradient, "242034", "9c77c4", .58f, .65f, .40f, 1.05f, .96f);
        Add("菱纹过膝", ThighHighDesign.Diamond, "403244", "171923", .48f, .47f, .56f, 1.03f, 1f, diamond);
        Add("星点薄纱", ThighHighDesign.Dots, "251f2c", "0e1018", .38f, .46f, .58f, .93f, 1.06f);
    }

    [MenuItem("Tools/Stockings/Add thigh-high styles", true)]
    static bool CanAppend() => System.IO.File.Exists(Folder + "Wardrobe.asset") &&
        System.IO.File.Exists(Folder + "Jacquard.asset");

    [MenuItem("Tools/Stockings/Add thigh-high styles")]
    public static void AddThighHighStyles()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<HosieryCollection>(Folder + "Wardrobe.asset");
        if (!catalog || catalog.styles == null)
            throw new InvalidOperationException("Create the base wardrobe before appending styles.");
        var diamond = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Jacquard.asset");
        if (!diamond) throw new InvalidOperationException("The existing Jacquard weave is missing.");
        var list = new List<HosieryStyle>(catalog.styles);
        AppendThighHighStyles(list, diamond);
        catalog.styles = list.ToArray();
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssetIfDirty(catalog);
        Debug.Log("Thigh-high presets ready: " + list.Count + " wardrobe styles.");
    }

    [MenuItem("Tools/Stockings/Create wardrobe presets")]
    public static void Create()
    {
        BakeFiber();
        var lace = Tile("Floral", KnitPattern.Lace);
        var diamond = Tile("Jacquard", KnitPattern.Diamond);
        var net = Tile("MeshKnit", KnitPattern.Net);
        var list = new List<HosieryStyle>();
        void Add(string title, KnitPattern pattern, string dye, string trim, float density, float gloss, float roughness, float elasticity, float tearSize, Texture2D weave = null)
        {
            list.Add(new HosieryStyle { title = title, pattern = pattern, dye = ColorOf(dye), trim = ColorOf(trim), density = density, gloss = gloss, roughness = roughness, elasticity = elasticity, tearSize = tearSize, weave = weave });
        }

        Add("星月原款", KnitPattern.Stars, "51415f", "d3b4be", .44f, .62f, .52f, 1, 1);
        Add("极薄黑丝", KnitPattern.Plain, "1e2028", "31243a", .40f, .45f, .65f, .88f, 1.10f);
        Add("经典黑丝", KnitPattern.Plain, "171922", "302938", .75f, .49f, .64f, 1.14f, .88f);
        Add("亮面黑丝", KnitPattern.Plain, "181821", "412d4a", .77f, .85f, .24f, 1.18f, .84f);
        Add("珍珠白丝", KnitPattern.Plain, "f1eaf2", "fff8ee", .37f, .66f, .49f, 1.01f, .93f);
        Add("自然肤色", KnitPattern.Plain, "cb927c", "ffe3cb", .24f, .20f, .80f, .82f, 1.12f);
        Add("烟灰渐变", KnitPattern.Gradient, "242838", "968aab", .63f, .44f, .55f, 1.06f, .96f);
        Add("紫晶丝缎", KnitPattern.Plain, "542485", "9374bd", .65f, .76f, .32f, 1.10f, .93f);
        Add("花卉蕾丝", KnitPattern.Lace, "302638", "21162e", .42f, .39f, .65f, .91f, 1.04f, lace);
        Add("菱格提花", KnitPattern.Diamond, "55415d", "281e39", .48f, .42f, .55f, 1.07f, .95f, diamond);
        Add("细网丝袜", KnitPattern.Net, "251b2b", "201629", .92f, .36f, .61f, 1.28f, 1.17f, net);
        Add("蕾丝过膝袜", KnitPattern.ThighHigh, "36283f", "1d1529", .55f, .52f, .48f, .97f, 1, lace);
        AppendThighHighStyles(list, diamond);
        var catalog = ScriptableObject.CreateInstance<HosieryCollection>();
        catalog.name = "Wardrobe";
        catalog.styles = list.ToArray();
        for (int i = 0; i < list.Count; i++)
            list[i].preview = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Look" + i + ".png");
        Save(catalog, Folder + "Wardrobe.asset");
    }
}
