#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

// Scripted feature tour recorded frame by frame (editor only).
// Add it to the main camera in Play mode; frames go to
// work/screens/reel/ and are joined into an MP4 with ffmpeg afterwards.
public sealed class DemoReel : MonoBehaviour
{
    public int fps = 30;
    public string folder = "work/reel";

    Camera cam;
    CameraController controller;
    Transform actor;
    ChestTouch chest;
    RectTransform cursor;
    RawImage cursorImage;
    Texture2D hoverTex, pinchTex;
    int frame;
    bool recording;

    IEnumerator Start()
    {
        cam = GetComponent<Camera>();
        controller = GetComponent<CameraController>();
        // Wait until the actor is on stage.
        float wait = 0;
        while ((chest = FindObjectOfType<ChestTouch>()) == null && wait < 10) { wait += Time.unscaledDeltaTime; yield return null; }
        if (!chest) { Debug.LogError("DEMO no actor"); yield break; }
        actor = chest.transform;
        Loc.Set(Loc.Lang.Ru); // the README is in Russian
        BuildCursor();

        var stage = StageBackdrop.Ensure();
        stage.SetScene(StageBackdrop.Scene.Studio);
        actor.GetComponent<ActorPoses>()?.SetPose(1);
        controller.ResetView();
        for (int i = 0; i < 20; i++) yield return null;

        string dir = Path.GetFullPath(folder);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        Time.captureFramerate = fps;
        recording = true;
        Debug.Log($"DEMO start {Screen.width}x{Screen.height}");

        Vector3 homePos = cam.transform.position;
        Quaternion homeRot = cam.transform.rotation;
        Quaternion actorHome = actor.localRotation;
        Vector2 center = new Vector2(Screen.width * .5f, Screen.height * .5f);

        var life = actor.GetComponent<ActorLife>();
        var springs = actor.GetComponent<SpringBones>();
        Transform head = Bone("Bip001 Head"), chestBone = Bone("Bip001 Spine2");

        // 1. Hello.
        life.Play(ActorLife.Game.Wave);
        yield return Hold(2.3f);

        // 2. A quick spin: coat and tail swing out.
        Vector2 from = center + new Vector2(Screen.width * .12f, 0), to = from - new Vector2(Screen.width * .2f, 0);
        yield return Move(Cursor, from, .4f);
        SetPinch(true);
        yield return Over(1.9f, t =>
        {
            float e = Smooth(t);
            actor.localRotation = actorHome * Quaternion.Euler(0, 360 * e, 0);
            SetCursor(Vector2.Lerp(from, to, Mathf.PingPong(e * 2, 1)));
        });
        actor.localRotation = actorHome;
        SetPinch(false);

        // 3. In close for a head pat.
        Vector3 focus = chestBone.position + Vector3.up * .2f;
        Vector3 closePos = focus - homeRot * Vector3.forward * 1.9f;
        Quaternion closeRot = Quaternion.LookRotation(focus - closePos);
        yield return Over(.7f, t =>
        {
            float e = Smooth(t);
            cam.transform.SetPositionAndRotation(Vector3.Lerp(homePos, closePos, e), Quaternion.Slerp(homeRot, closeRot, e));
        });
        yield return Touch(head.position + Vector3.up * .17f, 1.8f, 0, "head pat", .35f, true);
        yield return Hold(.4f);
        yield return Over(.6f, t =>
        {
            float e = Smooth(t);
            cam.transform.SetPositionAndRotation(Vector3.Lerp(closePos, homePos, e), Quaternion.Slerp(closeRot, homeRot, e));
        });

        // 4. Turn him round and play with the tail.
        yield return Over(.6f, t => actor.localRotation = actorHome * Quaternion.Euler(0, 165 * Smooth(t), 0));
        for (int i = 0; i < 6; i++) yield return null;
        yield return Grab(springs, Bone("+LetB C A04"), 2f, "tail stroke",
            t => new Vector2(Mathf.Sin(t * Mathf.PI * 4) * .06f, .02f + Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2)) * .07f));
        yield return Over(.6f, t => actor.localRotation = actorHome * Quaternion.Euler(0, Mathf.Lerp(165, 360, Smooth(t)), 0));
        actor.localRotation = actorHome;

        // 5. Other backdrop colours, then sitting and smiling.
        yield return Click("环境");
        foreach (int paint in new[] { 2, 4, 1 })
        {
            yield return Click("Paint " + paint);
            yield return Hold(.35f);
        }
        yield return Click("姿势");
        yield return Click("坐床");
        yield return Hold(1.4f);
        yield return Click("微笑");
        yield return Click("姿势");
        Vector3 smile = head.position - Vector3.up * .12f;
        Vector3 smilePos = smile - homeRot * Vector3.forward * 1.5f;
        Quaternion smileRot = Quaternion.LookRotation(smile - smilePos);
        yield return Over(1f, t =>
        {
            float e = Smooth(t);
            cam.transform.SetPositionAndRotation(Vector3.Lerp(homePos, smilePos, e), Quaternion.Slerp(homeRot, smileRot, e));
        });
        yield return Hold(1.6f);

        recording = false;
        Time.captureFramerate = 0;
        Loc.Set(Loc.Lang.En); // English stays the game default
        Debug.Log($"DEMO done frames={frame} dir={dir}");
        cursor.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (!recording) return;
        ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetFullPath(folder), $"f_{frame++:00000}.png"));
    }

    // ---------- helpers ----------

    // Move the glove to a point on the body, press (chest/body touch, or a
    // head pat/cheek poke above the neck), knead for a while, release.
    IEnumerator Touch(Vector3 world, float seconds, float knead, string label, float travel = .45f, bool pat = false)
    {
        Vector2 at = cam.WorldToScreenPoint(world);
        yield return Move(Cursor, at, travel);
        var life = actor.GetComponent<ActorLife>();
        SetPinch(true);
        bool touched = !pat && chest.TryBegin(cam, at);
        bool patted = !touched && life && life.TryPat(cam, at);
        Debug.Log($"DEMO touch {label} body={touched} head={patted} zone={chest.Zone}");
        Vector2 last = at;
        yield return Over(seconds, t =>
        {
            float a = t * Mathf.PI * 4;
            Vector2 p = at;
            if (knead > 0) p += new Vector2(Mathf.Sin(a), Mathf.Sin(a * .5f) * .6f) * Screen.height * knead * Mathf.Sin(t * Mathf.PI);
            if (patted) p += new Vector2(Mathf.Sin(t * Mathf.PI * 6) * Screen.width * .02f, 0);
            SetCursor(p);
            if (touched) chest.Drag(cam, p, true);
            if (patted) life.Pat(p - last);
            last = p;
        });
        if (touched) chest.Drag(cam, Cursor, false);
        if (patted) life.EndPat();
        SetPinch(false);
    }

    // Pick a coat or tail link like a mouse press, then drag by a path
    // given in screen heights over time; release at the end.
    IEnumerator Grab(SpringBones springs, Transform link, float seconds, string label, System.Func<float, Vector2> path)
    {
        if (!springs || link == actor) { Debug.LogWarning("DEMO no " + label); yield break; }
        Vector2 at = cam.WorldToScreenPoint(link.position);
        yield return Move(Cursor, at, .35f);
        SetPinch(true);
        bool ok = springs.TryGrab(cam, at);
        Debug.Log($"DEMO grab {label} ok={ok}");
        yield return Over(seconds, t =>
        {
            Vector2 p = at + path(t) * Screen.height;
            SetCursor(p);
            if (ok) springs.DragGrab(cam, p, true);
        });
        if (ok) springs.DragGrab(cam, Cursor, false);
        SetPinch(false);
    }

    static float Smooth(float t) => t * t * (3 - 2 * t);

    IEnumerator Over(float seconds, System.Action<float> step)
    {
        float start = Time.time;
        while (true)
        {
            float t = Mathf.Clamp01((Time.time - start) / seconds);
            step(t);
            if (t >= 1) yield break;
            yield return null;
        }
    }

    IEnumerator Hold(float seconds) => Over(seconds, _ => { });

    IEnumerator Move(Vector2 from, Vector2 to, float seconds) =>
        Over(seconds, t => SetCursor(Vector2.Lerp(from, to, Smooth(t))));

    IEnumerator Click(string name)
    {
        Button button = null;
        foreach (var b in FindObjectsOfType<Button>())
            if (b.name == name && b.isActiveAndEnabled) { button = b; break; }
        if (!button) { Debug.LogWarning("DEMO no button " + name); yield break; }
        var rect = (RectTransform)button.transform;
        Vector2 at = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        yield return Move(Cursor, at, .45f);
        SetPinch(true);
        yield return Hold(.08f);
        button.onClick.Invoke();
        SetPinch(false);
        yield return Hold(.12f);
    }

    IEnumerator Drag(Slider slider, float from, float to, float seconds)
    {
        var rect = (RectTransform)slider.transform;
        Vector2 Knob(float v)
        {
            float k = Mathf.InverseLerp(slider.minValue, slider.maxValue, v);
            Vector3 local = new Vector3(Mathf.Lerp(rect.rect.xMin + 11, rect.rect.xMax - 11, k), rect.rect.center.y, 0);
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(local));
        }
        yield return Move(Cursor, Knob(slider.value), .35f);
        SetPinch(true);
        yield return Over(seconds, t =>
        {
            float v = Mathf.Lerp(from, to, Smooth(t));
            slider.value = v;
            SetCursor(Knob(v));
        });
        SetPinch(false);
    }

    Slider SliderNamed(string name)
    {
        foreach (var s in FindObjectsOfType<Slider>())
            if (s.name == name && s.isActiveAndEnabled) return s;
        return null;
    }

    Transform Bone(string name)
    {
        foreach (var t in actor.GetComponentsInChildren<Transform>())
            if (t.name == name) return t;
        return actor;
    }

    Vector2 Cursor => cursor.anchoredPosition;
    void SetCursor(Vector2 pixel) => cursor.anchoredPosition = pixel;
    void SetPinch(bool on)
    {
        cursorImage.texture = on ? pinchTex : hoverTex;
        cursor.localScale = Vector3.one * (on ? .88f : 1f);
    }

    // A soft touch marker: a ring that fills in while pressed.
    static Texture2D Ring(float fill)
    {
        const int n = 96;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float r = new Vector2(x - n * .5f + .5f, y - n * .5f + .5f).magnitude / (n * .5f);
                float edge = Mathf.Clamp01((.96f - r) * 24), ring = Mathf.Clamp01((r - .8f) * 24);
                tex.SetPixel(x, y, new Color(1, 1, 1, edge * Mathf.Max(ring, fill)));
            }
        tex.Apply();
        return tex;
    }

    void BuildCursor()
    {
        hoverTex = Ring(.12f);
        pinchTex = Ring(.45f);
        var canvasGo = new GameObject("Demo cursor", typeof(Canvas));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        var go = new GameObject("Cursor", typeof(RectTransform), typeof(RawImage));
        cursor = (RectTransform)go.transform;
        cursor.SetParent(canvasGo.transform, false);
        cursor.anchorMin = cursor.anchorMax = Vector2.zero;
        float size = Screen.height * .05f;
        cursor.sizeDelta = new Vector2(size, size);
        cursor.pivot = new Vector2(.5f, .5f);
        cursorImage = go.GetComponent<RawImage>();
        cursorImage.raycastTarget = false;
        cursorImage.color = new Color(1, .93f, 1, .95f);
        SetPinch(false);
        SetCursor(new Vector2(Screen.width * .8f, Screen.height * .25f));
    }
}
#endif
