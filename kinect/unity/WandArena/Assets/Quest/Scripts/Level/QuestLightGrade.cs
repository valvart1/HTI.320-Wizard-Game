using System;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;

namespace WandQuest
{
    /// <summary>When a grade of QuestLightGrade applies, besides where the camera stands.</summary>
    public enum QuestLightWhen
    {
        Always,
        /// <summary>Only while the magical barrier still stands.</summary>
        BarrierStands,
        /// <summary>As far as the crystal's lamp has come up (0..1).</summary>
        Restored,
        /// <summary>As far as the dawn has come up in the cave (DawnLight's intensity against its full; QuestLightGrade.Act3.cs).</summary>
        Dawn,
    }

    /// <summary>One colour grade: a global volume and the stretch of the temple (along z) in which it applies.</summary>
    [Serializable]
    public class QuestLightZone
    {
        public string name = "zone";
        [Tooltip("A global volume of the scene. This script sets its weight.")]
        public Volume volume;
        [Tooltip("The grade is fully on while the camera's z is between these two (metres).")]
        public float fromZ = -100f, toZ = 100f;
        [Tooltip("Metres over which it fades in before fromZ and out after toZ.")]
        public float fade = 1.5f;
        public QuestLightWhen when = QuestLightWhen.Always;
        [Tooltip("The weight when it is fully on.")]
        [Range(0f, 1f)] public float strength = 1f;

        [NonSerialized] public float state = -1f;      // the 'when' part, smoothed; -1 = not set yet
    }

    /// <summary>
    /// Gives every room its own colour grade without a single collider: the temple is one straight way along
    /// z, so the camera's z says which room the player is in. Each zone is a global post-processing volume
    /// (made by QuestLevelLightGrade, priority 1 to 5: below the spell pulses of the arena's PostPulse at 10)
    /// whose weight this script sets every frame from the camera's place and the state of the quest.
    ///
    /// It also dims the reflections: polished bronze must not shine in the dark hall, so
    /// RenderSettings.reflectionIntensity follows the fire (FlickerLight.Master) and the crystal's lamp.
    /// Ambient light and fog are not touched here: they belong to QuestLevel.ApplyLighting.
    /// </summary>
    public partial class QuestLightGrade : MonoBehaviour
    {
        [Header("Scene references (set by the level's scene builder)")]
        public Transform viewCamera;
        public QuestLevel level;
        [Tooltip("The restored crystal's own lamp (QuestLevel.restoredLights[0]).")]
        public Light crystalLamp;
        [Tooltip("That lamp's intensity when the crystal is fully restored.")]
        public float crystalLampFull = 1f;

        [Header("Grades")]
        public QuestLightZone[] zones = new QuestLightZone[0];
        [Tooltip("Seconds a grade takes to follow a change of the quest's state (the barrier breaks).")]
        public float stateSeconds = 2f;

        [Header("Reflections (RenderSettings.reflectionIntensity)")]
        public float reflectionDark = 0.04f;
        public float reflectionLit = 0.6f;
        public float reflectionRestored = 0.8f;

        private void LateUpdate()
        {
            float lit = Mathf.Clamp01(FlickerLight.Master);
            float restored = Restored();
            RenderSettings.reflectionIntensity = Mathf.Lerp(Mathf.Lerp(reflectionDark, reflectionLit, lit), reflectionRestored, restored);

            if (viewCamera == null) return;
            float z = viewCamera.position.z;
            foreach (QuestLightZone zone in zones)
            {
                if (zone.volume == null) continue;
                float target = zone.when == QuestLightWhen.Always ? 1f
                             : zone.when == QuestLightWhen.Restored ? restored
                             : zone.when == QuestLightWhen.Dawn ? DawnState()
                             : BarrierStands() ? 1f : 0f;
                // The crystal's lamp is animated by the effects already; the barrier's end is a switch and needs smoothing.
                bool smooth = zone.when == QuestLightWhen.BarrierStands && zone.state >= 0f;
                zone.state = smooth ? Mathf.MoveTowards(zone.state, target, Time.deltaTime / Mathf.Max(stateSeconds, 0.01f)) : target;

                float fade = Mathf.Max(zone.fade, 0.01f);
                float inside = Mathf.Clamp01((z - zone.fromZ) / fade + 1f) * Mathf.Clamp01((zone.toZ - z) / fade + 1f);
                float weight = zone.strength * zone.state * Mathf.SmoothStep(0f, 1f, inside);
                if (!Mathf.Approximately(zone.volume.weight, weight)) zone.volume.weight = weight;
            }
        }

        /// <summary>0..1: how far the crystal's lamp has come up (0 while its room is still switched off).</summary>
        private float Restored()
        {
            if (crystalLamp == null || !crystalLamp.isActiveAndEnabled || crystalLampFull <= 0f) return 0f;
            return Mathf.Clamp01(crystalLamp.intensity / crystalLampFull);
        }

        private bool BarrierStands()
        {
            if (level == null || level.barrier == null) return false;
            // Past the barrier: the sanctum's crystal, the young dragon, every later stage and the victory (the code
            // door, though numbered after the barrier, comes before it).
            if (QuestEvents.Instance != null)
            {
                QuestStage stage = QuestEvents.Instance.Stage;
                if (stage == QuestStage.Crystal || stage >= QuestStage.CorridorDragon) return false;
            }
            Renderer[] wall = level.barrier.visuals;
            return wall != null && wall.Length > 0 && wall[0] != null && wall[0].enabled;
        }
    }
}
