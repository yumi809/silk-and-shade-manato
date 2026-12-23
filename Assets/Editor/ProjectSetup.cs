using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Experimental.Rendering.Universal;

// The upstream repository ships only ProjectSettings.asset, so a fresh clone has
// no Actor layer and no URP asset. INTEGRATION.md lists what the code expects.
static class ProjectSetup
{
    const string Folder = "Assets/Settings";
    const string PipelinePath = Folder + "/SilkAndShade_URP.asset";
    const string RendererPath = Folder + "/SilkAndShade_URP_Renderer.asset";

    [MenuItem("Tools/Silk and Shade/Setup project (Actor layer, URP)")]
    public static void Run()
    {
        AddLayer("Actor");
        var pipeline = EnsurePipeline();
        GraphicsSettings.renderPipelineAsset = pipeline;
        var quality = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; ++i)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = pipeline;
        }
        QualitySettings.SetQualityLevel(quality, false);
        AssetDatabase.SaveAssets();
        Debug.Log($"SETUP OK layer Actor={LayerMask.NameToLayer("Actor")} pipeline={AssetDatabase.GetAssetPath(GraphicsSettings.renderPipelineAsset)} " +
                  $"features={string.Join(",", Renderer().rendererFeatures.Select(f => f.name))} colorSpace={PlayerSettings.colorSpace}");
    }

    static void AddLayer(string name)
    {
        if (LayerMask.NameToLayer(name) >= 0) return;
        var manager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = manager.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; ++i)
        {
            var slot = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(slot.stringValue)) continue;
            slot.stringValue = name;
            manager.ApplyModifiedProperties();
            return;
        }
        throw new System.InvalidOperationException("No free user layer for " + name);
    }

    static UniversalRendererData Renderer() => AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);

    static UniversalRenderPipelineAsset EnsurePipeline()
    {
        Directory.CreateDirectory(Folder);
        var data = Renderer();
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<UniversalRendererData>();
            data.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                UniversalRenderPipelineAsset.packagePath + "/Runtime/Data/PostProcessData.asset");
            AssetDatabase.CreateAsset(data, RendererPath);
            ResourceReloader.ReloadAllNullIn(data, UniversalRenderPipelineAsset.packagePath);
        }
        AddFeatures(data);

        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
        if (pipeline == null)
        {
            pipeline = UniversalRenderPipelineAsset.Create(data);
            pipeline.supportsHDR = true;
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 20;
            AssetDatabase.CreateAsset(pipeline, PipelinePath);
        }
        pipeline.supportsCameraDepthTexture = true; // ToonCore depth rim
        pipeline.supportsCameraOpaqueTexture = true;
        // One close-range character: a sharp single cascade instead of 20 m of blocky steps.
        pipeline.shadowDistance = 6;
        pipeline.shadowCascadeCount = 1;
        var serialized = new SerializedObject(pipeline); // read-only properties in URP 12
        serialized.FindProperty("m_MainLightShadowmapResolution").intValue = 4096;
        serialized.FindProperty("m_SoftShadowsSupported").boolValue = true;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        pipeline.shadowDepthBias = 1;
        pipeline.shadowNormalBias = 1;
        EditorUtility.SetDirty(data);
        EditorUtility.SetDirty(pipeline);
        return pipeline;
    }

    // UIEvents toggles the feature called "Outline": a RenderObjects pass that
    // draws the toon shaders' ToonOutlineLit pass. miHoYoFeature skips itself
    // without a material. DepthPrepass makes _CameraDepthTexture ready for the rim.
    static void AddFeatures(UniversalRendererData data)
    {
        AddFeature<miHoYoFeature>(data, "miHoYo", null);
        AddFeature<RenderObjects>(data, "Outline", f =>
        {
            f.settings.Event = RenderPassEvent.AfterRenderingOpaques;
            f.settings.filterSettings.RenderQueueType = RenderQueueType.Opaque;
            f.settings.filterSettings.LayerMask = ~0;
            f.settings.filterSettings.PassNames = new[] { "ToonOutlineLit" };
        });
        AddFeature<DepthPrepassFeature>(data, "DepthPrepass", null);
        // Frosted glass behind the wardrobe UI (style tiles, panels).
        AddFeature<ViewerFrostFeature>(data, "ViewerFrost", f =>
        {
            var so = new SerializedObject(f);
            so.FindProperty("blurShader").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Shader>("Assets/Resources/Stockings/ViewerFrostBlur.shader");
            so.ApplyModifiedPropertiesWithoutUndo();
        });
    }

    static void AddFeature<T>(UniversalRendererData data, string name, System.Action<T> configure) where T : ScriptableRendererFeature
    {
        data.rendererFeatures.RemoveAll(f => f == null);
        var old = data.rendererFeatures.FirstOrDefault(f => f.name == name);
        if (old is T) { SyncMap(data); return; }
        if (old != null)
        {
            data.rendererFeatures.Remove(old);
            Object.DestroyImmediate(old, true);
        }
        var feature = ScriptableObject.CreateInstance<T>();
        feature.name = name;
        configure?.Invoke(feature);
        AssetDatabase.AddObjectToAsset(feature, data);
        data.rendererFeatures.Add(feature);
        SyncMap(data);
    }

    // m_RendererFeatureMap must list the local file ids of m_RendererFeatures in order.
    static void SyncMap(UniversalRendererData data)
    {
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        var so = new SerializedObject(data);
        var list = so.FindProperty("m_RendererFeatures");
        var map = so.FindProperty("m_RendererFeatureMap");
        for (int i = list.arraySize - 1; i >= 0; i--)
            if (list.GetArrayElementAtIndex(i).objectReferenceValue == null) list.DeleteArrayElementAtIndex(i);
        map.arraySize = list.arraySize;
        for (int i = 0; i < list.arraySize; i++)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(list.GetArrayElementAtIndex(i).objectReferenceValue, out _, out long id);
            map.GetArrayElementAtIndex(i).longValue = id;
        }
        so.ApplyModifiedProperties();
        data.SetDirty();
    }
}
