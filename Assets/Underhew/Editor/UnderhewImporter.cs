using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Maps Underhew FBX materials onto URP Lit so the sampler is not pink in this project.
/// Colourway stays ochre (the texture the FBX files ship with). Swap _BaseMap to
/// underhew-palette-slate or underhew-palette-basalt to change the kit colourway.
/// </summary>
public class UnderhewImporter : AssetPostprocessor
{
    const string ModelRoot = "Assets/Underhew/Models/";
    const string PalettePath = "Assets/Underhew/Materials/underhew_palette.mat";
    const string GlowPath = "Assets/Underhew/Materials/underhew_glow.mat";
    const string TexturePath = "Assets/Underhew/Models/underhew-palette-ochre.png";

    static bool s_Busy;

    void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').StartsWith(ModelRoot))
            return;
        if (!assetPath.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase))
            return;

        var importer = (TextureImporter)assetImporter;
        importer.sRGBTexture = true;
        importer.mipmapEnabled = true;
        importer.maxTextureSize = 1024;
        importer.textureCompression = TextureImporterCompression.Compressed;
    }

    void OnPreprocessModel()
    {
        var path = assetPath.Replace('\\', '/');
        if (!path.StartsWith(ModelRoot) || !path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
            return;

        var importer = (ModelImporter)assetImporter;
        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.bakeAxisConversion = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;
        importer.materialSearch = ModelImporterMaterialSearch.Everywhere;
        importer.animationType = ModelImporterAnimationType.None;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;

        Remap(importer, "underhew_palette", PalettePath);
        Remap(importer, "underhew_glow", GlowPath);
    }

    static void Remap(ModelImporter importer, string materialName, string assetPath)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (material == null)
            return;
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), materialName), material);
    }

    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (s_Busy)
            return;

        bool touched = false;
        foreach (var path in imported)
        {
            if (path.Replace('\\', '/').StartsWith("Assets/Underhew/"))
            {
                touched = true;
                break;
            }
        }
        if (!touched)
            return;

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        if (tex == null)
            return;

        s_Busy = true;
        try
        {
            if (!EnsureMaterials(tex))
                return;

            foreach (var fbx in Directory.GetFiles(ModelRoot, "*.fbx"))
                AssetDatabase.ImportAsset(fbx.Replace('\\', '/'), ImportAssetOptions.ForceUpdate);
        }
        finally
        {
            s_Busy = false;
        }
    }

    static bool EnsureMaterials(Texture2D tex)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            return false;

        Directory.CreateDirectory("Assets/Underhew/Materials");
        bool created = false;

        if (AssetDatabase.LoadAssetAtPath<Material>(PalettePath) == null)
        {
            var mat = new Material(shader) { name = "underhew_palette" };
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.15f);
            mat.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(mat, PalettePath);
            created = true;
        }

        if (AssetDatabase.LoadAssetAtPath<Material>(GlowPath) == null)
        {
            var mat = new Material(shader) { name = "underhew_glow" };
            mat.SetTexture("_BaseMap", tex);
            mat.SetTexture("_EmissionMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetColor("_EmissionColor", Color.white);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            mat.SetFloat("_Smoothness", 0.35f);
            mat.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(mat, GlowPath);
            created = true;
        }

        if (created)
            AssetDatabase.SaveAssets();
        return created;
    }
}
