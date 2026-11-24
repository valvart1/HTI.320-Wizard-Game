using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The crystal, IGNITE's light and the victory (obstacle 4). Decision 48 (one gesture, one spell): the thrust's
    /// Ignite wakes it (it was Restoration's swipe up); the crystal itself keeps its own teal. The crystal's look is
    /// the shader Quest/Crystal on the level's crystal meshes; this script drives it and everything around it.
    ///  - powerless: smoky quartz with an ember deep inside (the shader does that by itself); while the wand
    ///    points at it, it stirs: the ember and the veils brighten and its edges take the crystal's teal
    ///  - the waking, as parts of the row's successSeconds (7 s):
    ///      0 s         the hand-off: Ignite's fire leaves the wand (an orange star and flare at the tip, the
    ///                  lantern's whoosh) and strikes where the wand aimed (a star, embers); the crystal answers
    ///                  in its teal: a flash and a ring where the spell lands; the whole crystal is awake at once, so
    ///                  it never stands there dark while the light is still at its foot; the light streaming from the
    ///                  wand into its foot turns from fire to teal
    ///      0 .. 5 s    light climbs from the foot to the tip, motes spiral up around the crystal faster and
    ///                  faster, the crystal's lamp and the sanctum's ambient light rise to 60 %
    ///      5 .. 6.5 s  the light spreads: the level's other restored lamps and glows come up as a wave outward
    ///      6.5 .. 7 s  crescendo: everything brightens, the view trembles
    ///  - the end of Act I (ActEnded(1); in short the victory follows at once): the burst (flash, rings in the air and over the floor, a fountain of sparks, a chord),
    ///    everything at 100 %; afterwards the crystal breathes, motes rise around it, and a few small shards
    ///    that the burst threw out circle it slowly
    /// The lamps, glows, ambient light and fog go through QuestLighting.
    /// </summary>
    public class QuestCrystalFx : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public QuestLighting lighting;
        public QuestTargetGlow targetGlow;   // tells how strongly the wand points at the crystal (may be null)
        public WandRig rig;
        public WandTip tip;
        [Tooltip("Small crystals with the crystal's material, switched off until the victory: they then circle the crystal.")]
        public Renderer[] shards = new Renderer[0];

        [Header("The crystal's size (set by the scene builder from its meshes)")]
        public float baseY = 0.9f;          // world height of the foot
        public float height = 2.5f;
        public float radius = 0.5f;

        [Header("Look")]
        [Tooltip("The crystal's inner light as a part of the spell's colour.")]
        public float brightness = 0.22f;
        [Tooltip("When the climb ends and when the spread ends, as parts of the spell's successSeconds.")]
        public float climbEnd = 5f / 7f, spreadEnd = 6.5f / 7f;
        [Tooltip("The circling shards: distance from the crystal's axis (added to its radius), seconds per round, size.")]
        public float shardOrbit = 0.75f, shardRoundSeconds = 16f, shardScale = 1.4f;

        private enum Phase { Powerless, Restoring, Restored }

        private Phase phase = Phase.Powerless;
        /// <summary>The crystal's own teal (no spell's colour since decision 48: Restoration is retired).</summary>
        private static readonly Tint CrystalTeal = new Tint(0x7F, 0xFF, 0xE0, 4f);
        private Tint tint = CrystalTeal;
        private Tint fire = new Tint(0xFF, 0x8A, 0x2A, 5f);      // the cast's colour (Ignite's) for the hand-off
        private MaterialPropertyBlock block;
        private float phaseAt, seconds = 7f;
        private float moteCarry, streamCarry, spiralAngle, sparkleAt, wake;
        private bool spreading;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int PowerId = Shader.PropertyToID("_Power");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int WakeId = Shader.PropertyToID("_Wake");
        private static readonly int BaseYId = Shader.PropertyToID("_BaseY");
        private static readonly int HeightId = Shader.PropertyToID("_Height");
        private static readonly int CoreId = Shader.PropertyToID("_Core");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            foreach (Renderer shard in shards) shard.enabled = false;
        }

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events != null)
            {
                events.SpellSucceeded += OnSpellSucceeded;
                events.ActEnded += OnActEnded;
                QuestSpellEntry spell = events.spells != null ? events.spells.For(QuestSpell.Ignite) : null;
                if (spell != null) fire = spell.tint;
            }
            Show(0f, 1f);
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.ActEnded -= OnActEnded;
        }

        private Vector3 Core => level.crystalCore.position;
        private Vector3 Foot => new Vector3(Core.x, baseY, Core.z);

        // The spell's colour, nearly white.
        private Vector4 HotColor()
        {
            Vector4 hot = tint.Hdr * 0.5f + new Vector4(2.5f, 2.5f, 2.5f, 0f);
            hot.w = 1f;
            return hot;
        }

        /// <summary>Writes the crystal's state to its meshes: power 0..1 = how far the light has climbed.</summary>
        private void Show(float power, float glow)
        {
            block.SetVector(ColorId, tint.Scaled(brightness));
            block.SetFloat(PowerId, power);
            block.SetFloat(GlowId, glow);
            block.SetFloat(WakeId, wake);
            block.SetFloat(BaseYId, baseY);
            block.SetFloat(HeightId, height);
            block.SetVector(CoreId, Core);      // the core and the ember lie on the crystal's axis
            foreach (Renderer visual in level.crystal.visuals) visual.SetPropertyBlock(block);
            // The circling shards are lit like the restored crystal, whatever their height.
            block.SetFloat(PowerId, 1f);
            block.SetFloat(BaseYId, -100f);
            block.SetFloat(HeightId, 1000f);
            foreach (Renderer shard in shards) shard.SetPropertyBlock(block);
        }

        // ---------------------------------------------------------------- the waking

        private void OnSpellSucceeded(QuestCast cast)
        {
            // The first crystal's effect follows its target: the final crystal's waking is QuestDawnFx's (Build 2).
            if (cast.target == null || cast.target != level.crystal || phase != Phase.Powerless) return;
            FxLibrary fx = FxLibrary.Instance;
            phase = Phase.Restoring;
            phaseAt = Time.time;
            QuestStageEntry row = QuestEvents.Instance != null && QuestEvents.Instance.spells != null ? QuestEvents.Instance.spells.Stage(cast.target.stage) : null;
            seconds = Mathf.Max(1f, row != null ? row.successSeconds : 7f);
            spreading = false;

            // The hand-off: Ignite's fire leaves the wand as at the lantern and strikes where the wand aimed.
            if (cast.spell != null) fire = cast.spell.tint;
            Vector3 from = rig.TipPosition;
            Vector3 struck = cast.aimPoint != Vector3.zero && Vector3.Distance(cast.aimPoint, Core) < height + 1f ? cast.aimPoint : Core;
            // On the crystal's face toward the wand, not inside it (the stars would be hidden in the crystal).
            Vector3 toWand = Vector3.ProjectOnPlane(from - struck, Vector3.up).normalized;
            struck = new Vector3(Core.x, struck.y, Core.z) + toWand * (radius + 0.15f);
            tip.Tint(fire.Hdr, 1f);
            fx.Star(from, fire.Scaled(0.6f), 0.08f, 0.4f, 0.18f, 250f);
            fx.Sparks(from, struck - from, 35f, 12, fire.color, 2f, 5f, 0.01f, 0.35f);      // small: next to the camera
            fx.lights.Flash(from + (struck - from).normalized * 0.4f, fire.color, 5f, 5f, 0.15f);
            fx.Star(struck, fire.Scaled(0.5f), 0.15f, 1.3f, 0.25f, 150f);
            fx.Embers(struck, 0.2f, 12, fire.color, 0.8f, 0.03f, 1f);
            ArenaAudio.Play(Sfx.BoltCast, from);
            fx.FloorRing(Foot, tint.Scaled(0.4f), 0.4f, 3.5f, 0.8f);
            fx.Glow(Foot, tint.Scaled(0.5f), 0.6f, 1.8f, 0.6f);
            // The hit itself: a white-teal flash in the crystal's heart, a ring around it, its outline flaring.
            Vector4 flash = HotColor() * 0.35f;
            flash.w = 1f;
            fx.Glow(Core, flash, 0.5f, 2.6f, 0.35f);
            fx.AirRing(Core, tint.Scaled(0.35f), 0.3f, 1.7f, 0.45f);
            if (targetGlow != null) targetGlow.Flash(level.crystal);
            wake = 1f;
            QuestAudio.Play(QuestSfx.CrystalRise, Core, 1f, 1f, 0.1f);      // a beat after the whoosh
        }

        private void UpdateRestoring()
        {
            FxLibrary fx = FxLibrary.Instance;
            float dt = Time.deltaTime;
            float part = Mathf.Clamp01((Time.time - phaseAt) / seconds);
            float climb = Mathf.Clamp01(part / climbEnd);
            float spread = Mathf.Clamp01((part - climbEnd) / (spreadEnd - climbEnd));
            float crescendo = Mathf.Clamp01((part - spreadEnd) / (1f - spreadEnd));
            // Starts and ends gently, but from the foot and not from below it: the first light shows at once.
            float power = Mathf.Lerp(0.09f, 1f, climb * climb * (3f - 2f * climb));
            wake = 1f;                                                  // the part above the light stays awake

            Show(power, 1f + 0.3f * spread + 1.2f * crescendo);
            // The lamp hangs beside the upper half of the crystal: it comes up slowly at first, so its light
            // does not show on the stone before the climbing light gets there.
            lighting.CrystalLight = 0.6f * power * power + 0.2f * spread + 0.3f * crescendo;
            lighting.Restored = 0.6f * power + 0.2f * spread + 0.15f * crescendo;
            lighting.Spread = spread;

            // The moment the light leaves the crystal: a ring runs out over the floor, a run of bells.
            if (spread > 0f && !spreading)
            {
                spreading = true;
                fx.FloorRing(Foot, tint.Scaled(0.5f), 0.6f, 9f, 1.2f);
                fx.AirRing(Core, tint.Scaled(0.3f), 0.4f, 2.4f, 0.5f);
                QuestAudio.Play(QuestSfx.CrystalSpread, Core);
            }

            // For the first moments light streams from the wand into the crystal's foot: Ignite's fire turning to teal.
            if (part < 0.2f)
            {
                streamCarry += dt * 40f;
                int stream = (int)streamCarry;
                streamCarry -= stream;
                Vector3 from = rig.TipPosition, to = Foot + Vector3.up * 0.3f;
                float distance = Vector3.Distance(from, to);
                Color light = Color.Lerp(fire.color, tint.color, Mathf.Clamp01(part / 0.12f));
                for (int i = 0; i < stream; i++)
                    fx.Emit(fx.motes, 1, from, 0.02f, to - from, 3f, 9f, 9f, light, 0.03f, distance / 9f);
            }

            // Motes spiral up around the crystal, faster and closer as the light climbs.
            float turn = Mathf.Lerp(1.5f, 7f, climb) + 4f * crescendo;        // radians per second
            float ring = radius + Mathf.Lerp(0.9f, 0.4f, climb);
            moteCarry += dt * (Mathf.Lerp(12f, 70f, climb) + 50f * crescendo);
            int n = (int)moteCarry;
            moteCarry -= n;
            for (int i = 0; i < n; i++)
            {
                spiralAngle += 2.4f;        // the golden angle: successive motes never line up
                float a = spiralAngle + Time.time * turn;
                Vector3 around = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 tangent = new Vector3(-around.z, 0f, around.x);
                Vector3 at = Foot + around * ring + Vector3.up * Random.Range(0f, 0.3f + power * height * 0.7f);
                Vector3 velocity = tangent * (turn * ring * 0.4f) + Vector3.up * Mathf.Lerp(0.8f, 2.2f, climb);
                fx.Emit(fx.motes, 1, at, 0.03f, velocity, 0f, velocity.magnitude, velocity.magnitude,
                        Random.value < 0.25f ? Color.white : tint.color, 0.05f, 1.5f);
            }

            // The tip keeps Ignite's fire for a moment, then takes the crystal's light.
            tip.Tint(Vector4.Lerp(fire.Hdr, tint.Hdr, Mathf.Clamp01((Time.time - phaseAt - 0.3f) / 0.6f)), 0.7f);
            CameraFeedback feedback = CameraFeedback.Instance;
            if (feedback != null)
            {
                feedback.HoldFov(-1.5f * power - 1.5f * crescendo);           // the view leans in
                if (crescendo > 0f) feedback.Rumble(0.22f, 0.15f);
            }
            if (PostPulse.Instance != null) PostPulse.Instance.Hold(PostBeat.Charge, 0.4f * power);
        }

        // ---------------------------------------------------------------- victory

        /// <summary>
        /// Act I has ended (the crystal's success time is over): the burst. In short the victory follows at once;
        /// in medium and full the vision and the stair follow (Build 2) and the crystal's light belongs to the next
        /// act's lighting from here on.
        /// </summary>
        private void OnActEnded(int act, bool questGoesOn)
        {
            if (act != 1 || phase == Phase.Restored) return;
            FxLibrary fx = FxLibrary.Instance;
            Vector3 core = Core, foot = Foot;
            phase = Phase.Restored;
            phaseAt = Time.time;
            sparkleAt = Time.time + 1.5f;

            lighting.Restored = 1f;
            lighting.CrystalLight = 1f;
            lighting.Spread = 1f;

            // In medium and full the burst pours into the vision's beam (QuestVisionFx): no flash, no frozen frame,
            // no exposure jump over the vision (3.5). In short (the victory follows) the burst is today's.
            bool vision = questGoesOn;
            // The flash and the star run on unscaled time: they are what the frozen frame shows.
            if (!vision)
            {
                HitStop.Freeze(0.06f);
                fx.Glow(core, HotColor(), 2.5f, 6f, 0.16f, true);
                fx.Star(core, HotColor(), 1.5f, 6.5f, 0.45f, 60f, true);
                fx.Streak(core, tint.Scaled(0.6f), 3f, 11f, 0.32f, true);
            }
            // Rings in the air and over the floor, one after the other.
            for (int i = 0; i < 3; i++)
            {
                Ring(core, false, 0.4f, 2.5f + i * 1.6f, 0.5f + i * 0.2f, i * 0.12f, tint.Scaled(0.5f - i * 0.12f));
                Ring(foot, true, 0.5f, 6f + i * 4f, 0.9f + i * 0.3f, i * 0.15f, tint.Scaled(0.6f - i * 0.15f));
            }
            // A fountain of sparks from the tip, shards and embers from the body.
            fx.Sparks(core + Vector3.up * (height * 0.45f), Vector3.up, 28f, 90, tint.color, 4f, 10f, 0.045f, 1.4f);
            fx.Sparks(core, Vector3.up, 180f, 40, Color.white, 2f, 6f, 0.03f, 0.8f);
            fx.Shards(core, radius + 0.3f, Vector3.up, 180f, 24, tint.color, 2.5f, 0.18f, 1.1f);
            fx.Embers(core, radius + 0.4f, 30, tint.color, 1.4f, 0.04f, 3f);
            fx.lights.Flash(core, tint.color, vision ? 20f : 60f, 22f, 1.2f);

            if (CameraFeedback.Instance != null)
            {
                CameraFeedback.Instance.AddTrauma(vision ? 0.2f : 0.5f);
                if (!vision) CameraFeedback.Instance.KickFov(4f);
            }
            if (PostPulse.Instance != null && !vision)
            {
                // -arena-reduce-flash: no exposure jump, only the short distortion of an impact.
                if (ArenaCommandLine.ReduceFlash) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.01f, 0.08f, 0.2f);
                else PostPulse.Instance.Pulse(PostBeat.LightningFlash, 0.02f, 0.08f, 0.5f);
            }
            if (RoomReactions.Instance != null) RoomReactions.Instance.FlareFlames(1.5f);
            QuestAudio.Play(QuestSfx.VictoryChord, core);
        }

        private static void Ring(Vector3 position, bool onFloor, float startRadius, float endRadius, float life, float delay, Vector4 hdrColor)
        {
            FxLibrary fx = FxLibrary.Instance;
            CardSpec spec = CardSpec.Default;
            spec.texture = fx.assets.ring;
            spec.position = onFloor ? new Vector3(position.x, 0.03f, position.z) : position;
            spec.facing = onFloor ? CardFacing.Floor : CardFacing.Camera;
            spec.flat = onFloor;
            spec.color = hdrColor;
            spec.startSize = startRadius / 0.42f;       // the ring sits at 0.42 of the texture
            spec.endSize = endRadius / 0.42f;
            spec.life = life;
            spec.delay = delay;
            spec.growPower = 3f;
            fx.cards.Spawn(spec);
        }

        private void UpdateRestored()
        {
            FxLibrary fx = FxLibrary.Instance;
            float age = Time.time - phaseAt;
            float burst = Mathf.Exp(-age * 1.5f);                               // the burst settles in about two seconds
            float breath = Mathf.Sin(Time.time * (Mathf.PI * 2f * 0.25f));      // one breath every four seconds
            Show(1f, 1.3f + 1.3f * burst + 0.15f * breath);
            lighting.Breath = 1f + 0.4f * burst + 0.08f * breath;
            // The tone belongs to the sanctum: full within 7 m of the crystal (the station), gone 14 m away (up the stair),
            // so it does not play on under Acts II and III.
            Camera view = Camera.main;
            float near = view != null ? 1f - Mathf.Clamp01((Vector3.Distance(view.transform.position, Core) - 7f) / 7f) : 1f;
            if (near > 0f) QuestAudio.Hold(QuestLoop.CrystalTone, 0.22f * near * near);

            // Motes rise slowly around the crystal; now and then a facet sparkles.
            moteCarry += Time.deltaTime * 12f;
            int n = (int)moteCarry;
            moteCarry -= n;
            for (int i = 0; i < n; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                Vector3 at = Foot + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (radius + Random.Range(0.2f, 1.4f)) + Vector3.up * Random.Range(0f, height);
                fx.Motes(at, 0.05f, Vector3.up, 20f, 1, tint.color, 0.5f, 0.05f, 2.5f);
            }
            UpdateShards(age);
            if (Time.time >= sparkleAt)
            {
                sparkleAt = Time.time + Random.Range(0.8f, 1.8f);
                Vector3 at = Foot + new Vector3(Random.Range(-radius, radius) * 0.6f, Random.Range(0.2f, 1f) * height, -radius * 0.5f);
                fx.Star(at, tint.Scaled(0.7f), 0.1f, 0.55f, 0.35f, 90f);
            }
        }

        /// <summary>
        /// The shards leave the crystal's middle in the first second and a half and then circle it, each at its
        /// own height and pace, bobbing and turning slowly.
        /// </summary>
        private void UpdateShards(float age)
        {
            for (int i = 0; i < shards.Length; i++)
            {
                float arrive = Mathf.Clamp01((age - 0.15f * i) / 1.5f);
                bool show = arrive > 0f;
                if (shards[i].enabled != show) shards[i].enabled = show;
                if (!show) continue;
                float ease = 1f - (1f - arrive) * (1f - arrive);
                float part = i / (float)shards.Length;
                // Alternate shards go round the other way, a little faster the nearer they are.
                float around = (part + age / shardRoundSeconds * (1f + 0.35f * (i % 3))) * Mathf.PI * 2f * (i % 2 == 0 ? 1f : -1f);
                float distance = (radius + shardOrbit + 0.25f * Mathf.Sin(i * 2.4f)) * ease;
                float up = Mathf.Lerp(0f, (0.25f + 0.5f * Mathf.Repeat(part * 2.6f, 1f)) * height, ease) + 0.08f * Mathf.Sin(Time.time * 0.9f + i * 1.9f);
                Transform shard = shards[i].transform;
                shard.position = new Vector3(Core.x, baseY, Core.z) + new Vector3(Mathf.Cos(around), 0f, Mathf.Sin(around)) * distance + Vector3.up * up;
                shard.rotation = Quaternion.Euler(18f * Mathf.Sin(i * 1.3f), Time.time * (25f + 9f * i), 12f * Mathf.Cos(i * 2.2f));
                float size = shardScale * (0.75f + 0.5f * Mathf.Repeat(i * 0.37f, 1f)) * ease;
                shard.localScale = new Vector3(size, size, size);
            }
        }

        /// <summary>Powerless: the crystal stirs while the wand points at it, with a slow pulse, and settles when it leaves.</summary>
        private void UpdatePowerless()
        {
            float aimed = targetGlow != null ? Mathf.Clamp01(targetGlow.Level(level.crystal)) : 0f;
            float goal = aimed * (0.55f + 0.15f * Mathf.Sin(Time.unscaledTime * 3f));
            float next = Mathf.MoveTowards(wake, goal, Time.unscaledDeltaTime * 2.5f);
            if (Mathf.Approximately(next, wake)) return;     // nothing changes while nobody aims: the renderers are left alone
            wake = next;
            Show(0f, 1f);
        }

        private void Update()
        {
            if (phase == Phase.Powerless) UpdatePowerless();
            else if (phase == Phase.Restoring) UpdateRestoring();
            else if (phase == Phase.Restored) UpdateRestored();
        }
    }
}
