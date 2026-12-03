using UnityEngine;
using UnityEngine.Rendering;

namespace WandQuest
{
    /// <summary>
    /// The yard's sky (the open yard, QUEST-SPEC-ACTS-2-3.md 5.0 and 8.3): keeps the sky's dome, with the moon's disc
    /// and halo under it, centred on the camera that is about to render, as a skybox is. Its painted far ranges and
    /// the moon so stay at the horizon wherever the camera walks, while the real ridges (fixed in the world) shift
    /// against them a little, as near mountains do. The dome is drawn before every solid thing (its materials'
    /// render queue) and writes no depth, so its size only has to sit inside the near and far clips. Nothing else
    /// moves it; in the editor (no play) it stays where the scene build put it.
    /// </summary>
    public class QuestSkyDome : MonoBehaviour
    {
        [Tooltip("The quest's camera (the dome also follows any other game camera while that one renders).")]
        public Camera viewCamera;

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += Follow;
            LateUpdate();
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Follow;
        }

        private void LateUpdate()
        {
            if (viewCamera != null) transform.position = viewCamera.transform.position;
        }

        private void Follow(ScriptableRenderContext context, Camera camera)
        {
            if (camera == null || (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView)) return;
            transform.position = camera.transform.position;
        }
    }
}
