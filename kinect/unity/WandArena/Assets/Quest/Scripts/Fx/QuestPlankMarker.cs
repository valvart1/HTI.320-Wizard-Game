using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The marker in the bridge slot: it shows where the levitated plank has to go, drawn in light only. A second
    /// instance (carryIndex) marks the gate's lock for the key, with the outline and the chevrons only.
    ///  - an outline around the plank's own silhouette as it will lie in the slot (the hull mesh the scene builder
    ///    made from the level's plank, shader Quest/Ghost in front of an invisible Quest/GhostMask body)
    ///  - four thin pillars of light at the slot's corners, which can be seen from the far ledge
    ///  - a soft glow on both bridgeheads (Quest/GroundGlow: only where there is ground)
    ///  - a line of chevrons that runs from the carried plank to the slot
    /// QuestLevitationFx calls Show every frame while the spell holds, with how near the plank is: everything
    /// grows brighter as it comes closer. Without that call the marker fades and switches itself off.
    /// </summary>
    public class QuestPlankMarker : MonoBehaviour
    {
        private const int GuidePoints = 12;

        [Header("Scene references")]
        public QuestLevel level;
        [Tooltip("The carry whose slot this marks (QuestLevel.carries; 0 = the plank): its slot and size.")]
        public int carryIndex;

        private bool CarrySet => carryIndex >= 0 && carryIndex < level.carries.Length && level.carries[carryIndex].IsSet;
        /// <summary>The carried target whose slot this marks (the plank, or the key in a second instance).</summary>
        public QuestTarget Carried => CarrySet ? level.carries[carryIndex].target : level.plank;
        // A carry that hangs in the air (the key) has no ground under its slot to keep the outline above.
        private bool Hangs => CarrySet && level.carries[carryIndex].hover < 0f;
        private Transform Slot => CarrySet ? level.carries[carryIndex].slot : level.plankSlot;
        private Vector3 Size => CarrySet ? level.carries[carryIndex].size : level.plankSize;
        public Renderer mask;               // the hull with Quest/GhostMask: depth only
        public Renderer outline;            // the hull with Quest/Ghost: the bright line
        public Renderer halo;               // the same again, wider and faint
        public Renderer[] pillars;          // upright cards, two crossed per corner
        public Renderer[] bridgeheads;      // ground glow cards on the two ledges
        public LineRenderer guide;          // chevrons from the plank to the slot

        [Header("Look (brightness as a part of the spell's colour)")]
        public float outlineLevel = 0.9f;
        public float haloLevel = 0.07f;
        public float pillarLevel = 0.6f;
        public float bridgeheadLevel = 0.3f;
        public float guideLevel = 0.8f;
        public float pillarHeight = 1.6f, pillarWidth = 0.24f;
        [Tooltip("The pillars stand this far outside the plank's long edges and inside its ends (metres).")]
        public Vector2 pillarInset = new Vector2(0.14f, 0.3f);
        [Tooltip("Size of the glow on each ledge: across the plank, along it (metres).")]
        public Vector2 bridgeheadSize = new Vector2(2.4f, 1.8f);

        private MaterialPropertyBlock block;
        private readonly Vector3[] guidePoints = new Vector3[GuidePoints];
        private Vector4 color = Vector4.one;
        private float shown, wanted, near, flash;
        private Vector3 from;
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
            // Everything is placed from the level's slot, so the marker follows a level whose slot was moved.
            Transform slot = Slot;
            Vector3 size = Size;
            foreach (Renderer hull in new[] { mask, outline, halo })
                hull.transform.SetPositionAndRotation(slot.position, slot.rotation);

            for (int i = 0; i < pillars.Length; i++)
            {
                // Two crossed cards per corner: corners 0..3 = (-x, -z), (+x, -z), (-x, +z), (+x, +z).
                int corner = i / 2;
                var local = new Vector3((corner % 2 == 0 ? -1f : 1f) * (size.x * 0.5f + pillarInset.x), pillarHeight * 0.5f - size.y * 0.5f,
                                        (corner < 2 ? -1f : 1f) * (size.z * 0.5f - pillarInset.y));
                pillars[i].transform.SetPositionAndRotation(slot.TransformPoint(local), slot.rotation * Quaternion.Euler(0f, i % 2 * 90f + 45f, 0f));
                pillars[i].transform.localScale = new Vector3(pillarWidth, pillarHeight, 1f);
            }
            for (int i = 0; i < bridgeheads.Length; i++)
            {
                float end = (i == 0 ? -1f : 1f) * (size.z * 0.5f - 0.2f);
                bridgeheads[i].transform.SetPositionAndRotation(slot.TransformPoint(new Vector3(0f, -size.y * 0.5f + 0.06f, end)), slot.rotation);
                bridgeheads[i].transform.localScale = new Vector3(bridgeheadSize.x, 1f, bridgeheadSize.y);
            }
        }

        /// <summary>
        /// Call every frame while the marker should show. amount 0..1 = how bright; nearness 0..1 = how close the
        /// plank is to the slot; plank = where the carried plank is (the guide line starts there).
        /// </summary>
        public void Show(float amount, float nearness, Vector3 plank, Vector4 hdrColor)
        {
            wanted = amount;
            near = Mathf.Clamp01(nearness);
            from = plank;
            color = hdrColor;
        }

        /// <summary>One bright pulse of the outline (the plank dropped into it).</summary>
        public void Flash(float amount)
        {
            flash = Mathf.Max(flash, amount);
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            shown = Mathf.MoveTowards(shown, wanted, dt * (wanted > shown ? 1.5f : 3f));
            wanted = 0f;        // must be asked for again next frame
            flash = Mathf.MoveTowards(flash, 0f, dt * 3f);
            float amount = shown + flash;
            if (amount <= 0.003f)
            {
                SetVisible(false);
                return;
            }
            SetVisible(true);

            // A slow pulse so the eye finds it; brighter as the plank comes near.
            float pulse = 0.8f + 0.2f * Mathf.Sin(Time.time * 4f);
            float closer = Mathf.Lerp(0.5f, 1f, near);
            float floor = Hangs ? -1000f : Slot.position.y - Size.y * 0.5f + 0.006f;

            Hull(outline, outlineLevel * closer * pulse * shown + flash * 1.6f, 0.008f, 2.4f, floor);
            Hull(halo, haloLevel * closer * shown + flash * 0.3f, 0.035f, 6f, floor);
            for (int i = 0; i < pillars.Length; i++)
            {
                // Each corner shimmers at its own pace.
                float shimmer = 0.85f + 0.15f * Mathf.Sin(Time.time * 2.3f + (i / 2) * 1.7f);
                Card(pillars[i], pillarLevel * closer * shimmer * shown + flash * 0.5f);
            }
            foreach (Renderer bridgehead in bridgeheads) Card(bridgehead, bridgeheadLevel * closer * pulse * shown + flash * 0.6f);
            UpdateGuide(shown);
        }

        private void Hull(Renderer hull, float amount, float width, float pixels, float floor)
        {
            block.SetVector(ColorId, color);
            block.SetFloat(LevelId, amount);
            block.SetFloat(WidthId, width);
            block.SetFloat(PixelsId, pixels);
            block.SetFloat(FloorId, floor);
            hull.SetPropertyBlock(block);
        }

        private void Card(Renderer card, float amount)
        {
            block.SetVector(ColorId, Scaled(color, amount));
            block.SetFloat(LevelId, 1f);
            card.SetPropertyBlock(block);
        }

        // Brightness goes into rgb only: the additive shaders multiply by alpha once more.
        private static Vector4 Scaled(Vector4 hdrColor, float amount)
        {
            return new Vector4(hdrColor.x * amount, hdrColor.y * amount, hdrColor.z * amount, 1f);
        }

        /// <summary>The chevrons run in a shallow arc from the plank to the slot; the line fades as the way gets short.</summary>
        private void UpdateGuide(float amount)
        {
            Vector3 to = Slot.position + Vector3.up * (Hangs ? 0f : 0.25f);
            Vector3 start = from + Vector3.down * 0.1f;
            float distance = Vector3.Distance(start, to);
            float strength = guideLevel * amount * Mathf.Clamp01((distance - 0.8f) / 1.2f);
            bool show = strength > 0.01f;
            if (guide.enabled != show) guide.enabled = show;
            if (!show) return;

            Vector3 middle = (start + to) * 0.5f + Vector3.up * Mathf.Min(0.5f, distance * 0.12f);
            for (int i = 0; i < GuidePoints; i++)
            {
                float k = i / (float)(GuidePoints - 1);
                guidePoints[i] = (1f - k) * (1f - k) * start + 2f * (1f - k) * k * middle + k * k * to;
            }
            guide.positionCount = GuidePoints;
            guide.SetPositions(guidePoints);
            block.SetVector(ColorId, Scaled(color, strength));
            guide.SetPropertyBlock(block);
        }

        private void SetVisible(bool show)
        {
            if (visible == show) return;
            visible = show;
            mask.enabled = outline.enabled = halo.enabled = show;
            foreach (Renderer pillar in pillars) pillar.enabled = show;
            foreach (Renderer bridgehead in bridgeheads) bridgehead.enabled = show;
            if (!show) guide.enabled = false;
        }
    }
}
