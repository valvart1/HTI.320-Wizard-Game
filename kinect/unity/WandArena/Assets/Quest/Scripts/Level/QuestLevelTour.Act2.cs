using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>Act II's state of a tour view (QuestLevelTour.Act2.cs): the stair door, the gate, the key, the yard's moon.</summary>
    public partial class QuestTourShot
    {
        [Header("Act II (QuestLevelTour.Act2.cs)")]
        [Tooltip("How far the sanctum's stair door stands open: 0 = shut, 1 = 88 degrees (as FX opens it).")]
        public float stairDoorOpen;
        [Tooltip("How far the gate's leaves stand open: 0 = shut, 1 = 88 degrees.")]
        public float gateOpen;
        [Tooltip("The key in the lock (turned and the bolts drawn back once the gate opens), not on its chain.")]
        public bool keyInLock;
        [Tooltip("The yard's moon and far clip (as after the swap on the landing) with the act's own ambient light.")]
        public bool yardMoon;
        [Tooltip("The render check is the swap's (8.3): its second picture also has the moon set for the yard and the outdoor far clip.")]
        public bool swapCheck;
    }

    public partial class QuestLevelTour
    {
        private const float LeafOpenDegrees = 88f;
        private bool act2Ready;
        private Vector3 keyHome;
        private Quaternion keyHomeRotation;
        private Transform[] bolts = new Transform[0];
        private Vector3[] boltRest = new Vector3[0];

        partial void ApplyAct2(QuestTourShot shot)
        {
            DiagnoseSwapCheck(shot);
            QuestTarget key = level.TargetFor(QuestStage.GateKey);
            Transform gate = level.Anchor(QuestNames.GateLeaves);
            if (!act2Ready)
            {
                act2Ready = true;
                if (key != null)
                {
                    keyHome = key.transform.position;
                    keyHomeRotation = key.transform.rotation;
                }
                if (gate != null)
                {
                    var found = new System.Collections.Generic.List<Transform>();
                    foreach (Transform t in gate.GetComponentsInChildren<Transform>(true))
                        if (t.name.StartsWith("Bar") || t.name.StartsWith("Bolt")) found.Add(t);
                    bolts = found.ToArray();
                    boltRest = new Vector3[bolts.Length];
                    for (int i = 0; i < bolts.Length; i++) boltRest[i] = bolts[i].localPosition;
                }
            }
            // The stair's and the gate chamber's torches burn (FX's QuestStairDoorFx put them out when it woke, before the
            // tour switched the effects off): their lights, flicker, flames and glow cards.
            for (int i = 4; i <= 5 && i < level.rooms.Length; i++)
            {
                if (level.rooms[i] == null) continue;
                foreach (Light l in level.rooms[i].GetComponentsInChildren<Light>(true))
                {
                    l.enabled = true;
                    FlickerLight flicker = l.GetComponent<FlickerLight>();
                    if (flicker != null) flicker.enabled = true;
                }
                foreach (Renderer r in level.rooms[i].GetComponentsInChildren<Renderer>(true))
                {
                    if (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("Flame")) r.SetPropertyBlock(null);
                    else if (r.name.Contains("Halo") || r.name.Contains("Wash") || r.name.Contains("TorchHaze")) r.enabled = shot.lit;
                }
            }
            // The leaves: LeafL opens by a negative angle about its +y, LeafR by a positive one (QuestNames.LeafL).
            Transform stair = level.Anchor(QuestNames.StairDoorLeaves);
            SetLeaves(stair, LeafOpenDegrees * Mathf.Clamp01(shot.stairDoorOpen));
            SetLeaves(gate, LeafOpenDegrees * Mathf.Clamp01(shot.gateOpen));
            // The bolts drawn back (as QuestGateFx slides them: 0.3 m along their parent's x, outward by their rest x).
            bool drawn = shot.keyInLock && shot.gateOpen > 0f;
            for (int i = 0; i < bolts.Length; i++)
                if (bolts[i] != null) bolts[i].localPosition = boltRest[i] + (drawn ? Vector3.right * (0.3f * (boltRest[i].x >= 0f ? 1f : -1f)) : Vector3.zero);

            if (key == null) return;
            if (!shot.keyInLock || !level.CarryFor(key, out QuestCarry carry) || carry.slot == null)
            {
                key.transform.SetPositionAndRotation(keyHome, keyHomeRotation);
                return;
            }
            // In the lock; turned a quarter about the slot's axis once the gate opens, and going with the right leaf.
            Quaternion turn = drawn ? Quaternion.AngleAxis(90f, carry.slot.forward) * carry.slot.rotation : carry.slot.rotation;
            Vector3 at = carry.slot.position;
            Transform leafR = gate != null ? gate.Find(QuestNames.LeafR) : null;
            if (leafR != null && shot.gateOpen > 0f)
            {
                // The pose relative to the leaf shut (its parent is unturned), carried round with it.
                Quaternion open = leafR.rotation, shut = leafR.parent.rotation;
                Vector3 local = Quaternion.Inverse(shut) * (at - leafR.position);
                at = leafR.position + open * local;
                turn = open * (Quaternion.Inverse(shut) * turn);
            }
            key.transform.SetPositionAndRotation(at, turn);
        }

        private static void SetLeaves(Transform leaves, float degrees)
        {
            if (leaves == null) return;
            Transform l = leaves.Find(QuestNames.LeafL), r = leaves.Find(QuestNames.LeafR);
            if (l != null) l.localRotation = Quaternion.Euler(0f, -degrees, 0f);
            if (r != null) r.localRotation = Quaternion.Euler(0f, degrees, 0f);
        }
    }
}
