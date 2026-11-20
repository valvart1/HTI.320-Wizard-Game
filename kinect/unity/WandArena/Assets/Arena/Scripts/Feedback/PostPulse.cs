using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WandArena
{
    /// <summary>The post-processing looks a spell can blend in (one Volume each, see ArenaProjectSetup).</summary>
    public enum PostBeat
    {
        Charge, BoltImpact, Shield, ShieldForm, LightningDim, LightningFlash, LightningAfter, Levitate, Fail,
    }

    /// <summary>
    /// Drives the per-spell post-processing Volumes. Each one overrides a few values of the base grade
    /// (exposure, vignette, chromatic aberration ...); its weight says how much. Spells either
    ///  - Pulse(beat, attack, hold, release): a one-shot envelope, or
    ///  - Hold(beat, weight): call every frame while something lasts; it fades out when you stop.
    /// Also applies -arena-exposure / the [ and ] keys and the quality ladder's bloom setting.
    /// </summary>
    public class PostPulse : MonoBehaviour, IPrewarm
    {
        public static PostPulse Instance { get; private set; }

        public Volume baseVolume;
        public Volume[] beatVolumes;        // indexed by PostBeat

        private struct Envelope
        {
            public float attack, hold, release, age;
            public bool active;
            public float held, heldTarget;
        }

        private Envelope[] envelopes;
        private float exposure;
        private float[] baseExposure;
        private ColorAdjustments[] exposureComponents;
        private Bloom bloom;
        private bool prewarming;

        private void Awake()
        {
            Instance = this;
            envelopes = new Envelope[beatVolumes.Length];

            // Work on copies of the profiles (volume.profile clones), so the assets stay untouched.
            var volumes = new Volume[beatVolumes.Length + 1];
            volumes[0] = baseVolume;
            beatVolumes.CopyTo(volumes, 1);
            exposureComponents = new ColorAdjustments[volumes.Length];
            baseExposure = new float[volumes.Length];
            for (int i = 0; i < volumes.Length; i++)
            {
                if (volumes[i].profile.TryGet(out ColorAdjustments color) && color.postExposure.overrideState)
                {
                    exposureComponents[i] = color;
                    baseExposure[i] = color.postExposure.value;
                }
            }
            baseVolume.profile.TryGet(out bloom);
            SetExposure(ArenaCommandLine.Exposure);
            QualityLadder.LevelChanged += OnQualityChanged;
            OnQualityChanged(QualityLadder.Level);
        }

        private void OnDestroy()
        {
            QualityLadder.LevelChanged -= OnQualityChanged;
        }

        private void OnQualityChanged(int level)
        {
            if (bloom != null) bloom.downscale.value = QualityLadder.BloomQuarter ? BloomDownscaleMode.Quarter : BloomDownscaleMode.Half;
        }

        /// <summary>Brightens or darkens the whole picture by 'ev' stops (for dim projectors).</summary>
        public void SetExposure(float ev)
        {
            exposure = Mathf.Clamp(ev, -2f, 3f);
            for (int i = 0; i < exposureComponents.Length; i++)
                if (exposureComponents[i] != null) exposureComponents[i].postExposure.value = baseExposure[i] + exposure;
        }

        public float Exposure => exposure;

        /// <summary>One-shot: rise over 'attack' seconds, stay for 'hold', fall over 'release'.</summary>
        public void Pulse(PostBeat beat, float attack, float hold, float release)
        {
            ref Envelope e = ref envelopes[(int)beat];
            e.attack = attack;
            e.hold = hold;
            e.release = Mathf.Max(release, 0.001f);
            e.age = 0f;
            e.active = true;
        }

        /// <summary>Keeps the beat at 'weight' while called every frame; it fades out by itself afterwards.</summary>
        public void Hold(PostBeat beat, float weight)
        {
            envelopes[(int)beat].heldTarget = weight;
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < envelopes.Length; i++)
            {
                ref Envelope e = ref envelopes[i];
                float pulse = 0f;
                if (e.active)
                {
                    e.age += dt;
                    if (e.age < e.attack) pulse = e.age / e.attack;
                    else if (e.age < e.attack + e.hold) pulse = 1f;
                    else
                    {
                        pulse = 1f - (e.age - e.attack - e.hold) / e.release;
                        if (pulse <= 0f) { pulse = 0f; e.active = false; }
                    }
                }
                e.held = Mathf.MoveTowards(e.held, e.heldTarget, dt * 5f);
                e.heldTarget = 0f;      // must be asked for again next frame
                float weight = prewarming ? 1f : Mathf.Max(pulse, e.held);
                Volume volume = beatVolumes[i];
                volume.weight = weight;
                // A disabled Volume costs nothing in the blend.
                if (volume.enabled != weight > 0.001f) volume.enabled = weight > 0.001f;
            }
        }

        public void PrewarmBegin() { prewarming = true; }
        public void PrewarmEnd() { prewarming = false; }
    }
}
