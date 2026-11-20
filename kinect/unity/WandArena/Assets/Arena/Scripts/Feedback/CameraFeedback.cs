using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Camera reactions: shake, field-of-view pushes and small pitch/roll kicks. Sits on ShakePivot (the
    /// camera's parent) and only ever rotates, so the wand, a child of the camera, stays steady on screen.
    ///  - AddTrauma(x): shake. Shake strength is trauma squared, so small hits barely move the view.
    ///  - KickFov / KickPitch / KickRoll: an impulse that springs back.
    ///  - HoldFov / HoldPitch: call every frame while something lasts (shield up, levitating); relaxes by itself.
    /// Everything runs on unscaled time (the shake continues through hit-stop) and is scaled by -arena-shake.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class CameraFeedback : MonoBehaviour
    {
        public static CameraFeedback Instance { get; private set; }

        public Camera viewCamera;
        public float baseFov = 58f;

        [Header("Shake")]
        public float maxPitchYaw = 1.5f;        // degrees at trauma 1
        public float maxRoll = 2f;
        public float frequency = 22f;
        public float traumaDecay = 1.3f;        // per second

        private float trauma;
        private float rumble, rumbleUntil;
        private Spring fov = new Spring(4.5f, 0.6f);
        private Spring pitch = new Spring(5f, 0.55f);
        private Spring roll = new Spring(6f, 0.45f);
        private float fovHold, fovHoldTarget, pitchHold, pitchHoldTarget;
        private float seed;

        private void Awake()
        {
            Instance = this;
            seed = Random.value * 100f;
            if (viewCamera != null) baseFov = viewCamera.fieldOfView;
        }

        public void AddTrauma(float amount)
        {
            trauma = Mathf.Clamp01(trauma + amount);
        }

        /// <summary>Keeps at least this much trauma for a while (thunder rumble).</summary>
        public void Rumble(float amount, float seconds)
        {
            rumble = amount;
            rumbleUntil = Time.unscaledTime + seconds;
        }

        public void KickFov(float degrees) { fov.velocity += degrees * fov.Omega; }
        public void KickPitch(float degrees) { pitch.velocity += degrees * pitch.Omega; }
        public void KickRoll(float degrees) { roll.velocity += degrees * roll.Omega; }

        public void HoldFov(float degrees) { fovHoldTarget = degrees; }
        public void HoldPitch(float degrees) { pitchHoldTarget = degrees; }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float scale = ArenaCommandLine.Shake;

            trauma = Mathf.Max(0f, trauma - traumaDecay * dt);
            float level = Mathf.Max(trauma, Time.unscaledTime < rumbleUntil ? rumble : 0f);
            float shake = level * level * scale;
            float t = Time.unscaledTime * frequency;
            float shakePitch = (Mathf.PerlinNoise(seed, t) - 0.5f) * 2f * maxPitchYaw * shake;
            float shakeYaw = (Mathf.PerlinNoise(seed + 11f, t) - 0.5f) * 2f * maxPitchYaw * shake;
            float shakeRoll = (Mathf.PerlinNoise(seed + 23f, t) - 0.5f) * 2f * maxRoll * shake;

            fov.Step(dt);
            pitch.Step(dt);
            roll.Step(dt);
            fovHold = Mathf.Lerp(fovHold, fovHoldTarget, 1f - Mathf.Exp(-dt * 4f));
            pitchHold = Mathf.Lerp(pitchHold, pitchHoldTarget, 1f - Mathf.Exp(-dt * 3f));
            fovHoldTarget = Mathf.MoveTowards(fovHoldTarget, 0f, dt * 6f);      // relaxes unless held again
            pitchHoldTarget = Mathf.MoveTowards(pitchHoldTarget, 0f, dt * 4f);

            // Pitch up is a negative rotation around x.
            transform.localRotation = Quaternion.Euler(shakePitch - (pitch.value + pitchHold) * scale, shakeYaw,
                                                       shakeRoll + roll.value * scale);
            if (viewCamera != null) viewCamera.fieldOfView = baseFov + (fov.value + fovHold) * Mathf.Lerp(0.5f, 1f, scale);
        }

        /// <summary>A damped spring around zero. frequency in Hz, damping 1 = no overshoot.</summary>
        private struct Spring
        {
            public float value, velocity;
            private readonly float frequency, damping;

            public Spring(float frequency, float damping)
            {
                this.frequency = frequency;
                this.damping = damping;
                value = velocity = 0f;
            }

            public float Omega => frequency * Mathf.PI * 2f;

            public void Step(float dt)
            {
                float w = Omega;
                velocity += (-w * w * value - 2f * damping * w * velocity) * dt;
                value += velocity * dt;
            }
        }
    }
}
