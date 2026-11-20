using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Decides whether the wand points at the current obstacle's target, and shows it: writes
    /// QuestTarget.Highlight every frame (the effects draw it as a rim).
    ///
    /// The pointer is WandInput.ScreenPoint: where the hand is, mapped onto the screen (turning the wrist barely
    /// moves it). A target counts as aimed at when the pointer is within (r + assist) of the target's aim point on
    /// screen, measured in screen heights: r is the target's aimRadius as it appears at its distance, assist is a
    /// generous extra margin because Kinect aiming is coarse. Leaving needs 1.25 times that distance, so the
    /// highlight does not flicker at the edge.
    ///
    /// A gesture moves the hand (a swipe ends high, a zigzag low), so QuestDirector calls Latch() at
    /// WandInput.CastStarted and the pointer of that moment decides the cast. Having been on the target a moment
    /// before also counts (see ResolveCast). The director owns the rules; this script only measures.
    /// </summary>
    public class QuestAim : MonoBehaviour
    {
        [Header("Scene references")]
        public Camera viewCamera;
        public QuestLevel level;

        [Header("Aim assist (screen heights)")]
        [Tooltip("Margin added around every target at the start of each obstacle.")]
        public float baseAssist = 0.12f;
        [Tooltip("Every cast that missed the target multiplies the margin by this...")]
        public float missGrowth = 1.6f;
        [Tooltip("...up to this.")]
        public float maxAssist = 0.6f;
        [Tooltip("Leaving the target needs this many times the distance that entering needs (no flicker at the edge).")]
        public float leaveFactor = 1.25f;

        [Header("Timing (seconds)")]
        [Tooltip("The pointer latched at a gesture's start decides the cast for this long.")]
        public float latchSeconds = 2.5f;
        [Tooltip("Having been on the target this recently also counts for a cast.")]
        public float recentSeconds = 0.8f;
        [Tooltip("When the bridge announces a gesture only together with its result (it does after a recent cast, " +
                 "or when the arm is raised straight into the gesture), the gesture itself took up to about this " +
                 "long: being on the target at any time in it counts.")]
        public float unannouncedSeconds = 2f;
        [Tooltip("Seconds the highlight takes to come up or go down.")]
        public float highlightSeconds = 0.15f;

        [Header("Help for a stuck player (set by QuestDirector)")]
        [Tooltip("Highest value of the pulsing 'beacon' highlight shown when the player seems stuck.")]
        public float beaconLevel = 0.45f;

        /// <summary>The target that can be aimed at now (null between obstacles).</summary>
        public QuestTarget Target { get; private set; }

        /// <summary>True while the pointer is on the target (with the enter/leave hysteresis).</summary>
        public bool IsOnTarget { get; private set; }

        /// <summary>The pointer, viewport 0..1. Keeps its last place while the wand is not tracked.</summary>
        public Vector2 Pointer { get; private set; } = new Vector2(0.5f, 0.5f);

        /// <summary>True while the wand is tracked (the pointer moves).</summary>
        public bool IsTracked { get; private set; }

        /// <summary>The current margin around the target, screen heights.</summary>
        public float Assist { get; private set; }

        /// <summary>Set by the director: the target pulses gently even when not aimed at.</summary>
        public bool Beacon { get; set; }

        /// <summary>Set by the director: the assist covers the whole screen (the player has been stuck for long).</summary>
        public bool AssistEverywhere { get; set; }

        private WandInput wand;
        private Vector2 latchedPoint;
        private bool forgiveNext;
        private float latchedAt = float.NegativeInfinity;
        private float lastOnTargetAt = float.NegativeInfinity;
        private QuestTarget[] allTargets = new QuestTarget[0];
        private float[] shown = new float[0];

        private void Start()
        {
            wand = WandInput.Instance;
            Assist = baseAssist;
            if (level != null) allTargets = new[] { level.lantern, level.plank, level.barrier, level.crystal };
            shown = new float[allTargets.Length];
        }

        // ---------------------------------------------------------------- called by QuestDirector

        /// <summary>A new obstacle (or null between obstacles): the margin starts small again.</summary>
        public void SetTarget(QuestTarget target)
        {
            if (target == Target) return;
            Target = target;
            IsOnTarget = false;
            Assist = baseAssist;
            Beacon = false;
            AssistEverywhere = false;
            // The latch stays: a spell recognized just before the camera arrived is judged on arrival by where
            // its gesture started (QuestDirector.earlyCastSeconds). Every cast result uses the latch up.
            lastOnTargetAt = float.NegativeInfinity;
        }

        /// <summary>A gesture started (WandInput.CastStarted): its starting point decides the cast.</summary>
        public void Latch()
        {
            latchedPoint = Pointer;
            latchedAt = Time.unscaledTime;
        }

        /// <summary>
        /// The next cast counts as on the target whenever the target is in view. For a spell recognized in the last
        /// moment of a camera move: the target slid across the picture while the gesture was drawn, so where it
        /// started says little about what the player meant.
        /// </summary>
        public void ForgiveNextCast()
        {
            forgiveNext = true;
        }

        /// <summary>The right spell missed: make the target easier to hit.</summary>
        public void WidenAssist()
        {
            Assist = Mathf.Min(maxAssist, Mathf.Max(Assist, baseAssist) * missGrowth);
        }

        /// <summary>
        /// For a cast that just arrived: the screen point that counts and whether it hits the target. Uses up the
        /// latch (one cast per gesture start). Generous on purpose: the latched point, the pointer now, and having
        /// been on the target recently all count.
        /// </summary>
        public bool ResolveCast(out Vector2 point)
        {
            float now = Time.unscaledTime;
            float latchAge = now - latchedAt;
            bool latched = latchAge <= latchSeconds;
            // cast_start in the same moment as the result: the gesture was not announced while it was drawn.
            bool announced = latched && latchAge > 0.1f;
            point = announced ? latchedPoint : Pointer;
            latchedAt = float.NegativeInfinity;
            bool forgive = forgiveNext;
            forgiveNext = false;

            if (Target == null) return false;
            if (AssistEverywhere) return true;
            if (forgive && TargetViewport(out Vector2 v) && v.x >= 0f && v.x <= 1f && v.y >= 0f && v.y <= 1f) return true;
            float window = announced ? recentSeconds : unannouncedSeconds;
            return Distance(point) <= 1f || IsOnTarget || now - lastOnTargetAt <= window;
        }

        /// <summary>
        /// The world point a cast at 'viewport' meant on the target: the target's aim point, or for a flat target
        /// (the barrier) where the pointer's ray meets the wall, kept inside the wall with a small margin.
        /// </summary>
        public Vector3 PointOnTarget(Vector2 viewport, QuestTarget target)
        {
            if (target == null) return PointAlongRay(viewport, 5f);
            if (level == null || target != level.barrier || viewCamera == null) return target.AimPoint;

            Transform wall = target.transform;
            Ray ray = viewCamera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            var plane = new Plane(wall.forward, wall.position);
            Vector3 local;
            if (plane.Raycast(ray, out float distance)) local = wall.InverseTransformPoint(ray.GetPoint(distance));
            else local = wall.InverseTransformPoint(target.AimPoint);
            Vector2 half = level.barrierSize * 0.5f - new Vector2(0.25f, 0.25f);
            local.x = Mathf.Clamp(local.x, -half.x, half.x);
            local.y = Mathf.Clamp(local.y, -half.y, half.y);
            local.z = 0f;
            return wall.TransformPoint(local);
        }

        /// <summary>The point 'metres' along the pointer's ray (or at the target's depth when there is a target).</summary>
        public Vector3 PointAlongRay(Vector2 viewport, float metres)
        {
            if (viewCamera == null) return Vector3.zero;
            Ray ray = viewCamera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            if (Target != null) metres = Mathf.Max(0.5f, Vector3.Dot(Target.AimPoint - ray.origin, ray.direction));
            return ray.GetPoint(metres);
        }

        /// <summary>The current target's position on screen (viewport); false if it is behind the camera or there is none.</summary>
        public bool TargetViewport(out Vector2 viewport)
        {
            viewport = new Vector2(0.5f, 0.5f);
            if (Target == null || viewCamera == null) return false;
            Vector3 v = viewCamera.WorldToViewportPoint(Target.AimPoint);
            viewport = new Vector2(v.x, v.y);
            return v.z > 0f;
        }

        /// <summary>The current target's aim circle without the assist margin, in screen heights (0 if there is none).</summary>
        public float TargetScreenRadius()
        {
            if (Target == null || viewCamera == null) return 0f;
            float depth = viewCamera.WorldToViewportPoint(Target.AimPoint).z;
            return depth > 0.05f ? ApparentRadius(Target.aimRadius, depth, viewCamera.fieldOfView) : 0f;
        }

        // ---------------------------------------------------------------- every frame

        private void Update()
        {
            if (wand == null) wand = WandInput.Instance;
            IsTracked = wand != null && wand.IsTracked;
            if (wand != null) Pointer = wand.ScreenPoint;    // WandInput keeps the last good point while untracked

            if (Target != null)
            {
                float d = Distance(Pointer);
                IsOnTarget = AssistEverywhere || (IsOnTarget ? d <= leaveFactor : d <= 1f);
                if (IsOnTarget) lastOnTargetAt = Time.unscaledTime;
            }
            else
            {
                IsOnTarget = false;
            }
            WriteHighlights();
        }

        private void WriteHighlights()
        {
            float step = Time.unscaledDeltaTime / Mathf.Max(0.01f, highlightSeconds);
            // The beacon pulses between a third of beaconLevel and beaconLevel, once every 1.6 s.
            float beacon = beaconLevel * (0.66f + 0.34f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 1.6f));
            for (int i = 0; i < allTargets.Length; i++)
            {
                QuestTarget t = allTargets[i];
                if (t == null) continue;
                float goal = 0f;
                if (t == Target)
                {
                    goal = IsOnTarget ? 1f : 0f;
                    if (Beacon) goal = Mathf.Max(goal, beacon);
                }
                shown[i] = Mathf.MoveTowards(shown[i], goal, step);
                t.Highlight = shown[i];
            }
        }

        /// <summary>The pointer's distance from the target in units of (r + assist): 1 = right at the edge.</summary>
        private float Distance(Vector2 pointer)
        {
            if (Target == null || viewCamera == null) return float.PositiveInfinity;
            Vector3 v = viewCamera.WorldToViewportPoint(Target.AimPoint);
            if (v.z <= 0.05f) return float.PositiveInfinity;   // behind the camera
            float r = ApparentRadius(Target.aimRadius, v.z, viewCamera.fieldOfView);
            return ScreenDistance(pointer, new Vector2(v.x, v.y), viewCamera.aspect) / Mathf.Max(1e-4f, r + Assist);
        }

        // ---------------------------------------------------------------- the measuring, as plain functions (tested)

        /// <summary>A sphere of 'worldRadius' metres at 'depth' metres in front of the camera: its radius in screen heights.</summary>
        public static float ApparentRadius(float worldRadius, float depth, float verticalFovDegrees)
        {
            float screenHeightInMetres = 2f * Mathf.Max(0.01f, depth) * Mathf.Tan(verticalFovDegrees * 0.5f * Mathf.Deg2Rad);
            return Mathf.Max(0f, worldRadius) / screenHeightInMetres;
        }

        /// <summary>Distance of two viewport points in screen heights (x counts by the aspect ratio).</summary>
        public static float ScreenDistance(Vector2 a, Vector2 b, float aspect)
        {
            float dx = (a.x - b.x) * aspect, dy = a.y - b.y;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }
    }
}
