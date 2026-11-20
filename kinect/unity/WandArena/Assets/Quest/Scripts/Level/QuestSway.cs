using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Lets a few hanging things move a little, as in a draught: the banners in the hall, the broken boards
    /// under the far bridgehead, the chains in the sanctum. Each swings around its own origin (where it
    /// hangs), slowly and never quite in step with the others. One script for all of them (a dozen at most).
    /// </summary>
    public class QuestSway : MonoBehaviour
    {
        [Tooltip("The hanging things. Each object's origin is the point it hangs from.")]
        public Transform[] things = new Transform[0];
        [Tooltip("How far each swings, degrees.")]
        public float[] degrees = new float[0];
        [Tooltip("How long one swing of each takes, seconds.")]
        public float[] seconds = new float[0];

        private Quaternion[] rest;

        private void Start()
        {
            rest = new Quaternion[things.Length];
            for (int i = 0; i < things.Length; i++) rest[i] = things[i].localRotation;
        }

        private void Update()
        {
            float time = Time.time;
            for (int i = 0; i < things.Length; i++)
            {
                // Things in a room that is switched off keep still.
                if (!things[i].gameObject.activeInHierarchy) continue;
                float period = Mathf.Max(0.5f, seconds[i]), amount = degrees[i];
                // Two swings at right angles with periods that never line up: the thing wanders, it does not tick.
                float forward = Mathf.Sin(time * 2f * Mathf.PI / period + i * 1.7f) * amount;
                float sideways = Mathf.Sin(time * 2f * Mathf.PI / (period * 1.37f) + i * 0.9f) * amount * 0.5f;
                things[i].localRotation = rest[i] * Quaternion.Euler(forward, 0f, sideways);
            }
        }
    }
}
