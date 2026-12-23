using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Small screen-space feedback for affection: hearts that float up from where
// he was patted or praised, and a short line he says. Soft and brief, so the
// view never gets cluttered.
public sealed class Affection : MonoBehaviour
{
    static Affection instance;
    Canvas canvas;
    Font font;

    sealed class Item
    {
        public RectTransform rect;
        public Graphic graphic;
        public Vector3 world;
        public Vector2 drift, offset;
        public float age, life, size;
        public bool heart, above;
    }
    readonly List<Item> items = new List<Item>();
    Item line;

    static readonly string[] LinesEn =
    {
        "H-hey... thanks.", "Heh. Nice to hear.", "...Don't make it weird.", "Okay, that felt nice.", "Keep it up and I'll get spoiled.",
    };
    static readonly string[] LinesRu =
    {
        "Э-эй... спасибо.", "Хех. Приятно слышать.", "...Только без странностей.", "Ладно, это было приятно.", "Продолжишь — избалуешь меня.",
    };
    int lastLine = -1;

    static Affection Get()
    {
        if (instance) return instance;
        instance = new GameObject("Affection").AddComponent<Affection>();
        return instance;
    }

    void Awake()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        // The menu font: in a browser the built-in Arial has no Cyrillic at all.
        font = Resources.Load<Font>("Stockings/KeqingUI");
        if (!font) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
    }

    public static void Hearts(Vector3 world, int count)
    {
        var a = Get();
        for (int i = 0; i < count; i++)
        {
            float size = Random.Range(26f, 40f);
            var item = a.Make("♥", size, new Color(1f, .45f, .62f), true);
            item.world = world;
            item.drift = new Vector2(Random.Range(-45f, 45f), Random.Range(70f, 120f));
            item.life = Random.Range(1.1f, 1.6f);
            item.age = -i * .12f;
            item.size = size;
            a.items.Add(item);
        }
    }

    public static void Say(Vector3 world) => Say(world, null, null);

    // A given line, or a random thank-you when none is given.
    public static void Say(Vector3 world, string en, string ru)
    {
        var a = Get();
        int n = LinesEn.Length, pick = Random.Range(0, n);
        if (pick == a.lastLine) pick = (pick + 1) % n;
        a.lastLine = pick;
        string text = Loc.Current == Loc.Lang.Ru ? ru ?? LinesRu[pick] : en ?? LinesEn[pick];
        if (a.line != null) a.line.age = a.line.life;   // replace the previous line
        var item = a.Make(text, 30, Color.white, false);
        var shadow = item.rect.gameObject.AddComponent<Outline>();
        shadow.effectColor = new Color(.18f, .08f, .14f, .85f);
        shadow.effectDistance = new Vector2(2, -2);
        item.world = world;
        item.drift = new Vector2(0, 18);
        // Beside the head, clear of the top bar; on an upright phone there is
        // no room at the side, so the line sits above the ears and stays inside.
        bool narrow = Screen.width < Screen.height;
        item.offset = narrow ? Vector2.zero : new Vector2(300, -30);
        if (narrow)
        {
            var text2 = (Text)item.graphic;
            text2.fontSize = Mathf.RoundToInt(Screen.width * .046f);
            text2.alignment = TextAnchor.MiddleCenter;
            item.rect.sizeDelta = new Vector2(Screen.width * .92f, 60);
            item.above = true;
        }
        item.life = 2.6f;
        a.line = item;
        a.items.Add(item);
    }

    static Sprite heartSprite;

    // Drawn, not typed: the menu font has no heart sign.
    static Sprite HeartSprite()
    {
        if (heartSprite) return heartSprite;
        const int n = 64;
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int inside = 0;
                for (int k = 0; k < 16; k++)
                {
                    float u = ((x + (k % 4 + .5f) / 4) / n * 2 - 1) * 1.25f, v = ((y + (k / 4 + .5f) / 4) / n * 2 - 1) * 1.25f + .1f;
                    float a = u * u + v * v - 1;
                    if (a * a * a - u * u * v * v * v <= 0) inside++;
                }
                pixels[y * n + x] = new Color32(255, 255, 255, (byte)(inside * 255 / 16));
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return heartSprite = Sprite.Create(texture, new Rect(0, 0, n, n), Vector2.one * .5f);
    }

    Item Make(string text, float size, Color color, bool heart)
    {
        if (heart)
        {
            var icon = new GameObject("Heart", typeof(RectTransform)).AddComponent<Image>();
            icon.transform.SetParent(canvas.transform, false);
            icon.sprite = HeartSprite();
            icon.color = color;
            icon.raycastTarget = false;
            icon.rectTransform.sizeDelta = Vector2.one * size * .8f;
            return new Item { rect = icon.rectTransform, graphic = icon, heart = true };
        }
        var go = new GameObject("Line", typeof(RectTransform));
        go.transform.SetParent(canvas.transform, false);
        var t = go.AddComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = Mathf.RoundToInt(size);
        t.alignment = TextAnchor.MiddleLeft;
        t.color = color;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = new Vector2(520, 60);
        return new Item { rect = rect, graphic = t };
    }

    void Update()
    {
        var cam = Camera.main;
        float dt = Time.unscaledDeltaTime;
        for (int i = items.Count - 1; i >= 0; i--)
        {
            var it = items[i];
            it.age += dt;
            if (it.age >= it.life || !cam)
            {
                Destroy(it.rect.gameObject);
                if (it == line) line = null;
                items.RemoveAt(i);
                continue;
            }
            float k = Mathf.Clamp01(it.age / it.life);
            it.rect.gameObject.SetActive(it.age >= 0);
            if (it.age < 0) continue;
            Vector3 screen = cam.WorldToScreenPoint(it.world);
            if (screen.z <= 0) { it.rect.gameObject.SetActive(false); continue; }
            float ease = 1 - (1 - k) * (1 - k);
            Vector2 p = (Vector2)screen + it.offset + it.drift * ease + (it.heart ? new Vector2(Mathf.Sin(it.age * 6) * 6, 0) : Vector2.zero);
            if (it.above)
            {
                float unit = Vector3.Distance(cam.WorldToScreenPoint(it.world + cam.transform.up * .1f), screen) * 10;
                p.x = Screen.width * .5f;
                p.y = Mathf.Min(p.y + unit * .42f, Screen.height * .885f);
            }
            it.rect.position = p;
            float pop = it.heart ? Mathf.Min(1, it.age * 6) : 1;
            it.rect.localScale = Vector3.one * pop * (it.heart ? 1 + .15f * Mathf.Sin(it.age * 9) : 1);
            var c = it.graphic.color;
            c.a = k < .7f ? Mathf.Min(1, it.age * 5) : 1 - (k - .7f) / .3f;
            it.graphic.color = c;
        }
    }
}
