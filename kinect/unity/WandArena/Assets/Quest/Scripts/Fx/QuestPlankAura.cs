using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The light on the plank itself. It never covers the wood: it is a rim around the plank's silhouette (the
    /// hull mesh the scene builder made from the level's plank, shader Quest/Ghost) and, while the plank floats,
    /// a soft glow underneath it.
    ///  - aimed at (QuestTarget.Highlight, read through QuestTargetGlow.Level): a thin pulsing rim
    ///  - levitated: QuestLevitationFx calls Carry every frame: a steady rim and the glow below
    /// The rim and the glow are effect objects, not children of the plank: they follow it here, after the
    /// gameplay moved it.
    /// </summary>
    [DefaultExecutionOrder(40)]     // after the gameplay's PlankController
    public class QuestPlankAura : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public QuestTargetGlow targetGlow;
        public Renderer rim;                // the hull with Quest/Ghost: the bright line
        public Renderer halo;               // the same again, wider and faint
        public Renderer underGlow;          // a soft card lying under the plank

        [Header("Look (brightness as a part of the spell's colour)")]
        public float aimLevel = 0.55f;
        public float carryLevel = 0.65f;
        public float haloLevel = 0.07f;
        public float underGlowLevel = 0.3f;
        [Tooltip("The glow under the plank is this much wider and longer than the plank.")]
        public Vector2 underGlowScale = new Vector2(2.6f, 1.3f);

        private MaterialPropertyBlock block;
        private Vector4 color = Vector4.one;
        private float carried, carryWanted, floor;
        private bool visible = true;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int LevelId = Shader.PropertyToID("_Level");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int PixelsId = Shader.PropertyToID("_Pixels");
        private static readonly int FloorId = Shader.PropertyToID("_FloorY");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            SetVisible(false);
        }

        private void Start()
        {
            QuestSpellTable spells = QuestEvents.Instance != null ? QuestEvents.Instance.spells : null;
            QuestSpellEntry spell = spells != null ? spells.For(QuestSpell.Levitation) : null;
            if (spell != null) color = spell.tint.Hdr;
            // The ground the plank lies on (the level puts the plank's underside on it): the rim stays above it.
            floor = level.plank.transform.position.y - level.plankSize.y * 0.5f + 0.006f;
        }

        /// <summary>The plank is held by the spell: a steady rim and the glow underneath. Call every frame; it fades when you stop.</summary>
        public void Carry(float amount)
        {
            carryWanted = amount;
        }

        private void LateUpdate()
        {
            carried = Mathf.MoveTowards(carried, carryWanted, Time.deltaTime * 2.5f);
            carryWanted = 0f;       // must be asked for again next frame
            float aimed = Mathf.Clamp01(targetGlow.Level(level.plank));
            if (carried + aimed <= 0.003f || !level.plank.gameObject.activeInHierarchy)
            {
                SetVisible(false);
                return;
            }
            SetVisible(true);

            Transform plank = level.plank.transform;
            rim.transform.SetPositionAndRotation(plank.position, plank.rotation);
            halo.transform.SetPositionAndRotation(plank.position, plank.rotation);
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f);
            float line = Mathf.Max(aimLevel * aimed * pulse, carryLevel * carried);
            Hull(rim, line, 0.006f, 2.2f);
            Hull(halo, haloLevel * Mathf.Max(aimed, carried), 0.03f, 6f);

            bool glow = carried > 0.003f;
            if (underGlow.enabled != glow) underGlow.enabled = glow;
            if (!glow) return;
            Vector3 size = level.plankSize;
            underGlow.transform.SetPositionAndRotation(plank.position - plank.up * (size.y * 0.5f + 0.05f), plank.rotation);
            underGlow.transform.localScale = new Vector3(size.x * underGlowScale.x, 1f, size.z * underGlowScale.y);
            float k = underGlowLevel * carried;
            block.SetVector(ColorId, new Vector4(color.x * k, color.y * k, color.z * k, 1f));
            underGlow.SetPropertyBlock(block);
        }

        private void Hull(Renderer hull, float amount, float width, float pixels)
        {
            block.SetVector(ColorId, color);
            block.SetFloat(LevelId, amount);
            block.SetFloat(WidthId, width);
            block.SetFloat(PixelsId, pixels);
            block.SetFloat(FloorId, floor);
            hull.SetPropertyBlock(block);
        }

        private void SetVisible(bool show)
        {
            if (visible == show) return;
            visible = show;
            rim.enabled = halo.enabled = show;
            if (!show) underGlow.enabled = false;
        }
    }
}
