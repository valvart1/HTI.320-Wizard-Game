using KinectWand;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// LEVITATE (gesture: swipe up). Three beats:
    ///  - anticipation (0.35 s): a rune circle draws itself under the target, threads of light pull taut
    ///    around it, it trembles, pebbles and motes start to rise, a tether joins wand and target
    ///  - lift and hover: it rises 1.5 m (with a little overshoot), tumbles slowly and follows the wand:
    ///    left/right from the wand's screen position relative to where the gesture started, height from
    ///    how high the wand points. Fast wand moves make it swing. Its moon shadow slides over the floor.
    ///  - release (3.2 s after the cast): the threads snap upward, it falls, lands in a ring of dust and
    ///    wobbles to rest
    /// </summary>
    public class LevitateSpell : MonoBehaviour, IPrewarm
    {
        private const int TetherPoints = 20;

        [Header("Scene references")]
        public WandRig rig;
        public WandTip tip;
        public AimService aim;
        public LineRenderer tether;

        [Header("Timing and motion")]
        public float anticipation = 0.35f;
        public float holdUntil = 3.2f;          // seconds after the cast
        public float fallSeconds = 0.45f;
        public float liftHeight = 1.3f;
        public float steerRange = 4f;           // metres of sideways travel per screen width
        public float springFrequency = 1.2f;
        [Range(0f, 1f)] public float springDamping = 0.5f;

        private enum Phase { Idle, Anticipation, Hover, Falling }

        private Phase phase;
        private ArenaTarget target;
        private float castAt, phaseAt, power;
        private Vector2 latched;
        private Vector3 offset, velocity, fallFrom;
        private float spin, spinVelocity, tumblePhase;
        private Light glow;
        private readonly int[] ringCards = new int[3];
        private int circleCard, columnCard, underCard;
        private float moteCarry, threadTimer;
        private readonly Vector3[] tetherPoints = new Vector3[TetherPoints];
        private WandInput wand;

        private void Start()
        {
            wand = WandInput.Instance;
            tether.enabled = false;
        }

        public void Cast(ArenaTarget castTarget, float castPower)
        {
            if (phase != Phase.Idle) Drop(true);
            target = castTarget;
            power = castPower;
            phase = Phase.Anticipation;
            castAt = phaseAt = Time.time;
            latched = aim.LatchedPoint;
            offset = velocity = Vector3.zero;
            spin = spinVelocity = 0f;
            target.BeginLift();
            target.WasHit += OnTargetHit;

            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            Vector3 feet = target.transform.position;
            tip.Tint(palette.levitate.Hdr, 1f);

            // The rune circle draws itself around the target's feet and stays until the landing.
            CardSpec circle = CardSpec.Default;
            circle.texture = fx.assets.runeRingA;
            circle.position = new Vector3(feet.x, 0.03f, feet.z);
            circle.facing = CardFacing.Floor;
            circle.flat = true;
            circle.color = palette.levitate.Scaled(1.0f);
            circle.startSize = circle.endSize = 2.6f;
            circle.life = holdUntil + fallSeconds;
            circle.wipeIn = anticipation;
            circle.fadeIn = 0f;
            circle.fadePower = 0.3f;
            circle.spin = 25f;
            circleCard = fx.cards.Spawn(circle);

            // Ten threads of light pull taut around it.
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 0.2f;
                CardSpec thread = CardSpec.Default;
                thread.texture = fx.assets.streak;
                thread.position = feet + new Vector3(Mathf.Cos(a) * 0.62f, 1.3f, Mathf.Sin(a) * 0.62f);
                thread.color = palette.levitateDeep.Scaled(0.5f);
                thread.startSize = 0.6f;
                thread.endSize = 2.8f;
                thread.aspect = 0.012f;
                thread.growPower = 4f;
                thread.life = anticipation + 0.5f;
                thread.fadeIn = 0.3f;
                thread.fadePower = 1f;
                thread.delay = i * 0.02f;
                thread.velocity = Vector3.up * 0.4f;
                fx.cards.Spawn(thread);
            }
            fx.Debris(feet + Vector3.up * 0.05f, Vector3.up, 30f, 8, new Color(0.45f, 0.45f, 0.5f), 0.4f, 1.2f, 0.035f, 1.6f);
        }

        // A bolt or a strike while it floats sets it spinning.
        private void OnTargetHit(Vector3 direction, float strength)
        {
            spinVelocity += 260f * strength * (direction.x >= 0f ? 1f : -1f);
            velocity += new Vector3(direction.x, 0.2f, direction.z) * (1.2f * strength);
        }

        private void Update()
        {
            if (phase == Phase.Idle) return;
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            float dt = Time.deltaTime;
            float age = Time.time - castAt;
            Vector3 home = target.transform.position;
            Vector3 body = target.AimPoint;

            switch (phase)
            {
                case Phase.Anticipation:
                {
                    // It trembles on the spot.
                    float k = age / anticipation;
                    Vector3 tremble = new Vector3(Mathf.Sin(Time.time * 70f), 0f, Mathf.Cos(Time.time * 83f)) * (0.012f * k);
                    target.SetLiftPose(tremble + Vector3.up * (0.02f * k), Quaternion.identity);
                    if (age >= anticipation) BeginHover();
                    break;
                }

                case Phase.Hover:
                {
                    // Where it should float: steered by the wand.
                    Vector2 screen = wand != null ? wand.ScreenPoint : latched;
                    float steer = wand != null && wand.IsTracked ? 1f : 0f;
                    float x = Mathf.Clamp((screen.x - latched.x) * steerRange, -3f, 3f) * steer;
                    float y = Mathf.Lerp(liftHeight, Mathf.Clamp(liftHeight + (screen.y - 0.5f) * 1.6f, 0.6f, 2.0f), steer);
                    // A first overshoot of about 8 % comes from the spring itself (it is underdamped).
                    Vector3 goal = new Vector3(x, y + Mathf.Sin(Time.time * 1.7f) * 0.05f, 0f);
                    float w = springFrequency * Mathf.PI * 2f;
                    velocity += (w * w * (goal - offset) - 2f * springDamping * w * velocity) * dt;
                    // Fast wand moves give it a shove.
                    if (steer > 0f) velocity += new Vector3(rig.TipVelocity.x, rig.TipVelocity.y * 0.5f, 0f) * (1.5f * dt);
                    offset += velocity * dt;

                    spinVelocity = Mathf.MoveTowards(spinVelocity, 20f, dt * 120f);
                    spin += spinVelocity * dt;
                    tumblePhase += dt;
                    Quaternion tumble = Quaternion.Euler(Mathf.Sin(tumblePhase * 0.9f) * 9f - velocity.z * 4f, spin,
                                                         Mathf.Sin(tumblePhase * 0.7f + 1f) * 8f - velocity.x * 6f);
                    target.SetLiftPose(offset, tumble);

                    Sustain(fx, palette, home, body, dt);
                    if (age >= holdUntil) BeginFall();
                    break;
                }

                case Phase.Falling:
                {
                    float k = Mathf.Clamp01((Time.time - phaseAt) / fallSeconds);
                    offset = Vector3.Lerp(fallFrom, Vector3.zero, k * k);
                    spin = Mathf.LerpAngle(spin, Mathf.Round(spin / 360f) * 360f, k);
                    target.SetLiftPose(offset, Quaternion.Euler(0f, spin, 0f));
                    UpdateTether(1f - k);
                    if (k >= 1f) Land();
                    break;
                }
            }
        }

        private void BeginHover()
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            phase = Phase.Hover;
            phaseAt = Time.time;
            Vector3 feet = target.transform.position;

            ArenaAudio.Play(Sfx.LevitateRise, feet + Vector3.up);
            fx.FloorRing(feet, palette.levitate.Scaled(0.5f), 1f, 4f, 0.6f);
            fx.Dust(feet + Vector3.up * 0.1f, 0.3f, Vector3.up, 80f, 8, 0.8f, 0.5f, 1.4f);
            if (glow != null) fx.lights.Release(glow, 0.1f);
            glow = fx.lights.Hold(feet + Vector3.up * 0.4f, palette.levitate.color, 10f * power, 9f);
            if (FloorPulse.Instance != null) FloorPulse.Instance.Pulse(feet, palette.levitate, "levitate");

            // A soft column of light from the rune circle up through the target.
            float remaining = holdUntil - anticipation;
            CardSpec column = CardSpec.Default;
            column.texture = fx.assets.glow;
            column.position = feet + Vector3.up * 1.7f;
            column.color = palette.levitateDeep.Scaled(0.18f);
            column.startSize = 1.5f;
            column.endSize = 4.2f;
            column.aspect = 0.3f;
            column.growPower = 4f;
            column.life = remaining + 0.2f;
            column.fadeIn = 0.1f;
            column.fadePower = 0.3f;
            columnCard = fx.cards.Spawn(column);

            // A glow under the floating target, as if the light carried it.
            CardSpec under = CardSpec.Default;
            under.texture = fx.assets.glow;
            under.follow = target.aimPoint;
            under.position = new Vector3(0f, -0.55f, 0f);
            under.color = palette.levitate.Scaled(0.4f);
            under.startSize = 0.3f;
            under.endSize = 1.9f;
            under.growPower = 4f;
            under.life = remaining + 0.2f;
            under.fadeIn = 0.1f;
            under.fadePower = 0.3f;
            underCard = fx.cards.Spawn(under);

            // Three rune rings turn around it at different heights, alternating direction.
            for (int i = 0; i < 3; i++)
            {
                CardSpec ring = CardSpec.Default;
                ring.texture = fx.assets.runeRingB;
                ring.follow = target.aimPoint;
                ring.position = new Vector3(0f, -0.75f + i * 0.55f, 0f);
                ring.facing = CardFacing.Floor;
                ring.flat = true;
                ring.color = (i == 1 ? palette.levitateDeep : palette.levitate).Scaled(1.0f);
                ring.startSize = 0.6f;
                ring.endSize = 1.9f - i * 0.25f;
                ring.growPower = 4f;
                ring.life = remaining + 0.15f;
                ring.fadeIn = 0.08f;
                ring.fadePower = 0.3f;
                ring.spin = (i % 2 == 0 ? 70f : -95f);
                ringCards[i] = fx.cards.Spawn(ring);
            }
            tether.enabled = true;
        }

        private void Sustain(FxLibrary fx, SpellPalette palette, Vector3 home, Vector3 body, float dt)
        {
            target.AuraOverlay(palette.levitate.Hdr, 0.9f);
            // The pad's pitch follows the height.
            ArenaAudio.Hold(SfxLoop.LevitatePad, 0.3f, Mathf.Lerp(0.8f, 1.35f, Mathf.InverseLerp(0.8f, 2.6f, offset.y)));
            if (glow != null)
            {
                // Between the rune circle and the target, a little toward the player: lights the floor and its underside.
                glow.transform.position = new Vector3(body.x, Mathf.Max(0.6f, body.y * 0.45f), body.z - 0.6f);
                glow.intensity = 10f * power * (0.85f + 0.15f * Mathf.Sin(Time.time * 4f));
            }

            // Motes climb in a helix around it; dust trickles from its underside.
            moteCarry += dt * 40f;
            int n = (int)moteCarry;
            moteCarry -= n;
            for (int i = 0; i < n; i++)
            {
                float a = Time.time * 3f + i * 2.1f;
                Vector3 around = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 tangent = new Vector3(-around.z, 0f, around.x);
                fx.Emit(fx.motes, 1, new Vector3(body.x, 0.1f, body.z) + around * 0.75f, 0.03f, tangent * 0.9f + Vector3.up * 1.1f, 0f, 1f, 1f,
                        Random.value < 0.3f ? palette.levitateMote.color : palette.levitate.color, 0.05f, 1.6f);
            }
            if (Random.value < dt * 6f) fx.Dust(body + Vector3.down * 0.8f, 0.15f, Vector3.down, 20f, 1, 0.5f, 0.18f, 0.9f);

            // Threads of light rise from the rune circle past the target.
            threadTimer -= dt;
            if (threadTimer <= 0f)
            {
                threadTimer = 0.16f;
                float a = Random.value * Mathf.PI * 2f;
                CardSpec thread = CardSpec.Default;
                thread.texture = fx.assets.streak;
                thread.position = new Vector3(home.x + Mathf.Cos(a) * 0.85f, 0.9f, home.z + Mathf.Sin(a) * 0.85f);
                thread.color = palette.levitateDeep.Scaled(0.55f);
                thread.startSize = 1.4f;
                thread.endSize = 2.4f;
                thread.aspect = 0.014f;
                thread.life = 0.9f;
                thread.fadeIn = 0.25f;
                thread.fadePower = 1f;
                thread.velocity = Vector3.up * 1.6f;
                fx.cards.Spawn(thread);
            }

            // The moonlight itself turns rose while the spell holds.
            if (MoonBeams.Instance != null) MoonBeams.Instance.Tint(palette.levitate.color, 0.6f);

            RoomReactions room = RoomReactions.Instance;
            if (room != null) room.StretchFlames(1.4f);
            if (PostPulse.Instance != null) PostPulse.Instance.Hold(PostBeat.Levitate, 1f);
            CameraFeedback feedback = CameraFeedback.Instance;
            if (feedback != null)
            {
                feedback.HoldPitch(1.2f);
                feedback.HoldFov(1.5f);
            }
            UpdateTether(1f);
        }

        /// <summary>The tether sags between wand and target; pulling fast stretches it straight.</summary>
        private void UpdateTether(float strength)
        {
            Vector3 from = rig.TipPosition, to = target.AimPoint;
            float sag = Mathf.Lerp(0.9f, 0.1f, Mathf.Clamp01(rig.Speed / 1.5f)) * strength;
            Vector3 middle = (from + to) * 0.5f + Vector3.down * sag;
            for (int i = 0; i < TetherPoints; i++)
            {
                float k = i / (float)(TetherPoints - 1);
                Vector3 p = (1f - k) * (1f - k) * from + 2f * (1f - k) * k * middle + k * k * to;
                p += Vector3.up * (Mathf.Sin(k * 14f - Time.time * 9f) * 0.015f * Mathf.Sin(k * Mathf.PI));
                tetherPoints[i] = p;
            }
            tether.positionCount = TetherPoints;
            tether.SetPositions(tetherPoints);
            Color c = FxLibrary.Instance.Palette.levitate.color * strength;
            c.a = 1f;
            tether.startColor = c * 0.6f;
            tether.endColor = c;
        }

        private void BeginFall()
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            phase = Phase.Falling;
            phaseAt = Time.time;
            fallFrom = offset;
            ArenaAudio.Play(Sfx.LevitateDrop, target.AimPoint, 0.7f);
            if (glow != null) { fx.lights.Release(glow, fallSeconds); glow = null; }
            foreach (int card in ringCards) fx.cards.Stop(card, 0.2f);
            fx.cards.Stop(columnCard, 0.3f);
            fx.cards.Stop(underCard, 0.2f);

            // The threads snap upward.
            Vector3 body = target.AimPoint;
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 0.2f;
                CardSpec thread = CardSpec.Default;
                thread.texture = fx.assets.streak;
                thread.position = body + new Vector3(Mathf.Cos(a) * 0.6f, 0.3f, Mathf.Sin(a) * 0.6f);
                thread.color = palette.levitateDeep.Scaled(0.5f);
                thread.startSize = 1.6f;
                thread.endSize = 2.6f;
                thread.aspect = 0.012f;
                thread.life = 0.3f;
                thread.velocity = Vector3.up * 7f;
                fx.cards.Spawn(thread);
            }
        }

        private void Land()
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            Vector3 feet = target.transform.position;
            Drop(false);
            ArenaAudio.Play(Sfx.Thud, feet);

            // A ring of dust, a few pebbles, the rune circle breaks into fragments.
            for (int i = 0; i < 30; i++)
            {
                float a = i * Mathf.PI * 2f / 30f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0.12f, Mathf.Sin(a));
                fx.Dust(feet + outward * 0.35f + Vector3.up * 0.1f, 0.05f, outward, 12f, 1, 2.2f, 0.55f, 1.1f);
            }
            fx.Debris(feet + Vector3.up * 0.1f, Vector3.up, 70f, 12, new Color(0.45f, 0.45f, 0.5f), 1f, 3f, 0.04f, 1.4f);
            fx.Shards(feet + Vector3.up * 0.05f, 0.9f, Vector3.up, 60f, 14, palette.levitate.color, 1.2f, 0.16f, 0.7f);
            fx.FloorRing(feet, palette.levitate.Scaled(0.4f), 0.5f, 2.6f, 0.4f);
            target.Hit(new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)), 0.35f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.3f);
        }

        /// <summary>Lets go of the target. immediate = a new cast interrupts this one.</summary>
        private void Drop(bool immediate)
        {
            FxLibrary fx = FxLibrary.Instance;
            if (target != null)
            {
                target.WasHit -= OnTargetHit;
                target.EndLift();
            }
            if (glow != null) { fx.lights.Release(glow, 0.2f); glow = null; }
            fx.cards.Stop(circleCard, 0.25f);
            if (immediate)
            {
                foreach (int card in ringCards) fx.cards.Stop(card, 0.1f);
                fx.cards.Stop(columnCard, 0.1f);
                fx.cards.Stop(underCard, 0.1f);
            }
            tether.enabled = false;
            phase = Phase.Idle;
        }

        public void PrewarmBegin()
        {
            tetherPoints[0] = new Vector3(0f, 1f, 5f);
            for (int i = 1; i < TetherPoints; i++) tetherPoints[i] = tetherPoints[0] + Vector3.up * (i * 0.05f);
            tether.positionCount = TetherPoints;
            tether.SetPositions(tetherPoints);
            tether.enabled = true;
        }

        public void PrewarmEnd()
        {
            if (phase == Phase.Idle) tether.enabled = false;
        }
    }
}
