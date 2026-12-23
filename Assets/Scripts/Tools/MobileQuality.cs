using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Phones (the WebGL build in a mobile browser). They get their own URP asset
// (quality level "Low", made by WebBuild): small hard shadow map, no frosted
// glass, vertex lamps, 2x MSAA. A browser cannot resolve MSAA inside the
// graphics chip, every sample travels through memory, so 4x is too dear; FXAA
// smears the picture. It starts at full resolution and gives something up only
// where that really makes frames faster. Desktop and the editor are unchanged.
public sealed class MobileQuality : MonoBehaviour
{
    public const string Level = "Low";
#if UNITY_EDITOR
    // Phone layout and touch rules in the editor (not the graphics level).
    static readonly bool forced = UnityEditor.SessionState.GetBool("PhoneMode", false);
    public static bool On => forced;
#else
    public static bool On => Application.isMobilePlatform;
#endif

    // What can be given up, the least visible first.
    enum Relief { Scale85, NoMsaa, NoShadow, Scale70, End }
    const float SlowFrame = 1 / 40f, Window = 1.5f;
    Relief next;
    float before;      // frame time without the relief on trial
    bool trial;
    float time, settle = 3;
    int frames;
    float scaleWas, shadowWas;
    int msaaWas;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Apply()
    {
        if (!Application.isMobilePlatform) return;
        int level = System.Array.IndexOf(QualitySettings.names, Level);
        if (level >= 0) QualitySettings.SetQualityLevel(level, true);
        // The glass panels tint with the blurred scene; without the blur pass it is black.
        Shader.SetGlobalTexture("_ViewerFrostBackdrop", Texture2D.blackTexture);
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
        var go = new GameObject("Mobile quality") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        go.AddComponent<MobileQuality>();
    }

    static UniversalRenderPipelineAsset Urp => GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

    void Start()
    {
        foreach (var camera in Camera.allCameras)
            camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.None;
        foreach (var volume in FindObjectsOfType<Volume>())
            if (volume.profile.TryGet<Bloom>(out var bloom)) bloom.active = false;
        Debug.Log($"MobileQuality on: {QualitySettings.names[QualitySettings.GetQualityLevel()]} {(Urp ? Urp.name : "-")} msaa={(Urp ? Urp.msaaSampleCount : 0)}");
    }

    // Below 40 fps the reliefs are tried one after another, a second and a half
    // each. One that does not make frames at least 8% faster is taken back: then
    // the graphics chip was not waiting for that, and the picture stays sharp.
    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (settle > 0) { settle -= Mathf.Min(dt, .1f); return; }
        if (dt > .25f) return;   // loading, a hidden tab
        time += dt;
        frames++;
        if (time < Window) return;
        float frame = time / frames;
        time = frames = 0;
        if (trial)
        {
            trial = false;
            bool helped = frame < before * .92f;
            Debug.Log($"MobileQuality {next}: {before * 1000:F0} -> {frame * 1000:F0} ms, {(helped ? "kept" : "undone")}");
            if (!helped) { Undo(); settle = 1; }
            next++;
            if (!helped) return;
        }
        if (frame <= SlowFrame) return;
        if (next == Relief.End || !Urp) { enabled = false; return; }
        before = frame;
        trial = true;
        settle = 1;
        scaleWas = Urp.renderScale;
        shadowWas = Urp.shadowDistance;
        msaaWas = Urp.msaaSampleCount;
        switch (next)
        {
            case Relief.Scale85: Urp.renderScale = .85f; break;
            case Relief.NoMsaa: Urp.msaaSampleCount = 1; break;
            case Relief.NoShadow: Urp.shadowDistance = 0; break;
            case Relief.Scale70: Urp.renderScale = .7f; break;
        }
    }

    void Undo()
    {
        Urp.renderScale = scaleWas;
        Urp.shadowDistance = shadowWas;
        Urp.msaaSampleCount = msaaWas;
    }
}
