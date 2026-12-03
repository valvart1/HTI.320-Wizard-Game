using UnityEditor;
using UnityEngine;

/// <summary>
/// The temple's own materials (Assets/Quest/Materials/Level/M_Q*.mat): stone, rock and wood with the level's
/// shader Quest/Surface, bronze and crystal, and the glows. The rest is the arena's (M_Iron, M_Wax, M_Coals,
/// M_ClothDark, M_Statue, M_Flame, M_FxHalo, ...).
/// Materials are overwritten in place, so references from the scene stay valid.
/// </summary>
public static partial class QuestLevelMaterials
{
    public static readonly string Folder = QuestPaths.Folder("Materials", "Level");

    // The colours of the temple's two kinds of magic (the lamps' colours are QuestLevelLightAssets').
    public const int CrystalTeal = 0x9FFFE8, BarrierViolet = 0xB98CFF;

    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        Surfaces();
        Glows();
        Story();
        Act2Materials();
        Act3Materials();
        AssetDatabase.SaveAssets();
    }

    // Acts II and III's own materials (QuestLevelMaterials.Act2.cs, .Act3.cs; partial methods).
    static partial void Act2Materials();
    static partial void Act3Materials();

    public static Material Load(string name)
    {
        return ArenaEditorUtil.Load<Material>(Folder + "/" + name + ".mat");
    }

    // ------------------------------------------------------------------ lit surfaces

    /// <summary>
    /// Stone, rock and wood wear the level's own shader Quest/Surface: the mesh generators give every stone
    /// its own shade and bake the creases into the vertex colours, and a slow noise hides the texture's repeat.
    /// </summary>
    private static void Surfaces()
    {
        // Cut stone: walls, pillars, kerbs, plinths, the dais. The photo is a strong honey sandstone; the
        // meshes' vertex colours turn it pale (the path, the kerb), cool grey (corridor) or blue-black (sanctum).
        Surface("M_QBlocks", "worn_rock_natural_01", Color.white, 1.5f, 0.45f, 1.3f, 9f, 0.22f, new Color(0.84f, 0.9f, 1f), 4.1f, 0.45f, 0.6f);
        // Flagstones: a dark mottled stone, a little smoother (worn by feet), with warmer patches.
        Surface("M_QFlag", "plastered_stone_wall", Color.white, 2.4f, 0.7f, 1.2f, 7f, 0.28f, new Color(1f, 0.9f, 0.76f), 3.7f, 0.4f, 0.4f);
        // Cave rock: a warm sandstone photo pulled toward cold grey. The pit's walls are the same rock, darkened
        // with depth by their vertex colours: the braziers above must not light them like a wall.
        // A strong fine layer: the player stands on this rock and looks down at it.
        Surface("M_QRock", "rock_face_03", ArenaEditorUtil.Hex(0x8E96A8), 1f, 0.5f, 1.4f, 11f, 0.3f, new Color(0.78f, 0.9f, 0.96f), 5.3f, 0.8f, 0.5f);
        // Weathered oak: the plank, the old bridge's remains, posts and beams (those darker, by vertex colour).
        Surface("M_QPlank", "wood_planks", ArenaEditorUtil.Hex(0xCDBFA8), 1.1f, 0.45f, 1.7f, 5f, 0.14f, Color.white);

        // Old bronze: the lantern, the crystal's cradle, rune bands and the inlaid line in the floor.
        // Only half metal, so it still shows in plain moonlight.
        Plain("M_QBronze", 0x9C875E, 0.55f, 0.6f);
        // The crystals before the effects part gives the big one its own shader; the wall crystals keep this.
        Plain("M_QCrystal", 0x46566E, 0f, 0.92f);
        // Small wild crystals in the pit's rock that still hold a little light.
        Material ember = Plain("M_QGlowCrystal", 0x1C3A3A, 0f, 0.9f);
        ember.SetColor("_EmissionColor", ArenaEditorUtil.HexHdr(CrystalTeal, 0.45f));
        ember.EnableKeyword("_EMISSION");
        ember.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(ember);
    }

    private static Material Create(string name, string shaderName)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null) throw new System.InvalidOperationException("[QuestLevel] Shader not found: " + shaderName);
        return ArenaEditorUtil.SaveAsset(new Material(shader) { name = name }, Folder + "/" + name + ".mat");
    }

    /// <summary>
    /// A Quest/Surface material from one of the level's Poly Haven sets. brightness lifts a dark photo;
    /// macroScale, macroContrast and macroTint set the slow variation that hides the texture's repeat.
    /// detailScale and detailStrength lay the normal map on a second time, that many times smaller (0 = none);
    /// cavity darkens the photo's joints and hollows. It never mirrors the reflection cubemap: the temple has no sky, rough stone would only turn grey.
    /// </summary>
    private static Material Surface(string name, string set, Color tint, float brightness, float smoothness, float normalScale,
                                    float macroScale, float macroContrast, Color macroTint,
                                    float detailScale = 0f, float detailStrength = 0f, float cavity = 0f)
    {
        Material m = Create(name, "Quest/Surface");
        m.SetTexture("_BaseMap", QuestLevelTextures.Diffuse(set));
        m.SetTexture("_BumpMap", QuestLevelTextures.Normal(set));
        m.SetTexture("_MaskMap", QuestLevelTextures.Mask(set));
        m.SetTexture("_NoiseTex", ArenaMaterialGen.Generated("T_Noise"));
        m.SetColor("_BaseColor", tint);
        m.SetFloat("_Brightness", brightness);
        m.SetFloat("_Smoothness", smoothness);       // multiplies the map's smoothness
        m.SetFloat("_BumpScale", normalScale);
        m.SetFloat("_MacroScale", macroScale);
        m.SetFloat("_MacroContrast", macroContrast);
        m.SetColor("_MacroTint", macroTint);
        m.SetFloat("_DetailScale", detailScale);
        m.SetFloat("_DetailStrength", detailStrength);
        m.SetFloat("_Cavity", cavity);
        m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material Plain(string name, int color, float metallic, float smoothness)
    {
        Material m = Create(name, "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", ArenaEditorUtil.Hex(color));
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ glows (the arena's effect shaders)

    private static void Glows()
    {
        // The barrier until the effects part replaces it with its own shader (Quest/Barrier).
        Material barrier = Additive("M_QBarrierPlaceholder", ArenaMaterialGen.Generated("T_Noise"), ArenaEditorUtil.HexHdr(BarrierViolet, 0.22f), 0.6f);
        barrier.SetVector("_Scroll", new Vector4(0.01f, 0.03f, 0f, 0f));

        // Runes cut into the barrier's arch stones.
        Additive("M_QRunes", ArenaMaterialGen.Generated("T_RuneAtlas"), ArenaEditorUtil.HexHdr(BarrierViolet, 1.3f), 0f);

        // What shines once the crystal is restored (QuestLevel.restoredGlows: the effects scale _Color from 0).
        // The rune ring is a flat ring of mesh; its texture is laid out from above, hence the offset to the middle.
        Material ring = Additive("M_QRuneRing", ArenaMaterialGen.Generated("T_RuneRingB"), ArenaEditorUtil.HexHdr(CrystalTeal, 2.2f), 0f);
        ring.SetTextureOffset("_MainTex", new Vector2(0.5f, 0.5f));
        Additive("M_QSigil", ArenaMaterialGen.Generated("T_RuneRingA"), ArenaEditorUtil.HexHdr(CrystalTeal, 1.4f), 0f);
        Additive("M_QChannel", ArenaMaterialGen.Generated("T_Ribbon"), ArenaEditorUtil.HexHdr(CrystalTeal, 2.4f), 0f);
        Additive("M_QDaisRunes", ArenaMaterialGen.Generated("T_RuneAtlas"), ArenaEditorUtil.HexHdr(CrystalTeal, 1.6f), 0f);
        Additive("M_QCrystalGlow", ArenaMaterialGen.Generated("T_Glow"), ArenaEditorUtil.HexHdr(CrystalTeal, 0.8f), 0f);
    }

    // ------------------------------------------------------------------ the dragon storyline's parts of Act I

    /// <summary>The code door's and the young dragon's materials (QUEST-SPEC-ACTS-2-3.md 8.3).</summary>
    private static void Story()
    {
        // The fireball target's core: a small glowing ember (QuestTarget.visuals). FX builds the real fire under Body.
        Material core = Plain("M_QFireballCore", 0x1A0700, 0f, 0.2f);
        core.SetColor("_EmissionColor", ArenaEditorUtil.HexHdr(0xFF6A1A, 3.5f));
        core.EnableKeyword("_EMISSION");
        core.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(core);
        // The code numerals' cards as LEVEL leaves them: additive black, so nothing shows until FX gives them
        // its own material and draws the run's digits (QuestCodeDoorFx).
        Additive("M_QCodeNumeral", ArenaMaterialGen.Generated("T_Glow"), Color.black, 0f);
        // For the level tour only: the four numerals "4721" burning amber-white, one card each, so the tour shot
        // hall-door-code shows what the player will read. Never used in the game.
        Texture2D digits = CodeTourTexture();
        for (int i = 0; i < 4; i++)
        {
            Material m = Additive("M_QCodeTour" + (i + 1), digits, ArenaEditorUtil.HexHdr(0xFFC982, 2.2f), 0f);
            m.SetTextureScale("_MainTex", new Vector2(0.25f, 1f));
            m.SetTextureOffset("_MainTex", new Vector2(i * 0.25f, 0f));
        }
    }

    /// <summary>
    /// "4721" in four cells of a 512 x 192 texture, drawn as glowing strokes (a soft halo round a bright core):
    /// the level tour's stand-in for FX's numerals. Saved as an asset beside the materials.
    /// </summary>
    private static Texture2D CodeTourTexture()
    {
        // The digits as strokes in a cell of 0..1 (x right, y up), a plain hand like the runes on the walls.
        var strokes = new System.Collections.Generic.Dictionary<char, Vector2[]>
        {
            { '4', new[] { new Vector2(0.66f, 0.04f), new Vector2(0.66f, 0.96f), new Vector2(0.16f, 0.32f), new Vector2(0.86f, 0.32f) } },
            { '7', new[] { new Vector2(0.16f, 0.94f), new Vector2(0.84f, 0.94f), new Vector2(0.42f, 0.04f) } },
            { '2', new[] { new Vector2(0.18f, 0.74f), new Vector2(0.32f, 0.92f), new Vector2(0.62f, 0.95f), new Vector2(0.82f, 0.78f),
                           new Vector2(0.78f, 0.56f), new Vector2(0.18f, 0.06f), new Vector2(0.86f, 0.06f) } },
            { '1', new[] { new Vector2(0.3f, 0.78f), new Vector2(0.52f, 0.95f), new Vector2(0.52f, 0.05f) } },
        };
        const int cell = 128, height = 192;
        const string code = "4721";
        var pixels = new Color32[cell * 4 * height];
        for (int c = 0; c < 4; c++)
        {
            Vector2[] line = strokes[code[c]];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < cell; x++)
                {
                    // The cell is 128 x 192 pixels for a card of 0.3 x 0.45 m: the digit fills 80 % of it.
                    var p = new Vector2((x + 0.5f) / cell, (y + 0.5f) / height);
                    p = new Vector2((p.x - 0.1f) / 0.8f, (p.y - 0.1f) / 0.8f);
                    float d = float.MaxValue;
                    for (int i = 0; i + 1 < line.Length; i++)
                    {
                        Vector2 a = line[i], b = line[i + 1], ab = b - a;
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                        Vector2 q = a + ab * t - p;
                        d = Mathf.Min(d, new Vector2(q.x * 0.66f, q.y).magnitude);     // a cell is taller than wide
                    }
                    float edge = Mathf.Clamp01((d - 0.045f) / 0.02f);
                    float core = 1f - edge * edge * (3f - 2f * edge), halo = Mathf.Exp(-d * d / 0.012f) * 0.35f;
                    byte v = (byte)Mathf.Clamp(Mathf.RoundToInt((core + halo) * 255f), 0, 255);
                    pixels[y * cell * 4 + c * cell + x] = new Color32(v, v, v, v);
                }
        }
        var texture = new Texture2D(cell * 4, height, TextureFormat.RGBA32, true) { name = "T_QCodeTour", wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        return ArenaEditorUtil.SaveAsset(texture, QuestLevelTextures.Folder + "/T_QCodeTour.asset");
    }

    private static Material Additive(string name, Texture texture, Color hdrTint, float softFade)
    {
        Material m = Create(name, "Arena/FX/Additive");
        m.SetTexture("_MainTex", texture);
        m.SetColor("_Color", hdrTint);
        m.SetFloat("_SoftFade", softFade);
        EditorUtility.SetDirty(m);
        return m;
    }
}
