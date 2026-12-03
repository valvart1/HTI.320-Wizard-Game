using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The shared effect toolbox. Each particle system here is one kind of particle for the whole scene
    /// (sparks, embers, smoke, ...): it sits in world space and never emits by itself. Spells call the
    /// methods below, which place individual particles with their own position, velocity, colour and size.
    /// That keeps a burst down to a few calls and one draw call per kind, and nothing is instantiated.
    /// Cards (glow quads) and spell lights are in <see cref="cards"/> and <see cref="lights"/>.
    /// </summary>
    public class FxLibrary : MonoBehaviour, IPrewarm
    {
        public static FxLibrary Instance { get; private set; }

        public ArenaAssets assets;
        public CardPool cards;
        public LightPool lights;
        public Camera viewCamera;

        [Header("Particle systems (world space, emitted from code)")]
        public ParticleSystem sparks;       // bright streaks, fall and bounce on the floor
        public ParticleSystem embers;       // small glowing dots that drift upward
        public ParticleSystem motes;        // soft dots without gravity
        public ParticleSystem fire;         // eroding fire puffs
        public ParticleSystem smoke;        // grey smoke, lit by the moonbeams
        public ParticleSystem dust;         // pale dust puffs near the floor
        public ParticleSystem soot;         // dark puffs (fizzle)
        public ParticleSystem debris;       // small solid chunks
        public ParticleSystem shards;       // glowing hexagons (shield)

        public SpellPalette Palette => assets.palette;

        private ParticleSystem.EmitParams emit;

        private void Awake()
        {
            Instance = this;
        }

        // ---------------------------------------------------------------- particles

        /// <summary>
        /// Emits 'count' particles of one kind. Position is jittered inside 'radius'; each velocity points
        /// along 'direction' within a cone of 'spreadDegrees' (180 = any direction) at a speed between
        /// minSpeed and maxSpeed. Size and lifetime vary by +/-30 %.
        /// </summary>
        public void Emit(ParticleSystem system, int count, Vector3 position, float radius, Vector3 direction,
                         float spreadDegrees, float minSpeed, float maxSpeed, Color color, float size, float life)
        {
            if (system == null || count <= 0) return;
            Quaternion aim = direction.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(direction) : Quaternion.identity;
            float cosLimit = Mathf.Cos(Mathf.Min(spreadDegrees, 180f) * Mathf.Deg2Rad);
            for (int i = 0; i < count; i++)
            {
                // Uniform direction inside the cone.
                float z = Mathf.Lerp(cosLimit, 1f, Random.value);
                float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
                float a = Random.value * Mathf.PI * 2f;
                Vector3 dir = aim * new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z);

                emit.position = position + Random.insideUnitSphere * radius;
                emit.velocity = dir * Mathf.Lerp(minSpeed, maxSpeed, Random.value);
                emit.startColor = color;
                emit.startSize = size * Random.Range(0.7f, 1.3f);
                emit.startLifetime = life * Random.Range(0.7f, 1.3f);
                emit.rotation = Random.Range(0f, 360f);
                system.Emit(emit, 1);
            }
        }

        public void Sparks(Vector3 position, Vector3 direction, float spreadDegrees, int count, Color color,
                           float minSpeed = 2f, float maxSpeed = 7f, float size = 0.035f, float life = 0.7f)
        {
            Emit(sparks, count, position, 0.03f, direction, spreadDegrees, minSpeed, maxSpeed, color, size, life);
        }

        public void Embers(Vector3 position, float radius, int count, Color color, float speed = 0.5f, float size = 0.03f, float life = 1.8f)
        {
            Emit(embers, count, position, radius, Vector3.up, 50f, speed * 0.4f, speed, color, size, life);
        }

        public void Motes(Vector3 position, float radius, Vector3 direction, float spreadDegrees, int count, Color color,
                          float speed = 0.3f, float size = 0.04f, float life = 1.5f)
        {
            Emit(motes, count, position, radius, direction, spreadDegrees, speed * 0.5f, speed, color, size, life);
        }

        public void Fire(Vector3 position, float radius, int count, Color color, float speed = 1.5f, float size = 0.8f, float life = 0.3f)
        {
            Emit(fire, count, position, radius, Vector3.up, 180f, speed * 0.3f, speed, color, size, life);
        }

        public void Smoke(Vector3 position, float radius, int count, float size = 0.7f, float life = 3f, float rise = 0.5f)
        {
            Emit(smoke, count, position, radius, Vector3.up, 25f, rise * 0.6f, rise, Color.white, size, life);
        }

        public void Dust(Vector3 position, float radius, Vector3 direction, float spreadDegrees, int count,
                         float speed = 1f, float size = 0.5f, float life = 1.2f)
        {
            Emit(dust, count, position, radius, direction, spreadDegrees, speed * 0.4f, speed, Color.white, size, life);
        }

        public void Soot(Vector3 position, float radius, int count, float size = 0.25f, float life = 0.9f)
        {
            Emit(soot, count, position, radius, Vector3.up, 60f, 0.1f, 0.5f, Color.white, size, life);
        }

        public void Debris(Vector3 position, Vector3 direction, float spreadDegrees, int count, Color color,
                           float minSpeed = 1.5f, float maxSpeed = 5f, float size = 0.06f, float life = 1.6f)
        {
            Emit(debris, count, position, 0.1f, direction, spreadDegrees, minSpeed, maxSpeed, color, size, life);
        }

        public void Shards(Vector3 position, float radius, Vector3 direction, float spreadDegrees, int count, Color color,
                           float speed = 1f, float size = 0.18f, float life = 0.8f)
        {
            Emit(shards, count, position, radius, direction, spreadDegrees, speed * 0.4f, speed, color, size, life);
        }

        // ---------------------------------------------------------------- cards and lights

        /// <summary>A glow disc that pops and fades, facing the camera.</summary>
        public void Glow(Vector3 position, Vector4 hdrColor, float startSize, float endSize, float life, bool unscaledTime = false)
        {
            CardSpec spec = CardSpec.Default;
            spec.texture = assets.glow;
            spec.position = position;
            spec.color = hdrColor;
            spec.startSize = startSize;
            spec.endSize = endSize;
            spec.life = life;
            spec.fadeIn = 0f;                   // a flash is there at once
            spec.unscaledTime = unscaledTime;
            cards.Spawn(spec);
        }

        /// <summary>A four-point star flare, facing the camera.</summary>
        public void Star(Vector3 position, Vector4 hdrColor, float startSize, float endSize, float life, float spin = 0f, bool unscaledTime = false)
        {
            CardSpec spec = CardSpec.Default;
            spec.texture = assets.star;
            spec.position = position;
            spec.color = hdrColor;
            spec.startSize = startSize;
            spec.endSize = endSize;
            spec.life = life;
            spec.spin = spin;
            spec.growPower = 3f;
            spec.fadeIn = 0f;
            spec.unscaledTime = unscaledTime;
            cards.Spawn(spec);
        }

        /// <summary>
        /// A horizontal streak of light through a point, like a lens flare line: the boldest way to say
        /// "flash" at a distance. Lengths in metres.
        /// </summary>
        public void Streak(Vector3 position, Vector4 hdrColor, float startLength, float endLength, float life, bool unscaledTime = false)
        {
            const float aspect = 9f;        // length / thickness
            CardSpec spec = CardSpec.Default;
            spec.texture = assets.streak;
            spec.position = position;
            spec.color = hdrColor;
            spec.aspect = aspect;
            spec.startSize = startLength / aspect;
            spec.endSize = endLength / aspect;
            spec.life = life;
            spec.growPower = 3f;
            spec.fadeIn = 0f;
            spec.unscaledTime = unscaledTime;
            cards.Spawn(spec);
        }

        /// <summary>An expanding ring lying on the floor. Radii are the ring's own radius in metres.</summary>
        public void FloorRing(Vector3 position, Vector4 hdrColor, float startRadius, float endRadius, float life, float delay = 0f)
        {
            CardSpec spec = CardSpec.Default;
            spec.texture = assets.ring;
            spec.position = new Vector3(position.x, 0.03f, position.z);
            spec.facing = CardFacing.Floor;
            spec.flat = true;
            spec.color = hdrColor;
            spec.startSize = startRadius / 0.42f;       // the ring sits at 0.42 of the texture
            spec.endSize = endRadius / 0.42f;
            spec.life = life;
            spec.delay = delay;
            spec.fadePower = 1.2f;
            cards.Spawn(spec);
        }

        /// <summary>An expanding ring facing the camera (shock rings in the air).</summary>
        public void AirRing(Vector3 position, Vector4 hdrColor, float startRadius, float endRadius, float life)
        {
            CardSpec spec = CardSpec.Default;
            spec.texture = assets.ring;
            spec.position = position;
            spec.color = hdrColor;
            spec.startSize = startRadius / 0.42f;
            spec.endSize = endRadius / 0.42f;
            spec.life = life;
            spec.growPower = 3f;
            cards.Spawn(spec);
        }

        // ---------------------------------------------------------------- prewarm

        public void PrewarmBegin()
        {
            // One of everything in front of the camera, so every effect material has drawn once before the first cast.
            Vector3 at = viewCamera.transform.position + viewCamera.transform.forward * 4f;
            Color c = new Color(1f, 1f, 1f, 0.02f);
            foreach (ParticleSystem system in new[] { sparks, embers, motes, fire, smoke, dust, soot, debris, shards })
                Emit(system, 2, at, 0.3f, Vector3.up, 180f, 0.1f, 0.2f, c, 0.1f, 0.2f);
            Vector4 faint = new Vector4(0.01f, 0.01f, 0.01f, 1f);
            Glow(at, faint, 0.3f, 0.3f, 0.1f);
            Star(at, faint, 0.3f, 0.3f, 0.1f);
            FloorRing(at, faint, 0.3f, 0.3f, 0.1f);
            Streak(at, faint, 0.3f, 0.3f, 0.1f);
            lights.Flash(at, Color.white, 0.01f, 2f, 0.1f);
        }

        public void PrewarmEnd()
        {
        }
    }
}
