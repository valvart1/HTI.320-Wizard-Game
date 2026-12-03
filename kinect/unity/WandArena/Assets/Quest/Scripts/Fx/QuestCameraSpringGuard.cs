using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// Keeps the arena's camera springs stable at any frame rate in the quest. Arena's CameraFeedback (the view's pitch,
    /// roll and field-of-view kicks) and WandRig (the wand's recoil) move their springs with one semi-implicit Euler
    /// step per frame of dt = min(unscaledDeltaTime, 0.05 s). That step diverges when a frame takes longer than about
    /// 34 ms (roll, 6 Hz; the wand's recoil 37.7 ms, pitch 37.6 ms, fov 40 ms): below about 29 fps every kick (a
    /// fizzle's nod, the portcullis' slam, a barrier or a crystal) grows each frame until the view tumbles, turns a
    /// flat colour and goes black (NaN) for the rest of the run, and the wand flies off along its axis.
    ///
    /// The root fix is Arena's (PROPOSED-arena-camera-substep.patch: sub-steps of at most 20 ms); Assets/Arena is not
    /// the quest's to change, so until it is in, this guard gives the quest the same motion from outside. Whenever a
    /// frame is longer than one sub-step (dt over 20 ms), right before the owner's step (CameraFeedback 50, WandRig 70)
    /// it works out the right state (the same sub-steps as the patch) and writes the state from which the owner's
    /// single step lands exactly on it; right after the owner's step it puts the right velocity back. So everything the
    /// owner draws from the spring that frame (the view's rotation and field of view, the wand's tip) is already right,
    /// and nothing else is touched. At 60 fps (frames of 20 ms or less) it does nothing at all: the motion is the
    /// arena's, bit for bit. It survives any frame rate down to the owners' 0.05 s clamp (20 fps and below run the
    /// springs in slow motion, as before) and any single long frame.
    ///
    /// It lives on CameraFeedback's GameObject (ShakePivot), added when a quest scene loads (not in the arena's own
    /// scene), with two hooks of its own: QuestCameraSpringGuardMid (55: after CameraFeedback, before WandRig) and
    /// QuestCameraSpringGuardLate (75: after WandRig). It switches itself off for an owner whose class already
    /// sub-steps (the patch adds a MaxSpringStep constant), and for one whose step it does not recognise (a warning,
    /// "[CameraGuard] ... does not step as expected"). -quest-no-camera-guard leaves it out (to see the old behaviour).
    /// Delete these three files once the arena's patch is in.
    /// </summary>
    [DefaultExecutionOrder(49)]     // right before CameraFeedback (50)
    public class QuestCameraSpringGuard : MonoBehaviour
    {
        /// <summary>The longest sub-step, seconds: the patch's MaxSpringStep. 60 fps stays one step.</summary>
        public const float MaxStep = 0.02f;

        /// <summary>The owners' clamp of a frame (Mathf.Min(Time.unscaledDeltaTime, 0.05f)).</summary>
        public const float MaxFrame = 0.05f;

        /// <summary>-quest-no-camera-guard: the guard is not added (the arena's springs as they are).</summary>
        public static bool SwitchedOff => HasArg("-quest-no-camera-guard");

        /// <summary>Frames this program sub-stepped (both owners together count once per frame).</summary>
        public static int FramesGuarded { get; private set; }

        /// <summary>True while the guard of this scene runs for the view's springs / the wand's recoil.</summary>
        public bool ShakeGuarded => shake != null;
        public bool WandGuarded => wand != null;

        private static bool subscribed, announced, firstLongFrameLogged;
        private static int lastGuardedFrame = -1;

        private Group shake, wand;

        // ------------------------------------------------------------------ installing

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            subscribed = announced = firstLongFrameLogged = false;
            lastGuardedFrame = -1;
            FramesGuarded = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Subscribe()
        {
            if (subscribed) return;
            subscribed = true;
            SceneManager.sceneLoaded += (scene, mode) => Install();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallFirst()
        {
            Install();      // in case the first scene's sceneLoaded came before the subscription
        }

        /// <summary>Adds the guard to this scene's CameraFeedback when it is a quest scene (QuestEvents there).</summary>
        public static QuestCameraSpringGuard Install()
        {
            CameraFeedback feedback = CameraFeedback.Instance;
            if (feedback == null || QuestEvents.Instance == null) return null;
            var existing = feedback.GetComponent<QuestCameraSpringGuard>();
            if (existing != null) return existing;
            if (SwitchedOff)
            {
                if (!announced) Debug.Log("[CameraGuard] off (-quest-no-camera-guard): the arena's springs step once per frame");
                announced = true;
                return null;
            }
            var guard = feedback.gameObject.AddComponent<QuestCameraSpringGuard>();
            guard.Setup(feedback, WandRig.Instance);
            feedback.gameObject.AddComponent<QuestCameraSpringGuardMid>().guard = guard;
            feedback.gameObject.AddComponent<QuestCameraSpringGuardLate>().guard = guard;
            if (!announced && guard.shake == null && guard.wand == null)
            {
                Debug.Log("[CameraGuard] not needed: " + guard.shakeWhy + ", " + guard.wandWhy + " (delete the QuestCameraSpringGuard files)");
            }
            else if (!announced)
            {
                Debug.Log(string.Format(CultureInfo.InvariantCulture,
                    "[CameraGuard] on: view springs {0}, wand recoil {1}; frames over {2:0} ms are sub-stepped",
                    guard.shake != null ? "guarded" : "not guarded (" + guard.shakeWhy + ")",
                    guard.wand != null ? "guarded" : "not guarded (" + guard.wandWhy + ")", MaxStep * 1000f));
            }
            announced = true;
            return guard;
        }

        private string shakeWhy = "", wandWhy = "";

        private void Setup(CameraFeedback feedback, WandRig rig)
        {
            shake = Group.ForCameraFeedback(feedback, out shakeWhy);
            wand = rig != null ? Group.ForWandRig(rig, out wandWhy) : null;
            if (rig == null) wandWhy = "no WandRig";
        }

        // ------------------------------------------------------------------ the brackets around the owners' steps

        private void LateUpdate()               // 49: before CameraFeedback
        {
            if (shake != null && shake.Before()) CountFrame();
        }

        internal void AfterShake()              // 55
        {
            if (shake != null && !shake.After()) shake = null;
        }

        internal void BeforeWand()              // 55, before WandRig (70)
        {
            if (wand != null && wand.Before()) CountFrame();
        }

        internal void AfterWand()               // 75
        {
            if (wand != null && !wand.After()) wand = null;
        }

        private static void CountFrame()
        {
            if (lastGuardedFrame == Time.frameCount) return;
            lastGuardedFrame = Time.frameCount;
            FramesGuarded++;
            if (firstLongFrameLogged) return;
            firstLongFrameLogged = true;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[CameraGuard] first frame over {0:0} ms ({1:0.0} ms): the springs are sub-stepped from now on when a frame is that long",
                MaxStep * 1000f, Time.unscaledDeltaTime * 1000f));
        }

        /// <summary>How many sub-steps the patch takes for a frame of dt (1 = the owner's own single step).</summary>
        public static int Steps(float dt)
        {
            return Mathf.Max(1, Mathf.CeilToInt(dt / MaxStep));
        }

        /// <summary>
        /// One spring step of the owners' kind (semi-implicit Euler): v += (-k x - c v) dt; x += v dt. With the same
        /// float operations as CameraFeedback.Spring.Step (k = w * w, c = 2 * damping * w) and WandRig (900, 36).
        /// </summary>
        public static void Step(ref float x, ref float v, float k, float c, float dt)
        {
            v += (-k * x - c * v) * dt;
            x += v * dt;
        }

        /// <summary>
        /// The state (x0, v0) from which one owner step of dt lands on x: x0 (1 - k dt^2) + v0 dt (1 - c dt) = x, the
        /// smallest such state (measuring the velocity as v dt). It exists for every dt here: both brackets are zero
        /// together only for a damping of exactly 0.5, which none of the springs has (0.45, 0.55, 0.6).
        /// </summary>
        public static void PreImage(float x, float k, float c, float dt, out float x0, out float v0)
        {
            float a = 1f - k * dt * dt;
            float b = 1f - c * dt;
            float den = a * a + b * b;
            x0 = a * x / den;
            v0 = b * x / den / dt;
        }

        private static bool HasArg(string name)
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // ------------------------------------------------------------------ one owner's springs

        /// <summary>The springs one owner steps in its LateUpdate, read and written by reflection.</summary>
        private sealed class Group
        {
            private readonly string name;
            private readonly Behaviour owner;
            private readonly Spring[] springs;
            private bool active;
            private float dt;

            private Group(string name, Behaviour owner, Spring[] springs)
            {
                this.name = name;
                this.owner = owner;
                this.springs = springs;
            }

            public static Group ForCameraFeedback(CameraFeedback feedback, out string why)
            {
                const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                Type type = typeof(CameraFeedback);
                if (AlreadySubSteps(type)) { why = "CameraFeedback sub-steps itself"; return null; }
                var list = new Spring[3];
                string[] names = { "fov", "pitch", "roll" };
                for (int i = 0; i < names.Length; i++)
                {
                    FieldInfo field = type.GetField(names[i], Fields);
                    if (field == null) { why = "no field " + names[i]; return null; }
                    Type springType = field.FieldType;
                    FieldInfo value = springType.GetField("value", Fields);
                    FieldInfo velocity = springType.GetField("velocity", Fields);
                    FieldInfo frequency = springType.GetField("frequency", Fields);
                    FieldInfo damping = springType.GetField("damping", Fields);
                    if (value == null || velocity == null || frequency == null || damping == null || !springType.IsValueType)
                    {
                        why = "the spring " + names[i] + " is not the expected struct";
                        return null;
                    }
                    object boxed = field.GetValue(feedback);
                    float w = (float)frequency.GetValue(boxed) * Mathf.PI * 2f;     // Spring.Omega
                    float z = (float)damping.GetValue(boxed);
                    list[i] = new Spring(names[i], feedback, field, value, velocity, w * w, 2f * z * w);
                }
                why = "";
                return new Group("CameraFeedback", feedback, list);
            }

            public static Group ForWandRig(WandRig rig, out string why)
            {
                const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                Type type = typeof(WandRig);
                if (AlreadySubSteps(type)) { why = "WandRig sub-steps itself"; return null; }
                FieldInfo recoil = type.GetField("recoil", Fields);
                FieldInfo recoilVelocity = type.GetField("recoilVelocity", Fields);
                if (recoil == null || recoilVelocity == null || recoil.FieldType != typeof(float))
                {
                    why = "no float fields recoil and recoilVelocity";
                    return null;
                }
                why = "";
                // WandRig.LateUpdate: recoilVelocity += (-recoil * 900f - recoilVelocity * 36f) * dt
                return new Group("WandRig", rig, new[] { new Spring("recoil", rig, recoil, recoilVelocity, 900f, 36f) });
            }

            // The patch marks the classes it fixed with a MaxSpringStep constant.
            private static bool AlreadySubSteps(Type type)
            {
                return type.GetField("MaxSpringStep", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) != null;
            }

            /// <summary>Right before the owner's step. True when this frame is sub-stepped.</summary>
            public bool Before()
            {
                active = false;
                if (owner == null || !owner.isActiveAndEnabled) return false;
                dt = Mathf.Min(Time.unscaledDeltaTime, MaxFrame);
                int steps = Steps(dt);
                if (steps <= 1) return false;               // the owner's single step is the patch's step
                float h = dt / steps;
                foreach (Spring spring in springs) spring.Prepare(dt, h, steps);
                active = true;
                return true;
            }

            /// <summary>Right after the owner's step. False when the owner did not land where it should (guard off).</summary>
            public bool After()
            {
                if (!active) return true;
                active = false;
                bool ok = true;
                foreach (Spring spring in springs)
                {
                    if (spring.Finish(out float landed, out float wanted)) continue;
                    ok = false;
                    Debug.LogWarning(string.Format(CultureInfo.InvariantCulture,
                        "[CameraGuard] {0}.{1} does not step as expected (landed on {2:G5}, the step gives {3:G5} at dt {4:0.000} s): guard off for {0}",
                        name, spring.Name, landed, wanted, dt));
                }
                return ok;
            }
        }

        private sealed class Spring
        {
            public readonly string Name;
            private readonly object owner;
            private readonly FieldInfo holder;          // the struct field on the owner (CameraFeedback), or null
            private readonly FieldInfo value, velocity;
            private readonly float k, c;
            private float wantX, wantV, preX;

            public Spring(string name, object owner, FieldInfo holder, FieldInfo value, FieldInfo velocity, float k, float c)
            {
                Name = name;
                this.owner = owner;
                this.holder = holder;
                this.value = value;
                this.velocity = velocity;
                this.k = k;
                this.c = c;
            }

            public Spring(string name, object owner, FieldInfo value, FieldInfo velocity, float k, float c)
                : this(name, owner, null, value, velocity, k, c) { }

            public void Prepare(float dt, float h, int steps)
            {
                Read(out float x, out float v);
                if (!Finite(x) || !Finite(v)) x = v = 0f;   // never pass a broken state on
                for (int i = 0; i < steps; i++) Step(ref x, ref v, k, c, h);
                wantX = x;
                wantV = v;
                PreImage(x, k, c, dt, out preX, out float preV);
                Write(preX, preV);
            }

            public bool Finish(out float landed, out float wanted)
            {
                Read(out landed, out _);
                wanted = wantX;
                Write(wantX, wantV);
                float tolerance = 1e-3f * (Mathf.Abs(wantX) + Mathf.Abs(preX)) + 1e-5f;
                return Finite(landed) && Mathf.Abs(landed - wantX) <= tolerance;
            }

            private void Read(out float x, out float v)
            {
                if (holder == null)
                {
                    x = (float)value.GetValue(owner);
                    v = (float)velocity.GetValue(owner);
                    return;
                }
                object boxed = holder.GetValue(owner);
                x = (float)value.GetValue(boxed);
                v = (float)velocity.GetValue(boxed);
            }

            private void Write(float x, float v)
            {
                if (holder == null)
                {
                    value.SetValue(owner, x);
                    velocity.SetValue(owner, v);
                    return;
                }
                object boxed = holder.GetValue(owner);
                value.SetValue(boxed, x);
                velocity.SetValue(boxed, v);
                holder.SetValue(owner, boxed);
            }

            private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
        }
    }
}
