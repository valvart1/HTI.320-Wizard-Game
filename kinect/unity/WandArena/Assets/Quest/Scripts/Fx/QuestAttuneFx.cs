using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// What the wand attunement shows (the in-game wand pointing calibration; the design is in the night's design.md):
    ///  - the title menu's option in the bottom-left corner: a crystal in a rune ring, "Attune the wand", filling
    ///    while the pointer rests on it (QuestAttuneMenuFx.cs; from QuestAttune.MenuVisible / MenuHot / MenuDwell),
    ///    and a small star where the wand points while it is on its way there (and for a moment after an attunement,
    ///    to try the new aim)
    ///  - the attunement itself, from QuestAttune.Current: a night veil over the title, one crystal at a time exactly at
    ///    the bridge's (U, V) (a ring closing while the player moves to it, light growing from its heart while the wand
    ///    is held on it, amber and hollow while the wand's tip is not seen), the lit moment, the stars that stay
    ///    behind, the web that joins all thirteen while the bridge computes, and at the end one great crystal
    ///    (QuestAttuneCrystalFx.cs), with every phase's words (QuestAttuneTextFx.cs)
    /// It only reads the hub (and dims the title's own prompt, rune circle and letters under the veil, which
    /// QuestTitleFx puts back by itself every frame; the first-person wand is out of the picture while attuning: it
    /// would be a second, wrong pointer). Everything is drawn on one screen-space overlay canvas (sorting order 42:
    /// above the title's prompts, below the Keeper's subtitles), so a crystal stands exactly at its viewport point
    /// while the title camera sways. The canvas and its pictures are made here in Awake, in code (QuestAttuneArt,
    /// QuestAttuneShapeFx): the scene only holds this component with its fonts (QuestAttuneFxBuilder). Unscaled time
    /// throughout. The canvas is off, and nothing here runs, when there is neither the option nor an attunement.
    /// </summary>
    [DefaultExecutionOrder(60)]     // after QuestTitleFx (40): what it sets on its prompt and circle is dimmed afterwards
    public partial class QuestAttuneFx : MonoBehaviour
    {
        [Header("Set by QuestAttuneFxBuilder")]
        [Tooltip("IM Fell English SC: kickers, instructions, verdicts, labels.")]
        public Font smallCaps;
        [Tooltip("IM Fell English Italic: the sentences in the Keeper's voice.")]
        public Font italic;
        [Tooltip("The built-in sans: the operator's key hints.")]
        public Font sans;
        public QuestTitleFx titleFx;
        [Tooltip("The arena's first-person wand: hidden while attuning.")]
        public WandArena.WandTip wandTip;
        public WandArena.GestureRibbon wandRibbon;
        [Tooltip("Above the title's prompts (40), below the Keeper's subtitles (45) and the fades (90+).")]
        public int sortingOrder = 42;

        // ---- the design's palette
        private static readonly Color Teal = Hex(0x7FFFE0), TealWhite = Hex(0xE6FFF8), DeepTeal = Hex(0x2FBFA6);
        private static readonly Color Smoky = Hex(0x1B2536), GlassLine = Hex(0xC9D2F0), Violet = Hex(0xC9A8FF);
        private static readonly Color ColdWhite = Hex(0xE7ECFF), WarmWhite = Hex(0xF3EAD6), Dim = Hex(0x9FB0C8);
        private static readonly Color Amber = Hex(0xFFB347);
        /// <summary>The veil's night (#040813) and the texts' backing (#02060C) are the colours of their own pictures (QuestAttuneArt): those are painted with this.</summary>
        private static readonly Color AsPainted = Color.white;

        /// <summary>
        /// The bridge's pace (CalibrationSession, Quick): a crystal's longest move and its hold, in seconds. The hold starts
        /// sooner once the wand rests (about 1.1 s), so the ring closes over the longest move and locks when the hold starts.
        /// </summary>
        public const float MoveSeconds = 2.5f, HoldSeconds = 1.2f;
        /// <summary>The verdict never shows sooner after the round's last crystal (the web draws meanwhile).</summary>
        public const float VerdictAfter = 1.3f;
        /// <summary>How long the game shows NoBridge (the contract); the veil lifts during its last 0.6 s.</summary>
        public const float NoBridgeSeconds = 4f;
        /// <summary>
        /// The bridge's "tape" and "player" flags flip for single frames (the Kinect misses the tape now and then).
        /// Nothing on the screen follows the raw flags: the wand's tip counts as lost after this long unseen and as
        /// back after TapeBackSeconds seen; the player likewise (QuestAttuneSteady). AUDIO's fill tone uses the same.
        /// </summary>
        public const float TapeLostSeconds = 0.7f, TapeBackSeconds = 0.2f, PlayerLostSeconds = 0.5f, PlayerBackSeconds = 0.2f;
        /// <summary>The status line's warning comes this long after the tip was last seen, and then stays at least WarnAtLeast.</summary>
        public const float WarnAfter = 1.0f, WarnAtLeast = 1.0f;

        /// <summary>The look development's pointer (QuestAttuneDemoFx): shown as the wand's pointer when set. Null in the game.</summary>
        public static Vector2? DemoPointer;

        // ---- the canvas
        private Canvas canvas;
        private RectTransform root;
        private float W = 1280f, H = 720f;      // the canvas' size in its own units (1280 x 720 at 16:9)
        private float now, dt;
        private QuestEvents events;

        // ---- what has been seen of the attunement
        private QuestAttunePhase phase = QuestAttunePhase.Off, before = QuestAttunePhase.Off;
        private float phaseAt = -100f, startedAt = -100f, offAt = -100f;
        private int round = 1;
        private float u = 0.5f, v = 0.5f;       // the current crystal
        private int dot = -1;
        private float local;                    // the phase's progress, smoothed between the bridge's states
        private int seenDone;
        private int shownDots;                  // the crystals shown in this round so far (a bit each)
        private bool again;                     // the current crystal is shown a second time
        private bool holdOpen;                  // a hold is running that has not been lit yet
        private float holdAt, holdMax, holdU = 0.5f, holdV = 0.5f;
        private int holdDot = -1, holdFrames, holdTape;
        private float litAt = -100f;
        private float fitAt = -100f;
        private bool webWanted;
        private float doneAt = -100f, doneQuality = -1f;
        private bool doneSaved;
        private float veil;                     // 0..1, linear; shown eased
        private float flash, flashFade;
        private Color flashColor = TealWhite;

        // what the bridge sees, made steady (TapeLostSeconds ...)
        private readonly QuestAttuneSteady tapeSteady = new QuestAttuneSteady(), playerSteady = new QuestAttuneSteady();
        private bool steadyKnown;
        private RawImage veilImage, flashImage;

        // the title's parts under the veil
        private bool lettersOff;
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

        // the first-person wand
        private bool wandHidden;
        private Renderer[] wandRenderers = new Renderer[0];
        private Behaviour[] wandBehaviours = new Behaviour[0];
        private bool[] wandRenderersOn = new bool[0], wandBehavioursOn = new bool[0];

        /// <summary>The veil's presence, 0..1 (eased): the title is dimmed by it.</summary>
        public float Veil => Smooth(veil);

        /// <summary>The smoothed progress of the current move or hold (for a check from a recording).</summary>
        public float LocalProgress => local;

        /// <summary>The wand's tip and the player as the screen shows them: steady, not the bridge's raw flags.</summary>
        public bool TapeSteady => tapeSteady.On;
        public bool PlayerSteady => playerSteady.On;

        /// <summary>The phases whose states are the bridge's own (it tells what it sees in them).</summary>
        private static bool Told(QuestAttunePhase p) =>
            p == QuestAttunePhase.Intro || p == QuestAttunePhase.Fitting || p == QuestAttunePhase.Results || InRound(p);

        private static bool InRound(QuestAttunePhase p) =>
            p == QuestAttunePhase.Countdown || p == QuestAttunePhase.Move || p == QuestAttunePhase.Hold || p == QuestAttunePhase.Paused;

        /// <summary>The round's last crystal is lit and the verdict is not up yet: the web draws, the markers pulse.</summary>
        private bool Settling => phase == QuestAttunePhase.Fitting || (phase == QuestAttunePhase.Results && now < fitAt + VerdictAfter);

        /// <summary>The round's verdict is up.</summary>
        private bool Verdict => phase == QuestAttunePhase.Results && now >= fitAt + VerdictAfter;

        // ------------------------------------------------------------------ life

        private void Awake()
        {
            Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (sans == null) sans = builtin;
            if (smallCaps == null) smallCaps = builtin;
            if (italic == null) italic = builtin;
            QuestAttuneArt.Ensure();

            var go = new GameObject("AttuneCanvas", typeof(RectTransform)) { layer = UiLayer };
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            root = (RectTransform)go.transform;

            // back to front (design 1, "Where it is drawn")
            BuildMenu();
            veilImage = Picture("Veil", root, QuestAttuneArt.Veil, With(AsPainted, 0f));
            Stretch(veilImage.rectTransform);
            BuildWeb();
            textBacks = Node("TextBackings", root);        // the words' dark backings: over the web's lines, under the stars and the crystals; the words over all
            Stretch(textBacks);
            BuildMarkers();
            BuildThread();
            BuildCrystal();
            BuildGhost();
            BuildGreat();
            BuildTraveller();
            BuildTexts();
            flashImage = Picture("Flash", root, Texture2D.whiteTexture, With(TealWhite, 0f));
            Stretch(flashImage.rectTransform);
            canvas.enabled = false;
        }

        private void Start()
        {
            events = QuestEvents.Instance;
            // Every state as it comes (two can come in one frame); Update looks too, should the hub's listeners be reset after this.
            QuestAttune.Changed += Observe;
        }

        private void OnDestroy()
        {
            QuestAttune.Changed -= Observe;
            DemoPointer = null;
            HideWand(false);
            RestoreTitle();
        }

        private void Update()
        {
            now = Time.unscaledTime;
            dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            QuestAttuneState s = QuestAttune.Current;
            Observe(s);
            UpdateSteady(s);
            bool attuning = phase != QuestAttunePhase.Off;
            HideWand(attuning);

            // Nothing to show: the canvas is off and nothing else runs.
            if (!attuning && !QuestAttune.MenuVisible && veil <= 0f && menuIn <= 0f && now - offAt > 2f)
            {
                if (canvas.enabled) canvas.enabled = false;
                return;
            }
            if (!canvas.enabled) canvas.enabled = true;
            Rect area = root.rect;
            if (area.width > 1f && area.height > 1f) { W = area.width; H = area.height; }

            // ---- the veil: up in 0.6 s when the phase leaves Off, down in 1.0 s (NoBridge: lifting in its last 0.6 s)
            bool lifting = phase == QuestAttunePhase.NoBridge && now - phaseAt > NoBridgeSeconds - 0.6f;
            bool up = attuning && !lifting;
            veil = Mathf.MoveTowards(veil, up ? 1f : 0f, dt / (up || lifting ? 0.6f : 1.0f));
            Raw(veilImage, AsPainted, Veil);         // (the veil's picture holds its converted alphas)

            UpdateMenu();
            UpdatePointer();
            UpdateWeb();
            UpdateMarkers();
            UpdateThread();
            UpdateCrystal(s);
            UpdateGhost();
            UpdateGreat();
            UpdateTraveller();
            UpdateTexts(s);

            if (flash > 0f) flash = Mathf.Max(0f, flash - dt * flashFade);
            Paint(flashImage, flashColor, flash);
        }

        /// <summary>
        /// The bridge's two flags, made steady. The first state of an attunement is taken as it is (nothing to wait
        /// for); after that a flag must stay away for its whole time before the screen says so.
        /// </summary>
        private void UpdateSteady(QuestAttuneState s)
        {
            if (!Told(s.Phase))
            {
                if (s.Phase != QuestAttunePhase.Done) steadyKnown = false;
                return;
            }
            bool tape = s.PlayerSeen && s.TapeSeen;
            if (!steadyKnown)
            {
                steadyKnown = true;
                playerSteady.Set(s.PlayerSeen);
                tapeSteady.Set(tape);
                return;
            }
            playerSteady.Step(s.PlayerSeen, dt, PlayerLostSeconds, PlayerBackSeconds);
            tapeSteady.Step(tape, dt, TapeLostSeconds, TapeBackSeconds);
        }

        /// <summary>
        /// Under the veil the title's own prompt and rune circle would be ghosts exactly where crystals stand, and its
        /// letters lie behind the kicker: they fade with the veil and are off under the full veil. QuestTitleFx sets
        /// its prompt's and circle's alpha again in every Update (execution order 40), so this is undone by itself.
        /// </summary>
        private void LateUpdate()
        {
            if (titleFx == null) return;
            float shade = Veil;
            if (shade <= 0f || !titleFx.isActiveAndEnabled || !titleFx.Showing)
            {
                RestoreTitle();
                return;
            }
            if (titleFx.prompts != null) titleFx.prompts.alpha *= 1f - shade;
            if (titleFx.circle != null && titleFx.circle.enabled)
            {
                if (shade >= 0.995f) titleFx.circle.enabled = false;
                else
                {
                    Material runes = titleFx.circle.sharedMaterial != null ? titleFx.circle.material : null;
                    if (runes != null && runes.HasProperty(AlphaId)) runes.SetFloat(AlphaId, runes.GetFloat(AlphaId) * (1f - shade));
                }
            }
            bool off = shade >= 0.995f;
            if (off != lettersOff)
            {
                lettersOff = off;
                if (titleFx.letters != null) titleFx.letters.enabled = !off;
                if (titleFx.subtitle != null) titleFx.subtitle.enabled = !off;
                if (titleFx.lettersGlow != null) titleFx.lettersGlow.enabled = !off;
            }
        }

        private void RestoreTitle()
        {
            if (!lettersOff) return;
            lettersOff = false;
            if (titleFx == null) return;
            if (titleFx.letters != null) titleFx.letters.enabled = true;
            if (titleFx.subtitle != null) titleFx.subtitle.enabled = true;
            if (titleFx.lettersGlow != null) titleFx.lettersGlow.enabled = true;
        }

        // ------------------------------------------------------------------ the hub's states

        /// <summary>Takes one state of the hub: phase changes, the crystal's place, the lit moments.</summary>
        private void Observe(QuestAttuneState s)
        {
            if (s == null || root == null) return;
            float t = Time.unscaledTime;
            if (s.Phase != phase) EnterPhase(s, t);
            if (InRound(s.Phase))
            {
                u = s.U;
                v = s.V;
                dot = s.Dot;
            }
            if (s.Phase == QuestAttunePhase.Hold)
            {
                holdU = s.U;
                holdV = s.V;
                holdDot = s.Dot;
                holdMax = Mathf.Max(holdMax, s.Progress);
                // How much of the hold the tip was seen (after its first 0.3 s): a hold with too little is not "lit" brightly.
                if (t - holdAt > 0.3f)
                {
                    holdFrames++;
                    if (s.TapeSeen) holdTape++;
                }
                if (holdOpen && s.DotsDone > seenDone) Lit(t);        // the count went up before the phase changed
            }
            seenDone = s.DotsDone;
            round = Mathf.Max(1, s.Round);
        }

        private void EnterPhase(QuestAttuneState s, float t)
        {
            QuestAttunePhase prev = phase;
            before = prev;
            phase = s.Phase;
            phaseAt = t;
            local = Mathf.Clamp01(s.Progress);
            if (!InRound(prev)) seenDone = s.DotsDone;      // joining a round: what is done already is not lit again
            if (prev == QuestAttunePhase.Off) Begin(t);

            // "Lit" = the count went up, or the hold ran out into the next crystal or the fit. A hold that ends in Paused is not.
            bool onward = phase == QuestAttunePhase.Move || phase == QuestAttunePhase.Fitting || phase == QuestAttunePhase.Results;
            if (prev == QuestAttunePhase.Hold && holdOpen && onward && (s.DotsDone > seenDone || holdMax >= 0.9f)) Lit(t);
            if (prev == QuestAttunePhase.Hold) holdOpen = false;

            switch (phase)
            {
                case QuestAttunePhase.Off:
                    End(prev, t);
                    break;
                case QuestAttunePhase.Intro:
                    ClearMarkers(false);
                    webWanted = false;
                    shownDots = 0;
                    again = false;
                    break;
                case QuestAttunePhase.Countdown:
                    CrystalAppears(true, t, s.U, s.V);
                    break;
                case QuestAttunePhase.Move:
                    // After the countdown, and after a pause, the same crystal stays and only its ring closes again.
                    bool carried = (prev == QuestAttunePhase.Countdown || prev == QuestAttunePhase.Paused) && s.Dot == dot && !crystalHidden;
                    CrystalAppears(!carried, t, s.U, s.V);
                    if (prev != QuestAttunePhase.Paused)        // (after a pause the same crystal only starts again)
                    {
                        int bit = s.Dot >= 0 && s.Dot < 31 ? 1 << s.Dot : 0;
                        again = (shownDots & bit) != 0;
                        shownDots |= bit;
                    }
                    if (t - litAt < 0.3f && (Mathf.Abs(s.U - holdU) > 0.001f || Mathf.Abs(s.V - holdV) > 0.001f)) Thread(holdU, holdV, s.U, s.V);
                    break;
                case QuestAttunePhase.Hold:
                    holdOpen = true;
                    holdAt = t;
                    holdMax = 0f;
                    holdFrames = holdTape = 0;
                    if (crystalHidden) CrystalAppears(true, t, s.U, s.V);
                    break;
                case QuestAttunePhase.Fitting:
                    fitAt = t;
                    webWanted = s.DotsDone >= Mathf.Max(1, s.DotsTotal) || MarkersOn() >= 13;      // not when the attunement was stopped mid-round
                    break;
                case QuestAttunePhase.Results:
                    if (prev != QuestAttunePhase.Fitting)
                    {
                        fitAt = t;
                        webWanted = true;
                    }
                    break;
                case QuestAttunePhase.Done:
                    doneAt = t;
                    doneSaved = s.Saved;
                    doneQuality = s.QualityCm;
                    GreatBegins(t);
                    break;
            }
        }

        /// <summary>The phase left Off: the option fired (or the C key).</summary>
        private void Begin(float t)
        {
            startedAt = t;
            ClearMarkers(true);
            shownDots = 0;
            again = false;
            webWanted = false;
            webShown = 0f;
            crystalHidden = true;
            crystalA = 0f;
            holdOpen = false;
            litAt = -100f;
            fitAt = -100f;
            doneAt = -100f;
            doneSaved = false;
            greatA = 0f;
            steadyKnown = false;
            kickerQuietUntil = -100f;
            ResetTexts();
            MenuFired(t);
        }

        /// <summary>Back to Off: the night lifts, the title is as it was.</summary>
        private void End(QuestAttunePhase prev, float t)
        {
            offAt = t;
            holdOpen = false;
            webWanted = false;
            menuFull = false;
            menuCrystalAway = false;
            ClearMarkers(false);
            if (prev == QuestAttunePhase.Done && doneSaved)
            {
                attunedCm = doneQuality >= 0f ? Mathf.Max(1, Mathf.RoundToInt(doneQuality)) : 0;
                tryAimUntil = t + TryAimSeconds;        // the pointer star shows the new aim for a moment
                TravelBack(t);
            }
        }

        private void Flash(float alpha, float seconds, Color color)
        {
            if (alpha < flash) return;
            flash = alpha;
            flashColor = color;
            flashFade = alpha / Mathf.Max(seconds, 0.02f);
        }

        // ------------------------------------------------------------------ the first-person wand

        /// <summary>
        /// The arena's wand (its mesh, the tip's glow, streak and light, the gesture ribbon) follows the hand and, with
        /// wand pointing, turns toward the pointer: beside the crystals it would be a second, wrong pointer. Out of the
        /// picture from Connecting until Off, as QuestTitleFx does from the title's start; then exactly as it was.
        /// </summary>
        private void HideWand(bool hide)
        {
            if (hide == wandHidden) return;
            wandHidden = hide;
            if (hide)
            {
                WandArena.WandTip tip = wandTip != null ? wandTip : WandArena.WandTip.Instance;
                wandRenderers = new Renderer[]
                {
                    tip != null ? tip.wandRenderer : null, tip != null ? tip.halo : null, tip != null ? tip.streak : null,
                    wandRibbon != null ? wandRibbon.line : null,
                };
                wandBehaviours = new Behaviour[] { tip, tip != null ? tip.tipLight : null };
                wandRenderersOn = new bool[wandRenderers.Length];
                wandBehavioursOn = new bool[wandBehaviours.Length];
                for (int i = 0; i < wandRenderers.Length; i++)
                    if (wandRenderers[i] != null) { wandRenderersOn[i] = wandRenderers[i].enabled; wandRenderers[i].enabled = false; }
                for (int i = 0; i < wandBehaviours.Length; i++)
                    if (wandBehaviours[i] != null) { wandBehavioursOn[i] = wandBehaviours[i].enabled; wandBehaviours[i].enabled = false; }
                return;
            }
            for (int i = 0; i < wandRenderers.Length; i++) if (wandRenderers[i] != null) wandRenderers[i].enabled = wandRenderersOn[i];
            for (int i = 0; i < wandBehaviours.Length; i++) if (wandBehaviours[i] != null) wandBehaviours[i].enabled = wandBehavioursOn[i];
        }

        // ------------------------------------------------------------------ helpers

        private const int UiLayer = 5;

        private static Color Hex(int rgb, float alpha = 1f)
        {
            return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);
        }

        private static Color With(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        /// <summary>
        /// A light thing's colour and alpha (the design's alpha, converted for the linear colour space). The alpha goes
        /// to the canvas renderer: it is not rounded to 8 bits as a vertex colour's would be (the converted alphas are
        /// small), and no mesh is built again for a fade.
        /// </summary>
        private static void Paint(Graphic graphic, Color color, float alpha)
        {
            Raw(graphic, color, QuestAttuneArt.Light(alpha));
        }

        /// <summary>A dark thing's (the smoky glass, a text's backing): the design's alpha, converted the other way.</summary>
        private static void Shade(Graphic graphic, Color color, float alpha)
        {
            Raw(graphic, color, QuestAttuneArt.Dark(alpha));
        }

        private static void Raw(Graphic graphic, Color color, float alpha)
        {
            color.a = 1f;
            if (graphic.color != color) graphic.color = color;
            graphic.canvasRenderer.SetAlpha(Mathf.Clamp01(alpha));
        }

        /// <summary>A group's alpha, as the design's (light things on the dark).</summary>
        private static float Light(float alpha) => QuestAttuneArt.Light(alpha);

        private static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static float EaseOut(float x)
        {
            x = Mathf.Clamp01(x);
            return 1f - (1f - x) * (1f - x);
        }

        private static float EaseIn(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x;
        }

        /// <summary>Moves a value toward its goal so that the whole way (0..1) takes 'seconds'.</summary>
        private float Toward(float value, float goal, float seconds)
        {
            return seconds <= 0f ? goal : Mathf.MoveTowards(value, goal, dt / seconds);
        }

        /// <summary>A slow breath between two levels.</summary>
        private float Breathe(float low, float high, float period, float phaseShift = 0f)
        {
            return Mathf.Lerp(low, high, 0.5f + 0.5f * Mathf.Sin(now * Mathf.PI * 2f / period + phaseShift));
        }

        private static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = UiLayer };
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private static RawImage Picture(string name, Transform parent, Texture texture, Color color)
        {
            RectTransform rect = Node(name, parent);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static QuestAttuneShapeFx Ring(string name, Transform parent, Color color)
        {
            RectTransform rect = Node(name, parent);
            var ring = rect.gameObject.AddComponent<QuestAttuneShapeFx>();
            ring.color = color;
            ring.raycastTarget = false;
            return ring;
        }

        private static CanvasGroup Group(RectTransform rect, float alpha = 0f)
        {
            var group = rect.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            group.alpha = alpha;
            return group;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        /// <summary>Puts a node exactly at a viewport point ((0,0) bottom-left), whatever the window's shape.</summary>
        private static void Place(RectTransform rect, float pu, float pv)
        {
            var at = new Vector2(pu, pv);
            if (rect.anchorMin != at || rect.anchorMax != at) rect.anchorMin = rect.anchorMax = at;
        }

        private static void Size(Graphic graphic, float width, float height)
        {
            var size = new Vector2(width, height);
            if (graphic.rectTransform.sizeDelta != size) graphic.rectTransform.sizeDelta = size;
        }

        private static void Scale(Transform t, float scale)
        {
            var s = new Vector3(scale, scale, 1f);
            if (t.localScale != s) t.localScale = s;
        }

        /// <summary>The glyph's frame for a crystal whose half-height is 'unit' pixels (the body and the lines share it).</summary>
        private static void Glyph(Graphic graphic, float unit)
        {
            Size(graphic, 2f * QuestAttuneArt.FrameHalfWidth * unit, 2f * QuestAttuneArt.FrameHalfHeight * unit);
        }

        /// <summary>A text as the design asks: a 2 px drop shadow and a thin dark outline, like the Keeper's subtitles.</summary>
        private static Text Words(string name, Transform parent, Font font, int size, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            RectTransform rect = Node(name, parent);
            rect.sizeDelta = new Vector2(1240f, size * 1.6f);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = false;
            text.raycastTarget = false;
            var shadow = rect.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shadow.effectDistance = new Vector2(2f, -2f);
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = Hex(0x02060C, 0.8f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            return text;
        }
    }

    /// <summary>
    /// A flag of the bridge's made steady (the wand's tip is seen, the player is seen): the raw flag flips for single
    /// frames, and neither the picture nor the sound should follow that. It is a level between 0 and 1 that falls
    /// while the raw flag is false (from full to empty in 'fall' seconds) and rises while it is true (in 'rise'
    /// seconds): On turns false when the level is empty and true again when it is full. So a flag that is false
    /// without a break turns On off after 'fall' seconds, a frame or two of true in between hardly delay that (they
    /// do not start the count again), and a flag that only drops a frame now and then never turns it off.
    /// </summary>
    public sealed class QuestAttuneSteady
    {
        private float level = 1f;

        /// <summary>The steady flag.</summary>
        public bool On { get; private set; } = true;

        /// <summary>How long On has been false (0 while it is true).</summary>
        public float OffFor { get; private set; }

        /// <summary>Takes the flag as it is, at once (the first state of an attunement).</summary>
        public void Set(bool on)
        {
            On = on;
            level = on ? 1f : 0f;
            OffFor = 0f;
        }

        /// <summary>One frame with the raw flag; returns On.</summary>
        public bool Step(bool raw, float dt, float fall, float rise)
        {
            dt = Mathf.Max(0f, dt);
            level = Mathf.Clamp01(level + (raw ? dt / Mathf.Max(rise, 0.001f) : -dt / Mathf.Max(fall, 0.001f)));
            if (On && level <= 0f) On = false;
            else if (!On && level >= 1f) On = true;
            OffFor = On ? 0f : OffFor + dt;
            return On;
        }
    }
}
