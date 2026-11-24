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
///    the snap zone ring at the chasm, the objective card (top centre; four pips as today and two more for an act of
///    six stages, the act's name under them), the hint below it, the code door's panel on the box's side (the box,
///    an arrow toward it, four slots, "* clears"), the captions (lower middle, italic), the wand cue (bottom right),
///    the presence message (lower third: "Step in front of the Kinect", "Kinect not found"), the end screen and,
///    above everything, the pointer ring
/// Also the restart fade on its own canvas (QuestFade), above the HUD so H does not hide it, and the Keeper's
/// subtitles on a canvas of their own (QuestHud.Narrator.cs; Subtitles below).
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

    public static QuestHud Build(QuestBuildContext q, QuestDirector director, QuestAim aim, PlankController plank, Texture2D atlas,
                                 QuestKeypad keypad = null, QuestDragon dragon = null)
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
        // The chip is for whoever runs the demo: hidden while all is well, up with F1 or a bad status (QuestHud.UpdateChip).
        hud.statusChipGroup = hud.statusChip.gameObject.AddComponent<CanvasGroup>();
        hud.statusChipGroup.interactable = false;
        hud.statusChipGroup.blocksRaycasts = false;
        hud.statusChipGroup.alpha = 0f;
        hud.debugView = q.arena.debugView;
        hud.canvas = canvas;
        hud.events = q.events;
        hud.director = director;
        hud.aim = aim;
        hud.plank = plank;
        hud.keypad = keypad;
        hud.dragon = dragon;
        hud.level = q.level;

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

        CodePanel(hud, root, font, atlas);
        Caption(hud, root, font, atlas);
        WandCue(hud, root, font, atlas);
        Presence(hud, root, font, atlas);
        Victory(hud, root, font, atlas);

        // ---- pointer ring: last, so it draws over every panel (it is where the player's hand is)
        RectTransform pointer = ArenaSceneBuilder.UiRect("PointerRing", root, Centre, Centre, Vector2.zero, new Vector2(70f, 70f));
        pointer.gameObject.AddComponent<Canvas>();
        hud.pointer = pointer;
        hud.pointerImage = Image(pointer, atlas, QuestHudAtlas.PointerRing, new Color(1f, 1f, 1f, 0f));

        Subtitles(hud, canvas.transform.parent, atlas);
        return hud;
    }

    /// <summary>The title's font family (TITLE FX's folder): IM Fell English italic for the Keeper's words.</summary>
    public const string SubtitleFontPath = "Assets/Quest/Art/Fx/Title/IMFeENit28P.ttf";

    /// <summary>
    /// The Keeper's subtitles (QuestHud.Narrator.cs): a canvas of their own (sorting order 45: above TITLE FX's prompts,
    /// 40, below the game's fade, 90; not hidden by H, so they show at the title while the HUD is off), at the bottom
    /// centre: a soft dark band without edges (the atlas' glow) and up to two lines of IM Fell English italic, 34 px
    /// (26 px for the longest), warm white, shadowed and outlined, for a projector at 1280 x 720.
    /// </summary>
    private static void Subtitles(QuestHud hud, Transform parent, Texture2D atlas)
    {
        Font font = ArenaEditorUtil.Load<Font>(SubtitleFontPath);
        if (font == null)
        {
            Debug.LogWarning("[QuestHudBuilder] no " + SubtitleFontPath + ": the subtitles use the built-in font");
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        Canvas canvas = ArenaSceneBuilder.OverlayCanvas("QuestSubtitleCanvas", 45);
        if (parent != null) canvas.transform.SetParent(parent, false);
        RectTransform rect = ArenaSceneBuilder.UiRect("Subtitle", canvas.transform, Bottom, Bottom, new Vector2(0f, hud.subtitleY), new Vector2(1120f, 92f));
        var group = rect.gameObject.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        group.alpha = 0f;
        RectTransform band = ArenaSceneBuilder.UiRect("Band", rect, Centre, Centre, Vector2.zero, new Vector2(1240f, 190f));
        Image(band, atlas, QuestHudAtlas.Glow, ArenaEditorUtil.Hex(0x02060C, 0.88f));
        Text text = ArenaSceneBuilder.UiText("Words", rect, font, Centre, Centre, Vector2.zero, new Vector2(1080f, 88f), 34, ArenaEditorUtil.Hex(0xF3EAD6),
                                             TextAnchor.MiddleCenter, "");
        Fit(text, 26, 34);
        text.lineSpacing = 0.92f;
        BoldShadow(text);
        DarkOutline(text);
        hud.subtitleCanvas = canvas;
        hud.subtitles = group;
        hud.subtitleRect = rect;
        hud.subtitleText = text;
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
        hud.spellLineWidth = CardWidth - textX - pipsWidth - 40f;
        hud.pipSpacing = 28f;
        hud.spellLine = ArenaSceneBuilder.UiText("SpellLine", card, font, TopLeft, TopLeft, new Vector2(textX, -12f),
                                                 new Vector2(hud.spellLineWidth, 44f), 32, TextColor, TextAnchor.MiddleLeft, "");
        hud.spellLine.fontStyle = FontStyle.Bold;
        Fit(hud.spellLine, 22, 32);
        hud.objectiveLine = ArenaSceneBuilder.UiText("ObjectiveLine", card, font, TopLeft, TopLeft, new Vector2(textX, -60f),
                                                     new Vector2(CardWidth - textX - 20f, 44f), 28, TextColor, TextAnchor.MiddleLeft, "");
        Fit(hud.objectiveLine, 20, 28);
        hud.pips = new RawImage[4];
        for (int i = 0; i < hud.pips.Length; i++)
        {
            float x = -18f - (hud.pips.Length - 1 - i) * 28f;
            // Pivot in the middle (the same place as before: 20 x 20 with its top-right corner at (x, -22)), so the HUD
            // skin's socket and glint, which copy the pip's pivot, are centred on it.
            RectTransform pip = ArenaSceneBuilder.UiRect("Pip" + i, card, TopRight, Centre, new Vector2(x - 10f, -32f), new Vector2(20f, 20f));
            hud.pips[i] = Image(pip, atlas, QuestHudAtlas.PipOpen, hud.pipOpenColor);
        }
        // Two more to their left for an act of six stages (medium's Act I), hidden in short. Named so the HUD skin
        // (which decorates Pip0, Pip1, ...) leaves short's card exactly as it was.
        hud.extraPips = new RawImage[2];
        for (int i = 0; i < hud.extraPips.Length; i++)
        {
            float x = -18f - (hud.pips.Length + hud.extraPips.Length - 1 - i) * 28f;
            RectTransform pip = ArenaSceneBuilder.UiRect("PipMore" + i, card, TopRight, Centre, new Vector2(x - 10f, -32f), new Vector2(20f, 20f));
            hud.extraPips[i] = Image(pip, atlas, QuestHudAtlas.PipOpen, hud.pipOpenColor);
            pip.gameObject.SetActive(false);
        }
        // The act's name under the pips (medium and full), below the HUD skin's pip sockets (1.9 x a pip round its centre: down to -51).
        hud.actLine = ArenaSceneBuilder.UiText("ActLine", card, font, TopRight, TopRight, new Vector2(-14f, -58f), new Vector2(190f, 16f), 13,
                                               ArenaEditorUtil.Hex(0x9FB0C8), TextAnchor.MiddleRight, "");
        hud.actLine.enabled = false;
    }

    /// <summary>
    /// The code door's panel (3.2), on the box's side of the screen (QuestHud.boxSide; right by default), clear of
    /// the door's numerals in the middle: the box on its stand, an arrow toward the screen's edge, the four slots that
    /// fill as the keys arrive, "* clears" under them.
    /// </summary>
    private static void CodePanel(QuestHud hud, Transform root, Font font, Texture2D atlas)
    {
        const float width = 300f, height = 250f;
        RectTransform panel = ArenaSceneBuilder.UiRect("CodePanel", root, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-28f, 30f), new Vector2(width, height));
        panel.gameObject.AddComponent<Canvas>();         // its digits change while it shows
        var background = panel.gameObject.AddComponent<Image>();
        background.color = Chip;
        background.raycastTarget = false;
        ArenaSceneBuilder.UiBorder(panel, Brass);
        hud.codePanel = panel.gameObject.AddComponent<CanvasGroup>();
        hud.codePanel.interactable = false;
        hud.codePanel.blocksRaycasts = false;
        hud.codePanel.alpha = 0f;
        Color amber = ArenaEditorUtil.Hex(0xFFDB9E);
        RectTransform box = ArenaSceneBuilder.UiRect("Box", panel, TopLeft, TopLeft, new Vector2(30f, -10f), new Vector2(96f, 96f));
        hud.codeBox = Image(box, atlas, QuestHudAtlas.Box, amber);
        RectTransform arrow = ArenaSceneBuilder.UiRect("Arrow", panel, TopLeft, Centre, new Vector2(200f, -58f), new Vector2(84f, 84f));
        hud.codeArrow = Image(arrow, atlas, QuestHudAtlas.Arrow, amber);
        hud.codeSlots = new Text[4];
        hud.codeSlotFrames = new Graphic[4];
        for (int i = 0; i < 4; i++)
        {
            RectTransform slot = ArenaSceneBuilder.UiRect("Slot" + i, panel, TopLeft, TopLeft, new Vector2(24f + i * 66f, -112f), new Vector2(56f, 76f));
            var fill = slot.gameObject.AddComponent<Image>();
            fill.color = ArenaEditorUtil.Hex(0x1A1408, 0.85f);
            fill.raycastTarget = false;
            RectTransform line = ArenaSceneBuilder.UiRect("Underline", slot, Bottom, Bottom, new Vector2(0f, 6f), new Vector2(40f, 5f));
            var bar = line.gameObject.AddComponent<Image>();
            bar.color = amber;
            bar.raycastTarget = false;
            hud.codeSlotFrames[i] = bar;
            hud.codeSlots[i] = ArenaSceneBuilder.UiText("Digit", slot, font, Centre, Centre, new Vector2(0f, 4f), new Vector2(56f, 66f), 50, amber, TextAnchor.MiddleCenter, "");
            hud.codeSlots[i].fontStyle = FontStyle.Bold;
        }
        hud.codeClears = ArenaSceneBuilder.UiText("Clears", panel, font, Bottom, Bottom, new Vector2(0f, 14f), new Vector2(width - 20f, 28f), 22, TextColor,
                                                  TextAnchor.MiddleCenter, "* clears");
    }

    /// <summary>
    /// The captions (the story's lines, in italics), lower middle, above the presence message, on a soft dark glow
    /// without edges, so they read over the brightest effects (the crystal's light, the vision, the dawn).
    /// </summary>
    private static void Caption(QuestHud hud, Transform root, Font font, Texture2D atlas)
    {
        RectTransform rect = ArenaSceneBuilder.UiRect("Caption", root, Bottom, Bottom, new Vector2(0f, 214f), new Vector2(1180f, 46f));
        rect.gameObject.AddComponent<Canvas>();
        hud.captionGroup = rect.gameObject.AddComponent<CanvasGroup>();
        hud.captionGroup.interactable = false;
        hud.captionGroup.blocksRaycasts = false;
        hud.captionGroup.alpha = 0f;
        // (Polish, 22 Nov: darker and wider, and the words outlined: "The light is free." over the blazing crystal and
        // "The Dragon" on the brown passage were hard to read.)
        RectTransform backdrop = ArenaSceneBuilder.UiRect("Backdrop", rect, Centre, Centre, Vector2.zero, new Vector2(1000f, 124f));
        Image(backdrop, atlas, QuestHudAtlas.Glow, ArenaEditorUtil.Hex(0x02060C, 0.9f));
        hud.caption = ArenaSceneBuilder.UiText("Text", rect, font, Centre, Centre, Vector2.zero, new Vector2(1180f, 46f), 30, ArenaEditorUtil.Hex(0xEDE6D6),
                                               TextAnchor.MiddleCenter, "");
        hud.caption.fontStyle = FontStyle.Italic;
        Fit(hud.caption, 22, 30);
        BoldShadow(hud.caption);
        DarkOutline(hud.caption);
    }

    /// <summary>The wand cue (2.7), bottom right: "Lower your wand", "Keep your wand ready", "Raise your wand", with an arrow.</summary>
    private static void WandCue(QuestHud hud, Transform root, Font font, Texture2D atlas)
    {
        RectTransform rect = ArenaSceneBuilder.UiRect("WandCue", root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-22f, 34f), new Vector2(320f, 50f));
        hud.wandCue = rect.gameObject.AddComponent<CanvasGroup>();
        hud.wandCue.interactable = false;
        hud.wandCue.blocksRaycasts = false;
        hud.wandCue.alpha = 0f;
        RectTransform icon = ArenaSceneBuilder.UiRect("Icon", rect, new Vector2(1f, 0.5f), Centre, new Vector2(-24f, 0f), new Vector2(42f, 42f));
        Color cue = ArenaEditorUtil.Hex(0xFFE7C2);
        hud.wandCueIcon = Image(icon, atlas, QuestHudAtlas.Arrow, cue);
        hud.wandCueText = ArenaSceneBuilder.UiText("Text", rect, font, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-52f, 0f), new Vector2(264f, 40f), 24,
                                                   cue, TextAnchor.MiddleRight, "");
        hud.wandCueText.fontStyle = FontStyle.Bold;
        BoldShadow(hud.wandCueText);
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
    /// The victory overlay. After Act I's crystal (short) the shining crystal fills the middle and the dais' glowing
    /// runes the bottom, so the words and the countdown all go to the top. After the dawn (medium, full) the camera
    /// looks up along the light pillar into the gold sky in the roof's opening, so QuestHud moves the same block into
    /// the lower third (QuestHud.LayoutVictoryForDawn) and shows its own dark backing under it (DawnBacking).
    /// The block is one rectangle the width of the screen, its children placed from its top edge; the HUD skin's
    /// title banner is added to it too, so it moves with the title.
    /// </summary>
    private static void Victory(QuestHud hud, Transform root, Font font, Texture2D atlas)
    {
        RectTransform victory = ArenaSceneBuilder.UiRect("Victory", root, Top, Top, Vector2.zero, new Vector2(1280f, 300f));
        hud.victory = victory.gameObject.AddComponent<CanvasGroup>();
        hud.victory.interactable = false;
        hud.victory.blocksRaycasts = false;
        hud.victory.alpha = 0f;
        hud.victoryBacking = DawnBacking(victory, atlas);
        RectTransform shade = ArenaSceneBuilder.UiRect("Shade", victory, Top, Top, new Vector2(0f, 0f), new Vector2(1200f, 300f));
        hud.victoryShade = Image(shade, atlas, QuestHudAtlas.Glow, ArenaEditorUtil.Hex(0x02060A, 0.85f));
        // A second soft plate behind the numbers and the countdown (polish, 22 Nov: after the dawn they stood on the
        // brightest part of the picture, the freed crystal's shaft, where the shade above had faded out).
        // Two soft glows on top of each other: the glow cell fades from its middle, one alone left the lines on the light.
        // Centred on the small line and the countdown (y -225), where the shaft is brightest.
        RectTransform plate = ArenaSceneBuilder.UiRect("LinesPlate", victory, Top, Top, new Vector2(0f, -95f), new Vector2(1300f, 260f));
        Image(plate, atlas, QuestHudAtlas.Glow, ArenaEditorUtil.Hex(0x02060A, 1f));
        RectTransform plate2 = ArenaSceneBuilder.UiRect("LinesPlate2", victory, Top, Top, new Vector2(0f, -150f), new Vector2(820f, 150f));
        Image(plate2, atlas, QuestHudAtlas.Glow, ArenaEditorUtil.Hex(0x02060A, 0.95f));
        Text title = ArenaSceneBuilder.UiText("Title", victory, font, Top, Top, new Vector2(0f, -40f), new Vector2(1200f, 60f), 48,
                                              ArenaEditorUtil.Hex(0xE6FFF8), TextAnchor.MiddleCenter, "The crystal's magic is restored");
        title.fontStyle = FontStyle.Bold;
        BoldShadow(title);
        Text line = ArenaSceneBuilder.UiText("Line", victory, font, Top, Top, new Vector2(0f, -106f), new Vector2(1200f, 36f), 28,
                                             ArenaEditorUtil.Hex(0x9FFFE8), TextAnchor.MiddleCenter, "Its light flows back into the magical world");
        BoldShadow(line);
        DarkOutline(line);
        // The end texts by where the run ended (QuestHud.EndTexts): the built ones are Act I's (the short length).
        hud.victoryTitle = title;
        hud.victoryLine = line;
        hud.endTitleActOne = title.text;
        hud.endLineActOne = line.text;
        // The end screen's numbers (7.1): the first-try spells large, the ward hits and the time small.
        hud.victoryResult = ArenaSceneBuilder.UiText("Result", victory, font, Top, Top, new Vector2(0f, -148f), new Vector2(1200f, 48f), 38,
                                                     ArenaEditorUtil.Hex(0xE6FFF8), TextAnchor.MiddleCenter, "");
        hud.victoryResult.fontStyle = FontStyle.Bold;
        BoldShadow(hud.victoryResult);
        hud.victorySmall = ArenaSceneBuilder.UiText("Small", victory, font, Top, Top, new Vector2(0f, -196f), new Vector2(1200f, 30f), 24,
                                                    TextColor, TextAnchor.MiddleCenter, "");
        BoldShadow(hud.victorySmall);
        DarkOutline(hud.victorySmall);
        hud.victoryCountdown = ArenaSceneBuilder.UiText("Countdown", victory, font, Top, Top, new Vector2(0f, -236f), new Vector2(1000f, 30f), 22,
                                                        TextColor, TextAnchor.MiddleCenter, "A new quest begins in 14 s");
        BoldShadow(hud.victoryCountdown);
        DarkOutline(hud.victoryCountdown);
    }

    /// <summary>
    /// The end screen's own dark backing after the dawn (built off; QuestHud shows it): a band across the whole width
    /// from below the screen's bottom edge up past the title, dark (#02060A at 0.74) under the words, fading out above
    /// them through a slice of the atlas' soft glow, so the lower third reads like a film's and the sky above stays clear.
    /// In the block's space: its top 110 px above the block's top edge, the fade the top 100 px of it.
    /// </summary>
    private static GameObject DawnBacking(RectTransform victory, Texture2D atlas)
    {
        const float above = 110f, fade = 100f, height = 520f;
        Color dark = ArenaEditorUtil.Hex(0x02060A, 0.74f);
        RectTransform backing = ArenaSceneBuilder.UiRect("DawnBacking", victory, Top, Top, new Vector2(0f, above), new Vector2(2600f, height));
        RectTransform solid = ArenaSceneBuilder.UiRect("Solid", backing, Centre, Centre, Vector2.zero, Vector2.zero);
        solid.anchorMin = Vector2.zero;
        solid.anchorMax = Vector2.one;
        solid.offsetMin = Vector2.zero;
        solid.offsetMax = new Vector2(0f, -fade);
        var fill = solid.gameObject.AddComponent<Image>();
        fill.color = dark;
        fill.raycastTarget = false;
        RectTransform edge = ArenaSceneBuilder.UiRect("Fade", backing, Top, Top, Vector2.zero, new Vector2(0f, fade));
        edge.anchorMin = new Vector2(0f, 1f);
        edge.anchorMax = new Vector2(1f, 1f);
        edge.sizeDelta = new Vector2(0f, fade);
        RawImage glow = Image(edge, atlas, QuestHudAtlas.Glow, dark);
        // The glow cell's middle column from its centre (alpha 1) up to its top edge (alpha 0): a soft vertical fade.
        Rect cell = QuestHudAtlas.Uv(QuestHudAtlas.Glow);
        glow.uvRect = new Rect(cell.x + cell.width * 0.496f, cell.y + cell.height * 0.5f, cell.width * 0.008f, cell.height * 0.5f);
        backing.gameObject.SetActive(false);
        return backing.gameObject;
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
        //      (QuestHud hides it while all is well: it shows with F1 or a bad status)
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
                                               "No Kinect: mouse = wand · 1 thrust · 2 circle · 3 zigzag · 4 swipe up · 0 = miss · Enter = skip · R = restart · F2 = practice arena · F3 = length");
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

    /// <summary>A thin dark outline under the drop shadow: words over bright light (the crystal, the dawn's shaft) keep their edges.</summary>
    private static void DarkOutline(Text text)
    {
        Outline outline = null;
        foreach (Outline o in text.GetComponents<Outline>()) outline = o;     // Outline derives from Shadow: look for it by type
        if (outline == null) outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.7f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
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
