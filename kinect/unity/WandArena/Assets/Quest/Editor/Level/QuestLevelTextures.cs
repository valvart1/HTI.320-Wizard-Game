using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The level's textures: the import settings of the four Poly Haven sets it downloads (see
/// Assets/Quest/CREDITS.md) and the mask each of them needs. (The moon's light cookie and the light shafts
/// are painted by QuestLevelLightAssets.)
/// </summary>
public static partial class QuestLevelTextures
{
    public const string Folder = QuestPaths.Root + "/Textures/Level";
    public const string PolyHavenFolder = Folder + "/PolyHaven";

    /// <summary>The downloaded sets: id, resolution, anisotropic level.</summary>
    private static readonly (string id, string res, int aniso)[] Sets =
    {
        ("rock_face_03", "1k", 2), ("wood_planks", "1k", 4), ("worn_rock_natural_01", "1k", 4), ("plastered_stone_wall", "1k", 8),
    };

    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        foreach ((string id, string res, int aniso) in Sets) ImportSet(id, res, aniso);
    }

    // ------------------------------------------------------------------ Poly Haven sets (as ArenaAssetImport does)

    public static Texture2D Diffuse(string id) => ArenaAssetImport.Diffuse(PolyHavenFolder, id, "1k");
    public static Texture2D Normal(string id) => ArenaAssetImport.Normal(PolyHavenFolder, id, "1k");
    public static Texture2D Mask(string id) => ArenaAssetImport.Mask(PolyHavenFolder, id, "1k");

    /// <summary>diff = colour, nor_gl = normal map, arm repacked into the mask URP/Lit reads (see ArenaAssetImport).</summary>
    private static void ImportSet(string id, string res, int aniso)
    {
        string prefix = PolyHavenFolder + "/" + id;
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
        if (importer == null) throw new FileNotFoundException("[QuestLevel] Missing texture " + path + " (see Assets/Quest/CREDITS.md for the download)");
        importer.textureType = type;
        if (type == TextureImporterType.Default) importer.sRGBTexture = srgb;
        importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        importer.alphaIsTransparency = false;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.mipmapEnabled = true;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = aniso;
        importer.maxTextureSize = 1024;
        importer.textureCompression = TextureImporterCompression.Compressed;
        importer.SaveAndReimport();
    }

    /// <summary>arm (R occlusion, G roughness, B metallic) -> mask (R metallic, G occlusion, A smoothness).</summary>
    private static void Repack(string armPath, string maskPath)
    {
        var arm = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        if (!arm.LoadImage(File.ReadAllBytes(armPath))) throw new IOException("[QuestLevel] Cannot read " + armPath);
        Color32[] pixels = arm.GetPixels32();
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 p = pixels[i];
            pixels[i] = new Color32(p.b, p.r, 0, (byte)(255 - p.g));
        }
        var mask = new Texture2D(arm.width, arm.height, TextureFormat.RGBA32, false, true);
        mask.SetPixels32(pixels);
        File.WriteAllBytes(maskPath, mask.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(arm);
        UnityEngine.Object.DestroyImmediate(mask);
    }
}
