using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The view follows the big dragon (QUEST-SPEC-ACTS-2-3.md 5.0-5.3; a GAMEPLAY / DRAGON decision of Build 2): at the
    /// yard's station the HUD's stage card covers the top of the picture, and the boss drops out of the sky, takes off and
    /// circles high over the yard and out over the drop beside it, above the picture, behind the card or past its edge.
    /// While it flies in the yard (its drop on arrival, the climb after the take-off, the circling, the bank and the dive)
    /// the camera rig turns so that its body stays in the picture: CameraLookUp (degrees above the station's own pitch)
    /// follows the elevation of its chest above lookFromDegrees, at most lookMaxDegrees; CameraLookSide (degrees, right
    /// positive) its bearing beyond lookSideFromDegrees either side of the station's view, at most lookSideMaxDegrees;
    /// both on a spring, back to 0 as it comes down and in (on the ground, at the end of the dive, in the blinded veer
    /// before the camera walks to the gatehouse).
    /// It turns the rig only while the rig stands at the stage's station (the camera mover is not moving it): the station's
    /// rotation turned about the world's up axis by the side look and tilted up about its own x axis, and exactly the
    /// station's again once both are back to 0. The aim, the HUD's markers and the autopilot follow the camera as always;
    /// the ward stands where the station puts it.
    /// </summary>
    public partial class QuestDragon
    {
        [Header("The view follows the boss")]
        [Tooltip("At most this many degrees above the station's pitch (0: the view never tilts).")]
        public float lookMaxDegrees = 18f;
        [Tooltip("The view starts to follow the boss up when its chest is this many degrees above the level, seen from the station.")]
        public float lookFromDegrees = 4f;
        [Tooltip("At most this many degrees to either side of the station's view (0: the view never turns sideways).")]
        public float lookSideMaxDegrees = 30f;
        [Tooltip("The view starts to follow the boss sideways when its chest is this many degrees to one side of the station's view.")]
        public float lookSideFromDegrees = 22f;
        [Tooltip("How quickly the view follows (the spring's time, seconds).")]
        public float lookSeconds = 0.5f;

        /// <summary>Degrees the view is tilted up above the station's pitch now (0: the station's own view).</summary>
        public float CameraLookUp { get; private set; }

        /// <summary>Degrees the view is turned to the right (left negative) of the station's view now.</summary>
        public float CameraLookSide { get; private set; }

        private float lookVelocity, lookSideVelocity;
        private bool lookApplied;
        private Quaternion lookWritten;

        /// <summary>Where the look is heading for the boss's pose now (up, side): its chest's elevation and bearing while it flies in the yard.</summary>
        private void LookTargets(Transform station, out float up, out float side)
        {
            up = side = 0f;
            if (!bossActive) return;
            switch (move)
            {
                case Move.Approach:
                case Move.Circle:
                case Move.Join:
                case Move.Bank:
                case Move.Dive:
                case Move.PullUp:
                case Move.LandBack:
                    break;
                case Move.TakeOff:
                    if (airborneAt == float.PositiveInfinity) return;     // still on the ground
                    break;
                default:
                    return;
            }
            Vector3 chest = model != null && model.chest != null ? model.chest.position : bossPos + bossRot * new Vector3(0f, 2.5f, 1.5f);
            up = QuestDragonFlight.LookUp(QuestDragonFlight.Elevation(eye, chest), lookFromDegrees, lookMaxDegrees);
            float stationYaw = station != null ? station.eulerAngles.y : 0f;
            side = QuestDragonFlight.LookSide(QuestDragonFlight.Bearing(eye, stationYaw, chest), lookSideFromDegrees, lookSideMaxDegrees);
        }

        /// <summary>Every frame (LateUpdate, after the boss's pose): the springs, and the rig's turn while it stands at the station.</summary>
        private void UpdateLook()
        {
            float dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);
            Transform station = level != null && row != null && row.station >= 0 && row.station < level.stations.Length ? level.stations[row.station] : null;
            LookTargets(station, out float up, out float side);
            float spring = Mathf.Max(0.05f, lookSeconds);
            CameraLookUp = Mathf.SmoothDamp(CameraLookUp, up, ref lookVelocity, spring, 90f, dt);
            CameraLookSide = Mathf.SmoothDamp(CameraLookSide, side, ref lookSideVelocity, spring, 90f, dt);
            if (up <= 0f && CameraLookUp < 0.02f)
            {
                CameraLookUp = 0f;
                lookVelocity = 0f;
            }
            if (side == 0f && Mathf.Abs(CameraLookSide) < 0.02f)
            {
                CameraLookSide = 0f;
                lookSideVelocity = 0f;
            }
            QuestCameraMover mover = director != null ? director.mover : null;
            Transform rig = mover != null ? mover.rig : null;
            // Only while the rig stands at this stage's station: nothing else turns it then.
            if (rig == null || station == null || mover.IsMoving || (rig.position - station.position).sqrMagnitude > 0.0025f)
            {
                lookApplied = false;
                return;
            }
            // Someone else put the rig somewhere since the last turn (a jump): start from the station again.
            if (lookApplied && Quaternion.Angle(rig.rotation, lookWritten) > 0.05f) lookApplied = false;
            bool turned = CameraLookUp > 0f || CameraLookSide != 0f;
            if (!turned && !lookApplied) return;
            lookWritten = Quaternion.Euler(0f, CameraLookSide, 0f) * station.rotation * Quaternion.Euler(-CameraLookUp, 0f, 0f);
            rig.rotation = lookWritten;
            lookApplied = turned;
        }
    }
}
