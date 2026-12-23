using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Turns the exported Random Play interior (tools/blender/export_random_play.py,
// kept in Assets/AssetsRaw/RandomPlay, never committed) into a prefab under a
// Resources folder, with URP materials built from materials.json: the scene's
// own "ZZZ Shader" node groups cannot travel through FBX.
public static class RandomPlayImport
{
    const string Root = "Assets/AssetsRaw/RandomPlay";
    const string Fbx = Root + "/RandomPlay.fbx";
    const string MatDir = Root + "/Materials";
    const string PrefabPath = Root + "/Resources/RandomPlay.prefab";

    [System.Serializable] class Entry { public string name, @base, emission; public bool alpha; public float[] color; }

    [MenuItem("Tools/Random Play/Build prefab")]
    public static void Build()
    {
        if (!File.Exists(Fbx)) { Debug.LogWarning("RANDOMPLAY no fbx at " + Fbx); return; }
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
        AssetDatabase.Refresh();

        var json = File.ReadAllText(Root + "/materials.json");
        var entries = ParseMaterials(json);
        var shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        var made = new Dictionary<string, Material>();
        foreach (var e in entries)
        {
            string safe = string.Join("_", e.name.Split(Path.GetInvalidFileNameChars()));
            string path = MatDir + "/" + safe + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            var tex = e.@base != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + e.@base) : null;
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", tex ? Color.white : (e.color != null && e.color.Length >= 3 ? new Color(e.color[0], e.color[1], e.color[2]) : Color.gray));
            m.SetFloat("_Smoothness", .1f);
            m.SetFloat("_Cull", 0);
            if (e.alpha)
            {
                m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", .5f); m.EnableKeyword("_ALPHATEST_ON");
            }
            else { m.SetFloat("_AlphaClip", 0); m.DisableKeyword("_ALPHATEST_ON"); }
            var emis = e.emission != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + e.emission) : null;
            if (emis)
            {
                m.SetTexture("_EmissionMap", emis); m.SetColor("_EmissionColor", Color.white * .9f); m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(m);
            made[e.name] = m;
        }

        var importer = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        importer.globalScale = 1;
        importer.importCameras = false; importer.importLights = false;
        importer.importAnimation = false; importer.animationType = ModelImporterAnimationType.None;
        importer.isReadable = true;     // raycasts for placing the actor
        importer.addCollider = true;
        importer.importNormals = ModelImporterNormals.Import;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (var pair in made)
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
        importer.SaveAndReimport();

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        int missing = 0;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // the set never shades him
            r.receiveShadows = true;
            foreach (var sm in r.sharedMaterials) if (!sm || !made.ContainsValue(sm)) missing++;
        }
        PrefabUtility.SaveAsPrefabAsset(inst, PrefabPath);
        var b = Bounds(inst);
        Object.DestroyImmediate(inst);
        AssetDatabase.SaveAssets();
        Debug.Log($"RANDOMPLAY built {made.Count} materials, unmapped slots {missing}, bounds {b.min} .. {b.max}");
        Report();
    }

    // Where the useful pieces are, in prefab space.
    [MenuItem("Tools/Random Play/Report")]
    public static void Report()
    {
        var prefab = Resources.Load<GameObject>("RandomPlay");
        if (!prefab) { Debug.LogWarning("RANDOMPLAY no prefab"); return; }
        foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            if (r.name.Contains("bed") || r.name.Contains("Upper Floor") || r.name.Contains("Main Inner") || r.name.Contains("Carpet"))
                Debug.Log($"RANDOMPLAY part {r.name} {r.bounds.min} .. {r.bounds.max}");
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs.Length > 0 ? rs[0].bounds : new Bounds();
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // materials.json is a dictionary keyed by material name; JsonUtility cannot
    // read that, so walk it by hand (flat objects, no nesting beyond arrays).
    static List<Entry> ParseMaterials(string json)
    {
        var list = new List<Entry>();
        int i = json.IndexOf('{') + 1;
        while (true)
        {
            int keyStart = json.IndexOf('"', i);
            if (keyStart < 0) break;
            int keyEnd = keyStart + 1;
            while (json[keyEnd] != '"' || json[keyEnd - 1] == '\\') keyEnd++;
            string key = System.Text.RegularExpressions.Regex.Unescape(json.Substring(keyStart + 1, keyEnd - keyStart - 1));
            int objStart = json.IndexOf('{', keyEnd);
            int objEnd = json.IndexOf('}', objStart);
            var e = JsonUtility.FromJson<Entry>(json.Substring(objStart, objEnd - objStart + 1));
            e.name = key;
            list.Add(e);
            i = objEnd + 1;
        }
        return list;
    }
}
