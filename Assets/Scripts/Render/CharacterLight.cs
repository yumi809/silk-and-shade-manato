using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[ExecuteAlways, RequireComponent(typeof(Light))]
public class CharacterLight : MonoBehaviour
{
    public Light lightComponent;
    public Volume volume;

    [Header("Character Main Light")] public Color characterMainLightColor = new Color(1f, 0.98431f, 0.88235f);
    [Range(0, 1)] public float characterColorTone = 0.16592f;
    [Range(0, 5)] public float characterMainLightBrightness = 1;
    [Range(0, 1)] public float characterMainLightRatio = 0.3f;
    [Range(0, 5)] public float characterPointLightWholeIntensity = 0.15f;

    [Header("Character Ambient Light")] public bool characterAmbientLightOn = true;
    public Color characterAmbientLightColor = new Color(0.69118f, 0.83387f, 1f);
    [Range(0, 5)] public float characterAmbientBrightness = 1;
    [Range(0, 1)] public float characterAmbientLightRatio = 0;


    public Vector4 mhy_AvatarLightDir = new Vector4(0.58722f, 0.57358f, 0.57112f, 1f);
    public Vector4 mhy_CharacterOverrideLightDir = new Vector4(0, 0, 0, 0);
    public Vector4 mhy_CharacterOverrideLightDirInShadow = new Vector4(0, 0, 0, 0);
    public Color mhy_CharacterPointLightColor = new Color(0, 0, 0, 0);


    [Header("Rim Light")] public bool rimLightOn = true;
    [Range(0, 3)] public float rimIntensity = 1f;
    [Range(0, 1)] public float rimThreshold = 0.6f;
    [Range(0, 0.5f)] public float rimSoftness = 0.001f;
    [Range(0, 3)] public float avatarRimWidth = 3f;
    [Range(0, 3)] public float avatarRimWidthScale = 1f;
    public Color avatarFrontRimColor = new Color(1, 1, 1);
    [Range(0, 3)] public float avatarFrontRimIntensity = 1f;
    public Color avatarBackRimColor = new Color(1, 1, 1);
    [Range(0, 3)] public float avatarBackRimIntensity = 1f;


    [Header("Bloom")] [SerializeField, Range(0, 2)]
    private float mhyBloomThreshold = 1f;

    [SerializeField, Range(0.1f, 5)] private float mhyBloomExpossure = 1f;
    [SerializeField, Range(0, 5)] private float mhyBloomIntensity = 1f;

    public float BloomThreshold
    {
        get => mhyBloomThreshold;
        set
        {
            mhyBloomThreshold = value;
            var bloom = Bloom;
            if (!bloom) return;
#if SILK_CUSTOM_URP
            bloom.threshold.value = value;
#else
            bloom.threshold.value = Mathf.LinearToGammaSpace(value);
#endif
        }
    }

    public float BloomExpossure
    {
        get => mhyBloomExpossure;
        set
        {
            mhyBloomExpossure = value;
            ApplyBloomIntensity();
        }
    }

    public float BloomIntensity
    {
        get => mhyBloomIntensity;
        set
        {
            mhyBloomIntensity = value;
            ApplyBloomIntensity();
        }
    }

    void ApplyBloomIntensity()
    {
        var bloom = Bloom;
        if (!bloom) return;
#if SILK_CUSTOM_URP
        bloom.mhyBloomExpossure.value = mhyBloomExpossure;
        bloom.intensity.value = mhyBloomIntensity;
#else
        // Stock URP has no separate prefilter exposure control.
        bloom.intensity.value = mhyBloomIntensity * mhyBloomExpossure;
#endif
    }

    public Bloom Bloom
    {
        get
        {
            if (!volume || !volume.profile) return null;
            volume.profile.TryGet(out Bloom bloom);
            return bloom;
        }
    }

    public Quaternion LightRotation
    {
        get => lightComponent.transform.rotation;
        set => lightComponent.transform.rotation = value;
    }

    private void OnValidate()
    {
        if (enabled && gameObject.activeSelf)
        {
            BloomThreshold = mhyBloomThreshold;
            BloomExpossure = mhyBloomExpossure;
            BloomIntensity = mhyBloomIntensity;
        }

        UpdateCharacterLightParams();
    }

    private void OnEnable()
    {
        lightComponent = GetComponent<Light>();
        UpdateCharacterLightParams();
    }


    public void UpdateCharacterLightParams()
    {
        Shader.SetGlobalFloat(GlobalPropertyID.CharacterColorTone, characterColorTone);
        Shader.SetGlobalFloat(GlobalPropertyID.CharacterMainLightBrightness, characterMainLightBrightness);
        Shader.SetGlobalColor(GlobalPropertyID.CharacterMainLightColor, characterMainLightColor);
        Shader.SetGlobalFloat(GlobalPropertyID.CharacterMainLightRatio, characterMainLightRatio);
        Shader.SetGlobalFloat(GlobalPropertyID.CharacterPointLightWholeIntensity, characterPointLightWholeIntensity);


        Shader.SetGlobalColor(GlobalPropertyID.CharacterAmbientLightColor, characterAmbientLightColor);
        Shader.SetGlobalFloat(GlobalPropertyID.CharacterAmbientBrightness, characterAmbientBrightness);
        Shader.SetGlobalFloat(GlobalPropertyID.CharacterAmbientLightOn, characterAmbientLightOn ? 1 : 0);
        Shader.SetGlobalFloat(GlobalPropertyID.CharacterAmbientLightRatio, characterAmbientLightRatio);

        Shader.SetGlobalVector(GlobalPropertyID.MHY_AvatarLightDir, mhy_AvatarLightDir);
        Shader.SetGlobalVector(GlobalPropertyID.MHY_CharacterOverrideLightDir, mhy_CharacterOverrideLightDir);
        Shader.SetGlobalVector(GlobalPropertyID.MHY_CharacterOverrideLightDirInShadow, mhy_CharacterOverrideLightDirInShadow);
        Shader.SetGlobalColor(GlobalPropertyID.MHY_CharacterPointLightColor, mhy_CharacterPointLightColor);

        SetKeyword(GlobalKeyword.RIM_LIGHT, rimLightOn);
        Shader.SetGlobalFloat(GlobalPropertyID.RimIntensity, rimIntensity);
        Shader.SetGlobalFloat(GlobalPropertyID.RimThreshold, rimThreshold);
        Shader.SetGlobalFloat(GlobalPropertyID.RimSoftness, rimSoftness);
        Shader.SetGlobalFloat(GlobalPropertyID.ES_AvatarRimWidth, avatarRimWidth);
        Shader.SetGlobalColor(GlobalPropertyID.ES_AvatarBackRimColor, avatarBackRimColor);
        Shader.SetGlobalFloat(GlobalPropertyID.ES_AvatarBackRimIntensity, avatarBackRimIntensity);
        Shader.SetGlobalColor(GlobalPropertyID.ES_AvatarFrontRimColor, avatarFrontRimColor);
        Shader.SetGlobalFloat(GlobalPropertyID.ES_AvatarFrontRimIntensity, avatarFrontRimIntensity);
        Shader.SetGlobalFloat(GlobalPropertyID.ES_AvatarRimWidthScale, avatarRimWidthScale);
    }

    public static void SetKeyword(string keyword, bool state)
    {
        if (state)
            Shader.EnableKeyword(keyword);
        else
            Shader.DisableKeyword(keyword);
    }
}


public static class GlobalPropertyID
{
    public static readonly int CharacterColorTone = Shader.PropertyToID("_ES_CharacterColorTone");
    public static readonly int CharacterMainLightBrightness = Shader.PropertyToID("_ES_CharacterMainLightBrightness");
    public static readonly int CharacterMainLightColor = Shader.PropertyToID("_ES_CharacterMainLightColor");
    public static readonly int CharacterMainLightRatio = Shader.PropertyToID("_ES_CharacterMainLightRatio");
    public static readonly int CharacterPointLightWholeIntensity = Shader.PropertyToID("_ES_CharacterPointLightWholeIntensity");

    public static readonly int CharacterAmbientLightColor = Shader.PropertyToID("_ES_CharacterAmbientLightColor");
    public static readonly int CharacterAmbientBrightness = Shader.PropertyToID("_ES_CharacterAmbientBrightness");
    public static readonly int CharacterAmbientLightOn = Shader.PropertyToID("_ES_CharacterAmbientLightOn");
    public static readonly int CharacterAmbientLightRatio = Shader.PropertyToID("_ES_CharacterAmbientLightRatio");

    public static readonly int MHY_AvatarLightDir = Shader.PropertyToID("mhy_AvatarLightDir");
    public static readonly int MHY_CharacterOverrideLightDir = Shader.PropertyToID("mhy_CharacterOverrideLightDir");
    public static readonly int MHY_CharacterOverrideLightDirInShadow = Shader.PropertyToID("mhy_CharacterOverrideLightDirInShadow");
    public static readonly int MHY_CharacterPointLightColor = Shader.PropertyToID("mhy_CharacterPointLightColor");

    public static readonly int RimIntensity = Shader.PropertyToID("_RimIntensity");
    public static readonly int RimThreshold = Shader.PropertyToID("_RimThreshold");
    public static readonly int RimSoftness = Shader.PropertyToID("_RimSoftness");
    public static readonly int ES_AvatarRimWidth = Shader.PropertyToID("_ES_AvatarRimWidth");
    public static readonly int ES_AvatarBackRimColor = Shader.PropertyToID("_ES_AvatarBackRimColor");
    public static readonly int ES_AvatarBackRimIntensity = Shader.PropertyToID("_ES_AvatarBackRimIntensity");
    public static readonly int ES_AvatarFrontRimColor = Shader.PropertyToID("_ES_AvatarFrontRimColor");
    public static readonly int ES_AvatarFrontRimIntensity = Shader.PropertyToID("_ES_AvatarFrontRimIntensity");
    public static readonly int ES_AvatarRimWidthScale = Shader.PropertyToID("_ES_AvatarRimWidthScale");
}

public static class GlobalKeyword
{
    public const string RIM_LIGHT = "_RIM_LIGHT";
}
