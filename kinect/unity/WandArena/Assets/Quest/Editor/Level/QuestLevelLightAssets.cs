using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The assets of the temple's light and air (QuestLevelLighting places them): the moon's cookie
/// (T_QLightMoonCookie), the materials of every halo, shaft, fog bank, dust mote and god ray (M_QLight*) and,
/// through QuestLevelLightGrade, the colour grades. Called from QuestSceneBuilder.Level.cs before the scene is
/// built. Everything is overwritten in place, so running it again is safe.
///
/// The moon. The temple has a closed roof and the moon only comes in through three openings: a slot above the
/// lantern, a crack above the plank and a skylight above the crystal. Instead of real holes and shadows (the
/// project's shadows end 18 m from the camera, so every room farther away would stand in full moonlight) the
/// openings are painted into the moon light's cookie, as the arena does with its stained glass. A cookie is a
/// slide in front of the light: where it is black there is no moon.
/// </summary>
public static partial class QuestLevelLightAssets
{
    public static readonly string TextureFolder = QuestPaths.Folder("Textures", "Level");
    public static readonly string MaterialFolder = QuestPaths.Folder("Materials", "Level");

    // The colours of light in the temple: moon, fire, the restored crystal, the glow deep in the pit.
    public const int Moon = 0x9DB8FF, Fire = 0xFF9A45, CrystalTeal = 0x9FFFE8, PitTeal = 0x3FD8C8, PitDeep = 0x0E3A40;

    // ------------------------------------------------------------------ where the moon comes in
    // The light comes from behind and above the player (60 degrees down), so the faces turned toward the
    // player are the lit ones.
    public const float MoonElevation = 60f;
    public const float MoonIntensity = 1.5f;

    /// <summary>The cookie's rectangle in the light's own frame: x = world x, v = y * cos(60) + z * sin(60).</summary>
    public const float CookieX0 = -8f, CookieX1 = 8f, CookieV0 = -2f, CookieV1 = 46f;

    // The three pools (centre x, centre v, half width, half height in cookie units) and how bright each is.
    public static readonly Vector4 PoolLantern = new Vector4(-0.9f, 4.4f, 1.35f, 1.05f);
    // The cave's pool must stay above v = CookieV(hall height 7, hall end z 12) = 13.9: lower rays would have
    // had to pass through the hall (the texture cuts it off there).
    public static readonly Vector4 PoolPlank = new Vector4(-1.5f, 14.8f, 3.3f, 0.85f);
    public static readonly Vector4 PoolCrystal = new Vector4(0f, 40.3f, 2.8f, 2.8f);
    // The crystal's skylight is the brightest; the crack over the plank is faint so the pale wood keeps its colour.
    private const float GainLantern = 0.72f, GainPlank = 0.3f, GainCrystal = 1f;
    private const float HallRoofV = 13.9f;

    /// <summary>The cookie coordinate v of a world point: all points on one moon ray share it.</summary>
    public static float CookieV(float y, float z)
    {
        return y * Mathf.Cos(MoonElevation * Mathf.Deg2Rad) + z * Mathf.Sin(MoonElevation * Mathf.Deg2Rad);
    }

    /// <summary>Unit vector along which the moonlight travels.</summary>
    public static Vector3 MoonDirection =>
        new Vector3(0f, -Mathf.Sin(MoonElevation * Mathf.Deg2Rad), Mathf.Cos(MoonElevation * Mathf.Deg2Rad));

    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(TextureFolder);
        ArenaEditorUtil.EnsureFolder(MaterialFolder);
        MoonCookie();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ImportCookie();
        Materials();
        Act2LightAssets();
        Act3LightAssets();
        QuestLevelLightGrade.Profiles();
        AssetDatabase.SaveAssets();
        Debug.Log("[QuestLevelLighting] Cookie, light materials and colour grades are ready.");
    }

    // Acts II and III's light materials and textures (QuestLevelLightAssets.Act2.cs, .Act3.cs; partial methods).
    static partial void Act2LightAssets();
    static partial void Act3LightAssets();

    public static Texture2D Cookie => ArenaEditorUtil.Load<Texture2D>(CookiePath);
    public static Material Load(string name) => ArenaEditorUtil.Load<Material>(MaterialFolder + "/" + name + ".mat");

    private static string CookiePath => TextureFolder + "/T_QLightMoonCookie.png";

    // ------------------------------------------------------------------ the moon's cookie

    private const int CookieWidth = 512, CookieHeight = 1024;       // 3 cm x 5 cm per pixel

    private static void MoonCookie()
    {
        var cookie = new ArenaRaster(CookieWidth, CookieHeight);
        cookie.Shade((u, v) =>
        {
            float x = Mathf.Lerp(CookieX0, CookieX1, u);
            float t = Mathf.Lerp(CookieV0, CookieV1, v);
            float light = Mathf.Max(Slot(x, t) * GainLantern, Mathf.Max(Crack(x, t) * GainPlank, Skylight(x, t) * GainCrystal));
            return new Color(light, light, light, 1f);
        });
        cookie.Blur(1.5f);
        // A black border, so Clamp addressing gives darkness outside the cookie.
        for (int y = 0; y < CookieHeight; y++)
            for (int x = 0; x < CookieWidth; x++)
                if (x < 4 || y < 4 || x >= CookieWidth - 4 || y >= CookieHeight - 4)
                {
                    int i = y * CookieWidth + x;
                    cookie.R[i] = cookie.G[i] = cookie.B[i] = 0f;
                }
        cookie.Save(CookiePath);
    }

    private static float Smooth(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    /// <summary>The hall's roof slot: a rounded rectangle with soft edges.</summary>
    private static float Slot(float x, float t)
    {
        const float corner = 0.45f, soft = 0.4f;
        float dx = Mathf.Max(Mathf.Abs(x - PoolLantern.x) - (PoolLantern.z - corner), 0f);
        float dy = Mathf.Max(Mathf.Abs(t - PoolLantern.y) - (PoolLantern.w - corner), 0f);
        float outside = Mathf.Sqrt(dx * dx + dy * dy) - corner;      // metres outside the shape
        return Smooth(soft * 0.5f, -soft * 0.5f, outside);
    }

    /// <summary>The cave's crack: a ragged lens, wide in the middle and pointed at both ends.</summary>
    private static float Crack(float x, float t)
    {
        float along = Mathf.Abs(x - PoolPlank.x) / PoolPlank.z;
        if (along >= 1f) return 0f;
        float ragged = 0.75f + 0.5f * ArenaRaster.ValueNoise(x * 1.7f + 40f, 3.3f, 64, 5);
        float half = PoolPlank.w * (1f - Mathf.Pow(along, 1.6f)) * ragged;
        float inside = Smooth(half, half * 0.45f, Mathf.Abs(t - PoolPlank.y));
        // Nothing from below the hall's roof line: those rays would have had to pass through the hall.
        return inside * Smooth(HallRoofV, HallRoofV + 0.3f, t);
    }

    /// <summary>
    /// The dome's skylight: a round opening with a stone grille. The middle is clear (the crystal stands in
    /// it and must be fully lit); a ring and sixteen spokes outside it throw their pattern on the floor.
    /// </summary>
    private static float Skylight(float x, float t)
    {
        float dx = x - PoolCrystal.x, dy = t - PoolCrystal.y;
        float r = Mathf.Sqrt(dx * dx + dy * dy);
        float disc = Smooth(PoolCrystal.z, PoolCrystal.z - 0.35f, r);
        if (disc <= 0f) return 0f;
        const float bar = 0.07f;                                     // half the width of a grille bar, metres
        float ring = PoolCrystal.z * 0.55f;
        float toBar = Mathf.Abs(r - ring);
        if (r > ring)
        {
            float sector = Mathf.PI / 8f;
            float angle = Mathf.Atan2(dy, dx) + sector * 0.5f;       // half a sector turned: no spoke straight above the crystal
            toBar = Mathf.Min(toBar, Mathf.Abs(Mathf.Repeat(angle + sector * 0.5f, sector) - sector * 0.5f) * r);
        }
        return disc * Mathf.Lerp(0.12f, 1f, Smooth(bar, bar + 0.05f, toBar));
    }

    private static void ImportCookie()
    {
        var importer = AssetImporter.GetAtPath(CookiePath) as TextureImporter;
        if (importer == null) throw new InvalidOperationException("[QuestLevelLighting] No importer for " + CookiePath);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Trilinear;
        importer.maxTextureSize = 1024;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    // ------------------------------------------------------------------ materials

    // Edges of a haze sheet (see Quest/Light/Haze): sides, bottom, top as a part of the card; w = 1: round.
    private static readonly Vector4 Beam = new Vector4(1f, 0.16f, 0.55f, 0f);        // a moonbeam slice: gone at the top, where it leaves the picture
    private static readonly Vector4 BeamHigh = new Vector4(1f, 0.5f, 0.4f, 0f);     // a beam that is also gone near the floor
    private static readonly Vector4 Bank = new Vector4(0.7f, 0.35f, 0.35f, 0f);      // a fog bank lying or standing in an opening
    private static readonly Vector4 Round = new Vector4(0f, 0f, 0f, 1f);

    private static void Materials()
    {
        Texture2D glow = ArenaMaterialGen.Generated("T_Glow");

        // ---- fire. RoomReactions dims these with the flames (they are in its warmGlows list).
        Additive("M_QLightHalo", glow, ArenaEditorUtil.HexHdr(0xFFA24D, 0.5f), 0f, 0f);
        // The braziers' glow: fainter, and it fades where it comes close to the camera or to stone, so it is a
        // glow in the air around the fire and not an orange disc.
        Additive("M_QLightHaloSoft", glow, ArenaEditorUtil.HexHdr(0xFFA24D, 0.28f), 0.8f, 1.5f);
        Additive("M_QLightWash", glow, ArenaEditorUtil.HexHdr(Fire, 0.26f), 0f, 0f);
        Additive("M_QLightEmber", glow, ArenaEditorUtil.HexHdr(0xFF8A3A, 5f), 0f, 0.5f);
        // Warm air behind the barrier and at the end of the corridor: the torchlight seen through the magic.
        Haze("M_QLightWarmHaze", ArenaEditorUtil.HexHdr(Fire, 0.06f), Round, new Vector3(1f, 1f, 0.5f), new Vector2(0.01f, 0.004f), 1.2f, 2.5f);
        // The last ember in the cold lantern: the one warm point of the dark hall. Always on.
        Additive("M_QLightEmberGlint", glow, ArenaEditorUtil.HexHdr(0xFF6A28, 0.9f), 0f, 0f);

        // ---- moon. A slice of each beam; the noise is stretched along the beam, so it reads as streaks.
        var streaks = new Vector3(5f, 0.05f, 0.5f);
        var beamDrift = new Vector2(0.004f, 0.002f);
        Haze("M_QLightShaft", ArenaEditorUtil.HexHdr(0xB5CCFF, 0.2f), Beam, streaks, beamDrift, 0.9f, 2.5f);
        // Fainter in the cave and with broad, soft streaks: its beam crosses half the picture and must not
        // look like fog or rain. It fades out toward the floor as well: the pit lies behind its foot, and even
        // a little haze in front of black turns the abyss grey.
        Haze("M_QLightShaftHigh", ArenaEditorUtil.HexHdr(0xB5CCFF, 0.045f), BeamHigh, new Vector3(2.5f, 0.05f, 0.3f), beamDrift, 0.9f, 2.5f);
        // A sliver of night far up the young dragon's shaft (medium, full): a faint cold glimmer that falls through
        // the dark chamber, so the hole in the corridor's vault reads as a way up and not as a black patch.
        Haze("M_QLightShaftGlimmer", ArenaEditorUtil.HexHdr(0x9FB8F0, 0.07f), BeamHigh, new Vector3(2.5f, 0.05f, 0.3f), beamDrift, 0.9f, 2.5f);
        // The skylight: the one strong beam of the temple, on the crystal.
        Haze("M_QLightShaftStrong", ArenaEditorUtil.HexHdr(0xB5CCFF, 0.3f), Beam, streaks, beamDrift, 0.9f, 2.5f);
        // Dust motes: they show wherever their particle system puts them (in the beams, a few near fire).
        Additive("M_QLightDust", glow, new Color(1.6f, 1.6f, 1.6f, 1f), 0f, 0.8f);

        // ---- air between the rooms: what lies ahead shows as a faint colour in the doorway.
        var slow = new Vector2(0.008f, 0.003f);
        Haze("M_QLightCoolHaze", ArenaEditorUtil.HexHdr(0x6F8FD8, 0.05f), Round, new Vector3(1f, 1f, 0.6f), slow, 1.2f, 2.5f);
        // Behind the dark crystal: a little cold light in the air so its outline stands off the wall.
        Haze("M_QLightBackHaze", ArenaEditorUtil.HexHdr(Moon, 0.05f), Round, new Vector3(1f, 1f, 0.4f), slow, 1.5f, 2.5f);
        // The same on the back of the two far niches, behind their dormant crystals. It lies on the wall, so
        // it must not fade where it meets geometry (soft fade 0).
        Haze("M_QLightNicheHaze", ArenaEditorUtil.HexHdr(0x7FA8E8, 0.14f), Round, new Vector3(1f, 1f, 0.4f), slow, 0f, 2.5f);

        // ---- the pit: three fog banks, darker toward the rim, and the glow that rises along the far wall.
        // Strong contrast in the noise: wisps with dark between them, so a bank does not read as a flat sheet.
        var bankNoise = new Vector3(2.2f, 1.2f, 0.95f);
        Haze("M_QLightPitFogHigh", ArenaEditorUtil.HexHdr(PitDeep, 0.32f), Bank, bankNoise, slow, 1.6f, 2.5f, 2.5f);
        Haze("M_QLightPitFogMid", ArenaEditorUtil.HexHdr(0x1E8A86, 0.14f), Bank, bankNoise, slow, 1.6f, 2.5f, 2.5f);
        Haze("M_QLightPitFogLow", ArenaEditorUtil.HexHdr(PitTeal, 0.4f), Bank, bankNoise, slow, 1.6f, 2.5f, 2.5f);
        // Mist between the banks: it carries the cold light from below, so it is not lit by the room (_Lit 0).
        Material mist = Create("M_QLightMist", "Arena/FX/Alpha");
        mist.SetTexture("_MainTex", ArenaMaterialGen.Generated("T_SmokeAtlas"));
        mist.SetColor("_Color", new Color(0.1f, 0.42f, 0.4f, 0.075f));
        mist.SetFloat("_Lit", 0f);
        mist.SetFloat("_SoftFade", 1.4f);
        mist.SetFloat("_NearFade", 2.5f);
        EditorUtility.SetDirty(mist);
        // Mist that wells up to the rim of the pit: brighter, because from the ledge it is the only part of the
        // pit's glow that the eye can reach over the near edge.
        Material rimMist = Create("M_QLightRimMist", "Arena/FX/Alpha");
        rimMist.SetTexture("_MainTex", ArenaMaterialGen.Generated("T_SmokeAtlas"));
        rimMist.SetColor("_Color", new Color(0.14f, 0.56f, 0.53f, 0.085f));
        rimMist.SetFloat("_Lit", 0f);
        rimMist.SetFloat("_SoftFade", 1.1f);
        rimMist.SetFloat("_NearFade", 2.5f);
        EditorUtility.SetDirty(rimMist);
        // The barrier's light in the corridor's air, on the player's side of it (QuestBarrierFx fades it with the wall).
        Haze("M_QLightBarrierHaze", ArenaEditorUtil.HexHdr(0xB98CFF, 0.07f), Round, new Vector3(1.4f, 1f, 0.7f), slow, 1.2f, 2f, 1.6f);
        // Seen from the ledge only its top shows: nothing at the rim, more teal the deeper the eye gets.
        Haze("M_QLightPitGlow", ArenaEditorUtil.HexHdr(PitTeal, 0.2f), new Vector4(0.6f, 0.1f, 0.62f, 0f), new Vector3(2.5f, 0.6f, 0.7f), slow, 0.6f, 2.5f, 2f);

        // ---- painted shadows (Quest/Light/Shadow darkens what is behind the card). x sides, y the end the
        //      shadow starts at, z the end it fades out at; the tint is what is left of the light in the shadow:
        //      a little, and cool, because the moon's fill still reaches it.
        Color inShadow = new Color(0.36f, 0.4f, 0.5f, 1f);
        Shadow("M_QLightShadowWedge", inShadow, new Vector4(0.45f, 0.06f, 0.75f, 0f));     // dark at the pillar's foot, gone at the wall
        Shadow("M_QLightShadowBand", inShadow, new Vector4(0.6f, 0.02f, 0.7f, 0f));       // dark at the floor, gone up the wall
        Shadow("M_QLightShadowRound", new Color(0.42f, 0.45f, 0.52f, 1f), Round);

        // ---- the restored crystal (QuestLevel.restoredGlows: the effects scale _Color up from 0).
        Material rays = Create("M_QLightRays", "Quest/Light/Rays");
        rays.SetColor("_Color", ArenaEditorUtil.HexHdr(CrystalTeal, 0.36f));
        rays.SetVector("_Shape", new Vector4(0.12f, 3f, 0f, 0f));
        EditorUtility.SetDirty(rays);
        Material caustics = Create("M_QLightCaustics", "Quest/Light/Caustics");
        caustics.SetColor("_Color", ArenaEditorUtil.HexHdr(CrystalTeal, 0.3f));
        caustics.SetFloat("_Sharp", 7f);
        EditorUtility.SetDirty(caustics);
    }

    private static Material Create(string name, string shaderName)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null) throw new InvalidOperationException("[QuestLevelLighting] Shader not found: " + shaderName);
        return ArenaEditorUtil.SaveAsset(new Material(shader) { name = name }, MaterialFolder + "/" + name + ".mat");
    }

    /// <summary>A glow sprite (the arena's additive effect shader): halos, dust, embers.</summary>
    private static Material Additive(string name, Texture texture, Color hdrTint, float softFade, float nearFade)
    {
        Material m = Create(name, "Arena/FX/Additive");
        m.SetTexture("_MainTex", texture);
        m.SetColor("_Color", hdrTint);
        m.SetFloat("_SoftFade", softFade);
        m.SetFloat("_NearFade", nearFade);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>A painted shadow (Quest/Light/Shadow): 'tint' is what the darkest part multiplies the picture by.</summary>
    private static Material Shadow(string name, Color tint, Vector4 edge)
    {
        Material m = Create(name, "Quest/Light/Shadow");
        m.SetColor("_Color", tint);
        m.SetVector("_Edge", edge);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>A sheet of lit air (Quest/Light/Haze). noise: x, y = tiling across the card, z = amount; contrast 1 = soft, 3 = wisps.</summary>
    private static Material Haze(string name, Color hdrTint, Vector4 edge, Vector3 noise, Vector2 drift, float softFade, float nearFade,
                                 float contrast = 1f)
    {
        Material m = Create(name, "Quest/Light/Haze");
        m.SetColor("_Color", hdrTint);
        m.SetVector("_Edge", edge);
        m.SetVector("_Noise", new Vector4(noise.x, noise.y, noise.z, contrast));
        m.SetVector("_Scroll", drift);
        m.SetFloat("_SoftFade", softFade);
        m.SetFloat("_NearFade", nearFade);
        EditorUtility.SetDirty(m);
        return m;
    }
}
