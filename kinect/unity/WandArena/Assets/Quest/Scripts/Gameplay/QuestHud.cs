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
    ///    forward", the objective, and four progress pips (done, current pulsing, to do). It shows the next
    ///    obstacle as soon as the camera starts walking there
    ///  - the target marker: the gesture's icon floating above the current target from the first moment, with a
    ///    dot that traces the movement, so one look says where and what
    ///  - the snap zone at the chasm: a ring around the point the plank has to reach; it flashes when the plank
    ///    is in it
    ///  - the hint below the card: what to do after a miss, a wrong spell or two unrecognized gestures in a row;
    ///    while the player seems stuck the hints take turns and pulse (QuestDirector.Help)
    ///  - the presence message in the lower third, off the targets: "Step in front of the Kinect", "Kinect not found", ...
    ///  - the pointer ring: where the game thinks the wand points (the wand model is not at that point); it
    ///    brightens on the target and hides while the wand is not tracked
    ///  - the victory overlay with the countdown to the next quest
    /// Texts are only set when their content changes, and everything runs on unscaled time.
    /// </summary>
    public class QuestHud : MonoBehaviour
    {
        private const int Stages = 4;

        [Header("Scene references")]
        public Canvas canvas;
        public QuestEvents events;
        public QuestDirector director;
        public QuestAim aim;
        public PlankController plank;

        [Header("Objective card, top centre")]
        public CanvasGroup card;
        public RawImage gestureIcon;
        public Text spellLine;
        public Text objectiveLine;
        [Tooltip("One pip per obstacle: Lantern, Chasm, Barrier, Crystal.")]
        public RawImage[] pips = new RawImage[Stages];

        [Header("Hint, below the card")]
        public CanvasGroup hintPanel;
        public Text hint;
        public float hintSeconds = 5f;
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

        [Header("Presence message, lower third")]
        public CanvasGroup presence;
        public Text presenceTitle;
        public Text presenceLine;
        [Tooltip("Seconds the sensor must be unavailable before the message says the Kinect is missing (a short stall only says 'waiting').")]
        public float sensorMissingSeconds = 4f;
        [Tooltip("Seconds the wand hand must be lost (at an obstacle) before the message asks to raise it.")]
        public float untrackedSeconds = 1.5f;

        [Header("Victory overlay")]
        public CanvasGroup victory;
        public Text victoryCountdown;
        [Tooltip("Seconds after the victory before the overlay comes up (the finale plays first).")]
        public float victoryDelay = 1.5f;

        [Header("Texts")]
        public string steeringTitle = "Carry the plank over the gap";
        public string steeringLine = "Move the wand: bring the plank into the ring";
        [Tooltip("{0} = the target (lantern), {1} = the gesture (thrust the wand forward). The pointer follows the hand, not the wand's direction, so the hint talks about the ring.")]
        public string aimHintFormat = "Put the ring on the {0}, then {1}";
        public string notRecognizedHint = "Hold the wand still at your chest, then ";
        public string anyCastHint = "Cast any spell at all: the temple will help you";
        public string helpedLine = "The temple lends you its magic";
        [Tooltip("{0} = the next target. Shown for a cast while the camera walks.")]
        public string busyHintFormat = "Wait until you reach the {0}";
        public string countdownFormat = "A new quest begins in {0} s";

        [Header("Colours")]
        public Color pipOpenColor = new Color(0.56f, 0.63f, 0.74f, 0.45f);
        public Color pointerColor = new Color(0.9f, 0.94f, 1f, 1f);
        public Color hintColor = new Color(1f, 0.70f, 0.28f, 1f);

        private enum CardContent { None, Stage, Steering }

        private readonly string[] titles = new string[Stages];
        private readonly string[] objectives = new string[Stages];
        private readonly string[] aimHints = new string[Stages];
        private readonly string[] holdHints = new string[Stages];
        private readonly string[] busyHints = new string[Stages];
        private readonly Color[] tints = new Color[Stages];
        private readonly Rect[] icons = new Rect[Stages];
        private readonly int[] cells = new int[Stages];

        private CardContent content = CardContent.None;
        private int contentStage = -1;
        private int done;                       // obstacles solved so far
        private float iconPunch;
        private float hintUntil = float.NegativeInfinity;
        private Color hintShownColor;
        private int unrecognizedInRow;
        private float victoryAt = float.PositiveInfinity;
        private int countdownShown = -1;
        private Vector2 pointerShown = new Vector2(0.5f, 0.5f);
        private Vector2 pointerVelocity;
        private float pointerAlpha;
        private Vector2 markerShown, markerVelocity;
        private int markerStage = -1;
        private bool markerJump = true;
        private bool zoneWasIn;
        private float zoneFlash, zoneAlpha;
        private float unavailableSince = -1f, untrackedSince = -1f;
        private string presenceShown = "";

        // ---------------------------------------------------------------- start and end

        private void Start()
        {
            if (events == null) events = QuestEvents.Instance;
            if (events == null || events.spells == null)
            {
                enabled = false;
                return;
            }
            for (int i = 0; i < Stages; i++)
            {
                QuestSpellEntry entry = events.spells.ForStage((QuestStage)i);
                if (entry == null) continue;
                titles[i] = entry.displayName.ToUpperInvariant() + " · " + entry.gestureLabel;
                objectives[i] = entry.objective;
                aimHints[i] = string.Format(CultureInfo.InvariantCulture, aimHintFormat, entry.targetName, entry.gestureLabel);
                holdHints[i] = notRecognizedHint + entry.gestureLabel;
                busyHints[i] = string.Format(CultureInfo.InvariantCulture, busyHintFormat, entry.targetName);
                // Lift dark hues a little so they read on the dark card (as the arena's HUD does).
                tints[i] = Color.Lerp(entry.tint.color, Color.white, 0.25f);
                cells[i] = QuestHudAtlas.GestureCell(entry.gesture);
                icons[i] = QuestHudAtlas.Uv(cells[i]);
            }
            events.StageChanged += OnStageChanged;
            events.SpellSucceeded += OnSpellSucceeded;
            events.SpellFizzled += OnSpellFizzled;
            events.PlankGrabbed += OnPlankGrabbed;
            events.CameraMoveStarted += OnCameraMoveStarted;
            events.Victory += OnVictory;

            if (card != null) card.alpha = 0f;
            if (victory != null) victory.alpha = 0f;
            if (presence != null) presence.alpha = 0f;
            if (markerGroup != null) markerGroup.alpha = 0f;
            if (snapZoneImage != null) snapZoneImage.color = Color.clear;
            if (hint != null) hint.text = "";
            if (hintPanel != null) hintPanel.alpha = 0f;
        }

        private void OnDestroy()
        {
            if (events == null) return;
            events.StageChanged -= OnStageChanged;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.SpellFizzled -= OnSpellFizzled;
            events.PlankGrabbed -= OnPlankGrabbed;
            events.CameraMoveStarted -= OnCameraMoveStarted;
            events.Victory -= OnVictory;
        }

        // ---------------------------------------------------------------- what happened

        private void OnStageChanged(QuestStage stage)
        {
            unrecognizedInRow = 0;
            HideHint();
            ShowCard(CardContent.Stage, (int)stage);
        }

        private void OnSpellSucceeded(QuestCast cast)
        {
            unrecognizedInRow = 0;
            int stage = (int)events.Stage;
            done = Mathf.Max(done, stage + 1);
            iconPunch = 1f;
            // Solved by the help (QuestDirector.Help) or the N key: say so kindly instead of nothing.
            if (director != null && director.LastSuccessHelped && stage < Stages) ShowHint(helpedLine, tints[stage]);
            else HideHint();
        }

        private void OnPlankGrabbed()
        {
            ShowCard(CardContent.Steering, (int)QuestStage.Chasm);
        }

        /// <summary>The walk to the next obstacle starts: its card comes up now, so the player can get ready.</summary>
        private void OnCameraMoveStarted(int from, int to, float seconds)
        {
            HideHint();     // the last obstacle's words do not belong under the next one's card
            if (to >= 0 && to < Stages) ShowCard(CardContent.Stage, to);
        }

        private void OnVictory()
        {
            done = Stages;
            HideHint();
            victoryAt = Time.unscaledTime + victoryDelay;
        }

        /// <summary>The hints of a cast that did nothing (QUEST-SPEC.md 3.3).</summary>
        private void OnSpellFizzled(QuestFizzle why, QuestCast cast)
        {
            int stage = (int)events.Stage;
            if (why == QuestFizzle.Busy)
            {
                // A spell while the camera walks: tell the player to wait (other busy moments show their effect).
                int next = stage + 1;
                if (director != null && director.Phase == QuestPhase.Travelling && next < Stages && cast.spell != null)
                    ShowHint(busyHints[next], hintColor);
                return;
            }
            if (stage >= Stages) return;
            if (why == QuestFizzle.NotRecognized)
            {
                // One unrecognized gesture is normal; two in a row deserve advice.
                if (++unrecognizedInRow >= 2) ShowHint(holdHints[stage], hintColor);
                return;
            }
            unrecognizedInRow = 0;
            if (why == QuestFizzle.OffTarget)
            {
                ShowHint(aimHints[stage], hintColor);
            }
            else if (why == QuestFizzle.WrongSpell)
            {
                string what = cast.spell != null ? cast.spell.displayName : "not one of the quest's spells";
                ShowHint("That was " + what + ".\n" + aimHints[stage], hintColor);
            }
        }

        // ---------------------------------------------------------------- every frame

        private void Update()
        {
            if (canvas != null && !canvas.enabled) return;     // H or -arena-no-hud
            float dt = Time.unscaledDeltaTime, now = Time.unscaledTime;
            QuestPhase phase = director != null ? director.Phase : QuestPhase.Aiming;

            UpdateCard(phase, dt, now);
            UpdateHint(now);
            UpdateMarker(phase, dt, now);
            UpdateSnapZone(phase, dt, now);
            UpdatePresence(phase, dt, now);
            UpdatePointer(phase, dt);
            UpdateVictory(now, dt);
            UpdateChip();
        }

        /// <summary>The player sees Bridge, Sensor and Player; the frame rate joins them with the debug view (F1).</summary>
        private void UpdateChip()
        {
            if (renderLine == null) return;
            bool debug = debugView != null && debugView.enabled;
            if (renderLine.enabled == debug) return;
            renderLine.enabled = debug;
            if (statusChip != null) statusChip.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, debug ? chipHeightDebug : chipHeight);
        }

        private void UpdateCard(QuestPhase phase, float dt, float now)
        {
            if (card == null) return;
            float goal;
            switch (phase)
            {
                case QuestPhase.Aiming:
                case QuestPhase.Steering: goal = 1f; break;
                case QuestPhase.Succeeding:
                case QuestPhase.Placing: goal = 0.85f; break;
                case QuestPhase.Travelling: goal = 0.75f; break;   // already the next obstacle's card
                default: goal = 0f; break;                         // Starting, Victory, Restarting
            }
            if (content == CardContent.None) goal = 0f;
            card.alpha = Mathf.MoveTowards(card.alpha, goal, dt * 3f);

            // Icon: a punch on success.
            if (gestureIcon != null && iconPunch > 0f)
            {
                iconPunch = Mathf.MoveTowards(iconPunch, 0f, dt * 2.5f);
                float scale = 1f + 0.3f * iconPunch * iconPunch;
                gestureIcon.rectTransform.localScale = new Vector3(scale, scale, 1f);
            }

            // Pips: done in the spell's colour, the current one pulsing, the rest dim.
            int current = (int)events.Stage;
            float pulse = 0.55f + 0.45f * Mathf.Sin(now * Mathf.PI * 2f / 1.2f);
            for (int i = 0; i < pips.Length && i < Stages; i++)
            {
                if (pips[i] == null) continue;
                bool isDone = i < done;
                Color c = isDone ? tints[i] : i == current ? Color.Lerp(pipOpenColor, tints[i], pulse) : pipOpenColor;
                pips[i].color = c;
                pips[i].uvRect = QuestHudAtlas.Uv(isDone ? QuestHudAtlas.PipDone : QuestHudAtlas.PipOpen);
            }
        }

        private void ShowCard(CardContent what, int stage)
        {
            if (what == content && stage == contentStage) return;
            content = what;
            contentStage = stage;
            if (stage < 0 || stage >= Stages) return;
            if (spellLine != null)
            {
                spellLine.text = what == CardContent.Steering ? steeringTitle : titles[stage];
                spellLine.color = tints[stage];
            }
            if (objectiveLine != null) objectiveLine.text = what == CardContent.Steering ? steeringLine : objectives[stage];
            if (gestureIcon != null)
            {
                gestureIcon.uvRect = icons[stage];
                gestureIcon.color = tints[stage];
            }
        }

        // ---------------------------------------------------------------- the hint

        private void ShowHint(string text, Color color)
        {
            if (hint == null) return;
            if (hint.text != text) hint.text = text;
            hintShownColor = color;
            hintUntil = Time.unscaledTime + hintSeconds;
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

        private void UpdateHint(float now)
        {
            if (hint == null) return;
            Color c;
            float alpha;
            if (now < hintUntil)
            {
                c = hintShownColor;
                alpha = Mathf.Clamp01((hintUntil - now) / 0.5f);   // fades over its last half second
            }
            else if (director != null && director.IsStuck && (int)events.Stage < Stages)
            {
                // Stuck at an obstacle: the hints take turns and pulse until something works.
                string text = StuckHint((int)events.Stage, director.Help, Mathf.FloorToInt(director.StuckSeconds / Mathf.Max(1f, stuckHintTurnSeconds)));
                if (hint.text != text) hint.text = text;
                c = hintColor;
                alpha = 0.75f + 0.25f * Mathf.Sin(now * Mathf.PI * 2f / 1.6f);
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

        /// <summary>The stuck hints, taking turns: how to aim and cast, how to hold the wand, and later that any spell will do.</summary>
        private string StuckHint(int stage, QuestHelp help, int turn)
        {
            if (help >= QuestHelp.AnyCast) return turn % 2 == 0 ? anyCastHint : aimHints[stage];
            return turn % 2 == 0 ? aimHints[stage] : holdHints[stage];
        }

        // ---------------------------------------------------------------- the target marker

        private void UpdateMarker(QuestPhase phase, float dt, float now)
        {
            if (marker == null || markerGroup == null || aim == null) return;
            int stage = (int)events.Stage;
            Vector2 target = Vector2.zero;
            bool show = phase == QuestPhase.Aiming && stage < Stages && aim.TargetViewport(out target);
            float goal = show ? 1f : 0f;
            if (!show && markerGroup.alpha <= 0f) return;
            markerGroup.alpha = Mathf.MoveTowards(markerGroup.alpha, goal, dt * (show ? 2.5f : 4f));
            if (!show) return;

            if (stage != markerStage)
            {
                markerStage = stage;
                if (markerIcon != null)
                {
                    markerIcon.uvRect = icons[stage];
                    markerIcon.color = tints[stage];
                }
                foreach (RawImage outline in markerOutline)
                    if (outline != null) outline.uvRect = icons[stage];
                if (markerTracerImage != null) markerTracerImage.color = tints[stage];
                markerJump = true;     // appear right at the new target, do not slide in from the old one
            }

            Vector2 place = MarkerPlace(target, aim.TargetScreenRadius(), aim.viewCamera != null ? aim.viewCamera.aspect : 16f / 9f, markerLift, markerMaxY);
            if (markerJump) markerShown = place;
            else markerShown = Vector2.SmoothDamp(markerShown, place, ref markerVelocity, 0.15f, Mathf.Infinity, dt);
            markerJump = false;
            marker.anchorMin = marker.anchorMax = markerShown;
            float pulse = 1f + 0.05f * Mathf.Sin(now * Mathf.PI * 2f / 1.2f);
            marker.localScale = new Vector3(pulse, pulse, 1f);
            UpdateTracer(cells[stage], now);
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
        /// 110 degrees, zigzag 2 runs along its Z, swipe up 3 goes up the arrow).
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
            if (snapZone == null || snapZoneImage == null || plank == null || aim == null || aim.viewCamera == null || canvas == null) return;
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
            Color c = Color.Lerp(tints[(int)QuestStage.Chasm], Color.white, inZone ? 0.5f : 0f);
            c.a = zoneAlpha * (inZone ? 1f : 0.55f + 0.25f * Mathf.Sin(now * Mathf.PI * 2f / 1.1f));
            snapZoneImage.color = c;
        }

        // ---------------------------------------------------------------- presence: can the Kinect see the player?

        private void UpdatePresence(QuestPhase phase, float dt, float now)
        {
            if (presence == null) return;
            string title = "", line = "";
            WandInput wand = WandInput.Instance;
            bool atObstacle = phase == QuestPhase.Aiming || phase == QuestPhase.Steering;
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
                    if (!wand.PlayerPresent && phase != QuestPhase.Victory)
                    {
                        title = "Step in front of the Kinect";
                        line = "Stand about 2 metres from the screen, facing it";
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

        private void UpdatePointer(QuestPhase phase, float dt)
        {
            if (pointer == null || pointerImage == null || aim == null) return;
            bool active = phase == QuestPhase.Aiming || phase == QuestPhase.Steering;
            bool onTarget = phase == QuestPhase.Aiming && aim.IsOnTarget && !aim.AssistEverywhere;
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

            Color c = onTarget && contentStage >= 0 && contentStage < Stages ? tints[contentStage] : pointerColor;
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
