using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Something the wand can be pointed at: the lantern, the plank, the barrier, the crystal, the key, the
    /// fireball, the dragon's chest, a Shade... One or more per stage (QuestLevel.targets; one per step where the
    /// steps have different targets). The level builder creates it and fills the fields, the gameplay's aim script
    /// reads the aim point and sets <see cref="Highlight"/> every frame, and the effects show the highlight and
    /// animate the visuals. A moving target (the fireball, the dragon's chest and head, the Shades) is a root
    /// with an AimPoint child, a small core renderer as its visuals and an empty child "Body" for FX's model;
    /// GAMEPLAY moves the root.
    /// </summary>
    public class QuestTarget : MonoBehaviour
    {
        [Tooltip("The stage this target belongs to.")]
        public QuestStage stage;
        [Tooltip("Its step within the stage (0 = the first). A step without a target of its own uses the stage's target of the step before.")]
        public int step;
        [Tooltip("Lantern, Plank, Barrier, Crystal, HallDoor, Fireball, GateKey, ... (QuestNames).")]
        public string id = "Target";
        [Tooltip("The middle of the target, for aiming. A child, so it follows the target when it moves.")]
        public Transform aimPoint;
        [Tooltip("The target's own size for aiming, metres: a sphere around the aim point. The aim assist is added on top.")]
        public float aimRadius = 0.6f;
        [Tooltip("Zero: a sphere. Set (width, height in metres) for a flat target that faces the player along its -z (the barrier, the portcullis): a cast's point is where the pointer's ray meets it. The rectangle is centred on the target's root (its transform), in the root's local x and y.")]
        public Vector2 flatSize;
        [Tooltip("The cast counts wherever the wand points (the Shield: it forms before the ward).")]
        public bool noAim;
        [Tooltip("A Shade's target (QuestEnemy moves it).")]
        public QuestEnemyKind enemy;
        [Tooltip("How tight the aim highlight's rim is on the overlay (the overlay's _RimPower): higher = a thinner outline.")]
        public float rimPower = 2.5f;
        [Tooltip("How strongly the aim highlight shows on the overlay (0..1).")]
        public float rimStrength = 1f;
        [Tooltip("The renderers the player sees. Effects may change their materials or material properties.")]
        public Renderer[] visuals = new Renderer[0];
        [Tooltip("Copies of the visual meshes with the material M_EnergyOverlay (Arena/EnergyOverlay), disabled at rest. " +
                 "The effects enable them to draw the aim highlight and spell glows. May be empty (the barrier, moving targets).")]
        public Renderer[] overlays = new Renderer[0];

        /// <summary>0 = not aimed at, 1 = the wand points at this target. Set every frame by the gameplay, shown by the effects.</summary>
        public float Highlight { get; set; }

        /// <summary>Where to aim, in world space.</summary>
        public Vector3 AimPoint => aimPoint != null ? aimPoint.position : transform.position;

        /// <summary>True for a flat target (flatSize set).</summary>
        public bool IsFlat => flatSize.x > 0f && flatSize.y > 0f;
    }
}
