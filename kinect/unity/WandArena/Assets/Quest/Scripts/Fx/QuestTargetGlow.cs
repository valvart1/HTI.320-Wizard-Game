using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Shows which target the wand points at: the gameplay writes QuestTarget.Highlight (0..1) every frame,
    /// and this script turns it into a glowing rim on the target's overlay meshes (Arena/EnergyOverlay), in
    /// the colour of the spell that target needs. Other effects add to the same overlays through it:
    ///   Flash(target)   one bright pulse (a spell missed the target, the plank landed)
    ///   Aura(target, x) a soft aura while called every frame (the levitated plank)
    /// A target without overlays (the barrier) draws its highlight in its own shader: QuestBarrierFx asks
    /// Level(target) for the number.
    /// </summary>
    public class QuestTargetGlow : MonoBehaviour
    {
        public QuestLevel level;

        [Header("Look")]
        [Tooltip("Brightness of the rim while the target is aimed at (times the spell's colour).")]
        public float rim = 0.4f;
        [Tooltip("Brightness of the whole surface while the target is aimed at. Kept very low: a fill turns a dark, " +
                 "many-sided target (the lantern in the dark hall) into one flat colour.")]
        public float fill = 0.008f;
        [Tooltip("How tight the rim is on each target (the overlay's _RimPower): higher = a thinner outline, so the " +
                 "target keeps its own shading inside it. The lantern is all thin bars and slanted faces and needs the tightest.")]
        public float[] targetRimPower = { 5f, 2.5f, 2.5f, 3.5f };
        [Tooltip("How strongly the aim highlight shows on each target's overlay (Lantern, Plank, Barrier, Crystal). The " +
                 "overlay's rim lights whole faces that are seen at a flat angle: the plank's top would turn pale, so " +
                 "its highlight is drawn as an outline by QuestPlankAura instead and the overlay only adds a breath. " +
                 "The faceted crystal's is soft too: at full strength the dull crystal would look already restored.")]
        public float[] targetStrength = { 0.6f, 0.1f, 1f, 0.2f };
        public float flashSeconds = 0.45f;

        private class State
        {
            public QuestTarget target;
            public Renderer[] overlays;
            public Vector4 color;
            public float strength = 1f, rimPower = 2.5f;
            public float flash, aura, auraTarget;
        }

        private State[] states;
        private MaterialPropertyBlock block;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int RimId = Shader.PropertyToID("_Rim");
        private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        private static readonly int FillId = Shader.PropertyToID("_Fill");
        private static readonly int ArcsId = Shader.PropertyToID("_Arcs");
        private static readonly int AuraId = Shader.PropertyToID("_Aura");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            QuestTarget[] targets = { level.lantern, level.plank, level.barrier, level.crystal };
            states = new State[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                // A target may come without overlays (the barrier).
                states[i] = new State { target = targets[i], overlays = targets[i].overlays ?? new Renderer[0], color = Vector4.one };
                if (targetStrength != null && i < targetStrength.Length) states[i].strength = targetStrength[i];
                if (targetRimPower != null && i < targetRimPower.Length) states[i].rimPower = targetRimPower[i];
                foreach (Renderer overlay in states[i].overlays) overlay.enabled = false;
            }
        }

        private void Start()
        {
            // Each target glows in the colour of the spell that solves its obstacle.
            QuestSpellTable spells = QuestEvents.Instance != null ? QuestEvents.Instance.spells : null;
            if (spells == null) return;
            foreach (State state in states)
            {
                QuestSpellEntry spell = spells.ForStage(state.target.stage);
                if (spell != null) state.color = spell.tint.Hdr;
            }
        }

        /// <summary>One bright pulse on the target.</summary>
        public void Flash(QuestTarget target, float amount = 1f)
        {
            State state = Find(target);
            if (state != null) state.flash = Mathf.Max(state.flash, amount);
        }

        /// <summary>A soft aura over the target while called every frame; it fades when you stop.</summary>
        public void Aura(QuestTarget target, float amount)
        {
            State state = Find(target);
            if (state != null) state.auraTarget = amount;
        }

        /// <summary>How strongly a target is marked right now: its aim highlight plus a running flash.</summary>
        public float Level(QuestTarget target)
        {
            State state = Find(target);
            return state != null ? state.target.Highlight + state.flash : 0f;
        }

        private State Find(QuestTarget target)
        {
            foreach (State state in states)
                if (state.target == target) return state;
            return null;
        }

        private void Update()
        {
            // Unscaled time: the highlight is the player's pointer and must not stall in a hit-stop.
            float dt = Time.unscaledDeltaTime;
            float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 5f);
            foreach (State state in states)
            {
                state.flash = Mathf.MoveTowards(state.flash, 0f, dt / flashSeconds);
                state.aura = Mathf.MoveTowards(state.aura, state.auraTarget, dt * 3f);
                state.auraTarget = 0f;      // must be asked for again next frame

                float highlight = Mathf.Clamp01(state.target.Highlight) * state.strength;
                float rimNow = rim * highlight * pulse + state.flash * 1.6f;
                float fillNow = fill * highlight + state.flash * state.flash * 0.4f;
                bool visible = rimNow + fillNow + state.aura > 0.004f;
                foreach (Renderer overlay in state.overlays)
                {
                    if (overlay.enabled != visible) overlay.enabled = visible;
                    if (!visible) continue;
                    block.SetVector(ColorId, state.color);
                    block.SetFloat(RimId, rimNow);
                    block.SetFloat(RimPowerId, state.rimPower);
                    block.SetFloat(FillId, fillNow);
                    block.SetFloat(ArcsId, 0f);
                    block.SetFloat(AuraId, state.aura);
                    overlay.SetPropertyBlock(block);
                }
            }
        }
    }
}
