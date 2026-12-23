using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Builds Assets/Scenes/ActorPreview.unity: one baked StarRail/Adapted actor on
// a stage, a toon character light and an orbit camera. The upstream Main scene
// needs the Keqing default actor, which this fork does not ship.
public static class ActorPreviewScene
{
    const string ScenePath = "Assets/Scenes/ActorPreview.unity";
    const string Shot = "work/screens/actor_preview.png";
    public static string Id = "Manato";

    [MenuItem("Tools/Silk and Shade/Build actor preview scene (Manato)")]
    public static void Build()
    {
        var prefab = Resources.Load<GameObject>("StarRail/Adapted/" + Id);
        if (!prefab) throw new FileNotFoundException("Bake the actor first: StarRail/Adapted/" + Id);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var volumeGo = new GameObject("Global Volume");
        var volume = volumeGo.AddComponent<Volume>();
        volume.isGlobal = true;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);
        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(.25f);
        bloom.threshold.Override(1.1f);
        Directory.CreateDirectory("Assets/Settings");
        AssetDatabase.DeleteAsset("Assets/Settings/ActorPreview_Volume.asset");
        AssetDatabase.CreateAsset(profile, "Assets/Settings/ActorPreview_Volume.asset");
        foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
        volume.sharedProfile = profile;

        var lightGo = new GameObject("Directional Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, .97f, .92f);
        light.intensity = 1.1f;
        light.shadows = LightShadows.Soft;
        lightGo.transform.rotation = Quaternion.Euler(40f, -35f, 0);
        var characterLight = lightGo.AddComponent<CharacterLight>();
        characterLight.lightComponent = light;
        characterLight.volume = volume;

        var stage = new GameObject("ActorStage").transform;
        var actorGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab, stage);
        actorGo.name = Id;
        actorGo.SetActive(true);
        var actor = actorGo.GetComponent<StarRailWardrobeActor>();

        var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(2.6f, .01f, 2.6f);
        floor.transform.position = new Vector3(0, -.01f, 0);
        var floorMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.16f, .13f, .22f) };
        AssetDatabase.DeleteAsset("Assets/Settings/ActorPreview_Floor.mat");
        AssetDatabase.CreateAsset(floorMat, "Assets/Settings/ActorPreview_Floor.mat");
        floor.GetComponent<Renderer>().sharedMaterial = floorMat;

        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(.20f, .16f, .27f);
        cam.fieldOfView = 35f;
        cam.nearClipPlane = .05f;
        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        var orbit = camGo.AddComponent<ActorPreviewOrbit>();
        orbit.stage = stage;
        orbit.actor = actor;
        float height = 1f;
        foreach (var r in actorGo.GetComponentsInChildren<Renderer>()) height = Mathf.Max(height, r.bounds.max.y);
        orbit.height = height;
        orbit.Apply();

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("ACTOR_PREVIEW scene=" + ScenePath + " actor=" + Id + " height=" + height + " hasWardrobe=" + (actor != null));
        CaptureAngles();
    }

    // Front, three-quarter, side and back shots for checking a bake.
    public static void CaptureAngles()
    {
        var orbit = Camera.main.GetComponent<ActorPreviewOrbit>();
        foreach (var yaw in new[] { 0f, 40f, 90f, 180f })
        {
            orbit.yaw = yaw; orbit.Apply();
            Capture("work/screens/" + Id + "_" + (int)yaw + ".png");
        }
        orbit.yaw = 0; orbit.zoom = .22f; orbit.focusY = .9f; orbit.pitch = 0; orbit.Apply();
        Capture("work/screens/" + Id + "_face.png");
        orbit.zoom = 1; orbit.focusY = .62f; orbit.pitch = 4; orbit.Apply();
    }

    // Round roster portrait: face close-up on a transparent background.
    [MenuItem("Tools/Silk and Shade/Capture roster portrait (Manato)")]
    public static void CapturePortrait()
    {
        if (!Camera.main || !Camera.main.GetComponent<ActorPreviewOrbit>()) Build();
        var cam = Camera.main;
        var orbit = cam.GetComponent<ActorPreviewOrbit>();
        var floor = GameObject.Find("Floor");
        if (floor) floor.SetActive(false);
        orbit.yaw = 12; orbit.zoom = .16f; orbit.focusY = .905f; orbit.pitch = 2; orbit.Apply();
        var background = cam.backgroundColor;
        cam.backgroundColor = new Color(0, 0, 0, 0);
        var rt = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
        tex.Apply();
        cam.targetTexture = null; RenderTexture.active = null;
        cam.backgroundColor = background;
        if (floor) floor.SetActive(true);
        orbit.yaw = 0; orbit.zoom = 1; orbit.focusY = .62f; orbit.pitch = 4; orbit.Apply();
        string path = "Assets/AssetsRaw/StarRail/Resources/StarRail/Portraits/" + Id + ".png";
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.SaveAndReimport();
        Debug.Log("ACTOR_PORTRAIT " + path);
    }

    public static void ShotAll() { foreach (var id in ManatoBake.Order) { if (!Resources.Load<GameObject>("StarRail/Adapted/" + id)) continue; Id = id; Build(); } Id = "Manato"; }

    // A portrait for every baked character that has none yet.
    [MenuItem("Tools/Silk and Shade/Capture missing portraits")]
    public static void CaptureMissing()
    {
        foreach (var id in ManatoBake.Order)
        {
            if (!Resources.Load<GameObject>("StarRail/Adapted/" + id)) continue;
            if (File.Exists("Assets/AssetsRaw/StarRail/Resources/StarRail/Portraits/" + id + ".png")) continue;
            Id = id;
            Build();
            CapturePortrait();
        }
        Id = "Manato";
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
    }

    // Diagnostic: the same shot with the depth rim light off.
    public static void CaptureNoRim()
    {
        var light = Object.FindObjectOfType<CharacterLight>();
        light.rimLightOn = false; light.UpdateCharacterLightParams();
        Capture("work/screens/actor_preview_norim.png");
        light.rimLightOn = true; light.UpdateCharacterLightParams();
    }

    // Renders the preview camera to work/screens (outside Assets).
    public static void Capture() => Capture(Shot);
    public static void Capture(string shot)
    {
        var cam = Camera.main;
        var orbit = cam.GetComponent<ActorPreviewOrbit>();
        if (orbit && orbit.actor) orbit.actor.BindSharedStage();
        var rt = new RenderTexture(900, 1200, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        cam.targetTexture = null;
        RenderTexture.active = null;
        Directory.CreateDirectory(Path.GetDirectoryName(shot));
        File.WriteAllBytes(shot, tex.EncodeToPNG());
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Debug.Log("ACTOR_PREVIEW shot=" + Path.GetFullPath(shot));
    }
}
