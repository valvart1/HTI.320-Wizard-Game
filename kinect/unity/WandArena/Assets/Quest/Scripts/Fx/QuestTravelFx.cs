using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The sound of walking on while the camera glides to the next obstacle: footsteps at a walker's steady pace,
    /// on stone or, over the bridge, on wood. The pace follows the camera's speed (a stride per 0.8 m; on a path
    /// marked Stairs a stride per two risers climbed) but stays between a brisk and a slow walk (0.46-0.85 s a step):
    /// the camera glides faster than a person walks, and one step per riser made a drum roll on the stair (6-10 a
    /// second). No steps in the glide's last slow metres. Each path says whether
    /// it has footsteps (QuestPath.footsteps): the slow push-ins are silent. A step sounds at the feet: the rig's
    /// height minus the eye height, so on the stair and in the yard it is not at y = 0.
    /// </summary>
    public class QuestTravelFx : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public Transform viewCamera;

        [Header("Steps")]
        public float stride = 0.8f;             // metres per step
        [Tooltip("On a path marked Stairs: one step per this much height (the stair's risers, QUEST-SPEC-ACTS-2-3.md 4.1).")]
        public float riser = 0.176f;
        [Tooltip("The eye above the feet (the stations' eye height).")]
        public float eyeHeight = 1.62f;
        [Tooltip("The shortest and longest time between two steps: a brisk and a slow walk.")]
        public float minInterval = 0.46f, maxInterval = 0.85f;
        [Tooltip("Below this speed (m/s, as walked) the camera is settling: no steps.")]
        public float minSpeed = 0.15f;
        [Range(0f, 1f)] public float volume = 0.2f;

        private bool walking, stairs, plankPlaced, leftFoot;
        private Vector3 last;
        private float phase;

        private void Start()
        {
            // -quest-recorded-steps: the recorded footsteps instead of the synthesised ones (QuestSynth.Steps.cs)
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-quest-recorded-steps") >= 0) QuestSynth.UseRecordedSteps = true;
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
            // Each path says how it sounds: the push-ins (on the shining crystal, into the dawn) are silent.
            int path = level.PathIndex(from, to);
            QuestFootsteps steps = path >= 0 && level.paths[path] != null ? level.paths[path].footsteps : QuestFootsteps.Stone;
            walking = steps != QuestFootsteps.None;
            stairs = steps == QuestFootsteps.Stairs;
            last = viewCamera.position;
            phase = 0.5f;          // the first step comes half a step after the start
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
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            // How far a walker went this frame: on a Stairs path a stride for every two risers climbed or the flat
            // distance (round the dais, across the landing), whichever is more; elsewhere the 3D distance.
            Vector3 flat = new Vector3(now.x - last.x, 0f, now.z - last.z);
            float walked = stairs ? Mathf.Max(Mathf.Abs(now.y - last.y) / (2f * riser) * stride, flat.magnitude) : Vector3.Distance(now, last);
            last = now;
            float speed = walked / dt;
            if (speed < minSpeed) return;
            phase += dt / Mathf.Clamp(stride / speed, minInterval, maxInterval);
            if (phase < 1f) return;
            phase = Mathf.Min(phase - 1f, 0.5f);       // never two steps in a row after a long frame
            leftFoot = !leftFoot;

            // At the feet, a little to the left or right, so the steps alternate between the speakers. On the stair
            // the foot lands on the riser's height (the eye is 1.5-1.75 m above the step under it).
            float feet = now.y - eyeHeight;
            if (stairs) feet = Mathf.Round(feet / riser) * riser;
            Vector3 foot = new Vector3(now.x, feet, now.z) + viewCamera.right * (leftFoot ? -0.3f : 0.3f);
            float pitch = leftFoot ? 0.95f : 1.05f;
            if (OnThePlank(now)) QuestAudio.Play(QuestSfx.StepWood, foot, volume * 0.9f, pitch);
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
