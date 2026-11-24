using System.Collections.Generic;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The stair and the gate chamber are lit only by their own torches (QUEST-SPEC-ACTS-2-3.md 8.3 point 4: their
    /// surfaces and lights share a rendering layer of their own). What the player carries along (the wand and anything
    /// else under the camera rig) would still be lit by the sanctum's lamps behind and, after the swap on the landing,
    /// by the yard's moon (no cookie, and the shaft casts no shadow), a jump on the wand at the swap and moonlight in a
    /// closed shaft. So while the camera is inside the shaft or the chamber (past the far wall, before the gate) the
    /// carried renderers (the camera rig's, the wand's) take the rooms' layer instead; outside they get their own back.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class QuestAscentLayer : MonoBehaviour
    {
        [Tooltip("The camera rig: where the player is.")]
        public Transform cameraRig;
        [Tooltip("What the player carries: every renderer under these follows the rule (the camera rig, the wand).")]
        public Transform[] carried = new Transform[0];
        [Tooltip("The rooms' rendering layer mask (QuestLevelBuilder.AscentMask).")]
        public uint ascentMask = 2u;
        [Tooltip("The camera's z between these (and |x| under halfWidth): inside the stair or the gate chamber.")]
        public float fromZ = 54.05f, toZ = 76.1f, halfWidth = 3.2f;

        private readonly Dictionary<Renderer, uint> own = new Dictionary<Renderer, uint>();
        private int inside = -1;

        private void LateUpdate()
        {
            if (cameraRig == null) return;
            Vector3 p = cameraRig.position;
            int now = p.z > fromZ && p.z < toZ && Mathf.Abs(p.x) < halfWidth ? 1 : 0;
            if (now == inside) return;
            inside = now;
            foreach (Transform root in carried)
            {
                if (root == null) continue;
                foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    if (!own.ContainsKey(r)) own[r] = r.renderingLayerMask;
                    r.renderingLayerMask = now == 1 ? ascentMask : own[r];
                }
            }
        }
    }
}
