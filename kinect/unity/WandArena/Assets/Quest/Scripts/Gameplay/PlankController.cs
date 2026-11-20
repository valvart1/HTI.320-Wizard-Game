using System;
using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>What the plank is doing.</summary>
    public enum PlankState { Resting, Rising, Following, Snapping, Placed }

    /// <summary>
    /// Moves the plank at the chasm. From the Levitation success on, the Plank object's transform belongs to this
    /// script (QuestDirector tells it when):
    ///   Lift        the plank trembles, then rises plankHover above where it lay (within Levitation's success time)
    ///   BeginFollow it follows the wand: the goal is where the pointer's ray meets the plankPlane (a vertical
    ///               plane through the plank's start and the bridge slot), so the plank is always under the
    ///               pointer on screen: wand right = toward the gap, wand up = higher
    ///   snap        in the snap zone around the point above the slot it glides into the slot's pose; then
    ///               IsPlaced is true
    /// The snap zone is measured on screen, because that is what the player sees: the plane runs away from the
    /// camera, so a hand stopping 5 cm short leaves the plank a metre short in depth, which a flat picture does
    /// not show. The plank is in the zone when its centre is within snapScreenRadius (screen heights) of the snap
    /// point on screen, or within snapDistance in the world. Near the zone a magnet pulls the goal in, and the HUD
    /// draws the zone as a ring (SnapZoneRadius) that lights up when the plank enters it (InSnapZone).
    /// A struggling player gets more help: the zone grows, then the goal is pulled toward the slot, and after
    /// 'autoPlaceSeconds' the plank goes in by itself, so the chasm can never stop the game.
    /// </summary>
    public class PlankController : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public Camera viewCamera;

        [Header("Rise")]
        [Tooltip("Seconds the plank trembles before it rises.")]
        public float trembleSeconds = 0.35f;
        public float trembleMetres = 0.015f;

        [Header("Follow")]
        [Tooltip("Smoothing of the spring that pulls the plank to its goal (seconds, critically damped).")]
        public float followSmoothing = 0.25f;
        [Tooltip("Top speed, metres per second.")]
        public float maxSpeed = 4f;
        [Tooltip("Height of the gentle up-and-down bob while it floats (metres).")]
        public float bobMetres = 0.035f;
        [Tooltip("How much it banks with its speed (degrees per m/s), and the most it banks.")]
        public float bankPerSpeed = 3.5f;
        public float maxBank = 7f;

        [Header("Snap into the slot")]
        [Tooltip("The snap zone on screen: the plank's centre within this many screen heights of the snap point (snapHeight above the slot)...")]
        public float snapScreenRadius = 0.12f;
        [Tooltip("...or within this many metres of it in the world...")]
        public float snapDistance = 1.5f;
        public float snapHeight = 0.5f;
        [Tooltip("...for this long.")]
        public float snapHoldSeconds = 0.25f;
        [Tooltip("Seconds of the glide into the slot.")]
        public float snapSeconds = 0.7f;
        [Tooltip("Within this many times the zone's radius, the goal is pulled toward the snap point (a magnet)...")]
        public float magnetRange = 1.5f;
        [Tooltip("...by up to this much (0..1) at the zone's edge.")]
        public float magnetStrength = 0.6f;

        [Header("Help for a struggling player (seconds since the plank was grabbed)")]
        public float widenFrom = 4f, widenTo = 16f;
        [Tooltip("The zone at widenTo: radius on screen (screen heights) and distance in the world (metres).")]
        public float widenedScreenRadius = 0.26f;
        public float widenedSnapDistance = 2.5f;
        public float pullFrom = 12f, pullTo = 24f;
        [Tooltip("How much the goal is pulled toward the slot at pullTo (0..1).")]
        public float maxPull = 0.85f;
        [Tooltip("At this many seconds the plank goes into the slot by itself.")]
        public float autoPlaceSeconds = 28f;

        public PlankState State { get; private set; } = PlankState.Resting;

        /// <summary>True once the plank lies in the slot.</summary>
        public bool IsPlaced => State == PlankState.Placed;

        /// <summary>0 far away .. 1 at the snap point (for anyone who wants to show it).</summary>
        public float Closeness { get; private set; }

        /// <summary>True while the plank is in the snap zone (it snaps after snapHoldSeconds), and while it snaps.</summary>
        public bool InSnapZone { get; private set; }

        /// <summary>The snap zone's radius on screen now, in screen heights (it grows for a struggling player).</summary>
        public float SnapZoneRadius { get; private set; }

        /// <summary>The plank has just entered the snap zone (the moment to flash the outline and tick).</summary>
        public event Action EnteredSnapZone;

        /// <summary>The point above the slot the plank has to be brought to.</summary>
        public Vector3 SnapPoint => level.plankSlot.position + Vector3.up * snapHeight;

        private Transform plank;
        private Vector3 restPosition, liftedPosition, goal, velocity, snapFromPosition;
        private Vector3 floatPosition;     // where the plank floats, without the bob
        private Quaternion restRotation, snapFromRotation;
        private float stateStartedAt, riseSeconds, nearSeconds, startDistance;
        private WandInput wand;

        private void Start()
        {
            wand = WandInput.Instance;
            if (level != null && level.plank != null) plank = level.plank.transform;
        }

        // ---------------------------------------------------------------- called by QuestDirector

        /// <summary>Levitation hit the plank: tremble, then rise. 'seconds' is the whole rise (the spell's success time).</summary>
        public void Lift(float seconds)
        {
            if (plank == null || State != PlankState.Resting) return;
            restPosition = plank.position;
            restRotation = plank.rotation;
            liftedPosition = restPosition + Vector3.up * level.plankHover;
            riseSeconds = Mathf.Max(trembleSeconds + 0.2f, seconds);
            Enter(PlankState.Rising);
        }

        /// <summary>The plank follows the wand from now on.</summary>
        public void BeginFollow()
        {
            if (plank == null) return;
            if (State == PlankState.Resting) Lift(0f);
            plank.position = liftedPosition;
            floatPosition = goal = liftedPosition;
            velocity = Vector3.zero;
            nearSeconds = 0f;
            InSnapZone = false;
            SnapZoneRadius = snapScreenRadius;
            startDistance = Mathf.Max(1f, Vector3.Distance(liftedPosition, SnapPoint));
            Enter(PlankState.Following);
        }

        /// <summary>Glide into the slot now (the help timer, or N for whoever runs the demo).</summary>
        public void SnapNow()
        {
            if (plank == null || State == PlankState.Snapping || State == PlankState.Placed) return;
            snapFromPosition = plank.position;
            snapFromRotation = plank.rotation;
            SetInZone(true);
            Enter(PlankState.Snapping);
        }

        // ---------------------------------------------------------------- every frame

        private void Update()
        {
            if (plank == null) return;
            float t = Time.unscaledTime - stateStartedAt;
            switch (State)
            {
                case PlankState.Rising: Rise(t); break;
                case PlankState.Following: Follow(t, Time.unscaledDeltaTime); break;
                case PlankState.Snapping: Snap(t); break;
            }
        }

        private void Rise(float t)
        {
            if (t < trembleSeconds)
            {
                // A nervous shiver: the magic takes hold.
                float k = t * 40f;
                var shake = new Vector3(Mathf.PerlinNoise(k, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, k) - 0.5f, Mathf.PerlinNoise(k, 1.9f) - 0.5f);
                plank.SetPositionAndRotation(restPosition + shake * (2f * trembleMetres),
                                             restRotation * Quaternion.Euler(shake.x * 3f, 0f, shake.z * 3f));
                return;
            }
            float u = QuestEase.Remap01(t, trembleSeconds, riseSeconds);
            float lift = QuestEase.OutCubic(u);
            // It comes up tilted a little and levels out at the top.
            plank.SetPositionAndRotation(Vector3.Lerp(restPosition, liftedPosition, lift),
                                         restRotation * Quaternion.Euler(4f * Mathf.Sin(u * Mathf.PI), 0f, -3f * Mathf.Sin(u * Mathf.PI)));
        }

        private void Follow(float t, float dt)
        {
            // The goal: where the pointer's ray meets the plank's plane. While the wand is not tracked it stays.
            if (wand == null) wand = WandInput.Instance;
            if (wand != null && wand.IsTracked && viewCamera != null &&
                PlaneGoal(viewCamera.ViewportPointToRay(new Vector3(wand.ScreenPoint.x, wand.ScreenPoint.y, 0f)),
                          level.plankPlane, level.plankPlaneMin, level.plankPlaneMax, out Vector3 hit))
            {
                goal = hit;
            }

            // The zone for this moment (it grows for a struggling player).
            float progress = QuestEase.Remap01(t, widenFrom, widenTo);
            SnapZoneRadius = Mathf.Lerp(snapScreenRadius, widenedScreenRadius, progress);
            float zoneMetres = Mathf.Lerp(snapDistance, widenedSnapDistance, progress);

            // A magnet near the zone, and the help: the goal is pulled toward the slot more and more.
            float magnet = magnetStrength * QuestEase.Smoothstep(QuestEase.Remap01(ScreenDistance(goal), magnetRange * SnapZoneRadius, SnapZoneRadius));
            float pull = Mathf.Max(magnet, maxPull * QuestEase.Smoothstep(QuestEase.Remap01(t, pullFrom, pullTo)));
            Vector3 target = Vector3.Lerp(goal, SnapPoint, pull);

            floatPosition = Vector3.SmoothDamp(floatPosition, target, ref velocity, followSmoothing, maxSpeed, dt);

            // Yaw turns from the start's toward the slot's as the plank comes closer; it banks with its speed.
            float distance = Vector3.Distance(floatPosition, SnapPoint);
            float near = snapDistance * 0.5f;     // 0 at the grab, 1 this close to the snap point
            Closeness = 1f - Mathf.Clamp01((distance - near) / Mathf.Max(0.1f, startDistance - near));
            Quaternion yaw = Quaternion.Slerp(restRotation, level.plankSlot.rotation, QuestEase.Smoothstep(Closeness));
            Vector3 local = Quaternion.Inverse(yaw) * velocity;
            float roll = Mathf.Clamp(-local.x * bankPerSpeed, -maxBank, maxBank);
            float pitch = Mathf.Clamp(local.z * bankPerSpeed * 0.6f - velocity.y * bankPerSpeed * 0.4f, -maxBank, maxBank);
            plank.SetPositionAndRotation(floatPosition + Bob(t), yaw * Quaternion.Euler(pitch, 0f, roll));

            // Snap when it has been in the zone for a moment, or by itself after autoPlaceSeconds.
            bool inZone = ScreenDistance(floatPosition) <= SnapZoneRadius || distance <= zoneMetres;
            SetInZone(inZone);
            nearSeconds = inZone ? nearSeconds + dt : 0f;
            if (nearSeconds >= snapHoldSeconds || t >= autoPlaceSeconds)
            {
                if (t >= autoPlaceSeconds) Debug.Log("[Quest] the plank goes into place by itself (" + autoPlaceSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s)");
                SnapNow();
            }
        }

        private void Snap(float t)
        {
            float u = QuestEase.Smootherstep(t / Mathf.Max(0.05f, snapSeconds));
            Vector3 position = Vector3.Lerp(snapFromPosition, level.plankSlot.position, u);
            // A small arc: it settles down onto the ledges rather than sliding in.
            position.y += Mathf.Sin(u * Mathf.PI) * 0.08f;
            plank.SetPositionAndRotation(position, Quaternion.Slerp(snapFromRotation, level.plankSlot.rotation, u));
            Closeness = 1f;
            if (u >= 1f)
            {
                plank.SetPositionAndRotation(level.plankSlot.position, level.plankSlot.rotation);
                Enter(PlankState.Placed);
            }
        }

        private Vector3 Bob(float t)
        {
            return Vector3.up * (bobMetres * Mathf.Sin(t * Mathf.PI * 2f * 0.45f));
        }

        private void Enter(PlankState state)
        {
            State = state;
            stateStartedAt = Time.unscaledTime;
        }

        private void SetInZone(bool inZone)
        {
            if (inZone == InSnapZone) return;
            InSnapZone = inZone;
            if (!inZone) return;
            Debug.Log("[Quest] the plank is over the slot");
            EnteredSnapZone?.Invoke();
        }

        /// <summary>Screen distance (screen heights) between a world point and the snap point; infinite if either is behind the camera.</summary>
        private float ScreenDistance(Vector3 world)
        {
            if (viewCamera == null) return float.PositiveInfinity;
            Vector3 a = viewCamera.WorldToViewportPoint(world), b = viewCamera.WorldToViewportPoint(SnapPoint);
            if (a.z <= 0.05f || b.z <= 0.05f) return float.PositiveInfinity;
            return QuestAim.ScreenDistance(a, b, viewCamera.aspect);
        }

        /// <summary>The snap zone after 'seconds' of steering, in the world (metres): snapDistance, growing between widenFrom and widenTo.</summary>
        public float SnapDistanceAt(float seconds)
        {
            return Mathf.Lerp(snapDistance, widenedSnapDistance, QuestEase.Remap01(seconds, widenFrom, widenTo));
        }

        /// <summary>The snap zone after 'seconds' of steering, on screen (screen heights).</summary>
        public float SnapScreenRadiusAt(float seconds)
        {
            return Mathf.Lerp(snapScreenRadius, widenedScreenRadius, QuestEase.Remap01(seconds, widenFrom, widenTo));
        }

        // ---------------------------------------------------------------- the geometry, as a plain function (tested)

        /// <summary>
        /// Where a ray meets the plane of 'plane' (its +z is the normal), limited to min..max in the plane's own
        /// x and y. False when the ray runs along the plane or away from it (the goal then stays where it was).
        /// </summary>
        public static bool PlaneGoal(Ray ray, Transform plane, Vector2 min, Vector2 max, out Vector3 goal)
        {
            goal = Vector3.zero;
            if (plane == null) return false;
            var p = new Plane(plane.forward, plane.position);
            float along = Vector3.Dot(ray.direction, plane.forward);
            if (Mathf.Abs(along) < 0.02f || !p.Raycast(ray, out float distance) || distance > 60f) return false;
            Vector3 local = plane.InverseTransformPoint(ray.GetPoint(distance));
            local.x = Mathf.Clamp(local.x, min.x, max.x);
            local.y = Mathf.Clamp(local.y, min.y, max.y);
            local.z = 0f;
            goal = plane.TransformPoint(local);
            return true;
        }
    }
}
