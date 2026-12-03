using System.Collections.Generic;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The big dragon's flight and timing as plain functions (QUEST-SPEC-ACTS-2-3.md 5.0-5.4, 8.2): QuestDragon flies
    /// the boss with them, and the self test (QuestGameplaySelfTest.Dragon.cs) checks them, the 7 m rule included
    /// (no point of the mesh nearer to the camera than the row's nearestMetres, the Dive pose's forward reach
    /// counted). Every position is world space; a curve's tangent is d(position)/du. Every time is seconds.
    /// </summary>
    public static class QuestDragonFlight
    {
        /// <summary>
        /// How far the boss reaches ahead of its root in the Dive pose (2.4, 8.3: its root 12.8 m from the yard's
        /// station at the pull-up, its snout about 8 m). The mesh check of the self test measures the real model.
        /// </summary>
        public const float DiveReach = 5f;

        /// <summary>
        /// The bank (the dive's wind-up) is a wing-over: it rises this far while it turns its head to the player, nose up
        /// first, then tips over into the dive, so the dive starts from above its circle and reads as a plunge.
        /// </summary>
        public const float BankRise = 2.5f;

        /// <summary>
        /// The share of the bank (its last part) in which it tips over and starts to fall into the dive (polish, 23 Nov: "the
        /// dives are a bit repetitive"; it stalled at the top and the dive then started from rest, a slow slide).
        /// </summary>
        public const float BankTip = 0.3f;

        /// <summary>Where the bank has brought it after t of its T seconds, from 'from' flying at 'velocity' (it keeps 60 % of its speed).</summary>
        public static Vector3 BankPoint(Vector3 from, Vector3 velocity, float t, float T) => BankPoint(from, velocity, t, T, BankRise, Vector3.zero);

        /// <summary>
        /// The bank with its own rise (a zoom climb, or a sinking turn when negative) and its tip: in the last BankTip of it
        /// the dragon falls along tipVelocity (the dive's first velocity), reaching that speed as the bank ends, so the dive
        /// leaves it already plunging instead of from rest.
        /// </summary>
        public static Vector3 BankPoint(Vector3 from, Vector3 velocity, float t, float T, float rise, Vector3 tipVelocity)
        {
            T = Mathf.Max(0.1f, T);
            t = Mathf.Clamp(t, 0f, T);
            float q = Mathf.Clamp01((t - (1f - BankTip) * T) / (BankTip * T));
            return from + velocity * (t - 0.2f * t * t / T) + Vector3.up * (rise * Ease(t / T)) + tipVelocity * (q * q * BankTip * T * 0.5f);
        }

        /// <summary>The bank's pitch at u (0..1): nose up as it rises, then tipping over 30 degrees nose down.</summary>
        public static float BankPitch(float u) => BankPitch(u, 30f);

        /// <summary>The bank's pitch at u (0..1): nose up as it rises, then tipping over to 'endPitch' (the dive's first pitch) in its last 35 %.</summary>
        public static float BankPitch(float u, float endPitch)
        {
            u = Mathf.Clamp01(u);
            return -12f * Mathf.Clamp01(u * 4f) * (1f - Ease((u - 0.5f) / 0.3f)) + endPitch * Ease((u - 0.65f) / 0.35f);
        }

        /// <summary>
        /// The bank's roll at u (0..1) for a turn to 'turnSign' (+1 right): into the turn while it comes round, then easing to
        /// 'endRoll' degrees still into the turn, which it carries into the dive (DiveRoll).
        /// </summary>
        public static float BankRoll(float u, float turnSign, float endRoll)
        {
            u = Mathf.Clamp01(u);
            float tail = Ease((u - 0.55f) / 0.45f);
            return -Mathf.Sign(turnSign) * (38f * Ease(u / 0.45f) * (1f - tail) + endRoll * tail);
        }

        /// <summary>The roll the dive carries from its bank (degrees at its start), rolling level over its first 30 % (t 0..1 of its seconds).</summary>
        public static float DiveRoll(float t, float startRoll) => startRoll * (1f - Ease(t / 0.3f));

        /// <summary>
        /// The nose-down lean (degrees) of the hovering clip in forward flight: Hover is an upright hover by design, so at
        /// speed the body leans into its flight (none at 1.5 m/s, 22 degrees from 6.5 m/s). Not for the Fly clip.
        /// </summary>
        public static float FlightLean(float speed) => 22f * Mathf.Clamp01((speed - 1.5f) / 5f);

        /// <summary>The flight clip's speed for a climb or a sink (vertical speed, m/s): harder beats climbing, slower sinking.</summary>
        public static float FlapSpeed(float verticalSpeed) => Mathf.Clamp(1f + 0.07f * verticalSpeed, 0.75f, 1.5f);

        /// <summary>The farthest any point of the boss lies from its root in any clip (half of its 14 m wingspan, a margin added).</summary>
        public const float WingReach = 7.6f;

        // ---------------------------------------------------------------- curves

        /// <summary>A cubic Bezier curve at u (0..1).</summary>
        public static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u)
        {
            u = Mathf.Clamp01(u);
            float v = 1f - u;
            return v * v * v * a + 3f * v * v * u * b + 3f * v * u * u * c + u * u * u * d;
        }

        /// <summary>The Bezier curve's tangent d(position)/du at u.</summary>
        public static Vector3 BezierTangent(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u)
        {
            u = Mathf.Clamp01(u);
            float v = 1f - u;
            return 3f * v * v * (b - a) + 6f * v * u * (c - b) + 3f * u * u * (d - c);
        }

        /// <summary>A cubic Hermite curve at u (0..1): from p0 leaving with m0, to p1 arriving with m1 (m = velocity times the curve's seconds).</summary>
        public static Vector3 Hermite(Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1, float u)
        {
            u = Mathf.Clamp01(u);
            float u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * p0 + (u3 - 2f * u2 + u) * m0 + (-2f * u3 + 3f * u2) * p1 + (u3 - u2) * m1;
        }

        /// <summary>The Hermite curve's tangent d(position)/du at u.</summary>
        public static Vector3 HermiteTangent(Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1, float u)
        {
            u = Mathf.Clamp01(u);
            float u2 = u * u;
            return (6f * u2 - 6f * u) * p0 + (3f * u2 - 4f * u + 1f) * m0 + (-6f * u2 + 6f * u) * p1 + (3f * u2 - 2f * u) * m1;
        }

        /// <summary>Smoothstep: starts and ends at rest.</summary>
        public static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Starts fast and comes to rest (a slide, a braking glide).</summary>
        public static float EaseOut(float t)
        {
            t = Mathf.Clamp01(t);
            return 1f - (1f - t) * (1f - t);
        }

        // ---------------------------------------------------------------- facing

        /// <summary>
        /// The wrapper's rotation for flying along 'direction': yaw and pitch from it (the pitch kept within
        /// maxPitch), and a roll about its forward axis (negative = the right wing down, banking into a right turn).
        /// A direction with no length keeps the given fallback yaw.
        /// </summary>
        public static Quaternion Facing(Vector3 direction, float rollDegrees, float maxPitch, float fallbackYaw = 180f)
        {
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            float yaw = flat.sqrMagnitude > 1e-8f ? Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg : fallbackYaw;
            float pitch = direction.sqrMagnitude > 1e-8f ? Mathf.Atan2(-direction.y, flat.magnitude) * Mathf.Rad2Deg : 0f;
            pitch = Mathf.Clamp(pitch, -maxPitch, maxPitch);
            return Quaternion.Euler(pitch, yaw, rollDegrees);
        }

        /// <summary>The yaw (degrees) that faces from 'from' toward 'to' over the ground.</summary>
        public static float YawToward(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return d.sqrMagnitude > 1e-8f ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : 180f;
        }

        /// <summary>The bank for a turn: degrees of roll from the yaw rate (degrees a second; positive = turning right), within maxBank.</summary>
        public static float Bank(float yawRate, float degreesPerYawRate, float maxBank)
        {
            return -Mathf.Clamp(yawRate * degreesPerYawRate, -maxBank, maxBank);
        }

        // ---------------------------------------------------------------- the circling (DragonOrbit1 .. N)

        /// <summary>The circle the boss flies over the yard: the orbit anchors' centre, their mean radius over the ground and their mean height.</summary>
        public struct Circle
        {
            public Vector3 centre;
            public float radius;
            /// <summary>+1: the angle grows (left side -> back -> right side -> front, a right-hand turn seen from above); -1 the other way.</summary>
            public float dir;
        }

        /// <summary>The circle of the orbit points; with fewer than three points, the spec's circle (radius 9 m round (0, 19, 98)).</summary>
        public static Circle CircleOf(IList<Vector3> points, float dir)
        {
            var c = new Circle { centre = new Vector3(0f, 19f, 98f), radius = 9f, dir = dir >= 0f ? 1f : -1f };
            if (points == null || points.Count < 3) return c;
            Vector3 sum = Vector3.zero;
            foreach (Vector3 p in points) sum += p;
            c.centre = sum / points.Count;
            float r = 0f;
            foreach (Vector3 p in points) r += new Vector2(p.x - c.centre.x, p.z - c.centre.z).magnitude;
            c.radius = Mathf.Max(3f, r / points.Count);
            return c;
        }

        /// <summary>The point at 'angle' (radians from the circle's +z side toward +x).</summary>
        public static Vector3 CirclePoint(Circle c, float angle)
        {
            return c.centre + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * c.radius;
        }

        /// <summary>The direction of flight at 'angle' (unit, level).</summary>
        public static Vector3 CircleTangent(Circle c, float angle)
        {
            return new Vector3(Mathf.Cos(angle), 0f, -Mathf.Sin(angle)) * c.dir;
        }

        /// <summary>The angle of a point round the circle's centre.</summary>
        public static float AngleOf(Circle c, Vector3 p)
        {
            return Mathf.Atan2(p.x - c.centre.x, p.z - c.centre.z);
        }

        /// <summary>The angle where the boss joins the circle after its take-off: the side away from the gatehouse, a quarter before the back.</summary>
        public static float EntryAngle(Circle c) => -c.dir * Mathf.PI * 0.5f;

        // ---------------------------------------------------------------- the take-off (5.2's reaction)

        /// <summary>The velocity it lifts off with: straight up and a little away from the camera, so no wing swings toward it.</summary>
        public static Vector3 ClimbStartVelocity(Vector3 land, Vector3 eye) => ClimbStartVelocity(land, eye, 0f);

        /// <summary>
        /// The velocity it lifts off with, up, away from the camera and to one side ('side' +1: the camera's right, -1 its
        /// left; the take-offs and leaps take turns, so no two launches are the same).
        /// </summary>
        public static Vector3 ClimbStartVelocity(Vector3 land, Vector3 eye, float side)
        {
            Vector3 away = land - eye;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward;
            if (side == 0f) return Vector3.up * 3.5f + away * 1.2f;
            return Vector3.up * 3.2f + away * 1.6f + Vector3.Cross(Vector3.up, away) * (2.2f * Mathf.Sign(side));
        }

        /// <summary>
        /// Its rotation on the climb (u 0..1): it lifts off facing the way it stood, the body nearly level (the hovering clip
        /// leans 5 degrees back, the flying one 5 forward), and turns into the way it travels from u 0.05 to 0.45.
        /// </summary>
        public static Quaternion ClimbRotation(Vector3 tangent, float u, float startYaw) => ClimbRotation(tangent, u, startYaw, false);

        public static Quaternion ClimbRotation(Vector3 tangent, float u, float startYaw, bool flyClip) => ClimbRotation(tangent, u, u, startYaw, flyClip);

        /// <summary>The climb's rotation with the yaw's turn on its own clock ('yawU'; the pitch follows 'u').</summary>
        private static Quaternion ClimbRotation(Vector3 tangent, float u, float yawU, float startYaw, bool flyClip)
        {
            Quaternion flying = Facing(tangent, 0f, 30f, startYaw);
            float yaw = Mathf.LerpAngle(startYaw, flying.eulerAngles.y, Ease((yawU - 0.05f) / 0.4f));
            float pitch = Mathf.LerpAngle(flyClip ? 5f : -5f, flying.eulerAngles.x, Ease(u / 0.6f));
            return Quaternion.Euler(pitch, yaw, 0f);
        }

        /// <summary>How far (degrees) a glide down to its landing may head off its landing's yaw along its travel (the 7 m rule: its wings stay mostly across the view).</summary>
        public const float LandingHeadingClamp = 30f;

        /// <summary>
        /// Its rotation coming back down to its landing (phase 3: after a flare or a rake in the rage, the dive's
        /// crash-landing; u 0..1 of the glide): heading along its travel at first (at most LandingHeadingClamp off its
        /// landing's yaw, so its wings stay mostly across the view: the 7 m rule), turning to face the player over the
        /// glide's last 60 %, nose a little up or down with the glide, level at the end.
        /// </summary>
        public static Quaternion LandingRotation(Vector3 tangent, float landYaw, float u)
        {
            Vector3 flat = new Vector3(tangent.x, 0f, tangent.z);
            float pitch = tangent.sqrMagnitude > 1e-8f ? Mathf.Atan2(-tangent.y, Mathf.Max(0.5f, flat.magnitude)) * Mathf.Rad2Deg : 0f;
            pitch = Mathf.Clamp(pitch, -20f, 25f) * (1f - Ease((u - 0.5f) / 0.5f));
            float yaw = landYaw;
            if (flat.sqrMagnitude > 0.25f)
            {
                float heading = landYaw + Mathf.Clamp(Mathf.DeltaAngle(landYaw, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg), -LandingHeadingClamp, LandingHeadingClamp);
                yaw = Mathf.LerpAngle(heading, landYaw, Ease((u - 0.4f) / 0.6f));
            }
            return Quaternion.Euler(pitch, yaw, 0f);
        }

        /// <summary>
        /// The blinded fall's tumble on top of its landing rotation (the dive's crash-landing, u 0..1 of the glide, t its
        /// seconds): a roll wobble about its forward axis (its wings stay across the view) and the nose down, both dying out
        /// as it comes in to land.
        /// </summary>
        public static Quaternion Tumble(float u, float t)
        {
            float k = 1f - Mathf.Clamp01(u);
            return Quaternion.Euler(20f * k, 0f, 40f * Mathf.Sin(2f * Mathf.PI * 1.6f * t) * k);
        }

        /// <summary>The blinded veer's roll wobble (degrees; t its seconds, u 0..1 of the way to the impact): out of control, dying out into the crash.</summary>
        public static float VeerWobble(float t, float u) => 25f * Mathf.Sin(2f * Mathf.PI * 2.5f * t) * (1f - Mathf.Clamp01(u));

        // ---------------------------------------------------------------- the arrival (5.0)

        /// <summary>
        /// The drop out of the dark: from DragonSky down onto DragonLand, along a curve that ends falling straight down
        /// (s 0..1, eased by the caller: it comes in fast and brakes to touch down at Land's touchdownAt).
        /// </summary>
        public static Vector3 ArrivalPoint(Vector3 sky, Vector3 land, float s)
        {
            Vector3 above = land + Vector3.up * 7f;
            return Bezier(sky, Vector3.Lerp(sky, above, 0.55f) + Vector3.up * 2f, above, land, s);
        }

        /// <summary>The arrival's tangent at s.</summary>
        public static Vector3 ArrivalTangent(Vector3 sky, Vector3 land, float s)
        {
            Vector3 above = land + Vector3.up * 7f;
            return BezierTangent(sky, Vector3.Lerp(sky, above, 0.55f) + Vector3.up * 2f, above, land, s);
        }

        /// <summary>
        /// The arrival's pass point, when the level gives one (idea 2, 23 Nov: the boss smashes a hole through the yard's
        /// right-hand wall on its way in): a child of the DragonSky anchor of this name, its forward the heading there.
        /// </summary>
        public const string ArrivalPassName = "Pass";

        /// <summary>
        /// Through a pass point the boss flies on Dive (its wings folded: 7 m across instead of 14) and spreads them on Hover
        /// once its root is this many metres past the pass along its heading, so the opening wings clear the hole's sides.
        /// </summary>
        public const float ArrivalUnfoldPast = 2.5f;

        /// <summary>How much of each half's chord the curve's handles take either side of the pass (the same both sides: the speed runs on through it).</summary>
        private const float PassHandle = 0.35f;

        /// <summary>The flare over the landing the pass's curve comes down from (metres above DragonLand): it ends falling straight down.</summary>
        private const float PassFlare = 3f;

        /// <summary>
        /// The arrival through a pass point: from DragonSky in to 'pass' (reached heading 'heading'), on through it and up
        /// into a flare, down onto DragonLand, falling straight down at the end (s 0..1, eased by the caller as the plain
        /// arrival). Two cubic curves meet at the pass, each half's share of s its share of the way, so the speed is the
        /// same either side of it.
        /// </summary>
        public static Vector3 ArrivalPoint(Vector3 sky, Vector3 pass, Vector3 heading, Vector3 land, float s)
        {
            PassCurves(sky, pass, heading, land, out Vector3 b, out Vector3 c, out Vector3 e, out Vector3 f, out float split);
            s = Mathf.Clamp01(s);
            return s <= split ? Bezier(sky, b, c, pass, s / split) : Bezier(pass, e, f, land, (s - split) / (1f - split));
        }

        /// <summary>The pass arrival's tangent at s (per unit of s).</summary>
        public static Vector3 ArrivalTangent(Vector3 sky, Vector3 pass, Vector3 heading, Vector3 land, float s)
        {
            PassCurves(sky, pass, heading, land, out Vector3 b, out Vector3 c, out Vector3 e, out Vector3 f, out float split);
            s = Mathf.Clamp01(s);
            return s <= split ? BezierTangent(sky, b, c, pass, s / split) / split : BezierTangent(pass, e, f, land, (s - split) / (1f - split)) / (1f - split);
        }

        /// <summary>The share of s at which the pass arrival reaches its pass point.</summary>
        public static float ArrivalPassShare(Vector3 sky, Vector3 pass, Vector3 land)
        {
            float a = Vector3.Distance(sky, pass), d = Vector3.Distance(pass, land);
            return a + d > 1e-4f ? Mathf.Clamp(a / (a + d), 0.05f, 0.95f) : 0.5f;
        }

        private static void PassCurves(Vector3 sky, Vector3 pass, Vector3 heading, Vector3 land, out Vector3 b, out Vector3 c, out Vector3 e, out Vector3 f, out float split)
        {
            Vector3 dir = heading.sqrMagnitude > 1e-6f ? heading.normalized : (land - sky).normalized;
            float a = Vector3.Distance(sky, pass), d = Vector3.Distance(pass, land);
            split = ArrivalPassShare(sky, pass, land);
            b = Vector3.Lerp(sky, pass, 0.4f);
            c = pass - dir * (a * PassHandle);
            e = pass + dir * (d * PassHandle);
            f = land + Vector3.up * PassFlare;
        }

        // ---------------------------------------------------------------- the dive (5.3)

        /// <summary>The dive's steepest nose-down pitch (degrees): it glides at the camera head first instead of plunging belly-on (was 60).</summary>
        public const float DiveMaxPitch = 40f;

        /// <summary>
        /// One way to dive (polish, 23 Nov: "the dives are a bit repetitive, there could be some variation"). The dives take
        /// turns through DiveVariants by a counter (never at random: an autopilot run plays the same dives every time), so
        /// each starts from another side and height, banks the other way or harder, and plunges along another curve; all end
        /// at the one pull-up, coming in level and head-on at the camera (the 7 m rule, the Ignite target in the middle).
        /// </summary>
        public struct DiveVariant
        {
            public string name;
            /// <summary>It starts on its circle, 'angle' radians from the circle's back along its direction; else off it, at 'offset'.</summary>
            public bool onCircle;
            public float angle;
            /// <summary>Off the circle: metres from the pull-up to the camera's left, away from the camera and up.</summary>
            public float left, away, up;
            /// <summary>Off the circle: the way it arrives flying, to the camera's left (arriveLeft) and away from it (arriveAway; negative: toward it).</summary>
            public float arriveLeft, arriveAway;
            /// <summary>The bank's rise (metres; a zoom climb when large, a sinking turn when negative).</summary>
            public float rise;
            /// <summary>
            /// The curve: its first leg heads 'aim' of the way from the line-up point toward the camera, 'swing' of the way
            /// out, dropping 'tip' of its height; it lines up 'lineUp' metres beyond the pull-up, 'lineUpRise' higher (a
            /// level end: lineUpRise / lineUp under 0.2).
            /// </summary>
            public float aim, swing, tip, lineUp, lineUpRise;
            /// <summary>Degrees of roll (into its turn) it carries from the bank into the dive.</summary>
            public float roll;
            /// <summary>Its pull-up lies this far to the camera's right of DragonPullUp (left when negative), as far from the camera.</summary>
            public float pullRight;
            /// <summary>It dives on the Glide clip (wings spread: a low sweeping pass) once the model has it, else on Dive (wings folded: a stoop).</summary>
            public bool glide;
        }

        /// <summary>
        /// The dives in their turn, each from another part of the picture: A from the circle's back on the right (the classic,
        /// a right-hand bank, head-on in the middle); B high on the yard's far left, a left-hand wing-over and a steep drop,
        /// pulling up left of the middle; D over the middle of the yard, crossing to the right, a right-hand wing-over and a
        /// plunge nearly straight down at the player, pulling up right of the middle; C low on the near right, flying away
        /// from the camera, then wheeling back left and sweeping low and nearly level across the yard to pull up left of the
        /// middle, its wings spread (D and C are the rage's two dives, back to back: one stoops and falls, the other sweeps
        /// across). The run's order is the fight plan's (QuestFightPlan's variants, the table's diveOrder: Order): the
        /// classic plan's dives are A (the first dive), B (after the flare), D and C (the rage), DiveVariants' own order;
        /// the demo's A in the dive phase (B on a retry) and C as the rage's leap. B, D and C start off the circle: they are reached by a
        /// climb back or a leap; from the circle A takes its turn instead. Every bank stays under the rage's prompt banner
        /// (the self test checks it), so the head is never behind the HUD while it asks for the aim.
        /// </summary>
        public static readonly DiveVariant[] DiveVariants =
        {
            new DiveVariant { name = "A", onCircle = true, angle = 0f, rise = 2.5f, aim = 0.5f, swing = 0.45f, tip = 0.75f, lineUp = 5f, lineUpRise = 0.8f, roll = 20f },
            new DiveVariant { name = "B", onCircle = false, left = 9.5f, away = 2.5f, up = 6f, arriveLeft = 1f, arriveAway = -0.4f, rise = 1.2f,
                              aim = 0.55f, swing = 0.4f, tip = 0.85f, lineUp = 5f, lineUpRise = 0.6f, roll = 30f, pullRight = -1.2f },
            new DiveVariant { name = "D", onCircle = false, left = 2f, away = 3.5f, up = 4f, arriveLeft = -1f, arriveAway = -0.3f, rise = 1.2f,
                              aim = 0.8f, swing = 0.3f, tip = 1f, lineUp = 3f, lineUpRise = 0.5f, roll = 35f, pullRight = 1f },
            new DiveVariant { name = "C", onCircle = false, left = -8f, away = 3f, up = 2.5f, arriveLeft = 0.45f, arriveAway = 1f, rise = 1f,
                              aim = 0.35f, swing = 0.5f, tip = 0.4f, lineUp = 5f, lineUpRise = 0.8f, roll = 30f, pullRight = -1.8f, glide = true },
        };

        /// <summary>The n-th dive's variant (0 = a run's first dive) in DiveVariants' own order (the classic plan's).</summary>
        public static DiveVariant Variant(int n) => DiveVariants[((n % DiveVariants.Length) + DiveVariants.Length) % DiveVariants.Length];

        /// <summary>The n-th dive's variant in 'order' (a fight plan's: Order); DiveVariants' own order when it is empty.</summary>
        public static DiveVariant Variant(int n, DiveVariant[] order)
        {
            if (order == null || order.Length == 0) return Variant(n);
            return order[((n % order.Length) + order.Length) % order.Length];
        }

        /// <summary>
        /// A phase's dives in turn from the table's diveOrder (QuestFightPlan.DiveOrder; 25 Nov 2026, the run's order comes
        /// from the fight plan): one list "A,B,D,C" for both dive phases (one run-long counter: the classic plan, which is
        /// DiveVariants' own order), or two "A,B|C,D,A", the dive phase's and the rage's ('rage'). "" or an unknown name
        /// gives DiveVariants.
        /// </summary>
        public static DiveVariant[] Order(string names, bool rage)
        {
            if (string.IsNullOrEmpty(names)) return DiveVariants;
            string[] lists = names.Split('|');
            string list = rage && lists.Length > 1 ? lists[1] : lists[0];
            var order = new List<DiveVariant>();
            foreach (string part in list.Split(','))
            {
                string name = part.Trim();
                if (name.Length == 0) continue;
                int at = System.Array.FindIndex(DiveVariants, v => string.Equals(v.name, name, System.StringComparison.OrdinalIgnoreCase));
                if (at < 0) return DiveVariants;
                order.Add(DiveVariants[at]);
            }
            return order.Count > 0 ? order.ToArray() : DiveVariants;
        }

        /// <summary>The diveOrder gives each dive phase its own list ("A,B|C,D,A"): the rage counts its dives from its own start.</summary>
        public static bool PerPhase(string names) => !string.IsNullOrEmpty(names) && names.IndexOf('|') >= 0;

        /// <summary>The camera's left over the ground, seen from 'eye' toward 'pullUp' (unit).</summary>
        private static Vector3 LeftOf(Vector3 pullUp, Vector3 eye)
        {
            Vector3 away = pullUp - eye;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward;
            return Vector3.Cross(away, Vector3.up);
        }

        /// <summary>An off-circle variant's start (before its bank): from the pull-up to the camera's left, away and up.</summary>
        public static Vector3 OffCircleStart(DiveVariant v, Vector3 pullUp, Vector3 eye)
        {
            Vector3 away = pullUp - eye;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward;
            return pullUp + LeftOf(pullUp, eye) * v.left + away * v.away + Vector3.up * v.up;
        }

        /// <summary>An off-circle variant's direction of flight as it arrives at its start (unit, level).</summary>
        public static Vector3 OffCircleArrival(DiveVariant v, Vector3 pullUp, Vector3 eye)
        {
            Vector3 away = pullUp - eye;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward;
            return (LeftOf(pullUp, eye) * v.arriveLeft + away * v.arriveAway).normalized;
        }

        /// <summary>A variant's own pull-up: DragonPullUp moved pullRight metres to the camera's right, as far from the camera.</summary>
        public static Vector3 PullUpOf(DiveVariant v, Vector3 pullUp, Vector3 eye) => pullUp - LeftOf(pullUp, eye) * v.pullRight;

        /// <summary>
        /// A variant's control points (polish, 23 Nov): it tips over steeply from where its wind-up ended (tip: the share of
        /// its height the first leg drops), heading partly at the camera (aim), so the dragon comes at the player and grows
        /// from the start instead of sliding across to the line-up point first; its second half comes along the station's
        /// line of sight from the line-up point, lineUp metres beyond the pull-up, so it ends head-on and level. Its
        /// distance from the camera only falls (the self test checks every variant).
        /// </summary>
        public static void DiveControls(Vector3 start, Vector3 pullUp, Vector3 eye, DiveVariant v, out Vector3 b1, out Vector3 b2)
        {
            Vector3 away = pullUp - eye;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward;
            b2 = pullUp + away * v.lineUp + Vector3.up * v.lineUpRise;
            Vector3 toLineUp = b2 - start;
            toLineUp.y = 0f;
            Vector3 toEye = eye - start;
            toEye.y = 0f;
            Vector3 heading = toLineUp.sqrMagnitude > 1e-6f && toEye.sqrMagnitude > 1e-6f
                ? (toLineUp.normalized * (1f - v.aim) + toEye.normalized * v.aim).normalized * toLineUp.magnitude
                : toLineUp;
            float drop = Mathf.Max(0f, start.y - pullUp.y);
            b1 = start + heading * v.swing + Vector3.down * drop * v.tip;
        }

        /// <summary>The dive's curve at u (variant A, the classic from the circle's back).</summary>
        public static Vector3 DivePoint(Vector3 start, Vector3 pullUp, Vector3 eye, float u) => DivePoint(start, pullUp, eye, u, DiveVariants[0]);

        public static Vector3 DiveTangent(Vector3 start, Vector3 pullUp, Vector3 eye, float u) => DiveTangent(start, pullUp, eye, u, DiveVariants[0]);

        public static Vector3 DivePoint(Vector3 start, Vector3 pullUp, Vector3 eye, float u, DiveVariant v)
        {
            DiveControls(start, pullUp, eye, v, out Vector3 b1, out Vector3 b2);
            return Bezier(start, b1, b2, pullUp, u);
        }

        public static Vector3 DiveTangent(Vector3 start, Vector3 pullUp, Vector3 eye, float u, DiveVariant v)
        {
            DiveControls(start, pullUp, eye, v, out Vector3 b1, out Vector3 b2);
            return BezierTangent(start, b1, b2, pullUp, u);
        }

        /// <summary>The dive's speed along its curve at the start and the end (DiveEase: d(progress)/d(t) at t 0 and 1).</summary>
        public const float DiveStartSpeed = 0.8f, DiveEndSpeed = 0.3f;

        /// <summary>
        /// The dive's progress along its curve at t (0..1 of its seconds): it leaves the bank already falling (the bank's
        /// tip gives it that speed), gathers speed and brakes only into the pull-up, so by the time a player answers it has
        /// come much farther and nearer than a smoothstep let it (polish, 23 Nov: it read as a slow slide).
        /// </summary>
        public static float DiveEase(float t)
        {
            t = Mathf.Clamp01(t);
            float t2 = t * t, t3 = t2 * t;
            return (t3 - 2f * t2 + t) * DiveStartSpeed + (-2f * t3 + 3f * t2) + (t3 - t2) * DiveEndSpeed;
        }

        /// <summary>DiveEase's slope d(progress)/d(t) at t.</summary>
        public static float DiveEaseSlope(float t)
        {
            t = Mathf.Clamp01(t);
            float t2 = t * t;
            return (3f * t2 - 4f * t + 1f) * DiveStartSpeed + (-6f * t2 + 6f * t) + (3f * t2 - 2f * t) * DiveEndSpeed;
        }

        // ---------------------------------------------------------------- the crash (5.3)

        /// <summary>Where it hits the ground: crashSlide metres short of DragonCrash along its facing; it slides the rest (Crash: impactAt to restAt).</summary>
        public static Vector3 ImpactPoint(Vector3 crash, Vector3 crashForward, float slide)
        {
            Vector3 f = crashForward;
            f.y = 0f;
            f = f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            return crash - f * slide;
        }

        /// <summary>
        /// The velocity the blinded boss leaves its dive with (5.3: it veers right into the gatehouse): its speed
        /// toward the camera is taken out at once (the 7 m rule), and it turns toward the impact point.
        /// </summary>
        public static Vector3 VeerVelocity(Vector3 velocity, Vector3 position, Vector3 eye, Vector3 impact)
        {
            Vector3 toEye = eye - position;
            toEye.y = 0f;
            toEye = toEye.sqrMagnitude > 1e-6f ? toEye.normalized : Vector3.back;
            float toward = Vector3.Dot(velocity, toEye);
            if (toward > 0f) velocity -= toEye * toward;
            Vector3 side = impact - position;
            side.y = 0f;
            side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.right;
            return velocity * 0.4f + side * 8f + Vector3.up * 1.5f;
        }

        /// <summary>
        /// The veer's seconds before Crash starts (it then reaches the impact point at Crash's impactAt): short, so the
        /// dragon is at rest under the arch (Crash's restAt) before the camera's 5 s walk to the gatehouse ends, even
        /// for a thrust kept from before the wind-up (the bank 1.0 s, the dive's first 0.5 s, the veer, Crash 1.9 s).
        /// </summary>
        public static float VeerSeconds(Vector3 from, Vector3 impact)
        {
            return Mathf.Clamp(Vector3.Distance(from, impact) / 15f, 0.9f, 1.6f);
        }

        /// <summary>
        /// The rise before a veer from the ground (25 Nov 2026, the fight plan: a phase that ends on the ground right before
        /// the portcullis; QuestDragon.Exit.cs): from its lift-off point straight up RiseHeight (the pull-up's height above
        /// the yard: DragonPullUp 10.5 less DragonLand 6.0) and RiseToward metres toward the impact point, in RiseSeconds;
        /// then the blinded veer from there with RiseEndVelocity, so the yard is crossed in a dive down from about the
        /// pull-up's height (where the dives' veers have always started), not in a skim. A cubic Hermite with monotone
        /// handles on each axis (alpha^2 + beta^2 &lt;= 9: vertical 1.47 / 0.49, toward 0.59 / 2.2), so it never dips back
        /// nor turns away from the gatehouse (the self test samples this path: the 7 m rule, the castle's clearance).
        /// </summary>
        public const float RiseHeight = 4.5f, RiseToward = 1.5f, RiseSeconds = 1.1f;

        /// <summary>The unit direction over the ground from 'from' toward 'to' (forward when they stand on one spot).</summary>
        public static Vector3 FlatToward(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
        }

        /// <summary>The rise's end: RiseHeight above 'from' and RiseToward metres toward the impact.</summary>
        public static Vector3 RisePoint(Vector3 from, Vector3 impact) => from + Vector3.up * RiseHeight + FlatToward(from, impact) * RiseToward;

        /// <summary>The rise's start velocity: straight up at 6 m/s as TakeOff pushes off, a little toward the impact.</summary>
        public static Vector3 RiseStartVelocity(Vector3 from, Vector3 impact) => Vector3.up * 6f + FlatToward(from, impact) * 0.8f;

        /// <summary>The rise's end velocity (the veer leaves with it): 3 m/s toward the impact, still 2 m/s up.</summary>
        public static Vector3 RiseEndVelocity(Vector3 from, Vector3 impact) => Vector3.up * 2f + FlatToward(from, impact) * 3f;

        /// <summary>The rise's share (u) before it starts turning from its mark's yaw toward the gatehouse (RiseRotation).</summary>
        public const float RiseTurnFrom = 0.3f;

        /// <summary>
        /// Its rotation on the rise (u 0..1; QuestDragon.UpdateRise, and the self test samples the same): the climb's
        /// (ClimbRotation: the pitch from u), but it keeps facing the way it stood while TakeOff's wings are spread and turns
        /// toward the gatehouse only over the rise's second half (u about 0.33 to 0.62). Turned earlier, a spread wing comes
        /// inside the 7 m rule from the nearest stand mark.
        /// </summary>
        public static Quaternion RiseRotation(Vector3 tangent, float u, float markYaw, bool flyClip)
        {
            return ClimbRotation(tangent, u, Mathf.Clamp01((u - RiseTurnFrom) / (1f - RiseTurnFrom)), markYaw, flyClip);
        }

        /// <summary>The velocity it arrives at the impact point with: along its crash facing, falling.</summary>
        public static Vector3 ImpactVelocity(Vector3 crashForward)
        {
            Vector3 f = crashForward;
            f.y = 0f;
            f = f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            return f * 7f + Vector3.down * 5f;
        }

        // ---------------------------------------------------------------- timing (the rows' numbers, measured on the clips)

        /// <summary>The breath's flames reach the ward this long after the fire starts, unanswered (2.0 s of fire less 0.6 s).</summary>
        public static float BreathLandsAfter(QuestStageEntry row, bool slow)
        {
            return Mathf.Max(0.1f, QuestAttackTiming.FlightSeconds(row, slow) - Mathf.Max(0f, row.landsBeforeFireEnds));
        }

        /// <summary>The Animator's speed in the inhale: the wind-up is FireBreath up to fireFrom (1.0 at 1.2 s; the Hint speed's 2.4 s at half speed).</summary>
        public static float InhaleSpeed(QuestStageEntry row, bool slow)
        {
            float fireFrom = row.dragon != null ? row.dragon.breathFireFrom : 1.2f;
            return Mathf.Clamp(fireFrom / Mathf.Max(0.05f, QuestAttackTiming.WindUpSeconds(row, slow)), 0.1f, 4f);
        }

        /// <summary>The Animator's speed while a held breath's shimmer waits for a gesture's result (the fire still pouring when the hold ends).</summary>
        public const float HoldSpeed = 0.2f;

        /// <summary>From the portcullis' success to the dragon's Death (the portcullis lands): successSeconds less Death (5.3 - 3.6 = 1.7 s).</summary>
        public static float DyingAfter(QuestStageEntry row)
        {
            return Mathf.Max(0.1f, (row != null ? row.successSeconds : 5.3f) - QuestDragon.ClipLength("Death"));
        }

        /// <summary>The Animator's speed for Downed, so one heave takes the row's heaveSeconds (3.0 / 6 = 0.5).</summary>
        public static float HeaveSpeed(QuestStageEntry row)
        {
            float heave = row != null ? row.heaveSeconds : 0f;
            return heave > 0f ? Mathf.Clamp(QuestDragon.ClipLength("Downed") / heave, 0.1f, 4f) : 1f;
        }

        /// <summary>
        /// The window while the boss circles before a dive (5.3): Busy (Closed) in its first busyCircleSeconds, a cast
        /// kept in the keepBefore before the wind-up (the row's 4 s: Busy 2.5 s, then 1.5 s kept).
        /// </summary>
        public static QuestWindow CircleWindow(float now, float windUpDue, float keepBefore)
        {
            return QuestAttackTiming.Classify(now, windUpDue, float.PositiveInfinity, float.PositiveInfinity, keepBefore) == QuestWindow.Keep
                ? QuestWindow.Keep : QuestWindow.Closed;
        }

        /// <summary>The elevation of 'point' above the level seen from 'eye', degrees (up positive).</summary>
        public static float Elevation(Vector3 eye, Vector3 point)
        {
            Vector3 d = point - eye;
            return Mathf.Atan2(d.y, Mathf.Max(0.1f, new Vector2(d.x, d.z).magnitude)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// How far the view tilts up above the station's pitch to keep the flying boss under the HUD's stage card: the
        /// elevation of its chest above 'from' degrees, at most 'max' (0 below 'from').
        /// </summary>
        public static float LookUp(float elevation, float from, float max) => Mathf.Clamp(elevation - from, 0f, Mathf.Max(0f, max));

        /// <summary>The bearing of 'point' from 'eye', degrees to the right (left negative) of a view facing 'viewYaw' degrees.</summary>
        public static float Bearing(Vector3 eye, float viewYaw, Vector3 point)
        {
            Vector3 d = point - eye;
            return Mathf.DeltaAngle(viewYaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
        }

        /// <summary>How far the view turns toward the boss: its bearing beyond 'from' degrees either side, at most 'max' (0 within 'from').</summary>
        public static float LookSide(float bearing, float from, float max) =>
            Mathf.Sign(bearing) * Mathf.Clamp(Mathf.Abs(bearing) - from, 0f, Mathf.Max(0f, max));
    }
}
