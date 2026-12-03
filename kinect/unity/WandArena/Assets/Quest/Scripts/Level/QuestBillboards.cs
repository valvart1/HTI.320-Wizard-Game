using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Keeps the level's glow cards (the halos around flames and around the wall crystals) turned toward the
    /// camera. In the arena the camera never moves, so its halos are turned once when the scene is built; in
    /// the temple the camera walks past them. One script for all cards instead of one per card.
    /// </summary>
    public class QuestBillboards : MonoBehaviour
    {
        [Tooltip("The player's camera.")]
        public Transform viewCamera;
        [Tooltip("The cards to turn (unit quads that face -z).")]
        public Transform[] cards = new Transform[0];

        private void LateUpdate()
        {
            if (viewCamera == null) return;
            Vector3 eye = viewCamera.position;
            foreach (Transform card in cards)
            {
                Vector3 away = card.position - eye;
                // A card of a room that is switched off, or one the camera stands in, keeps its rotation.
                if (!card.gameObject.activeInHierarchy || away.sqrMagnitude < 1e-4f) continue;
                card.rotation = Quaternion.LookRotation(away);
            }
        }
    }
}
