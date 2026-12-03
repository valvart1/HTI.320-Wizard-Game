using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// The crystals of the wand attunement (a part of QuestAttuneFx; design 3.3 to 3.5):
    ///  - the active crystal at the bridge's (U, V): its heart (a small star with a white dot) is the aim point and never
    ///    moves; Move = a ring closing on it, Hold = the ring is a track, an arc fills clockwise and light grows from the
    ///    heart; the wand's tip lost (steadily: QuestAttuneFx.TapeLostSeconds) = amber, dashed and hollow; Paused =
    ///    dimmed inside an open amber ring
    ///  - the lit moment where the hold was (a burst that overlaps the next crystal's move), and the star it leaves
    ///  - the light thread: a small comet from the lit crystal to the next
    ///  - the web: when all thirteen are lit, lines join them into the facets of one great crystal
    ///  - the end: the lights gather into one great crystal
    ///  - the crystal that glides from the menu's emblem to the screen's centre at the start, and back at the end
    /// Sizes are parts of the screen's height (H), as in the design.
    /// </summary>
    public partial class QuestAttuneFx
    {
        // ---- sizes (x H)
        private const float CrystalUnit = 0.060f;       // the glyph's half-height: a crystal is 0.12 H high
        private const float RingWide = 0.240f, RingTrack = 0.075f, RingPaused = 0.140f;
        private const float GlowSize = 0.26f, StarSize = 0.030f, StarLit = 0.0417f, DotSize = 0.0085f, HeartGlow = 0.05f;
        /// <summary>The markers (the stars the lit crystals leave): 22 px, and their level in a round (a projector loses less).</summary>
        private const float MarkerStar = 22f / 720f, MarkerGlow = 0.058f, MarkerHollow = 21f / 720f, MarkerLevel = 0.75f;
        /// <summary>In the countdown the crystal, its wide ring and the numeral wait this long: the Intro's words leave first.</summary>
        private const float CountdownWait = 0.25f;
        private const float GreatU = 0.5f, GreatV = 0.75f, GreatUnit = 0.120f;
        /// <summary>A pixel of the 1280 x 720 reference, as a part of H.</summary>
        private const float Px = 1f / 720f;

        // ---- the active crystal
        private RectTransform crystal;
        private CanvasGroup crystalBody;
        private RawImage cGlow, cLight, cLines, cHeartGlow, cStar, cDot;
        private QuestAttuneShapeFx cRing, cDash, cArc;
        private bool crystalHidden = true, crystalFresh;
        private float crystalA, crystalAt = -100f;
        private float ringA, ringR = RingWide, ringTeal;
        private float ringFrom = RingWide;      // where this crystal's ring starts closing (smaller near the screen's edge)
        private float fillShown, fillA, glowA, amber, wake, pausedT, starGrow;

        // ---- the lit moment
        private const int GhostLit = 1, GhostHollow = 2, GhostMotes = 3;
        private RectTransform ghost;
        private RawImage gGlow, gLight, gLines;
        private QuestAttuneShapeFx gRing;
        private RawImage[] gSparks = new RawImage[10];
        private float[] sparkAngle = new float[10], sparkReach = new float[10];
        private int ghostKind;
        private float ghostAt = -100f, ghostTurn;

        // ---- the markers
        private sealed class Marker
        {
            public RectTransform rect;
            public RawImage glow, star, open;
            public float u, v, a, hollowT, twinkle, hz, showAt;
            public int dot = -1;
            public bool on, hollow;
        }
        private readonly Marker[] markers = new Marker[16];
        private float markerLevel = MarkerLevel;

        // ---- the light thread
        private RectTransform comet;
        private RawImage cometStar, cometTail;
        private float threadAt = -100f;
        private Vector2 threadFrom, threadTo;

        // ---- the web
        private static readonly float[] WebLines =
        {
            0.5f, 0.1f, 0.5f, 0.9f,   0.1f, 0.5f, 0.9f, 0.5f,       // the cross
            0.1f, 0.1f, 0.9f, 0.9f,   0.1f, 0.9f, 0.9f, 0.1f,       // the diagonals
            0.1f, 0.1f, 0.9f, 0.1f,   0.9f, 0.1f, 0.9f, 0.9f,   0.9f, 0.9f, 0.1f, 0.9f,   0.1f, 0.9f, 0.1f, 0.1f,     // the outer frame
            0.3f, 0.3f, 0.7f, 0.3f,   0.7f, 0.3f, 0.7f, 0.7f,   0.7f, 0.7f, 0.3f, 0.7f,   0.3f, 0.7f, 0.3f, 0.3f,     // the inner frame
        };
        private RectTransform web;
        private RectTransform[] webLine;
        private RawImage[] webCore, webGlow;
        private float webShown, webAtDone;

        // ---- the great crystal of the end
        private RectTransform great, greatCore;
        private RawImage grGlow, grLight, grLines, grHeart, grStar, grDot;
        private QuestAttuneShapeFx grHalo, grBurst;
        private float greatA, greatBurstAt = -100f;
        private bool greatBurst, greatHanded;

        // ---- the crystal on its way between the emblem and the screen
        private const int TravelOut = 1, TravelHome = 2;
        private RectTransform traveller;
        private RawImage tGlass, tLight, tLines, tStar, tDot;
        private int travelKind;
        private float travelAt = -100f;
        private bool travelMotes;

        private static void Show(Component part, bool on)
        {
            if (part.gameObject.activeSelf != on) part.gameObject.SetActive(on);
        }

        // ------------------------------------------------------------------ the active crystal

        private void BuildCrystal()
        {
            crystal = Node("Crystal", root);
            cGlow = Picture("Glow", crystal, QuestAttuneArt.Glow, With(Teal, 0f));
            cRing = Ring("Ring", crystal, With(ColdWhite, 0f));
            cDash = Ring("Dashes", crystal, With(Amber, 0f));
            cArc = Ring("Arc", crystal, With(Teal, 0f));
            RectTransform body = Node("Body", crystal);
            crystalBody = Group(body);
            Glyph(Picture("Glass", body, QuestAttuneArt.Body, With(Smoky, QuestAttuneArt.Dark(0.85f))), CrystalUnit * 720f);
            cLight = Picture("Light", body, QuestAttuneArt.Body, With(Teal, 0f));
            cLines = Picture("Lines", body, QuestAttuneArt.Lines, With(GlassLine, 0.9f));
            cHeartGlow = Picture("HeartGlow", body, QuestAttuneArt.Glow, new Color(1f, 1f, 1f, 0f));
            cStar = Picture("Star", body, QuestAttuneArt.Star, Teal);
            cDot = Picture("Dot", body, QuestAttuneArt.Dot, Color.white);
            crystal.gameObject.SetActive(false);
        }

        /// <summary>A crystal is shown: new at its place (cu, cv) (it fades in, its ring starts wide), or the one that is there goes on.</summary>
        private void CrystalAppears(bool fresh, float t, float cu, float cv)
        {
            crystalHidden = false;
            crystalFresh = fresh;
            ringFrom = RingStart(cu, cv);
            if (!fresh) return;
            crystalAt = t;
            crystalA = 0f;
            ringA = 0f;
            ringR = ringFrom;
            ringTeal = 0f;
            fillShown = 0f;
            fillA = 0f;
            glowA = 0f;
            amber = 0f;
            wake = 0f;
            pausedT = 0f;
            starGrow = 0f;
        }

        /// <summary>
        /// Where the closing ring of a crystal at (cu, cv) starts (x H). In the open it is the wide ring; near an edge
        /// of the screen a ring that wide would be cut to a stray arc, so there it starts at about the distance to the
        /// nearest edge (a quarter more, so that it still visibly closes; never under 1.5 x the track).
        /// </summary>
        private float RingStart(float cu, float cv)
        {
            float aspect = W / Mathf.Max(H, 1f);
            float edge = Mathf.Min(Mathf.Min(cv, 1f - cv), Mathf.Min(cu, 1f - cu) * aspect);
            return Mathf.Clamp(edge * 1.25f, RingTrack * 1.5f, RingWide);
        }

        private void UpdateCrystal(QuestAttuneState s)
        {
            bool has = InRound(phase) && !crystalHidden;
            bool count = phase == QuestAttunePhase.Countdown, move = phase == QuestAttunePhase.Move;
            bool hold = phase == QuestAttunePhase.Hold, paused = phase == QuestAttunePhase.Paused;
            float tp = now - phaseAt;

            // The phase's progress between the bridge's 30 states a second: its own clock at the bridge's pace, pulled
            // gently to what the bridge says, so nothing steps and the timing stays the bridge's.
            if (move || hold)
            {
                float said = Mathf.Clamp01(s.Progress);
                local += dt / (move ? MoveSeconds : HoldSeconds);
                local += (said - local) * Mathf.Min(1f, dt * 10f);
                local = Mathf.Clamp(local, 0f, Mathf.Min(1f, said + 0.08f));
            }

            // ---- presence: a new crystal fades in over 0.35 s from 0.15 s after its ring appeared (in the countdown
            // the crystal and its ring come together, once the Intro's words have left)
            bool early = count && tp < CountdownWait;
            bool waiting = early || (crystalFresh && move && now - crystalAt < 0.15f);
            crystalA = Toward(crystalA, has && !waiting ? 1f : 0f, has ? 0.35f : 0.25f);
            pausedT = Toward(pausedT, has && paused ? 1f : 0f, 0.3f);

            // ---- the ring: wide and still in the countdown, closing during the move, the track during the hold, open and amber while paused
            float ringGoal = 0f, radiusGoal = ringR, tealGoal = 0f;
            if (has && count) { ringGoal = early ? 0f : 0.6f; radiusGoal = ringFrom; }
            else if (has && move) { ringGoal = 1f; radiusGoal = Mathf.Lerp(ringFrom, RingTrack, Smooth(local)); }
            else if (has && hold) { ringGoal = 0.5f; radiusGoal = RingTrack; tealGoal = 1f; }
            else if (has && paused) { ringGoal = Breathe(0.36f, 0.5f, 2f); radiusGoal = RingPaused; }
            ringA = Toward(ringA, ringGoal, 0.3f);
            ringR = Mathf.MoveTowards(ringR, radiusGoal, dt * 0.7f);
            ringTeal = Toward(ringTeal, tealGoal, 0.15f);
            float pulse = hold ? 1f + 0.06f * (1f - Mathf.Clamp01(tp / 0.15f)) : 1f;     // the ring "locks"

            // ---- the fill: the arc and the light from the heart (they keep their last size while they fade)
            if (hold && has) fillShown = local;
            fillA = Toward(fillA, has && hold ? 1f : 0f, hold ? 0.12f : 0.2f);
            // amber, dashed and hollow once the wand's tip is lost (steadily: a frame or two unseen changes nothing), in over 0.35 s
            bool blind = has && hold && playerSteady.On && !tapeSteady.On;
            amber = Toward(amber, blind ? 1f : 0f, blind ? 0.35f : 0.2f);
            glowA = Toward(glowA, has && hold ? Mathf.Lerp(0.20f, 0.75f, fillShown) * (1f - amber) : 0f, 0.25f);
            wake = Toward(wake, has && hold ? Mathf.Clamp01((fillShown - 0.9f) / 0.07f) * (1f - amber) : 0f, 0.12f);
            starGrow = Toward(starGrow, has && hold ? fillShown * (1f - amber) : 0f, 0.2f);

            bool visible = crystalA > 0.001f || ringA > 0.001f || fillA > 0.001f || glowA > 0.001f;
            Show(crystal, visible);
            if (!visible) return;
            Place(crystal, u, v);

            Color ringColor = Color.Lerp(Color.Lerp(ColdWhite, DeepTeal, ringTeal), Amber, pausedT);
            cRing.Set(ringR * H * pulse, 3f * Px * H);
            Paint(cRing, ringColor, ringA * (1f - amber));
            cDash.Set(RingTrack * H * pulse, 3f * Px * H, 1f, 22, 0.55f, true);
            Paint(cDash, Amber, 0.75f * amber * fillA);

            Color light = Color.Lerp(Teal, Amber, amber);
            cArc.Set(RingTrack * H * pulse, 5f * Px * H, fillShown, 0, 0.6f, true);
            Paint(cArc, light, fillA * Mathf.Lerp(1f, 0.55f, amber));
            Size(cGlow, GlowSize * H, GlowSize * H);
            Paint(cGlow, Teal, glowA);

            // ---- the crystal itself (laid out for a 720 px high canvas, scaled as one): the heart is its centre
            crystalBody.alpha = Light(crystalA * Mathf.Lerp(1f, 0.45f, pausedT));
            Scale(crystalBody.transform, H / 720f);
            Glyph(cLight, CrystalUnit * 720f);
            Scale(cLight.transform, 0.16f + 0.84f * fillShown);      // the light: a smaller copy of the body, growing from the heart
            Paint(cLight, light, fillA * Mathf.Lerp(0.9f, 0.55f, amber));
            Glyph(cLines, CrystalUnit * 720f);
            Paint(cLines, Color.Lerp(GlassLine, TealWhite, wake), Mathf.Lerp(0.9f, 1f, wake));
            float heart = HeartGlow * 720f;
            Size(cHeartGlow, heart, heart);
            Paint(cHeartGlow, Color.white, 0.7f * fillShown * fillA * (1f - amber));
            float star = Mathf.Lerp(StarSize, StarLit, starGrow) * 720f;
            Size(cStar, star, star);
            Paint(cStar, Teal, count ? Breathe(0.7f, 1f, 2f) : 1f);
            Size(cDot, DotSize * 720f, DotSize * 720f);
        }

        // ------------------------------------------------------------------ the lit moment

        private void BuildGhost()
        {
            ghost = Node("Lit", root);
            gGlow = Picture("Glow", ghost, QuestAttuneArt.Glow, With(TealWhite, 0f));
            gRing = Ring("Burst", ghost, With(TealWhite, 0f));
            gLight = Picture("Light", ghost, QuestAttuneArt.Body, With(TealWhite, 0f));
            gLines = Picture("Lines", ghost, QuestAttuneArt.Lines, With(TealWhite, 0f));
            var random = new System.Random(7);
            for (int i = 0; i < gSparks.Length; i++)
            {
                gSparks[i] = Picture("Spark" + i, ghost, QuestAttuneArt.Star, With(TealWhite, 0f));
                sparkAngle[i] = (i + (float)random.NextDouble() * 0.7f) * Mathf.PI * 2f / gSparks.Length;
                sparkReach[i] = Mathf.Lerp(0.10f, 0.16f, (float)random.NextDouble());
            }
            ghost.gameObject.SetActive(false);
        }

        /// <summary>
        /// The hold ran out: the crystal is lit. The burst plays where the hold was (the next crystal already appears
        /// elsewhere), and a star stays. With the wand's tip seen in less than 30 % of the hold (the bridge's own rule
        /// for showing a crystal again) there is no burst: it fades into a hollow amber marker.
        /// </summary>
        private void Lit(float t)
        {
            holdOpen = false;
            litAt = t;
            bool hollow = holdFrames >= 12 && holdTape < 0.3f * holdFrames;
            crystalHidden = true;
            crystalA = 0f;
            ringA = 0f;
            fillA = 0f;
            glowA = 0f;
            Marker m = MarkerFor(holdDot, holdU, holdV);
            m.on = true;
            m.hollow = hollow;
            m.dot = holdDot;
            m.u = holdU;
            m.v = holdV;
            m.showAt = t + (hollow ? 0.1f : 0.2f);       // the star is there as the crystal has folded into its heart
            StartGhost(holdU, holdV, hollow ? GhostHollow : GhostLit, t);
            if (!hollow) Flash(0.035f, 0.2f, TealWhite);      // (0.06 lifted the whole screen: 39 small flickers on a projector)
            // The top-centre crystal's swell and burst reach the kicker: it stays away until they are over.
            if (TopCentre(holdU, holdV)) kickerQuietUntil = t + 0.7f;
        }

        /// <summary>The crystal right under the kicker (0.5, 0.9), and the one right over the status line (0.5, 0.1).</summary>
        private static bool TopCentre(float cu, float cv) => Mathf.Abs(cu - 0.5f) < 0.01f && Mathf.Abs(cv - 0.9f) < 0.01f;
        private static bool BottomCentre(float cu, float cv) => Mathf.Abs(cu - 0.5f) < 0.01f && Mathf.Abs(cv - 0.1f) < 0.01f;

        private void StartGhost(float gu, float gv, int kind, float t)
        {
            ghostKind = kind;
            ghostAt = t;
            ghostTurn = (t * 2.399f) % (Mathf.PI * 2f);      // another turn of the sparks every time
            Place(ghost, gu, gv);
        }

        private void UpdateGhost()
        {
            float t = now - ghostAt;
            if (ghostKind == 0 || t > 0.75f)
            {
                ghostKind = 0;
                Show(ghost, false);
                return;
            }
            Show(ghost, true);
            bool lit = ghostKind == GhostLit, hollow = ghostKind == GhostHollow;
            float unit = CrystalUnit * H;
            Glyph(gLight, unit);
            Glyph(gLines, unit);
            if (lit)
            {
                // the light flashes teal white, the crystal swells to 1.25 x and folds into its heart (0.45 s)
                float swell = t < 0.12f ? Mathf.Lerp(1f, 1.25f, EaseOut(t / 0.12f)) : 1.25f * (1f - EaseIn((t - 0.12f) / 0.33f));
                float a = 1f - Smooth((t - 0.27f) / 0.18f);
                Scale(gLight.transform, swell);
                Scale(gLines.transform, swell);
                Paint(gLight, Color.Lerp(TealWhite, Teal, Mathf.Clamp01(t / 0.35f)), 0.95f * a);
                Paint(gLines, TealWhite, a);
                float glow = GlowSize * (1f + 0.5f * EaseOut(t / 0.5f)) * H;
                Size(gGlow, glow, glow);
                Paint(gGlow, TealWhite, 0.8f * (1f - Smooth(t / 0.55f)));
                // the burst ring: 0.075 -> 0.20 H, 4 px -> 1 px, 0.5 s
                float k = Mathf.Clamp01(t / 0.5f);
                gRing.Set(Mathf.Lerp(RingTrack, 0.20f, EaseOut(k)) * H, Mathf.Lerp(4f, 1f, k) * Px * H);
                Paint(gRing, TealWhite, 0.9f * (1f - Smooth(k)));
            }
            else if (hollow)
            {
                float k = Smooth(t / 0.4f);
                Scale(gLight.transform, Mathf.Lerp(1f, 0.3f, k));
                Scale(gLines.transform, 1f);
                Paint(gLight, Amber, 0.5f * (1f - k));
                Paint(gLines, GlassLine, 0.9f * (1f - k));
                Paint(gGlow, TealWhite, 0f);
                Paint(gRing, TealWhite, 0f);
            }
            else
            {
                Paint(gLight, Teal, 0f);
                Paint(gLines, Teal, 0f);
                Paint(gGlow, Teal, 0f);
                Paint(gRing, Teal, 0f);
            }
            // the sparks: small stars flying out and fading (0.6 s); a few teal motes when the emblem's crystal dissolves
            for (int i = 0; i < gSparks.Length; i++)
            {
                bool on = lit || (ghostKind == GhostMotes && i % 2 == 0);
                if (!on) { Paint(gSparks[i], TealWhite, 0f); continue; }
                float reach = (lit ? sparkReach[i] : sparkReach[i] * 0.55f) * H;
                float d = Mathf.Lerp(0.03f * H, reach, EaseOut(t / 0.6f));
                float angle = sparkAngle[i] + ghostTurn;
                gSparks[i].rectTransform.anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * d;
                float size = (lit ? 9f : 7f) * Px * H;
                Size(gSparks[i], size, size);
                Paint(gSparks[i], lit ? TealWhite : Teal, 0.9f * (1f - Smooth((t - 0.15f) / 0.45f)));
            }
        }

        // ------------------------------------------------------------------ the markers

        private void BuildMarkers()
        {
            RectTransform layer = Node("Markers", root);
            Stretch(layer);
            var random = new System.Random(11);
            for (int i = 0; i < markers.Length; i++)
            {
                var m = new Marker { rect = Node("Marker" + i, layer) };
                m.glow = Picture("Glow", m.rect, QuestAttuneArt.Glow, With(Teal, 0f));
                m.star = Picture("Star", m.rect, QuestAttuneArt.Star, With(Teal, 0f));
                m.open = Picture("Hollow", m.rect, QuestAttuneArt.DiamondOpen, With(Amber, 0f));
                m.twinkle = (float)random.NextDouble() * Mathf.PI * 2f;
                m.hz = Mathf.Lerp(0.3f, 0.7f, (float)random.NextDouble());
                m.rect.gameObject.SetActive(false);
                markers[i] = m;
            }
        }

        /// <summary>The marker of a dot (the one it has, by its id or its place), else a free one.</summary>
        private Marker MarkerFor(int id, float mu, float mv)
        {
            Marker free = null;
            foreach (Marker m in markers)
            {
                if (m.on || m.a > 0f)
                {
                    if ((id >= 0 && m.dot == id) || (Mathf.Abs(m.u - mu) < 0.01f && Mathf.Abs(m.v - mv) < 0.01f)) return m;
                }
                else if (free == null) free = m;
            }
            return free ?? markers[0];
        }

        private int MarkersOn()
        {
            int n = 0;
            foreach (Marker m in markers) if (m != null && m.on) n++;
            return n;
        }

        private void ClearMarkers(bool atOnce)
        {
            foreach (Marker m in markers)
            {
                if (m == null) continue;
                m.on = false;
                if (atOnce) m.a = 0f;
            }
        }

        private void UpdateMarkers()
        {
            bool settling = Settling, verdict = Verdict;
            markerLevel = Mathf.MoveTowards(markerLevel, settling ? 0.9f : verdict ? 0.3f : MarkerLevel, dt / 0.6f);
            float together = settling ? Breathe(0.72f, 1f, 1.4f) : 1f;
            bool gather = phase == QuestAttunePhase.Done && doneSaved;
            bool crystalThere = InRound(phase) && !crystalHidden;
            for (int i = 0; i < markers.Length; i++)
            {
                Marker m = markers[i];
                // The crystal that is shown again stands where its marker is: the marker goes (a new one comes when it is lit).
                if (m.on && crystalThere && now >= m.showAt && Mathf.Abs(m.u - u) < 0.01f && Mathf.Abs(m.v - v) < 0.01f) m.on = false;
                bool there = m.on && now >= m.showAt;
                m.a = Toward(m.a, there ? 1f : 0f, there ? 0.25f : 0.4f);
                m.hollowT = Toward(m.hollowT, m.hollow ? 1f : 0f, 0.3f);
                if (m.a <= 0f) { Show(m.rect, false); continue; }
                Show(m.rect, true);
                float mu = m.u, mv = m.v, shrink = 1f;
                if (gather)
                {
                    // the thirteen lights fly to the great crystal's place, each 0.02 s after the last
                    float k = EaseIn((now - doneAt - 0.02f * i) / 0.34f);
                    mu = Mathf.Lerp(m.u, GreatU, k);
                    mv = Mathf.Lerp(m.v, GreatV, k);
                    shrink = 1f + 0.6f * k;
                    if (k >= 1f) { m.on = false; m.a = 0f; Show(m.rect, false); continue; }
                }
                Place(m.rect, mu, mv);
                float level = markerLevel * together;
                if (!settling && !verdict && !gather) level += 0.1f * Mathf.Sin(now * Mathf.PI * 2f * m.hz + m.twinkle);
                if (gather) level = 0.9f;
                float lit = m.a * (1f - m.hollowT);
                float star = MarkerStar * H * shrink;
                Size(m.star, star, star);
                Paint(m.star, Teal, lit * level);
                Size(m.glow, MarkerGlow * H * shrink, MarkerGlow * H * shrink);
                Paint(m.glow, Teal, lit * 0.36f * level);
                Size(m.open, MarkerHollow * H, MarkerHollow * H);
                Paint(m.open, Amber, m.a * m.hollowT * (verdict ? 0.4f : MarkerLevel));
            }
        }

        // ------------------------------------------------------------------ the light thread

        private void BuildThread()
        {
            comet = Node("Thread", root);
            cometTail = Picture("Tail", comet, QuestAttuneArt.Glow, With(TealWhite, 0f));
            cometTail.rectTransform.pivot = new Vector2(0.85f, 0.5f);
            cometStar = Picture("Star", comet, QuestAttuneArt.Star, With(TealWhite, 0f));
            comet.gameObject.SetActive(false);
        }

        /// <summary>A comet runs from the crystal just lit to the next one, so the eye never has to search for it.</summary>
        private void Thread(float fromU, float fromV, float toU, float toV)
        {
            threadFrom = new Vector2(fromU, fromV);
            threadTo = new Vector2(toU, toV);
            threadAt = litAt;
        }

        private void UpdateThread()
        {
            float t = now - threadAt;
            if (t < 0.05f || t > 0.45f || !InRound(phase))
            {
                Show(comet, false);
                return;
            }
            Show(comet, true);
            float k = Smooth((t - 0.05f) / 0.4f);
            Vector2 at = Vector2.Lerp(threadFrom, threadTo, k);
            Place(comet, at.x, at.y);
            Vector2 way = new Vector2((threadTo.x - threadFrom.x) * W, (threadTo.y - threadFrom.y) * H);
            comet.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            float a = 0.8f * Mathf.Min(1f, Mathf.Min((t - 0.05f) / 0.06f, (0.45f - t) / 0.1f));
            Size(cometTail, 0.075f * H, 6f * Px * H);
            Paint(cometTail, TealWhite, a * 0.8f);
            Size(cometStar, 11f * Px * H, 11f * Px * H);
            cometStar.rectTransform.localRotation = Quaternion.Inverse(comet.localRotation);
            Paint(cometStar, TealWhite, a);
        }

        // ------------------------------------------------------------------ the web

        private void BuildWeb()
        {
            web = Node("Web", root);
            Stretch(web);
            int n = WebLines.Length / 4;
            webLine = new RectTransform[n];
            webCore = new RawImage[n];
            webGlow = new RawImage[n];
            for (int i = 0; i < n; i++)
            {
                webLine[i] = Node("Line" + i, web);
                webGlow[i] = Picture("Glow", webLine[i], QuestAttuneArt.Line, With(Teal, 0f));
                webCore[i] = Picture("Core", webLine[i], QuestAttuneArt.Line, With(Teal, 0f));
            }
            web.gameObject.SetActive(false);
        }

        /// <summary>
        /// All thirteen are lit: lines of light join them, and they turn out to be the facets of one great crystal. The
        /// draw starts 0.3 s after the last crystal's burst and runs outward from the middle (the cross and the
        /// diagonals 0.3 .. 0.9 s, the two frames 0.7 .. 1.3 s); under the verdict it dims (to 0.08: its middle line
        /// runs right under the verdict's second line); at the end it fades from where it is, in 0.35 s, with no flash.
        /// </summary>
        private void UpdateWeb()
        {
            bool settling = Settling;
            if (phase == QuestAttunePhase.Done)
                webShown = webAtDone * (1f - Smooth((now - doneAt) / 0.35f));
            else
            {
                float goal = !webWanted ? 0f : settling ? 1f : Verdict ? 0.18f : 0f;
                webShown = Mathf.MoveTowards(webShown, goal, dt / 0.4f);
            }
            if (webShown <= 0.001f)
            {
                Show(web, false);
                return;
            }
            Show(web, true);
            float since = now - fitAt;
            for (int i = 0; i < webLine.Length; i++)
            {
                // while the bridge computes, a soft pulse runs outward every 1.4 s: the cross and the diagonals, the inner frame, the outer frame
                float lag = i < 4 ? 0f : i < 8 ? 0.30f : 0.15f;
                float pulse = settling ? Breathe(0.85f, 1.2f, 1.4f, -lag * Mathf.PI * 2f / 1.4f) : 1f;
                var from = new Vector2(WebLines[i * 4] * W, WebLines[i * 4 + 1] * H);
                var to = new Vector2(WebLines[i * 4 + 2] * W, WebLines[i * 4 + 3] * H);
                float grown = i < 4 ? Smooth((since - 0.3f) / 0.6f) : Smooth((since - 0.7f) / 0.6f);
                float length = (to - from).magnitude * grown;
                Place(webLine[i], (WebLines[i * 4] + WebLines[i * 4 + 2]) * 0.5f, (WebLines[i * 4 + 1] + WebLines[i * 4 + 3]) * 0.5f);
                webLine[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(to.y - from.y, to.x - from.x) * Mathf.Rad2Deg);
                Size(webCore[i], length, 2f / QuestAttuneArt.LineCore * Px * H);
                Paint(webCore[i], Teal, 0.45f * webShown * pulse);
                Size(webGlow[i], length, 7f / QuestAttuneArt.LineCore * Px * H);
                Paint(webGlow[i], Teal, 0.10f * webShown * pulse);
            }
        }

        // ------------------------------------------------------------------ the great crystal

        private void BuildGreat()
        {
            great = Node("Great", root);
            grGlow = Picture("Glow", great, QuestAttuneArt.Glow, With(Teal, 0f));
            grHalo = Ring("Halo", great, With(Teal, 0f));
            grBurst = Ring("Burst", great, With(TealWhite, 0f));
            greatCore = Node("Core", great);
            grLight = Picture("Light", greatCore, QuestAttuneArt.Body, With(Teal, 0f));
            grLines = Picture("Lines", greatCore, QuestAttuneArt.Lines, With(TealWhite, 0f));
            grHeart = Picture("HeartGlow", greatCore, QuestAttuneArt.Glow, new Color(1f, 1f, 1f, 0f));
            grStar = Picture("Star", greatCore, QuestAttuneArt.Star, With(TealWhite, 0f));
            grDot = Picture("Dot", greatCore, QuestAttuneArt.Dot, new Color(1f, 1f, 1f, 0f));
            great.gameObject.SetActive(false);
        }

        /// <summary>Done: with a calibration saved the lights gather into one crystal; without, they only go out.</summary>
        private void GreatBegins(float t)
        {
            greatBurst = false;
            greatHanded = false;
            crystalHidden = true;
            webAtDone = webShown;
            if (!doneSaved) ClearMarkers(false);
        }

        private void UpdateGreat()
        {
            float t = now - doneAt;
            bool on = phase == QuestAttunePhase.Done && doneSaved;
            greatA = Toward(greatA, on && t >= 0.36f ? 1f : 0f, 0.3f);
            if (on && t >= 0.5f && !greatBurst)
            {
                greatBurst = true;
                greatBurstAt = now;
                Flash(0.12f, 0.35f, Teal);        // (0.30 teal white was a flat grey wash over the whole screen)
            }
            float tb = now - greatBurstAt;
            if (greatA <= 0.001f && tb > 0.7f)
            {
                Show(great, false);
                return;
            }
            Show(great, true);
            Place(great, GreatU, GreatV);
            float unit = GreatUnit * H;
            float glow = 0.60f * H;
            Size(grGlow, glow, glow);
            Paint(grGlow, Teal, greatA * Breathe(0.5f, 0.7f, 2f));
            grHalo.Set(0.19f * H, 1.5f * Px * H);
            Paint(grHalo, Teal, 0.35f * greatA);
            float kb = Mathf.Clamp01(tb / 0.6f);
            grBurst.Set(Mathf.Lerp(0.15f, 0.40f, EaseOut(kb)) * H, Mathf.Lerp(4f, 1f, kb) * Px * H);
            Paint(grBurst, TealWhite, tb < 0.6f ? 0.8f * (1f - Smooth(kb)) : 0f);

            float core = greatHanded ? 0f : greatA;
            Scale(greatCore, Mathf.Lerp(0.8f, 1f, EaseOut(greatA)));
            Glyph(grLight, unit);
            Paint(grLight, Teal, 0.95f * core);
            Glyph(grLines, unit);
            Paint(grLines, TealWhite, core);
            Size(grHeart, 0.11f * H, 0.11f * H);
            Paint(grHeart, Color.white, 0.7f * core);
            Size(grStar, 0.066f * H, 0.066f * H);
            Paint(grStar, TealWhite, core);
            Size(grDot, 0.017f * H, 0.017f * H);
            Paint(grDot, Color.white, core);
        }

        // ------------------------------------------------------------------ the travelling crystal

        private void BuildTraveller()
        {
            traveller = Node("Traveller", root);
            tGlass = Picture("Glass", traveller, QuestAttuneArt.Body, With(Smoky, 0.85f));
            tLight = Picture("Light", traveller, QuestAttuneArt.Body, With(Teal, 0f));
            tLines = Picture("Lines", traveller, QuestAttuneArt.Lines, With(GlassLine, 0.9f));
            tStar = Picture("Star", traveller, QuestAttuneArt.Star, Teal);
            tDot = Picture("Dot", traveller, QuestAttuneArt.Dot, Color.white);
            traveller.gameObject.SetActive(false);
        }

        /// <summary>The start: the emblem's crystal glides to the screen's centre (where the round's first crystal will stand) and dissolves there.</summary>
        private void TravelToCentre(float t)
        {
            travelKind = TravelOut;
            travelAt = t;
            travelMotes = false;
        }

        /// <summary>The end: the great crystal shrinks and glides back into the emblem, which flashes as it arrives.</summary>
        private void TravelBack(float t)
        {
            if (greatA < 0.5f || menuIn <= 0.01f) return;
            travelKind = TravelHome;
            travelAt = t;
            greatHanded = true;
            menuCrystalAway = true;
        }

        private void UpdateTraveller()
        {
            if (travelKind == 0)
            {
                Show(traveller, false);
                return;
            }
            float t = now - travelAt;
            var home = new Vector2(EmblemX / Mathf.Max(W, 1f), EmblemY / Mathf.Max(H, 1f));
            float emblemUnit = EmblemUnit * H / 720f;
            float a = 1f;
            Vector2 at;
            float unit, lit;
            if (travelKind == TravelOut)
            {
                float k = Smooth(t / 0.6f);
                at = Vector2.Lerp(home, new Vector2(0.5f, 0.5f), k);
                unit = Mathf.Lerp(emblemUnit, CrystalUnit * H, k);
                lit = 0f;
                a = 1f - Mathf.Clamp01((t - 0.6f) / 0.25f);
                if (t >= 0.6f && !travelMotes)
                {
                    travelMotes = true;
                    if (ghostKind == 0) StartGhost(0.5f, 0.5f, GhostMotes, now);
                }
                if (t >= 0.85f || phase == QuestAttunePhase.Off) travelKind = 0;
            }
            else
            {
                float k = Smooth(t / 0.8f);
                at = Vector2.Lerp(new Vector2(GreatU, GreatV), home, k);
                unit = Mathf.Lerp(GreatUnit * H, emblemUnit, k);
                lit = 1f;
                if (t >= 0.8f)
                {
                    travelKind = 0;
                    menuCrystalAway = false;
                    MenuArrived(now);
                }
            }
            if (travelKind == 0)
            {
                Show(traveller, false);
                return;
            }
            Show(traveller, true);
            Place(traveller, at.x, at.y);
            Glyph(tGlass, unit);
            Shade(tGlass, Smoky, 0.85f * a * (1f - lit));
            Glyph(tLight, unit);
            Paint(tLight, Teal, 0.95f * a * lit);
            Glyph(tLines, unit);
            Paint(tLines, Color.Lerp(GlassLine, TealWhite, lit), a);
            float star = unit * Mathf.Lerp(0.47f, 0.55f, lit);
            Size(tStar, star, star);
            Paint(tStar, Color.Lerp(Teal, TealWhite, lit), a);
            Size(tDot, unit * 0.14f, unit * 0.14f);
            Paint(tDot, Color.white, a);
        }
    }
}
