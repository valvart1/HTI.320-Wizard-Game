using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The sound of walking on while the camera glides to the next obstacle: soft footsteps, one for every
    /// stride the camera travels (so they follow the move's gentle start and stop by themselves), on stone or,
    /// over the bridge, on wood. Nothing loud. The slow push-in after the victory is silent.
    /// </summary>
    public class QuestTravelFx : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public Transform viewCamera;

        [Header("Steps")]
        public float stride = 0.8f;             // metres per step
        [Range(0f, 1f)] public float volume = 0.2f;

        private bool walking, plankPlaced, leftFoot;
        private Vector3 last;
        private float travelled;

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.CameraMoveStarted += OnCameraMoveStarted;
            events.CameraArrived += OnCameraArrived;
            events.PlankPlaced += OnPlankPlaced;
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.CameraMoveStarted -= OnCameraMoveStarted;
            events.CameraArrived -= OnCameraArrived;
            events.PlankPlaced -= OnPlankPlaced;
        }

        private void OnCameraMoveStarted(int from, int to, float seconds)
        {
            // The last move is the push-in on the shining crystal: the wizard stands still and looks.
            walking = to < level.stations.Length - 1;
            last = viewCamera.position;
            travelled = stride * 0.5f;          // the first step comes after half a stride
        }

        private void OnCameraArrived(int station)
        {
            walking = false;
        }

        private void OnPlankPlaced()
        {
            plankPlaced = true;
        }

        private void Update()
        {
            if (!walking) return;
            Vector3 now = viewCamera.position;
            travelled += new Vector2(now.x - last.x, now.z - last.z).magnitude;
            last = now;
            if (travelled < stride) return;
            travelled -= stride;
            leftFoot = !leftFoot;

            // At the feet, a little to the left or right, so the steps alternate between the speakers.
            Vector3 foot = new Vector3(now.x, 0f, now.z) + viewCamera.right * (leftFoot ? -0.3f : 0.3f);
            float pitch = leftFoot ? 0.95f : 1.05f;
            if (OnThePlank(now)) QuestAudio.Play(QuestSfx.WoodKnock, foot, volume * 0.9f, 0.8f * pitch);
            else QuestAudio.Play(QuestSfx.Step, foot, volume, pitch);
        }

        // Over the bridge: within the plank's length and width, seen from the slot.
        private bool OnThePlank(Vector3 position)
        {
            if (!plankPlaced) return false;
            Vector3 local = level.plankSlot.InverseTransformPoint(position);
            return Mathf.Abs(local.z) < level.plankSize.z * 0.5f && Mathf.Abs(local.x) < level.plankSize.x;
        }
    }
}
