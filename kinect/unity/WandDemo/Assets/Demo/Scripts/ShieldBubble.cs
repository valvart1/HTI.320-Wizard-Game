using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// The "shield" spell: a translucent hexagon bubble around the player that pops up, glows and fades
    /// out over about two seconds. Create one with ShieldBubble.Create.
    /// </summary>
    public class ShieldBubble : MonoBehaviour
    {
        private const float GrowTime = 0.18f;
        private const float HoldTime = 0.5f;
        private const float Lifetime = 2.2f;

        private Material material;
        private Color color;
        private float radius;
        private float age;

        public static ShieldBubble Create(Vector3 center, float radius, Color color)
        {
            Material material = DemoArt.NewShieldMaterial();
            GameObject go = DemoArt.CreateMeshObject("Shield bubble", DemoArt.PrimitiveMesh(PrimitiveType.Sphere), material);
            go.transform.position = center;
            DemoArt.NoShadows(go.GetComponent<MeshRenderer>());

            var bubble = go.AddComponent<ShieldBubble>();
            bubble.material = material;
            bubble.color = color;
            bubble.radius = radius;
            bubble.Apply();
            return bubble;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= Lifetime)
            {
                Destroy(gameObject);
                return;
            }
            Apply();
        }

        private void Apply()
        {
            // Grow from 70 % with a small overshoot, then hold, then fade out.
            float grow = Mathf.Clamp01(age / GrowTime);
            float scale = Mathf.Lerp(0.7f, 1f, 1f - Mathf.Pow(1f - grow, 3f)) + Mathf.Sin(grow * Mathf.PI) * 0.05f;
            transform.localScale = Vector3.one * (radius * 2f * scale); // the sphere mesh has diameter 1
            transform.rotation = Quaternion.Euler(0f, age * 12f, 0f);   // the grid drifts slowly

            float brightness;
            if (age < GrowTime) brightness = Mathf.Lerp(0.5f, 1.8f, grow);         // bright pop
            else if (age < HoldTime) brightness = Mathf.Lerp(1.8f, 1.1f, (age - GrowTime) / (HoldTime - GrowTime));
            else brightness = 1.1f * Mathf.Pow(1f - (age - HoldTime) / (Lifetime - HoldTime), 1.3f);
            DemoArt.SetAdditiveColor(material, color, brightness * 0.8f);
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }
}
