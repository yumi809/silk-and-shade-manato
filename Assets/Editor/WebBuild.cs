using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Browser build for trying it on a phone over the home Wi-Fi. It holds the
// HoYoverse model and the Random Play room, so it is served on the local
// network only and never published. Output: Builds/webgl.
public static class WebBuild
{
    [MenuItem("Tools/Silk and Shade/Build WebGL (local only)")]
    public static void Build()
    {
        string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/webgl"));
        Lighten();
        MobilePipeline();
        // Real gzip: tools/web/serve.py sends Content-Encoding, so the browser
        // unpacks natively (a phone is slow at doing it in script).
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.WebGL.template = "PROJECT:Silk";   // full window page
        // Phones decode ASTC on the GPU; DXT would be unpacked to raw RGBA in memory.
        EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.ASTC;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.None;
        PlayerSettings.WebGL.dataCaching = true;
        BuildReport report;
        var apart = SetApart();
        try
        {
        BuildActors(apart);
        report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            extraScriptingDefines = apart.Count > 0 ? new[] { "VIEWER_ACTOR_BUNDLES" } : new string[0],
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = output,
            target = BuildTarget.WebGL,
            options = BuildOptions.None,
        });
        }
        finally { PutBack(); }
        string actors = Path.Combine(output, "Actors");
        if (Directory.Exists(actors)) Directory.Delete(actors, true);
        Directory.CreateDirectory(actors);
        foreach (var id in apart) File.Copy(Path.Combine(BundleFolder, id.ToLowerInvariant() + ".bundle"), Path.Combine(actors, id.ToLowerInvariant() + ".bundle"));
        var summary = report.summary;
        Debug.Log($"WEBBUILD {summary.result} errors={summary.totalErrors} size={summary.totalSize / 1048576f:F1}MB time={summary.totalTime} at {output}");
        string done = Path.Combine(Application.dataPath, "../Temp/agent");
        Directory.CreateDirectory(done);
        File.WriteAllText(Path.Combine(done, "webbuild.txt"), summary.result + " " + summary.totalErrors);
        if (Application.isBatchMode && summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    // The first character is part of the page. Every other one is a file of his
    // own, fetched when his portrait is tapped, so a phone does not download
    // (and hold in memory) ten models to show one.
    const string Aside = "ResourcesAside";
    static string BundleFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/actors"));
    static string Raw(string id) => "Assets/AssetsRaw/" + id + "/";

    static List<string> SetApart()
    {
        PutBack();
        var ids = ManatoBake.Order.Where(i => File.Exists(Raw(i) + "Resources/StarRail/Adapted/" + i + ".prefab")).Skip(1).ToList();
        foreach (var id in ids)
        {
            string error = AssetDatabase.MoveAsset(Raw(id) + "Resources", Raw(id) + Aside);
            if (error.Length > 0) throw new IOException(error);
        }
        return ids;
    }

    static void PutBack()
    {
        foreach (var id in ManatoBake.Order)
            if (AssetDatabase.IsValidFolder(Raw(id) + Aside))
                AssetDatabase.MoveAsset(Raw(id) + Aside, Raw(id) + "Resources");
    }

    static void BuildActors(List<string> ids)
    {
        if (ids.Count == 0) return;
        Directory.CreateDirectory(BundleFolder);
        var builds = ids.Select(id => new AssetBundleBuild
        {
            assetBundleName = id.ToLowerInvariant() + ".bundle",
            assetNames = new[] { Raw(id) + Aside + "/StarRail/Adapted/" + id + ".prefab" },
        }).ToList();
        // The page has these shaders already (CameraController puts them back):
        // kept out of the character files, which would each compile their own.
        builds.Add(new AssetBundleBuild { assetBundleName = "shaders.bundle", assetNames = new[] { "Assets/Shaders/ToonBody.shader", "Assets/Shaders/ToonFace.shader" } });
        if (!BuildPipeline.BuildAssetBundles(BundleFolder, builds.ToArray(), BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.WebGL))
            throw new IOException("Character bundles failed");
    }

    // The phone's URP asset: a copy of the desktop one without the expensive
    // passes, assigned to the quality level MobileQuality switches to.
    static void MobilePipeline()
    {
        const string dir = "Assets/Settings/", name = "SilkAndShade_URP";
        string rendererPath = dir + name + "_Mobile_Renderer.asset", pipelinePath = dir + name + "_Mobile.asset";
        if (!File.Exists(rendererPath)) AssetDatabase.CopyAsset(dir + name + "_Renderer.asset", rendererPath);
        if (!File.Exists(pipelinePath)) AssetDatabase.CopyAsset(dir + name + ".asset", pipelinePath);
        var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(rendererPath);
        foreach (var feature in renderer.rendererFeatures)
            if (feature is ViewerFrostFeature) { feature.SetActive(false); EditorUtility.SetDirty(feature); }
        EditorUtility.SetDirty(renderer);

        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
        var so = new SerializedObject(asset);
        so.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
        so.FindProperty("m_RequireOpaqueTexture").boolValue = false;
        so.FindProperty("m_MainLightShadowmapResolution").intValue = 1024;
        so.FindProperty("m_SoftShadowsSupported").boolValue = false;
        so.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.PerVertex;
        so.FindProperty("m_MSAA").intValue = 4;
        so.FindProperty("m_ColorGradingLutSize").intValue = 16;
        so.ApplyModifiedPropertiesWithoutUndo();

        var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        var levels = quality.FindProperty("m_QualitySettings");
        for (int i = 0; i < levels.arraySize; i++)
        {
            var level = levels.GetArrayElementAtIndex(i);
            if (level.FindPropertyRelative("name").stringValue == MobileQuality.Level)
                level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = asset;
        }
        quality.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
    }

    // WebGL-only texture overrides: the room's textures small (seen from
    // metres away), uncompressed actor color and face maps. Desktop settings untouched.
    static void Lighten()
    {
        int changed = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/AssetsRaw" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
            bool room = path.Contains("/RandomPlay/");
            var settings = importer.GetPlatformTextureSettings("WebGL");
            string key = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            bool detail = !room && (key.Contains("face") || key.Contains("diffuse") || key.Contains("albedo"));
            int size = room ? 512 : detail ? 4096 : 2048;
            var format = detail ? TextureImporterFormat.RGBA32 : room ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_4x4;
            if (settings.overridden && settings.maxTextureSize == size && settings.format == format) continue;
            settings.overridden = true;
            settings.maxTextureSize = size;
            settings.format = format;
            settings.compressionQuality = 50;
            importer.SetPlatformTextureSettings(settings);
            importer.SaveAndReimport();
            changed++;
        }
        }
        finally { AssetDatabase.StopAssetEditing(); }
        Debug.Log("WEBBUILD textures lightened: " + changed);
    }
}
