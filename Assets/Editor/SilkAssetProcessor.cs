using UnityEngine;
using UnityEditor;
using System.IO;

public class SilkAssetProcessor : AssetPostprocessor
{
    private const int MAX_TEXTURE_SIZE_W = 4096;
    private const int MAX_TEXTURE_SIZE = 4096;
    private const int MAX_CUBE_MAP_SIZE = 4096;

    void OnPreprocessTexture()
    {
        TextureImporter texImporter = assetImporter as TextureImporter;
        var path = assetImporter.assetPath;
        if (!path.Contains("AssetsRaw"))
        {
            return;
        }
        var fileName = Path.GetFileNameWithoutExtension(path);
        if (path.StartsWith("Assets/AssetsRaw/YaeMiko/"))
        {
            bool data = fileName.Contains("LightMap") || fileName.Contains("FaceMap") || fileName.Contains("MetalMap");
            bool ramp = fileName.Contains("Ramp");
            bool portrait = path.Contains("/Portraits/");
            texImporter.sRGBTexture = !data;
            texImporter.mipmapEnabled = !ramp && !fileName.Contains("FaceMap") && fileName != "Face_LightMap" && !portrait;
            texImporter.wrapMode = ramp || portrait ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            texImporter.npotScale = TextureImporterNPOTScale.None;
            texImporter.textureCompression = TextureImporterCompression.Uncompressed;
            texImporter.maxTextureSize = portrait ? 256 : 2048;
            texImporter.alphaIsTransparency = portrait;
            texImporter.isReadable = false;
            return;
        }
        if (path.StartsWith("Assets/AssetsRaw/StarRail/"))
        {
            if (path.Contains("/Portraits/"))
            {
                texImporter.mipmapEnabled = false;
                texImporter.alphaIsTransparency = true;
                texImporter.wrapMode = TextureWrapMode.Clamp;
                texImporter.textureCompression = TextureImporterCompression.Uncompressed;
                texImporter.maxTextureSize = 256;
                return;
            }
            // Source Star Rail uses no mipmaps for its captured character and stage maps.
            if (!path.Contains("CommonRaw")) return;
            if (fileName.Contains("Ramp"))
            {
                texImporter.wrapMode = TextureWrapMode.Clamp;
                texImporter.sRGBTexture = true;
            }
            if (fileName.Contains("LightMap") || fileName.Contains("FaceMap")) texImporter.sRGBTexture = false;
            if (fileName.Contains("Albedo")) texImporter.sRGBTexture = true;
            if (fileName.Contains("MaterialValuesPackLUT"))
            {
                texImporter.sRGBTexture = false;
                texImporter.wrapMode = TextureWrapMode.Clamp;
                texImporter.isReadable = true;
            }
            texImporter.mipmapEnabled = false;
            texImporter.maxTextureSize = MAX_TEXTURE_SIZE;
            texImporter.textureCompression = TextureImporterCompression.Uncompressed;
            return;
        }
        texImporter.mipmapEnabled = true;
        texImporter.mipmapFilter = TextureImporterMipFilter.BoxFilter;
        texImporter.wrapMode = TextureWrapMode.Repeat;
        // texImporter.sRGBTexture = true;

        if (fileName.Contains("Ramp"))
        {
            texImporter.npotScale = TextureImporterNPOTScale.None;
            texImporter.wrapMode = TextureWrapMode.Clamp;
            texImporter.mipmapEnabled = false;
        }
        if (fileName.Contains("LightMap"))
        {
            texImporter.npotScale = TextureImporterNPOTScale.None;
            texImporter.sRGBTexture = false;
        }
        if(fileName.Contains("FaceMap"))
        {
            texImporter.wrapMode = TextureWrapMode.Repeat;
            texImporter.sRGBTexture = false;
            texImporter.mipmapEnabled = false;
        }
        if(fileName.Contains("Lut"))
        {
            texImporter.wrapMode = TextureWrapMode.Clamp;
            texImporter.sRGBTexture = false;
            texImporter.mipmapEnabled = false;
        }

        texImporter.maxTextureSize = MAX_TEXTURE_SIZE;
        texImporter.textureCompression = TextureImporterCompression.Uncompressed;
    }

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith("Assets/AssetsRaw/")) return;
        ModelImporter modelImporter = assetImporter as ModelImporter;
        if (assetPath.StartsWith("Assets/AssetsRaw/YaeMiko/"))
        {
            modelImporter.importNormals = ModelImporterNormals.Import;
            modelImporter.importTangents = ModelImporterTangents.Import;
            modelImporter.isReadable = true;
            modelImporter.importAnimation = true;
            modelImporter.animationType = ModelImporterAnimationType.Generic;
            modelImporter.optimizeGameObjects = false;
            return;
        }
        // Male HoYoverse characters converted from the official MMD kits with
        // tools/blender/pmx_to_fbx.py: the FBX has no tangents (the stocking
        // subdivision needs them) and a Blender axis rotation on every node.
        foreach (var id in ManatoBake.Order)
        {
            if (!assetPath.StartsWith("Assets/AssetsRaw/" + id + "/")) continue;
            modelImporter.importNormals = ModelImporterNormals.Import;
            modelImporter.importTangents = ModelImporterTangents.CalculateMikk;
            modelImporter.bakeAxisConversion = true;
            modelImporter.isReadable = true;
            modelImporter.importAnimation = true;
            modelImporter.animationType = ModelImporterAnimationType.Generic;
            modelImporter.optimizeGameObjects = false;
            return;
        }
        if (assetPath.StartsWith("Assets/AssetsRaw/StarRail/"))
        {
            modelImporter.isReadable = assetPath.Contains("/CommonRaw/Actor/");
            modelImporter.importAnimation = false;
            modelImporter.importConstraints = false;
            return;
        }
        modelImporter.importTangents = ModelImporterTangents.Import;
        modelImporter.importNormals = ModelImporterNormals.Import;
        modelImporter.isReadable = assetPath.StartsWith("Assets/AssetsRaw/StarRail/CommonRaw/Actor/");
        modelImporter.importAnimation = true;
    }
}
