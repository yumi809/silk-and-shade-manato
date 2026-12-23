using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class WardrobeMaterialAudit
{
    static void Check(Material material, string slot, bool color, string expected = null)
    {
        var tex = material.GetTexture(slot);
        if (!tex || (expected != null && tex.name != expected))
            throw new InvalidDataException(material.name + " has an invalid " + slot);
        var path = AssetDatabase.GetAssetPath(tex);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer || importer.sRGBTexture != color)
            throw new InvalidDataException("Incorrect color space for " + path + " in " + slot);
        Debug.Log($"MAP {material.name} {slot} = {path} sRGB={color}");
    }

    [MenuItem("Tools/Silk and Shade/Audit character maps")]
    public static void Run()
    {
        foreach (var id in new[] { "YaeMiko", "HuangQuan", "JinLiu" })
        {
            var prefab = Resources.Load<GameObject>("StarRail/Adapted/" + id);
            if (!prefab) throw new InvalidDataException("Missing wardrobe actor " + id);
            var seen = new HashSet<Material>();
            foreach (var renderer in prefab.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!renderer.enabled) continue;
                foreach (var material in renderer.sharedMaterials)
                {
                    if (!material || !material.shader || material.shader.name == "Hidden/InternalErrorShader")
                        throw new InvalidDataException($"Missing material on {id}/{renderer.name}");
                    if (!seen.Add(material)) continue;
                    if (id == "YaeMiko")
                    {
                        if (material.name == "Yae_Face")
                        {
                            Check(material, "_MainTex", true, "Face_Diffuse");
                            Check(material, "_LightMapTex", false, "FaceMap");
                            Check(material, "_FaceMapTex", false, "Face_LightMap");
                            continue;
                        }
                        var part = material.name == "Yae_Hair" ? "Hair" : "Body";
                        Check(material, "_MainTex", true, part + "_Diffuse");
                        Check(material, "_LightMapTex", false, part + "_LightMap");
                        Check(material, "_MTMap", false, "MetalMap");
                        Check(material, "_PackedShadowRampTex", true, part + "_Ramp");
                    }
                    else
                    {
                        // The brow overlay and second face pass use no textures.
                        if (material.name == "Face2" || (id == "HuangQuan" && material.name == "Eye")) continue;
                        Check(material, "_BaseMap", true);
                        if (material.name == "Face") Check(material, "_FaceMap", false);
                        else
                        {
                            Check(material, "_LightMap", false);
                            Check(material, "_DiffuseRampMultiTex", true);
                            Check(material, "_DiffuseCoolRampMultiTex", true);
                        }
                    }
                }
            }
            if (seen.Count < 4) throw new InvalidDataException("Incomplete materials for " + id);
            Debug.Log($"WARDROBE_MAPS PASS {id} materials={seen.Count}");
        }
    }
}
