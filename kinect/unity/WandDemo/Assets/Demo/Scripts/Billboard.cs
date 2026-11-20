using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// A glowing soft dot: a quad with its own additive material that always faces the camera.
    /// Used for the wand tip glow, the bolt's core and flashes. Create one with DemoFx.CreateGlow.
    /// </summary>
    public class Billboard : MonoBehaviour
    {
        private Material material;
        private Color color = Color.white;
        private float brightness = 1f;

        /// <summary>Glow color.</summary>
        public Color Color
        {
            get { return color; }
            set { color = value; Apply(); }
        }

        /// <summary>0 = invisible, 1 = normal, up to 2 = over-bright.</summary>
        public float Brightness
        {
            get { return brightness; }
            set { brightness = value; Apply(); }
        }

        /// <summary>Diameter in meters.</summary>
        public float Size
        {
            get { return transform.localScale.x; }
            set { transform.localScale = new Vector3(value, value, value); }
        }

        public void Init(Material ownMaterial, Color glowColor, float size, float glowBrightness)
        {
            material = ownMaterial;
            color = glowColor;
            brightness = glowBrightness;
            Size = size;
            Apply();
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
        }

        private void Apply()
        {
            if (material != null) DemoArt.SetAdditiveColor(material, color, brightness);
        }
    }
}
