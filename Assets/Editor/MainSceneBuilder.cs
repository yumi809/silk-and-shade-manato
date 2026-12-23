using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Rebuilds Assets/Scenes/Main.unity, which the upstream repository does not
// ship. Without the Keqing "keQing2" node CameraController runs in host mode and
// starts on the first id of StarRail/Catalog (Manato). The legacy "Canvas/Panel"
// holds the lighting sliders and toggles that WardrobePanel mirrors and hides.
public static class MainSceneBuilder
{
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string Settings = "Assets/Settings/";

    [MenuItem("Tools/Silk and Shade/Build Main scene (host mode)")]
    public static void Build()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.62f, .56f, .60f);

        // Post: ACES + soft bloom (CharacterLight drives the bloom values).
        var volume = new GameObject("Global Volume").AddComponent<Volume>();
        volume.isGlobal = true;
        // Volume components must be sub-assets of the profile, or they are
        // destroyed on the next domain reload.
        AssetDatabase.DeleteAsset(Settings + "Main_Volume.asset");
        var profile = LoadOrCreate<VolumeProfile>(Settings + "Main_Volume.asset");
        var tone = profile.Add<Tonemapping>(true);
        AssetDatabase.AddObjectToAsset(tone, profile);
        tone.mode.Override(TonemappingMode.ACES);
        var bloom = profile.Add<Bloom>(true);
        AssetDatabase.AddObjectToAsset(bloom, profile);
        bloom.intensity.Override(.18f);
        bloom.threshold.Override(1.15f);
        bloom.scatter.Override(.6f);
        // Gentle grade: a little contrast and saturation, plum vignette.
        var grade = profile.Add<ColorAdjustments>(true);
        AssetDatabase.AddObjectToAsset(grade, profile);
        grade.contrast.Override(12f);
        grade.saturation.Override(6f);
        grade.postExposure.Override(0f);
        // Soft "vanilla" look: lift the blacks to a warm graphite so the black
        // jacket reads as cloth with folds instead of a hole.
        var lgg = profile.Add<LiftGammaGain>(true);
        AssetDatabase.AddObjectToAsset(lgg, profile);
        lgg.lift.Override(new Vector4(1f, 1f, 1f, 0f)); // raised blacks read as haze
        lgg.gamma.Override(new Vector4(1f, 1f, 1f, .02f));
        var vignette = profile.Add<Vignette>(true);
        AssetDatabase.AddObjectToAsset(vignette, profile);
        vignette.intensity.Override(.16f);
        vignette.smoothness.Override(.6f);
        vignette.color.Override(new Color(.05f, .06f, .12f));
        EditorUtility.SetDirty(profile);
        volume.sharedProfile = profile;

        // Current character light plus noon/night presets for the time slider.
        var current = CharacterLightAt("Directional Light", true, volume, new Vector3(38, -40, 0));
        var noon = CharacterLightAt("Light Noon", false, volume, new Vector3(38, -40, 0));
        foreach (var day in new[] { current, noon })
        {
            // Warm studio key, rosy ambient and a warm back rim that ties the
            // character to the plum backdrop.
            // Three-point scheme: warm key, cool lavender fill (the toon
            // shader's ambient, matching the cool cloth shadow ramps) and a
            // warm-white rim that separates him from the dusty-rose backdrop.
            day.characterMainLightColor = new Color(1f, .94f, .86f);
            day.characterMainLightBrightness = 1.0f;
            day.characterAmbientLightColor = new Color(.86f, .87f, 1f);
            day.characterAmbientBrightness = 1.1f;
            day.avatarFrontRimColor = new Color(1f, .92f, .86f);
            day.avatarBackRimColor = new Color(1f, .86f, .78f);
            // Gentle rims: bright white edges along every outline are tiring.
            day.avatarBackRimIntensity = .6f;
            day.avatarFrontRimIntensity = .45f;
            day.rimIntensity = .6f;
        }
        var night = CharacterLightAt("Light Night", false, volume, new Vector3(25, 40, 0));
        night.characterMainLightColor = new Color(.62f, .70f, 1f);
        night.characterMainLightBrightness = .62f;
        night.characterColorTone = .55f;
        night.characterAmbientLightColor = new Color(.40f, .48f, .85f);
        night.characterAmbientBrightness = .7f;
        night.avatarFrontRimColor = new Color(.70f, .78f, 1f);
        night.BloomIntensity = .6f;

        // Stage: the actor node CameraController turns, plus a soft floor disc.
        var stage = new GameObject("ActorStage").transform;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        floor.name = "Floor";
        Object.DestroyImmediate(floor.GetComponent<Collider>());
        floor.transform.SetParent(stage, false);
        floor.transform.localScale = new Vector3(9f, .01f, 9f);
        floor.transform.localPosition = new Vector3(0, -.01f, 0);
        var floorMat = LoadOrCreate<Material>(Settings + "Main_Floor.mat", () => new Material(Shader.Find("SilkAndShade/StageFloor")));
        floorMat.shader = Shader.Find("SilkAndShade/StageFloor");
        var skyMat = LoadOrCreate<Material>(Settings + "Main_Sky.mat", () => new Material(Shader.Find("SilkAndShade/StageSky")));
        skyMat.shader = Shader.Find("SilkAndShade/StageSky");
        // Light, warm studio backdrop (a dark one reads as gloomy).
        // Clean cool periwinkle gradient with no bright horizon band (a band
        // behind the legs reads as fog). Blue is opposite his red hair, and
        // the mid value keeps the black jacket clearly darker than the wall.
        skyMat.SetColor("_Zenith", new Color(.22f, .26f, .40f));
        skyMat.SetColor("_Middle", new Color(.40f, .46f, .62f));
        skyMat.SetColor("_Horizon", new Color(.44f, .50f, .66f));
        skyMat.SetColor("_Ground", new Color(.26f, .30f, .43f));
        skyMat.SetColor("_GlowColor", new Color(.06f, .06f, .08f));
        floorMat.SetColor("_Center", new Color(.44f, .50f, .66f));
        floorMat.SetColor("_Edge", new Color(.26f, .30f, .43f));
        floorMat.SetColor("_ShadowTint", new Color(.18f, .21f, .32f));
        EditorUtility.SetDirty(skyMat);
        EditorUtility.SetDirty(floorMat);
        RenderSettings.skybox = skyMat;
        floor.GetComponent<Renderer>().sharedMaterial = floorMat;

        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.backgroundColor = new Color(.075f, .075f, .085f);
        cam.fieldOfView = 30f;
        cam.nearClipPlane = .05f;
        cam.farClipPlane = 1000f; // the depth rim threshold is tuned for a 1000 m far plane
        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camGo.AddComponent<AudioListener>();
        camGo.transform.position = new Vector3(0, 1.05f, -5.0f);
        camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0, .95f, 0) - camGo.transform.position);
        var controller = camGo.AddComponent<CameraController>();
        controller.rotateObject = stage;

        BuildLegacyPanel(current, noon, night, volume);

        var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        events.GetComponent<EventSystem>().sendNavigationEvents = false;

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("MAIN_SCENE built " + ScenePath + " (host mode, catalog start)");
    }

    static CharacterLight CharacterLightAt(string name, bool active, Volume volume, Vector3 euler)
    {
        var go = new GameObject(name);
        go.transform.rotation = Quaternion.Euler(euler);
        var light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, .97f, .92f);
        light.intensity = 1.1f;
        light.shadows = active ? LightShadows.Soft : LightShadows.None;
        light.enabled = active;
        var character = go.AddComponent<CharacterLight>();
        character.lightComponent = light;
        character.volume = volume;
        go.SetActive(active);
        return character;
    }

    // Canvas/Panel with the controls WardrobePanel.BuildLighting copies:
    // sliders under LightTime/LightDir, toggles whose parents are Bloom,
    // Outline, Rim and LockDir. UIEvents applies them.
    static void BuildLegacyPanel(CharacterLight current, CharacterLight noon, CharacterLight night, Volume volume)
    {
        var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 0;
        var panel = new GameObject("Panel", typeof(RectTransform)).GetComponent<RectTransform>();
        panel.SetParent(canvasGo.transform, false);
        var ui = panel.gameObject.AddComponent<UIEvents>();
        ui.characterLightCurrent = current;
        ui.characterLightNoon = noon;
        ui.characterLightNight = night;
        ui.directionalLight = current.lightComponent;
        ui.volume = volume;
        var so = new SerializedObject(ui);
        var outline = so.FindProperty("outlineRenderer");
        if (outline != null)
        {
            outline.objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(Settings + "SilkAndShade_URP_Renderer.asset");
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        var resources = new DefaultControls.Resources();

        Slider SliderRow(string name, float min, float max, float value, UnityEngine.Events.UnityAction<float> action)
        {
            var row = new GameObject(name, typeof(RectTransform)).transform;
            row.SetParent(panel, false);
            var slider = DefaultControls.CreateSlider(resources).GetComponent<Slider>();
            slider.transform.SetParent(row, false);
            slider.minValue = min; slider.maxValue = max; slider.value = value;
            UnityEventTools.AddPersistentListener(slider.onValueChanged, action);
            return slider;
        }
        void ToggleRow(string name, bool on, UnityEngine.Events.UnityAction<bool> action)
        {
            var row = new GameObject(name, typeof(RectTransform)).transform;
            row.SetParent(panel, false);
            var toggle = DefaultControls.CreateToggle(resources).GetComponent<Toggle>();
            toggle.transform.SetParent(row, false);
            toggle.isOn = on;
            UnityEventTools.AddPersistentListener(toggle.onValueChanged, action);
        }
        SliderRow("LightTime", 0, 1, 0, ui.LerpCharacterLight);
        SliderRow("LightDir", 0, 360, 320, ui.RotationLight);
        ToggleRow("Bloom", true, ui.OnBloomSwitch);
        ToggleRow("Outline", true, ui.OnOutlineSwitch);
        ToggleRow("Rim", true, ui.OnRimSwitch);
        ToggleRow("LockDir", false, ui.OnLockLightDir);
    }

    static T LoadOrCreate<T>(string path, System.Func<T> make = null) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset) return asset;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        asset = make != null ? make() : (T)(Object)ScriptableObject.CreateInstance(typeof(T));
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }
}
