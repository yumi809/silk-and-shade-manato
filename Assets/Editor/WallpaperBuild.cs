using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

public static class WallpaperBuild
{
    const string Player = "Build/WallpaperWork/Player";

    // One click: the player, then the installer in Build/Wallpaper.
    // It holds the character model, so it is for your own computer only.
    [MenuItem("Tools/Silk and Shade/Build Windows wallpaper (local only)")]
    static void BuildInstaller()
    {
        var settings = Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings");
        string before = EditorJsonUtility.ToJson(settings);
        const string icon = "Assets/Editor/SilkAndShade.png";
        bool copied = !File.Exists(icon);
        try
        {
            if (copied) { File.Copy("Tools/Wallpaper/SilkAndShade.png", icon); AssetDatabase.ImportAsset(icon); }
            Compress();
            Environment.SetEnvironmentVariable("SILK_WALLPAPER_BUILD", Path.GetFullPath(Player));
            BuildWindows();
        }
        finally
        {
            Environment.SetEnvironmentVariable("SILK_WALLPAPER_BUILD", null);
            EditorJsonUtility.FromJsonOverwrite(before, settings);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            if (copied) AssetDatabase.DeleteAsset(icon);
        }
        EditorUtility.DisplayProgressBar("Silk and Shade", "Packing the installer", .9f);
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -File Tools/Wallpaper/build-wallpaper.ps1 -SkipPlayer")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var pack = System.Diagnostics.Process.Start(start))
            {
                var errors = pack.StandardError.ReadToEndAsync();
                string output = pack.StandardOutput.ReadToEnd();
                pack.WaitForExit();
                if (pack.ExitCode != 0) throw new Exception("Wallpaper packing failed: " + output + errors.Result);
            }
        }
        finally { EditorUtility.ClearProgressBar(); }
        Debug.Log("WALLPAPER_INSTALLER PASS " + Path.GetFullPath("Build/Wallpaper"));
        EditorUtility.RevealInFinder("Build/Wallpaper/SilkAndShadeWallpaper-Setup-x64.exe");
    }

    // The character sheets are imported uncompressed. BC7 looks the same and
    // takes a quarter of the disk and video memory; small ramps stay as they are.
    static void Compress()
    {
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/AssetsRaw" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer) || !texture || Mathf.Max(texture.width, texture.height) < 512) continue;
                if (path.Contains("/Portraits/")) continue;
                var settings = importer.GetPlatformTextureSettings("Standalone");
                if (settings.overridden && settings.format == TextureImporterFormat.BC7) continue;
                settings.overridden = true;
                settings.maxTextureSize = 2048;
                settings.format = TextureImporterFormat.BC7;
                importer.SetPlatformTextureSettings(settings);
                importer.SaveAndReimport();
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }
    }

    public static void BuildWindows()
    {
        string output = Environment.GetEnvironmentVariable("SILK_WALLPAPER_BUILD");
        if (string.IsNullOrEmpty(output)) output = Path.GetFullPath("Build/WallpaperPlayer");
        Directory.CreateDirectory(output);
        // Called on an isolated build copy; never mutate source WebGL settings.
        PlayerSettings.companyName = "Silk";
        PlayerSettings.productName = "SilkAndShadeWallpaper";
        PlayerSettings.bundleVersion = "1.0.0";
        const string iconPath = "Assets/Editor/SilkAndShade.png";
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(iconPath);
        if (!icon) throw new BuildFailedException("Missing wallpaper icon: " + iconPath);
        var sizes = PlayerSettings.GetIconSizesForTargetGroup(BuildTargetGroup.Standalone);
        if (sizes.Length == 0) throw new BuildFailedException("Windows player icon slots unavailable");
        PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Standalone, sizes.Select(_ => icon).ToArray());
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone,ScriptingImplementation.Mono2x);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,new[]{GraphicsDeviceType.Direct3D11});
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.runInBackground = true;
        PlayerSettings.enableFrameTimingStats = true;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.displayResolutionDialog = ResolutionDialogSetting.Disabled;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[]{"Assets/Scenes/Main.unity"},
            target = BuildTarget.StandaloneWindows64,
            locationPathName = Path.Combine(output,"SilkWallpaperPlayer.exe"),
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("Wallpaper build failed: " + report.summary.result);
        Debug.Log("WALLPAPER_WINDOWS_BUILD PASS bytes=" + report.summary.totalSize);
    }
}
