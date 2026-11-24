using System;
using System.Collections.Generic;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Glides the CameraRig from one station to the next along a path: where the rig stands (its 'from' station),
    /// the waypoints of the path, stations[path.to], in path.seconds. The position runs on a Catmull-Rom curve through those poses and the
    /// rotation is blended through the same poses, both on a smootherstep of time, so a move starts and stops
    /// gently. It only moves the rig: camera shake and field-of-view kicks stay with the arena's CameraFeedback
    /// (on the ShakePivot below the rig), so the two never fight. It is the only script that moves the rig.
    ///
    /// It reports each waypoint of the running path as the rig passes it (WaypointPassed, the index into the path's
    /// waypoints; the director swaps the room groups on the climb's swapAt waypoint, 8.3), measured along the same
    /// chord-length curve Evaluate follows. JumpTo puts the rig on a station at once (a dip to black, -quest-start-act).
    ///
    /// A long walk (steadyFromSeconds and more: the climb, path 8, 15 s; the walk to the cave, path 11, 10 s) keeps a
    /// steady pace between a gentle start and stop (Progress): on a smootherstep its middle would rush at nearly twice
    /// its mean speed (a run up the stair). Every shorter move (all of Act I's) is on the smootherstep as before.
    ///
    /// The title screen (QuestDirector.Title.cs): HoldTitle keeps the rig at QuestLevel.titlePose with a slow sway of
    /// the view (rotation only: about a degree either way over half a minute, QuestTitleFlow.Sway); TitleDive flies
    /// from wherever the rig is along QuestLevel.titleDive on the same curve as the paths, accelerating
    /// (QuestTitleFlow.DivePace); JumpTo (station 0, behind the black) ends either. Neither reports waypoints.
    ///
    /// The prologue (phase 3; polish, 23 Nov: one 7 m push over 34 s read as a still picture): TitlePush starts it, and
    /// each beat (TitleBeat, the director's Step.Beat) glides the camera to that beat's own shot (TitleShots, relative
    /// to the title pose: closer to the golden castle in beats 1-2, an arc round it, a look up to the sky for the
    /// dragon in beat 3, a low drift past the dark keep in beat 4, back to the title pose in beat 5 so the dive starts
    /// where it always did). Each glide is a cubic from the camera's position and velocity to the shot at rest
    /// (TitleGlide), so a beat that comes early never jerks, and the sway goes on over it. In beat 3 the view also
    /// follows the prologue's dragon part of the way (TitleFollow, from TITLE FX), held within a few degrees of the
    /// shot so the castle stays in the picture. A dive that begins away from the title pose (the operator's Enter
    /// in a beat) leaves out the dive's waypoints the camera has already passed (DiveStart).
    /// </summary>
    [DefaultExecutionOrder(-10)]   // before CameraFeedback and WandRig, which build on the rig's pose of this frame
    public class QuestCameraMover : MonoBehaviour
    {
        [Header("Scene references")]
        public Transform rig;
        public QuestLevel level;

        [Header("Walking bob (off: untick)")]
        public bool walkBob = true;
        [Tooltip("Height of the bob, metres (at most 1 cm keeps it comfortable).")]
        [Range(0f, 0.01f)] public float bobMetres = 0.007f;
        public float stepsPerSecond = 1.8f;

        [Header("Long walks")]
        [Tooltip("A move this long or longer keeps a steady pace between a gentle start and stop; shorter moves run on a smootherstep of time.")]
        public float steadyFromSeconds = 8f;
        [Tooltip("A long walk's start and stop: seconds to reach its pace, and to come to rest.")]
        public float easeSeconds = 2f;

        [Header("The title screen (QuestDirector.Title.cs)")]
        [Tooltip("The title's sway: degrees of yaw and of pitch either way (rotation only).")]
        public float titleSwayYaw = 1.2f;
        public float titleSwayPitch = 0.5f;
        [Tooltip("Seconds of one slow swing of the yaw and of the pitch (different, so the sway never repeats quickly).")]
        public float titleSwayYawSeconds = 23f;
        public float titleSwayPitchSeconds = 31f;
        [Tooltip("A dive without waypoints pushes forward along the view this far (metres).")]
        public float titleNoDiveMetres = 30f;
        [Tooltip("The prologue's camera moves: one shot per beat (TitleShots). Off: the camera holds the title pose (the sway only).")]
        public bool titleBeatMoves = true;
        [Tooltip("In beat 3 the view turns this share of the way toward the prologue's dragon (TitleFollow) ...")]
        [Range(0f, 1f)] public float titleFollowShare = 0.45f;
        [Tooltip("... but never more than these degrees of yaw and of pitch from the beat's shot (the castle stays in the picture).")]
        public float titleFollowYaw = 12f, titleFollowPitch = 4f;

        /// <summary>
        /// A prologue beat's shot, relative to the title pose: where the camera stands (metres to the pose's right, up,
        /// and along its level heading), how far its view turns (degrees of yaw to the right, of pitch downward), and how
        /// long the glide there takes.
        /// </summary>
        [Serializable]
        public struct TitleShot
        {
            public Vector3 offset;
            public float yaw, pitch, seconds;

            public TitleShot(float right, float up, float ahead, float yaw, float pitch, float seconds)
            {
                offset = new Vector3(right, up, ahead);
                this.yaw = yaw;
                this.pitch = pitch;
                this.seconds = seconds;
            }
        }

        /// <summary>
        /// The prologue's shots, beat 1..5 (index 0 = the title pose itself). Each glide is about as long as the beat's
        /// line (k02..k06: 7.2, 5.9, 7.5, 3.9, 4.3 s), so beat 5 comes to rest at the title pose before the dive. TITLE
        /// FX's builder lays the dragon's flight out for the camera of beat 3 (QuestTitleBuilder.Prologue.cs).
        /// </summary>
        public static readonly TitleShot[] TitleShots =
        {
            new TitleShot(0f, 0f, 0f, 0f, 0f, 1f),
            new TitleShot(0f, -4f, 24f, 0f, 3f, 7.4f),       // 1 "a light that never faded": in toward the golden castle
            new TitleShot(14f, -7f, 40f, -9f, 5f, 6.4f),     // 2 the light at its fullest: an arc round to the right, closer
            new TitleShot(17f, -3f, 43f, -9f, -3.5f, 3.2f),  // 3 the dragon: the view lifts to the sky, the moon at its edge (and follows it)
            new TitleShot(3f, -12f, 27f, -1f, 6f, 4.4f),     // 4 ashes: low past the dark keep, drifting back
            new TitleShot(0f, 0f, 0f, 0f, 0f, 4.2f),         // 5 the calm night again: back to the title pose, the dive follows
        };

        /// <summary>The camera's pose for a prologue shot of a title pose at 'pose' (TitleShots[beat]), as a plain function.</summary>
        public static void TitleShotPose(Vector3 posePosition, Quaternion poseRotation, int beat, out Vector3 position, out Quaternion rotation)
        {
            TitleShot shot = TitleShots[Mathf.Clamp(beat, 0, TitleShots.Length - 1)];
            PoseAngles(poseRotation, out float yaw, out float pitch);
            Quaternion heading = Quaternion.Euler(0f, yaw, 0f);
            position = posePosition + heading * shot.offset;
            rotation = Quaternion.Euler(pitch + shot.pitch, yaw + shot.yaw, 0f);
        }

        /// <summary>A view's yaw (degrees right of +z) and pitch (degrees down), as a plain function.</summary>
        public static void PoseAngles(Quaternion rotation, out float yaw, out float pitch)
        {
            Vector3 f = rotation * Vector3.forward;
            yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>True while a move runs.</summary>
        public bool IsMoving { get; private set; }

        /// <summary>True while the rig holds the title pose or dives into the castle (until JumpTo or a move).</summary>
        public bool InTitle => titleMode != TitleMode.Off;

        /// <summary>True while the title's dive flies (it then holds its last pose until JumpTo).</summary>
        public bool TitleDiving => titleMode == TitleMode.Dive;

        private enum TitleMode { Off, Hold, Dive }
        private TitleMode titleMode;
        private Transform titlePose;
        private float titleSince, titleDiveSeconds;
        // The prologue's glide (TitleBeat): from the camera's base pose and velocity when the beat began, to the shot.
        private bool beatsOn;
        private float glideAt, glideSeconds = 1f;
        private Vector3 glideFrom, glideVelocity, glideTo, basePosition;
        private Vector2 glideFromAngles, glideAngleVelocity, glideToAngles, baseAngles;     // (yaw, pitch), degrees
        // The view following the prologue's dragon (TitleFollow): its share now, and the turn it adds (yaw, pitch).
        private Transform follow;
        private float followWeight;
        private Vector2 followTurn, followTurnVelocity, followWant;

        /// <summary>The prologue's beat whose shot the camera glides to or holds (0 before beat 1; -1 outside the prologue).</summary>
        public int TitleBeatShown { get; private set; } = -1;

        /// <summary>The station the last move started from and the one it goes to.</summary>
        public int From { get; private set; }
        public int To { get; private set; }

        /// <summary>Seconds until the running move arrives (0 when no move runs).</summary>
        public float SecondsLeft => IsMoving ? Mathf.Max(0f, seconds - (Time.unscaledTime - startedAt)) : 0f;

        /// <summary>The index of the running (or last) path in QuestLevel.paths; -1 before the first move and after a jump.</summary>
        public int PathIndex { get; private set; } = -1;

        /// <summary>
        /// The rig has passed a waypoint of the running path: its index in that path's waypoints (0 = the first). Raised
        /// once per waypoint and move, in order; a move that ends (or is cut short by another move or a jump) first
        /// reports the waypoints it had not reported yet.
        /// </summary>
        public event Action<int> WaypointPassed;

        private readonly List<Vector3> positions = new List<Vector3>(8);
        private readonly List<Quaternion> rotations = new List<Quaternion>(8);
        private readonly List<int> waypointAt = new List<int>(8);       // positions index of each reported waypoint (null waypoints left out)
        private readonly List<float> distanceAt = new List<float>(8);   // chord length from the start to each position
        private float seconds, startedAt;
        private int passed;                                             // waypoints reported in this move

        /// <summary>Starts the move along paths[path] (to stations[paths[path].to]). False if the level has no such path.</summary>
        public bool Move(int path)
        {
            if (rig == null || level == null || path < 0 || path >= level.paths.Length || level.paths[path] == null) return false;
            QuestPath p = level.paths[path];
            if (p.to < 0 || p.to >= level.stations.Length || level.stations[p.to] == null) return false;
            if (IsMoving) ReportWaypoints(int.MaxValue);     // a move cut short still reports what it passed over
            titleMode = TitleMode.Off;
            positions.Clear();
            rotations.Clear();
            waypointAt.Clear();
            // Start where the rig is (it normally stands at stations[path]) so a move never jumps.
            positions.Add(rig.position);
            rotations.Add(rig.rotation);
            for (int i = 0; i < p.waypoints.Length; i++)
            {
                Transform waypoint = p.waypoints[i];
                if (waypoint == null) { waypointAt.Add(-1); continue; }
                waypointAt.Add(positions.Count);
                positions.Add(waypoint.position);
                rotations.Add(waypoint.rotation);
            }
            Transform end = level.stations[p.to];
            positions.Add(end.position);
            rotations.Add(end.rotation);
            Distances(positions, distanceAt);

            PathIndex = path;
            From = p.from;
            To = p.to;
            passed = 0;
            seconds = Mathf.Max(0f, p.seconds);
            startedAt = Time.unscaledTime;
            IsMoving = true;
            if (seconds <= 0f) Finish();
            return true;
        }

        /// <summary>Starts the move along the path from one station to another (QuestLevel.PathIndex). False if the level has none.</summary>
        public bool MoveBetween(int from, int to)
        {
            return level != null && Move(level.PathIndex(from, to));
        }

        /// <summary>Puts the rig on a station at once (behind black: a dip, or the start's fade). A running move ends without moving on.</summary>
        public void JumpTo(int station)
        {
            if (rig == null || level == null || station < 0 || station >= level.stations.Length || level.stations[station] == null) return;
            if (IsMoving) ReportWaypoints(int.MaxValue);
            titleMode = TitleMode.Off;
            Transform s = level.stations[station];
            rig.SetPositionAndRotation(s.position, s.rotation);
            IsMoving = false;
            PathIndex = -1;
            From = To = station;
        }

        // ---------------------------------------------------------------- the title screen

        /// <summary>Holds the rig at the title's pose, swaying slowly (until TitleDive, JumpTo or a move).</summary>
        public void HoldTitle(Transform pose)
        {
            if (rig == null || pose == null) return;
            if (IsMoving) ReportWaypoints(int.MaxValue);
            IsMoving = false;
            titlePose = pose;
            titleMode = TitleMode.Hold;
            titleSince = Time.unscaledTime;
            beatsOn = false;
            TitleBeatShown = -1;
            follow = null;
            followWeight = 0f;
            followTurn = followTurnVelocity = followWant = Vector2.zero;
            rig.SetPositionAndRotation(pose.position, pose.rotation);
        }

        /// <summary>The prologue begins: the camera starts from the title pose; each beat then glides to its shot (TitleBeat).</summary>
        public void TitlePush()
        {
            if (titleMode != TitleMode.Hold || titlePose == null || beatsOn || !titleBeatMoves) return;
            beatsOn = true;
            TitleBeatShown = 0;
            PoseAngles(titlePose.rotation, out float yaw, out float pitch);
            basePosition = glideFrom = glideTo = titlePose.position;
            baseAngles = glideFromAngles = glideToAngles = new Vector2(yaw, pitch);
            glideVelocity = Vector3.zero;
            glideAngleVelocity = Vector2.zero;
            glideAt = Time.unscaledTime;
            glideSeconds = 1f;
        }

        /// <summary>
        /// A prologue beat began (1..5): the camera glides from where it is, moving as it moves, to the beat's shot
        /// (TitleShots), arriving at rest. Nothing outside the prologue's hold.
        /// </summary>
        public void TitleBeat(int beat)
        {
            if (!beatsOn || titleMode != TitleMode.Hold || titlePose == null || beat < 1 || beat >= TitleShots.Length) return;
            float now = Time.unscaledTime;
            // The glide under way, at this moment: its position and velocity carry on into the new one.
            GlideAt(now, out Vector3 at, out Vector3 velocity, out Vector2 angles, out Vector2 angleVelocity);
            TitleShotPose(titlePose.position, titlePose.rotation, beat, out Vector3 to, out Quaternion toRotation);
            PoseAngles(toRotation, out float yaw, out float pitch);
            glideFrom = at;
            glideVelocity = velocity;
            glideTo = to;
            glideFromAngles = angles;
            glideAngleVelocity = angleVelocity;
            glideToAngles = new Vector2(angles.x + Mathf.DeltaAngle(angles.x, yaw), pitch);
            glideAt = now;
            glideSeconds = Mathf.Max(0.5f, TitleShots[beat].seconds);
            TitleBeatShown = beat;
        }

        /// <summary>
        /// The prologue's dragon flies (TITLE FX, beat 3): the view turns part of the way toward 'target' while it is
        /// active (titleFollowShare, at most titleFollowYaw / titleFollowPitch), and back to the shot once it is gone or null.
        /// </summary>
        public void TitleFollow(Transform target)
        {
            follow = target;
        }

        // The glide's pose and velocity at 'now' (the shot itself once it has arrived).
        private void GlideAt(float now, out Vector3 position, out Vector3 velocity, out Vector2 angles, out Vector2 angleVelocity)
        {
            float t = now - glideAt;
            TitleGlide(glideFrom, glideVelocity, glideTo, glideSeconds, t, out position, out velocity);
            TitleGlide(glideFromAngles, glideAngleVelocity, glideToAngles, glideSeconds, t, out angles, out angleVelocity);
        }

        /// <summary>
        /// A glide as a plain function: a cubic from 'from' moving at 'velocity' to 'to' at rest in 'seconds' (Hermite),
        /// its point and velocity 't' seconds in; after it, 'to' at rest.
        /// </summary>
        public static void TitleGlide(Vector3 from, Vector3 velocity, Vector3 to, float seconds, float t, out Vector3 position, out Vector3 speed)
        {
            float T = Mathf.Max(0.05f, seconds);
            float u = Mathf.Clamp01(t / T);
            if (u >= 1f) { position = to; speed = Vector3.zero; return; }
            float u2 = u * u, u3 = u2 * u;
            float h00 = 2f * u3 - 3f * u2 + 1f, h10 = u3 - 2f * u2 + u, h01 = -2f * u3 + 3f * u2;
            float d00 = 6f * u2 - 6f * u, d10 = 3f * u2 - 4f * u + 1f, d01 = -6f * u2 + 6f * u;
            position = h00 * from + h10 * T * velocity + h01 * to;
            speed = (d00 * from + d10 * T * velocity + d01 * to) / T;
        }

        private static void TitleGlide(Vector2 from, Vector2 velocity, Vector2 to, float seconds, float t, out Vector2 position, out Vector2 speed)
        {
            TitleGlide((Vector3)from, (Vector3)velocity, (Vector3)to, seconds, t, out Vector3 p, out Vector3 v);
            position = p;
            speed = v;
        }

        /// <summary>How far the old prologue push had come after 't' seconds, as a plain function (a smootherstep: it starts and ends at rest; kept for its test).</summary>
        public static float PushMetres(float t, float metres, float seconds)
        {
            if (t <= 0f || metres <= 0f) return 0f;
            return metres * QuestEase.Smootherstep(Mathf.Clamp01(t / Mathf.Max(0.1f, seconds)));
        }

        /// <summary>
        /// The first of a dive's waypoints to fly to from 'from' looking along 'forward', as a plain function: a waypoint
        /// the camera has already passed (it lies beyond it along the path toward the next) or that lies behind its view
        /// is left out, so a dive from closer in (the operator's Enter during a prologue shot) never flies back first.
        /// The last waypoint is always kept. From the title pose itself none is left out.
        /// </summary>
        public static int DiveStart(Vector3 from, Vector3 forward, IList<Vector3> waypoints)
        {
            int k = 0;
            while (k + 1 < waypoints.Count && (Vector3.Dot(from - waypoints[k], waypoints[k + 1] - waypoints[k]) > 0f ||
                                               Vector3.Dot(waypoints[k] - from, forward) < 0f)) k++;
            return k;
        }

        /// <summary>
        /// The dive into the castle: from the rig's pose through the waypoints (nulls skipped) in 'seconds', accelerating;
        /// without waypoints a push forward along the view. The rig then rests at the last pose until JumpTo.
        /// </summary>
        public void TitleDive(Transform[] waypoints, float seconds)
        {
            if (rig == null) return;
            IsMoving = false;
            positions.Clear();
            rotations.Clear();
            waypointAt.Clear();
            passed = 0;
            positions.Add(rig.position);
            rotations.Add(rig.rotation);
            if (waypoints != null)
            {
                var given = new List<Transform>(waypoints.Length);
                var points = new List<Vector3>(waypoints.Length);
                foreach (Transform waypoint in waypoints)
                {
                    if (waypoint == null) continue;
                    given.Add(waypoint);
                    points.Add(waypoint.position);
                }
                // From a prologue shot closer in, the waypoints already passed are left out (from the title pose: none).
                for (int i = DiveStart(rig.position, rig.forward, points); i < given.Count; i++)
                {
                    positions.Add(given[i].position);
                    rotations.Add(given[i].rotation);
                }
            }
            beatsOn = false;
            TitleBeatShown = -1;
            follow = null;
            if (positions.Count == 1)
            {
                positions.Add(rig.position + rig.forward * titleNoDiveMetres);
                rotations.Add(rig.rotation);
            }
            Distances(positions, distanceAt);
            titleMode = TitleMode.Dive;
            titleSince = Time.unscaledTime;
            titleDiveSeconds = Mathf.Max(0.1f, seconds);
        }

        private void UpdateTitle()
        {
            float t = Time.unscaledTime - titleSince;
            if (titleMode == TitleMode.Hold)
            {
                if (titlePose == null) return;
                if (!beatsOn)
                {
                    rig.SetPositionAndRotation(titlePose.position, QuestTitleFlow.Sway(titlePose.rotation, t, titleSwayYaw, titleSwayPitch, titleSwayYawSeconds, titleSwayPitchSeconds));
                    return;
                }
                float now = Time.unscaledTime;
                GlideAt(now, out basePosition, out _, out baseAngles, out _);
                FollowTurn(Time.unscaledDeltaTime);
                Quaternion view = Quaternion.Euler(baseAngles.y + followTurn.y, baseAngles.x + followTurn.x, 0f);
                rig.SetPositionAndRotation(basePosition, QuestTitleFlow.Sway(view, t, titleSwayYaw, titleSwayPitch, titleSwayYawSeconds, titleSwayPitchSeconds));
                return;
            }
            Evaluate(positions, rotations, QuestTitleFlow.DivePace(t / titleDiveSeconds), out Vector3 position, out Quaternion rotation);
            rig.SetPositionAndRotation(position, rotation);
        }

        // The view's turn toward the prologue's dragon: a share of the way, held within the limits, eased in and out
        // (it comes in over about 0.8 s, goes over 1.5 s; the turn itself lags 0.45 s behind, so it never jerks).
        private void FollowTurn(float dt)
        {
            bool on = follow != null && follow.gameObject.activeInHierarchy;
            followWeight = Mathf.MoveTowards(followWeight, on ? 1f : 0f, dt / (on ? 0.8f : 1.5f));
            if (on)
            {
                Vector3 to = follow.position - basePosition;
                if (to.sqrMagnitude > 1f)
                {
                    PoseAngles(Quaternion.LookRotation(to), out float yaw, out float pitch);
                    followWant = new Vector2(Mathf.Clamp(Mathf.DeltaAngle(baseAngles.x, yaw) * titleFollowShare, -titleFollowYaw, titleFollowYaw),
                                             Mathf.Clamp(Mathf.DeltaAngle(baseAngles.y, pitch) * titleFollowShare, -titleFollowPitch, titleFollowPitch));
                }
            }
            // once it is gone the turn it had fades with the share (not at once)
            float k = QuestEase.Smoothstep(followWeight);
            followTurn = Vector2.SmoothDamp(followTurn, followWant * k, ref followTurnVelocity, 0.45f, Mathf.Infinity, Mathf.Max(dt, 1e-4f));
        }

        private void Update()
        {
            if (titleMode != TitleMode.Off && rig != null)
            {
                UpdateTitle();
                return;
            }
            if (!IsMoving) return;
            float elapsed = Time.unscaledTime - startedAt;
            float t = elapsed / seconds;
            if (t >= 1f)
            {
                Finish();
                return;
            }
            float s = Progress(elapsed, seconds, steadyFromSeconds, easeSeconds);
            Evaluate(positions, rotations, s, out Vector3 position, out Quaternion rotation);
            ReportWaypoints(s * (distanceAt.Count > 0 ? distanceAt[distanceAt.Count - 1] : 0f));
            if (walkBob)
            {
                // Steps fade in and out with the move, so standing still never bobs.
                float envelope = Mathf.Sin(t * Mathf.PI);
                position.y += bobMetres * envelope * Mathf.Sin((Time.unscaledTime - startedAt) * stepsPerSecond * Mathf.PI * 2f);
            }
            rig.SetPositionAndRotation(position, rotation);
        }

        private void Finish()
        {
            rig.SetPositionAndRotation(positions[positions.Count - 1], rotations[rotations.Count - 1]);
            IsMoving = false;
            ReportWaypoints(float.PositiveInfinity);
        }

        /// <summary>Reports, in order, every waypoint of the move not reported yet whose distance along the curve is at most 'along'.</summary>
        private void ReportWaypoints(float along)
        {
            while (passed < waypointAt.Count)
            {
                int at = waypointAt[passed];
                if (at >= 0 && at < distanceAt.Count && distanceAt[at] > along) return;
                int index = passed++;
                if (at >= 0) WaypointPassed?.Invoke(index);
            }
        }

        /// <summary>
        /// How far along its curve (0..1) a move of 'seconds' is after 'elapsed' seconds, as a plain function. Shorter
        /// than 'steadyFrom': a smootherstep of time. Longer: the pace rises smoothly for 'ease' seconds (the speed on a
        /// smoothstep, so the acceleration starts and ends at 0), holds, and falls the same way; the peak speed is
        /// seconds / (seconds - ease) times the mean (1.15 for the climb's 15 s), where a smootherstep's is 1.875.
        /// </summary>
        public static float Progress(float elapsed, float seconds, float steadyFrom, float ease)
        {
            if (seconds <= 0f) return 1f;
            float e = Mathf.Clamp(elapsed, 0f, seconds);
            if (seconds < steadyFrom || ease <= 0f) return QuestEase.Smootherstep(e / seconds);
            float a = Mathf.Min(ease, seconds * 0.5f);
            float pace = 1f / (seconds - a);        // each ramp covers its time at half the pace
            if (e < a) return pace * a * RampDistance(e / a);
            if (e > seconds - a) return 1f - pace * a * RampDistance((seconds - e) / a);
            return pace * (a * 0.5f + (e - a));
        }

        // The distance covered on a ramp whose speed is a smoothstep (3x^2 - 2x^3), at x of it: its integral.
        private static float RampDistance(float x) => x * x * x - 0.5f * x * x * x * x;

        /// <summary>The chord length from the first point to each point (the parameter Evaluate uses), as a plain function.</summary>
        public static void Distances(IList<Vector3> points, List<float> result)
        {
            result.Clear();
            float total = 0f;
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) total += Mathf.Max(1e-4f, Vector3.Distance(points[i - 1], points[i]));
                result.Add(total);
            }
        }

        // ---------------------------------------------------------------- the curve, as a plain function (tested)

        /// <summary>
        /// The pose at s (0..1) along a Catmull-Rom curve through the points, parameterized by the length of the
        /// segments (so the speed does not jump at a waypoint). Rotations are blended with the same weights
        /// (component-wise Catmull-Rom on sign-aligned quaternions, normalized), which turns smoothly through them.
        /// </summary>
        public static void Evaluate(IList<Vector3> points, IList<Quaternion> turns, float s, out Vector3 position, out Quaternion rotation)
        {
            int n = points.Count;
            if (n == 0) { position = Vector3.zero; rotation = Quaternion.identity; return; }
            if (n == 1) { position = points[0]; rotation = turns[0]; return; }

            float total = 0f;
            for (int i = 0; i + 1 < n; i++) total += Mathf.Max(1e-4f, Vector3.Distance(points[i], points[i + 1]));
            float goal = Mathf.Clamp01(s) * total;
            int segment = 0;
            float u = 0f;
            for (int i = 0; i + 1 < n; i++)
            {
                float length = Mathf.Max(1e-4f, Vector3.Distance(points[i], points[i + 1]));
                if (goal <= length || i + 2 == n)
                {
                    segment = i;
                    u = Mathf.Clamp01(goal / length);
                    break;
                }
                goal -= length;
            }

            // The neighbours of the segment; past the ends the curve is continued straight.
            Vector3 p1 = points[segment], p2 = points[segment + 1];
            Vector3 p0 = segment > 0 ? points[segment - 1] : 2f * p1 - p2;
            Vector3 p3 = segment + 2 < n ? points[segment + 2] : 2f * p2 - p1;
            position = CatmullRom(p0, p1, p2, p3, u);

            Quaternion q1 = turns[segment], q2 = Align(turns[segment + 1], q1);
            Quaternion q0 = segment > 0 ? Align(turns[segment - 1], q1) : q1;
            Quaternion q3 = segment + 2 < n ? Align(turns[segment + 2], q2) : q2;
            Vector4 v = CatmullRom(ToVector(q0), ToVector(q1), ToVector(q2), ToVector(q3), u);
            rotation = v.sqrMagnitude > 1e-8f ? Normalized(v) : Quaternion.Slerp(q1, q2, u);
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
        {
            float u2 = u * u, u3 = u2 * u;
            return 0.5f * (2f * p1 + (p2 - p0) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (3f * p1 - p0 - 3f * p2 + p3) * u3);
        }

        private static Vector4 CatmullRom(Vector4 p0, Vector4 p1, Vector4 p2, Vector4 p3, float u)
        {
            float u2 = u * u, u3 = u2 * u;
            return 0.5f * (2f * p1 + (p2 - p0) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (3f * p1 - p0 - 3f * p2 + p3) * u3);
        }

        // q and -q are the same rotation; blending needs the one on the same side as the reference.
        private static Quaternion Align(Quaternion q, Quaternion reference)
        {
            return Quaternion.Dot(q, reference) < 0f ? new Quaternion(-q.x, -q.y, -q.z, -q.w) : q;
        }

        private static Vector4 ToVector(Quaternion q) => new Vector4(q.x, q.y, q.z, q.w);

        private static Quaternion Normalized(Vector4 v)
        {
            v.Normalize();
            return new Quaternion(v.x, v.y, v.z, v.w);
        }
    }
}
