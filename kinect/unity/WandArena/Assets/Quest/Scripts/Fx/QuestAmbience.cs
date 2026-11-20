using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The temple's own sounds, by where the camera is:
    ///  - fire: once the lantern burns, a crackling bed that is loudest at the lantern and steps back in the sanctum
    ///  - wind: moaning up from the pit, only near the gap
    /// The barrier's hum and the crystal's tone belong to their own effects. The arena's low draught
    /// (ArenaAudio's ambience) plays under all of it.
    /// </summary>
    public class QuestAmbience : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public QuestLighting lighting;
        public Transform viewCamera;

        [Header("Levels")]
        [Range(0f, 1f)] public float fireVolume = 0.25f;
        [Range(0f, 1f)] public float windVolume = 0.3f;
        [Tooltip("Metres from the gap at which the pit's wind can no longer be heard.")]
        public float windReach = 11f;

        private void Update()
        {
            Vector3 at = viewCamera.position;

            float nearLantern = 1f - Mathf.Clamp01(Vector3.Distance(at, level.lanternFlame.position) / 12f);
            float nearCrystal = 1f - Mathf.Clamp01(Vector3.Distance(at, level.crystalCore.position) / 14f);
            float fire = lighting.Lit * fireVolume * Mathf.Lerp(0.45f, 1f, nearLantern) * (1f - 0.7f * nearCrystal);
            if (fire > 0.001f) QuestAudio.Hold(QuestLoop.Fire, fire);

            float nearGap = 1f - Mathf.Clamp01(Vector3.Distance(at, level.plankSlot.position) / windReach);
            if (nearGap > 0f) QuestAudio.Hold(QuestLoop.PitWind, windVolume * nearGap * nearGap);
        }
    }
}
