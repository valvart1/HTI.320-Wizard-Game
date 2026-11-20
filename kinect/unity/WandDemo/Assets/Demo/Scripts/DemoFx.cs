using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// Small building blocks for the spell effects: glows, particle bursts and lines, all made in code.
    /// </summary>
    public static class DemoFx
    {
        /// <summary>A camera-facing glowing dot. Destroying its GameObject also frees its material.</summary>
        public static Billboard CreateGlow(string name, Transform parent, Color color, float size, float brightness = 1f)
        {
            var go = DemoArt.CreateMeshObject(name, DemoArt.PrimitiveMesh(PrimitiveType.Quad), null, parent);
            Material material = DemoArt.NewAdditive(DemoArt.SoftDot, name);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            DemoArt.NoShadows(renderer);
            var glow = go.AddComponent<Billboard>();
            glow.Init(material, color, size, brightness);
            return glow;
        }

        /// <summary>
        /// A one-shot burst of particles that removes itself when done.
        /// smoke = alpha-blended grey puffs that grow; otherwise additive sparks that shrink.
        /// gravity &lt; 0 makes particles rise.
        /// </summary>
        public static ParticleSystem Burst(Vector3 position, Color color, int count, float speed, float size,
                                           float lifetime, float gravity = 0f, bool smoke = false)
        {
            var go = new GameObject(smoke ? "Puff" : "Burst");
            go.SetActive(false); // configure first; the system starts playing when activated
            go.transform.position = position;
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.5f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.25f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(10, count);
            main.stopAction = ParticleSystemStopAction.Destroy;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = smoke ? 0.06f : 0.03f;

            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 100f;  // no hard speed limit, only drag:
            limit.dampen = 0f;
            limit.drag = smoke ? 3f : 1.5f; // sparks slow down instead of flying off forever
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;

            FadeOverLifetime(ps);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, smoke
                ? AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f)
                : AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            SetUpRenderer(go, smoke ? DemoArt.Smoke : DemoArt.AdditiveDot);
            go.SetActive(true);
            return ps;
        }

        /// <summary>
        /// A looping particle emitter (sparkles around a levitating target, dust in the air).
        /// Stop it with ps.Stop(); it removes itself once its particles are gone if destroyWhenStopped.
        /// </summary>
        public static ParticleSystem Emitter(string name, Transform parent, Vector3 localPosition, Color color,
                                             float rate, float lifetime, float speed, float size,
                                             ParticleSystemShapeType shapeType, Vector3 shapeScale,
                                             float gravity, bool destroyWhenStopped)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 5f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.5f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.2f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.CeilToInt(rate * lifetime) + 20;
            main.stopAction = destroyWhenStopped ? ParticleSystemStopAction.Destroy : ParticleSystemStopAction.None;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = shapeType;
            shape.scale = shapeScale;
            shape.radius = 0.5f;

            FadeOverLifetime(ps);
            SetUpRenderer(go, DemoArt.AdditiveDot);
            go.SetActive(true);
            return ps;
        }

        /// <summary>A line using the soft additive line material, colored by its vertex colors.</summary>
        public static LineRenderer CreateLine(string name, Transform parent, float width, Color color, bool worldSpace = true)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = DemoArt.AdditiveLine;
            line.useWorldSpace = worldSpace;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            line.widthMultiplier = width;
            line.startColor = color;
            line.endColor = color;
            line.positionCount = 0;
            DemoArt.NoShadows(line);
            return line;
        }

        /// <summary>
        /// Makes a line a closed horizontal circle around center (world space). The line faces the camera, so
        /// keep center at least half the line width above the floor or the floor hides half of it.
        /// </summary>
        public static void SetFlatCircle(LineRenderer line, Vector3 center, float radius, int segments)
        {
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = segments;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
        }

        /// <summary>Same color, alpha going from 1 to 0.</summary>
        public static Gradient FadeGradient(Color color)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        private static void FadeOverLifetime(ParticleSystem ps)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0f, 1f) });
            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);
        }

        private static void SetUpRenderer(GameObject go, Material material)
        {
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            DemoArt.NoShadows(renderer);
        }
    }
}
