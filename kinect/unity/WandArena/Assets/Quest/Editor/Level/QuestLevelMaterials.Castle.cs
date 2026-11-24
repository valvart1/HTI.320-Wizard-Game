using UnityEditor;
using UnityEngine;

// The castle seen from outside, for the title screen (QuestLevelBuilder.Castle.cs): its own few materials. Only shaders
// and keywords the level already uses (Quest/Surface, URP Lit with emission): no new variant for the warm-up or the
// D3D11 compile. The rest is shared: M_QFlag (the grounds), M_QPlank (the doors), M_QVistaRock (the snowy mountain and
// the far range: the vertex colour is the colour), M_QSky / M_QMoon / M_QMoonHalo (the sky), the arena's M_Iron.
//   M_QCastleStone   ashlar (the arena's medieval_blocks_03 photo), toned cool grey by the meshes' vertex colours, as
//                    the yard's walls are
//   M_QCastleRoof    slate: rows of dark blue-grey slates, painted here (T_QCastleSlate, T_QCastleSlateN)
//   M_QCastleRock    the crag and the cliff: the cave's rock photo, larger and with more slow variation
//   M_QCastleWindow  warm lit windows and the terrace's lanterns (emission only)
//   M_QCastleBanner  deep red cloth: banners on the keep, flags on the turrets
//   M_QCastleMoon    the title's moon disc (the yard's texture, dimmer)
//   M_QCastleWindowGlow  the warm spill of light round lit windows and torches (additive)
//   M_QCastleGoldGlow    the prologue's golden glow over the castle (additive cards, off outside the prologue)
public static partial class QuestLevelMaterials
{
    /// <summary>Makes the exterior's materials (and the slate's textures). Called by QuestLevelBuilder.Castle before its meshes.</summary>
    public static void CastleMaterials()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        string arena = ArenaAssetImport.TextureFolder;

        Material stone = Create("M_QCastleStone", "Quest/Surface");
        stone.SetTexture("_BaseMap", ArenaAssetImport.Diffuse(arena, "medieval_blocks_03", "1k"));
        stone.SetTexture("_BumpMap", ArenaAssetImport.Normal(arena, "medieval_blocks_03", "1k"));
        stone.SetTexture("_MaskMap", ArenaAssetImport.Mask(arena, "medieval_blocks_03", "1k"));
        // Patches of warmer and paler stone over metres (the macro noise), so the walls are never one flat colour.
        SurfaceSettings(stone, Color.white, 1.8f, 0.32f, 1.2f, 8.5f, 0.42f, new Color(1.07f, 1.0f, 0.9f), 0f, 0f, 0.6f);

        Material roof = Create("M_QCastleRoof", "Quest/Surface");
        SlateTextures(out Texture2D slate, out Texture2D slateNormal);
        roof.SetTexture("_BaseMap", slate);
        roof.SetTexture("_BumpMap", slateNormal);
        // Weathered patches (greener, browner) over the slate, and a sheen where the moon catches it.
        SurfaceSettings(roof, Color.white, 1.15f, 0.55f, 1.1f, 6.5f, 0.34f, new Color(0.86f, 1f, 0.88f), 0f, 0f, 0f);

        Material rock = Create("M_QCastleRock", "Quest/Surface");
        rock.SetTexture("_BaseMap", QuestLevelTextures.Diffuse("rock_face_03"));
        rock.SetTexture("_BumpMap", QuestLevelTextures.Normal("rock_face_03"));
        rock.SetTexture("_MaskMap", QuestLevelTextures.Mask("rock_face_03"));
        SurfaceSettings(rock, ArenaEditorUtil.Hex(0x9AA2B4), 1.05f, 0.4f, 1.5f, 31f, 0.32f, new Color(0.8f, 0.9f, 0.98f), 4.3f, 0.6f, 0.45f);

        // Lit windows: black glass and a warm glow (the post's bloom gives them their halo).
        Material window = Plain("M_QCastleWindow", 0x000000, 0f, 0.6f);
        window.SetColor("_EmissionColor", ArenaEditorUtil.HexHdr(0xFFAE5C, 3.2f));
        window.EnableKeyword("_EMISSION");
        window.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(window);

        Plain("M_QCastleBanner", 0x7A161C, 0f, 0.18f);
        // The warm light a lit window or a torch throws on the wall round it (additive, soft).
        Additive("M_QCastleWindowGlow", ArenaMaterialGen.Generated("T_Glow"), ArenaEditorUtil.HexHdr(0xFF9A48, 0.5f), 0f);
        // The prologue's golden light of the castle (beats 1-2): a great soft glow round the keep and a pillar of light over
        // the sanctum's crystal (cards; QuestCastleExterior scales their colour from nothing).
        Additive("M_QCastleGoldGlow", ArenaMaterialGen.Generated("T_Glow"), ArenaEditorUtil.HexHdr(0xFFD49A, 0.72f), 0f);
        // The title's moon: the yard's disc (T_QMoon), a little less bright, so its seas show under the bloom.
        Additive("M_QCastleMoon", ArenaEditorUtil.Load<Texture2D>(QuestLevelTextures.Folder + "/T_QMoon.asset"), ArenaEditorUtil.HexHdr(0xE4ECFF, 1.35f), 0f).renderQueue = SkyQueue + 2;
        AssetDatabase.SaveAssets();
    }

    private static void SurfaceSettings(Material m, Color tint, float brightness, float smoothness, float normalScale, float macroScale,
                                        float macroContrast, Color macroTint, float detailScale, float detailStrength, float cavity)
    {
        m.SetTexture("_NoiseTex", ArenaMaterialGen.Generated("T_Noise"));
        m.SetColor("_BaseColor", tint);
        m.SetFloat("_Brightness", brightness);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_BumpScale", normalScale);
        m.SetFloat("_MacroScale", macroScale);
        m.SetFloat("_MacroContrast", macroContrast);
        m.SetColor("_MacroTint", macroTint);
        m.SetFloat("_VertexOcclusion", 0.6f);
        m.SetFloat("_DetailScale", detailScale);
        m.SetFloat("_DetailStrength", detailStrength);
        m.SetFloat("_Cavity", cavity);
        m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(m);
    }

    /// <summary>
    /// Slates (512 x 512, one tile = 4 x 4 slates of a roof seen from below its eaves, u across the roof, v up its slope):
    /// overlapping rows of slates, each its own shade of blue-grey with a rounded lower edge, the row above's shadow over
    /// each one's top, a few chipped and paler. The normal map tilts every slate a little out at its lower edge.
    /// </summary>
    private static void SlateTextures(out Texture2D albedo, out Texture2D normal)
    {
        const int n = 512, rows = 8, perRow = 6;
        var height = new float[n * n];
        var shade = new float[n * n];
        var random = new System.Random(1301);
        var rowShift = new float[rows];
        var tone = new float[rows, perRow];
        for (int r = 0; r < rows; r++)
        {
            rowShift[r] = (r % 2) * 0.5f + (float)(random.NextDouble() - 0.5) * 0.12f;
            for (int k = 0; k < perRow; k++) tone[r, k] = 0.78f + (float)random.NextDouble() * 0.36f - (random.NextDouble() < 0.08 ? 0.22f : 0f);
        }
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float v = (y + 0.5f) / n * rows, u = (x + 0.5f) / n * perRow;
                int r = Mathf.FloorToInt(v) % rows;
                float fv = v - Mathf.Floor(v);                         // 0 at the slate's lower edge, 1 under the next row
                float su = u + rowShift[r] * 1f;
                int k = ((Mathf.FloorToInt(su) % perRow) + perRow) % perRow;
                float fu = su - Mathf.Floor(su);
                // The lower edge rounded at the corners; the gap between slates of a row.
                float edge = Mathf.Min(fu, 1f - fu);
                float round = 0.18f * (1f - Mathf.Clamp01(edge / 0.18f)) * (1f - Mathf.Clamp01(edge / 0.18f));
                float gap = Mathf.Clamp01((edge - 0.025f) / 0.03f);
                float lip = Mathf.Clamp01((fv - round) / 0.05f);
                float h = fv * 0.6f + 0.4f;                            // each slate rises toward the row above
                h *= gap * lip;
                float grain = QuestSurface.Fbm(new Vector3(x * 0.06f, y * 0.012f, 0.3f), 3, 1303);
                height[y * n + x] = h + grain * 0.05f;
                // The row above throws its shadow over the slate's top; the gap and the lip are dark.
                float shadow = Mathf.Lerp(1f, 0.55f, Mathf.Clamp01((fv - 0.7f) / 0.3f));
                shade[y * n + x] = tone[r, k] * shadow * Mathf.Lerp(0.35f, 1f, gap * lip) * (0.88f + 0.24f * grain);
            }
        var color = new Color32[n * n];
        var bump = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float s = shade[y * n + x];
                color[y * n + x] = new Color32((byte)Mathf.Clamp(s * 100f, 0, 255), (byte)Mathf.Clamp(s * 104f, 0, 255), (byte)Mathf.Clamp(s * 114f, 0, 255), 255);
                float hx = height[y * n + (x + 1) % n] - height[y * n + (x + n - 1) % n];
                float hy = height[((y + 1) % n) * n + x] - height[((y + n - 1) % n) * n + x];
                Vector3 nrm = new Vector3(-hx * 6f, -hy * 6f, 1f).normalized;
                bump[y * n + x] = new Color32((byte)Mathf.RoundToInt((nrm.x * 0.5f + 0.5f) * 255f), (byte)Mathf.RoundToInt((nrm.y * 0.5f + 0.5f) * 255f),
                                              (byte)Mathf.RoundToInt((nrm.z * 0.5f + 0.5f) * 255f), 255);
            }
        albedo = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "T_QCastleSlate", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
        albedo.SetPixels32(color);
        albedo.Apply(true, false);
        albedo = ArenaEditorUtil.SaveAsset(albedo, QuestLevelTextures.Folder + "/T_QCastleSlate.asset");
        // Linear, (x, y, z, 1): URP's UnpackNormal reads x from r * a and y from g, so a plain RGBA texture works.
        normal = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "T_QCastleSlateN", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
        normal.SetPixels32(bump);
        normal.Apply(true, false);
        normal = ArenaEditorUtil.SaveAsset(normal, QuestLevelTextures.Folder + "/T_QCastleSlateN.asset");
    }
}
