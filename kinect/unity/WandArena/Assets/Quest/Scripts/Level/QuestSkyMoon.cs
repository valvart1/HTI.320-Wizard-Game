using UnityEngine;
using UnityEngine.Rendering;

namespace WandQuest
{
    /// <summary>
    /// The yard's seen moon (its disc and halo, cards on the sky's dome, QuestSkyDome), cheated between two set-ups as a
    /// film moves its moon: where station 8's view has room for it (over the right-hand wall's merlons, under the HUD)
    /// it stands at 'fromDirection'; as the camera walks to station 9 (path 10) it slides to 'toDirection', where station
    /// 9's view has it (right of the gatehouse's tower, over the stump the boss left of the wall), and stays there beyond.
    /// The share is the camera's progress along the line from 'fromStation' to 'toStation' (smoothed, held at both
    /// ends), so the tour's views and every pose get the same moon as play. Only the cards move: the dome, its painted
    /// band and the key light stay. Nothing is allocated while playing (QuestLevelBuilder.Vista.cs adds it, the cards
    /// are found under the dome by name at the start).
    /// </summary>
    public class QuestSkyMoon : MonoBehaviour
    {
        [Tooltip("The quest's camera: its position picks the moon's place.")]
        public Camera viewCamera;
        [Tooltip("Station 8's camera position: the moon at fromDirection here and before it.")]
        public Vector3 fromStation;
        [Tooltip("Station 9's camera position: the moon at toDirection here and beyond.")]
        public Vector3 toStation;
        [Tooltip("The moon's direction from station 8 (a unit vector; where the build put the cards).")]
        public Vector3 fromDirection = Vector3.forward;
        [Tooltip("The moon's direction from station 9 on (a unit vector).")]
        public Vector3 toDirection = Vector3.forward;
        [Tooltip("The cards that ride with the moon, children of the dome (found by name when empty).")]
        public Transform[] cards = new Transform[0];

        private float[] distance = new float[0];
        private float shown = -1f;

        private void Awake()
        {
            if (cards == null || cards.Length == 0)
            {
                Transform disc = transform.Find("MoonDisc"), halo = transform.Find("MoonHalo");
                cards = disc != null && halo != null ? new[] { halo, disc } : disc != null ? new[] { disc } : halo != null ? new[] { halo } : new Transform[0];
            }
            distance = new float[cards.Length];
            for (int i = 0; i < cards.Length; i++) distance[i] = cards[i] != null ? cards[i].localPosition.magnitude : 0f;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += Place;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Place;
        }

        private void LateUpdate()
        {
            if (viewCamera != null) Apply(viewCamera.transform.position);
        }

        private void Place(ScriptableRenderContext context, Camera camera)
        {
            if (camera == viewCamera && camera != null) Apply(camera.transform.position);
        }

        /// <summary>The camera's share of the way from station 8 to station 9 (0 .. 1, smoothed).</summary>
        public float Share(Vector3 at)
        {
            Vector3 way = toStation - fromStation;
            float t = way.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(at - fromStation, way) / way.sqrMagnitude) : 0f;
            return t * t * (3f - 2f * t);
        }

        private void Apply(Vector3 at)
        {
            float t = Share(at);
            if (Mathf.Abs(t - shown) < 1e-4f) return;
            shown = t;
            Vector3 dir = Vector3.Slerp(fromDirection, toDirection, t).normalized;
            Quaternion facing = Quaternion.LookRotation(dir);
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i] == null) continue;
                cards[i].localPosition = dir * distance[i];
                cards[i].localRotation = facing;
            }
        }
    }
}
