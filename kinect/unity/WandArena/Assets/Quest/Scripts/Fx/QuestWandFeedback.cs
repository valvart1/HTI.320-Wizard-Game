using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// What the wand itself shows for every cast, with the arena's wand effects:
    ///   CastBegan        the charge (ChargeEffect): the tip brightens, the ribbon keeps the stroke
    ///   SpellSucceeded   the ribbon flashes in the spell's colour, the spell's glyph pops out of the tip
    ///   SpellFizzled     the arena's fizzle, a little different for each reason (see OnSpellFizzled)
    /// What the spell then does in the world is in QuestIgniteFx, QuestLevitationFx, QuestBarrierFx and QuestCrystalFx.
    /// </summary>
    public class QuestWandFeedback : MonoBehaviour
    {
        [Header("Scene references")]
        public WandRig rig;
        public WandTip tip;
        public GestureRibbon ribbon;
        public ChargeEffect charge;
        public FizzleEffect fizzle;
        public SpellGlyphPop glyph;
        public QuestTargetGlow targetGlow;

        [Tooltip("The stroke of a cast that came at the wrong moment dissolves in this colour (no ash: nothing went wrong).")]
        public Tint busyColor = new Tint(0xC8, 0xDA, 0xFF, 1f);

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.CastBegan += OnCastBegan;
            events.SpellSucceeded += OnSpellSucceeded;
            events.SpellFizzled += OnSpellFizzled;
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.CastBegan -= OnCastBegan;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.SpellFizzled -= OnSpellFizzled;
        }

        private void OnCastBegan()
        {
            charge.Begin();
        }

        private void OnSpellSucceeded(QuestCast cast)
        {
            charge.End();
            if (cast.spell == null) return;
            Tint tint = cast.spell.tint;
            ribbon.EndSuccess(tint);
            glyph.Pop(Glyph(cast.spell), tint.Hdr);
            tip.Tint(tint.Hdr, 1f);
        }

        /// <summary>
        /// The rune that pops out of the tip: the arena's glyph of the spell's gesture. A gesture the arena has no
        /// glyph for (the sideways swipe, if the Shield moves to it) shows the Shield's own rune, the arena's shield.
        /// </summary>
        private static int Glyph(QuestSpellEntry spell)
        {
            int cell = spell.GlyphCell;
            if (cell < 0 && spell.spell == QuestSpell.Shield) cell = ArenaAssets.SpellGlyph("shield");
            return cell;
        }

        private void OnSpellFizzled(QuestFizzle why, QuestCast cast)
        {
            charge.End();
            switch (why)
            {
                case QuestFizzle.NotRecognized:
                    // The bridge's own reason (too_short, too_long, lost_tracking) shapes the fizzle.
                    fizzle.Play(cast.reason ?? "", "");
                    break;

                case QuestFizzle.WrongSpell:
                    // A real spell, only not the one this obstacle needs: its glyph flickers faintly and is snuffed.
                    // (Popped here and not by the fizzle, which would use the arena's colour for that gesture.)
                    fizzle.Play("unrecognized", "");
                    if (cast.spell != null) glyph.Pop(Glyph(cast.spell), cast.spell.tint.Hdr, 0.35f);
                    QuestAudio.Play(QuestSfx.Wrong, rig.TipPosition, 0.6f);
                    break;

                case QuestFizzle.OffTarget:
                    // The right spell beside the target: a small puff, and the target shows itself.
                    fizzle.Play("too_short", "");
                    if (cast.target != null) targetGlow.Flash(cast.target);
                    break;

                case QuestFizzle.Busy:
                    // Cast while nothing can be cast. ChargeEffect.End alone would leave the ribbon waiting for a
                    // result for ever, so the stroke is let go quietly.
                    ribbon.EndSuccess(busyColor);
                    break;
            }
        }
    }
}
