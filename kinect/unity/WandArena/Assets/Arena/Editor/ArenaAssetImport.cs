using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Step 4 of the build: import settings for the downloaded Poly Haven assets (CC0, see CREDITS.md).
/// Menu "Wand Arena/4 Import Assets" or -executeMethod ArenaAssetImport.Run.
///  - diff = colour (sRGB), nor_gl = normal map
///  - arm (R ambient occlusion, G roughness, B metallic) is repacked into the layout URP/Lit reads from one
///    texture: R metallic, G occlusion, A smoothness (= 1 - roughness). Saved next to it as *_mask.png.
///  - models: no materials or animation from the FBX (ArenaMaterialGen makes the materials).
/// </summary>
public static class ArenaAssetImport
{
    public const string TextureFolder = ArenaEditorUtil.Root + "/Textures/PolyHaven";
    public const string ModelFolder = ArenaEditorUtil.Root + "/Models/PolyHaven";

    // id, resolution suffix, anisotropic level
    private static readonly (string id, string res, int aniso)[] TextureSets =
    {
        ("granite_tile", "2k", 8), ("marble_01", "2k", 4), ("medieval_blocks_03", "1k", 2),
        ("castle_wall_slates", "1k", 2), ("dark_wood", "1k", 1), ("rough_linen", "1k", 1),
    };

    public static readonly string[] Models =
    {
        "marble_bust_01", "gothic_statue", "wooden_candlestick", "antique_ceramic_vase_01", "wooden_crate_01",
    };

    [MenuItem("Wand Arena/4 Import Assets")]
    public static void Run()
    {
        foreach ((string id, string res, int aniso) in TextureSets) ImportSet(TextureFolder, id, res, aniso);
        foreach (string id in Models)
        {
            ImportSet(ModelFolder, id, "1k", 1);
            ImportModel(ModelFolder + "/" + id + "_1k.fbx");
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[ArenaAssetImport] Configured " + TextureSets.Length + " texture sets and " + Models.Length + " models.");
    }

    public static Texture2D Diffuse(string folder, string id, string res) => ArenaEditorUtil.Load<Texture2D>(folder + "/" + id + "_diff_" + res + ".jpg");
    public static Texture2D Normal(string folder, string id, string res) => ArenaEditorUtil.Load<Texture2D>(folder + "/" + id + "_nor_gl_" + res + ".jpg");
    public static Texture2D Mask(string folder, string id, string res) => ArenaEditorUtil.Load<Texture2D>(folder + "/" + id + "_mask_" + res + ".png");

    private static void ImportSet(string folder, string id, string res, int aniso)
    {
        string prefix = folder + "/" + id;
        Configure(prefix + "_diff_" + res + ".jpg", TextureImporterType.Default, true, aniso, false);
        Configure(prefix + "_nor_gl_" + res + ".jpg", TextureImporterType.NormalMap, false, aniso, false);

        string arm = prefix + "_arm_" + res + ".jpg", mask = prefix + "_mask_" + res + ".png";
        if (!File.Exists(mask) || File.GetLastWriteTimeUtc(mask) < File.GetLastWriteTimeUtc(arm)) Repack(arm, mask);
        AssetDatabase.ImportAsset(mask);
        Configure(mask, TextureImporterType.Default, false, aniso, true);
    }

    private static void Configure(string path, TextureImporterType type, bool srgb, int aniso, bool alpha)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) throw new FileNotFoundException("[ArenaAssetImport] Missing texture " + path);
        importer.textureType = type;
        if (type == TextureImporterType.Default) importer.sRGBTexture = srgb;
        importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        importer.alphaIsTransparency = false;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.mipmapEnabled = true;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = aniso;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Compressed;
        importer.SaveAndReimport();
    }

    private static void Repack(string armPath, string maskPath)
    {
        var arm = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        if (!arm.LoadImage(File.ReadAllBytes(armPath))) throw new IOException("[ArenaAssetImport] Cannot read " + armPath);
        Color32[] pixels = arm.GetPixels32();
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 p = pixels[i];   // r = occlusion, g = roughness, b = metallic
            pixels[i] = new Color32(p.b, p.r, 0, (byte)(255 - p.g));
        }
        var mask = new Texture2D(arm.width, arm.height, TextureFormat.RGBA32, false, true);
        mask.SetPixels32(pixels);
        File.WriteAllBytes(maskPath, mask.EncodeToPNG());
        Object.DestroyImmediate(arm);
        Object.DestroyImmediate(mask);
    }

    private static void ImportModel(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) throw new FileNotFoundException("[ArenaAssetImport] Missing model " + path);
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.importAnimation = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importBlendShapes = false;
        importer.isReadable = false;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.SaveAndReimport();
    }
}
