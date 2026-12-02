using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// The words of the wand attunement (a part of QuestAttuneFx; design 3.2, 3.5 and 5). They live in fixed places so
    /// nothing jumps: the kicker at v 0.80, the main block between v 0.28 and 0.70 (never during a move or a hold), the
    /// status line at v 0.20 (hidden while the Keeper speaks: his subtitle is there), the operator's keys at the foot.
    /// Every line is near-white on its own soft dark backing (for a washed-out projector). Words that change in a
    /// place never lie on each other: the old ones leave first (0.18 s), then the new ones come. Numbers in sentences
    /// are written out (IM Fell's "1" reads as the letter I); only the countdown's big numeral is a figure.
    /// What the Keeper "sees" (the Intro's row, the warning in a hold) follows the steady flags of QuestAttuneFx, not
    /// the bridge's raw ones: a tape missed for a frame or two changes nothing here. "I" is the Keeper: the screen
    /// speaks in his voice.
    /// </summary>
    public partial class QuestAttuneFx
    {
        private struct Style
        {
            public Font font;
            public int size;
            public Color color;
            /// <summary>Shrink to fit two lines (the bridge's own instruction): the smallest size; 0 = one line as it is.</summary>
            public int fitDown;
        }

        /// <summary>One of a line's two faces: the words, and their backing on the layer under the crystals.</summary>
        private sealed class Face
        {
            public RectTransform rect;
            public CanvasGroup group;
            public Text text;
            public RawImage back;
            public float a, goal, wait, level = 1f;
        }

        /// <summary>A line of text. When its words change, the old ones leave on the rear face and the new ones wait for that.</summary>
        private sealed class Label
        {
            public Face front, rear;
            public string key = "";
            public float levelGoal = 1f, fadeIn = 0.25f;
            public bool swell;
        }

        private struct Line
        {
            public string key, words;
            public Style style;
            public float v, level, fadeIn;
            public bool swell;
        }

        /// <summary>One face of an item of the Intro's row: a diamond (full or open) and words.</summary>
        private sealed class SeeFace
        {
            public RectTransform rect;
            public CanvasGroup group;
            public RawImage full, open;
            public Text text;
            public float a, goal, wait;
        }

        /// <summary>An item of the Intro's row ("I see you"; "I see the tip of your wand"): it alone changes when what it says changes.</summary>
        private sealed class SeeItem
        {
            public SeeFace front, rear;
            public string key = "";
        }

        private const int Kicker = 0, Status = 1, Block = 2, Blocks = 5, Labels = Block + Blocks;
        private const string OperatorKeys = "C: stop  ·  Enter: next";
        /// <summary>Old words leave in this long; the new ones in their place start only then.</summary>
        private const float LeaveSeconds = 0.18f;

        private RectTransform textBacks, textLayer;
        private readonly Label[] labels = new Label[Labels];
        private readonly Line[] lines = new Line[Labels];
        private Text operText, numeral;
        private RawImage numeralBack;
        private CanvasGroup operGroup, numeralGroup;
        private float operA, numeralA, numeralAt = -100f;
        private int numeralShown = -1;
        private float kickerQuietUntil = -100f;     // the top-centre crystal was just lit: its burst has the kicker's place
        private bool warning;                       // "I cannot see the tip of your wand" in the status line
        private float warnAt = -100f;

        // the Intro's status row: what the Keeper sees
        private const float SeeDiamond = 20f, SeeSpace = 9f, SeeGap = 56f;
        private const string SeeYou = "I see you", SeeNobody = "I cannot see you";
        private const string SeeTip = "I see the tip of your wand", SeeNoTip = "I cannot see the tip of your wand";
        private RectTransform seeRow;
        private CanvasGroup seeGroup;
        private RawImage seeBack;
        private readonly SeeItem[] see = new SeeItem[2];
        private readonly string[] seeWords = { "", "" };
        private readonly bool[] seeGood = new bool[2];
        private float seeA, seeMiddle;
        private RectTransform gripRow;          // the grip pictures beside the instruction (rounds 1, 3 and 4)
        private CanvasGroup gripGroup;
        private RawImage gripBackPlay, gripBackEye;
        private float gripA;
        private bool seeLaid;

        private Style Sc(int size, Color color) => new Style { font = smallCaps, size = size, color = color };
        private Style It(int size, Color color) => new Style { font = italic, size = size, color = color };
        private Style Plain(int size, Color color) => new Style { font = sans, size = size, color = color };

        // ---- the rounds' words (design 3.5; they follow the bridge's four rounds). 30 Nov: round 1 says "the height you
        // play" (aimed along the wand at eye level, the pointer later wanted the wand that high), and the "wand near the
        // chest, aim with the wrist" round is gone (it confused players and added nothing at play height).
        private static readonly string[] Instructions =
        {
            "Hold the wand at the height you play",
            "Stretch out your arm and point as with a finger",
            "One big step to the left of the middle",
            "One big step to the right of the middle",
        };
        /// <summary>The line under the instruction. Round 1 has the attunement's own rule there instead (its Intro is read once, in 5 s).</summary>
        private static readonly string[] Details =
        {
            "No need to raise it to your eye. Point at each crystal until it is lit.",
            "Arm straight, the wand in line with it.",
            "Then hold the wand at the height you play.",
            "Then hold the wand at the height you play.",
        };
        private static readonly string[] Reminders =
        {
            "The wand at the height you play, not at your eye",
            "Arm stretched out, like pointing a finger",
            "One step left of the middle, the wand as you play",
            "One step right of the middle, the wand as you play",
        };

        private static readonly string[] Ones =
        {
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen",
            "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
        };
        private static readonly string[] Tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };

        /// <summary>
        /// A number in a sentence, written out (0..99; beyond that in figures). IM Fell's figures are old-style in both
        /// faces: its "1" is the letter I, so "Round 1 · 11 of 13" read "Round I · II of I3" and 11 cm looked like two.
        /// </summary>
        public static string Count(int n)
        {
            if (n < 0 || n > 99) return n.ToString(CultureInfo.InvariantCulture);
            if (n < 20) return Ones[n];
            return n % 10 == 0 ? Tens[n / 10] : Tens[n / 10] + "-" + Ones[n % 10];
        }

        private void BuildTexts()
        {
            textLayer = Node("Texts", root);
            Stretch(textLayer);
            for (int i = 0; i < Labels; i++)
            {
                string name = i == Kicker ? "Kicker" : i == Status ? "Status" : "Block" + (i - Block);
                labels[i] = new Label { front = NewFace(name + "A"), rear = NewFace(name + "B") };
            }

            // the countdown's numeral, inside the wide ring under the crystal
            RectTransform num = Node("Numeral", textLayer);
            Place(num, 0.5f, 0.355f);
            numeralGroup = Group(num);
            numeralBack = Picture("NumeralBacking", textBacks, QuestAttuneArt.Shade, With(AsPainted, 0f));
            Place(numeralBack.rectTransform, 0.5f, 0.355f);
            Size(numeralBack, 190f, 170f);
            numeral = Words("Words", num, smallCaps, 96, TealWhite);
            numeral.alignByGeometry = true;          // IM Fell's digits are old-style: centred by their box, not their baseline
            num.gameObject.SetActive(false);

            // the operator's keys, bottom left of the middle (left edge x 256 px)
            RectTransform oper = Node("Operator", textLayer);
            oper.anchorMin = oper.anchorMax = Vector2.zero;
            oper.pivot = new Vector2(0f, 0.5f);
            oper.anchoredPosition = new Vector2(256f, 16f);
            operGroup = Group(oper);
            operText = Words("Words", oper, sans, 18, Dim, TextAnchor.MiddleLeft);
            operText.rectTransform.pivot = new Vector2(0f, 0.5f);
            operText.rectTransform.sizeDelta = new Vector2(1000f, 24f);
            operText.text = OperatorKeys;
            oper.gameObject.SetActive(false);

            // the status row: two items at fixed places, each a small diamond and words
            seeRow = Node("See", textLayer);
            Place(seeRow, 0.5f, 0.375f);
            seeGroup = Group(seeRow);
            seeBack = Picture("SeeBacking", textBacks, QuestAttuneArt.Shade, With(AsPainted, 0f));
            Place(seeBack.rectTransform, 0.5f, 0.375f);
            for (int i = 0; i < 2; i++)
                see[i] = new SeeItem { front = NewSeeFace("Item" + i + "A", i), rear = NewSeeFace("Item" + i + "B", i) };
            seeRow.gameObject.SetActive(false);

            // the grip pictures (30 Nov): as you play (a tick) left of the instruction, aiming at the eye (a cross) right
            gripRow = Node("Grip", textLayer);
            Stretch(gripRow);
            gripGroup = Group(gripRow);
            gripBackPlay = Picture("GripPlayBacking", textBacks, QuestAttuneArt.Shade, With(AsPainted, 0f));
            gripBackEye = Picture("GripEyeBacking", textBacks, QuestAttuneArt.Shade, With(AsPainted, 0f));
            foreach (bool eye in new[] { false, true })
            {
                float u = eye ? 0.905f : 0.095f;
                RawImage back = eye ? gripBackEye : gripBackPlay;
                Place(back.rectTransform, u, 0.585f);
                Size(back, 250f, 300f);
                RawImage figure = Picture(eye ? "GripEye" : "GripPlay", gripRow, eye ? QuestAttuneArt.GripEye : QuestAttuneArt.GripPlay,
                                          eye ? With(ColdWhite, 0.75f) : TealWhite);
                Place(figure.rectTransform, u, 0.615f);
                Size(figure, 120f, 150f);
                RawImage mark = Picture(eye ? "Cross" : "Tick", gripRow, eye ? QuestAttuneArt.Cross : QuestAttuneArt.Tick, eye ? Amber : Teal);
                Place(mark.rectTransform, u + 0.05f, 0.71f);
                Size(mark, 38f, 38f);
                RectTransform words = Node(eye ? "GripEyeWords" : "GripPlayWords", gripRow);
                Place(words, u, 0.48f);
                Text text = Words("Words", words, italic, 24, eye ? Dim : WarmWhite);
                text.text = eye ? "Not up at your eye" : "As you play";
            }
            gripRow.gameObject.SetActive(false);
            gripBackPlay.gameObject.SetActive(false);
            gripBackEye.gameObject.SetActive(false);
        }

        private Face NewFace(string name)
        {
            var face = new Face { rect = Node(name, textLayer) };
            face.group = Group(face.rect);
            face.back = Picture(name + "Backing", textBacks, QuestAttuneArt.Shade, With(AsPainted, 0f));
            face.text = Words("Words", face.rect, smallCaps, 24, ColdWhite);
            face.rect.gameObject.SetActive(false);
            face.back.gameObject.SetActive(false);
            return face;
        }

        private SeeFace NewSeeFace(string name, int item)
        {
            var face = new SeeFace { rect = Node(name, seeRow) };
            face.group = Group(face.rect);
            face.full = Picture("Seen", face.rect, QuestAttuneArt.Diamond, Teal);
            Size(face.full, 24f, 24f);
            face.open = Picture("NotSeen", face.rect, QuestAttuneArt.DiamondOpen, Amber);
            Size(face.open, 24f, 24f);
            // the left item's words end at the row's middle gap, the right item's begin there: neither moves when the other changes
            face.text = Words("Words", face.rect, italic, 26, WarmWhite, item == 0 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
            face.text.rectTransform.pivot = new Vector2(item == 0 ? 1f : 0f, 0.5f);
            face.text.rectTransform.sizeDelta = new Vector2(600f, 40f);
            face.rect.gameObject.SetActive(false);
            return face;
        }

        /// <summary>A new attunement: nothing of the last one is left on the screen.</summary>
        private void ResetTexts()
        {
            foreach (Label label in labels)
            {
                if (label == null) continue;
                label.key = "";
                foreach (Face face in new[] { label.front, label.rear }) { face.a = 0f; face.goal = 0f; face.wait = 0f; }
            }
            foreach (SeeItem item in see)
            {
                if (item == null) continue;
                item.key = "";
                foreach (SeeFace face in new[] { item.front, item.rear }) { face.a = 0f; face.goal = 0f; face.wait = 0f; }
            }
            seeA = 0f;
            gripA = 0f;
            numeralA = 0f;
            numeralShown = -1;
            warning = false;
        }

        /// <summary>Puts the words of a line on a face at height v, with their backing (1.4 x their width, 2.6 x their height).</summary>
        private void Dress(Face face, Line line)
        {
            Text text = face.text;
            Style style = line.style;
            text.font = style.font;
            text.fontSize = style.size;
            text.color = style.color;
            bool fit = style.fitDown > 0;
            text.resizeTextForBestFit = fit;
            text.horizontalOverflow = fit ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            if (fit)
            {
                text.resizeTextMinSize = style.fitDown;
                text.resizeTextMaxSize = style.size;
                text.rectTransform.sizeDelta = new Vector2(1080f, style.size * 2.5f);
            }
            else text.rectTransform.sizeDelta = new Vector2(1240f, style.size * 1.6f);
            text.text = line.words;
            Place(face.rect, 0.5f, line.v);
            Place(face.back.rectTransform, 0.5f, line.v);
            Back(face, style);
        }

        private static void Back(Face face, Style style)
        {
            float width = Mathf.Min(face.text.preferredWidth, 1080f);
            float height = style.size * 1.15f * (style.fitDown > 0 && face.text.preferredWidth > 1080f ? 2f : 1f);
            Size(face.back, width * 1.4f + 60f, height * 2.6f);
        }

        /// <summary>What a line should say now; "" = nothing.</summary>
        private void Say(Label label, Line line)
        {
            bool nothing = string.IsNullOrEmpty(line.key) || string.IsNullOrEmpty(line.words);
            if (nothing)
            {
                if (label.key.Length == 0) return;
                label.key = "";
                label.front.goal = 0f;
                return;
            }
            label.levelGoal = line.level;
            if (line.key != label.key)
            {
                // One after the other: the old words leave on the rear face, and the new ones start only when they
                // are gone. (Words that never showed are simply replaced; what still leaves goes on leaving.)
                if (label.front.a > 0.001f)
                {
                    Face old = label.front;
                    label.front = label.rear;
                    label.rear = old;
                    old.goal = 0f;
                }
                Face face = label.front;
                face.a = 0f;
                face.goal = 1f;
                face.wait = label.rear.a > 0.001f ? label.rear.a * LeaveSeconds + 0.02f : 0f;
                face.level = line.level;
                label.key = line.key;
                label.fadeIn = line.fadeIn > 0f ? line.fadeIn : 0.25f;
                label.swell = line.swell;
                Dress(face, line);
            }
            else if (label.front.text.text != line.words)
            {
                label.front.text.text = line.words;         // the same line with other words: in place
                Back(label.front, line.style);
            }
        }

        private void Fade(Label label)
        {
            Face front = label.front, rear = label.rear;
            rear.a = Toward(rear.a, 0f, LeaveSeconds);
            front.level = Toward(front.level, label.levelGoal, 0.25f);
            if (front.goal > front.a && front.wait > 0f) front.wait -= dt;
            else front.a = Toward(front.a, front.goal, front.goal > front.a ? label.fadeIn : LeaveSeconds);
            ShowFace(front, label.swell);
            ShowFace(rear, false);
        }

        private void ShowFace(Face face, bool swell)
        {
            bool on = face.a > 0.001f;
            Show(face.rect, on);
            Show(face.back, on);
            if (!on) return;
            face.group.alpha = Light(Smooth(face.a) * face.level);
            Shade(face.back, AsPainted, 0.8f * Smooth(face.a) * Mathf.Clamp01(face.level * 1.6f));
            Scale(face.rect, swell ? Mathf.Lerp(0.96f, 1f, Smooth(face.a)) : 1f);
        }

        private static string OneLine(string words, int most)
        {
            if (string.IsNullOrEmpty(words)) return "";
            words = words.Replace('\n', ' ').Replace('\r', ' ').Trim();
            return words.Length <= most ? words : words.Substring(0, most - 1).TrimEnd() + "…";
        }

        private void Want(int index, string key, string words, Style style, float lv, float level = 1f, float fadeIn = 0.25f, bool swell = false)
        {
            lines[index] = new Line { key = key, words = words, style = style, v = lv, level = level, fadeIn = fadeIn, swell = swell };
        }

        private void UpdateTexts(QuestAttuneState s)
        {
            for (int i = 0; i < Labels; i++) lines[i] = default;
            float t = now - phaseAt;
            // While the veil rises there are no words yet (nor while the emblem's crystal is on its way to the centre, where it dissolves).
            bool early = now - startedAt < (travelKind == TravelOut ? 0.8f : 0.5f);
            bool speaking = events != null && events.NarratorSpeaking;
            bool wantSee = false, wantNumber = false, wantGrip = false;
            string r = Count(round);
            const float kickerV = 0.80f, statusV = 0.20f;
            if (phase != QuestAttunePhase.Move && phase != QuestAttunePhase.Hold) warning = false;

            switch (early ? QuestAttunePhase.Off : phase)
            {
                case QuestAttunePhase.Connecting:
                    Want(Kicker, "attune", "The Attunement", Sc(24, ColdWhite), kickerV, 0.85f);
                    Want(Status, "waking", "The crystals are waking...", It(26, WarmWhite), statusV, 0.7f);
                    break;

                case QuestAttunePhase.NoBridge:
                    if (t > NoBridgeSeconds - 0.5f) break;          // the veil is lifting
                    Want(Kicker, "attune", "The Attunement", Sc(24, ColdWhite), kickerV, 0.85f);
                    Want(Block, "nobridge", "The crystals do not answer", Sc(44, Amber), 0.565f);
                    Want(Block + 1, "nobridge2", "Wand pointing is off: start the game with wand tracking 3", It(26, ColdWhite), 0.475f);
                    break;

                case QuestAttunePhase.Intro:
                {
                    Want(Kicker, "round" + r, "The Attunement  ·  Round " + r, Sc(24, ColdWhite), kickerV, 0.85f);
                    if (round >= 1 && round <= Instructions.Length)
                    {
                        Want(Block, "instruction" + r, Instructions[round - 1], Sc(44, ColdWhite), 0.645f);
                        Want(Block + 1, "detail" + r, Details[round - 1], It(28, GlassLine), 0.555f);
                    }
                    else
                    {
                        Style own = Sc(44, ColdWhite);
                        own.fitDown = 34;
                        Want(Block, "instruction" + r, OneLine(s.Text, 160), own, 0.62f);
                    }
                    // What the Keeper sees, steadily; both items are always there, so the row never moves. (The row
                    // waits a moment: the last round's verdict leaves this place first.)
                    wantSee = t >= LeaveSeconds + 0.04f;
                    wantGrip = wantSee && (round == 1 || round == 3 || round == 4);   // the rounds that say "as you play"
                    bool here = playerSteady.On;
                    seeWords[0] = here ? SeeYou : SeeNobody;
                    seeGood[0] = here;
                    seeGood[1] = here && tapeSteady.On;
                    seeWords[1] = seeGood[1] ? SeeTip : SeeNoTip;
                    // The start line carries no number (the countdown that follows has the only one). Where to stand goes here too.
                    if (!here)
                        Want(Block + 3, "stepin", "Step in front of the screen and it begins", Sc(30, Amber), 0.295f);
                    else if (FarForTape(s))     // the bridge holds the round meanwhile (1 Dec: a player at 3.1 m, the tip never seen)
                        Want(Block + 3, "comecloser", "Come closer  ·  about 2 m from the screen", Sc(30, Amber), 0.295f);
                    else if (StandHint(s) < 0)
                        Want(Block + 3, "stepback", "Step back a little  ·  it begins in a moment", Sc(30, TealWhite), 0.295f);
                    else if (StandHint(s) > 0)
                        Want(Block + 3, "stepcloser", "Step a little closer  ·  it begins in a moment", Sc(30, TealWhite), 0.295f);
                    else
                        Want(Block + 3, "begins", "It begins in a moment", Sc(30, TealWhite), 0.295f);
                    break;
                }

                case QuestAttunePhase.Countdown:
                    Want(Kicker, "round" + r, "The Attunement  ·  Round " + r, Sc(24, ColdWhite), kickerV, 0.85f);
                    if (string.IsNullOrEmpty(s.Error)) Want(Status, "heart", "Point at the crystal's heart", Sc(30, ColdWhite), statusV);
                    else Want(Status, "error", OneLine(s.Error, 110), Plain(20, Amber), statusV);
                    // One countdown, and only its end: 3, 2, 1. Before that the crystal and the line under it stand alone.
                    wantNumber = t >= CountdownWait && s.SecondsLeft <= 3;
                    break;

                case QuestAttunePhase.Move:
                case QuestAttunePhase.Hold:
                case QuestAttunePhase.Paused:
                {
                    // (each count is a line of its own: "three of thirteen" leaves, "four of thirteen" comes. The crystal at
                    // the top centre stands right under the kicker, and its burst covers it: the kicker waits for both.)
                    int total = Mathf.Max(s.DotsTotal, 1), at = Mathf.Min(s.DotsDone + 1, total);
                    bool under = TopCentre(u, v) || now < kickerQuietUntil;
                    Want(Kicker, "count" + r + "." + Count(at) + "." + Count(total), "Round " + r + "  ·  " + Count(at) + " of " + Count(total),
                         Sc(28, ColdWhite), kickerV, under ? 0f : 0.85f);
                    if (phase == QuestAttunePhase.Paused)
                    {
                        // two lines where the crystal is not
                        float top = v >= 0.5f ? 0.33f : 0.69f;
                        Want(Block, "paused", "I cannot see you", Sc(46, Amber), top);
                        Want(Block + 1, "paused2", "Step back in front of the screen. The crystal will wait.", It(26, ColdWhite), top - 0.08f);
                        break;
                    }
                    // The warning: once the wand's tip has been away for WarnAfter (the crystal is amber by then), and then
                    // for at least WarnAtLeast, so it never only flashes.
                    bool lost = playerSteady.On && !tapeSteady.On && tapeSteady.OffFor >= WarnAfter - TapeLostSeconds;
                    if (lost && !warning)
                    {
                        warning = true;
                        warnAt = now;
                    }
                    else if (!lost && warning && now - warnAt >= WarnAtLeast) warning = false;
                    // the status line: the grip's reminder; a warning takes its place
                    if (warning && FarForTape(s))
                        Want(Status, "notapefar", "Come closer: from there I cannot see the tip of your wand", It(26, Amber), statusV);
                    else if (warning)
                        Want(Status, "notape", "I cannot see the tip of your wand", It(26, Amber), statusV);
                    else if (!string.IsNullOrEmpty(s.Error))
                        Want(Status, "error", OneLine(s.Error, 110), Plain(20, Amber), statusV);
                    else if (again || s.DotsDone >= 13)
                        Want(Status, "again", "Once more: this one slipped from my sight", It(26, Amber), statusV);
                    else if (round >= 1 && round <= Reminders.Length)
                    {
                        // a crystal right next to the line has the place to itself (the one at the bottom centre stands on it)
                        bool beside = Mathf.Abs(v - 0.3f) < 0.01f && (Mathf.Abs(u - 0.3f) < 0.01f || Mathf.Abs(u - 0.7f) < 0.01f);
                        Want(Status, "reminder" + r, Reminders[round - 1], It(26, WarmWhite), statusV, BottomCentre(u, v) ? 0f : beside ? 0.3f : 0.85f);
                    }
                    break;
                }

                case QuestAttunePhase.Fitting:
                case QuestAttunePhase.Results:
                {
                    if (!Verdict)
                    {
                        Want(Kicker, "settles" + r, "Round " + r + "  ·  the light settles", Sc(24, ColdWhite), kickerV, 0.85f);
                        Want(Status, "learning", "The crystals are learning your aim...", It(26, WarmWhite), statusV);
                        break;
                    }
                    Want(Kicker, "complete" + r, "Round " + r + " complete", Sc(24, ColdWhite), kickerV, 0.85f);
                    if (now < fitAt + VerdictAfter + 0.15f) break;       // the web dims first: its bright lines do not cross the verdict as it forms
                    int q = Mathf.Max(1, Mathf.RoundToInt(s.QualityCm));
                    string verdict, second;
                    Color tint;
                    Style secondStyle = It(28, WarmWhite);
                    if (s.QualityCm < 0f)
                    {
                        verdict = "The light did not hold";
                        tint = Amber;
                        if (string.IsNullOrEmpty(s.Error)) second = "Keep the tip of your wand where I can see it.";
                        else if (s.Error.Length <= 70) second = s.Error;    // the bridge's words for the player (a round too poor to keep)
                        else { second = OneLine(s.Error, 110); secondStyle = Plain(20, Dim); }
                    }
                    else if (q <= 4) { verdict = "Attuned within " + Count(q) + " cm"; second = "A true aim."; tint = TealWhite; }
                    else if (q <= 8) { verdict = "Attuned within " + Count(q) + " cm"; second = "A steady hand."; tint = TealWhite; }
                    else if (q <= 25)   // 30 Nov: 16 cm at play height felt accurate in the game (big targets, aim margin)
                    {
                        verdict = "Attuned within " + Count(q) + " cm";
                        second = s.Finished ? "Close enough to cast by." : "Close. Another round will sharpen it.";
                        tint = ColdWhite;
                    }
                    else
                    {
                        verdict = "Within " + Count(q) + " cm: the light wavers";
                        second = s.Finished ? "It will serve. Attune again when you can." : "Another round will steady it.";
                        tint = Amber;
                    }
                    Want(Block, "verdict" + r, verdict, Sc(52, tint), 0.62f, 1f, 0.4f, true);
                    Want(Block + 1, "second" + r, second, secondStyle, 0.525f, 1f, 0.4f);
                    if (s.DroppedRound > 0)
                        Want(Block + 2, "dropped" + r, "Round " + Count(s.DroppedRound) + " wavered, and I have set it aside.", It(26, Amber), 0.445f, 1f, 0.4f);
                    // (no number here either: the bridge's seconds would be a third countdown)
                    Want(Block + 3, s.Finished ? "complete" : "next" + r, s.Finished ? "The attunement is complete" : "Another round follows",
                         Sc(28, GlassLine), 0.36f, 1f, 0.4f);
                    break;
                }

                case QuestAttunePhase.Done:
                    if (t < 0.7f) break;        // the lights gather first, and the results' words have left
                    if (doneSaved)
                    {
                        Want(Block, "attuned", "The wand is attuned", Sc(56, TealWhite), 0.50f, 1f, 0.4f, true);
                        if (doneQuality >= 0f)
                            Want(Block + 1, "within", "within " + Count(Mathf.Max(1, Mathf.RoundToInt(doneQuality))) + " cm", It(30, WarmWhite), 0.41f, 1f, 0.4f);
                    }
                    else
                    {
                        // stopped early, or no round good enough to keep: either way the aim from before stays in use
                        Want(Block, "unfinished", "The wand keeps its old aim", Sc(44, Amber), 0.52f, 1f, 0.4f);
                        Want(Block + 1, "unchanged", "Nothing from this attunement was kept.", It(28, ColdWhite), 0.43f, 1f, 0.4f);
                    }
                    break;
            }

            // A problem the bridge reports goes into the status line, and the attunement carries on. (The results and
            // NoBridge show theirs themselves; in a round the warnings above come first.)
            bool shownElsewhere = phase == QuestAttunePhase.Off || phase == QuestAttunePhase.NoBridge || phase == QuestAttunePhase.Results || InRound(phase);
            if (!early && !shownElsewhere && !string.IsNullOrEmpty(s.Error))
                Want(Status, "error", OneLine(s.Error, 110), Plain(20, Amber), statusV);

            // The Keeper's subtitle covers the bottom of the screen while he speaks: his words are in the status line's place.
            if (speaking && lines[Status].key != null) lines[Status].level = 0f;
            for (int i = 0; i < Labels; i++)
            {
                Say(labels[i], lines[i]);
                Fade(labels[i]);
            }

            // ---- the operator's keys (only the keys: the bridge's own one-line result is in its log)
            operA = Toward(operA, phase != QuestAttunePhase.Off && !early ? 1f : 0f, 0.3f);
            Show(operGroup, operA > 0.001f);
            if (operA > 0.001f) operGroup.alpha = Light(0.85f * operA);

            UpdateSee(wantSee);
            UpdateGrip(wantGrip);
            UpdateNumeral(wantNumber, s);
        }

        /// <summary>The grip pictures come with the Intro of the rounds that say "as you play" and leave with it.</summary>
        private void UpdateGrip(bool wanted)
        {
            gripA = Toward(gripA, wanted ? 1f : 0f, wanted ? 0.4f : LeaveSeconds);
            bool shown = gripA > 0.001f;
            Show(gripRow, shown);
            Show(gripBackPlay, shown);
            Show(gripBackEye, shown);
            if (!shown) return;
            gripGroup.alpha = Light(Smooth(gripA));
            Shade(gripBackPlay, AsPainted, 0.8f * Smooth(gripA));
            Shade(gripBackEye, AsPainted, 0.8f * Smooth(gripA));
        }

        private int standHint;
        private bool farForTape;

        /// <summary>
        /// The player stands too far for the Kinect to see the wand's tip: over 2.6 m with the tip unseen (back under 2.5 m,
        /// or the tip seen, ends it). The bridge holds the round's start meanwhile (CalibrationOptions.AutoFarMeters). On
        /// 1 Dec a player at 3.1 m went through a whole round with the tip never seen; everyone seen stood 2.1-2.3 m away.
        /// </summary>
        private bool FarForTape(QuestAttuneState s)
        {
            float d = s.Distance;
            if (!s.PlayerSeen || d <= 0f || tapeSteady.On) return farForTape = false;
            farForTape = farForTape ? d > 2.5f : d > 2.6f;
            return farForTape;
        }

        /// <summary>
        /// Too near (-1) or too far (+1) for the Kinect, else 0: under 1.5 m and over 2.8 m, with a little room before
        /// it changes back, so a player standing right at a limit does not make the line flip.
        /// </summary>
        private int StandHint(QuestAttuneState s)
        {
            float d = s.Distance;
            if (!s.PlayerSeen || d <= 0f) return standHint;
            if (standHint < 0 ? d >= 1.62f : d < 1.5f) standHint = d < 1.5f ? -1 : 0;
            if (standHint > 0 ? d <= 2.68f : d > 2.8f) standHint = d > 2.8f ? 1 : 0;
            return standHint;
        }

        /// <summary>
        /// The Intro's status row: "I see you" and "I see the tip of your wand", or what is missing in amber with an open
        /// diamond. The two items stand at fixed places either side of the row's middle gap (the left one's words end
        /// there, the right one's begin there), and only the item whose words change fades (the old words out, then
        /// the new ones in): the row itself only comes with the Intro and leaves with it.
        /// </summary>
        private void UpdateSee(bool wanted)
        {
            if (wanted && !seeLaid) LayOutSee();
            bool fresh = wanted && seeA <= 0f;
            seeA = Toward(seeA, wanted ? 1f : 0f, wanted ? 0.25f : LeaveSeconds);
            bool shown = seeA > 0.001f;
            Show(seeRow, shown);
            Show(seeBack, shown);
            if (!shown) return;
            for (int i = 0; i < 2; i++)
            {
                SeeItem item = see[i];
                string key = seeWords[i] + (seeGood[i] ? "+" : "-");
                bool changed = wanted && key != item.key;
                if (fresh)
                {
                    // the row appears: its items are simply there, with it
                    item.rear.a = 0f;
                    item.front.a = 1f;
                    item.front.wait = 0f;
                }
                else if (changed)
                {
                    // one item changes: its old words leave, then the new ones come; the other item stays as it is
                    if (item.front.a > 0.001f)
                    {
                        SeeFace old = item.front;
                        item.front = item.rear;
                        item.rear = old;
                    }
                    item.front.a = 0f;
                    item.front.wait = item.rear.a > 0.001f ? item.rear.a * LeaveSeconds + 0.02f : 0f;
                }
                if (changed)
                {
                    item.front.goal = 1f;
                    item.key = key;
                    DressSee(item.front, i, seeWords[i], seeGood[i]);
                }
                SeeFace front = item.front, rear = item.rear;
                rear.a = Toward(rear.a, 0f, LeaveSeconds);
                if (front.goal > front.a && front.wait > 0f) front.wait -= dt;
                else front.a = Toward(front.a, front.goal, 0.25f);
                foreach (SeeFace face in new[] { front, rear })
                {
                    bool on = face.a > 0.001f;
                    Show(face.rect, on);
                    if (on) face.group.alpha = Light(Smooth(face.a));
                }
            }
            seeGroup.alpha = Light(Smooth(seeA));
            Shade(seeBack, AsPainted, 0.8f * Smooth(seeA));
        }

        /// <summary>
        /// The row's fixed places, measured once: its middle gap stands so that the usual row ("I see you" and "I see
        /// the tip of your wand") is centred; the longer wordings grow outward from the gap. One backing for the widest row.
        /// </summary>
        private void LayOutSee()
        {
            seeLaid = true;
            Text measure = see[0].front.text;
            float Wide(string words)
            {
                measure.text = words;
                return SeeDiamond + SeeSpace + measure.preferredWidth;
            }
            float you = Wide(SeeYou), nobody = Wide(SeeNobody), tip = Wide(SeeTip), noTip = Wide(SeeNoTip);
            measure.text = "";
            seeMiddle = (you - tip) * 0.5f;
            float left = seeMiddle - SeeGap * 0.5f - Mathf.Max(you, nobody), right = seeMiddle + SeeGap * 0.5f + Mathf.Max(tip, noTip);
            seeBack.rectTransform.anchoredPosition = new Vector2((left + right) * 0.5f, 0f);
            Size(seeBack, (right - left) * 1.3f + 60f, 26f * 1.15f * 2.6f);
            foreach (SeeItem item in see) item.key = "";
        }

        private void DressSee(SeeFace face, int item, string words, bool good)
        {
            face.text.text = words;
            face.text.color = good ? WarmWhite : Amber;
            Show(face.full, good);
            Show(face.open, !good);
            float diamondX, wordsX;
            if (item == 0)
            {
                wordsX = seeMiddle - SeeGap * 0.5f;                                  // the words' right end
                diamondX = wordsX - face.text.preferredWidth - SeeSpace - SeeDiamond * 0.5f;
            }
            else
            {
                diamondX = seeMiddle + SeeGap * 0.5f + SeeDiamond * 0.5f;
                wordsX = diamondX + SeeDiamond * 0.5f + SeeSpace;                    // the words' left end
            }
            face.full.rectTransform.anchoredPosition = face.open.rectTransform.anchoredPosition = new Vector2(diamondX, 0f);
            face.text.rectTransform.anchoredPosition = new Vector2(wordsX, 0f);
        }

        /// <summary>The countdown's numeral (3, 2, 1): each new number comes a little large and settles (scale 1.15 -> 1, alpha 0.6 -> 1 in 0.25 s).</summary>
        private void UpdateNumeral(bool wanted, QuestAttuneState s)
        {
            numeralA = Toward(numeralA, wanted ? 1f : 0f, wanted ? 0.3f : LeaveSeconds);
            bool shown = numeralA > 0.001f;
            Show(numeralGroup, shown);
            Show(numeralBack, shown);
            if (!shown) return;
            if (wanted)
            {
                int n = Mathf.Max(1, s.SecondsLeft);
                if (n != numeralShown)
                {
                    numeralShown = n;
                    numeralAt = now;
                    numeral.text = n.ToString(CultureInfo.InvariantCulture);
                }
            }
            float k = Mathf.Clamp01((now - numeralAt) / 0.25f);
            Scale(numeral.transform, Mathf.Lerp(1.15f, 1f, EaseOut(k)));
            numeralGroup.alpha = Light(numeralA * Mathf.Lerp(0.6f, 1f, k));
            Shade(numeralBack, AsPainted, 0.7f * numeralA);
        }
    }
}
