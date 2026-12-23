using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class StarRailWardrobeBake
{
    const string Root = "Assets/AssetsRaw/StarRail/";
    const string Catalog = Root + "Resources/StarRail/";
    const string Sources = Root + "SourcePrefabs/";
    const string Generated = Root + "Generated/";
    static readonly string[] Ids = { "HuangQuan", "JinLiu" };

    [MenuItem("Tools/Silk and Shade/Bake local Star Rail wardrobe")]
    public static void Run()
    {
        if (!Directory.Exists(Root)) throw new InvalidOperationException("Import the local Star Rail resources first.");
        PatchShader();
        Directory.CreateDirectory(Generated);
        Directory.CreateDirectory(Catalog + "Adapted");
        Directory.CreateDirectory(Sources);
        AssetDatabase.Refresh();
        foreach (string id in Ids)
        {
            string sourcePath = Sources + id + ".prefab";
            if (!File.Exists(sourcePath)) sourcePath = Catalog + id + ".prefab";
            string modelPath = Root + "CommonRaw/Actor/" + id + "/" + id + ".fbx";
            var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (!importer) throw new InvalidDataException("Missing model: " + modelPath);
            if (!importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (!source) throw new InvalidDataException("Missing prefab: " + sourcePath);
            Bake(source, id);
        }
        Validate();
        foreach (string id in Ids)
        {
            // Keep only generated character prefabs in Resources.
            string oldPath = Catalog + id + ".prefab";
            if (File.Exists(oldPath) && !File.Exists(Sources + id + ".prefab"))
            {
                string error = AssetDatabase.MoveAsset(oldPath, Sources + id + ".prefab");
                if (!string.IsNullOrEmpty(error)) throw new InvalidDataException(error);
            }
        }
        bool hasYae=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AssetsRaw/YaeMiko/Resources/StarRail/Adapted/YaeMiko.prefab");
        File.WriteAllText(Catalog + "Catalog.json", hasYae ? "{\"ids\":[\"HuangQuan\",\"JinLiu\",\"YaeMiko\"]}" : "{\"ids\":[\"HuangQuan\",\"JinLiu\"]}");
        AssetDatabase.Refresh();
        AssetDatabase.SaveAssets();
        Debug.Log("STAR_RAIL_BAKE PASS");
    }

    static void PatchShader()
    {
        string path = Root + "Shaders/Actor/ToonFabric.shader";
        string sourcePath = Root + "Shaders/Actor/Toon.shader";
        string shader = File.ReadAllText(sourcePath).Replace("Shader \"Silk/StarRail/ToonBody\"", "Shader \"Silk/StarRail/ToonBodyFabric\"");

        string Replace(string text, string old, string replacement)
        {
            if (!text.Contains(old)) throw new InvalidDataException("Star Rail shader layout changed: " + old);
            return text.Replace(old, replacement);
        }
        if (!shader.Contains("StarRailFabric.hlsl")) { shader = Replace(shader, "_BaseMap (\"Base Texture\", 2D) = \"white\" { }",
            "_BaseMap (\"Base Texture\", 2D) = \"white\" { }\n        [HideInInspector]_SRFabricParams (\"Fabric\", Vector) = (0,0,0,0)\n        [HideInInspector]_SRFabricColor (\"Dye\", Color) = (1,1,1,1)\n        [HideInInspector]_SRFabricTrim (\"Trim\", Color) = (1,1,1,1)\n        [HideInInspector]_SRFabricTop (\"Coverage\", Float) = 0.54");
        shader = Replace(shader, "float4 _BaseMap_ST;",
            "float4 _BaseMap_ST;\n            float4 _SRFabricParams, _SRFabricColor, _SRFabricTrim;\n            float _SRFabricTop;");
        shader = Replace(shader, "float2 uv2 : TEXCOORD1;", "float2 uv2 : TEXCOORD1;\n                float4 fabric : TEXCOORD2;");
        shader = Replace(shader, "float3 positionWS : TEXCOORD2;", "float3 positionWS : TEXCOORD2;\n                float4 fabric : TEXCOORD8;");
        shader = Replace(shader, "output.color = input.color;", "output.color = input.color;\n                output.fabric = input.fabric;");
        shader = Replace(shader, "half4 albedo = baseMap * baseColor;", "half4 albedo = baseMap * baseColor;\n                albedo.rgb = StarRailFabric(albedo.rgb, input.fabric, input.normalWS, input.viewDirWS, _SRFabricParams, _SRFabricColor, _SRFabricTrim, _SRFabricTop);");
        shader = Replace(shader, "#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl\"",
            "#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl\"\n            #include \"Assets/Shaders/Libs/StarRailFabric.hlsl\"");
        }
        shader = Replace(shader, "[HideInInspector]_SRFabricTop (\"Coverage\", Float) = 0.54",
            "[HideInInspector]_SRFabricTop (\"Coverage\", Float) = 0.54\n        [HideInInspector]_SRFabricHems (\"Hems\", Vector) = (0,0,0,0)\n        [HideInInspector]_SRFabricGrip (\"Grip\", Vector) = (0,0,0,0)");
        shader = Replace(shader, "float _SRFabricTop;", "float _SRFabricTop;\n            float4 _SRFabricHems, _SRFabricGrip;");
        shader = Replace(shader, "_SRFabricTrim, _SRFabricTop);", "_SRFabricTrim, _SRFabricTop, _SRFabricHems, _SRFabricGrip, srFabricOpacity);");
        File.WriteAllText(path, shader);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
    }

    static void Bake(GameObject source, string id)
    {
        var root = UnityEngine.Object.Instantiate(source);
        root.name = id;
        try
        {
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            var positions = filters.SelectMany(filter => filter.sharedMesh.vertices.Select(v =>
                root.transform.InverseTransformPoint(filter.transform.TransformPoint(v)))).ToArray();
            if (positions.Length == 0) throw new InvalidDataException(id + " has no mesh data");
            float bottom = positions.Min(v => v.y), top = positions.Max(v => v.y);
            float height = top - bottom;
            if (height < .1f) throw new InvalidDataException(id + " invalid height");
            var face = root.transform.Find("Face").GetComponent<MeshRenderer>().bounds;
            Vector3 center = root.transform.InverseTransformPoint(face.center);
            float neckY = center.y - face.extents.y * 1.05f;
            Transform Joint(string name, Transform parent, Vector3 p)
            {
                var t = new GameObject(name).transform;
                t.SetParent(parent, false);
                t.position = root.transform.TransformPoint(p);
                return t;
            }
            var hips = Joint("PreviewRoot", root.transform, new Vector3(0, bottom + height * .48f, 0));
            var chest = Joint("PreviewChest", hips, new Vector3(0, bottom + height * .68f, 0));
            var head = Joint("PreviewHead", chest, new Vector3(center.x, neckY, center.z));
            Transform[] bones = { hips, chest, head };
            var cloth = new List<SkinnedMeshRenderer>();
            foreach (var filter in filters)
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || !filter.sharedMesh) continue;
                string part = filter.name;
                var mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
                mesh.name = id + "_" + part;
                var vertices = mesh.vertices;
                var weights = new BoneWeight[vertices.Length];
                var chart = new List<Vector4>(vertices.Length);
                bool facePart = part == "Face" || part == "Face2" || part == "Eye";
                bool hair = part.StartsWith("Hair", StringComparison.Ordinal);
                bool body = part == "Body";
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 p = root.transform.InverseTransformPoint(filter.transform.TransformPoint(vertices[i]));
                    float y = (p.y - bottom) / height;
                    float upper = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.49f, .73f, y));
                    float h = facePart ? 1 : hair ?
                        Mathf.SmoothStep(0, 1, Mathf.InverseLerp(neckY - .16f, neckY + .04f, p.y)) :
                        Mathf.SmoothStep(0, 1, Mathf.InverseLerp(neckY + .02f, neckY + .12f, p.y));
                    var ranked = new[] { (index:0, weight:(1-upper)*(1-h)),
                        (index:1, weight:upper*(1-h)), (index:2, weight:h) }
                        .OrderByDescending(w => w.weight).ToArray();
                    weights[i] = new BoneWeight
                    {
                        boneIndex0 = ranked[0].index, weight0 = ranked[0].weight,
                        boneIndex1 = ranked[1].index, weight1 = ranked[1].weight,
                        boneIndex2 = ranked[2].index, weight2 = ranked[2].weight
                    };
                    float legX = p.x - Mathf.Sign(p.x) * .075f;
                    float angle = Mathf.Atan2(p.z, legX) / (2 * Mathf.PI) + .5f;
                    chart.Add(new Vector4(angle, y, y, body ? Mathf.Sign(p.x) : 0));
                }
                mesh.boneWeights = weights;
                mesh.bindposes = bones.Select(b => b.worldToLocalMatrix * filter.transform.localToWorldMatrix).ToArray();
                mesh.SetUVs(2, chart);
                string meshPath = Generated + id + "_" + part + ".asset";
                var old = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (old)
                {
                    EditorUtility.CopySerialized(mesh, old);
                    EditorUtility.SetDirty(old);
                    UnityEngine.Object.DestroyImmediate(mesh);
                    mesh = old;
                }
                else AssetDatabase.CreateAsset(mesh, meshPath);
                var materials = renderer.sharedMaterials;
                var shadow = renderer.shadowCastingMode;
                var receive = renderer.receiveShadows;
                var go = filter.gameObject;
                UnityEngine.Object.DestroyImmediate(renderer);
                UnityEngine.Object.DestroyImmediate(filter);
                var skin = go.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = mesh;
                skin.sharedMaterials = materials;
                skin.rootBone = root.transform;
                skin.bones = bones;
                skin.quality = SkinQuality.Bone4;
                skin.shadowCastingMode = shadow;
                skin.receiveShadows = receive;
                var bounds = mesh.bounds; bounds.Expand(.10f); skin.localBounds = bounds;
                if (body) cloth.Add(skin);
            }
            if (cloth.Count == 0) throw new InvalidDataException(id + " has no body fabric target");
            var adapter = root.AddComponent<StarRailWardrobeActor>();
            adapter.characterId = id;
            adapter.chest = chest;
            adapter.head = head;
            adapter.fabricRenderers = cloth.ToArray();
            adapter.fabricShader = AssetDatabase.LoadAssetAtPath<Shader>(Root + "Shaders/Actor/ToonFabric.shader");
            PrefabUtility.SaveAsPrefabAsset(root, Catalog + "Adapted/" + id + ".prefab");
            Debug.Log("STAR_RAIL_BAKE " + id + " skinned parts=" + filters.Length + " height=" + height);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [MenuItem("Tools/Silk and Shade/Validate local Star Rail wardrobe")]
    public static void Validate()
    {
        foreach (string id in Ids)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Catalog + "Adapted/" + id + ".prefab");
            if (!prefab) throw new InvalidDataException("Missing adapted prefab " + id);
            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var adapter = instance.GetComponent<StarRailWardrobeActor>();
                var skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>();
                if (!adapter || !adapter.chest || !adapter.head || !adapter.fabricShader || ShaderUtil.ShaderHasError(adapter.fabricShader) || skins.Length < 5)
                    throw new InvalidDataException(id + " rig invalid");
                foreach (var skin in skins)
                {
                    if (skin.bones.Length != 3 || skin.sharedMesh.bindposes.Length != 3 ||
                        skin.sharedMesh.vertexCount != skin.sharedMesh.boneWeights.Length)
                        throw new InvalidDataException(id + " invalid bone binding " + skin.name);
                    foreach (var w in skin.sharedMesh.boneWeights)
                        if (Mathf.Abs(w.weight0 + w.weight1 + w.weight2 + w.weight3 - 1) > .001f)
                            throw new InvalidDataException(id + " invalid skin weights");
                    foreach (var mat in skin.sharedMaterials)
                        if (!mat || !mat.shader || ShaderUtil.ShaderHasError(mat.shader))
                            throw new InvalidDataException(id + " invalid shader " + skin.name);
                }
                if (adapter.Styles.Length == 0) throw new InvalidDataException("Wardrobe presets missing");
                adapter.SelectStyle(0);
                var block = new MaterialPropertyBlock();
                adapter.fabricRenderers[0].GetPropertyBlock(block);
                if (block.GetVector("_SRFabricParams").x != 1) throw new InvalidDataException("Style binding failed");
                adapter.SelectStyle(-1);
                adapter.fabricRenderers[0].GetPropertyBlock(block);
                if (block.GetVector("_SRFabricParams").x != 0) throw new InvalidDataException("Style reset failed");
                Quaternion initial = adapter.chest.localRotation;
                for (int frame = 0; frame < 30; frame++) adapter.Tick(.05f);
                if (Quaternion.Angle(initial, adapter.chest.localRotation) <= .001f)
                    throw new InvalidDataException("Idle did not move");
                adapter.ToggleIdle();
                if (Quaternion.Angle(adapter.chest.localRotation, Quaternion.identity) > .001f)
                    throw new InvalidDataException("Rest pose did not reset");
                Debug.Log("STAR_RAIL_VALIDATE PASS " + id + " parts=" + skins.Length + " styles=" + adapter.Styles.Length);
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }
    }
}
