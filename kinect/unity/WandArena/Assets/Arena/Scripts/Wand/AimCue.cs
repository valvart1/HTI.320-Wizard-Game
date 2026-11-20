using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Shows what the wand aims at without a crosshair: a faint moonstone rim on the selected target and
    /// a small pale rune at its feet. Both fade while the wand is not tracked.
    /// </summary>
    public class AimCue : MonoBehaviour
    {
        public AimService aim;
        public WandRig rig;
        public Renderer glint;              // small rune card lying on the floor
        public Tint color = new Tint(0xC8, 0xDA, 0xFF, 1.2f);
        [Range(0f, 1f)] public float rimAmount = 0.15f;

        private MaterialPropertyBlock block;
        private ArenaTarget current;
        private float level;
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            ArenaTarget target = aim.Current();
            if (target != current)
            {
                if (current != null) current.SetAimCue(0f);
                current = target;
                level = 0f;     // the glint fades in again on the new target
            }
            level = Mathf.MoveTowards(level, rig.TrackedBlend, Time.unscaledDeltaTime * 4f);
            if (current == null) return;

            current.SetAimCue(rimAmount * level);
            Vector3 feet = current.transform.position;
            glint.transform.position = new Vector3(feet.x, 0.02f, feet.z - 0.75f);
            glint.transform.Rotate(0f, 20f * Time.deltaTime, 0f, Space.World);
            float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 3f);
            block.SetVector(ColorId, color.Scaled(level * pulse));
            glint.SetPropertyBlock(block);
        }
    }
}
