using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The atmosphere's side of the quality ladder (see QualityLadder):
    ///   level 5+  half the light-shaft slices (each twice as strong) and half the dust motes
    ///   level 6   the planar reflection is off, so the floor reflects the environment cubemap instead
    /// </summary>
    public class AtmosphereQuality : MonoBehaviour
    {
        public MeshFilter shafts;
        public Mesh shaftsFull, shaftsHalf;     // all the depth slices, and every second one
        public Renderer shaftRenderer;
        public ParticleSystem dust;
        public Renderer floor;

        private Material shaftMaterial, floorMaterial;
        private float shaftIntensity, shaftSpacing;
        private int dustCount;

        private static readonly int Intensity = Shader.PropertyToID("_Intensity");
        private static readonly int SliceSpacing = Shader.PropertyToID("_SliceSpacing");
        private static readonly int EnvironmentReflections = Shader.PropertyToID("_EnvironmentReflections");

        private void Awake()
        {
            shaftMaterial = shaftRenderer.material;     // our own copies: the assets stay untouched
            floorMaterial = floor.material;
            shaftIntensity = shaftMaterial.GetFloat(Intensity);
            shaftSpacing = shaftMaterial.GetFloat(SliceSpacing);
            dustCount = dust.main.maxParticles;
            QualityLadder.LevelChanged += Apply;
            Apply(QualityLadder.Level);
        }

        private void OnDestroy()
        {
            QualityLadder.LevelChanged -= Apply;
        }

        private void Apply(int level)
        {
            bool half = QualityLadder.HalfAtmosphere;
            shafts.sharedMesh = half ? shaftsHalf : shaftsFull;
            shaftMaterial.SetFloat(Intensity, shaftIntensity * (half ? 2f : 1f));
            shaftMaterial.SetFloat(SliceSpacing, shaftSpacing * (half ? 2f : 1f));
            ParticleSystem.MainModule main = dust.main;
            main.maxParticles = half ? dustCount / 2 : dustCount;

            bool mirror = QualityLadder.ReflectionEnabled;
            floorMaterial.SetFloat(EnvironmentReflections, mirror ? 0f : 1f);
            if (mirror) floorMaterial.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            else floorMaterial.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        }
    }
}
