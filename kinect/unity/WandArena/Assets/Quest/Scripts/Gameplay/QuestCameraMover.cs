using System.Collections.Generic;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Glides the CameraRig from one station to the next: QuestLevel.stations[i], the waypoints of paths[i],
    /// stations[i + 1], in paths[i].seconds. The position runs on a Catmull-Rom curve through those poses and the
    /// rotation is blended through the same poses, both on a smootherstep of time, so a move starts and stops
    /// gently. It only moves the rig: camera shake and field-of-view kicks stay with the arena's CameraFeedback
    /// (on the ShakePivot below the rig), so the two never fight.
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

        /// <summary>True while a move runs.</summary>
        public bool IsMoving { get; private set; }

        /// <summary>The station the last move started from and the one it goes to.</summary>
        public int From { get; private set; }
        public int To { get; private set; }

        /// <summary>Seconds until the running move arrives (0 when no move runs).</summary>
        public float SecondsLeft => IsMoving ? Mathf.Max(0f, seconds - (Time.unscaledTime - startedAt)) : 0f;

        private readonly List<Vector3> positions = new List<Vector3>(8);
        private readonly List<Quaternion> rotations = new List<Quaternion>(8);
        private float seconds, startedAt;

        /// <summary>Starts the move along paths[path] (stations[path] to stations[path + 1]). False if the level has no such path.</summary>
        public bool Move(int path)
        {
            if (rig == null || level == null || path < 0 || path >= level.paths.Length || path + 1 >= level.stations.Length) return false;
            positions.Clear();
            rotations.Clear();
            // Start where the rig is (it normally stands at stations[path]) so a move never jumps.
            positions.Add(rig.position);
            rotations.Add(rig.rotation);
            QuestPath p = level.paths[path];
            foreach (Transform waypoint in p.waypoints)
            {
                if (waypoint == null) continue;
                positions.Add(waypoint.position);
                rotations.Add(waypoint.rotation);
            }
            Transform end = level.stations[path + 1];
            positions.Add(end.position);
            rotations.Add(end.rotation);

            From = path;
            To = path + 1;
            seconds = Mathf.Max(0f, p.seconds);
            startedAt = Time.unscaledTime;
            IsMoving = true;
            if (seconds <= 0f) Finish();
            return true;
        }

        /// <summary>Puts the rig on a station at once.</summary>
        public void JumpTo(int station)
        {
            if (rig == null || level == null || station < 0 || station >= level.stations.Length) return;
            Transform s = level.stations[station];
            rig.SetPositionAndRotation(s.position, s.rotation);
            IsMoving = false;
        }

        private void Update()
        {
            if (!IsMoving) return;
            float t = (Time.unscaledTime - startedAt) / seconds;
            if (t >= 1f)
            {
                Finish();
                return;
            }
            float s = QuestEase.Smootherstep(t);
            Evaluate(positions, rotations, s, out Vector3 position, out Quaternion rotation);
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
