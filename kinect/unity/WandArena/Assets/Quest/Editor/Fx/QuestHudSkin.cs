using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using WandQuest;

/// <summary>
/// The HUD's skin: it restyles the HUD the gameplay part built, without touching its layout or its logic.
/// It finds the HUD's objects by name and
///  - replaces each panel's flat fill and 1-pixel border (the card, the hint strip, the Kinect message, the
///    status chip, the slow-Kinect warning) with a frame from its own atlas (obsidian fill, a thin
///    brass edge, small ornaments in the corners; QuestHudFrame stretches it to any panel size)
///  - sets a brass medallion behind the gesture icon and a brass socket with a glint around every progress pip
///  - lays a banner behind the victory title
///  - softens the shadow of every text, and has the spell line and the victory title set in a serif typeface
///  - adds accents that take the current spell's colour while playing (QuestHudSkinTint)
/// An object it does not find is skipped, so the skin survives changes to the HUD.
///   Assets()   paints the atlas, Assets/Quest/Textures/Fx/T_QFxHud.png
///   Apply(q)   skins the HUD of the scene being built (after the gameplay part made it)
/// </summary>
public static class QuestHudSkin
{
    public const string AtlasName = "T_QFxHud";
    private const int AtlasWidth = 512, AtlasHeight = 256;

    // The atlas' cells, in pixels from the lower left.
    private static readonly RectInt FrameCell = new RectInt(0, 0, 128, 128);
    private static readonly RectInt AccentCell = new RectInt(128, 0, 128, 128);
    private static readonly RectInt MedallionCell = new RectInt(256, 0, 128, 128);
    private static readonly RectInt MedallionGlowCell = new RectInt(384, 0, 128, 128);
    private static readonly RectInt SocketCell = new RectInt(0, 128, 64, 64);
    private static readonly RectInt GlintCell = new RectInt(64, 128, 64, 64);
    private static readonly RectInt BannerCell = new RectInt(128, 128, 256, 64);
    private const float FrameCorner = 44f;       // pixels of a frame cell that are corner
    private const float BannerEnd = 96f;         // pixels of the banner cell that are its tapering ends

    private static readonly Color Brass = ArenaEditorUtil.Hex(0xC8A256), BrassLight = ArenaEditorUtil.Hex(0xF0D58C), BrassDark = ArenaEditorUtil.Hex(0x8A6A2C);
    private static readonly Color ObsidianTop = ArenaEditorUtil.Hex(0x161F33), ObsidianBottom = ArenaEditorUtil.Hex(0x04070D);

    // ------------------------------------------------------------------ the atlas

    public static void Assets()
    {
        var atlas = new ArenaRaster(AtlasWidth, AtlasHeight);
        Paint(atlas, FrameCell, FrameAt);
        Paint(atlas, AccentCell, AccentAt);
        Paint(atlas, MedallionCell, MedallionAt);
        Paint(atlas, MedallionGlowCell, MedallionGlowAt);
        Paint(atlas, SocketCell, SocketAt);
        Paint(atlas, GlintCell, GlintAt);
        Paint(atlas, BannerCell, BannerAt);
        string path = QuestFxTextures.Path(AtlasName);
        ArenaEditorUtil.EnsureFolder(QuestFxTextures.Folder);
        atlas.Save(path);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        // A picture for the UI: its own pixels, no smaller copies, and colour kept under transparent pixels.
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Bilinear;
        importer.maxTextureSize = 1024;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    /// <summary>Fills one cell from a function of the pixel's middle (x, y from the cell's lower left) that returns colour and alpha.</summary>
    private static void Paint(ArenaRaster atlas, RectInt cell, Func<float, float, Color> shade)
    {
        for (int y = 0; y < cell.height; y++)
            for (int x = 0; x < cell.width; x++)
            {
                Color c = shade(x + 0.5f, y + 0.5f);
                int i = (cell.y + y) * atlas.Width + cell.x + x;
                atlas.R[i] = c.r; atlas.G[i] = c.g; atlas.B[i] = c.b; atlas.A[i] = c.a;
            }
    }

    private static float Ramp(float edge0, float edge1, float x) => QuestFxTextures.Ramp(edge0, edge1, x);

    /// <summary>Lays 'top' over 'under' (both straight alpha); 'amount' scales top's alpha.</summary>
    private static Color Over(Color under, Color top, float amount)
    {
        float a = top.a * Mathf.Clamp01(amount);
        float alpha = a + under.a * (1f - a);
        if (alpha <= 1e-5f) return new Color(top.r, top.g, top.b, 0f);
        Color c = (top * a + under * (under.a * (1f - a))) / alpha;
        c.a = alpha;
        return c;
    }

    /// <summary>
    /// How far (x, y) lies inside a square of 'size' pixels that is drawn in by 'inset' on every side and has its
    /// corners cut off at 45 degrees, 'cut' pixels along each side. Above 0 = inside.
    /// </summary>
    private static float Inside(float x, float y, float size, float inset, float cut)
    {
        float dx = Mathf.Min(x, size - x) - inset, dy = Mathf.Min(y, size - y) - inset;
        return Mathf.Min(Mathf.Min(dx, dy), (dx + dy - cut) * 0.7071f);
    }

    private static Color BrassAt(float height)
    {
        return height > 0.5f ? Color.Lerp(Brass, BrassLight, (height - 0.5f) * 1.6f) : Color.Lerp(BrassDark, Brass, height * 2f);
    }

    // A panel's frame: obsidian with a brass edge, a hairline inside it, and in every corner a small diamond
    // from which two short strokes run along the edges.
    private static Color FrameAt(float x, float y)
    {
        const float size = 128f;
        float body = Inside(x, y, size, 2f, 9f);
        Color c = Color.Lerp(ObsidianBottom, ObsidianTop, Mathf.Pow(y / size, 1.4f));
        c.a = 0.9f * Ramp(-0.7f, 0.7f, body);
        Color brass = BrassAt(y / size);
        c = Over(c, brass, Ramp(1.1f, 0.4f, Mathf.Abs(Inside(x, y, size, 5.5f, 8f))));                  // the edge
        c = Over(c, brass, 0.3f * Ramp(0.8f, 0.2f, Mathf.Abs(Inside(x, y, size, 9.5f, 7f))));           // the hairline

        // The corner ornament, drawn once for the lower left corner and mirrored into the others.
        float mx = Mathf.Min(x, size - x), my = Mathf.Min(y, size - y);
        float diamond = Mathf.Abs(mx - 17f) + Mathf.Abs(my - 17f);
        c = Over(c, ObsidianBottom, Ramp(9.5f, 8.5f, diamond));                                         // clears the lines behind it
        c = Over(c, brass, Ramp(1f, 0.3f, Mathf.Abs(diamond - 7f)));
        float along = Mathf.Max(mx, my), across = Mathf.Min(mx, my);                                    // the two strokes are mirror images
        float stroke = Ramp(1.1f, 0.4f, Mathf.Abs(across - 17f)) * Ramp(25f, 27f, along) * Ramp(42f, 30f, along);
        c = Over(c, brass, stroke * 0.9f);
        return c;
    }

    // What takes the spell's colour on the objective card: a glow just inside the brass edge, and the gems in the
    // corner diamonds. White, shape in alpha.
    private static Color AccentAt(float x, float y)
    {
        const float size = 128f;
        float inside = Inside(x, y, size, 6.5f, 8f);
        float glow = inside > 0f ? 0.5f * Mathf.Exp(-inside / 6f) : 0f;
        float mx = Mathf.Min(x, size - x), my = Mathf.Min(y, size - y);
        float gem = Ramp(4.6f, 3.4f, Mathf.Abs(mx - 17f) + Mathf.Abs(my - 17f));
        return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Max(glow, gem)));
    }

    // Behind the gesture icon: a dark disc in a brass ring with 24 graduation marks and four studs.
    private static Color MedallionAt(float x, float y)
    {
        float dx = x - 64f, dy = y - 64f, r = Mathf.Sqrt(dx * dx + dy * dy);
        Color c = Color.Lerp(ArenaEditorUtil.Hex(0x141C2E), ObsidianBottom, Mathf.Clamp01(r / 56f));
        c.a = 0.92f * Ramp(57f, 55.5f, r);
        Color brass = BrassAt(y / 128f);
        c = Over(c, brass, Ramp(2f, 1.2f, Mathf.Abs(r - 56f)));
        c = Over(c, brass, 0.6f * Ramp(0.9f, 0.3f, Mathf.Abs(r - 49.5f)));
        float turn = Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) * 24f;
        float tick = Mathf.Abs(turn - Mathf.Round(turn)) / 24f * Mathf.PI * 2f * r;                     // pixels to the nearest mark
        c = Over(c, brass, 0.8f * Ramp(1f, 0.4f, tick) * Ramp(50f, 51f, r) * Ramp(54.5f, 53.5f, r));
        float stud = Mathf.Min(Mathf.Abs(Mathf.Abs(dx) - 56f) + Mathf.Abs(dy), Mathf.Abs(dx) + Mathf.Abs(Mathf.Abs(dy) - 56f));
        c = Over(c, ObsidianBottom, Ramp(7f, 6f, stud));
        c = Over(c, brass, Ramp(5.2f, 4.2f, stud));
        return c;
    }

    // The medallion's accent: a soft ring of light inside the brass ring and a faint glow in the middle. White.
    private static Color MedallionGlowAt(float x, float y)
    {
        float dx = x - 64f, dy = y - 64f, r = Mathf.Sqrt(dx * dx + dy * dy);
        float ring = 0.55f * Mathf.Exp(-(r - 51f) * (r - 51f) / 18f) * Ramp(56f, 53f, r);
        float middle = 0.16f * Mathf.Pow(Mathf.Clamp01(1f - r / 46f), 1.5f);
        return new Color(1f, 1f, 1f, Mathf.Clamp01(ring + middle));
    }

    // Around a progress pip: a diamond-shaped brass setting on a dark ground.
    private static Color SocketAt(float x, float y)
    {
        float diamond = Mathf.Abs(x - 32f) + Mathf.Abs(y - 32f);
        Color c = ObsidianBottom;
        c.a = 0.9f * Ramp(27f, 25.5f, diamond);
        return Over(c, BrassAt(y / 64f), Ramp(3.2f, 2.2f, Mathf.Abs(diamond - 24f)));
    }

    // Over a pip: the lighter upper facet of a cut gem and a small spark. White.
    private static Color GlintAt(float x, float y)
    {
        float dx = x - 32f, dy = y - 32f, diamond = Mathf.Abs(dx) + Mathf.Abs(dy);
        float facet = 0.3f * Ramp(27f, 25f, diamond) * Ramp(1f, 4f, dy - dx);
        float spark = 0.95f * Ramp(5f, 2.5f, Mathf.Sqrt((dx + 8f) * (dx + 8f) + (dy - 9f) * (dy - 9f)));
        return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Max(facet, spark)));
    }

    // Behind the victory title: a dark band between two brass lines that tapers to nothing at both ends,
    // with a small diamond where each line begins to fade.
    private static Color BannerAt(float x, float y)
    {
        const float width = 256f, height = 64f;
        float end = Mathf.Min(x, width - x);
        float fade = Ramp(2f, BannerEnd, end);
        Color c = ObsidianBottom;
        c.a = 0.8f * fade * Ramp(3f, 7f, Mathf.Min(y, height - y));
        Color brass = BrassAt(y / height);
        float line = Mathf.Abs(Mathf.Min(y, height - y) - 7.5f);
        c = Over(c, brass, Ramp(1f, 0.3f, line) * Mathf.Sqrt(fade) * Ramp(8f, 30f, end));
        float diamond = Mathf.Abs(end - 70f) + line;
        c = Over(c, brass, Ramp(4.6f, 3.6f, diamond));
        return c;
    }

    // ------------------------------------------------------------------ skinning the scene's HUD

    public static void Apply(QuestBuildContext q)
    {
        Canvas canvas = q.arena.hudCanvas;
        if (canvas == null)
        {
            Debug.Log("[QuestHudSkin] The scene has no HUD (no gameplay part): nothing to skin");
            return;
        }
        Texture2D atlas = QuestFxTextures.Load(AtlasName);
        Transform root = canvas.transform;
        var accents = new List<Graphic>();
        var serif = new List<Text>();

        Panel(root.Find("StatusChip"), atlas, null);
        Panel(root.Find("KinectWarning"), atlas, null);
        // The hint strip and the Kinect message wear the card's frame too; the hint's glow takes the spell's colour.
        Panel(root.Find("HintPanel"), atlas, accents);
        Transform presence = root.Find("PresenceMessage");
        Panel(presence, atlas, null);
        if (presence != null) AddText(presence.Find("Title"), serif);
        Transform card = root.Find("ObjectiveCard");
        var pipOf = new List<GameObject>();
        var pipDecor = new List<GameObject>();
        if (card != null)
        {
            Panel(card, atlas, accents);
            Medallion(card, atlas, accents);
            Pips(card, atlas, pipOf, pipDecor);
            AddText(card.Find("SpellLine"), serif);
        }
        Victory(root.Find("Victory"), atlas, serif);
        foreach (Text text in canvas.GetComponentsInChildren<Text>(true)) SoftShadow(text);

        var tint = canvas.gameObject.AddComponent<QuestHudSkinTint>();
        tint.accents = accents.ToArray();
        tint.serifTexts = serif.ToArray();
        tint.pipOf = pipOf.ToArray();
        tint.pipDecor = pipDecor.ToArray();
        Debug.Log("[QuestHudSkin] Skinned the HUD: " + accents.Count + " accent(s), " + serif.Count + " serif text(s)");
    }

    /// <summary>A panel: its flat fill and border lines are switched off, a frame goes behind its content.</summary>
    private static void Panel(Transform panel, Texture2D atlas, List<Graphic> accents)
    {
        if (panel == null) return;
        var fill = panel.GetComponent<Image>();
        if (fill != null) fill.enabled = false;
        foreach (string line in new[] { "BorderTop", "BorderBottom", "BorderLeft", "BorderRight" })
        {
            Transform border = panel.Find(line);
            if (border != null) border.gameObject.SetActive(false);
        }
        // The frame's own edge lies a few pixels inside its cell: let it out by as much, so the brass edge sits on the panel's edge.
        QuestHudFrame frame = Stretched("Frame", panel, atlas, FrameCell, new Vector4(FrameCorner, FrameCorner, FrameCorner, FrameCorner), 5f);
        frame.transform.SetSiblingIndex(0);
        if (accents == null) return;
        QuestHudFrame accent = Stretched("FrameAccent", panel, atlas, AccentCell, new Vector4(FrameCorner, FrameCorner, FrameCorner, FrameCorner), 5f);
        accent.transform.SetSiblingIndex(1);
        accent.color = new Color(1f, 1f, 1f, 0.55f);
        accents.Add(accent);
    }

    /// <summary>A frame that fills its parent, let out by 'outset' pixels on every side.</summary>
    private static QuestHudFrame Stretched(string name, Transform parent, Texture2D atlas, RectInt cell, Vector4 border, float outset)
    {
        RectTransform rect = NewRect(name, parent);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(-outset, -outset);
        rect.offsetMax = new Vector2(outset, outset);
        return Frame(rect, atlas, cell, border);
    }

    private static QuestHudFrame Frame(RectTransform rect, Texture2D atlas, RectInt cell, Vector4 border)
    {
        var frame = rect.gameObject.AddComponent<QuestHudFrame>();
        frame.atlas = atlas;
        frame.cell = new Rect(cell.x, cell.y, cell.width, cell.height);
        frame.border = border;
        frame.raycastTarget = false;
        return frame;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    /// <summary>A picture from the atlas at the same place as 'like', 'scale' times its size, drawn just before or after it.</summary>
    private static RawImage Beside(string name, RectTransform like, Texture2D atlas, RectInt cell, float scale, bool behind, Color color)
    {
        RectTransform rect = NewRect(name, like.parent);
        rect.anchorMin = like.anchorMin;
        rect.anchorMax = like.anchorMax;
        rect.pivot = like.pivot;
        rect.anchoredPosition = like.anchoredPosition;
        rect.sizeDelta = like.sizeDelta * scale;
        rect.SetSiblingIndex(like.GetSiblingIndex() + (behind ? 0 : 1));
        var image = rect.gameObject.AddComponent<RawImage>();
        image.texture = atlas;
        image.uvRect = new Rect(cell.x / (float)AtlasWidth, cell.y / (float)AtlasHeight, cell.width / (float)AtlasWidth, cell.height / (float)AtlasHeight);
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Medallion(Transform card, Texture2D atlas, List<Graphic> accents)
    {
        var icon = card.Find("GestureIcon") as RectTransform;
        if (icon == null) return;
        Beside("IconMedallion", icon, atlas, MedallionCell, 1.36f, true, Color.white);
        accents.Add(Beside("IconMedallionGlow", icon, atlas, MedallionGlowCell, 1.36f, true, new Color(1f, 1f, 1f, 0.8f)));
    }

    // Pip0, Pip1, ... (today's four) and PipMore0, PipMore1 (the gameplay's two extra pips for an act of six stages,
    // hidden in short). The HUD switches pips on and off by act, so each socket and glint follows its pip
    // (QuestHudSkinTint.pipDecor); short's four are always on, so its card stays as it was.
    private static void Pips(Transform card, Texture2D atlas, List<GameObject> pipOf, List<GameObject> pipDecor)
    {
        foreach (string prefix in new[] { "Pip", "PipMore" })
        {
            for (int i = 0; ; i++)
            {
                var pip = card.Find(prefix + i) as RectTransform;
                if (pip == null) break;
                string suffix = (prefix == "Pip" ? "" : "More") + i;
                RawImage socket = Beside("PipSocket" + suffix, pip, atlas, SocketCell, 1.9f, true, Color.white);
                RawImage glint = Beside("PipGlint" + suffix, pip, atlas, GlintCell, 1f, false, new Color(1f, 1f, 1f, 0.9f));
                foreach (RawImage decor in new[] { socket, glint })
                {
                    decor.gameObject.SetActive(pip.gameObject.activeSelf);
                    pipOf.Add(pip.gameObject);
                    pipDecor.Add(decor.gameObject);
                }
            }
        }
    }

    private static void Victory(Transform victory, Texture2D atlas, List<Text> serif)
    {
        if (victory == null) return;
        var title = victory.Find("Title") as RectTransform;
        if (title == null) return;
        // The banner: as wide as the words need, a little taller than the title, drawn behind it.
        RectTransform rect = NewRect("TitleBanner", victory);
        rect.anchorMin = title.anchorMin;
        rect.anchorMax = title.anchorMax;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = title.anchoredPosition + new Vector2(0f, (0.5f - title.pivot.y) * title.sizeDelta.y);
        rect.sizeDelta = new Vector2(Mathf.Min(title.sizeDelta.x, 900f), title.sizeDelta.y + 26f);
        rect.SetSiblingIndex(title.GetSiblingIndex());
        Frame(rect, atlas, BannerCell, new Vector4(BannerEnd, 0f, BannerEnd, 0f));
        AddText(title, serif);
    }

    private static void AddText(Transform transform, List<Text> list)
    {
        var text = transform != null ? transform.GetComponent<Text>() : null;
        if (text != null) list.Add(text);
    }

    /// <summary>A dark halo around the letters besides the drop shadow: readable over bright effects, softer than a hard offset copy.</summary>
    private static void SoftShadow(Text text)
    {
        var shadow = text.GetComponent<Shadow>();
        if (shadow != null && !(shadow is Outline))
        {
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(0.8f, -1.4f);
        }
        if (text.GetComponent<Outline>() != null) return;
        var halo = text.gameObject.AddComponent<Outline>();
        halo.effectColor = new Color(0f, 0f, 0f, 0.4f);
        halo.effectDistance = new Vector2(1.4f, 1.4f);
    }
}
