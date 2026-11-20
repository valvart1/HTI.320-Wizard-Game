using UnityEditor;
using UnityEngine;
using WandArena;

/// <summary>
/// Step 5 of the build: every material, saved under Assets/Arena/Materials, plus the ArenaAssets and
/// SpellPalette assets. Menu "Wand Arena/5 Generate Materials" or -executeMethod ArenaMaterialGen.Run.
/// Materials are overwritten in place, so references from the scene stay valid.
/// </summary>
public static class ArenaMaterialGen
{
    public const string Folder = ArenaEditorUtil.Root + "/Materials";
    public const string AssetsPath = ArenaProjectSetup.SettingsFolder + "/ArenaAssets.asset";
    public const string PalettePath = ArenaProjectSetup.SettingsFolder + "/SpellPalette.asset";

    private const string Tex = ArenaAssetImport.TextureFolder;
    private const string Mod = ArenaAssetImport.ModelFolder;

    [MenuItem("Wand Arena/5 Generate Materials")]
    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        Surfaces();
        Effects();
        Assets();
        AssetDatabase.SaveAssets();
        Debug.Log("[ArenaMaterialGen] Generated the materials in " + Folder);
    }

    public static Material Load(string name)
    {
        return ArenaEditorUtil.Load<Material>(Folder + "/" + name + ".mat");
    }

    public static Texture2D Generated(string name)
    {
        return ArenaEditorUtil.Load<Texture2D>(ArenaTextureGen.Folder + "/" + name + ".png");
    }

    // ------------------------------------------------------------------ lit surfaces (URP/Lit)

    private static void Surfaces()
    {
        // The floor: dark polished granite. Environment reflections are off because the planar
        // reflection overlay (M_FloorReflection) supplies the mirror image.
        Material floor = Lit("M_Floor", Tex, "granite_tile", "2k", 0x5A616E, 0.9f, 0.6f);
        floor.SetFloat("_EnvironmentReflections", 0f);
        floor.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");

        Lit("M_Marble", Tex, "marble_01", "2k", 0x8A93A6, 0.8f, 1f);
        Lit("M_Stone", Tex, "medieval_blocks_03", "1k", 0x8C93A3, 0.55f, 1f);
        Lit("M_Slate", Tex, "castle_wall_slates", "1k", 0x6E7482, 0.5f, 1f);
        Lit("M_Wood", Tex, "dark_wood", "1k", 0xA89C94, 0.6f, 1f);
        Lit("M_WandWood", Tex, "dark_wood", "1k", 0x74665E, 0.85f, 1f);     // darker and more polished than the furniture
        Lit("M_Linen", Tex, "rough_linen", "1k", 0xE6DCC8, 0.3f, 1f);
        Lit("M_ClothDark", Tex, "rough_linen", "1k", 0x4A3F5C, 0.3f, 1f);

        Lit("M_Statue", Mod, "gothic_statue", "1k", 0x999999, 0.8f, 1f);
        Lit("M_Bust", Mod, "marble_bust_01", "1k", 0xF2F2F2, 1f, 1f);
        Lit("M_Candlestick", Mod, "wooden_candlestick", "1k", 0xFFFFFF, 1f, 1f);
        Lit("M_Vase", Mod, "antique_ceramic_vase_01", "1k", 0xFFFFFF, 1f, 1f);
        Lit("M_Crate", Mod, "wooden_crate_01", "1k", 0xFFFFFF, 1f, 1f);

        Plain("M_Brass", 0xD9A441, 1f, 0.8f);
        Plain("M_Iron", 0x2A2622, 1f, 0.45f);
        Plain("M_Parchment", 0x8F8062, 0f, 0.2f);
        Plain("M_Debris", 0xB8AFA2, 0f, 0.3f);

        // Wax glows a little from the flame above it (a cheap stand-in for subsurface scattering).
        Material wax = Plain("M_Wax", 0xE8DCC0, 0f, 0.4f);
        Emission(wax, ArenaEditorUtil.HexHdr(0xFFB060, 0.35f));
        Material coals = Plain("M_Coals", 0x1A0E08, 0f, 0.2f);
        Emission(coals, ArenaEditorUtil.HexHdr(0xFF5A14, 3.5f));
        // The wand's quartz tip: WandTip.cs animates the emission on a material instance.
        Material quartz = Plain("M_Quartz", 0xBFD4FF, 0f, 0.9f);
        Emission(quartz, ArenaEditorUtil.HexHdr(0xE6F0FF, 1.5f));
    }

    private static Material Create(string name, string shaderName)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null) throw new System.InvalidOperationException("[ArenaMaterialGen] Shader not found: " + shaderName);
        return ArenaEditorUtil.SaveAsset(new Material(shader) { name = name }, Folder + "/" + name + ".mat");
    }

    /// <summary>URP/Lit with colour, normal and packed mask maps (see ArenaAssetImport for the mask layout).</summary>
    private static Material Lit(string name, string folder, string id, string res, int tint, float smoothness, float normalScale)
    {
        Material m = Create(name, "Universal Render Pipeline/Lit");
        m.SetTexture("_BaseMap", ArenaAssetImport.Diffuse(folder, id, res));
        m.SetColor("_BaseColor", ArenaEditorUtil.Hex(tint));
        m.SetTexture("_BumpMap", ArenaAssetImport.Normal(folder, id, res));
        m.SetFloat("_BumpScale", normalScale);
        m.EnableKeyword("_NORMALMAP");
        Texture2D mask = ArenaAssetImport.Mask(folder, id, res);
        m.SetTexture("_MetallicGlossMap", mask);     // r = metallic, a = smoothness
        m.SetTexture("_OcclusionMap", mask);         // g = occlusion
        m.SetFloat("_Smoothness", smoothness);       // multiplies the map's smoothness
        m.SetFloat("_OcclusionStrength", 1f);
        m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.EnableKeyword("_OCCLUSIONMAP");
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>URP/Lit without textures.</summary>
    private static Material Plain(string name, int color, float metallic, float smoothness)
    {
        Material m = Create(name, "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", ArenaEditorUtil.Hex(color));
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static void Emission(Material m, Color hdr)
    {
        m.SetColor("_EmissionColor", hdr);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m);
    }

    // ------------------------------------------------------------------ effects (Arena/* shaders)

    private static void Effects()
    {
        Material glass = Create("M_WindowGlass", "Arena/WindowGlass");
        glass.SetTexture("_MainTex", Generated("T_WindowGlass"));
        glass.SetColor("_Color", new Color(3.5f, 3.5f, 3.5f, 1f));

        Material shaft = Create("M_LightShaft", "Arena/LightShaft");
        shaft.SetColor("_Color", ArenaEditorUtil.HexHdr(0xB5CCFF, 1f));
        // Per-slice strength and spacing follow the number of slices, so the beams keep their brightness.
        shaft.SetFloat("_Intensity", 0.03f * 16f / ArenaMeshGen.ShaftSlices);
        shaft.SetFloat("_SliceSpacing", (ArenaMeshGen.ShaftFarZ - ArenaMeshGen.ShaftNearZ) / (ArenaMeshGen.ShaftSlices - 1));

        Material reflection = Create("M_FloorReflection", "Arena/FloorReflection");
        reflection.SetTexture("_BumpMap", ArenaAssetImport.Normal(Tex, "granite_tile", "2k"));
        reflection.SetTexture("_MaskMap", ArenaAssetImport.Mask(Tex, "granite_tile", "2k"));

        Create("M_Flame", "Arena/Flame");
        Create("M_ShieldDome", "Arena/ShieldDome");
        Create("M_EnergyOverlay", "Arena/EnergyOverlay");

        Material scorch = Create("M_ScorchCrack", "Arena/Scorch");
        scorch.SetTexture("_MainTex", Generated("T_Scorch"));
        scorch.SetColor("_HotColor", ArenaEditorUtil.HexHdr(0xFF7A1E, 4f));
        Material fern = Create("M_ScorchLichtenberg", "Arena/Scorch");
        fern.SetTexture("_MainTex", Generated("T_Lichtenberg"));
        fern.SetColor("_HotColor", ArenaEditorUtil.HexHdr(0xB9A8FF, 5f));

        // Cards: texture and colour are set per card (MaterialPropertyBlock).
        Additive("M_FxCard", "T_Glow", Color.white, 0.35f);
        Additive("M_FxCardFlat", "T_Glow", Color.white, 0f);
        // Warm halos around candle clusters and washes on the walls; RoomReactions dims them with the flames.
        Additive("M_FxHalo", "T_Glow", ArenaEditorUtil.HexHdr(0xFFA24D, 0.55f), 0f);
        Additive("M_FxWash", "T_Glow", ArenaEditorUtil.HexHdr(0xFF9A45, 0.3f), 0f);
        // The glyphs on the grimoire's pages (Grimoire.cs flares them).
        Additive("M_FxInk", "T_RuneAtlas", ArenaEditorUtil.HexHdr(0x9DB8FF, 1.2f), 0f);
        // The Moonwell's rune ring (colour from RoomReactions).
        Additive("M_FxMoonwellRunes", "T_RuneRingB", ArenaEditorUtil.HexHdr(0x9DB8FF, 0.5f), 0f);
        Additive("M_FxRunes", "T_RuneAtlas", Color.white, 0f);
        // Single cards whose colour is animated by a script (wand tip streak, bolt flare, aim glint).
        Additive("M_FxStreak", "T_Streak", Color.white, 0f);
        Additive("M_FxStar", "T_Star", Color.white, 0.3f);
        Additive("M_FxAimGlint", "T_RuneRingA", Color.white, 0f);

        // Lines and trails (LineRenderer / TrailRenderer): colour from the vertex colours x this tint.
        Additive("M_FxRibbon", "T_Ribbon", new Color(3f, 3f, 3f, 1f), 0f);
        Additive("M_FxLightningCore", "T_Ribbon", new Color(12f, 12f, 12f, 1f), 0f);
        Additive("M_FxLightningHalo", "T_Ribbon", new Color(1.6f, 1.6f, 1.6f, 1f), 0.5f);
        Additive("M_FxTrail", "T_Ribbon", new Color(5f, 5f, 5f, 1f), 0.2f);

        // Particles. The vertex colour gives the hue, the tint here the HDR brightness.
        Additive("M_FxSpark", "T_Spark", new Color(5f, 5f, 5f, 1f), 0f);
        Additive("M_FxEmber", "T_Glow", new Color(4f, 4f, 4f, 1f), 0f);
        Additive("M_FxMote", "T_Glow", new Color(2.5f, 2.5f, 2.5f, 1f), 0.2f).SetFloat("_NearFade", 0.4f);
        Additive("M_FxShard", "T_Shard", new Color(3f, 3f, 3f, 1f), 0f);
        Material fire = Additive("M_FxFire", "T_SmokeAtlas", new Color(4f, 4f, 4f, 1f), 0.4f);
        fire.SetFloat("_Erode", 1f);
        fire.SetFloat("_NearFade", 0.5f);
        // Dust motes: only visible where the moon mask says a beam passes.
        Material dust = Additive("M_FxDust", "T_Glow", ArenaEditorUtil.HexHdr(0xC8DAFF, 1.6f), 0f);
        dust.SetFloat("_MoonMask", 1f);
        dust.SetFloat("_NearFade", 0.8f);

        Alpha("M_FxSmoke", "T_SmokeAtlas", new Color(0.62f, 0.64f, 0.7f, 0.6f), 1f, 0.5f, 0.8f);
        Alpha("M_FxDustPuff", "T_SmokeAtlas", new Color(0.72f, 0.68f, 0.62f, 0.4f), 1f, 0.3f, 0.8f);
        Alpha("M_FxSoot", "T_SmokeAtlas", new Color(0.09f, 0.075f, 0.07f, 0.75f), 0.3f, 0.3f, 0.6f);
        Alpha("M_FxMist", "T_SmokeAtlas", new Color(0.55f, 0.62f, 0.8f, 0.1f), 1f, 1.2f, 2f);
        Material blob = Alpha("M_BlobShadow", "T_Glow", new Color(0f, 0f, 0f, 0.62f), 0f, 0f, 0f);
        blob.renderQueue = 2890;   // after scorches, before the reflection overlay: the mirror stays on top
    }

    private static Material Additive(string name, string texture, Color hdrTint, float softFade)
    {
        Material m = Create(name, "Arena/FX/Additive");
        m.SetTexture("_MainTex", Generated(texture));
        m.SetColor("_Color", hdrTint);
        m.SetFloat("_SoftFade", softFade);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material Alpha(string name, string texture, Color tint, float lit, float softFade, float nearFade)
    {
        Material m = Create(name, "Arena/FX/Alpha");
        m.SetTexture("_MainTex", Generated(texture));
        m.SetColor("_Color", tint);
        m.SetFloat("_Lit", lit);
        m.SetFloat("_SoftFade", softFade);
        m.SetFloat("_NearFade", nearFade);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ runtime asset tables

    private static void Assets()
    {
        SpellPalette palette = AssetDatabase.LoadAssetAtPath<SpellPalette>(PalettePath);
        if (palette == null)
        {
            // Created once; afterwards it is the team's to edit (colours are not overwritten).
            palette = ScriptableObject.CreateInstance<SpellPalette>();
            AssetDatabase.CreateAsset(palette, PalettePath);
        }

        ArenaAssets assets = AssetDatabase.LoadAssetAtPath<ArenaAssets>(AssetsPath);
        if (assets == null)
        {
            assets = ScriptableObject.CreateInstance<ArenaAssets>();
            AssetDatabase.CreateAsset(assets, AssetsPath);
        }
        assets.palette = palette;
        assets.glow = Generated("T_Glow");
        assets.star = Generated("T_Star");
        assets.streak = Generated("T_Streak");
        assets.ring = Generated("T_Ring");
        assets.shard = Generated("T_Shard");
        assets.runeAtlas = Generated("T_RuneAtlas");
        assets.runeRingA = Generated("T_RuneRingA");
        assets.runeRingB = Generated("T_RuneRingB");
        assets.windowGlass = Generated("T_WindowGlass");
        assets.noise = Generated("T_Noise");
        assets.cardMaterial = Load("M_FxCard");
        assets.cardFlatMaterial = Load("M_FxCardFlat");
        assets.quad = ArenaMeshGen.Load("Quad");
        assets.floorQuad = ArenaMeshGen.Load("FloorQuad");
        EditorUtility.SetDirty(assets);
    }
}
