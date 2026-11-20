using UnityEngine;
using UnityEngine.UI;
using WandArena;
using WandQuest;

/// <summary>
/// Builds the quest's HUD canvas "QuestHud" in the arena's style, with the arena's UI helpers
/// (ArenaSceneBuilder.OverlayCanvas, UiRect, UiText, UiBorder). Sizes are pixels at 1280 x 720; the canvas scales
/// with the window. The player reads it from about 2 m, often on the laptop's own screen, so the words that
/// matter are 26-34 px and sit at the TOP: a resting hand puts the wand and the pointer ring in the bottom third.
/// On it, back to front:
///  - ArenaHud, reused as it is: the Kinect status chip (bottom left, for whoever runs the demo), the slow-Kinect
///    warning and the fake-mode help line (its spell bar is left empty; its small toast is replaced, see below)
///  - QuestHud: the target marker (the gesture's icon floating above the target, a dot tracing the movement),
///    the snap zone ring at the chasm, the objective card (top centre), the hint below it, the presence
///    message (lower third: "Step in front of the Kinect", "Kinect not found"), the victory overlay and, above
///    everything, the pointer ring
/// Also the restart fade on its own canvas (QuestFade), above the HUD so H does not hide it.
/// </summary>
public static class QuestHudBuilder
{
    private static readonly Vector2 TopLeft = new Vector2(0f, 1f), Top = new Vector2(0.5f, 1f), Bottom = new Vector2(0.5f, 0f);
    private static readonly Vector2 Centre = new Vector2(0.5f, 0.5f), Left = new Vector2(0f, 0.5f), TopRight = new Vector2(1f, 1f);
    private static readonly Vector2 BottomLeft = Vector2.zero;

    private static readonly Color TextColor = ArenaEditorUtil.Hex(0xDCE6F7);
    private static readonly Color Amber = ArenaEditorUtil.Hex(0xFFB347), Brass = ArenaEditorUtil.Hex(0xB08A3E, 0.75f);
    private static readonly Color Chip = ArenaEditorUtil.Hex(0x0A1220, 0.78f);

    // The objective card's place and size (top centre); the hint sits right below it.
    private const float Margin = 14f, CardWidth = 920f, CardHeight = 118f;
    // The hint is a slim strip hung on the card's lower edge, narrower than the card: it lies over the top of
    // the picture, where the barrier's arch and the crystal's tip are, and should cover as little as it can.
    private const float HintY = Margin + CardHeight + 1f, HintHeight = 64f, HintWidth = CardWidth - 110f;
    private const float MarkerIcon = 112f;

    public static QuestHud Build(QuestBuildContext q, QuestDirector director, QuestAim aim, PlankController plank, Texture2D atlas)
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Canvas canvas = ArenaSceneBuilder.OverlayCanvas(QuestNames.HudCanvas, 10);
        q.arena.hudCanvas = canvas;          // H hides it (ArenaHotkeys), -arena-no-hud too (ArenaHud)
        Transform root = canvas.transform;

        ArenaHud status = ArenaStatus(q, canvas, font);

        var hud = canvas.gameObject.AddComponent<QuestHud>();
        hud.renderLine = status.renderText;
        hud.renderLine.enabled = false;         // QuestHud shows it with the debug view (F1)
        hud.statusChip = (RectTransform)status.renderText.transform.parent;
        hud.statusChip.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, hud.chipHeight);
        hud.debugView = q.arena.debugView;
        hud.canvas = canvas;
        hud.events = q.events;
        hud.director = director;
        hud.aim = aim;
        hud.plank = plank;

        // Everything that moves every frame gets its own nested canvas, so its changes do not make Unity
        // rebuild the rest of the HUD every frame.
        TargetMarker(hud, root, atlas);
        RectTransform zone = ArenaSceneBuilder.UiRect("SnapZone", root, Centre, Centre, Vector2.zero, new Vector2(160f, 160f));
        zone.gameObject.AddComponent<Canvas>();
        hud.snapZone = zone;
        hud.snapZoneImage = Image(zone, atlas, QuestHudAtlas.PointerRing, new Color(1f, 1f, 1f, 0f));

        ObjectiveCard(hud, root, font, atlas);

        // ---- hint, right below the card on a panel of its own (it is read over bright effects): up to two lines,
        //      the size shrinks only for the longest texts
        RectTransform hintPanel = ArenaSceneBuilder.UiRect("HintPanel", root, Top, Top, new Vector2(0f, -HintY), new Vector2(HintWidth, HintHeight));
        hintPanel.gameObject.AddComponent<Canvas>();     // it pulses while the player is stuck
        var hintBackground = hintPanel.gameObject.AddComponent<Image>();
        hintBackground.color = Chip;
        hintBackground.raycastTarget = false;
        ArenaSceneBuilder.UiBorder(hintPanel, ArenaEditorUtil.Hex(0xFFB347, 0.45f));
        hud.hintPanel = hintPanel.gameObject.AddComponent<CanvasGroup>();
        hud.hintPanel.interactable = false;
        hud.hintPanel.blocksRaycasts = false;
        hud.hintPanel.alpha = 0f;
        hud.hint = ArenaSceneBuilder.UiText("Hint", hintPanel, font, Centre, Centre, Vector2.zero, new Vector2(HintWidth - 56f, HintHeight - 8f),
                                            26, Amber, TextAnchor.MiddleCenter, "");
        Fit(hud.hint, 20, 26);

        Presence(hud, root, font, atlas);
        Victory(hud, root, font, atlas);

        // ---- pointer ring: last, so it draws over every panel (it is where the player's hand is)
        RectTransform pointer = ArenaSceneBuilder.UiRect("PointerRing", root, Centre, Centre, Vector2.zero, new Vector2(70f, 70f));
        pointer.gameObject.AddComponent<Canvas>();
        hud.pointer = pointer;
        hud.pointerImage = Image(pointer, atlas, QuestHudAtlas.PointerRing, new Color(1f, 1f, 1f, 0f));

        return hud;
    }

    /// <summary>The objective card, top centre: the gesture icon, "IGNITE · thrust the wand forward", the objective, four pips.</summary>
    private static void ObjectiveCard(QuestHud hud, Transform root, Font font, Texture2D atlas)
    {
        RectTransform card = ArenaSceneBuilder.UiRect("ObjectiveCard", root, Top, Top, new Vector2(0f, -Margin), new Vector2(CardWidth, CardHeight));
        card.gameObject.AddComponent<Canvas>();      // the icon punch and the pips change often
        var background = card.gameObject.AddComponent<Image>();
        background.color = Chip;
        background.raycastTarget = false;
        ArenaSceneBuilder.UiBorder(card, Brass);
        hud.card = card.gameObject.AddComponent<CanvasGroup>();
        hud.card.interactable = false;
        hud.card.blocksRaycasts = false;
        hud.card.alpha = 0f;

        RectTransform icon = ArenaSceneBuilder.UiRect("GestureIcon", card, Left, Centre, new Vector2(64f, 0f), new Vector2(96f, 96f));
        hud.gestureIcon = Image(icon, atlas, 0, Color.white);
        const float textX = 126f, pipsWidth = 4 * 28f + 16f;
        hud.spellLine = ArenaSceneBuilder.UiText("SpellLine", card, font, TopLeft, TopLeft, new Vector2(textX, -12f),
                                                 new Vector2(CardWidth - textX - pipsWidth - 40f, 44f), 32, TextColor, TextAnchor.MiddleLeft, "");
        hud.spellLine.fontStyle = FontStyle.Bold;
        Fit(hud.spellLine, 22, 32);
        hud.objectiveLine = ArenaSceneBuilder.UiText("ObjectiveLine", card, font, TopLeft, TopLeft, new Vector2(textX, -60f),
                                                     new Vector2(CardWidth - textX - 20f, 44f), 28, TextColor, TextAnchor.MiddleLeft, "");
        Fit(hud.objectiveLine, 20, 28);
        hud.pips = new RawImage[4];
        for (int i = 0; i < hud.pips.Length; i++)
        {
            float x = -18f - (hud.pips.Length - 1 - i) * 28f;
            RectTransform pip = ArenaSceneBuilder.UiRect("Pip" + i, card, TopRight, TopRight, new Vector2(x, -22f), new Vector2(20f, 20f));
            hud.pips[i] = Image(pip, atlas, QuestHudAtlas.PipOpen, hud.pipOpenColor);
        }
    }

    /// <summary>The marker over the current target: a soft dark disc, the gesture's icon, a dot that traces the movement.</summary>
    private static void TargetMarker(QuestHud hud, Transform root, Texture2D atlas)
    {
        RectTransform marker = ArenaSceneBuilder.UiRect("TargetMarker", root, Centre, Centre, Vector2.zero, new Vector2(MarkerIcon, MarkerIcon));
        marker.gameObject.AddComponent<Canvas>();
        hud.marker = marker;
        hud.markerGroup = marker.gameObject.AddComponent<CanvasGroup>();
        hud.markerGroup.interactable = false;
        hud.markerGroup.blocksRaycasts = false;
        hud.markerGroup.alpha = 0f;
        RectTransform backdrop = ArenaSceneBuilder.UiRect("Backdrop", marker, Centre, Centre, Vector2.zero, new Vector2(MarkerIcon * 1.9f, MarkerIcon * 1.9f));
        Image(backdrop, atlas, QuestHudAtlas.Glow, ArenaEditorUtil.Hex(0x02060C, 0.9f));
        // A dark outline: the icon four times in black, a few pixels off, behind the coloured one. It keeps the
        // line art readable on any background, even the bright barrier.
        hud.markerOutline = new RawImage[4];
        for (int i = 0; i < 4; i++)
        {
            var offset = new Vector2(i % 2 == 0 ? -3f : 3f, i < 2 ? -3f : 3f);
            RectTransform shadow = ArenaSceneBuilder.UiRect("Outline" + i, marker, Centre, Centre, offset, new Vector2(MarkerIcon, MarkerIcon));
            hud.markerOutline[i] = Image(shadow, atlas, 0, new Color(0f, 0f, 0f, 0.85f));
        }
        RectTransform icon = ArenaSceneBuilder.UiRect("Icon", marker, Centre, Centre, Vector2.zero, new Vector2(MarkerIcon, MarkerIcon));
        hud.markerIcon = Image(icon, atlas, 0, Color.white);
        RectTransform tracer = ArenaSceneBuilder.UiRect("Tracer", marker, Centre, Centre, Vector2.zero, new Vector2(34f, 34f));
        hud.markerTracer = tracer;
        hud.markerTracerImage = Image(tracer, atlas, QuestHudAtlas.Glow, Color.white);
        RectTransform core = ArenaSceneBuilder.UiRect("Core", tracer, Centre, Centre, Vector2.zero, new Vector2(12f, 12f));
        Image(core, atlas, QuestHudAtlas.PipDone, Color.white);
    }

    /// <summary>
    /// The message when the Kinect cannot see anyone, has lost the wand hand or is missing (QuestHud fills it).
    /// It lies in the lower third, above the status chip: with a real Kinect it comes up at every tracking
    /// drop, and in the middle of the picture it covered the very thing the player has to aim at.
    /// </summary>
    private static void Presence(QuestHud hud, Transform root, Font font, Texture2D atlas)
    {
        RectTransform panel = ArenaSceneBuilder.UiRect("PresenceMessage", root, Bottom, Bottom, new Vector2(0f, 104f), new Vector2(760f, 100f));
        var background = panel.gameObject.AddComponent<Image>();
        background.color = ArenaEditorUtil.Hex(0x0A1220, 0.94f);
        background.raycastTarget = false;
        ArenaSceneBuilder.UiBorder(panel, ArenaEditorUtil.Hex(0xFFB347, 0.8f));
        hud.presence = panel.gameObject.AddComponent<CanvasGroup>();
        hud.presence.interactable = false;
        hud.presence.blocksRaycasts = false;
        hud.presence.alpha = 0f;
        hud.presenceTitle = ArenaSceneBuilder.UiText("Title", panel, font, Top, Top, new Vector2(0f, -12f), new Vector2(720f, 42f), 34, Amber, TextAnchor.MiddleCenter, "");
        hud.presenceTitle.fontStyle = FontStyle.Bold;
        Fit(hud.presenceTitle, 24, 34);
        hud.presenceLine = ArenaSceneBuilder.UiText("Line", panel, font, Top, Top, new Vector2(0f, -56f), new Vector2(720f, 32f), 22, TextColor, TextAnchor.MiddleCenter, "");
        Fit(hud.presenceLine, 16, 22);
    }

    /// <summary>
    /// The victory overlay: the shining crystal fills the middle and the dais' glowing runes the bottom, so
    /// the words and the countdown all go to the top.
    /// </summary>
    private static void Victory(QuestHud hud, Transform root, Font font, Texture2D atlas)
    {
        RectTransform victory = ArenaSceneBuilder.UiRect("Victory", root, Centre, Centre, Vector2.zero, Vector2.zero);
        victory.anchorMin = Vector2.zero;
        victory.anchorMax = Vector2.one;
        victory.offsetMin = victory.offsetMax = Vector2.zero;
        hud.victory = victory.gameObject.AddComponent<CanvasGroup>();
        hud.victory.interactable = false;
        hud.victory.blocksRaycasts = false;
        hud.victory.alpha = 0f;
        RectTransform shade = ArenaSceneBuilder.UiRect("Shade", victory, Top, Top, new Vector2(0f, 0f), new Vector2(1200f, 230f));
        Image(shade, atlas, QuestHudAtlas.Glow, ArenaEditorUtil.Hex(0x02060A, 0.85f));
        Text title = ArenaSceneBuilder.UiText("Title", victory, font, Top, Top, new Vector2(0f, -40f), new Vector2(1200f, 60f), 48,
                                              ArenaEditorUtil.Hex(0xE6FFF8), TextAnchor.MiddleCenter, "The crystal's magic is restored");
        title.fontStyle = FontStyle.Bold;
        BoldShadow(title);
        Text line = ArenaSceneBuilder.UiText("Line", victory, font, Top, Top, new Vector2(0f, -106f), new Vector2(1200f, 36f), 28,
                                             ArenaEditorUtil.Hex(0x9FFFE8), TextAnchor.MiddleCenter, "Its light flows back into the magical world");
        BoldShadow(line);
        hud.victoryCountdown = ArenaSceneBuilder.UiText("Countdown", victory, font, Top, Top, new Vector2(0f, -150f), new Vector2(1000f, 30f), 22,
                                                        TextColor, TextAnchor.MiddleCenter, "A new quest begins in 14 s");
        BoldShadow(hud.victoryCountdown);
    }

    /// <summary>The arena's status display on this canvas: ArenaHud with the same chip, warning and help as in the arena.</summary>
    private static ArenaHud ArenaStatus(QuestBuildContext q, Canvas canvas, Font font)
    {
        Transform root = canvas.transform;
        var status = canvas.gameObject.AddComponent<ArenaHud>();
        status.canvas = canvas;
        status.director = null;                 // the quest has no SpellDirector: no spell bar
        status.palette = q.arena.palette;
        status.icons = new RawImage[0];
        status.gestureLabels = new Text[0];
        status.keyBadges = new Text[0];

        // ---- status chip, bottom left: it is for whoever runs the demo, the top belongs to the player's instructions
        RectTransform chip = ArenaSceneBuilder.UiRect("StatusChip", root, BottomLeft, BottomLeft, new Vector2(12f, 26f), new Vector2(372f, 66f));
        var chipImage = chip.gameObject.AddComponent<Image>();
        chipImage.color = ArenaEditorUtil.Hex(0x0A1220, 0.7f);
        chipImage.raycastTarget = false;
        ArenaSceneBuilder.UiBorder(chip, Brass);
        RectTransform dot = ArenaSceneBuilder.UiRect("BridgeDot", chip, TopLeft, Centre, new Vector2(15f, -15f), new Vector2(8f, 8f));
        status.bridgeDot = dot.gameObject.AddComponent<Image>();
        status.bridgeDot.raycastTarget = false;
        status.bridgeText = ArenaSceneBuilder.UiText("BridgeText", chip, font, TopLeft, TopLeft, new Vector2(26f, -6f), new Vector2(340f, 18f), 13, TextColor, TextAnchor.MiddleLeft, "Bridge:");
        status.sensorText = ArenaSceneBuilder.UiText("SensorText", chip, font, TopLeft, TopLeft, new Vector2(10f, -25f), new Vector2(356f, 18f), 12, TextColor, TextAnchor.MiddleLeft, "Sensor:");
        status.renderText = ArenaSceneBuilder.UiText("RenderText", chip, font, TopLeft, TopLeft, new Vector2(10f, -43f), new Vector2(356f, 18f), 12, TextColor, TextAnchor.MiddleLeft, "Render");

        // ---- slow-Kinect warning, below the hint (hidden; ArenaHud shows it)
        RectTransform warning = ArenaSceneBuilder.UiRect("KinectWarning", root, Top, Top, new Vector2(0f, -(HintY + HintHeight + 6f)), new Vector2(560f, 62f));
        var warningImage = warning.gameObject.AddComponent<Image>();
        warningImage.color = ArenaEditorUtil.Hex(0x22140A, 0.85f);
        warningImage.raycastTarget = false;
        ArenaSceneBuilder.UiBorder(warning, ArenaEditorUtil.Hex(0xFFB347, 0.8f));
        status.kinectWarningText = ArenaSceneBuilder.UiText("WarningText", warning, font, Centre, Centre, Vector2.zero, new Vector2(540f, 54f), 18, Amber,
                                                            TextAnchor.MiddleCenter, "<b>Kinect slowed down (0 fps):</b>\nmake the game window smaller or close other programs");
        status.kinectWarning = warning.gameObject;
        warning.gameObject.SetActive(false);

        // ---- fake-mode help (bottom line). ArenaHud's small tracking toast and its caption are needed by the script
        //      but not shown: QuestHud's presence message says the same where the player can read it.
        //      15 px with a strong shadow: at 12 px it could not be read on a 1280 x 720 picture.
        status.help = ArenaSceneBuilder.UiText("FakeModeHelp", root, font, Bottom, Bottom, new Vector2(0f, 5f), new Vector2(1260f, 20f), 15, ArenaEditorUtil.Hex(0xC3CFE4),
                                               TextAnchor.MiddleCenter,
                                               "No Kinect: mouse = wand · 1 thrust · 2 circle · 3 zigzag · 4 swipe up · 0 = miss · N = skip · R = restart · F2 = practice arena");
        status.toast = ArenaSceneBuilder.UiText("TrackingToast", root, font, Bottom, Bottom, Vector2.zero, new Vector2(10f, 10f), 10, TextColor, TextAnchor.MiddleCenter, "");
        status.toast.enabled = false;
        status.caption = ArenaSceneBuilder.UiText("UnusedCaption", root, font, Bottom, Bottom, Vector2.zero, new Vector2(10f, 10f), 10, TextColor, TextAnchor.MiddleCenter, "");
        status.caption.enabled = false;
        BoldShadow(status.help);
        return status;
    }

    /// <summary>The restart fade: a black full-screen image on its own canvas, above the HUD and below the start fade.</summary>
    public static QuestFade Fade()
    {
        Canvas canvas = ArenaSceneBuilder.OverlayCanvas("QuestFadeCanvas", 90);
        RectTransform rect = ArenaSceneBuilder.UiRect("Fade", canvas.transform, Centre, Centre, Vector2.zero, Vector2.zero);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = rect.gameObject.AddComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0f);
        image.raycastTarget = false;
        image.enabled = false;
        var fade = canvas.gameObject.AddComponent<QuestFade>();
        fade.image = image;
        return fade;
    }

    /// <summary>
    /// Lets a text shrink from maxSize to minSize when it does not fit its rectangle. Text wraps; a rectangle one
    /// line high therefore keeps it on one line, a taller one lets it use a second line before it shrinks.
    /// </summary>
    private static void Fit(Text text, int minSize, int maxSize)
    {
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = minSize;
        text.resizeTextMaxSize = maxSize;
    }

    /// <summary>A stronger drop shadow for big text over the 3D picture.</summary>
    private static void BoldShadow(Text text)
    {
        var shadow = text.GetComponent<Shadow>();
        if (shadow == null) shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
        shadow.effectDistance = new Vector2(2f, -2f);
    }

    private static RawImage Image(RectTransform rect, Texture2D atlas, int cell, Color color)
    {
        var image = rect.gameObject.AddComponent<RawImage>();
        image.texture = atlas;
        image.uvRect = QuestHudAtlas.Uv(cell);
        image.color = color;
        image.raycastTarget = false;
        return image;
    }
}
