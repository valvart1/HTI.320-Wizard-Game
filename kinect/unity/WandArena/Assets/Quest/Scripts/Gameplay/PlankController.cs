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
    /// point on screen, or within snapDistance in the world; the HUD draws the zone as a ring (SnapZoneRadius)
    /// that lights up when the plank enters it (InSnapZone).
    /// THE PLAYER DOES IT (21 Nov 2026): the player brings the object to its slot. A struggling player gets a drop
    /// zone that grows (widenFrom..widenTo seconds after the grab, to widenedScreenRadius / widenedSnapDistance:
    /// AtWidestZone), but the object is never pulled toward the slot and never places itself; only the operator's
    /// Enter (QuestDirector.Skip: SnapNow) does. The carry's pullFrom, pullTo and autoPlaceSeconds are not read.
    /// The object, its slot, plane, bounds, hover and snap heights and the zone's times come from a QuestCarry of
    /// QuestLevel.carries (carryIndex: 0 = the plank, with today's values; Build 2 adds an instance for the key).
    /// </summary>
    public class PlankController : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public Camera viewCamera;
        [Tooltip("Which of QuestLevel.carries this controller moves (0 = the plank). Its values replace the fields below at start.")]
        public int carryIndex;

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

        [Header("Help for a struggling player (seconds since the plank was grabbed): the zone grows, nothing more")]
        public float widenFrom = 4f, widenTo = 16f;
        [Tooltip("The zone at widenTo: radius on screen (screen heights) and distance in the world (metres).")]
        public float widenedScreenRadius = 0.26f;
        public float widenedSnapDistance = 2.5f;

        public PlankState State { get; private set; } = PlankState.Resting;

        /// <summary>True once the plank lies in the slot.</summary>
        public bool IsPlaced => State == PlankState.Placed;

        /// <summary>0 far away .. 1 at the snap point (for anyone who wants to show it).</summary>
        public float Closeness { get; private set; }

        /// <summary>True while the plank is in the snap zone (it snaps after snapHoldSeconds), and while it snaps.</summary>
        public bool InSnapZone { get; private set; }

        /// <summary>The snap zone's radius on screen now, in screen heights (it grows for a struggling player).</summary>
        public float SnapZoneRadius { get; private set; }

        /// <summary>Seconds the object has followed the wand (0 when not following).</summary>
        public float SteerSeconds => State == PlankState.Following ? Time.unscaledTime - stateStartedAt : 0f;

        /// <summary>True while following with the drop zone at its widest (widenTo reached): the carry's highest help.</summary>
        public bool AtWidestZone => State == PlankState.Following && SteerSeconds >= widenTo;

        /// <summary>The plank has just entered the snap zone (the moment to flash the outline and tick).</summary>
        public event Action EnteredSnapZone;

        /// <summary>The point above the slot the plank has to be brought to.</summary>
        public Vector3 SnapPoint => Slot.position + Vector3.up * snapHeight;

        /// <summary>The carried object's target (the plank).</summary>
        public QuestTarget Carried { get; private set; }

        // The carry's geometry (from QuestLevel.carries[carryIndex], or the level's plank fields).
        private Transform Slot => carrySet ? carry.slot : level.plankSlot;
        private Transform Plane => carrySet ? carry.plane : level.plankPlane;
        private Vector2 PlaneMin => carrySet ? carry.planeMin : level.plankPlaneMin;
        private Vector2 PlaneMax => carrySet ? carry.planeMax : level.plankPlaneMax;
        private float Hover => carrySet ? carry.hover : level.plankHover;
        private QuestCarry carry;
        private bool carrySet;

        private Transform plank;
        private Vector3 restPosition, liftedPosition, goal, velocity, snapFromPosition;
        private Vector3 floatPosition;     // where the plank floats, without the bob
        private Quaternion restRotation, snapFromRotation;
        private float stateStartedAt, riseSeconds, nearSeconds, startDistance;
        private WandInput wand;

        private void Start()
        {
            wand = WandInput.Instance;
            if (level == null) return;
            if (carryIndex >= 0 && carryIndex < level.carries.Length && level.carries[carryIndex].IsSet)
            {
                carry = level.carries[carryIndex];
                carrySet = true;
                snapHeight = carry.snapHeight;
                widenFrom = carry.widenFrom;
                widenTo = carry.widenTo;
                Carried = carry.target;
            }
            else
            {
                Carried = level.plank;
            }
            if (Carried != null) plank = Carried.transform;
        }

        // ---------------------------------------------------------------- called by QuestDirector

        /// <summary>Levitation hit the plank: tremble, then rise. 'seconds' is the whole rise (the spell's success time).</summary>
        public void Lift(float seconds)
        {
            if (plank == null || State != PlankState.Resting) return;
            restPosition = plank.position;
            restRotation = plank.rotation;
            liftedPosition = restPosition + Vector3.up * Hover;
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

        /// <summary>Glide into the slot now: only the operator's skip (Enter, N) calls this; the player's own carry snaps in the zone.</summary>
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
                          Plane, PlaneMin, PlaneMax, out Vector3 hit))
            {
                goal = hit;
            }

            // The zone for this moment (it grows for a struggling player). The object goes where the wand points:
            // nothing pulls it toward the slot (THE PLAYER DOES IT).
            float progress = QuestEase.Remap01(t, widenFrom, widenTo);
            SnapZoneRadius = Mathf.Lerp(snapScreenRadius, widenedScreenRadius, progress);
            float zoneMetres = Mathf.Lerp(snapDistance, widenedSnapDistance, progress);

            floatPosition = Vector3.SmoothDamp(floatPosition, goal, ref velocity, followSmoothing, maxSpeed, dt);

            // Yaw turns from the start's toward the slot's as the plank comes closer; it banks with its speed.
            float distance = Vector3.Distance(floatPosition, SnapPoint);
            float near = snapDistance * 0.5f;     // 0 at the grab, 1 this close to the snap point
            Closeness = 1f - Mathf.Clamp01((distance - near) / Mathf.Max(0.1f, startDistance - near));
            Quaternion yaw = Quaternion.Slerp(restRotation, Slot.rotation, QuestEase.Smoothstep(Closeness));
            Vector3 local = Quaternion.Inverse(yaw) * velocity;
            float roll = Mathf.Clamp(-local.x * bankPerSpeed, -maxBank, maxBank);
            float pitch = Mathf.Clamp(local.z * bankPerSpeed * 0.6f - velocity.y * bankPerSpeed * 0.4f, -maxBank, maxBank);
            plank.SetPositionAndRotation(floatPosition + Bob(t), yaw * Quaternion.Euler(pitch, 0f, roll));

            // Snap when the player has held it in the zone for a moment (never by itself).
            bool inZone = ScreenDistance(floatPosition) <= SnapZoneRadius || distance <= zoneMetres;
            SetInZone(inZone);
            nearSeconds = inZone ? nearSeconds + dt : 0f;
            if (nearSeconds >= snapHoldSeconds) SnapNow();
        }

        private void Snap(float t)
        {
            float u = QuestEase.Smootherstep(t / Mathf.Max(0.05f, snapSeconds));
            Vector3 position = Vector3.Lerp(snapFromPosition, Slot.position, u);
            // A small arc: it settles down onto the ledges rather than sliding in.
            position.y += Mathf.Sin(u * Mathf.PI) * 0.08f;
            plank.SetPositionAndRotation(position, Quaternion.Slerp(snapFromRotation, Slot.rotation, u));
            Closeness = 1f;
            if (u >= 1f)
            {
                plank.SetPositionAndRotation(Slot.position, Slot.rotation);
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
            // The carried thing by name (polish, 22 Nov): the key's carry is not "the plank"; Act I's line stays as it was.
            bool key = Carried != null && Carried.stage == QuestStage.GateKey;
            Debug.Log(key ? "[Quest] the GateKey is over the slot" : "[Quest] the plank is over the slot");
            EnteredSnapZone?.Invoke();
            if (QuestEvents.Instance != null) QuestEvents.Instance.RaiseCarryEnteredZone(Carried);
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
