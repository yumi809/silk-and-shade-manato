#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// Keep this beside TearProfile in Assembly-CSharp. No scene, rig or textures required.
public sealed class SilkFabricPreview : EditorWindow
{
    const int Size = 512;
    const float MetresPerPixel = .00025f; // 128 mm swatch, 40 pixels per centimetre
    [SerializeField] int seed = 42;
    [SerializeField] float strength = .72f, angle = 25f;
    [SerializeField] bool net;

    Texture2D preview;
    Color32[] fabric, pixels;
    string dimensions;

    [MenuItem("Tools/Silk and Shade/Fabric Preview")]
    static void Open()
    {
        var window = GetWindow<SilkFabricPreview>("Fabric Preview");
        window.minSize = new Vector2(320, 460);
        window.Show();
    }

    void OnDisable()
    {
        if (preview) DestroyImmediate(preview);
        fabric = pixels = null;
    }

    void OnGUI()
    {
        GUILayout.Space(8);
        EditorGUILayout.LabelField("Silk and Shade   /   Fabric Preview", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.BeginHorizontal();
        seed = EditorGUILayout.IntField("Seed", seed);
        bool next = GUILayout.Button("Next", GUILayout.Width(55));
        if (next) seed = unchecked(seed + 1);
        EditorGUILayout.EndHorizontal();
        strength = EditorGUILayout.Slider("Strength", strength, 0, 1);
        angle = EditorGUILayout.Slider("Pull angle (degrees)", angle, -180, 180);
        net = EditorGUILayout.Toggle("Snap to net strands", net);
        bool changed = EditorGUI.EndChangeCheck();

        if (changed || next || !preview || pixels == null) RenderSwatch();
        float side = Mathf.Max(1, Mathf.Min(position.width - 20, position.height - 174));
        Rect box = GUILayoutUtility.GetRect(1, side, GUILayout.ExpandWidth(true));
        box.x += (box.width - side) * .5f;
        box.width = side;
        GUI.DrawTexture(box, preview, ScaleMode.ScaleToFit, false);
        GUILayout.Space(4);
        EditorGUILayout.LabelField(dimensions, EditorStyles.centeredGreyMiniLabel);
        EditorGUILayout.LabelField("Grid 10 mm   /   0° right, 90° up", EditorStyles.centeredGreyMiniLabel);
    }

    void CreateSwatch()
    {
        preview = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
        {
            name = "Fabric Preview",
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        fabric = new Color32[Size * Size];
        pixels = new Color32[fabric.Length];
        for (int y = 0; y < Size; ++y)
        for (int x = 0; x < Size; ++x)
        {
            int u = Mathf.Abs(x - Size / 2), v = Mathf.Abs(y - Size / 2);
            int light = ((x + y) % 6 == 0 ? 10 : 0) + ((x - y) % 6 == 0 ? 7 : 0);
            if (u % 40 == 0 || v % 40 == 0) light += u == 0 || v == 0 ? 25 : 12;
            fabric[y * Size + x] = new Color32((byte)(65 + light), (byte)(57 + light),
                (byte)(99 + light), 255);
        }
    }

    void RenderSwatch()
    {
        if (!preview || pixels == null) CreateSwatch();
        System.Array.Copy(fabric, pixels, fabric.Length);
        float rad = angle * Mathf.Deg2Rad;
        var direction = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        var tear = new TearProfile(new Vector4(.055f, .5f, .072f, 1f), direction,
            strength, seed, 1f, net ? KnitPattern.Net : KnitPattern.Stars);
        float bottom = -tear.TipHeight(-1), top = tear.TipHeight(1);
        float maxSpan = 0;
        var rim = new Color32(255, 213, 156, 255);
        var hole = new Color32(22, 19, 37, 255);
        for (int row = 0; row < Size; ++row)
        {
            float y = (row - Size / 2) * MetresPerPixel;
            if (y < bottom || y > top) continue;
            float center = tear.Center(y);
            float left = center - tear.HalfWidth(y, -1);
            float right = center + tear.HalfWidth(y, 1);
            maxSpan = Mathf.Max(maxSpan, right - left);
            int start = Mathf.Clamp(Mathf.RoundToInt(left / MetresPerPixel) + Size / 2, 0, Size - 1);
            int end = Mathf.Clamp(Mathf.RoundToInt(right / MetresPerPixel) + Size / 2, 0, Size - 1);
            for (int col = start; col <= end; ++col)
                pixels[row * Size + col] = col - start < 2 || end - col < 2 ? rim : hole;
        }
        dimensions = $"Max width {maxSpan * 1000f:F1} mm    /    Height {(top - bottom) * 1000f:F1} mm";
        preview.SetPixels32(pixels);
        preview.Apply(false, false);
    }
}
#endif
