using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandArena;
using WandQuest;
using A = QuestLevelLightAssets;
using L = QuestLevelLayout;

// The small parts the rooms' light is put together from, and the guard that removes what the room builder
// used to make itself. Every room object stands at the origin, so the positions given here are world positions.
public static partial class QuestLevelLighting
{
    // ------------------------------------------------------------------ lights

    /// <summary>A warm point light that flickers (FlickerLight): dark until the lantern is lit.</summary>
    private static Light Fire(string name, Transform room, Vector3 position, float intensity, float range)
    {
        return ArenaSceneBuilder.PointLight(name, room, position, A.Fire, intensity, range);
    }

    /// <summary>A light that is always on: moonlight scattered from a beam, the glow in the pit, the crystal's lights.</summary>
    private static Light Steady(string name, Transform room, Vector3 position, int color, float intensity, float range)
    {
        return ArenaSceneBuilder.PointLight(name, room, position, color, intensity, range, 0f);
    }

    /// <summary>
    /// The lights and glows of a room's wall torches (their brackets and flames are in the room's meshes).
    /// The first 'ownLights' torches get a light each; the others share one, halfway between them and pulled
    /// to the middle of the way. A point light costs wherever it reaches on screen, a halo costs next to nothing.
    /// </summary>
    private static void TorchLights(Transform room, L.Torch[] torches, float intensity, float range, Vector2 wash, int ownLights)
    {
        Vector3 shared = Vector3.zero;
        int sharing = 0;
        for (int i = 0; i < torches.Length; i++)
        {
            L.Torch torch = torches[i];
            // Half a metre out of the wall: closer, the stone beside the flame burns out to white.
            Vector3 lamp = torch.flame + torch.outOfWall * 0.45f + Vector3.up * 0.25f;
            if (i < ownLights) Fire("TorchLight", room, lamp, intensity, range);
            else { shared += lamp; sharing++; }
            Halo("TorchHalo", room, torch.flame + Vector3.up * 0.22f, 1.3f);
            if (wash.x <= 0f) continue;
            // The fire's light on the flat wall behind it (not on round pillars: the card would stick out).
            Vector3 onWall = torch.flame - torch.outOfWall * 0.27f + Vector3.up * 0.35f;
            warmGlows.Add(Sheet("TorchWash", room, onWall, Quaternion.LookRotation(-torch.outOfWall), wash, "M_QLightWash"));
        }
        if (sharing == 0) return;
        shared /= sharing;
        Fire("TorchLightShared", room, new Vector3(shared.x * 0.3f, shared.y + 0.4f, shared.z), intensity, range * 1.2f);
    }

    // ------------------------------------------------------------------ cards

    /// <summary>
    /// A card with one of the light materials (M_QLight*): standing (a unit quad facing -z, turned by
    /// 'rotation') or lying flat, facing up. Cards are not mirrored, cast no shadow and receive none.
    /// </summary>
    private static MeshRenderer Sheet(string name, Transform room, Vector3 position, Quaternion rotation, Vector2 size, string material,
                                      bool lying = false)
    {
        return ArenaSceneBuilder.Card(name, room, position, rotation, size, A.Load(material), ArenaLayers.FXNoReflect, lying);
    }

    /// <summary>Keeps a card turned toward the camera (QuestBillboards).</summary>
    private static MeshRenderer Billboard(MeshRenderer card)
    {
        billboards.Add(card.transform);
        return card;
    }

    /// <summary>
    /// A warm glow around a flame. It follows the flames' brightness (RoomReactions.warmGlows) and keeps
    /// facing the camera. A strong one stacks a small bright core on the wide glow.
    /// </summary>
    private static void Halo(string name, Transform room, Vector3 at, float size, bool strong = false, string material = "M_QLightHalo")
    {
        warmGlows.Add(Billboard(Sheet(name, room, at, Quaternion.identity, new Vector2(size, size), material)));
        if (strong) warmGlows.Add(Billboard(Sheet(name + "Core", room, at, Quaternion.identity, new Vector2(size * 0.45f, size * 0.45f), "M_QLightHalo")));
    }

    // ------------------------------------------------------------------ painted shadows

    /// <summary>
    /// The shadow a pillar would throw away from a lamp, painted with two cards (M_QLightShadow*, which only
    /// darken what is behind them): a wedge on the floor from the pillar's foot to the side wall at x =
    /// wallX, and a band 'heightOnWall' up that wall where the shadow lands.
    /// </summary>
    private static void PillarShadow(Transform room, Vector3 lamp, Vector3 pillar, float wallX, float heightOnWall)
    {
        Vector3 away = pillar - lamp;
        away.y = 0f;
        float toPillar = away.magnitude;
        away /= toPillar;
        // The shadow widens with the distance from the lamp: as wide as the pillar's plinth at its foot.
        const float plinth = 1.15f;
        float reach = (wallX - pillar.x) / away.x;                      // metres from the pillar to the wall along the shadow
        Vector3 onWall = pillar + away * reach;
        float widthAtWall = plinth * (toPillar + reach) / toPillar;
        Sheet("PillarShadow", room, pillar + away * (reach * 0.5f) + Vector3.up * 0.02f, Quaternion.LookRotation(away),
              new Vector2(widthAtWall, reach), "M_QLightShadowWedge", true).gameObject.layer = ArenaLayers.FloorDecal;
        // On the wall the band is wider, because the light meets the wall at a slant. It ends at the hall's end wall.
        float half = widthAtWall / Mathf.Max(Mathf.Abs(away.x), 0.35f) * 0.5f;
        float z0 = onWall.z - half, z1 = Mathf.Min(onWall.z + half, L.HallEndZ - 0.05f);
        Sheet("PillarShadowOnWall", room, new Vector3(wallX, heightOnWall * 0.5f, (z0 + z1) * 0.5f), Quaternion.LookRotation(Vector3.right * Mathf.Sign(wallX)),
              new Vector2(z1 - z0, heightOnWall), "M_QLightShadowBand");
    }

    /// <summary>A soft round shadow on the floor under something that stands in a lamp's light.</summary>
    private static void GroundShadow(Transform room, Vector3 at, float size)
    {
        Sheet("GroundShadow", room, new Vector3(at.x, 0.02f, at.z), Quaternion.identity, new Vector2(size, size), "M_QLightShadowRound", true)
            .gameObject.layer = ArenaLayers.FloorDecal;
    }

    // ------------------------------------------------------------------ moonbeams

    /// <summary>The cookie coordinate v of a pool's middle is where its beam's axis meets the floor.</summary>
    private static Vector3 BeamFoot(Vector4 pool)
    {
        return new Vector3(pool.x, 0f, pool.y / Mathf.Sin(A.MoonElevation * Mathf.Deg2Rad));
    }

    /// <summary>Turns a card or a box so its y axis runs up the moonbeam and its x axis across the temple.</summary>
    private static Quaternion AlongBeam => Quaternion.LookRotation(Vector3.Cross(Vector3.right, -A.MoonDirection), -A.MoonDirection);

    /// <summary>
    /// A slice of moonbeam: one haze sheet through the beam's axis, from the floor up to 'length'. Only the
    /// lowest metres of a beam are ever in the picture, so the sheet is short.
    /// </summary>
    private static void Shaft(Transform room, Vector4 pool, float width, float length, string material)
    {
        Vector3 centre = BeamFoot(pool) - A.MoonDirection * (length * 0.5f);
        Sheet("MoonShaft", room, centre, AlongBeam, new Vector2(width, length), material);
    }

    /// <summary>Dust inside a moonbeam: a box around the beam's lowest metres.</summary>
    private static void BeamDust(Transform room, Vector4 pool, float width, float length, float depth, int count, float brightness)
    {
        Vector3 centre = BeamFoot(pool) - A.MoonDirection * (length * 0.5f);
        Dust("BeamDust", room, centre, AlongBeam, new Vector3(width, length, depth), count, ArenaEditorUtil.Hex(0xC8DAFF) * brightness, 0.01f, 0.028f);
    }

    // ------------------------------------------------------------------ particles (never prewarmed: see the class comment)

    private static ParticleSystem Particles(string name, Transform room, Vector3 position, Quaternion rotation, string material, int count,
                                            float lifeMin, float lifeMax, float sizeMin, float sizeMax, Color color)
    {
        GameObject go = ArenaSceneBuilder.Child(name, room, position, ArenaLayers.FXNoReflect);
        go.transform.rotation = rotation;
        var system = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = system.main;
        main.loop = true;
        main.prewarm = false;
        main.duration = 10f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = color;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = count;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = count / ((lifeMin + lifeMax) * 0.5f);       // about 'count' alive
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = A.Load(material);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return system;
    }

    /// <summary>Slow dust motes in a box. Additive, so only put them where light falls: inside a beam, near fire.</summary>
    private static void Dust(string name, Transform room, Vector3 centre, Quaternion rotation, Vector3 box, int count, Color color,
                             float sizeMin = 0.012f, float sizeMax = 0.035f)
    {
        ParticleSystem system = Particles(name, room, centre, rotation, "M_QLightDust", count, 12f, 20f, sizeMin, sizeMax, color);
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = box;
        ParticleSystem.NoiseModule noise = system.noise;
        noise.enabled = true;
        noise.strength = 0.06f;
        noise.frequency = 0.25f;
        noise.scrollSpeed = 0.05f;
        ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.02f, 0.03f);
        velocity.y = new ParticleSystem.MinMaxCurve(-0.015f, 0.01f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);
        ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
        fade.enabled = true;
        fade.color = ArenaSceneBuilder.Fade(0.15f, 0.85f);
    }

    /// <summary>A few big, faint, slowly turning puffs of mist in a box (as the arena's ground mist, with its own material).</summary>
    private static void Mist(string name, Transform room, Vector3 centre, Vector3 box, int count, float sizeMin = 3.5f, float sizeMax = 5.5f,
                             string material = "M_QLightMist")
    {
        ParticleSystem system = Particles(name, room, centre, Quaternion.identity, material, count, 18f, 26f, sizeMin, sizeMax, Color.white);
        ParticleSystem.MainModule main = system.main;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = box;
        ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.07f, 0.07f);
        velocity.y = new ParticleSystem.MinMaxCurve(0f, 0.03f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);
        ParticleSystem.RotationOverLifetimeModule turn = system.rotationOverLifetime;
        turn.enabled = true;
        turn.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
        fade.enabled = true;
        fade.color = ArenaSceneBuilder.Fade(0.25f, 0.75f);
        // The arena's smoke atlas holds four puffs: each particle keeps one of them.
        ParticleSystem.TextureSheetAnimationModule sheet = system.textureSheetAnimation;
        sheet.enabled = true;
        sheet.numTilesX = 2;
        sheet.numTilesY = 2;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
    }

    /// <summary>Sparks that rise from a fire and die. They are dark until the lantern is lit, like the flames.</summary>
    private static void Embers(string name, Transform room, Vector3 at, int count)
    {
        ParticleSystem system = Particles(name, room, at, Quaternion.Euler(-90f, 0f, 0f), "M_QLightEmber", count, 1.6f, 3.4f, 0.012f, 0.03f, Color.white);
        ParticleSystem.MainModule main = system.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
        main.gravityModifier = -0.02f;                 // hot air: they keep rising
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 14f;
        shape.radius = 0.22f;
        ParticleSystem.NoiseModule noise = system.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 0.6f;
        noise.scrollSpeed = 0.3f;
        ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
        fade.enabled = true;
        fade.color = ArenaSceneBuilder.Fade(0.05f, 0.4f);
        ParticleSystem.SizeOverLifetimeModule shrink = system.sizeOverLifetime;
        shrink.enabled = true;
        shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
        warmGlows.Add(system.GetComponent<ParticleSystemRenderer>());
    }

    /// <summary>
    /// Grit that trickles off an edge and falls into the pit: a line 'width' metres long, across the way or
    /// turned by 'yaw' degrees. The grains are drawn bigger than grit is (3 to 6 cm): at 720p anything
    /// smaller is less than a pixel a few metres away.
    /// </summary>
    private static void Trickle(string name, Transform room, Vector3 at, float width, int count, float yaw = 0f)
    {
        ParticleSystem system = Particles(name, room, at, Quaternion.Euler(0f, yaw, 0f), "M_QLightDust", count, 2.4f, 3.6f, 0.03f, 0.06f,
                                          new Color(0.42f, 0.36f, 0.3f));
        ParticleSystem.MainModule main = system.main;
        main.gravityModifier = 0.06f;                  // falling through still air, not dropping like a stone
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(width, 0.02f, 0.06f);
        ParticleSystem.NoiseModule noise = system.noise;
        noise.enabled = true;
        noise.strength = 0.03f;
        noise.frequency = 0.5f;
        ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
        fade.enabled = true;
        fade.color = ArenaSceneBuilder.Fade(0.1f, 0.5f);
    }

    // ------------------------------------------------------------------ the guard

    // Glow cards the room builder used to make itself, by material name.
    private static readonly HashSet<string> LegacyCards = new HashSet<string> { "M_FxHalo", "M_FxWash", "M_QShaft", "M_QShaftFaint" };

    /// <summary>
    /// Light and air are made here and nowhere else. Should the room builder still make some of its own
    /// (every light, every particle system and the old halo, wash and shaft cards under a room), this removes
    /// them, so nothing is lit twice, and says so in the build log: the number should be 0.
    /// </summary>
    private static void RemoveLegacy(QuestLevel level)
    {
        int lights = 0, particles = 0, cards = 0;
        foreach (GameObject room in level.rooms)
        {
            foreach (Light light in room.GetComponentsInChildren<Light>(true))
            {
                lights++;
                // In this order: the URP data component needs its Light, so it has to go first.
                Remove(light.gameObject, light.GetComponent<FlickerLight>(), light.GetComponent<UniversalAdditionalLightData>(), light);
            }
            foreach (ParticleSystem system in room.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system == null) continue;       // a sub-emitter that went with its parent
                particles++;
                Object.DestroyImmediate(system.gameObject);
            }
            foreach (MeshRenderer card in room.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (card.sharedMaterial == null || !LegacyCards.Contains(card.sharedMaterial.name)) continue;
                cards++;
                Remove(card.gameObject, card, card.GetComponent<MeshFilter>());
            }
        }
        warmGlows.RemoveAll(glow => glow == null);
        billboards.RemoveAll(card => card == null);
        Debug.Log("[QuestLevelLighting] Removed " + (lights + particles + cards) + " leftover legacy lights and glows made by the room builder (" +
                  lights + " lights, " + particles + " particle systems, " + cards + " glow cards).");
    }

    /// <summary>Destroys the object if it is nothing but these components, otherwise only the components (in the order given).</summary>
    private static void Remove(GameObject go, params Component[] parts)
    {
        bool onlyThis = go.transform.childCount == 0;
        foreach (Component component in go.GetComponents<Component>())
            if (!(component is Transform) && System.Array.IndexOf(parts, component) < 0) onlyThis = false;
        if (onlyThis) { Object.DestroyImmediate(go); return; }
        foreach (Component part in parts)
            if (part != null) Object.DestroyImmediate(part);
    }
}
