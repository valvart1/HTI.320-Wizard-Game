using System;
using System.Collections.Generic;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// One dragon model under a dragon wrapper (QuestLevel.dragon, QuestLevel.smallDragon): how GAMEPLAY's
    /// QuestDragon finds what FX built, without searching by name at run time (QUEST-SPEC-ACTS-2-3.md 6.3, 8.1).
    ///
    /// The rules:
    ///  - Each wrapper holds one or two models, each a direct child with this component: the grey-box dragon
    ///    (placeholder = true; the frame builds it, QuestGreybox.DragonModel, and it stays in every build) and,
    ///    once FX builds it from Dragon.fbx, the real one (placeholder = false). QuestDragon calls
    ///    <see cref="Use"/> with QuestCommandLine.DragonPlaceholder: the real model, or the grey box when it is
    ///    asked for or there is no real one. The other model is switched off.
    ///  - The wrapper is what QuestDragon moves and turns (along the anchors and the flight curve). It never scales
    ///    anything: under smallDragon each model's own localScale is the young dragon's size that the scene build
    ///    fitted to the corridor (the row's dragon.scale, or its fallbackScale; QuestDragonCheck sets it). Under
    ///    dragon every model has scale 1.
    ///  - The fields are filled at build time by <see cref="FindParts"/> (FX calls it on the real model after it
    ///    builds it; the grey box calls it on itself). QuestDragon moves the Fireball, DragonBreath, DragonChest
    ///    and DragonHead target roots with mouth, chest and head; FX hides the plates when they shatter.
    /// </summary>
    public class QuestDragonModel : MonoBehaviour
    {
        [Tooltip("The grey-box stand-in (-quest-dragon placeholder shows it; so does a build without the real model).")]
        public bool placeholder;
        [Tooltip("Plays the contract's clips by state name (QuestStageRows.ClipNames; Animator.CrossFadeInFixedTime).")]
        public Animator animator;
        [Tooltip("The contract's sockets (QuestNames.SocketMouth ...). +Z points out of the mouth, the breast, the tail.")]
        public Transform mouth, head, chest, tailTip;
        [Tooltip("Optional: where the eyes' flares sit (null: the flare uses head).")]
        public Transform eyeL, eyeR;
        [Tooltip("ArmourPlate_01 .. N in order (4-8), each on the bone Chest.")]
        public Renderer[] plates = new Renderer[0];

        /// <summary>
        /// Fills the fields from the model's hierarchy by the contract's names (build time; QuestDragonCheck
        /// checks the result). Returns what is missing, empty when the model is complete.
        /// </summary>
        public List<string> FindParts()
        {
            var missing = new List<string>();
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            mouth = FindSocket(transform, QuestNames.SocketMouth);
            head = FindSocket(transform, QuestNames.SocketHead);
            chest = FindSocket(transform, QuestNames.SocketChest);
            tailTip = FindSocket(transform, QuestNames.SocketTailTip);
            eyeL = FindSocket(transform, QuestNames.SocketEyeL);
            eyeR = FindSocket(transform, QuestNames.SocketEyeR);
            var list = new List<Renderer>();
            for (int i = 1; i <= 8; i++)
            {
                Transform plate = Find(transform, QuestNames.ArmourPlatePrefix + i.ToString("00"));
                if (plate == null) break;
                Renderer r = plate.GetComponent<Renderer>();
                if (r != null) list.Add(r);
            }
            plates = list.ToArray();
            if (animator == null) missing.Add("an Animator");
            if (mouth == null) missing.Add("the socket " + QuestNames.SocketMouth);
            if (head == null) missing.Add("the socket " + QuestNames.SocketHead);
            if (chest == null) missing.Add("the socket " + QuestNames.SocketChest);
            if (tailTip == null) missing.Add("the socket " + QuestNames.SocketTailTip);
            if (plates.Length < 4) missing.Add("4-8 armour plates (has " + plates.Length + ")");
            return missing;
        }

        /// <summary>
        /// A socket by name. The brief names some sockets after their bones (the bone Chest holds the socket
        /// Chest, the bone Head the socket Head): the socket is the one whose parent has the same name, else the
        /// first one without children, else the first of that name. Build time only (it walks the hierarchy).
        /// </summary>
        public static Transform FindSocket(Transform root, string name)
        {
            if (root == null) return null;
            Transform any = null, leaf = null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != name) continue;
                if (t.parent != null && t.parent.name == name) return t;
                if (any == null) any = t;
                if (leaf == null && t.childCount == 0) leaf = t;
            }
            return leaf ?? any;
        }

        /// <summary>The models under a wrapper (its direct children with this component).</summary>
        public static List<QuestDragonModel> ModelsUnder(Transform wrapper)
        {
            var list = new List<QuestDragonModel>();
            if (wrapper == null) return list;
            foreach (Transform child in wrapper)
            {
                var model = child.GetComponent<QuestDragonModel>();
                if (model != null) list.Add(model);
            }
            return list;
        }

        /// <summary>
        /// The model a run shows under a wrapper: the real one, or the placeholder when 'placeholder' is asked
        /// for or there is no real one (null if the wrapper holds none). A plain function.
        /// </summary>
        public static QuestDragonModel Pick(Transform wrapper, bool placeholder)
        {
            QuestDragonModel wanted = null, other = null;
            foreach (QuestDragonModel model in ModelsUnder(wrapper))
            {
                if (model.placeholder == placeholder) { if (wanted == null) wanted = model; }
                else if (other == null) other = model;
            }
            return wanted ?? other;
        }

        /// <summary>Picks the model (as <see cref="Pick"/>), switches it on and every other model under the wrapper off.</summary>
        public static QuestDragonModel Use(Transform wrapper, bool placeholder)
        {
            QuestDragonModel use = Pick(wrapper, placeholder);
            foreach (QuestDragonModel model in ModelsUnder(wrapper))
                if (model.gameObject.activeSelf != (model == use)) model.gameObject.SetActive(model == use);
            return use;
        }

        private static Transform Find(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (string.Equals(t.name, name, StringComparison.Ordinal)) return t;
            return null;
        }
    }
}
