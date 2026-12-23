using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[InitializeOnLoad]
public static class StarRailViewerSmoke
{
    const string Key = "StarRailViewerSmoke";
    static int stage, frame;
    static double deadline;
    static string runtimeError;
    static RenderPipelineAsset originalGraphics, originalQuality;
    static Volume originalVolume;
    static Canvas originalWardrobe;
    static Camera originalCamera;
    static Vector3 originalCameraPosition;
    static Quaternion originalCameraRotation, originalActorRotation;
    static GameObject originalStage;
    static Color originalBackground;
    static StarRailViewerSmoke()
    {
        if (SessionState.GetBool(Key, false))
        {
            deadline = EditorApplication.timeSinceStartup + 60;
            Application.logMessageReceived += ObserveLog;
            EditorApplication.update += Tick;
        }
    }

    public static void Run()
    {
        SessionState.SetBool(Key + ".previousOptions", EditorSettings.enterPlayModeOptionsEnabled);
        EditorSettings.enterPlayModeOptionsEnabled = false;
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        SessionState.SetBool(Key, true);
        deadline = EditorApplication.timeSinceStartup + 90;
        Application.logMessageReceived -= ObserveLog;
        Application.logMessageReceived += ObserveLog;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static void ObserveLog(string message, string stack, LogType type)
    {
        if (EditorApplication.isPlaying && (type == LogType.Error || type == LogType.Exception || type == LogType.Assert))
            runtimeError = message + "\n" + stack;
    }

    static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException("Viewer smoke stage " + stage);
            if (!EditorApplication.isPlaying || Time.frameCount < 3) return;
            if (runtimeError != null) throw new InvalidOperationException(runtimeError);
            var controller = UnityEngine.Object.FindObjectOfType<CameraController>();
            Require(controller, "Main camera controller missing");
            var old = controller.rotateObject.Find("keQing2");
            Require(old, "Default character missing");
            if (stage == 0)
            {
                Require(old.gameObject.activeInHierarchy, "Keqing default must remain active");
                var roster = GameObject.Find("CharacterRoster");
                Require(roster && roster.GetComponentsInChildren<Button>().Length >= 3, "Character selection UI missing");
                originalGraphics = GraphicsSettings.renderPipelineAsset;
                originalQuality = QualitySettings.renderPipeline;
                originalCamera = controller.GetComponent<Camera>();
                originalCameraPosition = originalCamera.transform.position;
                originalCameraRotation = originalCamera.transform.rotation;
                originalActorRotation = old.localRotation;
                originalBackground = originalCamera.backgroundColor;
                originalVolume = GameObject.Find("Global Volume").GetComponent<Volume>();
                originalStage = controller.rotateObject.gameObject;
                originalWardrobe = GameObject.Find("WardrobeCanvas").GetComponent<Canvas>();
                Require(originalWardrobe && roster.transform.IsChildOf(originalWardrobe.transform), "Roster should share wardrobe canvas");
                foreach (var id in new[]{"Keqing","HuangQuan","JinLiu"})
                {
                    var portrait = roster.transform.Find(id + "/Portrait");
                    Require(portrait && portrait.GetComponent<Image>() && portrait.GetComponent<Image>().sprite, "Missing round portrait: " + id);
                }
                var font = Resources.Load<Font>("Stockings/KeqingUI");
                Require(font && "刻晴黄泉镜流原始服装加载角色光照环境暂停待机".All(c => font.HasCharacter(c)), "UI font incomplete");
                roster.transform.Find("HuangQuan").GetComponent<Button>().onClick.Invoke();
                stage = 1;
                return;
            }
            var actor = UnityEngine.Object.FindObjectOfType<StarRailWardrobeActor>();
            if (stage == 1 || stage == 2)
            {
                string id = stage == 1 ? "HuangQuan" : "JinLiu";
                if (!actor || actor.characterId != id) return;
                Require(!old.gameObject.activeInHierarchy, "Default actor must not remain visible");
                Require(UnityEngine.Object.FindObjectsOfType<StarRailWardrobeActor>().Length == 1, "More than one active alternate");
                var camera = controller.GetComponent<Camera>();
                AssertShared(controller);
                var reflection = UnityEngine.Object.FindObjectOfType<PlanerReflection>();
                Require(reflection && actor.GetComponentsInChildren<Renderer>(true).All(r =>
                    (reflection.settings.reflectLayers.value & (1 << r.gameObject.layer)) != 0),
                    "Character not included in shared planar reflection");
                Debug.Log("SHARED_REFLECTION_LAYER PASS " + id);
                Require(Vector3.Distance(actor.transform.position, old.position) < .001f &&
                    Quaternion.Angle(actor.transform.localRotation, originalActorRotation) < .01f,
                    "Shared actor transform mismatch");
                var root = originalWardrobe.transform.Find("Wardrobe");
                var navigation = root.Find("Navigation");
                Require(navigation.Find("光照").gameObject.activeInHierarchy && navigation.Find("环境").gameObject.activeInHierarchy &&
                    !navigation.Find("内裤").gameObject.activeSelf, "Shared tabs are not correctly visible");
                var stylesPanel = root.Find("Styles");
                if (!stylesPanel.gameObject.activeSelf) navigation.Find("丝袜").GetComponent<Button>().onClick.Invoke();
                Require(stylesPanel.gameObject.activeInHierarchy, "Shared style panel did not open");
                Require(stylesPanel.Find("原始服装").gameObject.activeSelf, "Original material control missing");
                var shader = actor.fabricRenderers[0].sharedMaterial.shader;
                foreach (var candidate in new[] { shader, actor.fabricShader })
                    Require(candidate && candidate.FindPropertyIndex("_ES_HeightLerpBottomColor") < 0 &&
                        candidate.FindPropertyIndex("_CharaWorldSpaceOffset") < 0, "Height tint still enabled on " + id);
                Require(shader.name == "Silk/StarRail/ToonBody" && shader.isSupported && !ShaderUtil.ShaderHasError(shader), "Original material shader invalid: " + shader.name);
                Require(actor.transform.Find("Face2").GetComponent<SkinnedMeshRenderer>().sharedMaterial.shader.name == "Silk/StarRail/ToonFace2",
                    "Original Face2 material not applied");
                if (actor.Idle) actor.ToggleIdle();
                CompareOriginal(camera, actor);
                int style = Array.FindIndex(actor.Styles, x => x.HasHem);
                Require(style >= 0, "Hem style missing");
                var styleButton = stylesPanel.Find("Styles viewport/Styles content/" + actor.Styles[style].title).GetComponent<Button>();
                styleButton.onClick.Invoke();
                Require(actor.StyleIndex == style && actor.fabricRenderers[0].sharedMaterial.shader.name == "Silk/StarRail/ToonBodyFabric", "Shared fabric control not selected");
                stylesPanel.Find("Sheen").GetComponent<Slider>().value = .7f;
                Require(Mathf.Abs(actor.Gloss - .7f) < .001f, "Shared gloss slider did not apply");
                var lookBlock = new MaterialPropertyBlock();
                actor.fabricRenderers[0].GetPropertyBlock(lookBlock);
                Require(lookBlock.GetVector("_SRLook").x > .99f &&
                    !ShaderUtil.ShaderHasError(actor.fabricRenderers[0].sharedMaterial.shader),
                    "Interactive fabric lost the calibrated look");
                TestDrag(actor, camera);
                Capture(camera, id + "-fabric");
                stylesPanel.Find("原始服装").GetComponent<Button>().onClick.Invoke();
                Require(actor.StyleIndex == -1 && actor.fabricRenderers[0].sharedMaterial.shader == shader, "Original material not restored");
                navigation.Find("光照").GetComponent<Button>().onClick.Invoke();
                Require(root.Find("Lighting").gameObject.activeSelf, "Shared lighting panel not available");
                navigation.Find("环境").GetComponent<Button>().onClick.Invoke();
                Require(root.Find("Ambience").gameObject.activeSelf, "Shared environment panel not available");
                navigation.Find("环境").GetComponent<Button>().onClick.Invoke();
                Debug.Log("STAR_RAIL_VIEWER PASS " + id);
                originalWardrobe.transform.Find("Wardrobe/CharacterRoster/" + (stage == 1 ? "JinLiu" : "Keqing")).GetComponent<Button>().onClick.Invoke();
                stage++;
                frame = Time.frameCount;
                return;
            }
            if (stage == 3 && Time.frameCount > frame + 3)
            {
                if (actor) return;
                Require(old.gameObject.activeInHierarchy, "Keqing failed to restore");
                AssertShared(controller);
                Require(originalWardrobe.transform.Find("Wardrobe/Navigation/内裤").gameObject.activeSelf,
                    "Keqing-specific tab did not restore");
                controller.ResetView();
                Debug.Log("STAR_RAIL_VIEWER PASS Keqing restored");
                Debug.Log("STAR_RAIL_VIEWER ALL PASS");
                Finish(0);
            }
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            Finish(1);
        }
    }

    static void AssertShared(CameraController controller)
    {
        Require(GraphicsSettings.renderPipelineAsset == originalGraphics && QualitySettings.renderPipeline == originalQuality,
            "Pipeline was changed instead of sharing Genshin");
        Require(controller.rotateObject.gameObject == originalStage && originalVolume && originalVolume.gameObject.activeInHierarchy,
            "Shared scene or post-processing volume changed");
        Require(controller.GetComponent<Camera>() == originalCamera &&
            Vector3.Distance(originalCamera.transform.position, originalCameraPosition) < .001f &&
            Quaternion.Angle(originalCamera.transform.rotation, originalCameraRotation) < .01f &&
            originalCamera.backgroundColor == originalBackground, "Shared camera changed");
        Require(originalWardrobe && originalWardrobe.gameObject.activeInHierarchy &&
            GameObject.Find("WardrobeCanvas") == originalWardrobe.gameObject, "Shared wardrobe recreated or hidden");
        Debug.Log("SHARED_SCENE_UI PASS");
    }

    internal static void TestDrag(StarRailWardrobeActor actor, Camera camera)
    {
        var renderer = actor.fabricRenderers[0];
        var mesh = renderer.sharedMesh;
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        var chart = new System.Collections.Generic.List<Vector4>();
        mesh.GetUVs(2, chart);
        var block = new MaterialPropertyBlock();
        bool stretch = false, hem = false;
        renderer.GetPropertyBlock(block);
        Require(block.GetFloat("_SRFabricTop") > .16f, actor.characterId + " invalid stocking coverage");
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
            var uv = (chart[a] + chart[b] + chart[c]) / 3;
            if (Mathf.Abs(uv.w) < .8f || uv.y < .18f || uv.y > .45f) continue;
            if (stretch && uv.y < .38f) continue;
            Vector3 p = renderer.transform.TransformPoint((vertices[a] + vertices[b] + vertices[c]) / 3);
            Vector3 pixel = camera.WorldToScreenPoint(p);
            if (pixel.z < 0 || pixel.x < 0 || pixel.y < 0 || pixel.x >= camera.pixelWidth || pixel.y >= camera.pixelHeight) continue;
            actor.ResetFabric();
            if (!actor.TryBegin(camera, pixel)) continue;
            actor.Drag((Vector2)pixel + new Vector2(22, -45), true);
            actor.Tick(1f/60);
            renderer.GetPropertyBlock(block);
            var grip = block.GetVector("_SRFabricGrip");
            var hems = block.GetVector("_SRFabricHems");
            stretch |= Mathf.Abs(grip.z) > .001f || Mathf.Abs(grip.w) > .001f;
            hem |= hems.x < -.001f || hems.y < -.001f;
            bool pulling = Mathf.Abs(grip.z) > .001f || Mathf.Abs(grip.w) > .001f;
            if (pulling)
            {
                for (int frame=0; frame<16; frame++) actor.Tick(1f/60);
                renderer.GetPropertyBlock(block);
                var full=block.GetVector("_SRFabricGrip");
                Require(Mathf.Abs(full.w)>Mathf.Abs(grip.w) && Mathf.Abs(full.w)<.082f, "Pull did not ease in");
            }
            actor.Drag(pixel, false);
            if (pulling)
            {
                actor.Tick(1f/60);
                renderer.GetPropertyBlock(block);
                Require(Mathf.Abs(block.GetVector("_SRFabricGrip").w)>.001f, "Grip snapped back");
                for (int frame=0; frame<40; frame++) actor.Tick(1f/60);
                renderer.GetPropertyBlock(block);
                Require(block.GetVector("_SRFabricGrip")==Vector4.zero, "Grip did not settle");
            }
            if (stretch && hem) break;
        }
        Require(stretch, actor.characterId + " fabric ray pick or stretch failed");
        Require(hem, actor.characterId + " hem ray pick or drag failed");
        actor.ResetFabric();
        renderer.GetPropertyBlock(block);
        Require(block.GetVector("_SRFabricHems") == Vector4.zero && block.GetVector("_SRFabricGrip") == Vector4.zero,
            actor.characterId + " fabric reset failed");
        Debug.Log("STAR_RAIL_VIEWER drag and hem PASS " + actor.characterId);
    }

    static void CompareOriginal(Camera camera, StarRailWardrobeActor actor)
    {
        var position = camera.transform.position;
        var rotation = camera.transform.rotation;
        var actorRotation = actor.transform.rotation;
        var block = new MaterialPropertyBlock();
        var renderers = actor.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
        {
            if (renderer.enabled && renderer.gameObject.activeInHierarchy)
                bounds.Encapsulate(renderer.bounds);
            foreach (var mat in renderer.sharedMaterials)
                Require(mat && mat.shader.isSupported && !ShaderUtil.ShaderHasError(mat.shader),
                    "Star Rail look shader invalid: " + renderer.name);
        }
        var body = actor.fabricRenderers[0];
        body.GetPropertyBlock(block);
        Require(block.GetVector("_SRLook").x > .99f, "Look profile not enabled");
        var forward = camera.transform.forward;
        float distance = Mathf.Max(.8f, bounds.size.y * .60f / Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f));
        Vector3 center = bounds.center;
        try
        {
            camera.transform.position = center - forward * distance;
            actor.SetLookStrength(0f);
            Capture(camera, actor.characterId + "-look-before", 768, 1024);
            actor.SetLookStrength(1f);
            Capture(camera, actor.characterId + "-look-after", 768, 1024);
            // Also inspect the face, hair and upper-body materials at close range.
            Vector3 upper = center + Vector3.up * bounds.size.y * .29f;
            camera.transform.position = upper - forward * distance * .47f;
            actor.SetLookStrength(0f);
            Capture(camera, actor.characterId + "-detail-before", 900, 900);
            actor.SetLookStrength(1f);
            Capture(camera, actor.characterId + "-detail-after", 900, 900);
            // The same light rig must remain responsive when the actor turns.
            actor.transform.rotation = Quaternion.AngleAxis(35, Vector3.up) * actorRotation;
            Capture(camera, actor.characterId + "-detail-side", 900, 900);
            Debug.Log("STAR_RAIL_LOOK_COMPARE PASS " + actor.characterId + " bounds=" + bounds.size);
        }
        finally
        {
            actor.transform.rotation = actorRotation;
            actor.SetLookStrength(1f);
            camera.transform.SetPositionAndRotation(position, rotation);
        }
    }

    static void Capture(Camera camera, string id, int width = 960, int height = 720)
    {
        var previous = camera.targetTexture;
        var active = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = rt;
            camera.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes("Logs/starrail-viewer-" + id + ".png", tex.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previous;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.Destroy(tex);
        }
    }

    static void Finish(int code)
    {
        SessionState.SetBool(Key, false);
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= ObserveLog;
        EditorSettings.enterPlayModeOptionsEnabled = SessionState.GetBool(Key + ".previousOptions", true);
        EditorApplication.Exit(code);
    }
}
