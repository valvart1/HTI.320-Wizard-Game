using KinectWand;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Places the wand in the picture from WandInput's pose.
    ///  - The tip is WandInput.GetWorldTip(ShoulderAnchor): real metres from the player's shoulders, with the
    ///    anchor a little in front of the camera so a hand held out lands in view.
    ///  - The shaft runs from an off-screen grip point (lower right) to the tip, bent 35 % toward the wand's
    ///    reported direction, and stretches a little so the handle always leaves through the corner.
    ///  - Not tracked: the tip eases to a rest pose. No player: the wand sinks out of frame.
    /// The tip is smoothed with a critically damped spring (50 ms) on unscaled time, so 30 Hz Kinect data
    /// looks fluid and hit-stop does not freeze the wand.
    /// </summary>
    [DefaultExecutionOrder(70)]     // after CameraFeedback, so the wand does not lag behind the camera shake
    public class WandRig : MonoBehaviour
    {
        public static WandRig Instance { get; private set; }

        [Header("Scene references")]
        public Transform viewCamera;        // Main Camera
        public Transform anchor;            // ShoulderAnchor, child of the camera
        public Transform wandModel;         // wand mesh: tip at its origin, handle toward -z
        public Transform tipAnchor;         // follows the tip without scale; effects hang here

        [Header("Pose (camera-local metres; tune on the real sensor)")]
        public Vector3 anchorOffset = new Vector3(0.10f, -0.20f, 0.30f);
        public Vector3 gripPoint = new Vector3(0.34f, -0.44f, 0.22f);
        public Vector3 restTip = new Vector3(0.30f, -0.27f, 0.60f);
        public Vector3 awayTip = new Vector3(0.40f, -0.80f, 0.40f);
        public float worldScale = 1f;
        public float wandLength = 0.45f;
        [Range(0f, 1f)] public float directionBlend = 0.35f;
        public float smoothTime = 0.05f;
        public bool leftHanded;
        [Tooltip("The tracked tip is kept inside this fraction of the picture (1 = up to the screen edge), so its effects stay visible when a gesture ends low or far to the side.")]
        [Range(0.5f, 1f)] public float keepInView = 0.9f;

        /// <summary>Smoothed tip position in world space.</summary>
        public Vector3 TipPosition { get; private set; }

        /// <summary>Unit vector along the wand, from handle to tip, world space.</summary>
        public Vector3 TipDirection { get; private set; } = Vector3.forward;

        /// <summary>Tip velocity relative to the camera, in world axes (m/s).</summary>
        public Vector3 TipVelocity { get; private set; }

        /// <summary>WandInput.Speed (m/s, smoothed by the bridge; 0 while not tracked).</summary>
        public float Speed { get; private set; }

        /// <summary>1 while tracked, easing to 0 over half a second when tracking is lost.</summary>
        public float TrackedBlend { get; private set; }

        public bool Tracked { get; private set; }

        /// <summary>The tip in camera-local space (stable under camera shake); used by the gesture ribbon.</summary>
        public Vector3 TipLocal => tipLocal;

        private WandInput wand;
        private Camera viewCameraComponent;
        private Vector3 tipLocal, tipVelocityLocal;
        private float recoil, recoilVelocity;
        private float side = 1f;

        private void Awake()
        {
            Instance = this;
            leftHanded |= ArenaCommandLine.LeftHanded;
            side = leftHanded ? -1f : 1f;
            anchor.localPosition = Mirror(anchorOffset);
            tipLocal = Mirror(awayTip);
            viewCameraComponent = viewCamera.GetComponent<Camera>();
        }

        private void Start()
        {
            wand = WandInput.Instance;
        }

        private Vector3 Mirror(Vector3 v) => new Vector3(v.x * side, v.y, v.z);

        /// <summary>Pulls a camera-local point back inside the view frustum (shrunk by keepInView).</summary>
        private Vector3 ClampToView(Vector3 local)
        {
            if (viewCameraComponent == null) return local;
            local.z = Mathf.Max(local.z, 0.2f);
            float halfHeight = local.z * Mathf.Tan(viewCameraComponent.fieldOfView * 0.5f * Mathf.Deg2Rad) * keepInView;
            float halfWidth = halfHeight * viewCameraComponent.aspect;
            local.x = Mathf.Clamp(local.x, -halfWidth, halfWidth);
            local.y = Mathf.Clamp(local.y, -halfHeight, halfHeight);
            return local;
        }

        /// <summary>Kicks the wand back along its axis (it springs forward again).</summary>
        public void Recoil(float metres)
        {
            recoilVelocity -= metres * 40f;
        }

        private void LateUpdate()
        {
            if (wand == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Tracked = wand.IsTracked;
            Speed = wand.Speed;
            TrackedBlend = Mathf.MoveTowards(TrackedBlend, Tracked ? 1f : 0f, dt * 2f);

            // Where the tip should be, in camera-local space.
            Vector3 target;
            float smooth;
            if (!wand.PlayerPresent) { target = Mirror(awayTip); smooth = 0.25f; }
            else if (!Tracked) { target = Mirror(restTip); smooth = 0.18f; }
            else
            {
                target = ClampToView(viewCamera.InverseTransformPoint(wand.GetWorldTip(anchor, worldScale)));
                smooth = smoothTime;
            }
            tipLocal = Vector3.SmoothDamp(tipLocal, target, ref tipVelocityLocal, smooth, Mathf.Infinity, dt);

            // Recoil: a stiff spring along the wand's axis.
            recoilVelocity += (-recoil * 900f - recoilVelocity * 36f) * dt;
            recoil += recoilVelocity * dt;

            Vector3 grip = viewCamera.TransformPoint(Mirror(gripPoint));
            Vector3 tip = viewCamera.TransformPoint(tipLocal);
            Vector3 along = (tip - grip).normalized;
            Vector3 reported = wand.GetWorldDirection(anchor);
            Vector3 direction = Vector3.Slerp(along, reported, directionBlend * TrackedBlend).normalized;
            tip += direction * recoil;

            TipPosition = tip;
            TipDirection = direction;
            TipVelocity = viewCamera.TransformVector(tipVelocityLocal);

            // Stretch the shaft so the handle still reaches the off-screen grip.
            float stretch = Mathf.Clamp(Vector3.Distance(grip, tip) / wandLength, 0.9f, 1.5f);
            Quaternion rotation = Quaternion.LookRotation(direction, viewCamera.up);
            wandModel.SetPositionAndRotation(tip, rotation);
            wandModel.localScale = new Vector3(1f, 1f, stretch);
            tipAnchor.SetPositionAndRotation(tip, rotation);
        }
    }
}
