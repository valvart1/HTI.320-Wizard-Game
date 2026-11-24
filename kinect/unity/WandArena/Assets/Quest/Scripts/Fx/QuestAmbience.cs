using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The temple's own sounds in Act I, by where the camera is:
    ///  - fire: once the lantern burns, a crackling bed that is loudest at the lantern, quieter by the torches and
    ///    braziers of the other rooms and steps back in the sanctum
    ///  - the chasm's cave (QuestLoop.PitWind): its still hollow and the drops far down in the pit, all through the
    ///    cave and strongest at the gap
    /// Both stay in Act I's rooms: from the sanctum's far door on (the stair, the gate chamber, the yard and the cave)
    /// they are silent and QuestWorldAudio plays the places' beds. The barrier's hum and the crystal's tone belong to
    /// their own effects. The arena's low draught (ArenaAudio's ambience) plays under all of it.
    /// </summary>
    public class QuestAmbience : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public QuestLighting lighting;
        public Transform viewCamera;

        [Header("Levels")]
        [Range(0f, 1f)] public float fireVolume = 0.25f;
        [Tooltip("The chasm's cave bed at the gap.")]
        [Range(0f, 1f)] public float windVolume = 0.3f;
        [Tooltip("Metres from the gap at which the cave bed has come down to its level in the rest of the cave.")]
        public float windReach = 11f;

        // Act I's rooms: the floor at y = 0 and z up to the sanctum's far wall (54; the stair climbs from 54.6). The
        // chasm's cave: from its doorway (12-12.6) to the corridor's portal (26).
        private const float ActIEndZ = 54f, ChasmStartZ = 12.6f, ChasmEndZ = 26f;
        // The fire away from the lantern (the other rooms' torches and braziers), and the cave bed away from the gap.
        private const float TorchFire = 0.45f, CaveFloor = 0.2f;

        private void Update()
        {
            Vector3 at = viewCamera.position;
            float actI = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ActIEndZ - 2.5f, ActIEndZ + 1f, at.z)))
                         * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.6f, 3.6f, at.y)));
            if (actI <= 0.001f) return;

            float nearLantern = 1f - Mathf.Clamp01(Vector3.Distance(at, level.lanternFlame.position) / 12f);
            float nearCrystal = 1f - Mathf.Clamp01(Vector3.Distance(at, level.crystalCore.position) / 14f);
            float fire = lighting.Lit * fireVolume * Mathf.Lerp(TorchFire, 1f, nearLantern) * (1f - 0.7f * nearCrystal) * actI;
            if (fire > 0.001f) QuestAudio.Hold(QuestLoop.Fire, fire);

            float inChasm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ChasmStartZ - 1f, ChasmStartZ + 0.2f, at.z))
                            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ChasmEndZ - 0.6f, ChasmEndZ + 1.4f, at.z))) * actI;
            float nearGap = 1f - Mathf.Clamp01(Vector3.Distance(at, level.plankSlot.position) / windReach);
            float cave = windVolume * inChasm * Mathf.Lerp(CaveFloor, 1f, nearGap * nearGap);
            if (cave > 0.001f) QuestAudio.Hold(QuestLoop.PitWind, cave);
        }
    }
}
