using UnityEngine;
using UnityEngine.UI;
using WandArena;

// The HUD half of the scene builder: a Screen Space Overlay canvas (drawn after post-processing) with the
// status chip (top left), the slow-Kinect warning (top centre, hidden) and the spell bar (bottom centre).
// ArenaHud.cs fills it at runtime. Also the "hold Esc to quit" hint on its own canvas (ArenaHotkeys.cs).
// Sizes are in pixels at 1280x720; the canvases scale with the window.
public static partial class ArenaSceneBuilder
{
    public const int UiLayer = 5;
    private static readonly string[] HudGestures = { "thrust", "circle", "zigzag", "swipe up" };
    private static readonly string[] HudSpells = { "bolt", "shield", "lightning", "levitate" };

    private static void Hud(Context c)
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Color text = ArenaEditorUtil.Hex(0xDCE6F7), dim = ArenaEditorUtil.Hex(0x8FA0BD);

        Canvas canvas = OverlayCanvas("HudCanvas", 10);
        GameObject root = canvas.gameObject;
        c.hudCanvas = canvas;

        var hud = root.AddComponent<ArenaHud>();
        hud.canvas = canvas;
        hud.director = c.director;
        hud.palette = c.palette;

        // ---- status chip, top left
        var topLeft = new Vector2(0f, 1f);
        RectTransform chip = UiRect("StatusChip", root.transform, topLeft, topLeft, new Vector2(16f, -16f), new Vector2(372f, 66f));
        var chipImage = chip.gameObject.AddComponent<Image>();
        chipImage.color = ArenaEditorUtil.Hex(0x0A1220, 0.7f);
        chipImage.raycastTarget = false;
        UiBorder(chip, ArenaEditorUtil.Hex(0xB08A3E, 0.75f));

        RectTransform dot = UiRect("BridgeDot", chip, topLeft, new Vector2(0.5f, 0.5f), new Vector2(15f, -15f), new Vector2(8f, 8f));
        hud.bridgeDot = dot.gameObject.AddComponent<Image>();
        hud.bridgeDot.raycastTarget = false;
        hud.bridgeText = UiText("BridgeText", chip, font, topLeft, topLeft, new Vector2(26f, -6f), new Vector2(340f, 18f), 13, text, TextAnchor.MiddleLeft, "Bridge:");
        hud.sensorText = UiText("SensorText", chip, font, topLeft, topLeft, new Vector2(10f, -25f), new Vector2(356f, 18f), 12, text, TextAnchor.MiddleLeft, "Sensor:");
        hud.renderText = UiText("RenderText", chip, font, topLeft, topLeft, new Vector2(10f, -43f), new Vector2(356f, 18f), 12, text, TextAnchor.MiddleLeft, "Render");

        // ---- slow-Kinect warning, top centre (clear of the status chip); ArenaHud shows it and writes the text
        var top = new Vector2(0.5f, 1f);
        var centre = new Vector2(0.5f, 0.5f);
        Color amber = ArenaEditorUtil.Hex(0xFFB347);
        RectTransform warning = UiRect("KinectWarning", root.transform, top, top, new Vector2(0f, -16f), new Vector2(440f, 50f));
        var warningImage = warning.gameObject.AddComponent<Image>();
        warningImage.color = ArenaEditorUtil.Hex(0x22140A, 0.85f);
        warningImage.raycastTarget = false;
        UiBorder(warning, ArenaEditorUtil.Hex(0xFFB347, 0.8f));
        hud.kinectWarningText = UiText("WarningText", warning, font, centre, centre, Vector2.zero, new Vector2(420f, 42f), 14, amber, TextAnchor.MiddleCenter,
                                       "<b>Kinect slowed down (0 fps):</b>\nmake the game window smaller or close other programs");
        hud.kinectWarning = warning.gameObject;
        warning.gameObject.SetActive(false);

        // ---- spell bar, bottom centre
        var bottom = new Vector2(0.5f, 0f);
        RectTransform bar = UiRect("SpellBar", root.transform, bottom, bottom, new Vector2(0f, 6f), new Vector2(520f, 150f));
        hud.icons = new RawImage[4];
        hud.gestureLabels = new Text[4];
        hud.keyBadges = new Text[4];
        for (int i = 0; i < 4; i++)
        {
            float x = (i - 1.5f) * 92f;
            RectTransform icon = UiRect("Icon" + i, bar, bottom, centre, new Vector2(x, 58f), new Vector2(46f, 46f));
            var image = icon.gameObject.AddComponent<RawImage>();
            image.texture = c.assets.runeAtlas;
            Vector4 cell = ArenaAssets.RuneCell(i);
            image.uvRect = new Rect(cell.z, cell.w, cell.x, cell.y);
            image.color = c.palette.SpellTint(HudSpells[i]).color;
            image.raycastTarget = false;
            hud.icons[i] = image;
            hud.gestureLabels[i] = UiText("Gesture" + i, bar, font, bottom, centre, new Vector2(x, 27f), new Vector2(90f, 16f), 11, dim, TextAnchor.MiddleCenter, HudGestures[i]);
            hud.keyBadges[i] = UiText("Key" + i, bar, font, bottom, centre, new Vector2(x + 26f, 76f), new Vector2(16f, 16f), 11, text, TextAnchor.MiddleCenter, (i + 1).ToString());
        }
        hud.help = UiText("Help", bar, font, bottom, centre, new Vector2(0f, 9f), new Vector2(520f, 16f), 11, dim, TextAnchor.MiddleCenter,
                          "Fake mode: mouse = wand · keys 1 2 3 4 = spells · 0 = fail");
        hud.caption = UiText("Caption", bar, font, bottom, centre, new Vector2(0f, 98f), new Vector2(520f, 22f), 16, text, TextAnchor.MiddleCenter, "");
        hud.caption.fontStyle = FontStyle.Bold;
        hud.toast = UiText("Toast", bar, font, bottom, centre, new Vector2(0f, 124f), new Vector2(520f, 20f), 14, ArenaEditorUtil.Hex(0xFFB347), TextAnchor.MiddleCenter, "");
    }

    /// <summary>
    /// "Keep holding Esc to quit" with a bar that fills up, in the middle of the screen. It has its own canvas
    /// so it also shows while H hides the HUD; ArenaHotkeys enables it while Esc is held.
    /// </summary>
    public static void QuitHint(ArenaHotkeys hotkeys)
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Canvas canvas = OverlayCanvas("QuitHintCanvas", 20);   // above the HUD (10), below the start fade (100)
        canvas.enabled = false;

        var centre = new Vector2(0.5f, 0.5f);
        Color brass = ArenaEditorUtil.Hex(0xB08A3E, 0.75f);
        RectTransform chip = UiRect("QuitHint", canvas.transform, centre, centre, Vector2.zero, new Vector2(300f, 56f));
        var chipImage = chip.gameObject.AddComponent<Image>();
        chipImage.color = ArenaEditorUtil.Hex(0x0A1220, 0.85f);
        chipImage.raycastTarget = false;
        UiBorder(chip, brass);
        hotkeys.quitText = UiText("Text", chip, font, centre, centre, new Vector2(0f, 9f), new Vector2(280f, 22f), 16,
                                  ArenaEditorUtil.Hex(0xDCE6F7), TextAnchor.MiddleCenter, "Keep holding Esc to quit");

        RectTransform track = UiRect("Track", chip, centre, centre, new Vector2(0f, -14f), new Vector2(240f, 4f));
        var trackImage = track.gameObject.AddComponent<Image>();
        trackImage.color = ArenaEditorUtil.Hex(0x8FA0BD, 0.3f);
        trackImage.raycastTarget = false;
        // The fill's pivot is its left end, so scaling x from 0 to 1 grows it to the right.
        var left = new Vector2(0f, 0.5f);
        RectTransform fill = UiRect("Fill", track, left, left, Vector2.zero, new Vector2(240f, 4f));
        var fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = ArenaEditorUtil.Hex(0xFFB347);
        fillImage.raycastTarget = false;
        fill.localScale = new Vector3(0f, 1f, 1f);

        hotkeys.quitHint = canvas;
        hotkeys.quitProgress = fill;
    }

    /// <summary>A Screen Space Overlay canvas at the scene root that scales with the window like a 1280x720 screen.</summary>
    public static Canvas OverlayCanvas(string name, int sortingOrder)
    {
        GameObject root = new GameObject(name, typeof(RectTransform)) { layer = UiLayer };
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    /// <summary>A 1 px border: four thin images (an Outline effect would show through a translucent chip).</summary>
    public static void UiBorder(RectTransform chip, Color color)
    {
        UiLine("BorderTop", chip, new Vector2(0f, 1f), new Vector2(1f, 1f), color);
        UiLine("BorderBottom", chip, new Vector2(0f, 0f), new Vector2(1f, 0f), color);
        UiLine("BorderLeft", chip, new Vector2(0f, 0f), new Vector2(0f, 1f), color);
        UiLine("BorderRight", chip, new Vector2(1f, 0f), new Vector2(1f, 1f), color);
    }

    public static RectTransform UiRect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = UiLayer };
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    /// <summary>A 1 px line along one edge of the parent (anchors: the edge's two ends, 0..1).</summary>
    public static void UiLine(string name, Transform parent, Vector2 from, Vector2 to, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = UiLayer };
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = from;
        rect.anchorMax = to;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Mathf.Approximately(from.x, to.x) ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
        var image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
    }

    public static Text UiText(string name, Transform parent, Font font, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size,
                               int fontSize, Color color, TextAnchor alignment, string content)
    {
        RectTransform rect = UiRect(name, parent, anchor, pivot, position, size);
        var label = rect.gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = fontSize;
        label.color = color;
        label.alignment = alignment;
        label.text = content;
        label.supportRichText = true;
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        // A soft drop shadow keeps the text readable over bright effects.
        var shadow = rect.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(1f, -1f);
        return label;
    }
}
