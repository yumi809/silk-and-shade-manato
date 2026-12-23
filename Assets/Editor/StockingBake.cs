using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class StockingBake
{
    const string Rig = "Assets/AssetsRaw/KeQin/Idle/";
    const string Output = "Assets/Resources/Stockings/";
    // Split the two connected leg surfaces below the hem. Weld UV splits for
    // connectivity only. The original UVs and skinning remain on the source mesh.
    static Vector4[] LegCoordinates(Vector3[] vertices, int[] triangles)
    {
        var parent = new int[vertices.Length];
        var welded = new Dictionary<Vector3Int, int>();
        int Root(int i)
        {
            while (parent[i] != i)
                i = parent[i];
            return i;
        }

        for (int i = 0; i < vertices.Length; i++)
        {
            var key = Vector3Int.RoundToInt(vertices[i] * 100000);
            if (!welded.TryGetValue(key, out int first))
                welded.Add(key, first = i);
            parent[i] = first;
        }

        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            if (Mathf.Max(vertices[a].y, Mathf.Max(vertices[b].y, vertices[c].y)) >= .83f)
                continue;
            parent[Root(b)] = Root(a);
            parent[Root(c)] = Root(a);
        }

        var legs = new HashSet<int>();
        for (int i = 0; i < vertices.Length; i++)
            if (vertices[i].y < .10f)
                legs.Add(Root(i));
        var result = new Vector4[vertices.Length];
        int count = 0;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 v = vertices[i];
            if (!legs.Contains(Root(i)))
                continue;
            result[i] = new Vector4(v.x, v.y, v.z, Mathf.Sign(v.x));
            count++;
        }

        if (count < 1000)
            throw new InvalidDataException("Leg topology changed");
        return result;
    }

    [MenuItem("Tools/Stockings/Bake interaction data", true)]
    static bool CanBake() => File.Exists(Rig + "body.asset") && CanBakeRig();

    [MenuItem("Tools/Stockings/Bake ribbon rig only", true)]
    [MenuItem("Tools/Stockings/Validate ribbon rig", true)]
    static bool CanBakeRig() => File.Exists(Rig + "Keqing.prefab");

    [MenuItem("Tools/Stockings/Build local WebGL", true)]
    static bool CanBuild() => File.Exists("Assets/Scenes/Main.unity");

    [MenuItem("Tools/Stockings/Bake interaction data")]
    public static void Bake()
    {
        const string prefabPath = Rig + "Keqing.prefab";
        // Always start from the authored mesh so repeated bakes are idempotent.
        var source = AssetDatabase.LoadAssetAtPath<Mesh>(Rig + "body.asset");
        var refined = StockingSubdivision.Create(source, LegCoordinates(source.vertices, source.triangles));
        var contents = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            GarmentBake.Bind(contents, refined);
            PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }

        WriteSurface();
    }

    [MenuItem("Tools/Stockings/Bake ribbon rig only")]
    public static void BakeRibbons()
    {
        const string prefabPath = Rig + "Keqing.prefab";
        var contents = PrefabUtility.LoadPrefabContents(prefabPath);
        Mesh copy = null;
        try
        {
            var renderer = contents.transform.Find("hair").GetComponent<SkinnedMeshRenderer>();
            if (AssetDatabase.GetAssetPath(renderer.sharedMesh) != Rig + "HairInteractive.asset")
                throw new InvalidDataException("Bake ribbons requires the existing HairInteractive mesh");
            copy = UnityEngine.Object.Instantiate(renderer.sharedMesh);
            copy.name = "HairInteractive";
            // Keep all existing bone indices. Only new ribbon joints are appended;
            // the current sleeve, head, and hair weights remain on their joints.
            var bones = new List<Transform>(renderer.bones);
            RibbonRigBake.Bind(contents, copy, bones);
            renderer.sharedMesh = WardrobeBake.Save(copy, Rig + "HairInteractive.asset");
            copy = null;
            renderer.bones = bones.ToArray();
            renderer.quality = SkinQuality.Bone4;
            PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
        }
        finally
        {
            if (copy) UnityEngine.Object.DestroyImmediate(copy);
            PrefabUtility.UnloadPrefabContents(contents);
        }
        WriteSurface();
        Debug.Log("Ribbon rig and interaction data updated without rebaking the body");
    }

    // Geometry is read from the saved prefab. Both bake paths refresh picking
    // and skinning records without regenerating the stocking or lining meshes.
    public static void WriteSurface()
    {
        const string prefabPath = Rig + "Keqing.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        var body = prefab.transform.Find("body").GetComponent<SkinnedMeshRenderer>();
        var mesh = body.sharedMesh;
        var coordinates = new List<Vector4>();
        mesh.GetUVs(2, coordinates);
        var coords = coordinates.ToArray();
        var map = (Texture2D)body.sharedMaterial.GetTexture("_LightMapTex");
        var previous = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(map.width, map.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var pixels = new Texture2D(map.width, map.height, TextureFormat.RGBA32, false, true);
        try
        {
            Graphics.Blit(map, rt);
            RenderTexture.active = rt;
            pixels.ReadPixels(new Rect(0, 0, map.width, map.height), 0, 0);
            var raw = pixels.GetPixels32();
            var mask = new byte[(raw.Length + 7) / 8];
            for (int i = 0; i < raw.Length; i++)
                if (raw[i].a >= 102 && raw[i].a < 153)
                    mask[i >> 3] |= (byte)(1 << (i & 7));
            using var buffer = new MemoryStream();
            using (var writer = new BinaryWriter(buffer))
            {
                writer.Write(StockingSurface.Format);
                writer.Write(map.width);
                writer.Write(map.height);
                writer.Write(mask);
                foreach (var name in new[]
                {
                    "body",
                    "hair",
                    "face",
                    "Lining"
                }

                )
                {
                    var renderer = prefab.transform.Find(name).GetComponent<SkinnedMeshRenderer>();
                    var indices = renderer.sharedMesh.triangles;
                    writer.Write(renderer.sharedMesh.vertexCount);
                    writer.Write(indices.Length);
                    if (StockingSurface.UsesMesh(name))
                    {
                        if (!renderer.sharedMesh.isReadable || renderer.sharedMesh.GetBlendShapeIndex("Blink") >= 0)
                            throw new InvalidDataException("Expected readable interaction mesh without Blink: " + name);
                        GarmentBake.WriteRegions(writer, renderer);
                        continue;
                    }
                    foreach (int index in indices)
                        writer.Write(index);
                    GarmentBake.WriteRegions(writer, renderer);
                    var part = renderer.sharedMesh;
                    var poses = part.bindposes;
                    writer.Write(poses.Length);
                    foreach (var pose in poses)
                        for (int k = 0; k < 16; k++)
                            writer.Write(pose[k]);
                    var vertices = part.vertices;
                    var normals = part.normals;
                    var weights = part.boneWeights;
                    int blinkIndex = part.GetBlendShapeIndex("Blink");
                    writer.Write(blinkIndex >= 0);
                    Vector3[] blink = null;
                    if (blinkIndex >= 0)
                    {
                        blink = new Vector3[vertices.Length];
                        part.GetBlendShapeFrameVertices(blinkIndex, 0, blink, null, null);
                    }

                    void WritePoint(Vector3 point)
                    {
                        writer.Write(point.x);
                        writer.Write(point.y);
                        writer.Write(point.z);
                    }

                    for (int i = 0; i < vertices.Length; i++)
                    {
                        WritePoint(vertices[i]);
                        if (name == "body")
                            WritePoint(normals[i]);
                        if (blink != null)
                            WritePoint(blink[i]);
                        var w = weights[i];
                        writer.Write(w.boneIndex0);
                        writer.Write(w.weight0);
                        writer.Write(w.boneIndex1);
                        writer.Write(w.weight1);
                        writer.Write(w.boneIndex2);
                        writer.Write(w.weight2);
                        writer.Write(w.boneIndex3);
                        writer.Write(w.weight3);
                    }
                }

                // The refined leg mesh now provides the moving cloth resolution.
                // Avoid subdividing every new parent triangle a second time.
                StockingGrid.Bake(writer, 1, coords, mesh.triangles);
            }

            File.WriteAllBytes(Output + "Surface.bytes", buffer.ToArray());
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.DestroyImmediate(pixels);
        }

        AssetDatabase.Refresh();
    }

    [MenuItem("Tools/Stockings/Build local WebGL")]
    public static void BuildWeb() => BuildWebAt("Build/StockingsWeb");

    internal static void BuildWebAt(string output, string bundleManifest = null)
    {
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            target = BuildTarget.WebGL, locationPathName = output, options = BuildOptions.None,
            assetBundleManifestPath = bundleManifest,
            extraScriptingDefines = bundleManifest == null ? Array.Empty<string>() : new[] { "VIEWER_ACTOR_BUNDLES" }
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("WebGL build failed: " + report.summary.result);
        Debug.Log("Stockings WebGL build succeeded");
    }
}
