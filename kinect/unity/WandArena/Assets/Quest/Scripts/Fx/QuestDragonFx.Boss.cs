using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The big dragon's effects in the yard (QUEST-SPEC-ACTS-2-3.md 5.0-5.4, 6.3, 8.4, 8.5). Like the rest of
    /// QuestDragonFx it plays on QuestDragon's events and clips and decides nothing:
    ///   Arriving            a roar from behind the yard's right-hand wall, where it comes from; as its snout meets the
    ///                       wall the wall bursts (idea 2, 23 Nov: the hole's part goes, its broken edge shows, big
    ///                       blocks fly tumbling into the yard and settle there, a cloud of dust rolls out of the hole,
    ///                       a heavy crash, the view shakes, the rubble grows out of the dust as the blocks land; the
    ///                       hole stays for the fight, the range and the moon showing through it); at
    ///                       Land's touchdownAt dust rolls out over the yard in a low wave and the view shakes; at Roar's
    ///                       roarFrom the roar, its jaws light up with embers and sparks, a rumble and a gust of dust
    ///                       toward the player.
    ///   DragonFire          WindUp: the throat glows (QuestDragonFx.WindUp), the body's fissures rise, sparks and wisps
    ///                       of fire are drawn into its jaws (the inhale) and the view tightens (PostPulse Charge).
    ///                       AttackStarted(Breath): a torrent of fire from the Mouth that pours down at the player and
    ///                       holds as a faint shimmer 1 m short of the ward: two ribbons of flowing flame (the body,
    ///                       widening to 2.1 m, and the white-hot core; QuestDragonAssets.Breath), its own particles
    ///                       for volume (at most 150, each at most 0.15 of the screen), sparks racing down it, smoke
    ///                       curling off it, FireLight low over the paving. Answered (the Shield's disc at once;
    ///                       AttackEnded(true)): the fire turns back
    ///                       down the stream into its mouth with a silver-white edge, and it chokes on it (fire and
    ///                       smoke out of its jaws, a cough); Stunned: smoke, a flickering glow. Unanswered:
    ///                       WardHit(Breath) brings the flames onto the ward, where they curl round its edge with the
    ///                       middle third of the screen clear, plus the gold crackle and the shake of every ward hit.
    ///   DragonArmour        the plates (their own property blocks: the body's material, emission x 0.6 at rest)
    ///                       flare violet as it shakes off the stun and pulse while the phase is live, brighter where
    ///                       the wand points (QuestTargetGlow.Level of DragonChest). The Disintegration: violet cracks
    ///                       run from the aim point across the plates, each plate flares as they reach it, then every
    ///                       ArmourPlate renderer is hidden and obsidian shards fly and fall. Nothing else changes.
    ///   DragonDive          the take-off's gust, wingbeats as it circles, the eyes burning brighter in the bank,
    ///                       the rush of air in the dive, the pull-up's roar and gust (a shake, never the crackle),
    ///                       a Shield's gesture in the dive: a dim shield that breaks at once. Ignite on the head:
    ///                       the flare in its eyes (EyeL/EyeR; a flash of the whole view), smoke streaming from its
    ///                       blinded eyes, then Crash: a cloud billowing up the gatehouse, grit and falling stones.
    ///   DragonPortcullis    Pinned: ember light builds in its throat with each heave of the Downed clip (it fills the
    ///                       gate passage) and it sags back with a cough of fire and smoke out of the arch. Dying: its
    ///                       fire goes out, the eyes first, then the Mouth light, then the body's fissures, while
    ///                       smoke and the last embers rise off it. Dead: dark.
    /// The fight plan (QuestFightPlan) sets each phase's steps and which of the armour, the dive and the rage play: nothing
    /// here counts steps (the plate groups are the armour's plate steps); with the armour off the plates stay on, at
    /// rest; any phase's shriek before a take-off from the ground (QuestDragon.Exit.cs) screeches as the armour's does.
    /// FX lights: at most two at a time (FireLight, and one of the arena's flash lights). Nothing is allocated
    /// while playing: every renderer, light and particle system is built by QuestFxBuilder (Dragon.cs).
    /// </summary>
    public partial class QuestDragonFx
    {
        [Header("The boss (Act III; QuestFxBuilder.Dragon.cs builds these)")]
        [Tooltip("The plates' and the eyes' highlight comes from here (QuestTargetGlow leaves the dragon's targets alone).")]
        public QuestTargetGlow targetGlow;
        [Tooltip("The breath's own particles: at most 150, each at most 0.15 of the screen (8.5).")]
        public ParticleSystem breath;
        [Tooltip("The stream's body: a ribbon of flowing flame from the jaws to the front, widening, thinning into the shimmer.")]
        public LineRenderer breathFlame;
        [Tooltip("The stream's hot core: the same flames, narrower, faster and whiter.")]
        public LineRenderer breathCore;
        [Tooltip("The faint shimmer where the stream holds, 1 m short of the ward.")]
        public Renderer breathFront;
        [Tooltip("Dust at the yard's scale: the landing, the gusts, the crash.")]
        public ParticleSystem bigDust;
        [Tooltip("The violet cracks that run from the aim point across the plates.")]
        public LineRenderer plateCracks;
        [Tooltip("Obsidian shards of the plates (thrown when they shatter).")]
        public Transform[] shards = new Transform[0];
        [Tooltip("Stones that fall from the gatehouse when the dragon crashes into it.")]
        public Transform[] crashStones = new Transform[0];

        [Header("Boss tuning")]
        [Tooltip("On the ground, when no fire needs it, FireLight is a cool moonlit rim above and behind the boss: its horns, spine and wing arms stand out from the dark cliff.")]
        public float rimIntensity = 22f;
        public float rimRange = 8f;
        [Tooltip("The boss's eyes: deep ember slits (they were round yellow lamps).")]
        public Color eyeColor = new Color(1f, 0.4f, 0.1f);
        public float plateRest = 0.6f;              // the plates' emission at rest (DESIGN.md 15)
        public float platePulse = 4f;               // their peak while the armour phase is live
        public float breathSeconds = 0.42f;         // a flame's life from the mouth to the front
        public float breathRate = 240f;             // flames a second along the stream (with the front's swirl: 150 alive at most)
        public float swirlRate = 70f;               // faint flames a second swirling out where the stream holds
        public float turnBackSeconds = 0.45f;       // the front runs back into the mouth
        public float weakDiscHold = 0.2f;           // the dive's useless shield
        [Tooltip("The wall breaks as the arriving boss's root comes within this many metres of the wall's outer face: its snout, 4-5 m ahead of the root with the wings folded, then meets the stone.")]
        public float breachLead = 4.5f;
        [Tooltip("The rubble grows out of the floor this long after the wall breaks (the first thrown blocks land), over heapGrowSeconds.")]
        public float heapAfter = 0.6f, heapGrowSeconds = 0.6f;
        [Tooltip("The wall's falling part stays at most this long after the strike, behind the burst's dust, before the broken edge shows (sooner if the boss's snout nears the yard face): the hole opens behind the dust, not in one frame.")]
        public float breachSwapSeconds = 0.15f;
        [Tooltip("The burst's curtain of dust starts this long before the strike (the snout meets the stone; the puffs fade in over their first frames), so it is thick when the wall goes.")]
        public float breachDustLead = 0.1f;
        [Tooltip("The breath is aimed this far below the ward point (at the player's chest, not the eyes): seen from the camera the stream then runs from the jaws down toward the lower middle of the view instead of collapsing into a blob over the head.")]
        public float breathAimDrop = 0.6f;          // polish, 22 Nov: was 0.9 (it read as fire poured on the ground)
        public Color plateTint = new Color(0.75f, 0.55f, 1f);    // times the emission map's violet: the plates stay violet when they blaze
        public Color violet = new Color(0.706f, 0.549f, 1f);     // #B48CFF, the plates' glow (Disintegration's colour)
        public Color moonDust = new Color(0.9f, 0.93f, 1f, 1f);          // times the dust material's pale grey: moonlit dust
        public Color moonFill = new Color(0.62f, 0.72f, 1f);              // FireLight while it flies: a cool fill, so it reads on the night sky
        public float moonFillIntensity = 18f;
        public float breathWidth = 2.1f;            // the flame ribbon's width at the front (m); at the jaws a sixth of it
        public float breathLight = 7.5f;            // FireLight in the stream, low over the paving
        /// <summary>Points along each of the breath's ribbons (QuestFxBuilder.Dragon.cs sizes them).</summary>
        public const int BreathPoints = 8;

        // ---- the run's boss rows, targets and anchors (looked up once)
        private QuestStageEntry fireRow, armourRow, diveRow, pinRow;
        private QuestTarget breathTarget, chestTarget, headTarget;
        private Transform skyAnchor, crashAnchor;
        private float floorY = 6f;
        private Tint ignite = new Tint(0xFF, 0x6A, 0x2A, 3f), disintegration = new Tint(0xB4, 0x8C, 0xFF, 3f);
        private bool discWeak;
        private QuestDragonTimes BossTimes => fireRow != null ? fireRow.dragon : null;

        // ---- the breath
        private enum Breath { None, Streaming, Turning, OnWard, Guttering }
        private Breath breathState = Breath.None;
        private float breathAt, breathTurnAt, breathWardAt, breathCarry, swirlCarry, streakCarry;
        private Vector3 breathFrontPos;
        private ParticleSystem.Particle[] breathBuffer;
        private ParticleSystem.EmitParams emitParams;
        private Gradient flameFire, flameTurned, coreFire, coreTurned;
        private float inhaleCarry, breathSmokeAt, lastEyeSmoke, lastWisp;

        // ---- states
        private float stunAt = -10f, chokeAt = -10f, bossHitAt = -10f, diveWindUpAt = -10f, eyeFlareAt = -10f;
        private float pinnedAt = -10f, deathAt = -10f, arriveAt = -10f, lastSmoke;
        private bool dead, eyeFlarePending;
        private float glintAt = -10f, rimLevel, lastSteam;

        // ---- the plates (phase 3: shattered one group per plate step; plateGone per renderer)
        private bool platesFlared, platesHidden;
        private bool[] plateGone = new bool[8];
        private int shatterGroup = -1;
        private float shatterFallbackAt = -1f;
        private float plateFlareAt = -10f, shatterAt = -10f;
        private float[] plateApplied = new float[8];
        private int[] plateOrder = new int[8];
        private int plateCount;
        private Vector3 crackAimLocal;
        private Vector3[] crackJitter = new Vector3[16];
        private Vector3[] crackPoints = new Vector3[16];

        // ---- shards and stones (simple physics by code)
        private Vector3[] shardPos, shardVel, shardSpin;
        private float[] shardLand, shardSize;
        private bool[] shardLive;
        private Vector3[] stonePos, stoneVel, stoneSpin;
        private float[] stoneDelay;
        private bool[] stoneLive;
        private float stoneClock;

        // ---- clips
        private int bossClipHash;
        private bool crashImpactDone, crashRestDone;
        private int heaveCycle = -1;
        private bool heaveSounded, coughed;
        private float heaveK;
        private static readonly int CrashHash = Animator.StringToHash("Crash"), DownedHash = Animator.StringToHash("Downed");

        // ---- the hole it smashes through the yard's right-hand wall as it arrives (idea 2, 23 Nov; QuestLevelBuilder
        //      .WallBreach.cs builds its parts under Room6_Yard; found once at the start, nothing allocated while playing)
        private Transform breachMiddle, breachHeap;
        private Renderer breachIntact, breachBroken, breachHeapRenderer;
        private Bounds breachBox;                                // the falling part's box (kept: a switched-off renderer has none)
        private Transform[] breachStones = new Transform[0];
        private Vector3[] breachPos, breachVel, breachSpin, breachHalf;
        private float[] breachDelay;
        private bool[] breachLive, breachBounced;
        private Quaternion[] breachFlat;
        private float[] breachCutAlong = new float[0], breachCutY = new float[0];
        private Vector4[] breachObstacles = new Vector4[0];     // props in the stones' way (x, z, radius, top): braziers and the well
        private bool wallBroken, blocksSettling;
        private float heapFrom = -1f, breachSwapAt = -1f, breachLastZ, breachLastAt = -1f;
        private bool breachCurtain;

        // ---------------------------------------------------------------- set-up

        private void BossStart()
        {
            QuestSpellTable spells = events.spells;
            if (spells != null)
            {
                fireRow = spells.Stage(QuestStage.DragonFire);
                armourRow = spells.Stage(QuestStage.DragonArmour);
                diveRow = spells.Stage(QuestStage.DragonDive);
                pinRow = spells.Stage(QuestStage.DragonPortcullis);
                QuestSpellEntry e = spells.For(QuestSpell.Ignite);
                if (e != null) ignite = e.tint;
                e = spells.For(QuestSpell.Disintegration);
                if (e != null) { disintegration = e.tint; }
            }
            FindWallBreach();
            breathTarget = level.TargetFor(QuestStage.DragonFire, 0);
            chestTarget = level.TargetFor(QuestStage.DragonArmour, 0);
            headTarget = level.TargetFor(QuestStage.DragonDive, 0);
            skyAnchor = level.Anchor(QuestNames.DragonSky);
            crashAnchor = level.Anchor(QuestNames.DragonCrash);
            Transform land = level.Anchor(QuestNames.DragonLand);
            if (land != null) floorY = land.position.y;
            // The dragon itself is the target: the level's stand-in cores give way (as the fireball's does), for every
            // boss target (phase 3: the armour's slash and the rage's attacks have targets of their own).
            if (QuestDragonModel.ModelsUnder(level.dragon).Count > 0)
                foreach (QuestTarget t in level.AllTargets())
                    if (t != null && t.stage >= QuestStage.DragonFire && (t.id == QuestNames.DragonBreath || t.id == QuestNames.DragonChest || t.id == QuestNames.DragonHead))
                        foreach (Renderer visual in t.visuals)
                            if (visual != null) visual.enabled = false;
        }

        private void BossAwake()
        {
            breathBuffer = new ParticleSystem.Particle[breath != null ? Mathf.Max(1, breath.main.maxParticles) : 1];
            int n = shards.Length;
            shardPos = new Vector3[n]; shardVel = new Vector3[n]; shardSpin = new Vector3[n];
            shardLand = new float[n]; shardSize = new float[n]; shardLive = new bool[n];
            int m = crashStones.Length;
            stonePos = new Vector3[m]; stoneVel = new Vector3[m]; stoneSpin = new Vector3[m];
            stoneDelay = new float[m]; stoneLive = new bool[m];
            for (int i = 0; i < crackJitter.Length; i++) crackJitter[i] = Random.insideUnitSphere * 0.09f;
            for (int i = 0; i < plateApplied.Length; i++) plateApplied[i] = -1f;
            // The ribbons' colours along the stream: white-hot at the jaws, orange, a deep red where it thins into the
            // shimmer; turned back by the Shield, its front goes silver-white as it runs back into the mouth.
            // (polish, 22 Nov) the near half a little fuller (0.8 at 80 %, was 0.7): the jet comes at the player; its front
            // still thins into the faint shimmer where it holds.
            flameFire = Ramp(new Color(1f, 0.95f, 0.82f), new Color(1f, 0.78f, 0.45f), new Color(1f, 0.6f, 0.3f), new Color(0.92f, 0.45f, 0.2f),
                             0f, 0.95f, 0.92f, 0.8f, 0.34f);
            flameTurned = Ramp(new Color(1f, 0.95f, 0.82f), new Color(1f, 0.8f, 0.5f), new Color(0.9f, 0.92f, 1f), Color.white,
                               0f, 0.9f, 0.8f, 0.8f, 0.4f);
            coreFire = Ramp(new Color(1f, 0.98f, 0.92f), new Color(1f, 0.9f, 0.65f), new Color(1f, 0.75f, 0.42f), new Color(1f, 0.62f, 0.3f),
                            0f, 1f, 0.9f, 0.4f, 0f);
            coreTurned = Ramp(new Color(1f, 0.97f, 0.85f), new Color(1f, 0.88f, 0.65f), new Color(0.95f, 0.96f, 1f), Color.white,
                              0f, 1f, 0.9f, 0.8f, 0.6f);
            if (breathFlame != null) breathFlame.colorGradient = flameFire;
            if (breathCore != null) breathCore.colorGradient = coreFire;
        }

        /// <summary>A gradient along a ribbon: colours at 0, 0.3, 0.7 and 1; alphas at 0, 0.05, 0.5, 0.8 and 1.</summary>
        private static Gradient Ramp(Color c0, Color c1, Color c2, Color c3, float a0, float a1, float a2, float a3, float a4)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c0, 0f), new GradientColorKey(c1, 0.3f), new GradientColorKey(c2, 0.7f), new GradientColorKey(c3, 1f) },
                      new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(a1, 0.05f), new GradientAlphaKey(a2, 0.5f), new GradientAlphaKey(a3, 0.8f), new GradientAlphaKey(a4, 1f) });
            return g;
        }

        private void BossHide()
        {
            if (breathBuffer == null) BossAwake();
            if (breathFlame != null) breathFlame.enabled = false;
            if (breathCore != null) breathCore.enabled = false;
            if (breathFront != null) breathFront.enabled = false;
            if (plateCracks != null) plateCracks.enabled = false;
            foreach (Transform s in shards) if (s != null) s.gameObject.SetActive(false);
            foreach (Transform s in crashStones) if (s != null) s.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- events

        private void BossState(QuestDragonState next, QuestDragonState previous)
        {
            float now = Time.unscaledTime;
            FxLibrary fx = FxLibrary.Instance;
            // The fight began past its arrival (a later stage first), or the arrival ended short of the wall: the wall stands
            // broken from here on.
            if (!wallBroken && next != QuestDragonState.Arriving && next != QuestDragonState.Hidden) BreakWall(true);
            switch (next)
            {
                case QuestDragonState.Arriving:
                    arriveAt = now;
                    dead = false;
                    deathAt = pinnedAt = eyeFlareAt = -10f;
                    // The roar comes from where it comes from (out over the drop), before it is seen.
                    Vector3 sky = skyAnchor != null ? skyAnchor.position : Feet() + Vector3.up * 14f;
                    QuestAudio.Play(QuestSfx.BossRoar, sky, 1f, 0.92f);
                    if (CameraFeedback.Instance != null) CameraFeedback.Instance.Rumble(0.12f, 2f);
                    break;
                case QuestDragonState.Stunned:
                    stunAt = now;
                    // Answered with no fire under way (the operator's Enter while it still arrived): the disc waits for
                    // nothing, so it takes its 0.8 s and goes instead of holding over the chest into the armour phase.
                    if (pendingStrike && breathState == Breath.None) ReleaseDisc(now);
                    break;
                case QuestDragonState.Hit:
                    bossHitAt = now;
                    // A plate's hit without its cast's shatter (the operator's skip): its plates still shatter (UpdatePlates,
                    // a moment later, unless the cast's SpellSucceeded comes in the same frame with its aim point). Only a
                    // plate step's hit or the phase's end: a slash thrown back splashes off the armour (its recoil is a Hit
                    // too, while the slash step is still live) and shatters nothing.
                    if (fight != null && fight.FightStage == QuestStage.DragonArmour && (fight.StepAttack == QuestAttackKind.None || fight.PhaseOver) &&
                        now - shatterAt > 0.3f)
                        shatterFallbackAt = now + 0.1f;
                    break;
                case QuestDragonState.WindUp:
                    if (AttackNow == QuestAttackKind.Swipe)
                    {
                        // The slash's wind-up: a rising snarl as it raises its wing (QuestDragonFx.Fight.cs: the fire on it).
                        QuestAudio.Play(QuestSfx.Screech, active != null && active.head != null ? active.head.position : Feet(), 0.6f, 0.85f);
                        QuestAudio.Play(QuestSfx.WingGust, Feet() + Vector3.up * 4f, 0.5f, 1.3f);
                    }
                    if (AttackNow == QuestAttackKind.Dive)
                    {
                        // The bank: it turns its head to the player; its eyes burn up and it shrieks.
                        diveWindUpAt = now;
                        Vector3 head = active != null && active.head != null ? active.head.position : Feet();
                        QuestAudio.Play(QuestSfx.Screech, head, 0.75f, 0.55f);
                        if (tip != null) tip.Tint(ignite.Hdr, 0.7f);
                    }
                    break;
                case QuestDragonState.PullingUp:
                    PullUpGust();
                    break;
                case QuestDragonState.Crashing:
                    crashImpactDone = crashRestDone = false;
                    break;
                case QuestDragonState.Pinned:
                    pinnedAt = now;
                    heaveCycle = -1;
                    break;
                case QuestDragonState.Dying:
                    deathAt = now;
                    // At once: LastBreath follows the Death clip from its first frame (the cry as the portcullis lands,
                    // the groans with its two heaves, the last breath out from 2.4 s; QuestSynth.Dragon.cs).
                    QuestAudio.Play(QuestSfx.LastBreath, Mouth(), 0.9f, 1f);
                    LastGout();
                    break;
                case QuestDragonState.Dead:
                    dead = true;
                    break;
                case QuestDragonState.Hidden:
                    StopBreath(false);
                    break;
            }
            if (next != QuestDragonState.Diving && next != QuestDragonState.Attacking) QuestAudio.Hold(QuestLoop.DiveRush, 0f);
        }

        private void BossAttackStarted(QuestAttackKind kind, float secondsToLand)
        {
            float now = Time.unscaledTime;
            if (kind == QuestAttackKind.Dive) DiveGlint(now);
            if (kind == QuestAttackKind.Swipe)
            {
                // The slash leaves the wing: a flash at its hand, the whoosh of the wing and the fire's launch.
                Vector3 from = fight != null ? fight.SlashFrom : Chest();
                FxLibrary lib = FxLibrary.Instance;
                if (lib != null)
                {
                    lib.Glow(from, new Vector4(fireColor.r, fireColor.g, fireColor.b, 1f) * 6f, 0.5f, 2.4f, 0.3f);
                    lib.Fire(from, 0.4f, 6, slashColor, 2.2f, 0.9f, 0.3f);
                }
                QuestAudio.Play(QuestSfx.WingGust, from, 1f, 1.1f);
                QuestAudio.Play(QuestSfx.FireballLaunch, from, 1f, 0.65f);
                if (pendingStrike) discUntil = Mathf.Max(discUntil, now + 1.4f);
            }
            if (kind == QuestAttackKind.Breath)
            {
                breathState = Breath.Streaming;
                breathAt = now;
                breathCarry = 0f;
                inhaleCarry = 0f;
                if (breathFlame != null) breathFlame.colorGradient = flameFire;
                if (breathCore != null) breathCore.colorGradient = coreFire;
                if (breath != null) breath.Clear();
                Vector3 mouth = Mouth();
                FxLibrary fx = FxLibrary.Instance;
                if (fx != null)
                {
                    Vector4 hot = new Vector4(fireColor.r, fireColor.g, fireColor.b, 1f) * 6f;
                    fx.Glow(mouth, hot, 0.6f, 2.6f, 0.3f);
                    fx.Fire(mouth, 0.25f, 4, fireColor, 2f, 0.9f, 0.3f);
                }
                QuestAudio.Play(QuestSfx.BreathIgnite, mouth, 1f);
                if (pendingStrike) discUntil = Mathf.Max(discUntil, now + 1.2f);
            }
        }

        private void BossAttackEnded(QuestAttackKind kind, bool answered)
        {
            if (kind == QuestAttackKind.Breath)
            {
                if (answered)
                {
                    // The operator's skip answers without a cast: the disc forms here, so the turn-back still reads.
                    if ((shieldDisc == null || !shieldDisc.enabled) && Time.unscaledTime - discAt > 1.5f) FormDisc(fireRow, false);
                    pendingStrike = false;
                    TurnBack();
                }
                else if (breathState == Breath.Streaming) StopBreath(true);     // no ward hit: the player left, the fire gutters out
            }
            else if (kind == QuestAttackKind.Swipe)
            {
                if (answered)
                {
                    // The operator's skip answers without a cast: the disc forms here, so the throw-back still reads.
                    if ((shieldDisc == null || !shieldDisc.enabled) && Time.unscaledTime - discAt > 1.5f) FormDisc(StageRow ?? armourRow, false);
                    pendingStrike = false;
                }
                else if (fight != null && !fight.SlashLive)
                {
                    // Gone without a ward hit (the player left): it gutters out.
                    FxLibrary lib = FxLibrary.Instance;
                    if (lib != null) lib.Smoke(fight.SlashPoint, 0.3f, 4, 0.9f, 1.6f, 0.5f);
                    QuestAudio.Play(QuestSfx.Hiss, fight.SlashPoint, 0.4f, 0.8f);
                }
                QuestAudio.Hold(QuestLoop.FireballRoar, 0f);
            }
            else if (kind == QuestAttackKind.Dive)
            {
                QuestAudio.Hold(QuestLoop.DiveRush, 0f);
                if (answered && (eyeFlarePending || Time.unscaledTime - eyeFlareAt > 1f)) EyeFlare();     // a kept cast, or a skip: the flare comes now
            }
        }

        /// <summary>The boss's targets: true when the cast was one of them (the young dragon's code then stays out).</summary>
        private bool BossSpellSucceeded(QuestCast cast)
        {
            if (cast.target == null || cast.target.stage < QuestStage.DragonFire || cast.target.stage == QuestStage.DragonPortcullis ||
                cast.target.stage == QuestStage.CaveShades || cast.target.stage == QuestStage.FinalCrystal) return false;
            QuestStageEntry stageRow = events.spells != null ? events.spells.Stage(cast.target.stage) : null;
            QuestStepEntry step = stageRow != null ? stageRow.Step(cast.step) : null;
            QuestAttackKind kind = step != null ? step.attack : QuestAttackKind.None;
            if (cast.target.id == QuestNames.DragonBreath)
            {
                FormDisc(stageRow ?? fireRow, false);
                if (kind == QuestAttackKind.Swipe)
                {
                    if (fight == null || !fight.SlashLive) pendingStrike = true;       // in the wind-up: held until thrown back
                }
                else if (breathState != Breath.Streaming && breathState != Breath.OnWard) pendingStrike = true;   // in the wind-up: held until turned back
                return true;
            }
            if (cast.target.id == QuestNames.DragonChest)
            {
                BeginShatter(cast.aimPoint, PlateGroupOfStep(stageRow, cast.step));
                return true;
            }
            if (cast.target.id == QuestNames.DragonHead)
            {
                // In the dive the flare comes at once; a cast kept from the circling flares when the dive is answered.
                if (state == QuestDragonState.Diving) EyeFlare();
                else eyeFlarePending = true;
                return true;
            }
            return false;
        }

        private void OnSpellFizzled(QuestFizzle why, QuestCast cast)
        {
            // A Shield's gesture in the dive raises a brief shield that does not stop it (5.3).
            if (events == null || AttackNow != QuestAttackKind.Dive || why == QuestFizzle.NotRecognized) return;
            QuestSpellEntry shieldEntry = events.spells != null ? events.spells.For(QuestSpell.Shield) : null;
            if (shieldEntry == null || string.IsNullOrEmpty(cast.gesture) || cast.gesture != shieldEntry.gesture) return;
            FormDisc(StageRow ?? diveRow, true);
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null) fx.Sparks(discPos, Vector3.down, 70f, 14, shield.color, 1f, 3f, 0.025f, 0.6f);
            QuestAudio.Play(QuestSfx.ShieldChime, discPos, 0.5f, 0.62f);
            QuestAudio.Play(QuestSfx.Hiss, discPos, 0.5f, 1.3f, 0.12f);
        }

        // ---------------------------------------------------------------- the breath

        private Vector3 BreathWard() => fireRow != null ? level.WardPoint(fireRow.station, fireRow.wardMetres) : Feet();

        /// <summary>The flames reach the ward: they will curl round its edge until the fire stops (0.6 s, at most 0.8 s).</summary>
        private void BreathWardHit()
        {
            breathState = Breath.OnWard;
            breathWardAt = Time.unscaledTime;
        }

        private void TurnBack()
        {
            if (breathState == Breath.None) { Choke(); return; }      // answered before the fire came out: it chokes on it
            breathState = Breath.Turning;
            breathTurnAt = Time.unscaledTime;
            streakAt = Time.unscaledTime;
            // A bright silver-white streak runs back down the stream into its jaws (Disc draws it to the Mouth), and the
            // disc goes as the fire reaches them (it holds its 0.8 s, then fades from 0.35 s into the turn-back), so the
            // choke and the stun are seen clear of it (polish, 22 Nov: the disc hid the payoff).
            if (strikeStreak != null) strikeStreak.enabled = true;
            discUntil = Mathf.Max(discAt + discHold, breathTurnAt + 0.35f);
            if (breathFlame != null) breathFlame.colorGradient = flameTurned;
            if (breathCore != null) breathCore.colorGradient = coreTurned;
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.ShieldForm, 0.02f, 0.1f, 0.4f);   // the air bends as the ward throws it back
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                fx.Star(breathFrontPos, shield.Scaled(0.8f), 0.3f, 1.6f, 0.25f, 120f);
                fx.Sparks(breathFrontPos, (Mouth() - breathFrontPos).normalized, 30f, 22, shield.color, 4f, 9f, 0.03f, 0.5f);
                // Silver sparks race the fire back up the stream to the jaws.
                Vector3 up = Mouth() - breathFrontPos;
                fx.Sparks(Vector3.Lerp(breathFrontPos, Mouth(), 0.35f), up.normalized, 12f, 18, shield.color, up.magnitude * 1.6f, up.magnitude * 2.4f, 0.04f, 0.45f);
            }
            QuestAudio.Play(QuestSfx.FireTurnedBack, breathFrontPos, 1f);
        }

        private void StopBreath(bool gutter)
        {
            if (breathState == Breath.None) return;
            Vector3 mouth = Mouth();
            if (gutter)
            {
                FxLibrary fx = FxLibrary.Instance;
                if (fx != null) fx.Smoke(mouth, 0.3f, 4, 1.2f, 2.2f, 0.6f);
                QuestAudio.Play(QuestSfx.Hiss, mouth, 0.5f, 0.7f);
            }
            breathState = Breath.None;
            if (breathFlame != null) breathFlame.enabled = false;
            if (breathCore != null) breathCore.enabled = false;
            if (breathFront != null) breathFront.enabled = false;
        }

        private void Choke()
        {
            chokeAt = Time.unscaledTime;
            Vector3 mouth = Mouth();
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                Vector3 toward = viewCamera != null ? (viewCamera.position - mouth).normalized : Vector3.back;
                // Its own fire strikes it in the jaws: a silver-white burst where the streak ends, then fire and smoke.
                fx.Star(mouth + toward * 0.4f, shield.Scaled(1.1f), 0.4f, 3f, 0.3f, 60f);
                fx.lights.Flash(mouth + toward * 0.8f, new Color(0.9f, 0.92f, 1f), 6f, 9f, 0.35f);
                fx.Glow(mouth, new Vector4(fireColor.r, fireColor.g, fireColor.b, 1f) * 5f, 0.8f, 3.2f, 0.35f);
                fx.Fire(mouth, 0.5f, 8, fireColor, 2.6f, 1.1f, 0.4f);
                fx.Smoke(mouth, 0.4f, 7, 1.6f, 2.6f, 0.9f);
                fx.Sparks(mouth, toward, 80f, 24, fireColor, 2f, 6f, 0.035f, 0.7f);
                fx.Embers(mouth, 0.5f, 16, fireColor, 1.2f, 0.035f, 1.6f);
            }
            QuestAudio.Play(QuestSfx.Cough, mouth, 1f, 0.9f, 0.15f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.2f);
        }

        private void UpdateBreath(float dt, float now)
        {
            if (breathState == Breath.None)
            {
                QuestAudio.Hold(QuestLoop.BreathRoar, 0f);
                return;
            }
            Vector3 mouth = Mouth(), ward = BreathWard() + Vector3.down * breathAimDrop;
            Vector3 toWard = ward - mouth;
            float length = Mathf.Max(0.5f, toWard.magnitude);
            Vector3 dir = toWard / length;
            float hold = Mathf.Max(0.5f, length - 1f);                 // 1 m short of the ward
            float age = now - breathAt;
            float reach;                                               // how far the front is from the mouth
            bool emitting = true;
            switch (breathState)
            {
                case Breath.Streaming:
                    reach = hold * Mathf.Clamp01(age / 0.35f);
                    if (age > 3f) { StopBreath(false); return; }       // safety: nobody ended it
                    break;
                case Breath.OnWard:
                    // The flames break over the ward and curl round its edge (WardFlames); the stream behind them stays
                    // at the hold and fades, so the middle third of the screen clears (8.5).
                    reach = hold;
                    if (now - breathWardAt > 0.8f || FireClipEnded()) { StopBreath(false); return; }
                    WardFlames(now);
                    break;
                case Breath.Turning:
                {
                    float u = Mathf.Clamp01((now - breathTurnAt) / turnBackSeconds);
                    reach = hold * (1f - u * u);
                    emitting = false;
                    if (u >= 1f)
                    {
                        StopBreath(false);
                        Choke();
                        return;
                    }
                    break;
                }
                default:
                    reach = 0f;
                    emitting = false;
                    break;
            }
            breathFrontPos = mouth + dir * reach;

            // ---- the flames: volume and turbulence round the ribbons (dim at birth: the ribbons are the hot root)
            float wardFade = breathState == Breath.OnWard ? Mathf.Clamp01(1f - (now - breathWardAt) / 0.5f) : 1f;
            if (breath != null)
            {
                if (emitting)
                {
                    float speed = Mathf.Max(4f, hold / breathSeconds);
                    float life = Mathf.Max(0.05f, reach / speed);
                    breathCarry += dt * breathRate * (breathState == Breath.OnWard ? 0.4f : 1f);
                    while (breathCarry >= 1f)
                    {
                        breathCarry -= 1f;
                        Vector3 jitter = Random.insideUnitSphere;
                        // Perspective piles the far half of the stream into a small patch of the screen: a share of the
                        // flames starts part-way down it (bigger and brighter, living only the rest of the way, since
                        // their colour and size curves start again at birth), so its near half, where it pours at the
                        // player, is as full as its root.
                        float along = Random.value < 0.5f ? Random.Range(0.4f, 0.9f) : 0f;
                        float from = reach * along + Random.Range(0f, 0.4f);
                        emitParams.position = mouth + dir * from + jitter * (0.12f + 0.5f * along);
                        emitParams.velocity = (dir + jitter * 0.12f).normalized * (speed * Random.Range(0.85f, 1f));      // a cone of about 7 degrees
                        float heat = Random.value;
                        // Additive flames: dimmer than white so the overlapping stream stays orange.
                        emitParams.startColor = Color.Lerp(new Color(1f, 0.4f, 0.1f), new Color(1f, 0.72f, 0.38f), heat * 0.6f) * (Random.Range(0.35f, 0.6f) * (1f + 1.6f * along));
                        emitParams.startSize = Random.Range(0.75f, 1.2f) * (1f + 1.8f * along);
                        emitParams.startLifetime = Mathf.Max(0.03f, (reach - from) / speed) * Random.Range(0.88f, 1f);    // gone at the front: never nearer than the hold
                        emitParams.rotation = Random.Range(0f, 360f);
                        breath.Emit(emitParams, 1);
                    }
                    // Streaks of fire racing down the stream (the arena's sparks: tiny, stretched by their speed).
                    FxLibrary sparks = FxLibrary.Instance;
                    streakCarry += dt * 50f;
                    if (sparks != null && streakCarry >= 1f)
                    {
                        int n = (int)streakCarry;
                        streakCarry -= n;
                        sparks.Emit(sparks.sparks, n, mouth + dir * 0.3f, 0.2f, dir, 6f, speed * 0.9f, speed * 1.15f, new Color(1f, 0.62f, 0.25f), 0.04f, life * 0.9f);
                    }
                    // It is coming at the player (polish, 22 Nov): sparks fly off its front past the camera, toward the
                    // screen's edges, never through the middle (they leave at 25-45 degrees from the line of sight).
                    if (breathState == Breath.Streaming && reach >= hold * 0.8f && viewCamera != null && sparks != null && Random.value < dt * 18f)
                    {
                        Vector3 toCam = (viewCamera.position - breathFrontPos).normalized;
                        Vector3 side = Vector3.Cross(toCam, Vector3.up).normalized, lift = Vector3.Cross(side, toCam);
                        float a = Random.value * Mathf.PI * 2f, off = Random.Range(0.45f, 0.8f);
                        Vector3 outward = (side * Mathf.Cos(a) + lift * Mathf.Sin(a) * 0.6f) * off;
                        // Fire's orange-red, never the ward crackle's gold.
                        sparks.Emit(sparks.sparks, 2, breathFrontPos, 0.3f, (toCam + outward).normalized, 8f, 7f, 10f, new Color(1f, 0.5f, 0.2f), 0.04f, 0.4f);
                    }
                    // Where it holds, 1 m short of the ward, the flames spread out sideways as if against glass: faint.
                    if (breathState == Breath.Streaming && reach >= hold * 0.95f)
                    {
                        Vector3 side = Vector3.Cross(dir, Vector3.up).normalized, lift = Vector3.Cross(side, dir);
                        swirlCarry += dt * swirlRate;
                        while (swirlCarry >= 1f)
                        {
                            swirlCarry -= 1f;
                            float a = Random.value * Mathf.PI * 2f;
                            Vector3 out_ = side * Mathf.Cos(a) + lift * Mathf.Sin(a);
                            emitParams.position = breathFrontPos - dir * 0.3f + out_ * Random.Range(0.05f, 0.3f);
                            emitParams.velocity = out_ * Random.Range(1.4f, 2.6f) - dir * Random.Range(0.2f, 0.8f);
                            emitParams.startColor = new Color(1f, 0.5f, 0.18f) * Random.Range(0.25f, 0.42f);     // faint: a shimmer of curling flame
                            emitParams.startSize = Random.Range(1.1f, 1.7f);
                            emitParams.startLifetime = Random.Range(0.25f, 0.4f);
                            emitParams.rotation = Random.Range(0f, 360f);
                            breath.Emit(emitParams, 1);
                        }
                    }
                }
                else if (breathState == Breath.Turning)
                {
                    // The flames run back down the stream into the mouth.
                    int count = breath.GetParticles(breathBuffer);
                    float back = Mathf.Max(6f, hold / turnBackSeconds);
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 p = breathBuffer[i].position;
                        Vector3 to = mouth - p;
                        float d = to.magnitude;
                        breathBuffer[i].velocity = d > 0.01f ? to / d * back : Vector3.zero;
                        breathBuffer[i].remainingLifetime = Mathf.Min(breathBuffer[i].remainingLifetime + dt, d / back + 0.02f);
                    }
                    breath.SetParticles(breathBuffer, count);
                    FxLibrary fx = FxLibrary.Instance;
                    if (fx != null && Random.value < 0.6f) fx.Sparks(breathFrontPos, -dir, 25f, 2, shield.color, 3f, 7f, 0.025f, 0.35f);
                }
            }

            // ---- the ribbons: the stream's body and its hot core, from the jaws to the front, rippling as they pour
            float flicker = 0.9f + 0.1f * Mathf.PerlinNoise(now * 9f, 0.4f);
            Ribbon(breathFlame, mouth, dir, reach, now, breathWidth * flicker, wardFade, 0.03f);
            Ribbon(breathCore, mouth, dir, reach * (breathState == Breath.Turning ? 1f : 0.8f), now + 2.3f,
                   0.62f * (0.85f + 0.15f * Mathf.PerlinNoise(now * 23f, 1.4f)), wardFade, 0.018f);

            // ---- smoke curls off the stream's sides and rises: real fire, not a beam of light
            if (breathState == Breath.Streaming && reach >= hold * 0.6f && now - breathSmokeAt > 0.09f)
            {
                breathSmokeAt = now;
                FxLibrary fx = FxLibrary.Instance;
                if (fx != null)
                {
                    float t = Random.Range(0.3f, 0.8f);
                    Vector3 side = Vector3.Cross(dir, Vector3.up).normalized;
                    fx.Smoke(mouth + dir * (reach * t) + side * (Random.Range(-1f, 1f) * (0.3f + 0.7f * t)) + Vector3.up * 0.35f, 0.2f, 1, 0.8f + 0.8f * t, 1.6f, 0.9f);
                }
            }

            // ---- the faint shimmer where it holds
            if (breathFront != null && viewCamera != null)
            {
                bool show = breathState == Breath.Streaming && age > 0.3f;
                breathFront.enabled = show;
                if (show)
                {
                    Transform t = breathFront.transform;
                    t.position = breathFrontPos;
                    t.rotation = Quaternion.LookRotation(breathFrontPos - viewCamera.position) * Quaternion.Euler(0f, 0f, now * 40f);
                    float size = 1.1f + 0.15f * Mathf.Sin(now * 17f);
                    t.localScale = new Vector3(size, size, 1f);
                    block.Clear();
                    block.SetColor(ColorId, new Color(fireColor.r, fireColor.g * 0.7f, fireColor.b * 0.5f) * (0.22f + 0.08f * Mathf.PerlinNoise(now * 31f, 2f)));
                    breathFront.SetPropertyBlock(block);
                }
            }

            // ---- the light rides low in the stream, so the paving glows under it; the mouth's glow is its root
            if (fireLight != null)
            {
                fireLight.enabled = true;
                fireLight.color = fireColor;
                Vector3 at = Vector3.Lerp(mouth, breathFrontPos, 0.4f);
                at.y = Mathf.Lerp(at.y, floorY + 1.4f, 0.5f);
                fireLight.transform.position = at;
                fireLight.range = 13f;
                fireLight.intensity = breathLight * (breathState == Breath.Turning ? 0.55f : 1f) * (0.82f + 0.18f * Mathf.PerlinNoise(now * 13f, 0.3f));
            }
            if (mouthGlow != null && viewCamera != null)
            {
                mouthGlow.enabled = true;
                Transform t = mouthGlow.transform;
                t.position = mouth + (viewCamera.position - mouth).normalized * 0.25f;
                t.rotation = Quaternion.LookRotation(t.position - viewCamera.position);
                float size = 0.9f * (0.9f + 0.1f * Mathf.Sin(now * 29f));
                t.localScale = new Vector3(size, size, 1f);
                block.Clear();
                block.SetColor(ColorId, new Color(fireColor.r, fireColor.g * 0.85f, fireColor.b, 1f) * 2.6f);
                mouthGlow.SetPropertyBlock(block);
            }
            // The heat: more contrast and a dark rim while it pours (the arena's Charge look), not while it turns back.
            if (PostPulse.Instance != null && breathState != Breath.Turning) PostPulse.Instance.Hold(PostBeat.Charge, 0.4f * wardFade + 0.15f);
            float near = viewCamera != null ? Mathf.Clamp01(1.3f - Vector3.Distance(viewCamera.position, breathFrontPos) / 6f) : 0.5f;
            QuestAudio.Hold(QuestLoop.BreathRoar, breathState == Breath.Turning ? 0.3f : 0.6f + 0.35f * near, breathState == Breath.Turning ? 1.25f : 1f);
        }

        /// <summary>
        /// One of the breath's ribbons from 'from' along 'dir' for 'reach' metres, rippling ('ripple' x reach at the
        /// front), 'width' at the front (its curve narrows it toward the jaws), its brightness times 'fade'.
        /// </summary>
        private void Ribbon(LineRenderer line, Vector3 from, Vector3 dir, float reach, float now, float width, float fade, float ripple)
        {
            if (line == null) return;
            bool show = reach > 0.2f && fade > 0.01f && breathState != Breath.None;
            if (line.enabled != show) line.enabled = show;
            if (!show) return;
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            side = side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.right;
            Vector3 lift = Vector3.Cross(side, dir);
            int n = line.positionCount;
            for (int i = 0; i < n; i++)
            {
                float t = n > 1 ? i / (float)(n - 1) : 0f;
                float wave = ripple * reach * t;
                Vector3 offset = side * (Mathf.Sin(now * 6.3f + i * 1.7f) * wave) + lift * (Mathf.Sin(now * 4.7f + i * 1.1f) * wave * 0.6f);
                line.SetPosition(i, from + dir * (reach * t) + offset);
            }
            line.widthMultiplier = width;
            if (fade < 0.999f)
            {
                Color tint = line.sharedMaterial != null ? line.sharedMaterial.GetColor(ColorId) : Color.white;
                block.Clear();
                block.SetColor(ColorId, new Color(tint.r * fade, tint.g * fade, tint.b * fade, tint.a));
                line.SetPropertyBlock(block);
            }
            else if (line.HasPropertyBlock()) line.SetPropertyBlock(null);
        }

        /// <summary>FireBreath has passed fireTo (measured on the clip); false when the Animator cannot say.</summary>
        private bool FireClipEnded()
        {
            if (active == null || active.animator == null || !active.animator.isActiveAndEnabled) return false;
            AnimatorStateInfo info = active.animator.GetCurrentAnimatorStateInfo(0);
            // Every second breath plays the mirrored FireBreathB (same length and key times): measure the clip that plays.
            string breathClip = info.IsName("FireBreath") ? "FireBreath" : info.IsName("FireBreathB") ? "FireBreathB" : null;
            if (breathClip == null) return false;
            float fireTo = BossTimes != null ? BossTimes.breathFireTo : 3.2f;
            return info.normalizedTime * ClipSeconds(breathClip) >= fireTo;
        }

        // The unanswered flames on the ward: they spread out along it and curl round its edge, toward the player,
        // on a ring outside the middle third of the screen (2.4, 8.5).
        private void WardFlames(float now)
        {
            if (breath == null || viewCamera == null) return;
            float metres = (fireRow != null ? fireRow.wardMetres : 1.5f) * 0.95f;
            float fov = viewCam != null ? viewCam.fieldOfView : 58f, aspect = viewCam != null ? viewCam.aspect : 16f / 9f;
            float halfH = metres * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), halfW = halfH * aspect;
            Vector3 centre = viewCamera.position + viewCamera.forward * metres;
            Vector3 right = viewCamera.right, up = viewCamera.up, back = -viewCamera.forward;
            for (int i = 0; i < 5; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                float r = Random.Range(0.72f, 0.95f);                          // of the half screen: well outside the middle third
                Vector3 radial = right * Mathf.Cos(a) + up * Mathf.Sin(a);
                Vector3 tangent = right * -Mathf.Sin(a) + up * Mathf.Cos(a);
                emitParams.position = centre + right * (Mathf.Cos(a) * halfW * r) + up * (Mathf.Sin(a) * halfH * r);
                emitParams.velocity = radial * Random.Range(1.5f, 3f) + tangent * Random.Range(-1.6f, 1.6f) + back * Random.Range(0.4f, 1.2f);
                emitParams.startColor = Color.Lerp(fireColor, new Color(1f, 0.8f, 0.45f), Random.value * 0.5f);
                emitParams.startSize = Random.Range(0.35f, 0.6f);
                emitParams.startLifetime = Random.Range(0.25f, 0.4f);
                emitParams.rotation = Random.Range(0f, 360f);
                breath.Emit(emitParams, 1);
            }
        }

        // ---------------------------------------------------------------- the plates

        /// <summary>
        /// The group of plates a plate step shatters (phase 3): the armour row's plate steps (no attack) in order, each
        /// one share of the model's plates (ArmourPlate_01 .. N in their order); the last takes what is left.
        /// </summary>
        private int PlateGroupOfStep(QuestStageEntry stageRow, int step)
        {
            if (stageRow == null || stageRow.steps == null) return -1;
            int group = 0;
            for (int i = 0; i < step && i < stageRow.steps.Length; i++)
                if (stageRow.steps[i] != null && stageRow.steps[i].attack == QuestAttackKind.None) group++;
            return group;
        }

        /// <summary>How many plate steps the armour has (the groups the plates are split into).</summary>
        private int PlateGroups
        {
            get
            {
                int n = 0;
                if (armourRow != null && armourRow.steps != null)
                    foreach (QuestStepEntry e in armourRow.steps) if (e != null && e.attack == QuestAttackKind.None) n++;
                return Mathf.Max(1, n);
            }
        }

        /// <summary>The group of the model's plate 'i' of 'count' (a plain rule: equal shares in order).</summary>
        public static int PlateGroup(int i, int count, int groups) => Mathf.Clamp(i * Mathf.Max(1, groups) / Mathf.Max(1, count), 0, Mathf.Max(1, groups) - 1);

        /// <summary>The plates still on that a group's cast shatters ('group' -1: every plate still on, the operator's skip of the last).</summary>
        private bool InShatter(int i, int count)
        {
            if (plateGone[i]) return false;
            return shatterGroup < 0 || PlateGroup(i, count, PlateGroups) == shatterGroup;
        }

        private void BeginShatter(Vector3 aim, int group = -1)
        {
            if (active == null || active.plates.Length == 0) return;
            float now = Time.unscaledTime;
            if (shatterAt > 0f && now - shatterAt < 0.62f) return;     // one shatter at a time
            shatterAt = now;
            shatterGroup = group >= PlateGroups - 1 ? -1 : group;      // the last plates: whatever is still on
            Transform chest = active.chest != null ? active.chest : active.transform;
            if (aim == Vector3.zero) aim = chest.position;
            crackAimLocal = chest.InverseTransformPoint(aim);
            // The plates in the order the cracks reach them: nearest the aim point first, then each next nearest.
            int count = Mathf.Min(active.plates.Length, plateOrder.Length);
            plateCount = 0;
            for (int i = 0; i < count; i++) if (InShatter(i, active.plates.Length)) plateOrder[plateCount++] = i;
            for (int i = 1; i < plateCount; i++)
            {
                int key = plateOrder[i];
                float d = PlateDistance(key, aim);
                int j = i - 1;
                while (j >= 0 && PlateDistance(plateOrder[j], aim) > d) { plateOrder[j + 1] = plateOrder[j]; j--; }
                plateOrder[j + 1] = key;
            }
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                fx.Star(aim, disintegration.Scaled(1.2f), 0.2f, 1.4f, 0.25f, 60f);
                fx.Sparks(aim, viewCamera != null ? (viewCamera.position - aim).normalized : Vector3.back, 70f, 16, violet, 2f, 5f, 0.03f, 0.5f);
            }
            QuestAudio.Play(QuestSfx.Shatter, aim, 0.35f, 1.35f);
            QuestAudio.Play(QuestSfx.PlatesShatter, aim, 1f, 1f, 0.55f);
        }

        private float PlateDistance(int i, Vector3 at)
        {
            Renderer r = active.plates[i];
            return r != null ? Vector3.Distance(r.transform.position, at) : float.MaxValue;
        }

        private void PlatesFlare()
        {
            platesFlared = true;
            plateFlareAt = Time.unscaledTime;
            FxLibrary fx = FxLibrary.Instance;
            Vector3 chest = Chest();
            if (fx != null && active != null)
            {
                for (int i = 0; i < active.plates.Length; i++)
                {
                    Renderer plate = active.plates[i];
                    if (plate == null || (i < plateGone.Length && plateGone[i])) continue;
                    fx.Glow(plate.transform.position, disintegration.Scaled(0.7f), 0.3f, 1.2f, 0.5f);
                }
                Vector3 toward = viewCamera != null ? (viewCamera.position - chest).normalized : Vector3.back;
                fx.Glow(chest + toward * 0.3f, disintegration.Scaled(0.8f), 0.8f, 3.4f, 0.6f);
                fx.AirRing(chest + toward * 0.3f, disintegration.Scaled(0.5f), 0.6f, 3.2f, 0.5f);
                fx.Shards(chest, 0.7f, toward, 80f, 16, violet, 1.4f, 0.18f, 1.0f);
                fx.lights.Flash(chest + toward * 0.8f, violet, 4f, 7f, 0.6f);
            }
            QuestAudio.Play(QuestSfx.PlatesFlare, chest, 0.9f);
        }

        /// <summary>The cracks have run: the group's plates are hidden and their obsidian shards fly (every plate when the last go).</summary>
        private void Shatter()
        {
            if (active == null) return;
            Transform chest = active.chest != null ? active.chest : active.transform;
            Vector3 toward = viewCamera != null ? Vector3.ProjectOnPlane(viewCamera.position - chest.position, Vector3.up).normalized : Vector3.back;
            int next = 0;
            for (int k = 0; k < shardLive.Length; k++) if (shardLive[k]) next = k + 1;     // the earlier groups' shards keep falling
            if (next >= shards.Length) next = 0;
            int count = active.plates.Length, gone = 0;
            for (int i = 0; i < count; i++)
            {
                Renderer plate = active.plates[i];
                if (plate == null || i >= plateGone.Length) continue;
                if (InShatter(i, count))
                {
                    Vector3 at = plate.transform.position;
                    plate.enabled = false;                                  // its ArmourPlate renderer hidden; nothing else changes
                    plateGone[i] = true;
                    for (int k = 0; k < 3; k++, next = (next + 1) % Mathf.Max(1, shards.Length))
                    {
                        if (shards.Length == 0) break;
                        shardLive[next] = true;
                        shardLand[next] = -1f;
                        shardSize[next] = Random.Range(0.32f, 0.5f);
                        shardPos[next] = at + Random.insideUnitSphere * 0.15f;
                        Vector3 out_ = (at - chest.position).normalized;
                        shardVel[next] = out_ * Random.Range(1.5f, 3f) + toward * Random.Range(1.5f, 3f) + Vector3.up * Random.Range(1.5f, 3.5f) + Random.insideUnitSphere;
                        shardSpin[next] = Random.onUnitSphere * Random.Range(200f, 600f);
                        Transform s = shards[next];
                        s.position = shardPos[next];
                        s.rotation = Random.rotation;
                        s.localScale = Vector3.one * shardSize[next];
                        s.gameObject.SetActive(true);
                    }
                }
                if (plateGone[i]) gone++;
            }
            platesHidden = gone >= count;
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                fx.Glow(chest.position + toward * 0.4f, disintegration.Scaled(1.2f), 0.8f, 4.6f, 0.45f);
                fx.Star(chest.position + toward * 0.5f, disintegration.Scaled(1.4f), 0.4f, 3.2f, 0.3f, 45f);
                fx.AirRing(chest.position + toward * 0.4f, disintegration.Scaled(0.7f), 0.8f, 4.5f, 0.45f);
                fx.Shards(chest.position, 0.7f, toward, 85f, platesHidden ? 40 : 18, violet, 3.5f, 0.24f, 1.2f);
                fx.Debris(chest.position, toward + Vector3.up * 0.5f, 70f, platesHidden ? 30 : 14, new Color(0.17f, 0.14f, 0.25f), 2f, 6f, 0.07f, 1.8f);
                fx.Sparks(chest.position, toward, 80f, 30, violet, 2f, 7f, 0.035f, 0.7f);
                fx.lights.Flash(chest.position + toward * 0.8f, violet, 6f, 8f, 0.5f);
            }
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.01f, 0.05f, 0.25f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.3f);
            if (plateCracks != null) plateCracks.enabled = false;
            shatterGroup = -1;
            plateCount = 0;
        }

        /// <summary>A fight phase after the armour in story order (QuestFightPlan.Stages: the dive, the rage, the portcullis).</summary>
        public static bool AfterArmour(QuestStage stage) =>
            System.Array.IndexOf(QuestFightPlan.Stages, stage) > System.Array.IndexOf(QuestFightPlan.Stages, QuestStage.DragonArmour);

        private bool AnyPlateOn(Renderer[] p)
        {
            for (int i = 0; i < p.Length && i < plateGone.Length; i++) if (p[i] != null && !plateGone[i]) return true;
            return false;
        }

        private void UpdatePlates(float now)
        {
            if (active == null || active.placeholder || activeKind != Boss) return;
            Renderer[] plates = active.plates;
            for (int i = 0; i < plates.Length && i < plateGone.Length; i++)
                if (plateGone[i] && plates[i] != null && plates[i].enabled) plates[i].enabled = false;
            if (platesHidden) return;
            bool phase = events != null && events.Stage == QuestStage.DragonArmour;
            if (shatterFallbackAt > 0f && now >= shatterFallbackAt)
            {
                // A plate's hit without its cast (the operator's skip): the live plate step's group, or every plate left at the phase's end.
                shatterFallbackAt = -1f;
                // The phase's end (its last plate, or the operator's skip of the whole phase, even while a slash was live).
                bool phaseEnds = fight != null && fight.FightStage == QuestStage.DragonArmour && fight.PhaseOver;
                if (now - shatterAt > 0.3f) BeginShatter(Vector3.zero, phaseEnds ? -1 : PlateGroupOfStep(armourRow, events.Step));
            }
            // Safety: the armour is over (its end played, or a later fight phase began without it because the operator's
            // Enter in the reaction cancelled a pending last answer, or a skip's shatter came while a plate's own still ran)
            // but plates are still on and no shatter runs: every plate left falls. Never fires in a normal run (platesHidden).
            // A later phase is any the fight plan plays after the armour (the portcullis too, when the dive and the rage are off).
            bool armourOver = fight != null && platesFlared &&
                ((fight.FightStage == QuestStage.DragonArmour && fight.PhaseOver) || AfterArmour(fight.FightStage));
            if (armourOver && plateCount == 0 && shatterFallbackAt < 0f && now - shatterAt >= 0.62f && AnyPlateOn(plates))
                BeginShatter(Vector3.zero, -1);
            if (phase && !platesFlared && state != QuestDragonState.Stunned && state != QuestDragonState.Hidden) PlatesFlare();
            float aimed = chestTarget != null ? Mathf.Max(targetGlow != null ? targetGlow.Level(chestTarget) : 0f, ChestHighlight()) : 0f;
            float shatterAge = shatterAt > 0f && plateCount > 0 ? now - shatterAt : -1f;
            bool plateLive = phase && AttackNow == QuestAttackKind.None;
            for (int i = 0; i < plates.Length && i < plateApplied.Length; i++)
            {
                Renderer plate = plates[i];
                if (plate == null || plateGone[i]) continue;
                float level01 = plateRest;
                if (phase || shatterAge >= 0f)
                {
                    // Pulsing while the phase is live: a slow heartbeat of violet, brighter where the wand points; between
                    // the plates (a slash) dimmer.
                    float beat = 0.5f + 0.5f * Mathf.Sin(now * 3.1f - i * 0.5f);
                    level01 = Mathf.Lerp(1.6f, platePulse, beat) * (plateLive ? 1f : 0.55f) + 3f * Mathf.Clamp01(aimed);
                    if (platesFlared) level01 += 8f * Mathf.Exp(-(now - plateFlareAt) * 2f);
                }
                if (shatterAge >= 0f)
                {
                    int rank = System.Array.IndexOf(plateOrder, i, 0, plateCount);
                    float reach = rank >= 0 ? shatterAge - rank * 0.09f : -1f;
                    if (reach >= 0f)
                    {
                        level01 = 9f + 3f * Mathf.PerlinNoise(now * 40f, i);     // the crack has reached it
                        if (reach < Time.unscaledDeltaTime + 0.001f)
                        {
                            FxLibrary fx = FxLibrary.Instance;
                            if (fx != null) fx.Glow(plate.transform.position, disintegration.Scaled(0.9f), 0.15f, 0.9f, 0.25f);
                        }
                    }
                }
                if (Mathf.Abs(level01 - plateApplied[i]) < 0.02f) continue;
                plateApplied[i] = level01;
                plate.GetPropertyBlock(block);
                block.SetColor(EmissionId, new Color(plateTint.r * level01, plateTint.g * level01, plateTint.b * level01, 1f));
                plate.SetPropertyBlock(block);
            }
            if (shatterAge >= 0.62f) { Shatter(); return; }
            UpdateCracks(now);
        }

        /// <summary>The highest aim highlight on any of the boss's chest targets (the armour's step targets).</summary>
        private float ChestHighlight()
        {
            float h = 0f;
            foreach (QuestTarget t in level.TargetsFor(QuestStage.DragonArmour))
                if (t != null && t.id == QuestNames.DragonChest) h = Mathf.Max(h, t.Highlight);
            return h;
        }

        /// <summary>The live dive's head target (the dive's, or the rage's): the eyes are the target.</summary>
        private QuestTarget DiveHead()
        {
            if (events == null) return headTarget;
            QuestTarget t = level.TargetFor(events.Stage, events.Step);
            return t != null && t.id == QuestNames.DragonHead ? t : headTarget;
        }

        // The cracks: one jagged line from the aim point through the plates in order, drawn on as it runs (0.55 s).
        private void UpdateCracks(float now)
        {
            if (plateCracks == null || shatterAt < 0f || platesHidden || active == null) return;
            if (plateCount <= 0) { if (plateCracks.enabled) plateCracks.enabled = false; return; }
            Transform chest = active.chest != null ? active.chest : active.transform;
            int points = 0;
            Vector3 lift = viewCamera != null ? (viewCamera.position - chest.position).normalized * 0.14f : Vector3.zero;   // in front of the plates
            crackPoints[points++] = chest.TransformPoint(crackAimLocal) + lift;
            for (int r = 0; r < plateCount && points + 2 <= crackPoints.Length; r++)
            {
                Renderer plate = active.plates[plateOrder[r]];
                if (plate == null) continue;
                Vector3 to = plate.transform.position + lift;
                Vector3 from = crackPoints[points - 1];
                crackPoints[points] = Vector3.Lerp(from, to, 0.5f) + chest.TransformVector(crackJitter[points]);
                points++;
                crackPoints[points++] = to;
            }
            float age = now - shatterAt;
            int shown = Mathf.Clamp(1 + Mathf.CeilToInt((points - 1) * Mathf.Clamp01(age / 0.55f)), 2, points);
            plateCracks.enabled = true;
            plateCracks.positionCount = shown;
            for (int i = 0; i < shown; i++) plateCracks.SetPosition(i, crackPoints[i]);
            float flicker = 0.8f + 0.2f * Mathf.PerlinNoise(now * 50f, 1.3f);
            Color c = (Color)disintegration.Scaled(2.4f) * flicker;
            plateCracks.startColor = c;
            plateCracks.endColor = Color.Lerp(c, Color.white * 4f, 0.35f);
            plateCracks.widthMultiplier = 0.16f;          // about 6 px at 12.5 m: a glowing fracture, not a hair
        }

        // ---------------------------------------------------------------- the eyes

        private Vector3 EyePosition(int i)
        {
            if (active == null) return Feet();
            Transform socket = i == 0 ? (active.eyeL != null ? active.eyeL : active.head) : (active.eyeR != null ? active.eyeR : active.head);
            return socket != null ? socket.position : Mouth();
        }

        private void EyeFlare()
        {
            eyeFlarePending = false;
            eyeFlareAt = Time.unscaledTime;
            FxLibrary fx = FxLibrary.Instance;
            Vector3 head = active != null && active.head != null ? active.head.position : Mouth();
            if (fx != null)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector3 eye = EyePosition(i);
                    fx.Star(eye, ignite.Scaled(1.4f), 0.4f, 3.4f, 0.45f, 90f);
                    fx.Glow(eye, ignite.Scaled(0.9f), 0.5f, 2.8f, 0.6f);
                    fx.Sparks(eye, viewCamera != null ? (viewCamera.position - eye).normalized : Vector3.back, 90f, 24, ignite.color, 2f, 7f, 0.05f, 0.7f);
                }
                fx.AirRing(head, ignite.Scaled(0.6f), 0.5f, 4.5f, 0.45f);
                fx.lights.Flash(head, ignite.color, 10f, 14f, 0.6f);
            }
            // A flash that blinds: the whole view flares in its colour for a moment (milder with -arena-reduce-flash).
            if (PostPulse.Instance != null)
            {
                if (ArenaCommandLine.ReduceFlash) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.01f, 0.08f, 0.3f);
                else PostPulse.Instance.Pulse(PostBeat.LightningFlash, 0.02f, 0.06f, 0.45f);
            }
            QuestAudio.Play(QuestSfx.EyeFlare, head, 1f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.2f);
        }

        // The boss's burning eyes: ember glows on EyeL/EyeR, the brightest spots on it; brighter in the dive's bank and
        // where the wand points at the head; a flare when Ignite strikes them; blinded and guttering after; out first
        // when it dies.
        private void BossEyes(float now)
        {
            if (viewCamera == null) return;
            float k = 1f;
            if (deathAt > 0f && (state == QuestDragonState.Dying || dead)) k = Mathf.Clamp01(1f - (now - deathAt) / 0.7f) * (0.7f + 0.3f * Mathf.PerlinNoise(now * 30f, 0.2f));
            float flare = now - eyeFlareAt < 1.2f ? 4f * Mathf.Exp(-(now - eyeFlareAt) * 3f) : 0f;
            bool blinded = eyeFlareAt > 0f && now - eyeFlareAt > 0.3f && deathAt < 0f;
            QuestTarget head = DiveHead();
            float aimed = head != null && AttackNow == QuestAttackKind.Dive ? Mathf.Max(targetGlow != null ? targetGlow.Level(head) : 0f, head.Highlight) : 0f;
            float bank = now - diveWindUpAt < 1.6f ? 1.5f : 0f;
            float glint = now - glintAt < 0.8f ? 2.5f * Mathf.Exp(-(now - glintAt) * 4f) : 0f;     // the dive's answer window opens
            // The eye line on the screen: the cards are stretched along it, so the eyes read as hot slits, not lamps.
            Vector3 line = EyePosition(1) - EyePosition(0);
            for (int i = 0; i < placeholderEyes.Length && i < 2; i++)
            {
                Renderer eye = placeholderEyes[i];
                if (eye == null) continue;
                bool show = k > 0.01f && state != QuestDragonState.Hidden;
                if (eye.enabled != show) eye.enabled = show;
                if (!show) continue;
                Vector3 at = EyePosition(i);
                Transform t = eye.transform;
                t.position = at + (viewCamera.position - at).normalized * 0.06f;
                Vector3 forward = t.position - viewCamera.position;
                Vector3 up = Vector3.Cross(forward, line);
                t.rotation = up.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, up) : Quaternion.LookRotation(forward);
                float size = (0.2f + 0.1f * bank + 0.22f * Mathf.Min(flare + glint, 2f)) * (0.95f + 0.05f * Mathf.Sin(now * 2.3f + i));
                // In the dive the eyes are the target ("thrust light into its eyes"): two burning points that never
                // shrink below about 1.6 % of the screen's height, however high it circles.
                bool hunting = AttackNow == QuestAttackKind.Dive && now - eyeFlareAt > 1.5f &&
                               (state == QuestDragonState.Circling || state == QuestDragonState.WindUp || state == QuestDragonState.Diving || state == QuestDragonState.PullingUp);
                if (hunting) size = Mathf.Max(size, Vector3.Distance(viewCamera.position, at) * 0.018f);
                // A slit (wide and low) on the ground; rounder while it hunts, so the target stays a clear point.
                float slit = hunting ? 0.75f : 0.42f;
                t.localScale = new Vector3(size * 1.45f, size * 1.45f * slit, 1f);
                float glow = (1.5f + bank + (hunting ? 1.4f : 0f) + 1.2f * aimed + glint) * (blinded ? 0.55f + 0.45f * Mathf.PerlinNoise(now * 9f, i * 3f) : 1f) + flare;
                block.Clear();
                Color c = flare > 0.3f ? Color.Lerp(eyeColor, ignite.color, 0.75f) : eyeColor;
                block.SetColor(ColorId, c * glow * k);
                eye.SetPropertyBlock(block);
            }
        }

        // ---------------------------------------------------------------- the body's emission

        /// <summary>The boss's emission (times the rest of 3) by state; false: the shared rules apply (breathing, the wind-up's rise).</summary>
        private bool BossBodyLevel(float now, out float level01)
        {
            level01 = 1f;
            if (dead) { level01 = 0f; return true; }
            if (state == QuestDragonState.Dying && deathAt > 0f)
            {
                // The grate's blow flares the fire inside it once (2.4 at the slam, down to 1.5 by 0.5 s), then the
                // fissures go out last: from 1.0 s until the clip lies still (deathStillFrom). Polish, 22 Nov: brighter
                // before, so the going out reads from station 9, which sees its back.
                float still = BossTimes != null ? BossTimes.deathStillFrom : 3.1f;
                float since = now - deathAt;
                float start = since < 0.5f ? Mathf.Lerp(2.4f, 1.5f, since / 0.5f) : 1.5f;
                level01 = Mathf.Lerp(start, 0f, Mathf.Clamp01((since - 1f) / Mathf.Max(0.3f, still - 1f)));
                level01 *= 0.85f + 0.15f * Mathf.PerlinNoise(now * 11f, 4f);
                return true;
            }
            if (state == QuestDragonState.Pinned) { level01 = 0.75f + 1.45f * heaveK; return true; }
            if (state == QuestDragonState.Stunned || now - chokeAt < 1f)
            {
                level01 = 0.35f + 0.35f * Mathf.PerlinNoise(now * 17f, 0.9f);       // 1-2 at the rest of 3, flickering
                return true;
            }
            if (breathState == Breath.Streaming || breathState == Breath.OnWard) { level01 = 1.8f; return true; }
            // The dive: its fire burns up as it comes at the player (the eyes too, BossEyes).
            if (state == QuestDragonState.Diving) { level01 = 1.3f + 0.12f * Mathf.Sin(now * 9f); return true; }
            if (windUpAt >= 0f) { level01 = 1f + (1f - Mathf.Exp(-(now - windUpAt) / 0.45f)); return true; }
            if (now - shatterAt < 0.9f && shatterAt > 0f) { level01 = 1.6f; return true; }   // the furnace heart flares bare
            // Badly hurt (phase 3): its fissures flicker.
            if (fight != null && fight.Health > 0f && fight.Health < 0.3f)
            {
                level01 = (0.92f + 0.17f * Mathf.Sin(now * 1.3f)) * (0.65f + 0.5f * Mathf.PerlinNoise(now * 6f, 0.3f));
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- clips: landing, roar, take-off, wings, crash

        /// <summary>
        /// The boss flap-hops between its stand marks in a rest (polish, 23 Nov: QuestDragon.Hopping; its state stays
        /// Idle, as no landing or take-off of the fight's is in Idle): its take-off and touchdown kick up a little dust,
        /// not the landing's wave, debris and crash.
        /// </summary>
        private bool BossHops => (fight != null && fight.Hopping) || state == QuestDragonState.Idle;

        private void BossTouchdown(Vector3 feet, bool hop)
        {
            if (hop)
            {
                DustRing(feet, 1.8f, 12, 2.6f, 1.8f, 3f, 1.6f);
                QuestAudio.Play(QuestSfx.WingGust, feet, 0.5f, 0.9f);
                return;
            }
            Vector3 toward = viewCamera != null ? Vector3.ProjectOnPlane(viewCamera.position - feet, Vector3.up).normalized : Vector3.back;
            DustRing(feet, 2.2f, 30, 4.2f, 2.6f, 4.8f, 2.6f);
            // The wave of its landing: a low ring of dust racing out over the paving, toward the player too.
            for (int i = 0; i < 18; i++)
            {
                float a = (i + Random.value * 0.7f) / 18f * Mathf.PI * 2f;
                Vector3 out_ = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                EmitDust(new Vector3(feet.x, floorY + 0.25f, feet.z) + out_ * Random.Range(3.5f, 4.5f), out_ * Random.Range(6f, 9f) + Vector3.up * Random.Range(0.1f, 0.4f),
                         Random.Range(1.8f, 3f), Random.Range(1.6f, 2.2f));
            }
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null) fx.Debris(feet + Vector3.up * 0.3f, Vector3.up + toward * 0.3f, 70f, 36, new Color(0.3f, 0.28f, 0.27f), 2f, 6f, 0.09f, 1.4f);
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.01f, 0.04f, 0.3f);      // the weight of it
            QuestAudio.Play(QuestSfx.WingGust, feet, 0.9f, 0.85f);
            QuestAudio.Play(QuestSfx.Crash, feet, 0.45f, 1.5f);
        }

        private void BossRoars(Vector3 head)
        {
            // The slash (phase 3): it roars short and sharp as it slashes, no gust.
            if (AttackNow == QuestAttackKind.Swipe && (state == QuestDragonState.WindUp || state == QuestDragonState.Attacking))
            {
                QuestAudio.Play(QuestSfx.BossRoar, head, 0.7f, 1.2f);
                QuestAudio.Play(QuestSfx.Screech, head, 0.5f, 0.7f);
                if (CameraFeedback.Instance != null) CameraFeedback.Instance.Rumble(0.15f, 0.8f);
                return;
            }
            // In the armour phase it snaps and snarls (the Roar clip from part-way, in Idle): a snarl, not a roar.
            if (state == QuestDragonState.Idle && events != null && events.Stage == QuestStage.DragonArmour)
            {
                QuestAudio.Play(QuestSfx.Screech, head, 0.55f, 0.5f);
                return;
            }
            // The shriek: the rage after the last plates, or the hit before any phase's take-off from the ground (the next
            // phase the fight plan plays needs it in the air: QuestDragon.Exit.cs, Raging after its phase is over).
            bool shriek = (events != null && events.Stage == QuestStage.DragonArmour && shatterAt > 0f) ||
                          (fight != null && fight.PhaseOver && state == QuestDragonState.Raging);
            QuestAudio.Play(QuestSfx.BossRoar, head, 1f, shriek ? 1.18f : 1f);
            if (shriek) QuestAudio.Play(QuestSfx.Screech, head, 0.7f, 0.6f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.Rumble(0.3f, 1.7f);
            // The fire inside shows as it roars: its jaws light up and embers and sparks fly out with the roar.
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                Vector3 mouth = Mouth();
                Vector3 out_ = viewCamera != null ? (viewCamera.position - mouth).normalized : Vector3.back;
                fx.Glow(mouth + out_ * 0.3f, new Vector4(fireColor.r, fireColor.g * 0.8f, fireColor.b, 1f) * 4f, 0.4f, 1.6f, 0.7f);
                fx.Embers(mouth, 0.3f, 18, fireColor, 1.4f, 0.06f, 1.6f);
                fx.Sparks(mouth, out_ + Vector3.up * 0.4f, 35f, 16, new Color(1f, 0.6f, 0.25f), 3f, 7f, 0.05f, 0.6f);
            }
            // The roar's gust: dust driven over the yard toward the player.
            Vector3 feet = Feet();
            Vector3 toward = viewCamera != null ? Vector3.ProjectOnPlane(viewCamera.position - feet, Vector3.up).normalized : Vector3.back;
            for (int i = 0; i < 10; i++)
                EmitDust(feet + toward * Random.Range(2f, 5f) + Vector3.Cross(Vector3.up, toward) * Random.Range(-4f, 4f) + Vector3.up * 0.4f,
                         toward * Random.Range(2.5f, 5f) + Vector3.up * Random.Range(0.2f, 0.8f), Random.Range(1.8f, 3.2f), Random.Range(1.6f, 2.6f));
        }

        private void BossPushOff(Vector3 feet, bool hop)
        {
            if (hop)
            {
                DustRing(feet, 1.8f, 10, 2.4f, 1.6f, 2.8f, 1.4f);
                QuestAudio.Play(QuestSfx.WingGust, feet, 0.6f, 0.95f);
                return;
            }
            DustRing(feet, 2.5f, 22, 4f, 2.2f, 4f, 2f);
            QuestAudio.Play(QuestSfx.WingGust, feet, 1f, 0.9f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.18f);
        }

        private void BossWingbeat()
        {
            Vector3 at = Feet();
            float near = viewCamera != null ? Mathf.Clamp01(1.4f - Vector3.Distance(viewCamera.position, at) / 25f) : 0.6f;
            QuestAudio.Play(QuestSfx.WingGust, at, 0.45f + 0.5f * near, 0.95f);
            // Low enough over the yard, each downstroke stirs the dust under it.
            if (at.y - floorY < 16f) DustRing(new Vector3(at.x, floorY + 0.2f, at.z), 3f, 6, 2.5f, 2.5f, 3.5f, 1.8f);
        }

        private void PullUpGust()
        {
            Vector3 at = Feet();
            Vector3 ground = new Vector3(at.x, floorY + 0.2f, at.z);
            DustRing(ground, 3f, 16, 4f, 2.5f, 4f, 2f);
            QuestAudio.Play(QuestSfx.WingGust, at, 1f, 0.85f);
            QuestAudio.Play(QuestSfx.BossRoar, active != null && active.head != null ? active.head.position : at, 0.85f, 1.08f);
            // It roars in the player's face as it pulls up: the fire in its jaws shows, sparks and embers fly.
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null && viewCamera != null)
            {
                Vector3 mouth = Mouth();
                Vector3 out_ = (viewCamera.position - mouth).normalized;
                fx.Glow(mouth + out_ * 0.3f, new Vector4(fireColor.r, fireColor.g * 0.8f, fireColor.b, 1f) * 4f, 0.4f, 1.8f, 0.6f);
                fx.Embers(mouth, 0.3f, 14, fireColor, 1.4f, 0.06f, 1.4f);
                fx.Sparks(mouth, out_, 40f, 14, new Color(1f, 0.6f, 0.25f), 3f, 7f, 0.05f, 0.5f);
            }
            // The brake's downstroke drives the dust over the paving at the player (polish, 22 Nov): a wall of it rolling
            // toward the camera, well below the view's middle, gone before it reaches the ward.
            if (viewCamera != null)
            {
                Vector3 cam = new Vector3(viewCamera.position.x, floorY + 0.3f, viewCamera.position.z);
                Vector3 toCam = cam - ground;
                float d = toCam.magnitude;
                if (d > 1f)
                {
                    toCam /= d;
                    Vector3 across = Vector3.Cross(Vector3.up, toCam);
                    for (int i = 0; i < 12; i++)
                        EmitDust(ground + toCam * Random.Range(1f, Mathf.Max(1.2f, d * 0.35f)) + across * Random.Range(-5f, 5f),
                                 toCam * Random.Range(4f, 7f) + Vector3.up * Random.Range(0.2f, 0.7f), Random.Range(2f, 3.2f), Random.Range(1.2f, 1.8f));
                }
            }
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.4f);
        }

        private void BossClips(AnimatorStateInfo info, int hash)
        {
            if (hash != bossClipHash)
            {
                bossClipHash = hash;
                if (hash == CrashHash) crashImpactDone = crashRestDone = false;
            }
            QuestDragonTimes times = BossTimes;
            if (hash == CrashHash)
            {
                float t = info.normalizedTime * ClipSeconds("Crash");
                if (!crashImpactDone && t >= (times != null ? times.crashImpactAt : 0.5f)) { crashImpactDone = true; CrashImpact(); }
                if (!crashRestDone && t >= (times != null ? times.crashRestAt : 1.9f)) { crashRestDone = true; CrashSettles(); }
            }
            // The pinned dragon's heave: measured on Downed (one heave per loop), or on the row's cycle without it.
            if (state == QuestDragonState.Pinned)
            {
                float length = ClipSeconds("Downed"), t;
                int cycle;
                if (hash == DownedHash)
                {
                    cycle = Mathf.FloorToInt(info.normalizedTime);
                    t = (info.normalizedTime - cycle) * length;
                }
                else
                {
                    float heave = pinRow != null && pinRow.heaveSeconds > 0f ? pinRow.heaveSeconds : 6f;
                    float since = Time.unscaledTime - pinnedAt;
                    cycle = Mathf.FloorToInt(since / heave);
                    t = (since - cycle * heave) / heave * length;
                }
                Heave(cycle, t);
            }
        }

        private void CrashImpact()
        {
            Vector3 chest = Chest(), feet = Feet();
            Vector3 toward = viewCamera != null ? Vector3.ProjectOnPlane(viewCamera.position - feet, Vector3.up).normalized : Vector3.back;
            DustRing(new Vector3(feet.x, floorY + 0.3f, feet.z), 3.5f, 26, 5.5f, 2.6f, 4.4f, 2.6f);
            // A cloud billows out from under the arch and up its face (polish, 23 Nov: it hid the slide under the arch
            // for 2 s): fewer, smaller puffs that thin sooner, blown on along the slide into the arch and out along
            // its face to both sides, not at the player.
            Vector3 into = crashAnchor != null ? Vector3.ProjectOnPlane(crashAnchor.forward, Vector3.up).normalized : -toward;
            Vector3 along = crashAnchor != null ? crashAnchor.right : Vector3.Cross(Vector3.up, toward);
            for (int i = 0; i < 14; i++)
            {
                float side = (i % 2 == 0 ? 1f : -1f) * Random.Range(1.5f, 3.2f);
                EmitDust(chest + Random.insideUnitSphere * 2f + Vector3.up * 1.2f,
                         (Vector3.up * Random.Range(0.8f, 1.8f) + into * Random.Range(0.8f, 1.6f) + along * side + Random.insideUnitSphere * 0.5f) * 1.6f,
                         Random.Range(3f, 5f), Random.Range(2f, 3f));
            }
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                fx.Debris(chest + Vector3.up * 1.5f, Vector3.up + toward * 0.4f, 80f, 60, new Color(0.36f, 0.33f, 0.3f), 2f, 8f, 0.1f, 1.8f);
                fx.Sparks(chest, toward, 80f, 24, fireColor, 2f, 7f, 0.05f, 0.7f);
                // Grit and mortar rain from the gatehouse's face above the arch.
                Vector3 face = crashAnchor != null ? crashAnchor.position + crashAnchor.forward * 1.9f + Vector3.up * 7f : chest + Vector3.up * 6f;
                fx.Debris(face, Vector3.down, 50f, 36, new Color(0.42f, 0.4f, 0.38f), 0.5f, 2.5f, 0.08f, 2f);
                fx.Dust(face, 1.5f, Vector3.down, 40f, 6, 1.2f, 1.6f, 2.2f);
            }
            DropStones();
            TowerBurst(chest, toward);
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.02f, 0.1f, 0.4f);
            QuestAudio.Play(QuestSfx.Crash, chest, 1f);
            if (CameraFeedback.Instance != null)
            {
                // Polish, 22 Nov: a heavier blow than a ward hit (the 0.45 rule is the ward's), with the camera held still.
                CameraFeedback.Instance.AddTrauma(0.65f);
                CameraFeedback.Instance.Rumble(0.32f, 1.6f);
            }
        }

        // The blow on the gatehouse's face where its body strikes it: a burst of pale dust and broken stone thrown out of
        // the wall toward the player, and stones knocked off the tower above it (polish, 22 Nov: the hit did not land).
        private void TowerBurst(Vector3 chest, Vector3 toward)
        {
            Vector3 face = chest;
            if (crashAnchor != null)
            {
                // The gatehouse's face: the arch's plane (1.9 m into the anchor's forward), at the chest's side and height.
                Vector3 normal = crashAnchor.forward;
                Vector3 plane = crashAnchor.position + normal * 1.9f;
                face = chest - normal * Vector3.Dot(chest - plane, normal) + Vector3.up * 1.5f;
            }
            Vector3 side = crashAnchor != null ? crashAnchor.right : Vector3.right;
            for (int i = 0; i < 22; i++)
            {
                Vector3 at = face + side * Random.Range(-2.2f, 2.2f) + Vector3.up * Random.Range(-1f, 3f);
                EmitDust(at, (toward * Random.Range(5f, 9f) + side * Random.Range(-4f, 4f) + Vector3.up * Random.Range(1f, 4f)),
                         Random.Range(3.4f, 5.4f), Random.Range(2.6f, 3.8f));
            }
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                fx.Debris(face, toward + Vector3.up * 0.6f, 55f, 40, new Color(0.4f, 0.38f, 0.35f), 4f, 11f, 0.22f, 1.8f);
                fx.Debris(face + Vector3.up * 6f, Vector3.down + toward * 0.3f, 35f, 30, new Color(0.42f, 0.4f, 0.37f), 1f, 4f, 0.2f, 2.2f);
                fx.lights.Flash(face + toward * 1.5f, fireColor, 7f, 12f, 0.35f);
            }
        }

        private void CrashSettles()
        {
            Vector3 feet = Feet();
            for (int i = 0; i < 8; i++)
                EmitDust(new Vector3(feet.x + Random.Range(-5f, 5f), floorY + 0.4f, feet.z + Random.Range(-3f, 2f)), new Vector3(Random.Range(-0.4f, 0.4f), 0.3f, Random.Range(-0.6f, 0.2f)),
                         Random.Range(3f, 5f), Random.Range(3f, 4.5f));
            QuestAudio.Play(QuestSfx.RubbleFall, feet + Vector3.up * 4f, 0.7f);
        }

        // Stones break from the gatehouse round the arch and fall: beside the arch and at its plane (not onto the
        // dragon's back), a few bouncing out over the yard.
        private void DropStones()
        {
            Vector3 arch = crashAnchor != null ? crashAnchor.position + crashAnchor.forward * 1.9f : Feet() + Vector3.forward * 1.9f;
            Vector3 side = crashAnchor != null ? crashAnchor.right : Vector3.right;
            Vector3 front = crashAnchor != null ? -crashAnchor.forward : Vector3.back;
            stoneClock = 0f;
            for (int i = 0; i < crashStones.Length; i++)
            {
                float s = (i % 2 == 0 ? 1f : -1f) * Random.Range(2.7f, 4.6f);
                stonePos[i] = arch + side * s + Vector3.up * Random.Range(5.5f, 8f) + front * Random.Range(-0.3f, 0.4f);
                stonePos[i].y = Mathf.Max(stonePos[i].y, floorY + 5f);
                stoneVel[i] = front * Random.Range(0.3f, 1.6f) + side * Random.Range(-0.4f, 0.4f);
                stoneSpin[i] = Random.onUnitSphere * Random.Range(90f, 300f);
                stoneDelay[i] = Random.Range(0f, 0.9f);
                stoneLive[i] = true;
                crashStones[i].position = stonePos[i];
                crashStones[i].rotation = Random.rotation;
                crashStones[i].gameObject.SetActive(false);
            }
        }

        // ---------------------------------------------------------------- pinned, and its death

        private void Heave(int cycle, float t)
        {
            if (cycle != heaveCycle)
            {
                heaveCycle = cycle;
                heaveSounded = coughed = false;
            }
            const float from = 0.3f, peak = 1.5f, sag = 1.95f, rest = 2.5f;     // Dragon.clips.json's Downed key times
            float k;
            if (t < from) k = 0.08f;
            else if (t < peak) k = Mathf.Lerp(0.08f, 1f, Mathf.SmoothStep(0f, 1f, (t - from) / (peak - from)));
            else if (t < sag) k = 0.92f + 0.08f * Mathf.PerlinNoise(Time.unscaledTime * 20f, 0.1f);
            else if (t < rest) k = Mathf.Lerp(1f, 0.08f, (t - sag) / (rest - sag));
            else k = 0.08f;
            heaveK = k;
            Vector3 mouth = Mouth();
            // The growl swells with the strain, holds at the top and breaks with the sag (the cough comes there): its
            // fall (QuestSynth.HeaveFallsAt, in real seconds) is put on the sag. Downed plays at the speed that makes
            // one heave the row's heaveSeconds (QuestDragonFlight.HeaveSpeed: 3.0 / 6 = 0.5), so its clip seconds are
            // longer than real ones; started at 'from' the sound was over before the strain had peaked (22 Nov).
            float speed = pinRow != null && pinRow.heaveSeconds > 0f ? Mathf.Clamp(ClipSeconds("Downed") / pinRow.heaveSeconds, 0.1f, 4f) : 1f;
            float soundFrom = Mathf.Max(from, sag - QuestSynth.HeaveFallsAt * speed);
            if (!heaveSounded && t >= soundFrom)
            {
                heaveSounded = true;
                QuestAudio.Play(QuestSfx.Heave, mouth, 0.85f);
            }
            if (!coughed && t >= sag)
            {
                coughed = true;
                FxLibrary fx = FxLibrary.Instance;
                if (fx != null)
                {
                    Vector3 toward = viewCamera != null ? Vector3.ProjectOnPlane(viewCamera.position - mouth, Vector3.up).normalized : Vector3.back;
                    // A cough of fire and smoke: a flare in its jaws, sparks and embers flung out of the arch, and smoke
                    // rolling out over its back (the pale dust material reads in the dark passage; the arena's smoke
                    // only where the moon falls).
                    fx.Glow(mouth + toward * 0.5f, new Vector4(fireColor.r, fireColor.g * 0.8f, fireColor.b, 1f) * 5f, 0.6f, 2.6f, 0.5f);
                    fx.Emit(fx.smoke, 10, mouth, 0.35f, (toward + Vector3.up * 0.7f).normalized, 30f, 0.8f, 1.8f, Color.white, 2.2f, 3.2f);
                    for (int i = 0; i < 6; i++)
                        EmitDust(mouth + toward * 0.6f + Random.insideUnitSphere * 0.4f, (toward * Random.Range(1.2f, 2.2f) + Vector3.up * Random.Range(0.6f, 1.2f)),
                                 Random.Range(1.6f, 2.6f), Random.Range(2.2f, 3f));
                    fx.Embers(mouth, 0.4f, 22, fireColor, 1.5f, 0.06f, 1.8f);
                    fx.Sparks(mouth, toward + Vector3.up, 50f, 20, fireColor, 2f, 5f, 0.05f, 0.7f);
                }
                QuestAudio.Play(QuestSfx.Cough, mouth, 0.8f, 0.85f);
            }
        }

        // The throat's ember light while it heaves (the Mouth light), and its going out in the death.
        private void UpdateThroat(float now)
        {
            bool pinned = state == QuestDragonState.Pinned;
            bool dying = state == QuestDragonState.Dying && deathAt > 0f;
            if (!pinned && !dying) return;
            float k = heaveK;
            // The blow forces a last gasp of fire (the throat at its brightest), then it goes out after the eyes: 0.6-1.5 s.
            if (dying) k = Mathf.Max(heaveK, 1f) * Mathf.Clamp01(1f - (now - deathAt - 0.6f) / 0.9f);
            if (dead || k <= 0.005f)
            {
                if (mouthGlow != null) mouthGlow.enabled = false;
                return;
            }
            Vector3 mouth = Mouth();
            if (fireLight != null)
            {
                fireLight.enabled = true;
                fireLight.color = fireColor;
                fireLight.transform.position = mouth + Vector3.up * 0.4f;
                fireLight.range = 10f;          // it fills the gate passage and spills out of the arch over its back
                fireLight.intensity = (0.8f + 8f * k) * (0.9f + 0.1f * Mathf.PerlinNoise(now * 8f, 0.6f));
            }
            if (mouthGlow != null && viewCamera != null)
            {
                mouthGlow.enabled = true;
                Transform t = mouthGlow.transform;
                t.position = mouth + (viewCamera.position - mouth).normalized * 0.3f;
                t.rotation = Quaternion.LookRotation(t.position - viewCamera.position);
                float size = 0.7f + 0.9f * k;
                t.localScale = new Vector3(size, size, 1f);
                block.Clear();
                block.SetColor(ColorId, new Color(fireColor.r, fireColor.g * 0.75f, fireColor.b * 0.6f, 1f) * (1.2f + 4f * k));
                mouthGlow.SetPropertyBlock(block);
            }
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null && k > 0.5f && now - lastSmoke > 0.25f)
            {
                lastSmoke = now;
                fx.Embers(mouth, 0.2f, 2, fireColor, 0.6f, 0.025f, 1.2f);
            }
            // The last breath: a final puff of smoke and the embers rising off its body as the fissures go out.
            if (dying && now - deathAt >= 1.4f && now - deathAt - Time.unscaledDeltaTime < 1.4f && fx != null)
            {
                fx.Smoke(mouth, 0.4f, 6, 1.4f, 3f, 0.7f);
                fx.Embers(Chest(), 1.2f, 20, fireColor, 0.7f, 0.03f, 2.2f);
            }
        }

        /// <summary>
        /// The portcullis lands on it (Dying's first frame): the blow drives a last gout of fire and smoke out of its
        /// jaws in the gate passage and the fire in it flares once before it goes out (polish, 22 Nov).
        /// </summary>
        private void LastGout()
        {
            FxLibrary fx = FxLibrary.Instance;
            if (fx == null) return;
            Vector3 mouth = Mouth();
            Vector3 toward = viewCamera != null ? Vector3.ProjectOnPlane(viewCamera.position - mouth, Vector3.up).normalized : Vector3.back;
            Vector4 hot = new Vector4(fireColor.r, fireColor.g * 0.85f, fireColor.b * 0.7f, 1f) * 6f;
            fx.Glow(mouth + toward * 0.4f, hot, 0.8f, 3.6f, 0.45f);
            fx.Fire(mouth, 0.4f, 10, fireColor, 3f, 1.2f, 0.45f);
            fx.Sparks(mouth, toward + Vector3.up * 0.6f, 60f, 30, fireColor, 3f, 8f, 0.05f, 0.8f);
            fx.Embers(Chest(), 1.4f, 24, fireColor, 1.2f, 0.05f, 1.8f);
            for (int i = 0; i < 6; i++)
                EmitDust(mouth + toward * 0.8f + Random.insideUnitSphere * 0.5f, toward * Random.Range(1.5f, 2.8f) + Vector3.up * Random.Range(0.8f, 1.6f),
                         Random.Range(1.8f, 2.8f), Random.Range(2.4f, 3.2f));
        }

        /// <summary>The dive's answer window opens (AttackStarted(Dive)): a glint flares in its eyes, the target.</summary>
        private void DiveGlint(float now)
        {
            glintAt = now;
            FxLibrary fx = FxLibrary.Instance;
            if (fx == null) return;
            for (int i = 0; i < 2; i++)
            {
                Vector3 eye = EyePosition(i);
                float size = viewCamera != null ? Mathf.Max(0.6f, Vector3.Distance(viewCamera.position, eye) * 0.05f) : 1f;
                fx.Star(eye, ignite.Scaled(1.2f), size * 0.3f, size, 0.35f, 120f);
            }
        }

        /// <summary>The disc that waited for a fire that never came: it keeps its 0.8 s, then fades.</summary>
        private void ReleaseDisc(float now)
        {
            pendingStrike = false;
            discUntil = Mathf.Max(discAt + discHold, now);
        }

        /// <summary>Dust at the yard's scale, pale in the moonlight (the portcullis' landing uses it too).</summary>
        public void YardDust(Vector3 at, Vector3 velocity, float size, float life) => EmitDust(at, velocity, size, life);

        // On the ground, while no fire claims FireLight (the breath, the wind-up's mouth, the pinned throat, the airborne
        // fill), it is a cool rim above and behind the boss: its horns, the spine and the wing arms catch the moonlight
        // and stand out from the dark cliff and the gatehouse (polish, 22 Nov). Faded in and out, never popped.
        private void GroundRim(float dt, bool lightTaken)
        {
            bool grounded = !lightTaken && !dead && active != null && !active.placeholder && windUpAt < 0f && breathState == Breath.None &&
                            (state == QuestDragonState.Idle || state == QuestDragonState.Raging || state == QuestDragonState.Stunned ||
                             state == QuestDragonState.Hit || state == QuestDragonState.Arriving || state == QuestDragonState.Attacking ||
                             (state == QuestDragonState.TakingOff && Feet().y <= floorY + 1.5f));
            rimLevel = Mathf.MoveTowards(rimLevel, grounded ? 1f : 0f, dt * 2.5f);
            if (fireLight == null || viewCamera == null || lightTaken || rimLevel <= 0.001f) return;
            Vector3 head = active != null && active.head != null ? active.head.position : Feet() + Vector3.up * 4f;
            Vector3 away = Vector3.ProjectOnPlane(head - viewCamera.position, Vector3.up);
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            fireLight.enabled = true;
            fireLight.color = moonFill;
            fireLight.transform.position = head + Vector3.up * 2.6f + away * 1.8f;
            fireLight.range = rimRange;
            fireLight.intensity = rimIntensity * rimLevel;
        }

        // ---------------------------------------------------------------- every frame

        private void BossUpdate(float dt, float now)
        {
            if (activeKind != Boss)
            {
                if (breathState != Breath.None) StopBreath(false);
                ShardsAndStones(dt);
                BreachStones(dt, now);
                return;
            }
            UpdateBreath(dt, now);
            UpdatePlates(now);
            UpdateThroat(now);
            FightUpdate(dt, now);       // QuestDragonFx.Fight.cs: the slash, its cue, the wounds
            bool airborne = AirborneLight(now);
            bool throat = state == QuestDragonState.Pinned || (state == QuestDragonState.Dying && now - deathAt < 1.6f);
            GroundRim(dt, airborne || throat || breathState != Breath.None || windUpAt >= 0f);
            ShardsAndStones(dt);
            WallBreachUpdate(dt, now);
            // A disc still waiting with no fire coming (a skip outside the breath): released after its 0.8 s.
            if (pendingStrike && breathState == Breath.None && state != QuestDragonState.WindUp && state != QuestDragonState.Attacking && now - discAt > discHold)
                ReleaseDisc(now);
            // The cooling body steams: pale wisps rise off its back as the fissures go dark (until the walk to the cave).
            if (deathAt > 0f && (state == QuestDragonState.Dying || dead) && now - lastSteam > 0.22f)
            {
                lastSteam = now;
                float since = now - deathAt;
                float k = Mathf.Clamp01((since - 0.8f) / 1f) * Mathf.Clamp01(1f - (since - 5.5f) / 2.5f);
                if (k > 0.05f)
                    EmitDust(Chest() + new Vector3(Random.Range(-1.6f, 1.6f), 0.6f, Random.Range(-1.6f, 1.6f)), new Vector3(Random.Range(-0.15f, 0.15f), Random.Range(0.6f, 1.1f), Random.Range(-0.15f, 0.15f)),
                             Random.Range(0.9f, 1.6f) * (0.6f + 0.4f * k), Random.Range(2.2f, 3.2f));
            }
            // Stunned: smoke trickles from its jaws.
            if ((state == QuestDragonState.Stunned || now - chokeAt < 2f) && now - lastSmoke > 0.45f)
            {
                lastSmoke = now;
                FxLibrary fx = FxLibrary.Instance;
                if (fx != null) fx.Smoke(Mouth(), 0.2f, 1, 0.9f, 2.2f, 0.6f);
            }
            // The dive: the rush of air grows as it comes.
            if (state == QuestDragonState.Diving && viewCamera != null)
            {
                float near = Mathf.Clamp01(1.25f - Vector3.Distance(viewCamera.position, Feet()) / 20f);
                QuestAudio.Hold(QuestLoop.DiveRush, 0.35f + 0.55f * near, 0.8f + 0.5f * near);
            }
            // The breath's wind-up: it draws the air in; sparks and wisps of fire stream into its jaws.
            if (state == QuestDragonState.WindUp && windUpAt >= 0f && breathState == Breath.None && AttackNow == QuestAttackKind.Breath)
                Inhale(dt, now);
            FxLibrary lib = FxLibrary.Instance;
            // Blinded: smoke and embers stream from its burnt eyes as it veers and crashes.
            if (lib != null && eyeFlareAt > 0f && now - eyeFlareAt < 3.2f && state != QuestDragonState.Pinned && now - lastEyeSmoke > 0.06f)
            {
                lastEyeSmoke = now;
                Vector3 eye = EyePosition(Random.value < 0.5f ? 0 : 1);
                lib.Smoke(eye, 0.1f, 1, 0.55f, 1.3f, 0.5f);
                lib.Embers(eye, 0.12f, 2, ignite.color, 0.9f, 0.06f, 0.8f);
            }
            // Its fire goes out: smoke wisps off the cooling body after the eyes are dark, until the walk to the cave.
            if (lib != null && deathAt > 0f && (state == QuestDragonState.Dying || dead) && now - lastWisp > 0.14f)
            {
                lastWisp = now;
                float since = now - deathAt;
                float k = Mathf.Clamp01((since - 0.7f) / 1.2f) * Mathf.Clamp01(1f - (since - 6f) / 3f);
                if (k > 0.05f)
                    lib.Smoke(Chest() + new Vector3(Random.Range(-1.3f, 1.3f), 0.5f, Random.Range(-1.3f, 1.3f)), 0.3f, 1, 1.1f + 0.8f * k, 3.6f, 0.5f);
                // The last of its fire rises off it as embers while the fissures go dark, like a dying bonfire.
                if (since > 1f && since < 3.6f)
                    lib.Embers(Chest() + new Vector3(Random.Range(-1.5f, 1.5f), 0.3f, Random.Range(-1.5f, 1.5f)), 0.4f, 3, fireColor, 0.9f, 0.06f, 2.4f);
            }
        }

        // The inhale before a breath: sparks drawn into its jaws from a shell in front of and round its head, faster
        // and thicker as the wind-up goes on, and dim wisps of fire with them (the breath's own particles, idle now).
        private void Inhale(float dt, float now)
        {
            FxLibrary fx = FxLibrary.Instance;
            if (fx == null) return;
            float k = Mathf.Clamp01((now - windUpAt) / 0.8f);
            if (PostPulse.Instance != null) PostPulse.Instance.Hold(PostBeat.Charge, 0.3f * k);     // the tension before the fire
            Vector3 mouth = Mouth();
            Vector3 toward = viewCamera != null ? (viewCamera.position - mouth).normalized : Vector3.back;
            inhaleCarry += dt * (22f + 40f * k);
            while (inhaleCarry >= 1f)
            {
                inhaleCarry -= 1f;
                Vector3 from = mouth + (Random.onUnitSphere + toward * 0.8f).normalized * Random.Range(1.5f, 3f);
                Vector3 to = mouth - from;
                float d = to.magnitude, speed = Random.Range(5f, 8f);
                Color c = Color.Lerp(fireColor, new Color(1f, 0.82f, 0.5f), Random.value * 0.6f);
                fx.Emit(fx.sparks, 1, from, 0f, to / d, 0f, speed, speed, c, 0.05f, d / speed * 0.72f);
                if (breath != null && Random.value < 0.35f)
                {
                    emitParams.position = from;
                    emitParams.velocity = to / d * speed * 0.8f;
                    emitParams.startColor = new Color(1f, 0.45f, 0.14f) * Random.Range(0.25f, 0.45f);
                    emitParams.startSize = Random.Range(0.5f, 0.8f);
                    emitParams.startLifetime = d / (speed * 0.8f) * 0.9f;
                    emitParams.rotation = Random.Range(0f, 360f);
                    breath.Emit(emitParams, 1);
                }
            }
        }

        // In the air the boss is a dark shape on a dark sky: FireLight (free while no fire burns) becomes a cool moonlit
        // fill above it on the player's side, so its wings and body read as it circles, banks and dives.
        private bool AirborneLight(float now)
        {
            if (fireLight == null || viewCamera == null || breathState != Breath.None) return false;
            bool airborne = state == QuestDragonState.Circling || state == QuestDragonState.Diving || state == QuestDragonState.PullingUp ||
                            (state == QuestDragonState.WindUp && AttackNow == QuestAttackKind.Dive) ||
                            (state == QuestDragonState.TakingOff && Feet().y > floorY + 1.5f);
            if (!airborne) return false;
            Vector3 at = Feet() + Vector3.up * 2f;
            Vector3 toward = (viewCamera.position - at).normalized;
            fireLight.enabled = true;
            fireLight.color = moonFill;
            fireLight.transform.position = at + Vector3.up * 4f + toward * 4f;
            fireLight.range = 14f;
            fireLight.intensity = moonFillIntensity;
            return true;
        }

        private void ShardsAndStones(float dt)
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < shards.Length; i++)
            {
                if (!shardLive[i]) continue;
                Transform s = shards[i];
                if (shardLand[i] < 0f)
                {
                    shardVel[i] += Vector3.down * (9.81f * dt);
                    shardPos[i] += shardVel[i] * dt;
                    if (shardPos[i].y <= floorY + shardSize[i] * 0.2f)
                    {
                        shardPos[i].y = floorY + shardSize[i] * 0.2f;
                        if (shardVel[i].y < -2.5f)
                        {
                            shardVel[i] = new Vector3(shardVel[i].x * 0.4f, -shardVel[i].y * 0.25f, shardVel[i].z * 0.4f);
                            shardSpin[i] *= 0.4f;     // no sound per shard: the one-shot pool would cut the shatter's own
                        }
                        else shardLand[i] = now;
                    }
                    s.rotation = Quaternion.Euler(shardSpin[i] * dt) * s.rotation;
                }
                else
                {
                    // Lies a moment, then sinks into the stones as its magic goes out (the shatter lasts about 2 s).
                    float k = Mathf.Clamp01((now - shardLand[i] - 0.9f) / 0.6f);
                    s.localScale = Vector3.one * shardSize[i] * (1f - k);
                    if (k >= 1f) { shardLive[i] = false; s.gameObject.SetActive(false); continue; }
                }
                s.position = shardPos[i];
            }
            if (crashStones.Length == 0) return;
            stoneClock += dt;
            FxLibrary fx = FxLibrary.Instance;
            for (int i = 0; i < crashStones.Length; i++)
            {
                if (!stoneLive[i] || stoneClock < stoneDelay[i]) continue;
                Transform stone = crashStones[i];
                if (!stone.gameObject.activeSelf) stone.gameObject.SetActive(true);
                stoneVel[i] += Vector3.down * (9.81f * dt);
                stonePos[i] += stoneVel[i] * dt;
                float half = stone.localScale.y * 0.4f;
                if (stonePos[i].y - half <= floorY)
                {
                    stonePos[i].y = floorY + half;
                    if (stoneVel[i].y < -2.5f)
                    {
                        stoneVel[i] = new Vector3(stoneVel[i].x * 0.6f + Random.Range(-0.5f, 0.5f), -stoneVel[i].y * 0.25f, stoneVel[i].z * 0.6f + Random.Range(-0.8f, 0.2f));
                        stoneSpin[i] *= 0.5f;
                        if (fx != null) fx.Dust(stonePos[i], 0.2f, Vector3.up, 70f, 2, 0.8f, 1f, 1.4f);
                    }
                    else stoneLive[i] = false;
                }
                stone.position = stonePos[i];
                stone.rotation = Quaternion.Euler(stoneSpin[i] * dt) * stone.rotation;
            }
        }

        // ---------------------------------------------------------------- dust at the yard's scale

        private void EmitDust(Vector3 at, Vector3 velocity, float size, float life)
        {
            if (bigDust == null) return;
            emitParams.position = at;
            emitParams.velocity = velocity;
            emitParams.startColor = moonDust;
            emitParams.startSize = size;
            emitParams.startLifetime = life;
            emitParams.rotation = Random.Range(0f, 360f);
            bigDust.Emit(emitParams, 1);
        }

        /// <summary>Dust rolling out over the ground in a ring from 'at': count puffs, out to speed, sizes and life.</summary>
        private void DustRing(Vector3 at, float radius, int count, float speed, float size0, float size1, float life)
        {
            for (int i = 0; i < count; i++)
            {
                float a = (i + Random.value * 0.6f) / count * Mathf.PI * 2f;
                Vector3 out_ = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                EmitDust(new Vector3(at.x, Mathf.Max(at.y, floorY) + 0.3f, at.z) + out_ * radius * Random.Range(0.6f, 1f),
                         out_ * speed * Random.Range(0.6f, 1.1f) + Vector3.up * Random.Range(0.3f, 1.1f), Random.Range(size0, size1), life * Random.Range(0.8f, 1.2f));
            }
        }

        // ---------------------------------------------------------------- the wall it smashes on its arrival (idea 2)

        /// <summary>The breach's parts under Room6_Yard (QuestLevelBuilder.WallBreach.cs) and the thrown stones' state, once.</summary>
        private void FindWallBreach()
        {
            Transform yard = null;
            if (level.rooms != null)
                foreach (GameObject room in level.rooms)
                    if (room != null && room.name == QuestNames.RoomYard) { yard = room.transform; break; }
            Transform root = yard != null ? yard.Find("WallBreach") : null;
            if (root == null) return;
            Renderer Part(string name)
            {
                Transform t = root.Find(name);
                return t != null ? t.GetComponent<Renderer>() : null;
            }
            breachIntact = Part("WallBreachIntact");
            breachBroken = Part("WallBreachBroken");
            breachHeapRenderer = Part("WallBreachHeap");
            breachHeap = breachHeapRenderer != null ? breachHeapRenderer.transform : null;
            breachMiddle = breachIntact != null ? root.Find("WallBreachMiddle") : null;
            if (breachMiddle == null) return;
            breachBox = breachIntact.bounds;
            // The outline of the cut, along the wall (the middle's x) with its height: what a stone that falls back lies on.
            Transform cut = root.Find("WallBreachCut");
            int m = cut != null ? cut.childCount : 0;
            breachCutAlong = new float[m];
            breachCutY = new float[m];
            for (int i = 0; i < m; i++)
            {
                Vector3 p = cut.GetChild(i).position;
                breachCutAlong[i] = breachMiddle.InverseTransformPoint(p).x;
                breachCutY[i] = p.y;
            }
            // The props in the stones' way: the braziers (a bowl on legs, 0.6 m round, 1.3 m high) and the well.
            var near = new System.Collections.Generic.List<Vector4>();
            foreach (Transform t in yard)
            {
                float r = t.name == "Brazier" ? 0.6f : t.name == "Well" ? 1.3f : 0f;
                if (r <= 0f || Vector3.ProjectOnPlane(t.position - breachMiddle.position, Vector3.up).magnitude > 16f) continue;
                near.Add(new Vector4(t.position.x, t.position.z, r, t.position.y + (t.name == "Well" ? 1.2f : 1.3f)));
            }
            breachObstacles = near.ToArray();
            Transform debris = root.Find("WallBreachDebris");
            int n = debris != null ? debris.childCount : 0;
            breachStones = new Transform[n];
            breachPos = new Vector3[n]; breachVel = new Vector3[n]; breachSpin = new Vector3[n]; breachHalf = new Vector3[n];
            breachDelay = new float[n]; breachLive = new bool[n]; breachBounced = new bool[n]; breachFlat = new Quaternion[n];
            for (int i = 0; i < n; i++)
            {
                Transform stone = debris.GetChild(i);
                breachStones[i] = stone;
                MeshFilter f = stone.GetComponent<MeshFilter>();
                Vector3 e = f != null && f.sharedMesh != null ? f.sharedMesh.bounds.extents : Vector3.one * 0.35f;
                breachHalf[i] = Vector3.Scale(e, stone.localScale);
            }
        }

        /// <summary>The height of the wall's broken top under a point (the cut's outline; its higher end beyond it).</summary>
        private float BreachTopAt(Vector3 at)
        {
            float along = breachMiddle.InverseTransformPoint(at).x;
            for (int i = 0; i + 1 < breachCutAlong.Length; i++)
            {
                float a = breachCutAlong[i], b = breachCutAlong[i + 1];
                if (along < Mathf.Min(a, b) || along > Mathf.Max(a, b)) continue;
                return Mathf.Lerp(breachCutY[i], breachCutY[i + 1], Mathf.Abs(b - a) > 1e-4f ? (along - a) / (b - a) : 0f);
            }
            return breachCutY.Length > 0 ? Mathf.Max(breachCutY[0], breachCutY[breachCutY.Length - 1]) : floorY;
        }

        /// <summary>How far below its middle a stone of these half sizes reaches, turned so.</summary>
        private static float LowestBelow(Quaternion turn, Vector3 half)
        {
            return Mathf.Abs((turn * Vector3.right).y) * half.x + Mathf.Abs((turn * Vector3.up).y) * half.y + Mathf.Abs((turn * Vector3.forward).y) * half.z;
        }

        /// <summary>A box's half size along a world direction.</summary>
        private static float HalfAlong(Bounds box, Vector3 direction) =>
            Mathf.Abs(box.extents.x * direction.x) + Mathf.Abs(box.extents.y * direction.y) + Mathf.Abs(box.extents.z * direction.z);

        /// <summary>The arriving boss reaches the hole (its root breachLead outside the wall's outer face, in front of the hole): the wall bursts.</summary>
        private void WallBreachUpdate(float dt, float now)
        {
            if (breachMiddle != null && state == QuestDragonState.Arriving && (!wallBroken || breachSwapAt > 0f))
            {
                Vector3 local = breachMiddle.InverseTransformPoint(Feet());     // x along the wall, z into the yard, y up
                float half = HalfAlong(breachBox, breachMiddle.right), thick = HalfAlong(breachBox, breachMiddle.forward);
                float high = HalfAlong(breachBox, Vector3.up);
                bool inFront = Mathf.Abs(local.x) < half + 3f && Mathf.Abs(local.y) < high + 3f;
                if (!wallBroken)
                {
                    // Its speed toward the wall: the curtain of dust starts breachDustLead before the strike.
                    float speed = breachLastAt > 0f && now > breachLastAt ? (local.z - breachLastZ) / (now - breachLastAt) : 0f;
                    breachLastZ = local.z;
                    breachLastAt = now;
                    float toStrike = -(thick + breachLead) - local.z;
                    if (!breachCurtain && inFront && speed > 0.5f && toStrike < speed * breachDustLead && local.z < thick + 4f) BreachCurtain();
                    if (local.z > -(thick + breachLead) && local.z < thick + 4f && inFront) BreakWall(false);
                }
                // The falling part goes before the snout (breachLead ahead of the root) comes through its yard face.
                else if (local.z > thick - breachLead - 0.3f) SwapWall();
            }
            BreachStones(dt, now);
        }

        /// <summary>
        /// The wall bursts where the boss strikes it: the falling part goes and the broken edge shows; the big blocks are
        /// knocked out of it into the yard along its flight (hardest where its head and chest strike, the battlements'
        /// stones toppling inward over them), tumbling; a cloud of pale dust rolls out of the hole into the yard and up
        /// against the sky, grit flies far, a heavy crash, the view shakes; the blocks thud onto the paving, where the
        /// rubble grows out of the dust. 'quiet': the fight began past its arrival: broken, rubble and blocks lying, at once.
        /// </summary>
        private void BreakWall(bool quiet)
        {
            if (breachMiddle == null || wallBroken) return;
            wallBroken = true;
            float now = Time.unscaledTime;
            Bounds part = breachBox;
            // The falling part goes behind the burst's dust (breachSwapSeconds: the puffs fade in over their first frames);
            // at once when the fight began past the arrival.
            if (quiet) SwapWall();
            else breachSwapAt = now + breachSwapSeconds;
            Vector3 into = breachMiddle.forward, along = breachMiddle.right, up = Vector3.up;
            Vector3 centre = part.center;
            float half = HalfAlong(part, along), high = HalfAlong(part, up);
            Vector3 flight = skyAnchor != null ? Vector3.ProjectOnPlane(centre - skyAnchor.position, up) : into;
            flight = flight.sqrMagnitude > 1e-4f ? flight.normalized : into;
            // Where it strikes: its chest, 2.5 m over its root (or the hole's lower part when the fight began past the arrival).
            Vector3 strike = quiet ? centre - up * (high * 0.4f) : Feet() + up * 2.5f;
            ThrowBlocks(quiet ? now - 10f : now, into, along, flight, strike, high);
            if (quiet)
            {
                heapFrom = Mathf.Max(1e-3f, now - 10f);        // grown at once (kept over 0: 0 and under mean "not yet")
                SettleBlocks(now);
                Debug.Log("[Boss] wall: the hole in the right-hand wall stands broken (the fight began past the arrival)");
                return;
            }
            heapFrom = now + heapAfter;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                    "[Boss] wall: the boss smashes through the right-hand wall at ({0:0.0}, {1:0.0}, {2:0.0}), its root at ({3:0.0}, {4:0.0}, {5:0.0}), {6:0.00} s into its arrival",
                                    centre.x, centre.y, centre.z, Feet().x, Feet().y, Feet().z, now - arriveAt));

            // The cloud (a cap on the yard's dust: the landing's wave follows 1.5 s later). First the curtain (BreachCurtain,
            // begun breachDustLead before the strike, so it is thick when the part goes); then the slow cloud out of the whole
            // hole into the yard along the flight, thickest where it strikes; a column climbs over the wall against the range;
            // a low wave rolls into the yard over the paving; a little blows out over the drop.
            float face = HalfAlong(part, into), wallTop = part.max.y;
            float partAlong = Vector3.Dot(centre - breachMiddle.position, along);     // the part's middle along the wall (its far side reaches the tower)
            if (!breachCurtain) BreachCurtain();
            for (int i = 0; i < 16; i++)
            {
                Vector3 at = centre + along * (Random.Range(-0.85f, 0.85f) * half) + up * (Random.Range(-0.95f, 0.6f) * high) + into * Random.Range(-0.6f, 1f);
                EmitDust(at, into * Random.Range(2f, 6f) + flight * Random.Range(1f, 3f) + up * Random.Range(0.6f, 3f) + along * Random.Range(-1.8f, 1.8f),
                         Random.Range(4.2f, 7.5f), Random.Range(2.6f, 3.6f));
            }
            for (int i = 0; i < 6; i++)
                EmitDust(strike + along * Random.Range(-1.5f, 1.5f) + up * Random.Range(-0.5f, 1.5f) + into * Random.Range(0f, 1.5f),
                         into * Random.Range(4f, 8f) + up * Random.Range(0.5f, 2f), Random.Range(4.5f, 7f), Random.Range(2.4f, 3.2f));
            for (int i = 0; i < 6; i++)
                EmitDust(centre + along * (Random.Range(-0.6f, 0.6f) * half) + up * (high * Random.Range(0.3f, 0.9f)), up * Random.Range(3f, 5.5f) + into * Random.Range(0.3f, 1.5f),
                         Random.Range(4.5f, 6.5f), Random.Range(2.6f, 3.4f));
            for (int i = 0; i < 9; i++)
                EmitDust(new Vector3(centre.x, floorY + 0.5f, centre.z) + into * Random.Range(1.5f, 4f) + along * (Random.Range(-0.8f, 0.8f) * half),
                         into * Random.Range(2.5f, 5f) + flight * Random.Range(0.5f, 1.5f) + up * Random.Range(0.2f, 0.8f), Random.Range(3f, 4.4f), Random.Range(2.4f, 3.2f));
            for (int i = 0; i < 2; i++)
                EmitDust(centre + along * (Random.Range(-0.7f, 0.7f) * half) + up * Random.Range(-1f, 2f) - into * 1.5f, -into * Random.Range(0.5f, 2f) + up * Random.Range(1f, 2.4f),
                         Random.Range(3f, 4f), Random.Range(1.8f, 2.6f));
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                // Chips and grit thrown far into the yard, pale in the moonlight; small dust in the hole (the arena's debris
                // keeps 90 alive: 48 + 24 + 18).
                fx.Debris(strike, into + flight * 0.6f + up * 0.5f, 55f, 48, new Color(0.56f, 0.56f, 0.62f), 5f, 13f, 0.18f, 2.2f);
                fx.Debris(centre + up * (high * 0.5f), up + into * 0.4f, 70f, 24, new Color(0.5f, 0.5f, 0.55f), 3f, 8f, 0.12f, 2f);
                // Bigger chips breaking off the hole's edges, flung into the yard from where the cut runs (they read from
                // the station: a stone's corner, not grit).
                for (int i = 0; i < 6; i++)
                {
                    float a = (i + Random.Range(0.2f, 0.8f)) / 6f * 2f - 1f;
                    Vector3 edge = breachMiddle.position + along * (partAlong + a * half * 0.9f) + into * face;
                    edge.y = Mathf.Min(BreachTopAt(edge) + 0.15f, wallTop - 0.3f);
                    fx.Debris(edge, into + up * 0.7f + along * (a * 0.5f), 40f, 3, new Color(0.6f, 0.6f, 0.66f), 3f, 7.5f, 0.38f, 2f);
                }
                fx.Dust(centre, half * 0.7f, into + up * 0.4f, 80f, 20, 2.8f, 2f, 2.8f);
            }
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.02f, 0.07f, 0.4f);
            // The crash as it smashes through (the crash's crunch on a deep boom, the masonry breaking up), the blocks'
            // thuds and the rubble's clatter as they come down in the yard.
            QuestAudio.Play(QuestSfx.Crash, strike, 1f, 0.8f);
            QuestAudio.Play(QuestSfx.Boom, strike, 0.85f, 0.72f);
            QuestAudio.Play(QuestSfx.RubbleFall, centre + up, 0.85f, 0.7f, 0.05f);
            Vector3 foot = breachHeap != null ? breachHeap.position : new Vector3(centre.x, floorY, centre.z);
            QuestAudio.Play(QuestSfx.DragonThump, foot + into * 4f + up, 0.8f, 0.8f, heapAfter);
            QuestAudio.Play(QuestSfx.RubbleFall, foot + into * 2.5f + up, 0.95f, 0.85f, heapAfter + 0.1f);
            if (CameraFeedback.Instance != null)
            {
                CameraFeedback.Instance.AddTrauma(0.6f);
                CameraFeedback.Instance.Rumble(0.32f, 1.2f);
            }
        }

        /// <summary>The falling part goes and the broken edge shows (behind the burst's dust).</summary>
        private void SwapWall()
        {
            if (breachSwapAt > 0f && breachIntact != null && breachIntact.enabled)
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[Boss] wall: the broken part goes behind the dust, {0:0.00} s after the strike",
                                        Time.unscaledTime - (breachSwapAt - breachSwapSeconds)));
            breachSwapAt = -1f;
            if (breachIntact != null) breachIntact.enabled = false;
            if (breachBroken != null) breachBroken.enabled = true;
        }

        /// <summary>
        /// The burst's curtain of dust (the fixes of 23 Nov: "the wall section vanishes rather than being smashed"): big,
        /// dense puffs bursting out of the whole falling part's yard face and a little into the yard, from just under the
        /// broken outline to over the battlements (more of them high, where the sky opens), begun just before the strike so
        /// they are thick when the part goes; they hide the cut for about half a second while the slow cloud thickens behind
        /// them. They are spread evenly in the camera's view, not along the wall: seen from the station the wall runs away
        /// at a slant, so the hole's near end (seen nearly square-on) spans far more of the picture per metre than its far
        /// end by the gatehouse, and an even spread along the wall left the near end's steps bare when the part went. A
        /// puff is at most 0.42 opaque (M_QFxYardDust), so they overlap three to five deep. 44 of the yard's dust (bigDust
        /// keeps 110: with the rest of the burst's cloud, 39, and the heap's ring, 8, 91; they are gone, 1.2 s after the
        /// strike at the latest, before the landing's 48 come, when 47 of the burst still live).
        /// </summary>
        private void BreachCurtain()
        {
            if (breachMiddle == null || breachCurtain) return;
            breachCurtain = true;
            Bounds part = breachBox;
            Vector3 into = breachMiddle.forward, along = breachMiddle.right, up = Vector3.up;
            Vector3 flight = skyAnchor != null ? Vector3.ProjectOnPlane(part.center - skyAnchor.position, up) : into;
            flight = flight.sqrMagnitude > 1e-4f ? flight.normalized : into;
            float face = HalfAlong(part, into), half = HalfAlong(part, along), wallTop = part.max.y;
            float partAlong = Vector3.Dot(part.center - breachMiddle.position, along);
            // The falling part's yard face, end to end (seen from above), and the camera's bearings to its ends.
            Vector3 faceMiddle = breachMiddle.position + into * face;
            Vector3 endA = faceMiddle + along * (partAlong - half * 0.96f), endB = faceMiddle + along * (partAlong + half * 0.96f);
            Vector3 eye = viewCamera != null ? viewCamera.position : faceMiddle + into * 20f;
            bool inYard = Vector3.Dot(eye - faceMiddle, into) > 2f;
            float bearingA = Mathf.Atan2(endA.x - eye.x, endA.z - eye.z) * Mathf.Rad2Deg;
            float turn = Mathf.DeltaAngle(bearingA, Mathf.Atan2(endB.x - eye.x, endB.z - eye.z) * Mathf.Rad2Deg);
            const int count = 44;
            for (int i = 0; i < count; i++)
            {
                // A few more toward endA (t near 0: the hole's near end from station 8), where the curtain has neighbours on one side only.
                float t = Mathf.Pow((i + Random.Range(0.1f, 0.9f)) / count, 1.2f);
                // Where the camera's bearing (evenly spread between the ends') meets the face; along the wall without a camera in the yard.
                float u = t;
                if (inYard)
                {
                    float b = (bearingA + turn * t) * Mathf.Deg2Rad;
                    float dx = Mathf.Sin(b), dz = Mathf.Cos(b);
                    float ax = endA.x - eye.x, az = endA.z - eye.z, sx = endB.x - endA.x, sz = endB.z - endA.z;
                    float cross = sx * dz - sz * dx;
                    if (Mathf.Abs(cross) > 1e-4f) u = Mathf.Clamp01(-(ax * dz - az * dx) / cross);
                }
                Vector3 at = Vector3.Lerp(endA, endB, u) - into * face;
                // From a little under the broken outline (the cut itself is what must not show) to the battlements.
                float low = BreachTopAt(at) - 0.6f, top = Mathf.Max(low + 1.4f, wallTop - 0.2f);
                at.y = Mathf.Lerp(low, top, Mathf.Pow(Random.value, 0.6f));
                at += into * (face + Random.Range(0.3f, 2.4f));
                EmitDust(at, into * Random.Range(0.6f, 1.8f) + up * Random.Range(0.3f, 1.2f) + along * Random.Range(-0.6f, 0.6f) + flight * Random.Range(0.2f, 0.6f),
                         Random.Range(8f, 11f), Random.Range(1.0f, 1.3f));
            }
        }

        /// <summary>
        /// Sends the blocks off from their places in the wall: knocked into the yard along the boss's flight and up, the
        /// hardest near where it strikes (the battlements' stones high above it only topple inward), spread away from the
        /// strike along the wall, tumbling.
        /// </summary>
        private void ThrowBlocks(float now, Vector3 into, Vector3 along, Vector3 flight, Vector3 strike, float high)
        {
            for (int i = 0; i < breachStones.Length; i++)
            {
                Transform stone = breachStones[i];
                if (stone == null) continue;
                breachPos[i] = stone.position;
                Vector3 off = stone.position - strike;
                float kick = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(off.magnitude / (high * 1.6f))) * Random.Range(0.75f, 1f);
                float side = Vector3.Dot(off, along);
                breachVel[i] = into * (Random.Range(3.5f, 7.5f) * kick) + flight * (Random.Range(1.5f, 4f) * kick) + Vector3.up * (Random.Range(0.8f, 3.5f) * (0.4f + 0.6f * kick)) +
                               along * (Mathf.Clamp(side * 0.5f, -2f, 2f) + Random.Range(-0.8f, 0.8f));
                breachSpin[i] = Random.onUnitSphere * Random.Range(120f, 360f);
                breachDelay[i] = now;                   // all at once: the hole opens full of flying blocks
                breachLive[i] = true;
                breachBounced[i] = false;
                stone.gameObject.SetActive(true);
            }
        }

        /// <summary>The fight began past its arrival: the thrown blocks fly their whole way at once (3 s), so they lie where they would have.</summary>
        private void SettleBlocks(float now)
        {
            const float step = 1f / 30f;
            blocksSettling = true;
            for (int k = 0; k < 90; k++) BreachStones(step, now + k * step);
            blocksSettling = false;
            for (int i = 0; i < breachStones.Length; i++)
                if (breachStones[i] != null && breachLive[i] && breachBounced[i] && breachVel[i].sqrMagnitude < 0.01f)
                {
                    breachStones[i].SetPositionAndRotation(breachPos[i], breachFlat[i]);
                    breachLive[i] = false;
                }
        }

        /// <summary>
        /// The thrown blocks (simple physics by code): they fly and tumble; one that comes down still over the wall lies on
        /// the broken top (the stump), the others bounce once on the paving (or glance off a brazier or the well) and settle
        /// flat where they stop, for the rest of the fight. The rubble grows out of the floor under the dust as the first
        /// blocks land.
        /// </summary>
        private void BreachStones(float dt, float now)
        {
            if (!wallBroken || breachMiddle == null) return;
            if (breachSwapAt > 0f && now >= breachSwapAt) SwapWall();
            if (breachHeapRenderer != null && now >= heapFrom && heapFrom > 0f)
            {
                if (!breachHeapRenderer.enabled)
                {
                    breachHeapRenderer.enabled = true;
                    if (now - heapFrom < 0.5f) DustRing(breachHeap.position + breachMiddle.forward * 1.2f, 1.6f, 8, 2.2f, 2.4f, 3.6f, 2.2f);
                }
                float k = QuestDragonFlight.EaseOut(Mathf.Clamp01((now - heapFrom) / Mathf.Max(0.05f, heapGrowSeconds)));
                breachHeap.localScale = new Vector3(1f, Mathf.Lerp(0.15f, 1f, k), 1f);
            }
            Vector3 into = breachMiddle.forward;
            // The wall's yard face: a block whose middle is still out over the wall lies on its broken top.
            float wallFace = Vector3.Dot(breachMiddle.position, into) + HalfAlong(breachBox, into);
            FxLibrary fx = FxLibrary.Instance;
            for (int i = 0; i < breachStones.Length; i++)
            {
                Transform stone = breachStones[i];
                if (stone == null || !breachLive[i] || now < breachDelay[i]) continue;
                if (!stone.gameObject.activeSelf) stone.gameObject.SetActive(true);
                Quaternion turn = stone.rotation;
                if (breachBounced[i] && breachVel[i].sqrMagnitude < 0.01f)
                {
                    // Settling: it tips over onto its flattest side, then lies still.
                    turn = Quaternion.Slerp(turn, breachFlat[i], Mathf.Clamp01(dt * 9f));
                    float rest = breachPos[i].y - LowestBelow(stone.rotation, breachHalf[i]);
                    breachPos[i].y = rest + LowestBelow(turn, breachHalf[i]);
                    stone.SetPositionAndRotation(breachPos[i], turn);
                    if (Quaternion.Angle(turn, breachFlat[i]) < 1f) breachLive[i] = false;
                    continue;
                }
                breachVel[i] += Vector3.down * (9.81f * dt);
                breachPos[i] += breachVel[i] * dt;
                turn = Quaternion.Euler(breachSpin[i] * dt) * turn;
                // A prop in the way: the stone glances off its side.
                foreach (Vector4 o in breachObstacles)
                {
                    float reach = o.z + Mathf.Max(breachHalf[i].x, breachHalf[i].z);
                    var off = new Vector3(breachPos[i].x - o.x, 0f, breachPos[i].z - o.y);
                    if (off.sqrMagnitude >= reach * reach || breachPos[i].y > o.w + breachHalf[i].y) continue;
                    Vector3 out_ = off.sqrMagnitude > 1e-6f ? off.normalized : -into;
                    breachPos[i] = new Vector3(o.x, breachPos[i].y, o.y) + out_ * reach;
                    Vector3 flat = Vector3.ProjectOnPlane(breachVel[i], Vector3.up);
                    if (Vector3.Dot(flat, out_) < 0f) flat -= 2f * Vector3.Dot(flat, out_) * out_;
                    breachVel[i] = flat * 0.4f + Vector3.up * breachVel[i].y;
                }
                float low = LowestBelow(turn, breachHalf[i]);
                bool overWall = Vector3.Dot(breachPos[i], into) < wallFace && breachVel[i].y < 0f;
                float ground = overWall ? BreachTopAt(breachPos[i]) : floorY;
                if (breachPos[i].y - low <= ground)
                {
                    breachPos[i].y = ground + low;
                    if (!overWall && !breachBounced[i] && breachVel[i].y < -2.5f)
                    {
                        breachVel[i] = new Vector3(breachVel[i].x * 0.4f + Random.Range(-0.4f, 0.4f), -breachVel[i].y * 0.22f, breachVel[i].z * 0.4f + Random.Range(-0.4f, 0.4f));
                        breachSpin[i] *= 0.4f;
                        breachBounced[i] = true;
                        if (fx != null && !blocksSettling) fx.Dust(breachPos[i], 0.35f, Vector3.up, 70f, 3, 1f, 1.2f, 1.6f);
                    }
                    else
                    {
                        breachVel[i] = Vector3.zero;
                        breachBounced[i] = true;
                        // Its flattest resting side: the one of its three axes that points most nearly up stays up.
                        Vector3 r = turn * Vector3.right, u = turn * Vector3.up, f = turn * Vector3.forward;
                        Vector3 axis = Mathf.Abs(u.y) >= Mathf.Abs(r.y) && Mathf.Abs(u.y) >= Mathf.Abs(f.y) ? u : Mathf.Abs(r.y) >= Mathf.Abs(f.y) ? r : f;
                        breachFlat[i] = Quaternion.FromToRotation(axis.y < 0f ? -axis : axis, Vector3.up) * turn;
                    }
                }
                stone.SetPositionAndRotation(breachPos[i], turn);
            }
        }
    }
}
