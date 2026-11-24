using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The dragons' effects (QUEST-SPEC-ACTS-2-3.md 2.4, 3.4, 5.0-5.4, 6.6, 8.4). It plays on the dragon's events and
    /// clips and decides nothing: GAMEPLAY's QuestDragon moves the dragon and the fireball and raises the events.
    /// This file: the young dragon of the corridor and what both share; the boss's fight is QuestDragonFx.Boss.cs.
    ///   DragonStateChanged  Arriving: rubble and dust fall from the breach as it drops; at Land's touchdownAt dust
    ///                       on the heap and a thump; at Roar's roarFrom its screech and a small shake.
    ///                       WindUp: the throat and mouth glow up (open-ended: the wind-up's length is not in the
    ///                       event), the young dragon's belly dims (the heat drawn into its jaws), a rising hiss.
    ///                       Hit: the turned-back fire bursts on its chest (sparks, a flash, a hiss; no wound).
    ///                       Fleeing: a gust of dust at TakeOff's airborneAt, wingbeats, rubble and dust from the
    ///                       breach as it goes through; Hidden afterwards: a distant roar from far above.
    ///   AttackStarted       the launch: a flash at the mouth and the fireball's body shows (a churning ball of fire
    ///                       with a trail, flame licks and its own light, under the Fireball target's Body).
    ///   SpellSucceeded      on the fireball (the Shield): the disc of silver-white runes forms before the ward the
    ///                       moment the result arrives and holds at least 0.8 s (longer while a kept answer waits for
    ///                       the launch); a chime. If the fire is in flight it is struck back at once.
    ///   AttackEnded(true)   the fire is struck back: a silver-white streak from the disc, the ball turns silver.
    ///   WardHit             no disc: the fire bursts on the ward in a gold crackle out to the screen's edges (at most
    ///                       0.4 s, the middle third clear), a low thud, a shake no harder than the barrier's (0.45).
    ///   AttackEnded(false)  without a ward hit (the player left): the fire gutters out in smoke.
    /// A reflection and a ward hit share no colour, shape or sound. The body's emission follows the state (breathing
    /// in Idle, rising in the wind-up, flickering when hit). Only ShakePivot is shaken (CameraFeedback).
    /// No allocation while playing: every renderer and light is built by QuestFxBuilder; particles come from the
    /// arena's FxLibrary pools.
    /// </summary>
    public partial class QuestDragonFx : MonoBehaviour
    {
        private const int Young = 0, Boss = 1;

        [Header("Scene references")]
        public QuestLevel level;
        public Transform viewCamera;
        [Tooltip("The wand: its tip flashes the Shield's silver-white at each wind-up (the cue to draw).")]
        public WandRig rig;
        public WandTip tip;
        [Tooltip("The real models' body renderers, by wrapper (0 the young dragon's, 1 the boss's), for their emission. Empty for the grey box.")]
        public Renderer[] youngBody = new Renderer[0], bossBody = new Renderer[0];
        [Tooltip("The bodies' emission at rest (the materials' HDR white: the boss 3, the young one 3 x 1.6).")]
        public float youngEmission = 4.8f, bossEmission = 3f;

        [Header("The fireball (its body under the Fireball target's Body)")]
        public Renderer fireballCore;           // Quest/Fireball, a camera-facing quad
        public Renderer fireballHalo;           // a soft glow card around it
        public TrailRenderer fireballTrail;
        [Tooltip("The stage's one FX light: in the mouth during the wind-up, then in the fireball.")]
        public Light fireLight;
        [Tooltip("The glow in the throat and mouth during the wind-up (an additive card at the Mouth socket).")]
        public Renderer mouthGlow;

        [Header("The Shield")]
        public Renderer shieldDisc;             // the disc of runes
        public Renderer shieldRing;             // a thin second ring, turning the other way
        public LineRenderer strikeStreak;       // the silver-white streak the fire is struck back along

        [Header("The ward hit")]
        public Renderer wardCrackle;            // gold cracks covering the screen at the ward, the middle clear

        [Header("Eye glows: the grey-box dragon's (a dark silhouette with glowing eyes, 6.7) and the boss's burning eyes")]
        public Renderer[] placeholderEyes = new Renderer[0];

        [Header("Rubble from the breach")]
        public Transform[] rubble = new Transform[0];

        [Header("Tuning")]
        public Color fireColor = new Color(1f, 0.48f, 0.16f);                   // #FF7A2A, the brief's fire light
        public float fireLightIntensity = 3.2f, fireLightRange = 6.5f;
        public float mouthGlowSize = 1.5f;                                      // metres at the boss's scale
        [Tooltip("The disc: metres across at the ward (60 % of the screen's height there) and how long it holds.")]
        public float discSize = 1.0f, discHold = 0.8f;
        public float crackleSeconds = 0.4f;
        public float wardTrauma = 0.45f;                                        // the barrier's break, not more
        public Vector4 crackleColor = new Vector4(3.2f, 2.05f, 0.6f, 1f);      // gold, never a spell's colour (thin cracks, not lightning)
        [Tooltip("Fly's downstroke ends this far into the clip (s), where its wingbeat sounds: Dragon.clips.json's Fly downstrokeEndsAt, " +
                 "read in the editor when the component is made or changed (-1: the file has none yet, FlyDownstrokeFallback).")]
        public float flyDownstrokeAt = -1f;

        // ---- the run
        private QuestEvents events;
        private QuestStageEntry row;
        private QuestTarget fireballTarget;
        private Transform landAnchor, fleeAnchor;   // the young dragon's heap and the shaft's top (looked up once: Anchor allocates names)
        private Camera viewCam;
        private Tint shield = new Tint(0xEE, 0xF0, 0xF4, 3f);
        private MaterialPropertyBlock block;

        // ---- the models under the two wrappers (cached once)
        private QuestDragonModel[][] models;
        private QuestDragonModel active;
        private int activeKind = -1;
        private float bodyLevel = -1f, appliedLevel = -1f;

        // ---- the dragon's state and clip
        private QuestDragonState state = QuestDragonState.Hidden;
        private float windUpAt = -1f, hitAt = -10f;
        private bool fleeing, wentThroughBreach;
        private int clipHash, lastHoverCycle = -1;
        private bool touchdownDone, roarDone, pushOffDone;
        private static readonly int LandHash = Animator.StringToHash("Land"), RoarHash = Animator.StringToHash("Roar");
        private static readonly int TakeOffHash = Animator.StringToHash("TakeOff"), HoverHash = Animator.StringToHash("Hover");
        private static readonly int FlyHash = Animator.StringToHash("Fly");
        /// <summary>Hover's downstroke ends here (s; Dragon.clips.json), and Fly's when the file does not say yet (the clip design's 0.4 of its 1.0 s).</summary>
        private const float HoverDownstroke = 0.47f, FlyDownstrokeFallback = 0.4f;

#if UNITY_EDITOR
        // Fly's downstroke time from Dragon.clips.json (ART writes it with the FBX), kept in the scene: read when the
        // scene builder adds this component (Reset) and whenever it is loaded or changed in the editor (OnValidate).
        private void Reset() => ReadClipKeys();
        private void OnValidate() => ReadClipKeys();

        private void ReadClipKeys()
        {
            const string path = "Assets/Quest/Art/Dragon/Dragon.clips.json";
            float value = -1f;
            if (System.IO.File.Exists(path))
            {
                System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(System.IO.File.ReadAllText(path),
                    "\"name\"\\s*:\\s*\"Fly\"[^{}]*\"keyTimes\"\\s*:\\s*\\{[^{}]*\"downstroke\\w*\"\\s*:\\s*(?<v>[-0-9.eE]+)");
                if (m.Success) float.TryParse(m.Groups["v"].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
            }
            if (!Mathf.Approximately(value, flyDownstrokeAt)) flyDownstrokeAt = value;
        }
#endif

        // ---- the fireball
        private enum Ball { None, Flying, Turned }
        private Ball ball = Ball.None;
        private float ballAt, turn, sputter, puffCarry, smokeCarry;
        private Vector3 ballPos, ballLast, ballVelocity;
        private bool wardHitThisAttack, pendingStrike;
        private Gradient fireTrail, silverTrail;

        // ---- the Shield and the ward
        private float discAt = -10f, discUntil = -10f, streakAt = -10f, crackleAt = -10f;
        private Vector3 discPos;

        // ---- rubble
        private Vector3[] rubblePos, rubbleVel, rubbleSpin;
        private float[] rubbleDelay;
        private bool[] rubbleFalling;
        private float rubbleClock;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int TurnId = Shader.PropertyToID("_Turn");
        private static readonly int HeatId = Shader.PropertyToID("_Heat");
        private static readonly int WipeId = Shader.PropertyToID("_Wipe");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            fireTrail = new Gradient();
            fireTrail.SetKeys(
                new[] { new GradientColorKey(fireColor, 0f), new GradientColorKey(new Color(0.8f, 0.25f, 0.06f), 0.4f), new GradientColorKey(new Color(0.45f, 0.1f, 0.03f), 1f) },
                new[] { new GradientAlphaKey(0.45f, 0f), new GradientAlphaKey(0.3f, 0.45f), new GradientAlphaKey(0f, 1f) });
            silverTrail = new Gradient();
            silverTrail.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.85f, 0.9f, 1f), 0.4f), new GradientColorKey(new Color(0.6f, 0.65f, 0.75f), 1f) },
                new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0.45f, 0.4f), new GradientAlphaKey(0f, 1f) });

            int n = rubble.Length;
            rubblePos = new Vector3[n];
            rubbleVel = new Vector3[n];
            rubbleSpin = new Vector3[n];
            rubbleDelay = new float[n];
            rubbleFalling = new bool[n];
            foreach (Transform stone in rubble) stone.gameObject.SetActive(false);
            Hide();
        }

        private void Start()
        {
            events = QuestEvents.Instance;
            if (events == null) return;
            QuestSpellTable spells = events.spells;
            row = spells != null ? spells.Stage(QuestStage.CorridorDragon) : null;
            QuestSpellEntry entry = spells != null ? spells.For(QuestSpell.Shield) : null;
            if (entry != null) shield = entry.tint;
            fireballTarget = level.TargetFor(QuestStage.CorridorDragon, 0);
            landAnchor = level.Anchor(QuestNames.SmallDragonLand);
            fleeAnchor = level.Anchor(QuestNames.SmallDragonFlee);
            viewCam = viewCamera != null ? viewCamera.GetComponent<Camera>() : null;
            // The level's stand-in core (a small glowing sphere) gives way to the real body under Body.
            if (fireballTarget != null && fireballCore != null)
                foreach (Renderer visual in fireballTarget.visuals)
                    if (visual != null && !visual.transform.IsChildOf(fireballCore.transform.parent)) visual.enabled = false;

            models = new QuestDragonModel[2][];
            models[Young] = QuestDragonModel.ModelsUnder(level.smallDragon).ToArray();
            models[Boss] = QuestDragonModel.ModelsUnder(level.dragon).ToArray();

            BossStart();
            FightStart();       // QuestDragonFx.Fight.cs (phase 3)

            events.DragonStateChanged += OnDragonState;
            events.AttackStarted += OnAttackStarted;
            events.AttackEnded += OnAttackEnded;
            events.WardHit += OnWardHit;
            events.SpellSucceeded += OnSpellSucceeded;
            events.SpellFizzled += OnSpellFizzled;
        }

        private void OnDestroy()
        {
            if (events == null) return;
            FightDestroy();
            events.DragonStateChanged -= OnDragonState;
            events.AttackStarted -= OnAttackStarted;
            events.AttackEnded -= OnAttackEnded;
            events.WardHit -= OnWardHit;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.SpellFizzled -= OnSpellFizzled;
        }

        private void Hide()
        {
            if (fireballCore != null) fireballCore.enabled = false;
            if (fireballHalo != null) fireballHalo.enabled = false;
            if (fireballTrail != null) { fireballTrail.emitting = false; fireballTrail.Clear(); }
            if (fireLight != null) fireLight.enabled = false;
            if (mouthGlow != null) mouthGlow.enabled = false;
            if (shieldDisc != null) shieldDisc.enabled = false;
            if (shieldRing != null) shieldRing.enabled = false;
            if (strikeStreak != null) strikeStreak.enabled = false;
            if (wardCrackle != null) wardCrackle.enabled = false;
            foreach (Renderer eye in placeholderEyes) if (eye != null) eye.enabled = false;
            BossHide();
        }

        // ---------------------------------------------------------------- which dragon

        /// <summary>
        /// The model QuestDragon switched on (cheap: at most four checks): in Act III's stages the boss's first, else the
        /// young dragon's first, so a wrapper left on by a jump (-quest-start-act) never steals the effects.
        /// </summary>
        private void FindActive()
        {
            active = null;
            activeKind = -1;
            if (models == null) return;
            bool bossFirst = events != null && ((events.Stage >= QuestStage.DragonFire && events.Stage <= QuestStage.FinalCrystal) || events.Stage == QuestStage.DragonRage);
            for (int n = 0; n < 2 && active == null; n++)
            {
                int kind = bossFirst ? 1 - n : n;
                foreach (QuestDragonModel model in models[kind])
                    if (model != null && model.gameObject.activeInHierarchy) { active = model; activeKind = kind; break; }
            }
        }

        private float Scale => active != null ? active.transform.lossyScale.y : 1f;
        private QuestDragonTimes Times => activeKind == Boss && BossTimes != null ? BossTimes : row != null && row.dragon != null ? row.dragon : null;

        private Vector3 Mouth()
        {
            if (active != null && active.mouth != null) return active.mouth.position;
            Transform wrapper = activeKind == Boss ? level.dragon : level.smallDragon;
            return wrapper != null ? wrapper.position + Vector3.up * 1.5f : Vector3.zero;
        }

        private Vector3 Chest()
        {
            if (active != null && active.chest != null) return active.chest.position;
            Transform wrapper = activeKind == Boss ? level.dragon : level.smallDragon;
            return wrapper != null ? wrapper.position + Vector3.up : Vector3.zero;
        }

        private Vector3 Feet()
        {
            Transform wrapper = activeKind == Boss ? level.dragon : level.smallDragon;
            return wrapper != null ? wrapper.position : Vector3.zero;
        }

        // ---------------------------------------------------------------- events

        private void OnDragonState(QuestDragonState next)
        {
            FindActive();
            QuestDragonState previous = state;
            state = next;
            FxLibrary fx = FxLibrary.Instance;
            switch (next)
            {
                case QuestDragonState.Arriving:
                    touchdownDone = roarDone = pushOffDone = false;
                    fleeing = wentThroughBreach = false;
                    if (activeKind == Young) BreachFalls(1f);
                    break;

                case QuestDragonState.WindUp:
                    if (activeKind == Boss && AttackNow == QuestAttackKind.Dive) break;     // a dive's bank: QuestDragonFx.Boss.cs
                    windUpAt = Time.unscaledTime;
                    QuestAudio.Play(QuestSfx.FireballCharge, Mouth(), 0.85f, activeKind == Boss ? 0.7f : 1f);
                    // The wand answers the cue: its tip flashes the Shield's colour.
                    if (tip != null) tip.Tint(shield.Hdr, 0.9f);
                    if (fx != null && rig != null && rig.Tracked) fx.Star(rig.TipPosition, shield.Scaled(0.8f), 0.02f, 0.16f, 0.3f, 90f, true);
                    break;

                case QuestDragonState.Hit:
                    hitAt = Time.unscaledTime;
                    // The turned-back fireball bursts on the chest (the boss's other hits are Build 2's).
                    if (ball == Ball.Turned || activeKind == Young) ChestBurst();
                    break;

                case QuestDragonState.Fleeing:
                case QuestDragonState.TakingOff:
                    if (activeKind == Young) fleeing = true;      // the young dragon's flight up the shaft (the boss's take-off: Boss.cs)
                    break;

                case QuestDragonState.Hidden:
                    if (previous == QuestDragonState.Fleeing || fleeing)
                    {
                        Vector3 above = fleeAnchor != null ? fleeAnchor.position : Feet();
                        QuestAudio.Play(QuestSfx.DistantRoar, above, 0.55f, 1f, 0.9f);
                        if (fx != null) fx.Dust(BreachCentre(), 1.4f, Vector3.down, 30f, 6, 0.5f, 1.1f, 2.4f);
                    }
                    fleeing = false;
                    break;
            }
            if (next != QuestDragonState.WindUp) windUpAt = -1f;
            if (activeKind == Boss) BossState(next, previous);
        }

        private void OnAttackStarted(QuestAttackKind kind, float secondsToLand)
        {
            if (kind != QuestAttackKind.Fireball)
            {
                FindActive();
                BossAttackStarted(kind, secondsToLand);
                return;
            }
            FindActive();
            FxLibrary fx = FxLibrary.Instance;
            Vector3 mouth = Mouth();
            ball = Ball.Flying;
            ballAt = Time.unscaledTime;
            turn = sputter = 0f;
            wardHitThisAttack = false;
            ballPos = ballLast = fireballTarget != null ? fireballTarget.transform.position : mouth;
            ballVelocity = Vector3.zero;
            if (fireballCore != null) fireballCore.enabled = true;
            if (fireballHalo != null) fireballHalo.enabled = true;
            if (fireballTrail != null)
            {
                fireballTrail.colorGradient = fireTrail;
                fireballTrail.Clear();
                fireballTrail.emitting = true;
            }
            if (mouthGlow != null) mouthGlow.enabled = false;
            if (fx != null)
            {
                Vector4 hot = new Vector4(fireColor.r, fireColor.g, fireColor.b, 1f) * 6f;
                fx.Glow(mouth, hot, 0.25f * Scale + 0.2f, 1.4f * Scale + 0.6f, 0.25f);
                fx.Star(mouth, hot, 0.2f, 1.2f, 0.2f, 90f);
                Vector3 toward = viewCamera != null ? (viewCamera.position - mouth).normalized : Vector3.back;
                fx.Fire(mouth, 0.12f, 5, fireColor, 1.2f, 0.45f, 0.3f);
                fx.Sparks(mouth, toward, 45f, 12, fireColor, 1.5f, 4f, 0.03f, 0.5f);
            }
            QuestAudio.Play(QuestSfx.FireballLaunch, mouth, 0.95f);
            // A kept answer is already waiting: the disc holds until the fire is turned back.
            if (pendingStrike) discUntil = Mathf.Max(discUntil, Time.unscaledTime + 1.5f);
        }

        private void OnSpellSucceeded(QuestCast cast)
        {
            if (BossSpellSucceeded(cast)) return;
            bool onFireball = cast.target != null && cast.target == fireballTarget;
            bool isShield = cast.spell != null && cast.spell.spell == QuestSpell.Shield;
            if (!onFireball && !(isShield && events.Stage == QuestStage.CorridorDragon)) return;
            FormDisc();
            if (ball == Ball.Flying) StrikeBack();
            else pendingStrike = true;
        }

        private void OnAttackEnded(QuestAttackKind kind, bool answered)
        {
            if (kind != QuestAttackKind.Fireball)
            {
                BossAttackEnded(kind, answered);
                return;
            }
            if (answered)
            {
                if (ball == Ball.Flying) StrikeBack();
                pendingStrike = false;
                return;
            }
            // Unanswered without a ward hit: the player left and the fire gutters out before the ward.
            if (!wardHitThisAttack && ball != Ball.None)
            {
                FxLibrary fx = FxLibrary.Instance;
                if (fx != null)
                {
                    fx.Smoke(ballPos, 0.2f, 4, 0.6f, 1.6f, 0.4f);
                    fx.Embers(ballPos, 0.25f, 10, fireColor, 0.6f, 0.03f, 1.2f);
                }
                QuestAudio.Play(QuestSfx.Hiss, ballPos, 0.4f, 0.8f);
            }
            EndBall();
        }

        private void OnWardHit(string by, int count, bool shown)
        {
            bool byBreath = by == QuestAttackKind.Breath.ToString();
            bool bySlash = by == QuestAttackKind.Swipe.ToString(), byRake = by == QuestAttackKind.Dive.ToString();     // phase 3
            if (by != QuestAttackKind.Fireball.ToString() && ball == Ball.None && !byBreath && !bySlash && !byRake) return;
            bool byFireball = !byBreath && !bySlash && !byRake && ball != Ball.None;
            if (byBreath) BreathWardHit();
            else
            {
                wardHitThisAttack = true;
                EndBall();
            }
            if (viewCamera == null) return;
            FxLibrary fx = FxLibrary.Instance;
            float metres = row != null ? row.wardMetres : 1.5f;
            Vector3 ward = viewCamera.position + viewCamera.forward * metres;
            // It hit the player (polish, 22 Nov): the fireball bursts on the ward, an orange flash that splashes
            // outward in a ring, and the view darkens at its edges for a moment (the fizzle's look): an impact, not a
            // spell. The burst is gone in 0.2 s; what stays is outside the middle third.
            if (fx != null)
            {
                Vector4 hot = new Vector4(fireColor.r, fireColor.g * 0.8f, fireColor.b * 0.6f, 1f) * 4f;
                if (byFireball || bySlash)
                {
                    fx.Glow(ward, hot, 0.15f, 1.1f, 0.2f);
                    fx.Fire(ward, 0.12f, 6, fireColor, 2.6f, Cap(ward, 0.42f), 0.22f);
                }
                if (byRake) RakeStreaks(ward);
                fx.AirRing(ward, hot * 0.45f, 0.5f, 1.6f, 0.3f);     // from the middle third's edge outward
            }
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.Fail, 0.02f, 0.18f, 0.5f);
            crackleAt = Time.unscaledTime;
            if (wardCrackle != null) wardCrackle.enabled = true;
            PlaceCrackle();
            if (fx != null)
            {
                // The fire splashes outward over the ward: a ring of flame round the clear middle, nothing in it.
                Vector3 right = viewCamera.right, up = viewCamera.up;
                for (int i = 0; i < 10; i++)
                {
                    float a = i * Mathf.PI * 0.2f + Random.value * 0.3f;
                    Vector3 outward = right * Mathf.Cos(a) + up * Mathf.Sin(a) * 0.6f;
                    Vector3 at = ward + outward * 0.62f;
                    fx.Emit(fx.fire, 1, at, 0.05f, outward, 25f, 2.2f, 3.4f, fireColor, Cap(at, 0.42f), 0.32f);
                    fx.Emit(fx.sparks, 3, at, 0.05f, outward, 30f, 3f, 6f, new Color(1f, 0.8f, 0.4f), 0.03f, 0.45f);
                }
                fx.AirRing(ward, crackleColor * 0.3f, 0.45f, 1.6f, 0.28f);
            }
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(wardTrauma);
            QuestAudio.Play(QuestSfx.WardThud, ward, 1f);
            QuestAudio.Play(QuestSfx.FireballBurst, ward, 0.5f, 0.85f);
        }

        // ---------------------------------------------------------------- the beats

        private void FormDisc() => FormDisc(row, false);

        /// <summary>The Shield's disc at a stage's ward; 'weak': the brief, useless shield of the dive (it breaks at once).</summary>
        private void FormDisc(QuestStageEntry at, bool weak)
        {
            if (at == null) return;
            discPos = level.WardPoint(at.station, at.wardMetres);
            discAt = Time.unscaledTime;
            discWeak = weak;
            discUntil = discAt + (weak ? weakDiscHold : discHold);
            if (weak)
            {
                if (shieldDisc != null) shieldDisc.enabled = true;
                if (shieldRing != null) shieldRing.enabled = true;
                return;
            }
            if (shieldDisc != null) shieldDisc.enabled = true;
            if (shieldRing != null) shieldRing.enabled = true;
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                fx.Glow(discPos, shield.Scaled(0.1f), 0.4f, 1.1f, 0.25f);
            }
            QuestAudio.Play(QuestSfx.ShieldChime, discPos, 0.9f);
        }

        private void StrikeBack()
        {
            if (ball != Ball.Flying) return;
            ball = Ball.Turned;
            ballAt = Time.unscaledTime;
            pendingStrike = false;
            streakAt = Time.unscaledTime;
            // The disc has done its work: it holds its 0.8 s (2.4), then goes within about 0.4 s of the strike, so the
            // fire striking the dragon (GetHit) is seen outside it, not behind it (polish, 22 Nov).
            discUntil = Mathf.Max(discAt + discHold, Time.unscaledTime + 0.15f);
            if (strikeStreak != null) strikeStreak.enabled = true;
            if (fireballTrail != null) fireballTrail.colorGradient = silverTrail;
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                fx.Star(ballPos, shield.Scaled(0.6f), 0.2f, 1.1f, 0.2f, 120f);
                fx.Sparks(ballPos, (Chest() - ballPos).normalized, 35f, 18, shield.color, 3f, 7f, 0.03f, 0.5f);
                fx.Streak(discPos, shield.Scaled(1.2f), 0.4f, 2.4f, 0.25f);
            }
            QuestAudio.Play(QuestSfx.StrikeBack, ballPos, 0.9f);
        }

        // The turned-back fire bursts on the dragon's chest (GetHit): sparks, a flash, a hiss; no wound.
        private void ChestBurst()
        {
            FxLibrary fx = FxLibrary.Instance;
            Vector3 chest = Chest();
            float s = Mathf.Max(0.35f, Scale);
            if (fx != null)
            {
                Vector3 toward = viewCamera != null ? (viewCamera.position - chest).normalized : Vector3.back;
                Vector4 hot = new Vector4(fireColor.r, fireColor.g, fireColor.b, 1f) * 5f;
                fx.Glow(chest, hot, 0.4f * s + 0.3f, 2.2f * s + 0.8f, 0.3f);
                fx.Star(chest, shield.Scaled(1.2f), 0.3f, 1.8f * s + 0.6f, 0.25f, 60f);
                fx.Fire(chest, 0.25f * s + 0.1f, 8, fireColor, 1.6f, 0.6f * s + 0.25f, 0.35f);
                fx.Sparks(chest, toward, 70f, 26, fireColor, 2f, 6f, 0.035f, 0.7f);
                fx.Sparks(chest, toward, 60f, 10, shield.color, 2f, 5f, 0.03f, 0.5f);
                fx.Smoke(chest, 0.2f, 3, 0.7f * s + 0.3f, 1.8f, 0.5f);
                fx.lights.Flash(chest + toward * 0.4f, fireColor, 6f, 6f, 0.35f);
            }
            QuestAudio.Play(QuestSfx.FireballBurst, chest, 0.9f);
            QuestAudio.Play(QuestSfx.Hiss, chest, 0.6f, 1f, 0.1f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.12f);
            EndBall();
        }

        private void EndBall()
        {
            ball = Ball.None;
            if (fireballCore != null) fireballCore.enabled = false;
            if (fireballHalo != null) fireballHalo.enabled = false;
            if (fireballTrail != null) fireballTrail.emitting = false;
        }

        /// <summary>The middle of the breach: above the young dragon's heap, at the vault's springing line plus most of its rise.</summary>
        private Vector3 BreachCentre()
        {
            Vector3 at = landAnchor != null ? landAnchor.position : new Vector3(0f, 1f, 35.5f);
            return new Vector3(at.x, 4.2f, at.z);
        }

        // Stones and dust fall from the breach: as the dragon drops through it, and (less) as it flees.
        private void BreachFalls(float amount)
        {
            FxLibrary fx = FxLibrary.Instance;
            Vector3 centre = BreachCentre();
            rubbleClock = 0f;
            int count = Mathf.RoundToInt(rubble.Length * amount);
            for (int i = 0; i < rubble.Length; i++)
            {
                if (i >= count) { rubbleFalling[i] = false; continue; }
                rubbleFalling[i] = true;
                rubbleDelay[i] = Random.Range(0f, 0.7f);
                rubblePos[i] = centre + new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(0f, 0.9f), Random.Range(-0.9f, 0.9f));
                rubbleVel[i] = new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(-0.5f, 0f), Random.Range(-0.5f, 0.2f));
                rubbleSpin[i] = Random.onUnitSphere * Random.Range(90f, 360f);
                rubble[i].position = rubblePos[i];
                rubble[i].rotation = Random.rotation;
                rubble[i].gameObject.SetActive(false);
            }
            if (fx != null)
            {
                fx.Dust(centre, 1.6f, Vector3.down, 25f, Mathf.RoundToInt(10 * amount), 1.2f, 1.3f, 2.2f);
                fx.Debris(centre, Vector3.down, 40f, Mathf.RoundToInt(24 * amount), new Color(0.42f, 0.38f, 0.34f), 0.5f, 2.5f, 0.06f, 1.8f);
            }
            QuestAudio.Play(QuestSfx.RubbleFall, centre, 0.9f * amount + 0.1f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.15f * amount);
        }

        // ---------------------------------------------------------------- every frame

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime, now = Time.unscaledTime;
            if (activeKind < 0 && state != QuestDragonState.Hidden) FindActive();
            Body(now);
            Eyes(now);
            Clips();
            WindUp(now);
            Fireball(dt, now);
            Disc(now);
            Crackle(now);
            Rubble(dt);
            BossUpdate(dt, now);
            if (fleeing && !wentThroughBreach && activeKind == Young && Feet().y > BreachCentre().y - 0.6f)
            {
                wentThroughBreach = true;
                BreachFalls(0.5f);
            }
        }

        // The body's emission by state (the brief: breathing at rest, rising in the inhale, flickering when hit).
        private void Body(float now)
        {
            if (active == null || active.placeholder) return;
            Renderer[] body = activeKind == Young ? youngBody : bossBody;
            if (body.Length == 0) return;
            float rest = activeKind == Young ? youngEmission : bossEmission;
            float level01;
            if (activeKind == Boss && BossBodyLevel(now, out float boss)) level01 = boss;
            // The young dragon's belly dims as the fire gathers in its jaws (polish, 22 Nov: the ball read late, orange on
            // an orange belly): the heat is drawn up into the throat, whose glow carries the wind-up.
            else if (windUpAt >= 0f) level01 = 1f - 0.5f * (1f - Mathf.Exp(-(now - windUpAt) / 0.35f));
            else if (now - hitAt < 0.9f) level01 = 0.35f + 0.35f * Mathf.PerlinNoise(now * 23f, 0.5f);
            else level01 = 0.92f + 0.17f * Mathf.Sin(now * 1.3f);                                    // 2.5-3.5 at the boss's 3
            float target = rest * level01;
            bodyLevel = bodyLevel < 0f ? target : Mathf.MoveTowards(bodyLevel, target, rest * 4f * Time.unscaledDeltaTime);
            if (Mathf.Abs(bodyLevel - appliedLevel) < 0.01f) return;
            appliedLevel = bodyLevel;
            foreach (Renderer r in body)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(EmissionId, new Color(bodyLevel, bodyLevel, bodyLevel, 1f));
                r.SetPropertyBlock(block);
            }
        }

        // The grey box has no emission map: two ember-yellow eyes on its sockets keep it a creature, not a lump.
        private void Eyes(float now)
        {
            if (active != null && !active.placeholder && activeKind == Boss) { BossEyes(now); return; }
            bool show = active != null && active.placeholder && viewCamera != null;
            for (int i = 0; i < placeholderEyes.Length; i++)
            {
                Renderer eye = placeholderEyes[i];
                if (eye == null) continue;
                Transform socket = !show ? null : i == 0 ? (active.eyeL != null ? active.eyeL : active.head) : (active.eyeR != null ? active.eyeR : active.head);
                if (socket == null) { if (eye.enabled) eye.enabled = false; continue; }
                eye.enabled = true;
                Transform t = eye.transform;
                t.position = socket.position + (viewCamera.position - socket.position).normalized * 0.05f;
                t.rotation = Quaternion.LookRotation(t.position - viewCamera.position);
                float size = 0.3f * Scale * (windUpAt >= 0f ? 1.4f : 1f);
                t.localScale = new Vector3(size, size, 1f);
                block.Clear();
                block.SetColor(ColorId, new Color(1f, 0.78f, 0.31f) * (3.5f + 0.5f * Mathf.Sin(now * 2.1f + i)));
                eye.SetPropertyBlock(block);
            }
        }

        // Effects tied to the clips' key times (measured on the clip, so the Animator's speed is in them).
        private void Clips()
        {
            if (active == null || active.animator == null || !active.animator.isActiveAndEnabled) return;
            Animator animator = active.animator;
            AnimatorStateInfo info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            int hash = info.shortNameHash;
            if (hash != clipHash)
            {
                clipHash = hash;
                lastHoverCycle = -1;
                if (hash == LandHash) touchdownDone = false;
                if (hash == RoarHash) roarDone = false;
                if (hash == TakeOffHash) pushOffDone = false;
            }
            QuestDragonTimes times = Times;
            FxLibrary fx = FxLibrary.Instance;
            float s = Mathf.Max(0.35f, Scale);
            if (hash == LandHash && !touchdownDone && info.normalizedTime * ClipSeconds("Land") >= (times != null ? times.landTouchdownAt : 1f))
            {
                touchdownDone = true;
                Vector3 feet = Feet();
                if (fx != null && activeKind == Young)      // the boss's dust is the yard's (BossTouchdown)
                {
                    fx.Dust(feet + Vector3.up * 0.1f, 0.7f * s + 0.4f, Vector3.up, 80f, 12, 1.6f, 1.6f * s + 0.5f, 1.6f);
                    fx.Debris(feet + Vector3.up * 0.2f, Vector3.up, 70f, 14, new Color(0.4f, 0.36f, 0.32f), 1f, 3f, 0.05f, 1.2f);
                }
                bool hop = activeKind == Boss && BossHops;      // a flap-hop between stand marks: a light step, not a landing
                QuestAudio.Play(QuestSfx.DragonThump, feet, hop ? 0.5f : 0.9f, activeKind == Young ? 1f : 0.7f);
                if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(activeKind == Young ? 0.2f : hop ? 0.08f : 0.4f);
                if (activeKind == Boss) BossTouchdown(feet, hop);
            }
            if (hash == RoarHash && !roarDone && info.normalizedTime * ClipSeconds("Roar") >= (times != null ? times.roarFrom : 0.6f))
            {
                roarDone = true;
                Vector3 head = active.head != null ? active.head.position : Mouth();
                if (activeKind == Boss) BossRoars(head);
                else
                {
                    QuestAudio.Play(QuestSfx.Screech, head, 1f);
                    if (CameraFeedback.Instance != null) CameraFeedback.Instance.Rumble(0.12f, 1.2f);
                    if (fx != null) fx.Dust(BreachCentre(), 1.4f, Vector3.down, 30f, 4, 0.5f, 0.9f, 2f);
                }
            }
            if (hash == TakeOffHash && !pushOffDone && info.normalizedTime * ClipSeconds("TakeOff") >= (times != null ? times.takeOffAirborneAt : 0.85f))
            {
                pushOffDone = true;
                Vector3 feet = Feet();
                if (activeKind == Boss) BossPushOff(feet, BossHops);
                else
                {
                    if (fx != null) fx.Dust(feet + Vector3.up * 0.1f, 0.9f * s + 0.4f, Vector3.up, 88f, 16, 2.4f, 1.4f * s + 0.5f, 1.4f);
                    QuestAudio.Play(QuestSfx.Wingbeat, feet, 1f, 0.85f);
                    if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.1f);
                }
            }
            // The wingbeat at each downstroke's end: on Hover, and on Fly (the forward flight, polish 23 Nov) when the model has it.
            if (hash == HoverHash || hash == FlyHash)
            {
                bool fly = hash == FlyHash;
                float key = fly ? (flyDownstrokeAt >= 0f ? flyDownstrokeAt : FlyDownstrokeFallback) : HoverDownstroke;
                int cycle = Mathf.FloorToInt(info.normalizedTime);
                float inCycle = (info.normalizedTime - cycle) * ClipSeconds(fly ? "Fly" : "Hover");
                if (cycle != lastHoverCycle && inCycle >= key)
                {
                    lastHoverCycle = cycle;
                    if (activeKind == Boss) BossWingbeat();
                    else QuestAudio.Play(QuestSfx.Wingbeat, Feet(), 0.8f);
                }
            }
            if (activeKind == Boss) BossClips(info, hash);
        }

        /// <summary>A particle's size, at most 0.15 of the screen's height at its distance from the camera (8.5).</summary>
        private float Cap(Vector3 at, float size)
        {
            if (viewCamera == null) return size;
            float fov = viewCam != null ? viewCam.fieldOfView : 58f;
            float screen = 2f * Vector3.Distance(viewCamera.position, at) * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            return Mathf.Min(size, 0.15f * screen);
        }

        /// <summary>A contract clip's length (QuestStageRows.ClipLengths; Dragon.clips.json agrees within a frame, QuestDragonCheck).</summary>
        private static float ClipSeconds(string name)
        {
            int i = System.Array.IndexOf(QuestStageRows.ClipNames, name);
            return i >= 0 ? QuestStageRows.ClipLengths[i] : 1f;
        }

        // The throat and mouth glow up while it winds up; the light sits in the mouth.
        private void WindUp(float now)
        {
            // The boss's slash (phase 3): its wing glows, not its jaws (QuestDragonFx.Fight.cs, SwipeCue).
            if (windUpAt >= 0f && activeKind == Boss && AttackNow == QuestAttackKind.Swipe)
            {
                if (mouthGlow != null && mouthGlow.enabled) mouthGlow.enabled = false;
                return;
            }
            if (windUpAt < 0f || ball != Ball.None)
            {
                if (mouthGlow != null && mouthGlow.enabled) mouthGlow.enabled = false;
                if (ball == Ball.None && fireLight != null && fireLight.enabled) fireLight.enabled = false;
                return;
            }
            float age = now - windUpAt, k = 1f - Mathf.Exp(-age / 0.5f);
            Vector3 mouth = Mouth();
            float s = Scale;
            if (mouthGlow != null && viewCamera != null)
            {
                mouthGlow.enabled = true;
                Transform t = mouthGlow.transform;
                // Pulled toward the camera, out of the jaws, so the teeth do not hide its middle.
                t.position = mouth + (viewCamera.position - mouth).normalized * Mathf.Max(0.12f, 0.4f * s);
                t.rotation = Quaternion.LookRotation(t.position - viewCamera.position);
                // The boss's glow stays in its jaws (its throat's fissures carry the rest); the young one's fills its mouth.
                bool big = activeKind == Boss;
                float size = mouthGlowSize * (big ? 0.42f : s) * (0.4f + 0.8f * k) * (0.92f + 0.08f * Mathf.Sin(now * 31f));
                t.localScale = new Vector3(size, size, 1f);
                block.Clear();
                // The young one's glow is the fireball's yellow-white heart gathering (it stands out from its belly).
                Color glowColor = big ? new Color(fireColor.r, fireColor.g * 0.85f, fireColor.b, 1f) : new Color(1f, 0.74f, 0.4f, 1f);
                block.SetColor(ColorId, glowColor * (big ? 1.2f + 2.3f * k : 2.5f + 5f * k));
                mouthGlow.SetPropertyBlock(block);
            }
            if (fireLight != null)
            {
                fireLight.enabled = true;
                fireLight.color = fireColor;
                fireLight.transform.position = mouth;
                fireLight.range = fireLightRange * 0.6f;
                fireLight.intensity = fireLightIntensity * 0.8f * k * (0.85f + 0.15f * Mathf.PerlinNoise(now * 9f, 1.7f));
            }
            FxLibrary fx = FxLibrary.Instance;
            puffCarry += Time.unscaledDeltaTime * (6f + 18f * k);
            if (fx != null && puffCarry >= 1f)
            {
                puffCarry = 0f;
                fx.Embers(mouth, 0.06f, 1, fireColor, 0.5f, 0.025f, 0.6f);
            }
        }

        private void Fireball(float dt, float now)
        {
            if (ball == Ball.None)
            {
                QuestAudio.Hold(QuestLoop.FireballRoar, 0f);
                return;
            }
            // GAMEPLAY moves the target's root (and switches it off when the fire ends): the body is under it.
            if (fireballTarget != null && fireballTarget.gameObject.activeInHierarchy) ballPos = fireballTarget.transform.position;
            ballVelocity = dt > 0f ? (ballPos - ballLast) / dt : Vector3.zero;
            ballLast = ballPos;
            float speed = ballVelocity.magnitude;

            // Held short of the ward while a gesture is under way: it sputters.
            bool held = ball == Ball.Flying && now - ballAt > 0.3f && speed < 0.25f;
            sputter = Mathf.MoveTowards(sputter, held ? 1f : 0f, dt * 4f);
            if (ball == Ball.Turned) turn = Mathf.MoveTowards(turn, 1f, dt / 0.12f);
            float heat = 1f - sputter * (0.35f + 0.25f * Mathf.PerlinNoise(now * 17f, 3.1f));
            if (fireballCore != null)
            {
                fireballCore.GetPropertyBlock(block);
                block.SetFloat(TurnId, turn);
                block.SetFloat(HeatId, heat);
                fireballCore.SetPropertyBlock(block);
            }
            if (fireballHalo != null)
            {
                if (viewCamera != null) fireballHalo.transform.rotation = Quaternion.LookRotation(fireballHalo.transform.position - viewCamera.position);
                block.Clear();
                Color glow = Color.Lerp(fireColor, new Color(0.85f, 0.9f, 1f), turn) * (0.5f * heat);
                block.SetColor(ColorId, glow);
                fireballHalo.SetPropertyBlock(block);
            }
            if (fireLight != null)
            {
                fireLight.enabled = true;
                fireLight.transform.position = ballPos;
                fireLight.range = fireLightRange;
                fireLight.color = Color.Lerp(fireColor, new Color(0.85f, 0.9f, 1f), turn);
                fireLight.intensity = fireLightIntensity * heat * (0.85f + 0.15f * Mathf.PerlinNoise(now * 11f, 0.3f));
            }

            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                Vector3 back = speed > 0.05f ? -ballVelocity / speed : Vector3.up;
                puffCarry += dt * 22f;
                while (puffCarry >= 1f)
                {
                    puffCarry -= 1f;
                    Color c = Color.Lerp(fireColor, new Color(0.8f, 0.85f, 1f), turn);
                    fx.Emit(fx.fire, 1, ballPos + back * 0.12f, 0.12f, back + Vector3.up * 0.4f, 50f, 0.3f, 0.9f, c, Cap(ballPos, 0.42f), 0.32f);
                }
                smokeCarry += dt * (3f + sputter * 10f);
                if (smokeCarry >= 1f)
                {
                    smokeCarry = 0f;
                    if (turn < 0.5f) fx.Smoke(ballPos + back * 0.2f, 0.1f, 1, Cap(ballPos, 0.45f), 1.3f, 0.35f);
                    if (sputter > 0.3f) fx.Sparks(ballPos, Random.onUnitSphere, 70f, 4, fireColor, 1f, 3f, 0.03f, 0.4f);
                }
            }
            // Nearer, louder: the roar fills the room as it comes.
            float near = viewCamera != null ? Mathf.Clamp01(1.2f - Vector3.Distance(viewCamera.position, ballPos) / 7f) : 0.5f;
            QuestAudio.Hold(QuestLoop.FireballRoar, 0.35f + 0.45f * near, 1f - 0.1f * sputter);

            // Safety: a ball nobody ended (events missed) goes out after 12 s.
            if (now - ballAt > 12f) EndBall();
        }

        // The Shield's disc: drawn on in 0.12 s with a small pop, held, then gone in 0.25 s; it always faces the camera.
        private void Disc(float now)
        {
            if (shieldDisc == null || !shieldDisc.enabled) return;
            float age = now - discAt;
            float hold = Mathf.Min(discUntil, discAt + 4f);
            float fade = Mathf.Clamp01(1f - (now - hold) / 0.25f);
            if (fade <= 0f && !pendingStrike)
            {
                shieldDisc.enabled = false;
                if (shieldRing != null) shieldRing.enabled = false;
                if (strikeStreak != null) strikeStreak.enabled = false;
                return;
            }
            if (pendingStrike && now < discAt + 4f) fade = 1f;
            float form = Mathf.Clamp01(age / 0.12f);
            float pop = 1f + 0.12f * Mathf.Sin(Mathf.Clamp01(age / 0.25f) * Mathf.PI);
            float flare = 1f + 0.9f * Mathf.Exp(-age * 8f) + (now - streakAt < 0.3f ? 0.5f * (1f - (now - streakAt) / 0.3f) : 0f);
            // Its work done (the fire struck or turned back), the disc thins to a ghost for the rest of its 0.8 s, so what
            // the fire does to the dragon is seen through it (polish, 22 Nov).
            if (streakAt >= discAt && !discWeak) flare *= Mathf.Lerp(1f, 0.35f, Mathf.Clamp01((now - streakAt - 0.25f) / 0.2f));
            // The dive's useless shield: dim, flickering, and its ring bursts outward as it breaks.
            if (discWeak) { flare = 0.45f * (0.5f + 0.5f * Mathf.PerlinNoise(now * 45f, 0.7f)); pop = 1f + age * 1.6f; }
            Quaternion face = viewCamera != null ? Quaternion.LookRotation(discPos - viewCamera.position) : Quaternion.identity;
            Transform t = shieldDisc.transform;
            t.SetPositionAndRotation(discPos, face * Quaternion.Euler(0f, 0f, age * 25f));
            t.localScale = new Vector3(discSize * pop, discSize * pop, 1f);
            block.Clear();
            block.SetColor(ColorId, (Color)(shield.Scaled(1f) * (0.55f * fade * flare)));
            block.SetFloat(WipeId, form);
            shieldDisc.SetPropertyBlock(block);
            if (shieldRing != null)
            {
                Transform r = shieldRing.transform;
                r.SetPositionAndRotation(discPos - (viewCamera != null ? viewCamera.forward * 0.01f : Vector3.zero), face * Quaternion.Euler(0f, 0f, -age * 40f));
                float ring = discSize * 1.2f * (discWeak ? pop * 1.3f : 2f - pop);
                r.localScale = new Vector3(ring, ring, 1f);
                block.Clear();
                block.SetColor(ColorId, (Color)(shield.Scaled(1f) * (0.22f * fade * Mathf.Min(flare, 1.3f))));
                block.SetFloat(WipeId, form);
                shieldRing.SetPropertyBlock(block);
            }
            if (strikeStreak != null && strikeStreak.enabled)
            {
                // The boss's fire is thrown back down its stream into its jaws: a longer, wider streak to the mouth.
                bool boss = activeKind == Boss;
                float k = (now - streakAt) / (boss ? 0.65f : 0.35f);
                if (k >= 1f) strikeStreak.enabled = false;
                else
                {
                    strikeStreak.SetPosition(0, discPos);
                    strikeStreak.SetPosition(1, ball != Ball.None ? ballPos : boss ? Mouth() : Chest());
                    float w = (boss ? 0.32f : 0.09f) * (1f - k * k);
                    strikeStreak.startWidth = boss ? w : w * 0.6f;
                    strikeStreak.endWidth = boss ? w * 0.45f : w;
                    Color c = shield.color * ((boss ? 2.4f : 1f) * (1f - k));
                    strikeStreak.startColor = c;
                    strikeStreak.endColor = c;
                }
            }
        }

        // The ward hit's gold crackle: at once, gone within crackleSeconds, flickering.
        private void Crackle(float now)
        {
            if (wardCrackle == null || !wardCrackle.enabled) return;
            float age = now - crackleAt;
            bool held = CrackleHeld(now);       // the ward broke: it holds a while (QuestDragonFx.Fight.cs)
            if (age >= crackleSeconds && !held) { wardCrackle.enabled = false; return; }
            PlaceCrackle();
            float k = held ? 0.25f * Mathf.Clamp01(age / Mathf.Max(0.1f, knockbackCrackleSeconds)) : age / crackleSeconds;
            float flicker = 0.75f + 0.25f * Mathf.PerlinNoise(now * 40f, 2.2f);
            block.Clear();
            block.SetColor(ColorId, (Color)(crackleColor * ((1f - k * k) * flicker)));
            wardCrackle.SetPropertyBlock(block);
        }

        // The crackle's card covers the screen at the ward, a little larger than the view.
        private void PlaceCrackle()
        {
            if (wardCrackle == null || viewCamera == null) return;
            float metres = (row != null ? row.wardMetres : 1.5f) * 0.97f;
            float fov = viewCam != null ? viewCam.fieldOfView : 58f, aspect = viewCam != null ? viewCam.aspect : 16f / 9f;
            float height = 2f * metres * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 1.1f;
            Transform t = wardCrackle.transform;
            t.SetPositionAndRotation(viewCamera.position + viewCamera.forward * metres, viewCamera.rotation);
            t.localScale = new Vector3(height * aspect, height, 1f);
        }

        // Falling stones: gravity, one bounce on the heap or the floor, then they lie where they came to rest.
        private void Rubble(float dt)
        {
            if (rubble.Length == 0) return;
            rubbleClock += dt;
            Vector3 heap = landAnchor != null ? landAnchor.position : new Vector3(0f, 1f, 35.5f);
            FxLibrary fx = FxLibrary.Instance;
            for (int i = 0; i < rubble.Length; i++)
            {
                if (!rubbleFalling[i] || rubbleClock < rubbleDelay[i]) continue;
                Transform stone = rubble[i];
                if (!stone.gameObject.activeSelf) stone.gameObject.SetActive(true);
                rubbleVel[i] += Vector3.down * (9.81f * dt);
                rubblePos[i] += rubbleVel[i] * dt;
                float r = new Vector2(rubblePos[i].x - heap.x, rubblePos[i].z - heap.z).magnitude;
                float ground = r < 1.4f ? Mathf.Max(0f, heap.y - r * 0.55f) : 0f;
                float half = stone.localScale.y * 0.4f;
                if (rubblePos[i].y - half <= ground)
                {
                    rubblePos[i].y = ground + half;
                    if (rubbleVel[i].y < -2f)
                    {
                        rubbleVel[i] = new Vector3(rubbleVel[i].x * 0.5f + Random.Range(-0.6f, 0.6f), -rubbleVel[i].y * 0.28f, rubbleVel[i].z * 0.5f + Random.Range(-0.4f, 0.4f));
                        rubbleSpin[i] *= 0.5f;
                        if (fx != null) fx.Dust(rubblePos[i], 0.1f, Vector3.up, 70f, 1, 0.6f, 0.5f, 1f);
                    }
                    else rubbleFalling[i] = false;     // at rest: it stays where it lies
                }
                stone.position = rubblePos[i];
                stone.rotation = Quaternion.Euler(rubbleSpin[i] * dt) * stone.rotation;
            }
        }
    }
}
