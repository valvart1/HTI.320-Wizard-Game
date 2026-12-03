using System;
using System.Globalization;
using KinectWand;
using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// The quest's part of the heads-up display (canvas "QuestHud", built by QuestHudBuilder). The Kinect status
    /// chip, the slow-Kinect warning and the fake-mode help are the arena's ArenaHud on the same canvas. The player
    /// stands about 2 m from the screen and the resting hand puts the wand low in the picture, so the words are
    /// big and at the top. This script shows:
    ///  - the objective card, top centre: the gesture icon in the spell's colour, "IGNITE · thrust the wand
    ///    forward", the objective (with a step counter "1 of 2" for a stage of two steps), and one progress pip per
    ///    stage of the current act in this run (done, current pulsing, to do; up to six), with the act's name in
    ///    medium and full. It shows the next obstacle as soon as the camera starts walking there, and the next boss
    ///    phase's as its reaction starts. Every text and icon comes from the step's row and its spell's entry
    ///    (StepTexts), so the Shield's follow the Shield entry. A carry (the plank, the key) says how to steer it
    ///  - the code door (3.2): the card "Type the code on the box" with the keypad icon, four slots that fill as the
    ///    keys arrive with "* clears" under them, and a drawing of the box with an arrow toward its side of the
    ///    screen; without a usable keypad "Type the code on the keyboard" with a keyboard and "Backspace clears"
    ///    (the door never opens by itself: THE PLAYER DOES IT)
    ///  - the target marker: the gesture's icon floating above the current target from the first moment, with a
    ///    dot that traces the movement, so one look says where and what (also on the diving dragon)
    ///  - the drop zone of a carry: a ring around the point the plank or the key has to reach; it flashes when the
    ///    object is in it
    ///  - the hint below the card: what to do after a miss, a wrong spell or two unrecognized gestures in a row;
    ///    while the player seems stuck the hints take turns and pulse (QuestDirector.Help; at the highest help
    ///    "Point anywhere and ..."); an attack's cue ("Fire! Draw a circle", at the dive "Now: point and thrust")
    ///    from its wind-up until it ends; the dive's warning from the take-off (not at the dive phase's end: its
    ///    crash-landing, or a take-off into the gatehouse veer); the portcullis' "Break the chain before it rises"
    ///    while the dragon heaves. The fight's words follow its rows (the fight plan, QuestFightPlan: any count, a
    ///    phase that is off never shows); whether a fight step needs aiming follows its kind, not the yard's targets
    ///  - captions, lower middle, in italics: the story's lines (the code found, the young dragon, its flight, the
    ///    first ward hit, the crystal waking and the vision, the acts' names, the dragon's death, the dawn) and the
    ///    operator's choice of the next run's length
    ///  - the wand cues (2.7, medium and full): "Lower your wand" in rests of 4 s or more, "Keep your wand ready"
    ///    between attacks, "Raise your wand" when a target goes live after a rest
    ///  - the presence message in the lower third, off the targets: "Step in front of the Kinect", "Kinect not
    ///    found", ...; at the code door "Type the code on the box" (or "... on the keyboard") instead
    ///  - nothing at the title screen (QuestDirector.Title.cs): the whole HUD canvas (the status chip too) is off from
    ///    TitleShown to TitleEnded, then as it was (H or -arena-no-hud); the title's prompts are TITLE FX's
    ///  - the Keeper's subtitles (QuestHud.Narrator.cs), on a canvas of their own at the bottom: also at the title
    ///  - the pointer ring: where the game thinks the wand points (the wand model is not at that point); it
    ///    brightens on the target and hides while the wand is not tracked
    ///  - the end screen (7.1): the title by where the run ended, the first-try spells, ward hits, the steps the
    ///    operator skipped (if any) and the time, and the countdown to the next quest; at the top after Act I's
    ///    crystal, in the lower third on its own dark backing after the dawn (the camera looks up into the sky)
    ///  - the Kinect status chip (ArenaHud fills it) only with F1 or while a status is bad (UpdateChip, ChipAlarm):
    ///    it is for whoever runs the demo, not for the class
    /// Texts are only set when their content changes, and everything runs on unscaled time.
    /// </summary>
    public partial class QuestHud : MonoBehaviour
    {
        /// <summary>Stages are indexed by QuestStage; Victory has none.</summary>
        private const int Stages = (int)QuestStage.Victory;

        [Header("Scene references")]
        public Canvas canvas;
        public QuestEvents events;
        public QuestDirector director;
        public QuestAim aim;
        public PlankController plank;
        public QuestKeypad keypad;
        public QuestDragon dragon;
        public QuestLevel level;

        [Header("Objective card, top centre")]
        public CanvasGroup card;
        public RawImage gestureIcon;
        public Text spellLine;
        public Text objectiveLine;
        [Tooltip("Today's four pips (the short length's Act I), right-aligned on the card.")]
        public RawImage[] pips = new RawImage[4];
        [Tooltip("Two more pips to their left, for an act of up to six stages (medium's Act I).")]
        public RawImage[] extraPips = new RawImage[0];
        [Tooltip("The act's name under the pips (medium and full).")]
        public Text actLine;
        [Tooltip("The spell line's width with four pips; with six it is this less pipSpacing for each extra pip.")]
        public float spellLineWidth = 626f;
        public float pipSpacing = 28f;

        [Header("Hint, below the card")]
        public CanvasGroup hintPanel;
        public Text hint;
        public float hintSeconds = 5f;
        [Tooltip("The dive (5.3): the hint drops to the bottom of the screen, this far up and this wide (between the status chip and the wand cue, under the resting hand's ring), so the circling dragon is seen under the card.")]
        public float hintLowY = 36f;
        public float hintLowWidth = 520f;
        [Tooltip("While the player seems stuck, the hints take turns this often (seconds).")]
        public float stuckHintTurnSeconds = 5f;

        [Header("Target marker: the gesture's icon above the target")]
        public RectTransform marker;
        public CanvasGroup markerGroup;
        public RawImage markerIcon;
        [Tooltip("Dark copies of the icon behind it (its outline); they follow the icon's cell.")]
        public RawImage[] markerOutline = new RawImage[0];
        public RectTransform markerTracer;
        public RawImage markerTracerImage;
        [Tooltip("One trace of the movement takes this long (seconds), then it pauses for tracePause.")]
        public float traceSeconds = 1.3f;
        public float tracePause = 0.5f;
        [Tooltip("The marker floats this far (screen heights) above the target's aim circle; where that is too high, beside it.")]
        public float markerLift = 0.09f;
        [Tooltip("The highest the marker's centre may be (viewport), so it stays below the card and the hint.")]
        public float markerMaxY = 0.62f;

        [Header("Snap zone at the chasm")]
        public RectTransform snapZone;
        public RawImage snapZoneImage;

        [Header("The code door (3.2)")]
        public CanvasGroup codePanel;
        [Tooltip("The four slots' digits and frames, left to right.")]
        public Text[] codeSlots = new Text[0];
        public Graphic[] codeSlotFrames = new Graphic[0];
        public Text codeClears;
        public RawImage codeBox;
        public RawImage codeArrow;
        [Tooltip("The box's side of the screen: +1 right (the default stand, decision 10), -1 left. The arrow points there.")]
        public int boxSide = 1;

        [Header("Captions, lower middle")]
        public CanvasGroup captionGroup;
        public Text caption;
        public float captionSeconds = 4.5f;

        [Header("Wand cues, bottom right (medium and full)")]
        public CanvasGroup wandCue;
        public RawImage wandCueIcon;
        public Text wandCueText;

        [Header("Pointer ring")]
        public RectTransform pointer;
        public RawImage pointerImage;
        [Tooltip("Smoothing of the ring's movement (seconds); the Kinect sends 30 poses a second.")]
        public float pointerSmoothing = 0.06f;

        [Header("Status chip, bottom left (the arena's ArenaHud fills it)")]
        [Tooltip("The chip's 'Render ... fps' line: numbers for developers, shown only with the debug view (F1).")]
        public Text renderLine;
        public RectTransform statusChip;
        public Behaviour debugView;
        [Tooltip("The chip's height without and with the render line (pixels).")]
        public float chipHeight = 48f, chipHeightDebug = 66f;
        [Tooltip("The chip's fade (on StatusChip). The chip is for whoever runs the demo, so while all is well it stays out of the class's picture: it shows with the debug view or the presenter's panel (F1), or while a status is bad (ChipAlarm).")]
        public CanvasGroup statusChipGroup;
        [Tooltip("The presenter's panel (F1); found at the start when not set.")]
        public QuestPresenterOverlay presenter;
        [Tooltip("Seconds a bad status (no bridge, the sensor lost, nobody in front of the Kinect, another protocol) must last before the chip comes up, so a blip does not flash it.")]
        public float chipAlarmSeconds = 1f;
        [Tooltip("The same for the soft ones, which come and go in normal play (the wand hand not tracked, a slow Kinect).")]
        public float chipSoftAlarmSeconds = 3f;
        [Tooltip("Seconds the chip stays up after all is well again (it does not blink with a status that wavers).")]
        public float chipHoldSeconds = 3f;
        [Tooltip("A live Kinect slower than this (frames per second) is a soft alarm (the arena's warning uses the same limit).")]
        public float chipSlowKinectFps = 24f;

        [Header("Presence message, lower third")]
        public CanvasGroup presence;
        public Text presenceTitle;
        public Text presenceLine;
        [Tooltip("Seconds the sensor must be unavailable before the message says the Kinect is missing (a short stall only says 'waiting').")]
        public float sensorMissingSeconds = 4f;
        [Tooltip("Seconds the wand hand must be lost (at an obstacle) before the message asks to raise it.")]
        public float untrackedSeconds = 1.5f;

        [Header("Victory overlay: the end screen (7.1)")]
        public CanvasGroup victory;
        public Text victoryCountdown;
        [Tooltip("The overlay's title and subtitle: their texts depend on where the run ended (QuestHud.EndTexts).")]
        public Text victoryTitle;
        public Text victoryLine;
        [Tooltip("\"First-try spells 10 of 12\" and \"Ward hits 1 · Time 4:54\".")]
        public Text victoryResult;
        public Text victorySmall;
        [Tooltip("Seconds after the victory before the overlay comes up (the finale plays first).")]
        public float victoryDelay = 1.5f;
        [Tooltip("The dark glow behind the end screen's texts. After the dawn (medium, full) it grows and darkens: the texts lie over the bright crystal's shaft.")]
        public RawImage victoryShade;
        public Vector2 victoryShadeDawnSize = new Vector2(1500f, 400f);
        [Range(0f, 1f)] public float victoryShadeDawnAlpha = 1f;
        [Tooltip("After the dawn (medium, full) the camera looks up along the light pillar into the gold sky, and the end screen moves off the pillar into the lower third, on this dark backing of its own (built off; a child of the overlay's block).")]
        public GameObject victoryBacking;
        [Tooltip("After the dawn: the overlay block's top edge this far above the bottom of the screen (pixels at 1280 x 720). The title's banner then begins about 27 px below it, the countdown ends about 244 px below it, above the fake-mode help line.")]
        public float victoryDawnTop = 278f;
        [Tooltip("After the dawn: the subtitle, the numbers, the small line and the countdown close up under the title (their top edges, pixels below the block's top edge; built at -106, -148, -196, -236), so the block fits the lower third.")]
        public float[] victoryDawnLineY = { -108f, -140f, -184f, -214f };

        [Header("Texts")]
        public string steeringTitle = "Carry the plank over the gap";
        public string steeringLine = "Move the wand: bring the plank into the ring";
        [Tooltip("The key's carry at the gate (4.2).")]
        public string keySteeringTitle = "Carry the key to the lock";
        public string keySteeringLine = "Move the wand: bring the key into the ring";
        [Tooltip("{0} = the target (lantern), {1} = the gesture (thrust the wand forward). The pointer follows the hand, not the wand's direction, so the hint talks about the ring.")]
        public string aimHintFormat = "Put the ring on the {0}, then {1}";
        [Tooltip("A step with no aiming (the Shield): {0} = the gesture, capitalised (\"Draw a circle\").")]
        public string noAimHintFormat = "{0} to raise your shield";
        public string notRecognizedHint = "Hold the wand still at your chest, then ";
        [Tooltip("1 Dec user study: a circle still being drawn after longCircleSeconds gets this hint (the spell is judged only once the wand rests; the player had circled for 4-6 s waiting for the shield).")]
        public string longCircleHint = "One circle, then stop: the spell comes when the wand rests";
        public float longCircleSeconds = 3f;
        [Tooltip("1 Dec user study: a thrust step's first unrecognized gesture gets this hint (short jabs were not taken for a thrust).")]
        public string thrustRetryHint = "One firm thrust: push the wand straight out from your chest";
        [Tooltip("The highest help (AimAnywhere): the ring counts anywhere. {0} = the gesture (\"thrust the wand forward\"). The player still casts.")]
        public string aimAnywhereHintFormat = "Point anywhere and {0}";
        public string helpedLine = "The temple lends you its magic";
        [Tooltip("{0} = the next target. Shown for a cast while the camera walks.")]
        public string busyHintFormat = "Wait until you reach the {0}";
        public string countdownFormat = "A new quest begins in {0} s";
        [Tooltip("The end texts of a run that ends with Act I's crystal (short): set by the HUD builder to the overlay's texts.")]
        public string endTitleActOne = "";
        public string endLineActOne = "";
        [Tooltip("The end texts of a run that ends after the dawn (medium, full; QUEST-SPEC-ACTS-2-3.md 7.1).")]
        public string endTitleDawn = "The light is free";
        public string endLineDawn = "The dragon is dead. Dawn breaks over the castle.";
        [Tooltip("The end texts of a run that ends at the open gate (medium before Act III is built, 7.2).")]
        public string endTitleGate = "The yard waits beyond ...";
        public string endLineGate = "";
        public string resultFormat = "First-try spells {0} of {1}";
        public string wardFormat = "Ward hits {0}";
        public string timeFormat = "Time {0}";
        [Tooltip("Steps the operator skipped (Enter or N): put before the time on the end screen's small line when there are any.")]
        public string skippedFormat = "Skipped {0}";
        [Header("Texts: the code door")]
        public string codeTitle = "THE CODE · step to the box";
        [Tooltip("No usable keypad (the box is not the wizard box, its keypad is off, the board is not connected or was unplugged): the code is typed on the computer's keyboard.")]
        public string codeTitleKeyboard = "THE CODE";
        public string codeLineKeyboard = "Type the code on the keyboard";
        public string codeClearsText = "* clears";
        public string codeClearsKeyboard = "Backspace clears";
        public string codeWrongHint = "Not the code. Look at the door again";
        public string codeHelpHint = "The box shows the code too";
        [Tooltip("The code door's help without a keypad (after 2 wrong codes or 40 s): there is no box to show the digits.")]
        public string codeHelpHintKeyboard = "The code is the four numbers on the door";
        public string codeHashHint = "No # needed: the door checks the fourth digit";
        public string codeBackHint = "Step back onto the mark and raise your wand";
        public string codeAwayTitle = "Type the code on the box";
        public string codeAwayTitleKeyboard = "Type the code on the keyboard";
        public string codeAwayLine = "Then step back onto the mark and raise your wand";
        [Tooltip("After the right code (or the operator's skip) the card keeps the code's title and says the door opens, until the next obstacle's stage begins (polish, 22 Nov).")]
        public string codeOpenTitle = "THE CODE";
        public string codeOpenLine = "The door opens";
        [Tooltip("The right code: the panel stays this long, its slots flare in codeRightColor.")]
        public float codeRightSeconds = 1.6f;
        [Header("Texts: attacks and captions")]
        [Tooltip("At each wind-up: {0} = the Shield's gesture, capitalised (\"Fire! Draw a circle\").")]
        public string attackCueFormat = "Fire! {0}";
        public string attackBusyHint = "Wait for its fire ...";
        [Tooltip("The dive (5.3): from the take-off until the dive, while it circles (a cast then is Busy), at the dive, and a Shield's gesture in the dive.")]
        public string diveTakeOffHint = "When it dives, thrust light into its eyes";
        public string diveBusyHint = "Wait for it to dive ...";
        public string diveCue = "Now: point and thrust";
        public string diveShieldHint = "A shield cannot stop it. Thrust light into its eyes!";
        [Tooltip("The portcullis (5.4): while the pinned dragon heaves (Disintegration breaks the chain that holds the portcullis).")]
        public string heaveHint = "Break the chain before it rises";
        [Tooltip("A cast during a boss reaction (2.6): it is kept for the next phase.")]
        public string reactBusyHint = "Wait for the dragon ...";
        public string captionCode = "The light finds a code on the door.";
        public string captionYoungDragon = "A dragon. Raise your shield.";
        public string captionFlees = "It flees upward.";
        [Tooltip("The first fire ward hit of a run: {0} = the Shield's gesture (\"draw a circle\").")]
        public string captionFirstWardHit = "It broke through. Your ward caught it: {0} to turn it back.";
        public string captionNextLength = "Next quest: {0}";
        [Tooltip("The sanctum's new ending (3.5, medium and full): 1 s and (endingVisionAt + 1) s after the crystal's success (Ignite: the crystal woken with light).")]
        public string captionCrystalWakes = "The crystal wakes.";
        public string captionVision = "Its heart lies above, in the dragon's cave.";
        [Tooltip("ActStarted(n): the act's name as a caption (no title card, no fade). Index 0 = act 1 (none: the run just began).")]
        public string[] actCaptions = { "", "The Ascent", "The Dragon" };
        [Tooltip("The dragon dies (5.4) and the dawn (5.6).")]
        public string captionDead = "It is over.";
        public string captionDawn = "The light is free.";
        [Tooltip("Act captions (\"The Ascent\") stay up this long.")]
        public float actCaptionSeconds = 4f;
        [Header("Texts: the wand cues (2.7)")]
        public string cueLower = "Lower your wand";
        public string cueReady = "Keep your wand ready";
        public string cueRaise = "Raise your wand";
        [Tooltip("The acts' names (the card's act line in medium and full).")]
        public string[] actNames = { "THE TEMPLE", "THE ASCENT", "THE DRAGON" };

        [Header("Colours")]
        public Color pipOpenColor = new Color(0.56f, 0.63f, 0.74f, 0.45f);
        public Color pointerColor = new Color(0.9f, 0.94f, 1f, 1f);
        public Color hintColor = new Color(1f, 0.70f, 0.28f, 1f);
        [Tooltip("The code's colour: the numerals burn amber-white.")]
        public Color codeColor = new Color(1f, 0.86f, 0.62f, 1f);
        public Color codeWrongColor = new Color(1f, 0.35f, 0.3f, 1f);
        [Tooltip("The right code's flare on the slots and the card's \"The door opens\" (gold).")]
        public Color codeRightColor = new Color(1f, 0.82f, 0.32f, 1f);
        [Tooltip("The pinned dragon's pressure line (5.4): pale gold on the blue card, as the other hint texts read.")]
        public Color heaveHintColor = new Color(1f, 0.9f, 0.62f, 1f);
        [Tooltip("\"It is over.\" comes this long after the dragon starts to die (Death's headDownAt: the head goes down), not as the grate lands.")]
        public float captionDeadDelay = 2.3f;

        private enum CardContent { None, Stage, Steering, Code }

        // The director's phases of the storyline's later parts (GAMEPLAY / FLOW's: Ending 3.5, Reacting 5.0, Outro 5.6,
        // Jumping 8.2), looked up by name once, so this script compiles and behaves the same before and after they exist.
        private static readonly int PhaseEnding = PhaseNamed("Ending"), PhaseReacting = PhaseNamed("Reacting");
        private static readonly int PhaseOutro = PhaseNamed("Outro"), PhaseJumping = PhaseNamed("Jumping");

        private static int PhaseNamed(string name)
        {
            return Enum.TryParse(name, out QuestPhase phase) && Enum.IsDefined(typeof(QuestPhase), phase) ? (int)phase : -1;
        }

        private static bool Is(QuestPhase phase, int named) => named >= 0 && (int)phase == named;

        /// <summary>The words, colour and icon of one step's card and hints, all from its row and its spell's entry.</summary>
        public struct StepTexts
        {
            public string title, objective, aimHint, holdHint, busyHint, cue;
            public Color tint;
            public int cell;
            public bool valid;
        }

        private CardContent content = CardContent.None;
        private int contentStage = -1, contentStep = -1;
        private StepTexts shownTexts;
        private int done;                       // stages of the run solved so far
        private QuestStage lastStage = QuestStage.Lantern;  // the last stage that went live (the end texts follow it)
        private float iconPunch;
        private float hintUntil = float.NegativeInfinity;
        private Color hintShownColor;
        private int unrecognizedInRow;
        private float gestureSince = float.NaN;  // the gesture under way began (UpdateLongGesture); NaN while none
        private bool longGestureHinted;          // this gesture has had its "one circle" hint
        private float victoryAt = float.PositiveInfinity;
        private int countdownShown = -1;
        private Vector2 pointerShown = new Vector2(0.5f, 0.5f);
        private Vector2 pointerVelocity;
        private float pointerAlpha;
        private Vector2 markerShown, markerVelocity;
        private int markerStage = -1, markerStep = -1;
        private bool markerJump = true;
        private bool zoneWasIn;
        private float zoneFlash, zoneAlpha;
        private float unavailableSince = -1f, untrackedSince = -1f;
        private float chipAlarmSince = -1f, chipKeepUntil = float.NegativeInfinity;
        private string chipAlarmShown = "";     // the reason the chip is up for ("" = hidden or up only for F1)
        private string presenceShown = "";
        private float captionUntil = float.NegativeInfinity;
        private float codeFlash;
        private Color codeFlashColor;
        private bool attackCue, firstWardHitShown;
        private float raiseUntil = float.NegativeInfinity, restSince = -1f;
        private float lengthShownAt = float.NegativeInfinity;
        private int pipsShown = -1, pipsAct = -1;
        private PlankController[] carries = new PlankController[0];   // every carry's controller (the plank's, the key's)
        private bool codeCardKeys = true;       // the code card shows the keypad's words (false: the keyboard's)
        private bool diveWarned;                // the dive's "When it dives ..." is up (from the take-off until the dive)
        private bool deadShown;
        private float codeRightUntil = float.NegativeInfinity;  // the right code's panel and flare (codeRightSeconds)
        private bool codeOpenCard;              // the card says "The door opens" until the next stage begins
        private bool cardHeld;                  // a dragon stage's card waits until its step goes live (the dragon has landed)
        private bool stepAnswered;              // the live step's spell worked: no stuck hint until the next step
        private bool hintLow;                   // the hint sits at the bottom (the dive)
        private Vector2 hintTopAnchor, hintTopPivot, hintTopPosition, hintTopSize, hintTextTopSize;
        // Captions due later (the sanctum's ending: "The crystal wakes." at 1 s, the vision's line at 5 s).
        private readonly System.Collections.Generic.List<Due> dueCaptions = new System.Collections.Generic.List<Due>(4);

        private struct Due
        {
            public float at;
            public string text;
        }

        private bool Storyline => director != null && director.Length != QuestLength.Short;

        // ---------------------------------------------------------------- start and end

        private void Start()
        {
            if (events == null) events = QuestEvents.Instance;
            if (level == null) level = QuestLevel.Instance;
            if (events == null || events.spells == null)
            {
                enabled = false;
                return;
            }
            events.StageChanged += OnStageChanged;
            events.StepChanged += OnStepChanged;
            events.StageDone += OnStageDone;
            events.SpellSucceeded += OnSpellSucceeded;
            events.SpellFizzled += OnSpellFizzled;
            events.CarryStarted += OnCarryStarted;
            events.CameraMoveStarted += OnCameraMoveStarted;
            events.Victory += OnVictory;
            events.RunFinished += OnRunFinished;
            events.CodeShown += OnCodeShown;
            events.CodeKey += OnCodeKey;
            events.CodeChecked += OnCodeChecked;
            events.CodeDoorOpened += OnCodeDoorOpened;
            events.DragonStateChanged += OnDragonState;
            events.AttackStarted += OnAttackStarted;
            events.AttackEnded += OnAttackEnded;
            events.WardHit += OnWardHit;
            events.ActStarted += OnActStarted;
            events.ActEnded += OnActEnded;
            events.TitleShown += OnTitleShown;
            events.TitleEnded += OnTitleEnded;
            NarratorStart();      // the Keeper's subtitles (QuestHud.Narrator.cs)
            BossHudStart();       // the long fight's bars (QuestHud.Boss.cs)
            if (keypad != null) keypad.HelpGiven += OnCodeHelp;
            // Every carry's controller (the plank's, and the key's in Build 2): the drop-zone ring follows the one that carries.
            carries = FindObjectsByType<PlankController>(FindObjectsSortMode.None);
            if (carries.Length == 0 && plank != null) carries = new[] { plank };

            if (card != null) card.alpha = 0f;
            if (victory != null) victory.alpha = 0f;
            if (presence != null) presence.alpha = 0f;
            if (markerGroup != null) markerGroup.alpha = 0f;
            if (snapZoneImage != null) snapZoneImage.color = Color.clear;
            if (hint != null) hint.text = "";
            if (hintPanel != null)
            {
                hintPanel.alpha = 0f;
                var hintRect = (RectTransform)hintPanel.transform;
                hintTopAnchor = hintRect.anchorMin;
                hintTopPivot = hintRect.pivot;
                hintTopPosition = hintRect.anchoredPosition;
                hintTopSize = hintRect.sizeDelta;
                if (hint != null) hintTextTopSize = hint.rectTransform.sizeDelta;
            }
            if (codePanel != null) codePanel.alpha = 0f;
            if (captionGroup != null) captionGroup.alpha = 0f;
            if (wandCue != null) wandCue.alpha = 0f;
            if (victoryResult != null) victoryResult.text = "";
            if (victorySmall != null) victorySmall.text = "";
            if (presenter == null) presenter = FindAnyObjectByType<QuestPresenterOverlay>();
            if (statusChipGroup != null) statusChipGroup.alpha = ChipDebug ? 1f : 0f;
            lengthShownAt = QuestRun.NextChosenAt;
            LayoutCodePanel();
        }

        private void OnDestroy()
        {
            if (keypad != null) keypad.HelpGiven -= OnCodeHelp;
            if (events == null) return;
            events.TitleShown -= OnTitleShown;
            events.TitleEnded -= OnTitleEnded;
            NarratorDestroy();
            BossHudDestroy();
            events.StageChanged -= OnStageChanged;
            events.StepChanged -= OnStepChanged;
            events.StageDone -= OnStageDone;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.SpellFizzled -= OnSpellFizzled;
            events.CarryStarted -= OnCarryStarted;
            events.CameraMoveStarted -= OnCameraMoveStarted;
            events.Victory -= OnVictory;
            events.RunFinished -= OnRunFinished;
            events.CodeShown -= OnCodeShown;
            events.CodeKey -= OnCodeKey;
            events.CodeChecked -= OnCodeChecked;
            events.CodeDoorOpened -= OnCodeDoorOpened;
            events.DragonStateChanged -= OnDragonState;
            events.AttackStarted -= OnAttackStarted;
            events.AttackEnded -= OnAttackEnded;
            events.WardHit -= OnWardHit;
            events.ActStarted -= OnActStarted;
            events.ActEnded -= OnActEnded;
        }

        // ---------------------------------------------------------------- the words, from the rows (plain functions, tested)

        /// <summary>
        /// The card's and the hints' words for a step, built from its row and its spell's entry: "{SPELL} · {gesture}",
        /// the step's objective, "Put the ring on the {target}, then {gesture}" (a step with no aiming says only the
        /// gesture), the wind-up's cue. Nothing names a gesture but the entry's own label and icon, so the Shield's
        /// words follow the Shield entry (2.3). valid is false for a step without a spell (the code door, Victory).
        /// </summary>
        public static StepTexts TextsFor(QuestSpellTable table, QuestStage stage, int step, bool noAim, string aimFormat, string noAimFormat,
                                         string holdPrefix, string busyFormat, string cueFormat)
        {
            var t = new StepTexts { cell = QuestHudAtlas.Glow, tint = Color.white };
            QuestStageEntry row = table != null ? table.Stage(stage) : null;
            QuestStepEntry entryStep = row != null ? row.Step(step) : null;
            QuestSpellEntry spell = table != null ? table.ForStep(stage, step) : null;
            if (spell == null || entryStep == null) return t;
            t.valid = true;
            t.title = spell.displayName.ToUpperInvariant() + " · " + spell.gestureLabel;
            t.objective = entryStep.objective;
            t.aimHint = noAim ? string.Format(CultureInfo.InvariantCulture, noAimFormat, Capitalised(spell.gestureLabel))
                              : string.Format(CultureInfo.InvariantCulture, aimFormat, entryStep.targetName, spell.gestureLabel);
            t.holdHint = holdPrefix + spell.gestureLabel;
            t.busyHint = string.Format(CultureInfo.InvariantCulture, busyFormat, entryStep.targetName);
            t.cue = string.Format(CultureInfo.InvariantCulture, cueFormat, Capitalised(spell.gestureLabel));
            // Lift dark hues a little so they read on the dark card (as the arena's HUD does).
            t.tint = Color.Lerp(spell.tint.color, Color.white, 0.25f);
            t.cell = QuestHudAtlas.GestureCell(spell.gesture);
            return t;
        }

        /// <summary>"draw a circle" -> "Draw a circle".</summary>
        public static string Capitalised(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            return char.ToUpperInvariant(text[0]) + text.Substring(1);
        }

        /// <summary>
        /// What a wrong spell's hint calls the cast (2.3): the spell's name as the player sees it ("That was Ignira.",
        /// "That was Fendoz.": the entry's displayName).
        /// One gesture, one spell (decision 48), so the hint always names the spell. Only a table where two spells
        /// share the gesture (a stale QuestSpells.asset: QuestDirector says so at the start of the run) falls back to
        /// the gesture ("That was a circle.").
        /// </summary>
        public static string WhatWasCast(QuestSpellTable table, QuestSpellEntry spell, string gesture)
        {
            if (spell == null) return "not one of the quest's spells";
            int sharing = 0;
            if (table != null)
                foreach (QuestSpellEntry e in table.spells)
                    if (e != null && string.Equals(e.gesture, gesture, StringComparison.OrdinalIgnoreCase)) sharing++;
            return sharing > 1 ? GestureNoun(gesture) : spell.displayName;
        }

        /// <summary>A gesture as the player would say it: "a circle", "a sideways swipe".</summary>
        public static string GestureNoun(string gesture)
        {
            switch ((gesture ?? "").ToLowerInvariant())
            {
                case "thrust": return "a thrust";
                case "circle": return "a circle";
                case "zigzag": return "a zigzag";
                case "swipe_up": return "a swipe up";
                case "swipe_side": return "a sideways swipe";
                default: return "a " + gesture;
            }
        }

        private readonly System.Collections.Generic.Dictionary<int, StepTexts> textsCache = new System.Collections.Generic.Dictionary<int, StepTexts>();

        /// <summary>A step's texts (built once per step: the table does not change during a run).</summary>
        private StepTexts Texts(int stage, int step)
        {
            int key = stage * 16 + Mathf.Clamp(step, 0, 15);
            if (textsCache.TryGetValue(key, out StepTexts cached)) return cached;
            StepTexts built = BuildTexts(stage, step);
            textsCache[key] = built;
            return built;
        }

        private StepTexts BuildTexts(int stage, int step)
        {
            bool noAim = false;
            if (BossAttackRow(stage))
            {
                // A step of the dragon fight aims by its kind (QuestDragon.TargetIdFor: the noAim mouth for a breath or a
                // slash, the chest for a plate, the head for a dive). Its targets are routed only when the step goes live
                // (QuestDragon.RouteTargets), which can come after its card (the walk, StepChanged's order), and the
                // fight plan puts any kind at any step (a custom rage may open with its dive).
                noAim = QuestDragon.TargetIdFor(AttackOf(stage, step)) == QuestNames.DragonBreath;
            }
            else if (level != null && stage >= 0 && stage < Stages)
            {
                QuestTarget t = level.TargetFor((QuestStage)stage, Mathf.Max(0, step));
                noAim = t != null && t.noAim;
            }
            StepTexts texts = TextsFor(events.spells, (QuestStage)Mathf.Clamp(stage, 0, Stages), Mathf.Max(0, step), noAim, aimHintFormat, noAimHintFormat,
                                       notRecognizedHint, busyHintFormat, attackCueFormat);
            // The dive's cue is not "Fire!": at its wind-up (the bank and the head turned to the player) "Now: point and thrust" (5.3).
            if (texts.valid && AttackOf(stage, step) == QuestAttackKind.Dive) texts.cue = diveCue;
            return texts;
        }

        /// <summary>A stage of the big dragon's fight whose steps answer its attacks (not the portcullis, a Single).</summary>
        private bool BossAttackRow(int stage)
        {
            QuestStageEntry row = stage >= 0 && stage < Stages && events.spells != null ? events.spells.Stage((QuestStage)stage) : null;
            return row != null && row.usesDragon && row.act >= 3 && row.kind == QuestStageKind.Attack;
        }

        /// <summary>What a step answers (none for a stage without attacks).</summary>
        private QuestAttackKind AttackOf(int stage, int step)
        {
            QuestStageEntry row = stage >= 0 && stage < Stages && events.spells != null ? events.spells.Stage((QuestStage)stage) : null;
            QuestStepEntry s = row != null ? row.Step(Mathf.Max(0, step)) : null;
            return s != null ? s.attack : QuestAttackKind.None;
        }

        private StepTexts Current => Texts((int)events.Stage, director != null ? director.StepIndex : 0);

        /// <summary>The stage the boss's current move belongs to (during a reaction the next phase's stage has already begun).</summary>
        private QuestStage ComingStage => events.Stage;

        /// <summary>An attack stage of a dragon that has not come yet (hidden, or still dropping in): its card waits for the step.</summary>
        private bool DragonNotYetThere(QuestStage stage)
        {
            QuestStageEntry row = events != null && events.spells != null ? events.spells.Stage(stage) : null;
            if (row == null || row.kind != QuestStageKind.Attack || !row.usesDragon) return false;
            return dragon == null || dragon.State == QuestDragonState.Hidden || dragon.State == QuestDragonState.Arriving;
        }

        // ---------------------------------------------------------------- what happened

        private void OnStageChanged(QuestStage stage)
        {
            lastStage = stage;
            unrecognizedInRow = 0;
            attackCue = false;
            stepAnswered = false;
            codeOpenCard = false;
            // A dragon's attack stage whose dragon has not come yet (it drops in): its card waits for the landing (the step).
            cardHeld = DragonNotYetThere(stage);
            HideHint();
            ShowCard(IsCode(stage) ? CardContent.Code : CardContent.Stage, (int)stage, 0);
            if (director != null && director.Phase == QuestPhase.Waiting) ShowHint(codeBackHint, hintColor);
        }

        private void OnStepChanged(QuestStage stage, int step, int steps)
        {
            cardHeld = false;           // the step is live: the dragon is there (polish, 22 Nov: the card no longer spoils its arrival)
            stepAnswered = false;
            if (!IsCode(stage)) ShowCard(CardContent.Stage, (int)stage, step);
            // Back on the mark after the code door: the step is live, so "Step back onto the mark ..." has done its job.
            if (hint != null && hint.text == codeBackHint && !(attackCue || diveWarned)) HideHint();
            // "Raise your wand" when a target goes live after a rest of 4 s or more (2.7).
            if (Storyline && restSince >= 0f && Time.unscaledTime - restSince >= LowerWandRest) raiseUntil = Time.unscaledTime + 2f;
            restSince = -1f;
        }

        private void OnStageDone(QuestStage stage, float seconds, int misses, bool helped)
        {
            done = Mathf.Max(done, RunIndex + 1);
        }

        private void OnSpellSucceeded(QuestCast cast)
        {
            unrecognizedInRow = 0;
            stepAnswered = true;
            int stage = (int)events.Stage;
            // A stage's pip turns at its last step's success (a carry's here too, as today); StageDone for the code door.
            if (director == null || director.StepIndex + 1 >= director.StepCount || director.Phase != QuestPhase.Window) done = Mathf.Max(done, RunIndex + 1);
            iconPunch = 1f;
            attackCue = false;
            diveWarned = false;
            // Solved with the help (QuestDirector.Help: a near miss that counted, the ring anywhere) or by the operator's
            // skip: say so kindly instead of nothing. The player cast it: the help only guided (THE PLAYER DOES IT).
            QuestStageEntry row = events.spells.Stage(events.Stage);
            string helped = row != null && !string.IsNullOrEmpty(row.helpedText) ? row.helpedText : helpedLine;
            if (director != null && director.LastSuccessHelped && stage < Stages) ShowHint(helped, Current.valid ? Current.tint : hintColor);
            else HideHint();
            // The sanctum's new ending (3.5, medium and full): "The crystal wakes." at 1 s, the vision's line 1 s after it forms.
            if (Storyline && events.Stage == QuestStage.Crystal && row != null && row.endingVisionAt > 0f)
            {
                DueCaption(1f, captionCrystalWakes);
                if (!KeeperSpeaks) DueCaption(row.endingVisionAt + 1f, captionVision);     // the Keeper's k07 says it (QuestHud.Narrator.cs)
            }
        }

        /// <summary>A carry begins (the plank, the key): the card says how to steer it.</summary>
        private void OnCarryStarted(QuestTarget target)
        {
            ShowCard(CardContent.Steering, (int)events.Stage, 0);
        }

        /// <summary>The walk to the next obstacle starts: its card comes up now, so the player can get ready.</summary>
        private void OnCameraMoveStarted(int from, int to, float seconds)
        {
            // The last obstacle's words do not belong under the next one's card (but the way back from the box does:
            // after the code was typed on the box or the keyboard; not after the operator's skip).
            string how = director != null ? director.CodeDoorHow : "";
            bool backFromBox = events.Stage == QuestStage.CodeDoor && (how == "keypad" || how == "keyboard");
            if (backFromBox) ShowHint(codeBackHint, hintColor);
            else HideHint();
            QuestStage next = events.NextStage;
            // After the code door the card keeps "THE CODE / The door opens" until the next stage begins on arrival.
            if (codeOpenCard && events.Stage == QuestStage.CodeDoor) { restSince = Time.unscaledTime; return; }
            // The walk to a dragon's attack: its card waits until the dragon has come and the step is live (the last
            // obstacle's card fades out with its own words; the new one is filled in when the stage begins).
            cardHeld = DragonNotYetThere(next);
            if (next != QuestStage.Victory && !cardHeld) ShowCard(IsCode(next) ? CardContent.Code : CardContent.Stage, (int)next, 0);
            restSince = Time.unscaledTime;
        }

        private void OnVictory()
        {
            done = RunStageCount;
            HideHint();
            EndTexts(lastStage, out string title, out string line);
            if (victoryTitle != null && !string.IsNullOrEmpty(title) && victoryTitle.text != title) victoryTitle.text = title;
            if (victoryLine != null && line != null && victoryLine.text != line) victoryLine.text = line;
            victoryAt = Time.unscaledTime + victoryDelay;
            if (Storyline && lastStage == QuestStage.FinalCrystal) LayoutVictoryForDawn();
        }

        /// <summary>
        /// After the dawn the camera has craned up the light pillar toward the gold sky in the roof's opening: the end
        /// screen leaves the top (where the pillar and the sky are) for the lower third, its lines closed up, on its own
        /// dark backing; the glow behind it grows and darkens as before (the pillar's foot is still bright there).
        /// </summary>
        private void LayoutVictoryForDawn()
        {
            if (victory != null && victoryBacking != null)
            {
                var block = (RectTransform)victory.transform;
                block.anchorMin = block.anchorMax = new Vector2(0.5f, 0f);
                block.pivot = new Vector2(0.5f, 1f);
                block.anchoredPosition = new Vector2(0f, victoryDawnTop);
                Text[] lines = { victoryLine, victoryResult, victorySmall, victoryCountdown };
                for (int i = 0; i < lines.Length && i < victoryDawnLineY.Length; i++)
                {
                    if (lines[i] == null) continue;
                    RectTransform r = lines[i].rectTransform;
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, victoryDawnLineY[i]);
                }
                victoryBacking.SetActive(true);
            }
            if (victoryShade != null)
            {
                victoryShade.rectTransform.sizeDelta = victoryShadeDawnSize;
                Color c = victoryShade.color;
                c.a = victoryShadeDawnAlpha;
                victoryShade.color = c;
            }
        }

        /// <summary>
        /// The end screen's numbers (7.1) for the whole run: first-try spells of those asked; then ward hits (not in
        /// short), the steps the operator skipped (only when there were any) and the time.
        /// </summary>
        private void OnRunFinished(QuestRunResult r)
        {
            if (victoryResult != null) victoryResult.text = string.Format(CultureInfo.InvariantCulture, resultFormat, r.firstTry, r.asked);
            if (victorySmall != null) victorySmall.text = SmallLine(r, wardFormat, timeFormat, skippedFormat);
        }

        /// <summary>"Ward hits 1 · Skipped 1 · Time 4:54" (short: no ward hits; no "Skipped" when nothing was skipped). Plain function, tested.</summary>
        public static string SmallLine(QuestRunResult r, string wardFormat, string timeFormat, string skippedFormat)
        {
            var parts = new System.Collections.Generic.List<string>(3);
            if (r.length != QuestLength.Short) parts.Add(string.Format(CultureInfo.InvariantCulture, wardFormat, r.wardHits));
            if (r.skipped > 0) parts.Add(string.Format(CultureInfo.InvariantCulture, skippedFormat, r.skipped));
            parts.Add(string.Format(CultureInfo.InvariantCulture, timeFormat, QuestRunStats.Clock(r.time)));
            return string.Join(" · ", parts);
        }

        /// <summary>The hints of a cast that did nothing (QUEST-SPEC.md 3.3; QUEST-SPEC-ACTS-2-3.md 2.4, 2.6, 5.3).</summary>
        private void OnSpellFizzled(QuestFizzle why, QuestCast cast)
        {
            int stage = (int)events.Stage;
            if (why == QuestFizzle.Busy)
            {
                // A spell while the camera walks: tell the player to wait (other busy moments show their effect).
                int next = director != null ? (int)director.NextStage : Stages;
                if (director == null || cast.spell == null) return;
                if (director.Phase == QuestPhase.Travelling && next < Stages)
                {
                    StepTexts t = Texts(next, 0);
                    if (t.valid) ShowHint(t.busyHint, hintColor);
                }
                else if (Is(director.Phase, PhaseReacting))
                {
                    // A boss reaction (2.6): the cast is kept for the next phase, or it is too early.
                    ShowHint(reactBusyHint, hintColor);
                }
                else if (director.Phase == QuestPhase.Window && !attackCue)
                {
                    bool circling = dragon != null && (dragon.State == QuestDragonState.Circling || dragon.State == QuestDragonState.TakingOff);
                    ShowHint(circling || AttackOf(stage, director.StepIndex) == QuestAttackKind.Dive ? diveBusyHint : attackBusyHint, hintColor);
                }
                return;
            }
            if (stage >= Stages) return;
            StepTexts texts = Current;
            if (!texts.valid) return;
            if (why == QuestFizzle.NotRecognized)
            {
                // One unrecognized gesture is normal; two in a row deserve advice. A thrust step gets its own at once
                // (1 Dec: short jabs were not taken for a thrust; the player kept jabbing).
                unrecognizedInRow++;
                if (unrecognizedInRow == 1 && StepGestureIs("thrust")) ShowHint(thrustRetryHint, hintColor);
                else if (unrecognizedInRow >= 2) ShowHint(unrecognizedInRow % 2 == 0 || !StepGestureIs("thrust") ? texts.holdHint : thrustRetryHint, hintColor);
                return;
            }
            unrecognizedInRow = 0;
            if (why == QuestFizzle.OffTarget)
            {
                ShowHint(texts.aimHint, hintColor);
            }
            else if (why == QuestFizzle.WrongSpell)
            {
                // The Shield's gesture in the dive raises a brief shield that does not stop it (5.3).
                QuestSpellEntry shield = events.spells.For(QuestSpell.Shield);
                bool shieldInDive = shield != null && string.Equals(cast.gesture, shield.gesture, StringComparison.OrdinalIgnoreCase) &&
                                    AttackOf(stage, director != null ? director.StepIndex : 0) == QuestAttackKind.Dive;
                if (shieldInDive) ShowHint(diveShieldHint, texts.tint);
                else ShowHint("That was " + WhatWasCast(events.spells, cast.spell, cast.gesture) + ".\n" + texts.aimHint, hintColor);
            }
        }

        // ---- the code door

        private static bool IsCode(QuestStage stage) => stage == QuestStage.CodeDoor;

        /// <summary>A keypad is in use (the box's, or the autopilot's simulated one); otherwise the code is typed on the computer's keyboard.</summary>
        private bool HasKeypad => keypad != null && keypad.Mode != "none";

        private void OnCodeShown(string code)
        {
            ShowCaption(captionCode);
            LayoutCodePanel();
            if (content == CardContent.Code) { content = CardContent.None; ShowCard(CardContent.Code, contentStage, 0); }
        }

        private void OnCodeKey(char key, string entry)
        {
            if (key == '#') ShowHint(codeHashHint, codeColor);
            if (key == '*') HideHint();
        }

        private void OnCodeChecked(bool right, int wrongCodes)
        {
            codeFlash = 1f;
            codeFlashColor = right ? codeRightColor : codeWrongColor;
            if (right)
            {
                // The right code (3.2: the slots and the door's numerals flare): the slots flare gold and the panel stays a
                // moment; the card says the door opens; one instruction under it: step back.
                codeRightUntil = Time.unscaledTime + codeRightSeconds;
                ShowCodeOpen();
                ShowHint(codeBackHint, codeColor);
            }
            else ShowHint(codeWrongHint, codeWrongColor);
        }

        /// <summary>The card after the door's code: "THE CODE / The door opens" in gold, until the next stage begins.</summary>
        private void ShowCodeOpen()
        {
            if (codeOpenCard) return;
            codeOpenCard = true;
            content = CardContent.Code;
            contentStage = (int)QuestStage.CodeDoor;
            Set(spellLine, codeOpenTitle, codeColor);
            Set(objectiveLine, codeOpenLine, codeRightColor);
            if (gestureIcon != null)
            {
                gestureIcon.uvRect = QuestHudAtlas.Uv(codeCardKeys ? QuestHudAtlas.Keypad : QuestHudAtlas.Keyboard);
                gestureIcon.color = codeRightColor;
            }
            iconPunch = 1f;
        }

        private void OnCodeHelp()
        {
            ShowHint(HasKeypad ? codeHelpHint : codeHelpHintKeyboard, codeColor, 8f);
        }

        private void OnCodeDoorOpened(string how)
        {
            if (how != "keypad" && how != "keyboard") HideHint();
            ShowCodeOpen();
        }

        // ---- the dragon

        private void OnDragonState(QuestDragonState state)
        {
            QuestStage stage = events.Stage, coming = ComingStage;
            switch (state)
            {
                case QuestDragonState.Arriving:
                    // The young dragon drops from the vault; the big one's arrival has no caption ("The Dragon" came with the gate).
                    if (stage == QuestStage.CorridorDragon) ShowCaption(captionYoungDragon);
                    break;
                case QuestDragonState.Fleeing:
                    if (stage == QuestStage.CorridorDragon) ShowCaption(captionFlees);
                    break;
                case QuestDragonState.WindUp:
                {
                    // The attack's cue: the card's gesture icon pulses, the hint says "Fire! Draw a circle" ("Now: point and thrust" at the dive).
                    attackCue = true;
                    diveWarned = false;
                    iconPunch = 1f;
                    StepTexts t = Current;
                    if (t.valid) ShowHint(t.cue, t.tint, 30f);
                    restSince = -1f;
                    break;
                }
                case QuestDragonState.TakingOff:
                case QuestDragonState.Circling:
                    // The dive's card comes up as it takes off (5.3): "When it dives, thrust light into its eyes", until the dive.
                    // Not while the dive phase's own end plays (its last dive's crash-landing fall, or its take-off into the
                    // gatehouse veer, whatever the fight plan's count): no dive of the phase is coming.
                    if ((coming == QuestStage.DragonDive || stage == QuestStage.DragonDive) && !DivePhaseEnding)
                    {
                        diveWarned = true;
                        attackCue = false;
                        StepTexts t = Texts((int)QuestStage.DragonDive, 0);
                        ShowHint(diveTakeOffHint, t.valid ? t.tint : hintColor, 30f);
                    }
                    break;
                case QuestDragonState.PullingUp:
                    attackCue = false;
                    break;
                case QuestDragonState.Dying:
                case QuestDragonState.Dead:
                    if (!deadShown && stage != QuestStage.CorridorDragon)
                    {
                        // "It is over." as its head goes down (Death's headDownAt), not as the grate lands (polish, 22 Nov).
                        deadShown = true;
                        HideHint();
                        if (state == QuestDragonState.Dying && captionDeadDelay > 0f) DueCaption(captionDeadDelay, captionDead);
                        else ShowCaption(captionDead);
                    }
                    break;
                case QuestDragonState.Idle:
                    restSince = Time.unscaledTime;
                    break;
            }
        }

        /// <summary>The dive phase's last dive is answered (or the phase skipped): its end move plays (QuestDragon.Exit.cs).</summary>
        private bool DivePhaseEnding => dragon != null && dragon.DivePhaseEnding;

        private void OnAttackStarted(QuestAttackKind kind, float seconds) { }

        private void OnAttackEnded(QuestAttackKind kind, bool answered)
        {
            attackCue = false;
            diveWarned = false;
            if (answered) { HideHint(); stepAnswered = true; }
        }

        private void OnWardHit(string by, int count, bool shown)
        {
            HideHint();
            if (firstWardHitShown || by == "Shade") return;
            firstWardHitShown = true;
            QuestSpellEntry shield = events.spells.For(QuestSpell.Shield);
            ShowCaption(string.Format(CultureInfo.InvariantCulture, captionFirstWardHit, shield != null ? shield.gestureLabel : ""));
        }

        // ---- the acts

        /// <summary>The act's name as a caption when acts 2 and 3 begin ("The Ascent", "The Dragon"; 3.5, 4.2).</summary>
        private void OnActStarted(int act)
        {
            pipsShown = -1;      // the pips and the act line follow the new act
            if (act >= 2 && act <= actCaptions.Length && !string.IsNullOrEmpty(actCaptions[act - 1])) ShowCaption(actCaptions[act - 1], actCaptionSeconds);
        }

        /// <summary>The dawn (5.6): "The light is free." when Act III's last stage has ended.</summary>
        private void OnActEnded(int act, bool questGoesOn)
        {
            if (act == 3 && !questGoesOn && !KeeperSpeaks) ShowCaption(captionDawn, 5.5f);     // the Keeper's k10 says it
        }

        /// <summary>The current stage's place in the run (the pips follow it).</summary>
        private int RunIndex => director != null ? Mathf.Max(0, director.RunIndex) : Mathf.Clamp((int)events.Stage, 0, pips.Length - 1);

        private int RunStageCount => director != null && director.RunStages.Length > 0 ? director.RunStages.Length : pips.Length;

        private float LowerWandRest => events.spells != null && events.spells.lowerWandRestSeconds > 0f ? events.spells.lowerWandRestSeconds : 4f;

        /// <summary>
        /// The end screen's title and subtitle by where the run ended (7.1, 7.2): Act I's crystal (short, or a
        /// length whose later stages are not built yet) keeps the overlay's texts as built; the open gate; the dawn.
        /// </summary>
        public void EndTexts(QuestStage last, out string title, out string line)
        {
            switch (last)
            {
                case QuestStage.Crystal: title = endTitleActOne; line = endLineActOne; break;
                case QuestStage.GateKey:
                case QuestStage.GateShades: title = endTitleGate; line = endLineGate; break;
                default: title = endTitleDawn; line = endLineDawn; break;
            }
        }

        // ---------------------------------------------------------------- the title screen (QuestDirector.Title.cs)

        private bool hiddenForTitle, hudBeforeTitle;

        /// <summary>The title: the whole HUD canvas off (the status chip too); TITLE FX draws the title's prompts.</summary>
        private void OnTitleShown()
        {
            if (canvas == null || hiddenForTitle) return;
            hiddenForTitle = true;
            hudBeforeTitle = canvas.enabled;     // off already with -arena-no-hud
            canvas.enabled = false;
        }

        /// <summary>
        /// After the dive (the screen is black): the HUD as it was before the title. A next length chosen during the title
        /// with F3 is not captioned now, over the lantern: the presenter's panel (F1) shows it.
        /// </summary>
        private void OnTitleEnded()
        {
            lengthShownAt = QuestRun.NextChosenAt;
            if (canvas == null || !hiddenForTitle) return;
            hiddenForTitle = false;
            canvas.enabled = hudBeforeTitle;
        }

        // ---------------------------------------------------------------- every frame

        private void Update()
        {
            UpdateSubtitles();     // on their own canvas, also while this one is off (the title): QuestHud.Narrator.cs
            if (canvas != null && !canvas.enabled) return;     // H or -arena-no-hud
            float dt = Time.unscaledDeltaTime, now = Time.unscaledTime;
            QuestPhase phase = director != null ? director.Phase : QuestPhase.Aiming;

            if (QuestRun.NextChosenAt > lengthShownAt)
            {
                lengthShownAt = QuestRun.NextChosenAt;
                ShowCaption(string.Format(CultureInfo.InvariantCulture, captionNextLength, QuestRun.Name(QuestRun.Next)), 2f);
            }
            for (int i = dueCaptions.Count - 1; i >= 0; i--)
            {
                if (now < dueCaptions[i].at) continue;
                if (phase != QuestPhase.Restarting) ShowCaption(dueCaptions[i].text);
                dueCaptions.RemoveAt(i);
            }
            UpdateCard(phase, dt, now);
            UpdateLongGesture(phase, now);
            UpdateHint(now);
            UpdateCode(phase, dt);
            UpdateCaption(now, dt);
            UpdateWandCue(phase, dt, now);
            UpdateMarker(phase, dt, now);
            UpdateSnapZone(phase, dt, now);
            UpdatePresence(phase, dt, now);
            UpdatePointer(phase, dt);
            UpdateVictory(now, dt);
            UpdateChip(phase, dt, now);
            UpdateBossHud(dt, now);     // the long fight's bars (QuestHud.Boss.cs)
        }

        /// <summary>F1: KinectWand's debug view or the presenter's panel (they come and go together).</summary>
        private bool ChipDebug => (debugView != null && debugView.enabled) || (presenter != null && presenter.shown);

        /// <summary>
        /// The status chip (Bridge, Sensor, Player; the frame rate joins them with F1) is for whoever runs the demo. It
        /// shows with F1, and by itself while a status is bad (ChipAlarm) for chipAlarmSeconds (a soft one for
        /// chipSoftAlarmSeconds), staying chipHoldSeconds after it clears; otherwise it stays out of the class's
        /// picture. Each time it comes up or goes by itself a "[QuestHud] status chip ..." line says why.
        /// </summary>
        private void UpdateChip(QuestPhase phase, float dt, float now)
        {
            bool debug = ChipDebug;
            if (renderLine != null && renderLine.enabled != debug)
            {
                renderLine.enabled = debug;
                if (statusChip != null) statusChip.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, debug ? chipHeightDebug : chipHeight);
            }
            if (statusChipGroup == null) return;

            WandInput wand = WandInput.Instance;
            string why = "";
            bool soft = false;
            if (wand != null)
            {
                // Nobody in front of the Kinect is fine at the end screen, while the player is at the box (2.5), and
                // on the way back from it (the hint says "Step back onto the mark ...").
                bool stepBack = hint != null && hint.text == codeBackHint && (phase == QuestPhase.Waiting || now < hintUntil);
                bool playerExpected = phase != QuestPhase.Victory && phase != QuestPhase.Restarting && !stepBack && !(director != null && director.AwayOk);
                why = ChipAlarm(wand.IsConnected, wand.IsVersionMismatch, wand.SensorStatus, wand.BridgeFps, wand.PlayerPresent, wand.IsTracked,
                                playerExpected, chipSlowKinectFps, out soft);
            }
            if (why.Length == 0) chipAlarmSince = -1f;
            else if (chipAlarmSince < 0f) chipAlarmSince = now;
            if (why.Length > 0 && now - chipAlarmSince >= (soft ? chipSoftAlarmSeconds : chipAlarmSeconds))
            {
                chipKeepUntil = now + chipHoldSeconds;
                if (why != chipAlarmShown)
                {
                    chipAlarmShown = why;
                    Debug.Log("[QuestHud] status chip shown: " + why);
                }
            }
            else if (chipAlarmShown.Length > 0 && now >= chipKeepUntil)
            {
                chipAlarmShown = "";
                Debug.Log("[QuestHud] status chip hidden: all is well");
            }
            float goal = debug || chipAlarmShown.Length > 0 ? 1f : 0f;
            if (!Mathf.Approximately(statusChipGroup.alpha, goal)) statusChipGroup.alpha = Mathf.MoveTowards(statusChipGroup.alpha, goal, dt * 4f);
        }

        /// <summary>
        /// Why the status chip should show by itself, "" while all is well (as a plain function, tested): no bridge
        /// (also in fake mode: the mouse and the keys play), another protocol, the sensor lost ("unavailable"), nobody in
        /// front of the Kinect while a player is expected; soft (they come and go in normal play): the wand hand not
        /// tracked, a live Kinect slower than slowFps. A replay ("replay") is fine.
        /// </summary>
        public static string ChipAlarm(bool connected, bool versionMismatch, string sensor, float bridgeFps, bool present, bool tracked,
                                       bool playerExpected, float slowFps, out bool soft)
        {
            soft = false;
            if (!connected) return "no bridge";
            if (versionMismatch) return "the bridge speaks another protocol";
            if (sensor == "unavailable") return "the sensor is lost";
            if (!present) return playerExpected ? "nobody in front of the Kinect" : "";
            soft = true;
            if (!tracked && playerExpected) return "the wand hand is not tracked";
            if (sensor == "ok" && bridgeFps > 0f && bridgeFps < slowFps) return "the Kinect is slow";
            soft = false;
            return "";
        }

        private void UpdateCard(QuestPhase phase, float dt, float now)
        {
            if (card == null) return;
            float goal;
            switch (phase)
            {
                case QuestPhase.Aiming:
                case QuestPhase.Steering:
                case QuestPhase.Code:
                case QuestPhase.Window:
                case QuestPhase.Waiting: goal = 1f; break;
                case QuestPhase.Succeeding:
                case QuestPhase.Placing: goal = 0.85f; break;
                case QuestPhase.Travelling: goal = 0.75f; break;   // already the next obstacle's card
                default: goal = 0f; break;                         // Starting, Victory, Restarting; Ending, Outro, Jumping
            }
            // A boss reaction (5.0): the next phase's stage has begun (its card came with StageChanged); its target goes live after it.
            if (Is(phase, PhaseReacting)) goal = 0.85f;
            // The sanctum's new ending (3.5): the card steps aside for the vision once the crystal's light climbs.
            if (phase == QuestPhase.Succeeding && EndingSoon && director.PhaseSeconds > 1.5f) goal = 0f;
            if (content == CardContent.None) goal = 0f;
            // The walk after the code door: the gold "The door opens" stays fully up.
            if (codeOpenCard && content == CardContent.Code && goal > 0f) goal = 1f;
            // A dragon's attack stage: no card until the dragon has come and the step is live (the walk in, its arrival).
            // (Any phase: the walk may start while the last obstacle's success still plays.) StepChanged ends it.
            if (cardHeld) goal = 0f;
            card.alpha = Mathf.MoveTowards(card.alpha, goal, dt * 3f);

            // Icon: a punch on success and at each wind-up; while the cue is up (from the Hint level on) it pulses.
            if (gestureIcon != null)
            {
                bool pulse = attackCue && director != null && director.Help >= QuestHelp.Hint;
                if (pulse && iconPunch <= 0.05f) iconPunch = 0.6f;
                if (iconPunch > 0f)
                {
                    iconPunch = Mathf.MoveTowards(iconPunch, 0f, dt * 2.5f);
                    float scale = 1f + 0.3f * iconPunch * iconPunch;
                    gestureIcon.rectTransform.localScale = new Vector3(scale, scale, 1f);
                }
            }
            UpdatePips(now);
        }

        /// <summary>Pips: one per stage of the current act in this run (short: today's four), done in the stage's colour, the current one pulsing, the rest dim.</summary>
        private void UpdatePips(float now)
        {
            int act = events.Act > 0 ? events.Act : 1;
            int first = 0, count = 0;
            QuestStage[] run = director != null ? director.RunStages : new QuestStage[0];
            for (int i = 0; i < run.Length; i++)
            {
                QuestStageEntry row = events.spells.Stage(run[i]);
                if (row == null || row.act != act) continue;
                if (count == 0) first = i;
                count++;
            }
            if (run.Length == 0) count = pips.Length;
            int slots = pips.Length + extraPips.Length;
            count = Mathf.Clamp(count, 0, slots);
            if (count != pipsShown || act != pipsAct) LayoutPips(count, act);
            int current = RunIndex - first;
            float pulse = 0.55f + 0.45f * Mathf.Sin(now * Mathf.PI * 2f / 1.2f);
            for (int i = 0; i < count; i++)
            {
                RawImage pip = PipAt(i, count);
                if (pip == null) continue;
                int runIndex = first + i;
                bool isDone = runIndex < done;
                int pipStage = run.Length > 0 && runIndex < run.Length ? (int)run[runIndex] : Mathf.Clamp(i, 0, Stages - 1);
                Color tint = PipTint(pipStage);
                Color c = isDone ? tint : i == current ? Color.Lerp(pipOpenColor, tint, pulse) : pipOpenColor;
                pip.color = c;
                pip.uvRect = QuestHudAtlas.Uv(isDone ? QuestHudAtlas.PipDone : QuestHudAtlas.PipOpen);
            }
        }

        /// <summary>The i-th of 'count' pips, left to right: today's four are the right-most, the extra ones to their left.</summary>
        private RawImage PipAt(int i, int count)
        {
            int extra = Mathf.Max(0, count - pips.Length);
            if (i < extra) return extraPips.Length >= extra ? extraPips[extraPips.Length - extra + i] : null;
            int j = i - extra + (pips.Length - Mathf.Min(count, pips.Length));
            return j >= 0 && j < pips.Length ? pips[j] : null;
        }

        private void LayoutPips(int count, int act)
        {
            pipsShown = count;
            pipsAct = act;
            int extra = Mathf.Max(0, count - pips.Length);
            for (int i = 0; i < extraPips.Length; i++)
                if (extraPips[i] != null) extraPips[i].gameObject.SetActive(i >= extraPips.Length - extra);
            // Fewer than four (an act of Acts II-III): the left-most of today's four go dark.
            for (int i = 0; i < pips.Length; i++)
                if (pips[i] != null) pips[i].gameObject.SetActive(i >= pips.Length - Mathf.Min(count, pips.Length));
            if (spellLine != null)
            {
                RectTransform r = spellLine.rectTransform;
                float width = spellLineWidth - extra * pipSpacing;
                if (!Mathf.Approximately(r.sizeDelta.x, width)) r.sizeDelta = new Vector2(width, r.sizeDelta.y);
            }
            if (actLine != null)
            {
                actLine.text = Storyline && act >= 1 && act <= actNames.Length ? actNames[act - 1] : "";
                actLine.enabled = actLine.text.Length > 0;
            }
        }

        private Color PipTint(int stage)
        {
            if (IsCode((QuestStage)stage)) return codeColor;
            StepTexts t = Texts(stage, 0);
            return t.valid ? t.tint : pipOpenColor;
        }

        private void ShowCard(CardContent what, int stage, int step)
        {
            if (what == content && stage == contentStage && step == contentStep) return;
            content = what;
            contentStage = stage;
            contentStep = step;
            if (stage < 0 || stage >= Stages) return;
            if (what == CardContent.Code)
            {
                // With a keypad (the box's, or the autopilot's simulated one) "Type the code on the box"; without one
                // the code is typed on the computer's keyboard (THE PLAYER DOES IT: the door never opens by itself).
                bool keys = HasKeypad;
                codeCardKeys = keys;
                Set(spellLine, keys ? codeTitle : codeTitleKeyboard, codeColor);
                QuestStepEntry s = events.spells.Stage((QuestStage)stage)?.Step(0);
                Set(objectiveLine, keys ? (s != null ? s.objective : codeAwayTitle) : codeLineKeyboard, objectiveLine != null ? objectiveLine.color : Color.white);
                if (gestureIcon != null)
                {
                    gestureIcon.uvRect = QuestHudAtlas.Uv(keys ? QuestHudAtlas.Keypad : QuestHudAtlas.Keyboard);
                    gestureIcon.color = codeColor;
                }
                shownTexts = default;
                return;
            }
            StepTexts t = Texts(stage, step);
            shownTexts = t;
            if (!t.valid) return;
            bool key = stage == (int)QuestStage.GateKey;
            Set(spellLine, what == CardContent.Steering ? (key ? keySteeringTitle : steeringTitle) : t.title, t.tint);
            string objective = what == CardContent.Steering ? (key ? keySteeringLine : steeringLine) : t.objective;
            int steps = events.spells.Stage((QuestStage)stage) != null ? Mathf.Max(1, events.spells.Stage((QuestStage)stage).StepCount) : 1;
            if (director != null && (int)director.RunStages.Length > 0 && stage == (int)events.Stage) steps = director.StepCount;
            if (what == CardContent.Stage && steps > 1)
                objective += string.Format(CultureInfo.InvariantCulture, "   <color=#9FB0C8>{0} of {1}</color>", step + 1, steps);
            Set(objectiveLine, objective, objectiveLine != null ? objectiveLine.color : Color.white);
            if (gestureIcon != null)
            {
                gestureIcon.uvRect = QuestHudAtlas.Uv(t.cell);
                gestureIcon.color = t.tint;
            }
        }

        private static void Set(Text text, string value, Color color)
        {
            if (text == null) return;
            if (text.text != value) text.text = value;
            if (text.color != color) text.color = color;
        }

        // ---------------------------------------------------------------- the hint

        private void ShowHint(string text, Color color, float seconds = -1f)
        {
            if (hint == null) return;
            if (hint.text != text) hint.text = text;
            hintShownColor = color;
            hintUntil = Time.unscaledTime + (seconds > 0f ? seconds : hintSeconds);
        }

        private void HideHint()
        {
            hintUntil = float.NegativeInfinity;
            SetHintAlpha(0f);
        }

        /// <summary>The hint fades as a whole: its panel when there is one, otherwise the text.</summary>
        private void SetHintAlpha(float alpha)
        {
            if (hintPanel != null)
            {
                if (!Mathf.Approximately(hintPanel.alpha, alpha)) hintPanel.alpha = alpha;
                return;
            }
            if (hint == null) return;
            Color c = hint.color;
            if (Mathf.Approximately(c.a, alpha)) return;
            c.a = alpha;
            hint.color = c;
        }

        /// <summary>
        /// The dive (5.3): the dragon circles high over the yard, where the hint strip hangs under the card; the hint
        /// moves to the bottom of the screen for the whole stage, so the circle and the wing-over are seen.
        /// </summary>
        private void PlaceHint()
        {
            bool low = Storyline && events.Stage == QuestStage.DragonDive && dragon != null;
            if (low == hintLow || hintPanel == null) return;
            hintLow = low;
            var rect = (RectTransform)hintPanel.transform;
            Vector2 bottom = new Vector2(0.5f, 0f);
            rect.anchorMin = rect.anchorMax = low ? bottom : hintTopAnchor;
            rect.pivot = low ? bottom : hintTopPivot;
            rect.anchoredPosition = low ? new Vector2(0f, hintLowY) : hintTopPosition;
            rect.sizeDelta = low ? new Vector2(hintLowWidth, hintTopSize.y) : hintTopSize;
            // The text keeps its margins inside the narrower strip (it shrinks or wraps to fit: QuestHudBuilder.Fit).
            if (hint != null && hint.rectTransform.parent == rect)
                hint.rectTransform.sizeDelta = low ? new Vector2(hintTextTopSize.x - (hintTopSize.x - hintLowWidth), hintTextTopSize.y) : hintTextTopSize;
        }

        private void UpdateHint(float now)
        {
            if (hint == null) return;
            PlaceHint();
            // Back on the mark and seen (after the code door): "Step back onto the mark ..." has done its job.
            bool stepBackDone = hint.text == codeBackHint && WandSeen && director != null && director.Phase != QuestPhase.Code &&
                                WandInput.Instance != null && WandInput.Instance.IsConnected;
            if (stepBackDone && now < hintUntil) HideHint();
            Color c;
            float alpha;
            if ((attackCue || diveWarned) && now < hintUntil)
            {
                // The attack's cue (and the dive's warning) pulses until the attack ends.
                c = hintShownColor;
                alpha = 0.8f + 0.2f * Mathf.Sin(now * Mathf.PI * 2f / 0.6f);
            }
            else if (now < hintUntil)
            {
                c = hintShownColor;
                alpha = Mathf.Clamp01((hintUntil - now) / 0.5f);   // fades over its last half second
            }
            else if (director != null && director.IsStuck && !stepAnswered && (int)events.Stage < Stages && Current.valid)
            {
                // Stuck at an obstacle: the hints take turns and pulse until something works.
                string text = StuckHint(Current, director.Help, Mathf.FloorToInt(director.StuckSeconds / Mathf.Max(1f, stuckHintTurnSeconds)));
                if (hint.text != text) hint.text = text;
                c = hintColor;
                alpha = 0.75f + 0.25f * Mathf.Sin(now * Mathf.PI * 2f / 1.6f);
            }
            else if (director != null && director.Phase == QuestPhase.Waiting && !stepBackDone)
            {
                if (hint.text != codeBackHint) hint.text = codeBackHint;
                c = hintColor;
                alpha = 1f;
            }
            else if (Heaving)
            {
                // The pinned dragon heaves (5.4): tension without a threat.
                if (hint.text != heaveHint) hint.text = heaveHint;
                c = heaveHintColor;
                alpha = 0.7f + 0.3f * Mathf.Sin(now * Mathf.PI * 2f / 2f);
            }
            else
            {
                c = hint.color;
                alpha = 0f;
            }
            c.a = hintPanel != null ? 1f : alpha;     // with a panel the panel fades, the text stays opaque on it
            if (hint.color != c) hint.color = c;
            SetHintAlpha(alpha);
        }

        /// <summary>
        /// The stuck hints, taking turns: how to aim and cast and how to hold the wand; at the highest help (the ring
        /// counts anywhere) that pointing anywhere will do. They guide; the player still casts (THE PLAYER DOES IT).
        /// At the portcullis the heaving's line takes its turn too.
        /// </summary>
        private string StuckHint(StepTexts t, QuestHelp help, int turn)
        {
            bool heave = Heaving;
            int turns = heave ? 3 : 2;
            int k = ((turn % turns) + turns) % turns;
            if (heave && k == 2) return heaveHint;
            string first = t.aimHint;
            if (help >= QuestHelp.AimAnywhere && !NoAimStep)
            {
                QuestSpellEntry spell = director != null ? director.StageSpell : null;
                if (spell != null) first = string.Format(CultureInfo.InvariantCulture, aimAnywhereHintFormat, spell.gestureLabel);
            }
            return k == 0 ? first : t.holdHint;
        }

        /// <summary>The sanctum crystal's success leads into the new ending (medium and full, 3.5): a long rest, the vision.</summary>
        private bool EndingSoon => director != null && Storyline && events.Stage == QuestStage.Crystal && director.EndingPlays;

        /// <summary>The portcullis' step is live and the pinned dragon heaves under it (5.4).</summary>
        private bool Heaving => director != null && director.Phase == QuestPhase.Aiming && events.Stage == QuestStage.DragonPortcullis &&
                                (dragon == null || dragon.State == QuestDragonState.Pinned);

        /// <summary>The live step's spell is cast with this gesture ("circle", "thrust", ...).</summary>
        private bool StepGestureIs(string gesture)
        {
            QuestSpellEntry spell = director != null ? director.StageSpell : null;
            return spell != null && string.Equals(spell.gesture, gesture, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// A circle drawn on and on (1 Dec user study): the spell is judged only once the wand rests, and a player who
        /// waits for the shield while still circling never gets it (her circles took 3-4 s and went round 1.5-2 times,
        /// then were dropped as too long). When a gesture has been under way for longCircleSeconds at a step that
        /// wants a circle, the hint says to stop; once per gesture.
        /// </summary>
        private void UpdateLongGesture(QuestPhase phase, float now)
        {
            bool live = director != null && (phase == QuestPhase.Aiming || phase == QuestPhase.Window) && director.GestureUnderWay;
            if (!live)
            {
                gestureSince = float.NaN;
                longGestureHinted = false;
                return;
            }
            if (float.IsNaN(gestureSince)) gestureSince = now;
            if (longGestureHinted || now - gestureSince < longCircleSeconds || !StepGestureIs("circle")) return;
            longGestureHinted = true;
            ShowHint(longCircleHint, hintColor, 6f);
            Debug.Log("[QuestHud] a gesture under way for " + longCircleSeconds.ToString("0.#", CultureInfo.InvariantCulture) + " s at a circle step: the \"one circle\" hint");
        }

        /// <summary>The live step needs no aiming (the Shield).</summary>
        private bool NoAimStep => director != null && director.StepTarget != null && director.StepTarget.noAim;

        // ---------------------------------------------------------------- the code panel

        /// <summary>The panel stands on the box's side of the screen, the arrow pointing to that edge.</summary>
        private void LayoutCodePanel()
        {
            if (codePanel == null) return;
            var rect = (RectTransform)codePanel.transform;
            float side = boxSide >= 0 ? 1f : -1f;
            rect.anchorMin = rect.anchorMax = new Vector2(side > 0f ? 1f : 0f, 0.5f);
            rect.pivot = new Vector2(side > 0f ? 1f : 0f, 0.5f);
            rect.anchoredPosition = new Vector2(-side * Mathf.Abs(rect.anchoredPosition.x), rect.anchoredPosition.y);
            if (codeArrow != null) codeArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, side > 0f ? 0f : 180f);
        }

        private void UpdateCode(QuestPhase phase, float dt)
        {
            if (codePanel == null) return;
            bool atDoor = (phase == QuestPhase.Code || (phase == QuestPhase.Travelling && events.NextStage == QuestStage.CodeDoor)) && keypad != null && keypad.Active;
            // The slots show with the keypad and without it (the computer's keyboard fills them too).
            bool keys = HasKeypad;
            if (atDoor && keys != codeCardKeys && content == CardContent.Code)
            {
                // The box was unplugged mid-stage (or came back): the card follows.
                content = CardContent.None;
                ShowCard(CardContent.Code, contentStage, 0);
            }
            bool rightShown = Time.unscaledTime < codeRightUntil;     // the right code's flare: the panel stays a moment
            float goal = atDoor || rightShown ? 1f : 0f;
            codePanel.alpha = Mathf.MoveTowards(codePanel.alpha, goal, dt * 3f);
            if (codePanel.alpha <= 0f) return;
            if (codeBox != null)
            {
                // The box on its stand with an arrow toward it; without a keypad a keyboard and no arrow.
                Rect uv = QuestHudAtlas.Uv(keys ? QuestHudAtlas.Box : QuestHudAtlas.Keyboard);
                if (codeBox.uvRect != uv) codeBox.uvRect = uv;
            }
            if (codeArrow != null && codeArrow.enabled != keys) codeArrow.enabled = keys;
            string entry = keypad.Shown;
            codeFlash = Mathf.MoveTowards(codeFlash, 0f, dt * (rightShown ? 0.8f : 1.6f));
            float punch = rightShown ? 1f + 0.28f * codeFlash * codeFlash : 1f;     // the right code: the digits swell and settle
            for (int i = 0; i < codeSlots.Length; i++)
            {
                if (codeSlots[i] == null) continue;
                string digit = i < entry.Length && entry[i] != '_' ? entry[i].ToString() : "";
                if (codeSlots[i].text != digit) codeSlots[i].text = digit;
                if (!Mathf.Approximately(codeSlots[i].rectTransform.localScale.x, punch)) codeSlots[i].rectTransform.localScale = new Vector3(punch, punch, 1f);
                Color c = Color.Lerp(codeColor, codeFlashColor, codeFlash);
                if (codeSlots[i].color != c) codeSlots[i].color = c;
                if (i < codeSlotFrames.Length && codeSlotFrames[i] != null)
                {
                    Color f = Color.Lerp(new Color(codeColor.r, codeColor.g, codeColor.b, digit.Length > 0 ? 0.9f : 0.45f), codeFlashColor, codeFlash);
                    if (codeSlotFrames[i].color != f) codeSlotFrames[i].color = f;
                }
            }
            string clears = keys ? codeClearsText : codeClearsKeyboard;
            if (codeClears != null && codeClears.text != clears) codeClears.text = clears;
        }

        // ---------------------------------------------------------------- captions

        /// <summary>A caption 'delay' seconds from now (the sanctum's ending).</summary>
        private void DueCaption(float delay, string text)
        {
            if (!string.IsNullOrEmpty(text)) dueCaptions.Add(new Due { at = Time.unscaledTime + delay, text = text });
        }

        private void ShowCaption(string text, float seconds = -1f)
        {
            if (caption == null || string.IsNullOrEmpty(text)) return;
            if (caption.text != text) caption.text = text;
            captionUntil = Time.unscaledTime + (seconds > 0f ? seconds : captionSeconds);
        }

        private void UpdateCaption(float now, float dt)
        {
            if (captionGroup == null) return;
            float goal = now < captionUntil - 0.6f ? 1f : 0f;
            captionGroup.alpha = Mathf.MoveTowards(captionGroup.alpha, goal, dt * 2.5f);
        }

        // ---------------------------------------------------------------- the wand cues (2.7)

        private void UpdateWandCue(QuestPhase phase, float dt, float now)
        {
            if (wandCue == null) return;
            string text = "";
            float turn = 0f;
            if (Storyline)
            {
                // Between attacks (the fireballs' and the breath's rests; the dive's circling): keep the wand ready.
                bool betweenFireballs = phase == QuestPhase.Window && dragon != null && !attackCue &&
                                        (dragon.State == QuestDragonState.Idle || dragon.State == QuestDragonState.Circling);
                // Rests of 4 s or more (2.7): the code door, the walks, long success effects, the sanctum's ending, the boss's reactions.
                bool longRest = phase == QuestPhase.Code || Is(phase, PhaseEnding) || Is(phase, PhaseReacting) ||
                                (phase == QuestPhase.Succeeding && EndingSoon) ||
                                (phase == QuestPhase.Travelling && director.mover != null && director.mover.SecondsLeft >= 1f && RestLength(phase) >= LowerWandRest) ||
                                (phase == QuestPhase.Succeeding && director.Row != null && director.Row.successSeconds >= LowerWandRest && director.PhaseSeconds < director.Row.successSeconds - 1f);
                if (now < raiseUntil) { text = cueRaise; turn = 90f; }
                else if (betweenFireballs) { text = cueReady; turn = 90f; }
                else if (longRest) { text = cueLower; turn = -90f; }
                // No wand pose to ask for while the player is away (at the box) or the wand hand is not seen, nor at the
                // code door, where the player types (polish, 22 Nov: "Lower your wand" while nobody was there).
                if (phase == QuestPhase.Code || !WandSeen) text = "";
            }
            bool show = text.Length > 0;
            if (show && wandCueText != null && wandCueText.text != text) wandCueText.text = text;
            if (show && wandCueIcon != null) wandCueIcon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, turn);
            wandCue.alpha = Mathf.MoveTowards(wandCue.alpha, show ? 1f : 0f, dt * 3f);
        }

        /// <summary>The player is there and the wand hand is tracked (true without a Kinect: the mouse and keys play).</summary>
        private static bool WandSeen
        {
            get
            {
                WandInput w = WandInput.Instance;
                return w == null || !w.IsConnected || w.IsFakeActive || (w.PlayerPresent && w.IsTracked);
            }
        }

        /// <summary>How long the walk under way lasts (the "lower your wand" cue only for rests of 4 s or more).</summary>
        private float RestLength(QuestPhase phase)
        {
            if (director == null || director.mover == null || level == null) return 0f;
            int path = level.PathIndex(director.mover.From, director.mover.To);
            return path >= 0 && level.paths[path] != null ? level.paths[path].seconds : 0f;
        }

        // ---------------------------------------------------------------- the target marker

        private void UpdateMarker(QuestPhase phase, float dt, float now)
        {
            if (marker == null || markerGroup == null || aim == null) return;
            int stage = (int)events.Stage;
            Vector2 target = Vector2.zero;
            bool show = (phase == QuestPhase.Aiming || DiveAiming(phase)) && stage < Stages && aim.TargetViewport(out target) && shownTexts.valid;
            float goal = show ? 1f : 0f;
            if (!show && markerGroup.alpha <= 0f) return;
            markerGroup.alpha = Mathf.MoveTowards(markerGroup.alpha, goal, dt * (show ? 2.5f : 4f));
            if (!show) return;

            int step = director != null ? director.StepIndex : 0;
            if (stage != markerStage || step != markerStep)
            {
                markerStage = stage;
                markerStep = step;
                StepTexts t = Texts(stage, step);
                if (markerIcon != null)
                {
                    markerIcon.uvRect = QuestHudAtlas.Uv(t.cell);
                    markerIcon.color = t.tint;
                }
                foreach (RawImage outline in markerOutline)
                    if (outline != null) outline.uvRect = QuestHudAtlas.Uv(t.cell);
                if (markerTracerImage != null) markerTracerImage.color = t.tint;
                markerJump = true;     // appear right at the new target, do not slide in from the old one
            }

            Vector2 place = MarkerPlace(target, aim.TargetScreenRadius(), aim.viewCamera != null ? aim.viewCamera.aspect : 16f / 9f, markerLift, markerMaxY);
            if (markerJump) markerShown = place;
            else markerShown = Vector2.SmoothDamp(markerShown, place, ref markerVelocity, 0.15f, Mathf.Infinity, dt);
            markerJump = false;
            marker.anchorMin = marker.anchorMax = markerShown;
            float pulse = 1f + 0.05f * Mathf.Sin(now * Mathf.PI * 2f / 1.2f);
            marker.localScale = new Vector3(pulse, pulse, 1f);
            UpdateTracer(Texts(stage, step).cell, now);
        }

        /// <summary>The dive's window (5.3): the diving dragon is aimed at, so the marker and the ring follow it like an Aiming target.</summary>
        private bool DiveAiming(QuestPhase phase)
        {
            return phase == QuestPhase.Window && attackCue && dragon != null && !NoAimStep &&
                   (dragon.State == QuestDragonState.WindUp || dragon.State == QuestDragonState.Diving);
        }

        /// <summary>
        /// Where the marker goes (viewport) for a target at 'target' with an aim circle of 'radius' screen heights:
        /// above the circle when that stays below maxY (the card and the hint are above it), otherwise beside the
        /// target, on the side away from the screen's middle (left for a centred target: the wand is on the right),
        /// so it never covers the target or the pointer ring on it. Plain function, checked by the self test.
        /// </summary>
        public static Vector2 MarkerPlace(Vector2 target, float radius, float aspect, float lift, float maxY)
        {
            float above = target.y + Mathf.Min(radius, 0.25f) + lift;
            if (above <= maxY) return new Vector2(Mathf.Clamp(target.x, 0.08f, 0.92f), Mathf.Max(0.2f, above));
            float side = (Mathf.Min(radius, 0.3f) + lift + 0.05f) / Mathf.Max(0.5f, aspect);
            float x = target.x <= 0.55f ? target.x - side : target.x + side;
            if (x < 0.07f || x > 0.93f) x = target.x <= 0.55f ? target.x + side : target.x - side;     // no room on that side
            return new Vector2(Mathf.Clamp(x, 0.07f, 0.93f), Mathf.Clamp(target.y + 0.04f, 0.2f, maxY));
        }

        /// <summary>The dot that draws the gesture over the icon, again and again.</summary>
        private void UpdateTracer(int cell, float now)
        {
            if (markerTracer == null || markerTracerImage == null) return;
            float cycle = traceSeconds + tracePause;
            float u = (now % cycle) / Mathf.Max(0.05f, traceSeconds);
            Color c = markerTracerImage.color;
            if (u > 1f)
            {
                c.a = 0f;
                markerTracerImage.color = c;
                return;
            }
            float pixels = marker.rect.width / QuestHudAtlas.CellPixels;     // the icon cell drawn at the marker's size
            markerTracer.anchoredPosition = TracePoint(cell, u) * pixels;
            float size = cell == 0 ? Mathf.Lerp(0.5f, 2.6f, u) : 1f;           // a thrust comes toward you: the dot grows
            markerTracer.localScale = new Vector3(size, size, 1f);
            c.a = cell == 0 ? 1f - u : Mathf.Clamp01(Mathf.Min(u, 1f - u) * 8f);
            markerTracerImage.color = c;
        }

        /// <summary>
        /// Where the tracing dot is at u (0..1) of the gesture, in the icon cell's pixels from its centre: the same
        /// strokes QuestGestureIcons paints (thrust 0 stays in the middle, circle 1 turns counter-clockwise from
        /// 110 degrees, zigzag 2 runs along its Z, swipe up 3 goes up the arrow, the sideways swipe 8 sweeps along
        /// its arc to the right).
        /// </summary>
        public static Vector2 TracePoint(int cell, float u)
        {
            u = Mathf.Clamp01(u);
            switch (cell)
            {
                case 1:
                {
                    float a = (110f + 300f * u) * Mathf.Deg2Rad;
                    return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 40f;
                }
                case 2: return Along(ZigzagStroke, u);
                case 3: return new Vector2(0f, Mathf.Lerp(-48f, 44f, QuestEase.Smoothstep(u)));
                case QuestHudAtlas.SwipeSide:
                {
                    float s = QuestEase.Smoothstep(u);
                    return new Vector2(Mathf.Lerp(-48f, 44f, s), -6f + 14f * Mathf.Sin(s * Mathf.PI));
                }
                default: return Vector2.zero;
            }
        }

        // The zigzag icon's polyline (QuestGestureIcons.Zigzag) relative to the cell's centre (64, 64).
        private static readonly Vector2[] ZigzagStroke = { new Vector2(-42f, 40f), new Vector2(38f, 40f), new Vector2(-38f, -34f), new Vector2(36f, -34f) };

        private static Vector2 Along(Vector2[] line, float u)
        {
            float total = 0f;
            for (int i = 0; i + 1 < line.Length; i++) total += Vector2.Distance(line[i], line[i + 1]);
            float goal = u * total;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                float length = Vector2.Distance(line[i], line[i + 1]);
                if (goal <= length) return Vector2.Lerp(line[i], line[i + 1], goal / Mathf.Max(1e-4f, length));
                goal -= length;
            }
            return line[line.Length - 1];
        }

        // ---------------------------------------------------------------- the snap zone at the chasm

        private void UpdateSnapZone(QuestPhase phase, float dt, float now)
        {
            if (snapZone == null || snapZoneImage == null || aim == null || aim.viewCamera == null || canvas == null) return;
            PlankController plank = Carrying();
            if (plank == null) return;
            bool show = phase == QuestPhase.Steering;
            zoneAlpha = Mathf.MoveTowards(zoneAlpha, show ? 1f : 0f, dt * 3f);
            if (zoneAlpha <= 0f)
            {
                if (snapZoneImage.color.a > 0f) snapZoneImage.color = Color.clear;
                return;
            }

            Vector3 v = aim.viewCamera.WorldToViewportPoint(plank.SnapPoint);
            if (v.z <= 0f) return;
            snapZone.anchorMin = snapZone.anchorMax = new Vector2(v.x, v.y);
            float height = ((RectTransform)canvas.transform).rect.height;
            float diameter = 2f * Mathf.Max(0.02f, plank.SnapZoneRadius) * height;
            if (!Mathf.Approximately(snapZone.sizeDelta.x, diameter)) snapZone.sizeDelta = new Vector2(diameter, diameter);

            // In the zone: a flash and full brightness ("locked"); outside it a calm pulse.
            bool inZone = plank.InSnapZone;
            if (inZone && !zoneWasIn) zoneFlash = 1f;
            zoneWasIn = inZone;
            zoneFlash = Mathf.MoveTowards(zoneFlash, 0f, dt * 2.5f);
            float scale = 1f + 0.3f * zoneFlash * zoneFlash;
            snapZone.localScale = new Vector3(scale, scale, 1f);
            StepTexts carried = Texts((int)events.Stage, 0);
            Color c = Color.Lerp(carried.valid ? carried.tint : pointerColor, Color.white, inZone ? 0.5f : 0f);
            c.a = zoneAlpha * (inZone ? 1f : 0.55f + 0.25f * Mathf.Sin(now * Mathf.PI * 2f / 1.1f));
            snapZoneImage.color = c;
        }

        /// <summary>
        /// The carry under way (the plank at the chasm, the key at the gate: the ring marks its slot, 4.2): the controller
        /// that follows the wand, else the one whose object is the stage's target, else the plank's.
        /// </summary>
        private PlankController Carrying()
        {
            // The director's 'plank' is the carry of the stage under way (the key's carrier at the gate: QuestDirector.Flow).
            if (director != null && director.plank != null && (director.plank.State == PlankState.Following || director.plank.State == PlankState.Snapping))
                return director.plank;
            PlankController byTarget = null;
            QuestTarget target = level != null ? level.TargetFor(events.Stage) : null;
            foreach (PlankController c in carries)
            {
                if (c == null) continue;
                if (c.State == PlankState.Following || c.State == PlankState.Snapping) return c;
                if (target != null && c.Carried == target) byTarget = c;
            }
            return byTarget != null ? byTarget : plank;
        }

        // ---------------------------------------------------------------- presence: can the Kinect see the player?

        private void UpdatePresence(QuestPhase phase, float dt, float now)
        {
            if (presence == null) return;
            string title = "", line = "";
            WandInput wand = WandInput.Instance;
            bool atObstacle = phase == QuestPhase.Aiming || phase == QuestPhase.Steering || phase == QuestPhase.Window;
            // (Not while the mouse and keys play: then the help line at the bottom says what to do. See QuestNoKinect.)
            if (wand != null && wand.IsConnected && !wand.IsFakeActive)
            {
                if (wand.SensorStatus == "unavailable")
                {
                    if (unavailableSince < 0f) unavailableSince = now;
                    if (now - unavailableSince >= sensorMissingSeconds)
                    {
                        title = "Kinect not found";
                        line = "Check its USB and power cables. Until then the mouse and the keys 1-4 play";
                    }
                    else if (now - unavailableSince >= 1f)
                    {
                        title = "Waiting for the Kinect...";
                        line = "If this lasts, check the Kinect's cables";
                    }
                }
                else
                {
                    unavailableSince = -1f;
                    // On the way back from the box the hint already says "Step back onto the mark ..." (not twice).
                    bool stepBackShown = hint != null && hint.text == codeBackHint && (phase == QuestPhase.Waiting || now < hintUntil);
                    if (!wand.PlayerPresent && phase != QuestPhase.Victory && !stepBackShown)
                    {
                        // At the code door the player may be at the box (or the keyboard): this card replaces "Step in front of the Kinect" (2.5).
                        bool atBox = director != null && director.AwayOk;
                        title = atBox ? (HasKeypad ? codeAwayTitle : codeAwayTitleKeyboard) : "Step in front of the Kinect";
                        line = atBox ? codeAwayLine : "Stand about 2 metres from the screen, facing it";
                    }
                }
                if (wand.IsTracked || !wand.PlayerPresent) untrackedSince = -1f;
                else if (untrackedSince < 0f) untrackedSince = now;
                if (title.Length == 0 && atObstacle && untrackedSince >= 0f && now - untrackedSince >= untrackedSeconds)
                {
                    title = "Raise your wand hand";
                    line = "The Kinect cannot see the hand that holds the wand";
                }
            }
            else
            {
                unavailableSince = untrackedSince = -1f;
            }

            bool show = title.Length > 0;
            if (show && title != presenceShown)
            {
                presenceShown = title;
                if (presenceTitle != null) presenceTitle.text = title;
                if (presenceLine != null) presenceLine.text = line;
            }
            float goal = show ? 1f : 0f;
            if (!Mathf.Approximately(presence.alpha, goal)) presence.alpha = Mathf.MoveTowards(presence.alpha, goal, dt * 4f);
        }

        // ---------------------------------------------------------------- the pointer ring

        /// <summary>
        /// Whether the pointer ring may show: while aiming, steering or in an attack's window, never during the wand
        /// attunement (QuestAttune.Active: the crystals are what to look at). A plain function.
        /// </summary>
        public static bool PointerPhase(QuestPhase phase, bool attuning) =>
            !attuning && (phase == QuestPhase.Aiming || phase == QuestPhase.Steering || phase == QuestPhase.Window);

        private void UpdatePointer(QuestPhase phase, float dt)
        {
            if (pointer == null || pointerImage == null || aim == null) return;
            bool active = PointerPhase(phase, QuestAttune.Active);
            bool onTarget = (phase == QuestPhase.Aiming || DiveAiming(phase)) && aim.IsOnTarget && !aim.AssistEverywhere;
            float goal = !active || !aim.IsTracked ? 0f : onTarget ? 1f : 0.8f;
            pointerAlpha = Mathf.MoveTowards(pointerAlpha, goal, dt * 4f);

            // Follow the pointer smoothly; jump when it was hidden, so it never slides in from an old place.
            if (pointerAlpha <= 0.01f && goal <= 0f)
            {
                if (pointerImage.color.a > 0f) pointerImage.color = Color.clear;    // hidden: nothing to move
                return;
            }
            if (pointerAlpha <= 0.01f) pointerShown = aim.Pointer;
            else pointerShown = Vector2.SmoothDamp(pointerShown, aim.Pointer, ref pointerVelocity, pointerSmoothing, Mathf.Infinity, dt);
            pointer.anchorMin = pointer.anchorMax = pointerShown;     // anchors are viewport coordinates: no maths needed

            Color c = onTarget && shownTexts.valid ? shownTexts.tint : pointerColor;
            c.a = pointerAlpha;
            pointerImage.color = c;
            float scale = onTarget ? 1.2f : 1f;
            if (!Mathf.Approximately(pointer.localScale.x, scale)) pointer.localScale = new Vector3(scale, scale, 1f);
        }

        private void UpdateVictory(float now, float dt)
        {
            if (victory == null) return;
            float goal = now >= victoryAt && (director == null || director.Phase == QuestPhase.Victory) ? 1f : 0f;
            victory.alpha = Mathf.MoveTowards(victory.alpha, goal, dt);
            if (victoryCountdown == null || director == null || goal <= 0f) return;
            int seconds = Mathf.CeilToInt(director.VictorySecondsLeft);
            if (seconds == countdownShown) return;
            countdownShown = seconds;
            victoryCountdown.text = string.Format(CultureInfo.InvariantCulture, countdownFormat, seconds);
        }
    }
}
