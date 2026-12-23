using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

internal static class ViewerActorBundles
{
    [Serializable] sealed class Catalog { public string[] ids = null; }

    // Resources includes all prefabs even if they are only loaded on a later click.
    // Stage just the generated prefabs outside Resources, preserving their GUIDs.
    [MenuItem("Tools/Silk and Shade/Build local showcase WebGL")]
    public static void BuildWeb() => Build("Build/ShowcaseWeb");

    [MenuItem("Tools/Silk and Shade/Build Pages showcase WebGL")]
    public static void BuildPages() => Build("Build/StockingsWeb");

    static void Build(string output)
    {
        var catalog = Resources.Load<TextAsset>("StarRail/Catalog");
        var ids = catalog ? JsonUtility.FromJson<Catalog>(catalog.text).ids : null;
        if (ids == null || ids.Length == 0)
            throw new InvalidDataException("Invalid character catalog");
        if (ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length || ids.Contains("Keqing"))
            throw new InvalidDataException("Invalid character catalog");
        const string folder = "Library/ViewerActors";
        Directory.CreateDirectory(folder);
        var staged = new Dictionary<string,string>();
        try
        {
            var builds = new List<AssetBundleBuild>();
            foreach (string id in ids)
            {
                if (string.IsNullOrEmpty(id) || !id.All(c => char.IsLetterOrDigit(c) || c == '_'))
                    throw new InvalidDataException("Invalid character ID: " + id);
                string source = AssetDatabase.GetAssetPath(Resources.Load<GameObject>("StarRail/Adapted/" + id));
                const string suffix = "/Resources/StarRail/Adapted/";
                if (!source.StartsWith("Assets/AssetsRaw/", StringComparison.Ordinal) ||
                    !source.EndsWith(suffix + id + ".prefab", StringComparison.Ordinal))
                    throw new InvalidDataException("Missing generated character: " + id);
                string path = source.Substring(0, source.IndexOf(suffix, StringComparison.Ordinal)) + "/Viewer_" + id + ".prefab";
                string error = AssetDatabase.MoveAsset(source, path);
                if (error.Length != 0) throw new IOException(error);
                staged.Add(path, source);
                builds.Add(new AssetBundleBuild {
                    assetBundleName = id.ToLowerInvariant() + ".bundle",
                    assetNames = new[] { path }, addressableNames = new[] { id }
                });
            }
            var manifest = BuildPipeline.BuildAssetBundles(folder, builds.ToArray(),
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, BuildTarget.WebGL);
            if (!manifest || builds.Any(b => manifest.GetAllDependencies(b.assetBundleName).Length != 0))
                throw new InvalidDataException("Expected independent WebGL character bundles");
            StockingBake.BuildWebAt(output, folder + "/ViewerActors.manifest");
            foreach (var build in builds)
                File.Copy(folder + "/" + build.assetBundleName, output + "/Build/" + build.assetBundleName, true);
            // Bind the list to this generated page. Old files in the build directory are ignored.
            string index = output + "/index.html";
            string html = File.ReadAllText(index);
            if (!html.Contains("</head>")) throw new InvalidDataException("Missing WebGL page head");
            File.WriteAllText(index, html.Replace("</head>", "<meta name=\"viewer-mips\" content=\"1\">\n  <meta name=\"viewer-actors\" content=\"" +
                string.Join(",", ids) + "\">\n  </head>"));
        }
        finally
        {
            var errors = new List<string>();
            foreach (var pair in staged)
            {
                string error = AssetDatabase.MoveAsset(pair.Key, pair.Value);
                if (error.Length != 0) errors.Add(pair.Key + ": " + error);
            }
            if (errors.Count != 0) throw new IOException(string.Join("\n", errors));
        }
    }
}
