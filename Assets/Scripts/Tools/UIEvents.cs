using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Experimental.Rendering.Universal;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public class UIEvents : MonoBehaviour
{
    public CharacterLight characterLightCurrent;
    public CharacterLight characterLightNoon;
    public CharacterLight characterLightNight;

    public Light directionalLight;
    [SerializeField] ScriptableRendererData outlineRenderer;
    public TMP_Text lightAngleText;
    public TMP_Text lightTimeText;


    public AudioSource music;

    public Volume volume;

    private bool m_LockLightDir = false;

    // The key light is set relative to the camera, so whichever side of the
    // character the camera orbits to stays lit (no back-lit silhouettes),
    // while the floor shadow still falls away from the light.
    // Read by CameraController, which runs even when this panel object is inactive.
    public static float KeyLightAngle = 320f;
    public static bool KeyLightLocked;
    private float m_LightAngle = 320f;

    private void OnEnable()
    {
        LerpCharacterLight(0);
    }

    //根据时间插值角色灯光 白天 => 夜晚
    public void LerpCharacterLight(float value)
    {
        if (characterLightCurrent && characterLightNoon && characterLightNight)
        {
            value = Mathf.Clamp01(value);
            if (!m_LockLightDir)
            {
                characterLightCurrent.LightRotation = Quaternion.Lerp(characterLightNoon.LightRotation, characterLightNight.LightRotation, value);
            }

            characterLightCurrent.characterMainLightColor = Color.Lerp(characterLightNoon.characterMainLightColor, characterLightNight.characterMainLightColor, value);
            characterLightCurrent.characterColorTone = Mathf.Lerp(characterLightNoon.characterColorTone, characterLightNight.characterColorTone, value);
            characterLightCurrent.characterMainLightBrightness = Mathf.Lerp(characterLightNoon.characterMainLightBrightness, characterLightNight.characterMainLightBrightness, value);
            characterLightCurrent.characterMainLightRatio = Mathf.Lerp(characterLightNoon.characterMainLightRatio, characterLightNight.characterMainLightRatio, value);
            characterLightCurrent.characterPointLightWholeIntensity = Mathf.Lerp(characterLightNoon.characterPointLightWholeIntensity, characterLightNight.characterPointLightWholeIntensity, value);

            characterLightCurrent.characterAmbientLightColor = Color.Lerp(characterLightNoon.characterAmbientLightColor, characterLightNight.characterAmbientLightColor, value);
            characterLightCurrent.characterAmbientBrightness = Mathf.Lerp(characterLightNoon.characterAmbientBrightness, characterLightNight.characterAmbientBrightness, value);
            characterLightCurrent.characterAmbientLightRatio = Mathf.Lerp(characterLightNoon.characterAmbientLightRatio, characterLightNight.characterAmbientLightRatio, value);

            characterLightCurrent.mhy_AvatarLightDir = Vector4.Lerp(characterLightNoon.mhy_AvatarLightDir, characterLightNight.mhy_AvatarLightDir, value);
            characterLightCurrent.mhy_CharacterOverrideLightDir = Vector4.Lerp(characterLightNoon.mhy_CharacterOverrideLightDir, characterLightNight.mhy_CharacterOverrideLightDir, value);
            characterLightCurrent.mhy_CharacterOverrideLightDirInShadow =
                Vector4.Lerp(characterLightNoon.mhy_CharacterOverrideLightDirInShadow, characterLightNight.mhy_CharacterOverrideLightDirInShadow, value);
            characterLightCurrent.mhy_CharacterPointLightColor = Color.Lerp(characterLightNoon.mhy_CharacterPointLightColor, characterLightNight.mhy_CharacterPointLightColor, value);

            //Rim
            characterLightCurrent.rimIntensity = Mathf.Lerp(characterLightNoon.rimIntensity, characterLightNight.rimIntensity, value);
            characterLightCurrent.rimThreshold = Mathf.Lerp(characterLightNoon.rimThreshold, characterLightNight.rimThreshold, value);
            characterLightCurrent.rimSoftness = Mathf.Lerp(characterLightNoon.rimSoftness, characterLightNight.rimSoftness, value);
            characterLightCurrent.avatarRimWidth = Mathf.Lerp(characterLightNoon.avatarRimWidth, characterLightNight.avatarRimWidth, value);
            characterLightCurrent.avatarRimWidthScale = Mathf.Lerp(characterLightNoon.avatarRimWidthScale, characterLightNight.avatarRimWidthScale, value);
            characterLightCurrent.avatarFrontRimColor = Color.Lerp(characterLightNoon.avatarFrontRimColor, characterLightNight.avatarFrontRimColor, value);
            characterLightCurrent.avatarFrontRimIntensity = Mathf.Lerp(characterLightNoon.avatarFrontRimIntensity, characterLightNight.avatarFrontRimIntensity, value);
            characterLightCurrent.avatarBackRimColor = Color.Lerp(characterLightNoon.avatarBackRimColor, characterLightNight.avatarBackRimColor, value);
            characterLightCurrent.avatarBackRimIntensity = Mathf.Lerp(characterLightNoon.avatarBackRimIntensity, characterLightNight.avatarBackRimIntensity, value);

            characterLightCurrent.UpdateCharacterLightParams();

            UpdateLightTime(value);


            //Bloom
            characterLightCurrent.BloomThreshold = Mathf.Lerp(characterLightNoon.BloomThreshold, characterLightNight.BloomThreshold, value);
            characterLightCurrent.BloomIntensity = Mathf.Lerp(characterLightNoon.BloomIntensity, characterLightNight.BloomIntensity, value);
            // Debug.Log(characterLightCurrent.BloomIntensity);
            characterLightCurrent.BloomExpossure = Mathf.Lerp(characterLightNoon.BloomExpossure, characterLightNight.BloomExpossure, value);
        }
    }


    public void UpdateLightTime(float value)
    {
        if (characterLightCurrent != null)
        {
            // 把value从[0,1] 映射到时间中午12点到凌晨12点
            int totalMinutes = Mathf.RoundToInt(value * 720); // 720 minutes in 12 hours
            int hours = totalMinutes / 60 + 12; // Start from 12 PM
            int minutes = totalMinutes % 60;
            if (hours >= 24) hours -= 24; // Adjust for 24-hour format
            string timeString = string.Format("{0:D2}:{1:D2}", hours, minutes);
            if (lightTimeText) lightTimeText.text = timeString;
        }
    }


    /// <summary>
    /// 绕Y轴旋转灯光
    /// </summary>
    /// <param name="value"></param> <summary>
    public void RotationLight(float value)
    {
        if (directionalLight != null)
        {
            // var radian = Mathf.Deg2Rad * value;
            value = Mathf.Floor(value);
            m_LightAngle = value;
            KeyLightAngle = value;
            if (lightAngleText) lightAngleText.text = value.ToString();
        }
    }


    public void OnBloomSwitch(bool value)
    {
        Debug.Log($"bloom switch {value}");
        if (characterLightCurrent && characterLightCurrent.Bloom) characterLightCurrent.Bloom.active = value;
    }


    public void OnRimSwitch(bool value)
    {
        if (!characterLightCurrent) return;
        characterLightCurrent.rimLightOn = value;
        characterLightCurrent.UpdateCharacterLightParams();
    }

    public void OnOutlineSwitch(bool value)
    {
        var data = outlineRenderer;
#if SILK_CUSTOM_URP
        if (!data && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline &&
            pipeline.rendererDataList != null && pipeline.rendererDataList.Length > 0)
            data = pipeline.rendererDataList[0];
#endif
        if (!data) return;
        foreach (var feature in data.rendererFeatures)
            if (feature && feature.name == "Outline") feature.SetActive(value);
    }

    public void OnLockLightDir(bool value)
    {
        m_LockLightDir = value;
        KeyLightLocked = value;
    }

    public void OnMusicSwitch(bool value)
    {
        if (music)
            music.mute = !value;
    }
}
