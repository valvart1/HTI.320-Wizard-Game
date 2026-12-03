using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The wand's tip takes the colour of the spell the current obstacle needs: the arena's WandTip glows in
    /// whatever its 'color' is (quartz, flare, sparks), and this script changes that colour when the stage
    /// changes, softly. A fast wand also sheds a few small star sparkles.
    /// </summary>
    public class QuestWandLook : MonoBehaviour
    {
        public WandTip tip;
        public WandRig rig;

        [Tooltip("How far the spell's colour is lifted toward white: the tip should read as light, not as paint.")]
        [Range(0f, 1f)] public float towardWhite = 0.15f;
        [Tooltip("Brightness of the tip (the arena's is 1).")]
        public float intensity = 0.85f;
        [Tooltip("Sparkles per metre the tip travels, above the speed below (m/s).")]
        public float sparklesPerMetre = 5f, sparkleSpeed = 0.9f;

        private Color target = new Color(0.9f, 0.94f, 1f, 1f);
        private float sparkleCarry;

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.StageChanged += OnStageChanged;
            OnStageChanged(events.Stage);
            tip.color.color = target;
            tip.color.intensity = intensity;
        }

        private void OnDestroy()
        {
            if (QuestEvents.Instance != null) QuestEvents.Instance.StageChanged -= OnStageChanged;
        }

        private void OnStageChanged(QuestStage stage)
        {
            // After the last obstacle the tip keeps the last spell's colour.
            QuestSpellTable spells = QuestEvents.Instance.spells;
            QuestSpellEntry spell = spells != null && stage != QuestStage.Victory ? spells.ForStage(stage) : null;
            if (spell != null) target = Color.Lerp(spell.tint.color, Color.white, towardWhite);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            tip.color.color = Color.Lerp(tip.color.color, target, 1f - Mathf.Exp(-dt * 3f));
            tip.color.intensity = intensity;

            FxLibrary fx = FxLibrary.Instance;
            // No sparkles from a tip that is switched off (the title hides the wand from its start to its end).
            if (fx == null || !tip.enabled || !rig.Tracked || rig.Speed < sparkleSpeed) return;
            sparkleCarry += rig.Speed * dt * sparklesPerMetre;
            if (sparkleCarry < 1f) return;
            sparkleCarry = 0f;
            Vector3 at = rig.TipPosition + Random.insideUnitSphere * 0.015f;
            Vector4 hdr = tip.color.Scaled(3f);
            fx.Star(at, hdr, 0.02f, 0.07f, 0.28f, 120f, true);
        }
    }
}
