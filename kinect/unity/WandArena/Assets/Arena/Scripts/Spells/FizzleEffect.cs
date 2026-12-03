using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// A failed cast (cast_fail): the tip stutters, the charge falls out of it as dull embers, a puff of soot,
    /// the ribbon turns to ash. The reason changes the details:
    ///   too_short      a smaller puff
    ///   too_long       the ribbon sags before it crumbles
    ///   lost_tracking  no smoke; the tip just gutters (the wand goes to its rest pose by itself)
    /// If the bridge names the closest gesture, that spell's glyph flickers faintly before it is snuffed.
    /// Afterwards a thin wisp rises, the tip stays sooty for 0.8 s and one spark says "ready again".
    /// </summary>
    public class FizzleEffect : MonoBehaviour
    {
        public WandRig rig;
        public WandTip tip;
        public GestureRibbon ribbon;
        public SpellGlyphPop glyph;

        private float readyAt = -1f;
        private float wispUntil;
        private float wispTimer;

        public void Play(string reason, string best)
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            Vector3 at = rig.TipPosition;
            bool lost = reason == "lost_tracking";
            bool small = reason == "too_short";

            tip.Stutter(0.8f);
            ArenaAudio.Play(Sfx.Fizzle, at, 0.7f);
            ribbon.EndFail(reason == "too_long");

            // The charge falls out as dull embers.
            fx.Emit(fx.sparks, lost ? 10 : 25, at, 0.02f, Vector3.down, 70f, 0.2f, 1.2f, palette.failSpark.color, 0.012f, 0.8f);
            if (!lost) fx.Emit(fx.sparks, 14, at, 0.02f, Vector3.up, 110f, 0.6f, 1.8f, palette.failSpark.color, 0.01f, 0.5f);
            if (!lost)
            {
                fx.Soot(at + rig.TipDirection * 0.05f, 0.05f, small ? 5 : 12, small ? 0.14f : 0.26f, 1.0f);
                fx.Smoke(at, 0.04f, small ? 2 : 4, 0.3f, 1.6f, 0.7f);       // rises into view even when the tip is low
            }
            fx.Glow(at, palette.failSpark.Scaled(0.8f), 0.3f, 0.04f, 0.22f, true);   // the charge collapses

            // The nearest spell's glyph shows for a moment, faint, then is gone.
            int cell = ArenaAssets.SpellGlyph(best);
            if (cell >= 0)
            {
                Tint tint = palette.SpellTint(SpellName(best));
                glyph.Pop(cell, tint.Hdr, 0.3f);
                if (Grimoire.Instance != null) Grimoire.Instance.Flare(cell, tint.Hdr, 0.45f);
            }

            RoomReactions room = RoomReactions.Instance;
            if (room != null)
            {
                room.FlareFlames(1.4f);
                room.MuteRunes();
            }
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.Fail, 0.05f, 0.15f, 0.2f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.KickPitch(-0.4f);     // a small nod, no shake

            readyAt = Time.unscaledTime + 0.8f;
            wispUntil = lost ? 0f : Time.unscaledTime + 1.5f;
        }

        private static string SpellName(string gesture)
        {
            switch (gesture)
            {
                case "thrust": return "bolt";
                case "circle": return "shield";
                case "zigzag": return "lightning";
                case "swipe_up": return "levitate";
                default: return gesture;
            }
        }

        private void Update()
        {
            FxLibrary fx = FxLibrary.Instance;
            if (Time.unscaledTime < wispUntil)
            {
                wispTimer -= Time.unscaledDeltaTime;
                if (wispTimer <= 0f)
                {
                    wispTimer = 0.12f;
                    fx.Smoke(rig.TipPosition, 0.005f, 1, 0.06f, 1.1f, 0.3f);
                }
            }
            if (readyAt >= 0f && Time.unscaledTime >= readyAt)
            {
                readyAt = -1f;
                fx.Sparks(rig.TipPosition, Vector3.up, 60f, 3, fx.Palette.charge.color, 0.4f, 1f, 0.02f, 0.35f);
                fx.Star(rig.TipPosition, fx.Palette.charge.Scaled(1.5f), 0.03f, 0.14f, 0.2f);
            }
        }
    }
}
