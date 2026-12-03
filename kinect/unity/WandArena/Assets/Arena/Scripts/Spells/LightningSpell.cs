using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// LIGHTNING (gesture: zigzag). Three beats:
    ///  - anticipation (0.18 s): the picture dims, flames gutter, arcs crawl on the wand tip and a violet
    ///    ring closes in under the target
    ///  - strike (0.22 s): two bolts meet on the target, one from the wand and a thicker one down the
    ///    target's own moonbeam from its window. They flicker on-off-on (at most two flashes; one with
    ///    -arena-reduce-flash). On the lit frames the moon itself flares (MoonBeams.Flash), so the windows,
    ///    shafts and floor pools light up and the targets throw hard shadows.
    ///  - aftermath: the target convulses with arcs over it, arcs jump to the other targets and skitter over
    ///    the floor, a Lichtenberg scorch glows, dust falls through the beam, the picture recovers slowly.
    /// All timing is on unscaled time, so the hit-stop does not stretch the flicker.
    /// </summary>
    public class LightningSpell : MonoBehaviour, IPrewarm
    {
        private const int MainPoints = 33, SmallPoints = 17, TipPoints = 9;

        [Header("Scene references")]
        public WandRig rig;
        public WandTip tip;
        public AimService aim;                  // for the other targets (chain arcs)
        public LineRenderer beamCore, beamHalo; // the bolt down the moonbeam
        public LineRenderer wandCore, wandHalo; // the arc from the wand
        public LineRenderer[] branches;         // side branches, later reused as floor arcs
        public LineRenderer[] chains;           // arcs to the other targets
        public LineRenderer[] tipArcs;          // small arcs on the wand tip

        [Header("Timing (seconds)")]
        public float anticipation = 0.18f;
        public float strike = 0.22f;
        public float rerollInterval = 0.04f;
        public float windowY = 9f;

        private enum Phase { Idle, Anticipation, Strike, Aftermath }

        private Phase phase;
        private float startedAt, lastRoll;
        private ArenaTarget target;
        private float power;
        private Light strikeLight;
        private readonly Vector3[] main = new Vector3[MainPoints];
        private readonly Vector3[] small = new Vector3[SmallPoints];
        private readonly Vector3[] tiny = new Vector3[TipPoints];
        private readonly Vector3[] beamPath = new Vector3[MainPoints];
        private float afterimage;
        private bool chainA, chainB;
        private ArenaTarget otherA, otherB;
        private float flashLevel = 1f;

        private void Awake()
        {
            flashLevel = ArenaCommandLine.ReduceFlash ? 0.5f : 1f;
            HideAll();
        }

        public void Cast(ArenaTarget castTarget, float castPower)
        {
            // A new cast replaces one that is still playing.
            EndStrike();
            target = castTarget;
            power = castPower;
            phase = Phase.Anticipation;
            startedAt = Time.unscaledTime;
            lastRoll = 0f;
            chainA = chainB = false;
            afterimage = 0f;

            otherA = otherB = null;
            foreach (ArenaTarget candidate in aim.targets)
            {
                if (candidate == target) continue;
                if (otherA == null) otherA = candidate; else otherB = candidate;
            }

            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            Vector3 feet = target.transform.position;
            fx.FloorRing(feet, palette.lightningFringe.Scaled(0.5f), 2.5f, 0.6f, anticipation + 0.05f);
            tip.Tint(palette.lightningFringe.Hdr, 1f);
            ArenaAudio.Play(Sfx.LightningTicks, rig.TipPosition, 0.7f);
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.LightningDim, 0.05f, anticipation - 0.05f, 0.08f);
            if (RoomReactions.Instance != null) RoomReactions.Instance.DimFlames(0.5f, 1.2f);
        }

        private void Update()
        {
            if (phase == Phase.Idle) return;
            float age = Time.unscaledTime - startedAt;
            switch (phase)
            {
                case Phase.Anticipation:
                    RollTipArcs(age);
                    if (age >= anticipation) BeginStrike();
                    break;
                case Phase.Strike:
                    UpdateStrike(age - anticipation);
                    break;
                case Phase.Aftermath:
                    UpdateAftermath(age - anticipation - strike);
                    break;
            }
        }

        // ---------------------------------------------------------------- anticipation

        private void RollTipArcs(float age)
        {
            if (age - lastRoll < rerollInterval && tipArcs[0].enabled) return;
            lastRoll = age;
            Color color = FxLibrary.Instance.Palette.lightningFringe.color;
            foreach (LineRenderer arc in tipArcs)
            {
                Vector3 from = rig.TipPosition - rig.TipDirection * Random.Range(0f, 0.1f);
                Vector3 to = rig.TipPosition + Random.onUnitSphere * Random.Range(0.05f, 0.11f);
                LightningPath.Generate(tiny, TipPoints, from, to, 0.25f);
                Show(arc, tiny, TipPoints, 0.006f, color);
            }
        }

        // ---------------------------------------------------------------- strike

        private void BeginStrike()
        {
            phase = Phase.Strike;
            lastRoll = -1f;
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            Vector3 at = target.AimPoint;
            Vector3 feet = target.transform.position;

            HitStop.Freeze(0.06f);
            ArenaAudio.Play(Sfx.LightningCrack, at);
            ArenaAudio.Play(Sfx.Thunder, at + Vector3.up * 4f, 0.9f, 1f, 0.12f);
            CameraFeedback feedback = CameraFeedback.Instance;
            if (feedback != null)
            {
                feedback.AddTrauma(0.75f * power);
                feedback.KickRoll(Random.value < 0.5f ? 1.2f : -1.2f);
                feedback.KickFov(-2.5f);
                feedback.Rumble(0.2f, 1.2f);
            }

            target.Shock(1.2f);
            target.ArcOverlay(palette.lightningFringe.Hdr, 1f, 1.3f);
            target.Hit(Vector3.forward, 0.35f);
            strikeLight = fx.lights.Hold(at + new Vector3(0f, 0.6f, -0.5f), palette.lightningFringe.color, 25f * power * flashLevel, 14f);

            fx.Glow(at, palette.lightningCore.Scaled(0.25f), 2f, 3.4f, 0.14f, true);
            fx.Streak(at, palette.lightningFringe.Scaled(0.9f), 4f, 10f * power, 0.22f, true);
            fx.Sparks(at, Vector3.up, 180f, Mathf.RoundToInt(36 * power), palette.lightningFringe.color, 2f, 8f, 0.035f, 0.6f);
            fx.Sparks(feet + Vector3.up * 0.05f, Vector3.up, 80f, 14, Color.white, 1f, 4f, 0.03f, 0.5f);
            if (ScorchPool.Instance != null) ScorchPool.Instance.Fern(feet + Vector3.back * 0.5f, 3.4f, 6f);
            if (FloorPulse.Instance != null) FloorPulse.Instance.Pulse(feet, palette.lightningFringe, "lightning");

            // Shaken loose from the vault: dust and a few pebbles fall through the beam above the target.
            Vector3 above = feet + Vector3.up * 5.5f;
            fx.Emit(fx.motes, 40, above, 0.7f, Vector3.down, 15f, 0.5f, 1.4f, new Color(0.8f, 0.85f, 1f), 0.03f, 3.5f);
            fx.Debris(above, Vector3.down, 25f, 6, new Color(0.5f, 0.5f, 0.52f), 0.5f, 1.5f, 0.05f, 2.5f);
        }

        private void UpdateStrike(float t)
        {
            // Flicker: lit, dark, lit. With -arena-reduce-flash there is one shorter flash.
            bool lit = ArenaCommandLine.ReduceFlash ? t < 0.12f : t < 0.07f || t >= 0.10f;
            if (t >= strike) { BeginAftermath(); return; }

            MoonBeams moon = MoonBeams.Instance;
            if (moon != null) moon.Flash = lit ? flashLevel : 0f;
            if (lit && PostPulse.Instance != null) PostPulse.Instance.Hold(PostBeat.LightningFlash, flashLevel);
            if (strikeLight != null) strikeLight.intensity = lit ? 25f * power * flashLevel : 1.5f;

            SetStrikeLines(lit);
            if (lit && (lastRoll < 0f || t - lastRoll >= rerollInterval))
            {
                lastRoll = t;
                RollBolts();
            }

            // Arcs jump to the other targets a moment later; they twitch.
            if (!chainA && t >= 0.06f && otherA != null) { chainA = true; Chain(chains[0], otherA); }
            if (!chainB && t >= 0.12f && otherB != null) { chainB = true; Chain(chains[1], otherB); }
            if (chainA && t >= 0.16f) chains[0].enabled = false;
        }

        private void RollBolts()
        {
            SpellPalette palette = FxLibrary.Instance.Palette;
            Vector3 at = target.AimPoint;
            Vector3 top = at + Vector3.up * 0.55f;

            // Down the target's own moonbeam, from its window.
            Vector3 window = new Vector3(target.beamWindowX, windowY, 19.8f);
            LightningPath.Generate(beamPath, MainPoints, window, top, 0.045f);
            Show(beamCore, beamPath, MainPoints, 0.11f * power, Color.white);
            Show(beamHalo, beamPath, MainPoints, 0.8f * power, palette.lightningFringe.color);
            for (int i = 0; i < branches.Length; i++)
            {
                LightningPath.Branch(beamPath, MainPoints, small, SmallPoints, Random.Range(1.2f, 2.8f));
                Show(branches[i], small, SmallPoints, 0.045f, palette.lightningFringe.color);
            }

            // From the wand tip.
            LightningPath.Generate(main, MainPoints, rig.TipPosition, at, 0.05f);
            Show(wandCore, main, MainPoints, 0.045f * power, Color.white);
            Show(wandHalo, main, MainPoints, 0.3f * power, palette.lightningFringe.color);
        }

        private void Chain(LineRenderer line, ArenaTarget other)
        {
            LightningPath.Generate(small, SmallPoints, target.AimPoint, other.AimPoint, 0.09f);
            Show(line, small, SmallPoints, 0.035f, FxLibrary.Instance.Palette.lightningFringe.color);
            other.Shock(0.45f);
            other.ArcOverlay(FxLibrary.Instance.Palette.lightningFringe.Hdr, 0.6f, 0.5f);
            FxLibrary.Instance.Sparks(other.AimPoint, Vector3.up, 180f, 8, FxLibrary.Instance.Palette.lightningFringe.color, 1f, 4f, 0.03f, 0.4f);
        }

        private void SetStrikeLines(bool on)
        {
            beamCore.enabled = on;
            beamHalo.enabled = on;
            wandCore.enabled = on;
            wandHalo.enabled = on;
            foreach (LineRenderer branch in branches) branch.enabled = on;
        }

        // ---------------------------------------------------------------- aftermath

        private void BeginAftermath()
        {
            phase = Phase.Aftermath;
            lastRoll = -1f;
            EndStrike();
            afterimage = 1f;
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.LightningAfter, 0.05f, 0.25f, 1.5f);
            FxLibrary.Instance.Smoke(target.AimPoint, 0.3f, 3, 0.6f, 2.5f, 0.5f);
            ArenaAudio.Play(Sfx.Sizzle, target.AimPoint, 0.6f);
        }

        private void UpdateAftermath(float t)
        {
            SpellPalette palette = FxLibrary.Instance.Palette;

            // The path of the beam bolt lingers as a dim violet afterimage.
            afterimage = Mathf.MoveTowards(afterimage, 0f, Time.unscaledDeltaTime / 0.6f);
            beamHalo.enabled = afterimage > 0f;
            if (beamHalo.enabled)
            {
                Color c = palette.lightningAfter.color * (afterimage * afterimage * 0.6f);
                c.a = 1f;
                beamHalo.startColor = beamHalo.endColor = c;
                beamHalo.widthMultiplier = 0.25f * power;
            }

            bool reroll = lastRoll < 0f || t - lastRoll >= 0.05f;
            if (reroll) lastRoll = t;

            // Short arcs skitter over the floor around the target for half a second.
            bool floorArcs = t < 0.5f;
            for (int i = 0; i < branches.Length; i++)
            {
                branches[i].enabled = floorArcs;
                if (!floorArcs || !reroll) continue;
                Vector3 feet = target.transform.position;
                float a = Random.value * Mathf.PI * 2f, r0 = Random.Range(0.2f, 0.7f), r1 = r0 + Random.Range(0.5f, 1.3f);
                Vector3 from = feet + new Vector3(Mathf.Cos(a) * r0, 0.03f, Mathf.Sin(a) * r0);
                float b = a + Random.Range(-0.6f, 0.6f);
                Vector3 to = feet + new Vector3(Mathf.Cos(b) * r1, 0.03f, Mathf.Sin(b) * r1);
                LightningPath.Generate(small, SmallPoints, from, to, 0.14f);
                for (int k = 0; k < SmallPoints; k++) small[k].y = 0.03f + Mathf.Abs(small[k].y - 0.03f) * 0.3f;
                Show(branches[i], small, SmallPoints, 0.02f, palette.lightningFringe.color);
            }
            chains[1].enabled = false;

            // The wand's brass rings crackle for a while.
            bool crackle = t < 0.8f;
            foreach (LineRenderer arc in tipArcs) arc.enabled = crackle;
            if (crackle && reroll)
            {
                foreach (LineRenderer arc in tipArcs)
                {
                    Vector3 from = rig.TipPosition - rig.TipDirection * Random.Range(0.26f, 0.36f);
                    Vector3 to = from + Random.onUnitSphere * Random.Range(0.03f, 0.07f);
                    LightningPath.Generate(tiny, TipPoints, from, to, 0.3f);
                    Show(arc, tiny, TipPoints, 0.004f, palette.lightningFringe.color);
                }
            }

            if (t > 1.2f)
            {
                phase = Phase.Idle;
                HideAll();
            }
        }

        /// <summary>Everything that must never outlive the strike: the moon flash and the strike light.</summary>
        private void EndStrike()
        {
            if (MoonBeams.Instance != null) MoonBeams.Instance.Flash = 0f;
            if (strikeLight != null)
            {
                FxLibrary.Instance.lights.Release(strikeLight, 0.3f);
                strikeLight = null;
            }
            SetStrikeLines(false);
            foreach (LineRenderer chain in chains) chain.enabled = false;
        }

        private void OnDisable()
        {
            if (MoonBeams.Instance != null) MoonBeams.Instance.Flash = 0f;
        }

        // ---------------------------------------------------------------- helpers

        private static void Show(LineRenderer line, Vector3[] points, int count, float width, Color color)
        {
            line.positionCount = count;
            line.SetPositions(points);
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.enabled = true;
        }

        private void HideAll()
        {
            SetStrikeLines(false);
            foreach (LineRenderer chain in chains) chain.enabled = false;
            foreach (LineRenderer arc in tipArcs) arc.enabled = false;
        }

        public void PrewarmBegin()
        {
            // Draw every line once in view (the screen is still black).
            Vector3 a = new Vector3(0f, 1f, 6f), b = new Vector3(0f, 3f, 6f);
            LightningPath.Generate(main, MainPoints, a, b, 0.05f);
            LightningPath.Generate(small, SmallPoints, a, b, 0.05f);
            LightningPath.Generate(tiny, TipPoints, a, b, 0.05f);
            Show(beamCore, main, MainPoints, 0.05f, Color.white);
            Show(beamHalo, main, MainPoints, 0.3f, Color.white);
            Show(wandCore, main, MainPoints, 0.05f, Color.white);
            Show(wandHalo, main, MainPoints, 0.3f, Color.white);
            foreach (LineRenderer line in branches) Show(line, small, SmallPoints, 0.03f, Color.white);
            foreach (LineRenderer line in chains) Show(line, small, SmallPoints, 0.03f, Color.white);
            foreach (LineRenderer line in tipArcs) Show(line, tiny, TipPoints, 0.01f, Color.white);
            if (MoonBeams.Instance != null) MoonBeams.Instance.Flash = 1f;      // the bright-moon shader path
        }

        public void PrewarmEnd()
        {
            if (MoonBeams.Instance != null) MoonBeams.Instance.Flash = 0f;
            HideAll();
        }
    }
}
