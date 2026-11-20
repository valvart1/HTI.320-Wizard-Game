using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WandArena
{
    /// <summary>
    /// The polished floor's mirror image. A second camera stands at the main camera's position mirrored
    /// through the floor (y -> -y) and renders the room into a small HDR texture before the main camera
    /// draws. The Arena/FloorReflection overlay then adds that texture to the floor.
    ///
    /// The mirrored camera is an ordinary (rigid) camera, so no flipped culling or oblique projection is
    /// needed; the price is that its image is flipped horizontally, which the shader undoes (_FlipU).
    /// It renders only the Architecture, Props and FX layers, without shadows, post-processing or depth
    /// texture (effect shaders skip their depth fade while _ArenaReflectionPass is 1).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(100)]    // after CameraFeedback (50) and WandRig (70) have moved the camera
    public class PlanarReflection : MonoBehaviour
    {
        public Camera mainCamera;
        public float floorHeight;

        private Camera reflectionCamera;
        private RenderTexture texture;
        private int frame;

        private static readonly int ReflectionTex = Shader.PropertyToID("_ArenaReflectionTex");
        private static readonly int ReflectionPass = Shader.PropertyToID("_ArenaReflectionPass");
        private static readonly int ReflectionOn = Shader.PropertyToID("_ArenaReflectionOn");

        private void Awake()
        {
            reflectionCamera = GetComponent<Camera>();
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            RenderPipelineManager.endCameraRendering += OnEndCamera;
            QualityLadder.LevelChanged += OnQualityChanged;
            CreateTexture();
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            RenderPipelineManager.endCameraRendering -= OnEndCamera;
            QualityLadder.LevelChanged -= OnQualityChanged;
            Shader.SetGlobalFloat(ReflectionOn, 0f);
            Shader.SetGlobalFloat(ReflectionPass, 0f);
            ReleaseTexture();
        }

        private void OnQualityChanged(int level)
        {
            CreateTexture();
        }

        private void CreateTexture()
        {
            ReleaseTexture();
            bool on = QualityLadder.ReflectionEnabled;
            reflectionCamera.enabled = on;
            Shader.SetGlobalFloat(ReflectionOn, on ? 1f : 0f);
            if (!on) return;

            int divisor = QualityLadder.ReflectionDivisor;
            int width = Mathf.Max(64, Screen.width / divisor), height = Mathf.Max(64, Screen.height / divisor);
            texture = new RenderTexture(width, height, 16, RenderTextureFormat.DefaultHDR)
            {
                name = "ArenaReflection",
                useMipMap = true,            // the floor shader blurs by reading smaller mips
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1,
            };
            texture.Create();
            reflectionCamera.targetTexture = texture;
            Shader.SetGlobalTexture(ReflectionTex, texture);
        }

        private void ReleaseTexture()
        {
            if (texture == null) return;
            reflectionCamera.targetTexture = null;
            texture.Release();
            Destroy(texture);
            texture = null;
        }

        private void LateUpdate()
        {
            if (texture == null) return;
            if (texture.width != Mathf.Max(64, Screen.width / QualityLadder.ReflectionDivisor)) CreateTexture();   // window resized

            // On lower quality levels the mirror only updates every second frame.
            frame++;
            reflectionCamera.enabled = frame % QualityLadder.ReflectionFrameInterval == 0;

            // Mirror the main camera through the floor plane. Runs after CameraFeedback (execution order).
            Transform main = mainCamera.transform;
            Vector3 position = main.position, forward = main.forward, up = main.up;
            position.y = 2f * floorHeight - position.y;
            forward.y = -forward.y;
            up.y = -up.y;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, up));
            reflectionCamera.fieldOfView = mainCamera.fieldOfView;
            reflectionCamera.aspect = mainCamera.aspect;
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == reflectionCamera) Shader.SetGlobalFloat(ReflectionPass, 1f);
        }

        private void OnEndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == reflectionCamera) Shader.SetGlobalFloat(ReflectionPass, 0f);
        }
    }
}
