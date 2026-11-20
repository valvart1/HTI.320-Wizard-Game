using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Something the wand can be pointed at: the lantern, the plank, the barrier, the crystal. One per obstacle.
    /// The level builder creates it and fills the fields, the gameplay's aim script reads the aim point and sets
    /// <see cref="Highlight"/> every frame, and the effects show the highlight and animate the visuals.
    /// </summary>
    public class QuestTarget : MonoBehaviour
    {
        [Tooltip("The obstacle this target belongs to.")]
        public QuestStage stage;
        [Tooltip("Lantern, Plank, Barrier or Crystal (QuestNames).")]
        public string id = "Target";
        [Tooltip("The middle of the target, for aiming. A child, so it follows the target when it moves.")]
        public Transform aimPoint;
        [Tooltip("The target's own size for aiming, metres: a sphere around the aim point. The aim assist is added on top.")]
        public float aimRadius = 0.6f;
        [Tooltip("The renderers the player sees. Effects may change their materials or material properties.")]
        public Renderer[] visuals = new Renderer[0];
        [Tooltip("Copies of the visual meshes with the material M_EnergyOverlay (Arena/EnergyOverlay), disabled at rest. " +
                 "The effects enable them to draw the aim highlight and spell glows. May be empty (the barrier).")]
        public Renderer[] overlays = new Renderer[0];

        /// <summary>0 = not aimed at, 1 = the wand points at this target. Set every frame by the gameplay, shown by the effects.</summary>
        public float Highlight { get; set; }

        /// <summary>Where to aim, in world space.</summary>
        public Vector3 AimPoint => aimPoint != null ? aimPoint.position : transform.position;
    }
}
