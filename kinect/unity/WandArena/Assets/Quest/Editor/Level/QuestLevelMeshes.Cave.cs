using UnityEngine;
using L = QuestLevelLayout;

// Room7_Cave (QUEST-SPEC-ACTS-2-3.md 5.5, 5.6, 8.3): the dragon's lair in the cliff above the yard. Black rock all
// round, 14 m wide and 10 m high, an opening 4 m across in the roof above the final crystal; the crystal itself, huge
// and dark, on a mound of broken rock; the bones and broken weapons of those who came before (no blood), and the
// dragon's bed of scorched stone where it slept.
public static partial class QuestLevelMeshes
{
    private static void CaveMeshes()
    {
        Save(CaveRock());
        Save(CaveMound());
        Save(FinalCrystalMesh());
        Save(CaveBones());
        Save(CaveWeapons());
        Save(CaveEmberBed());
        Save(CaveHoard());
    }

    /// <summary>The cave's half width at a height above its floor (a rough vault, widest a third of the way up).</summary>
    private static float CaveHalfAt(float up, float z)
    {
        float t = Mathf.Clamp01(up / L.CaveHeight);
        float shape = t < 0.3f ? Mathf.Lerp(0.86f, 1f, Mathf.Sin(t / 0.3f * Mathf.PI * 0.5f)) : Mathf.Sqrt(Mathf.Max(0f, 1f - (t - 0.3f) * (t - 0.3f) / 0.49f * 0.94f));
        float ends = Mathf.Lerp(0.82f, 1f, Smooth(L.CaveFrontZ - 0.5f, L.CaveFrontZ + 3f, z)) * Mathf.Lerp(1f, 0.8f, Smooth(L.CaveBackZ - 4f, L.CaveBackZ, z));
        return L.CaveHalfWidth * Mathf.Clamp(shape, 0.25f, 1f) * ends;
    }

    private static float CaveRough(Vector3 p) => (QuestSurface.Fbm(p * 0.45f, 4, 91) - 0.5f) * 1.6f + (QuestSurface.Fbm(p * 1.4f, 2, 93) - 0.5f) * 0.35f;

    private static bool InRoofOpening(Vector3 p) => new Vector2(p.x - L.FinalCrystal.x, p.z - L.FinalCrystal.z).magnitude < L.RoofOpeningRadius;

    /// <summary>
    /// The cave's shell (M_QRock painted near black): the floor, the walls and the vault as one rough surface swept
    /// along z, the back wall, the front wall with the mouth's opening, and the roof's opening with a short chimney
    /// of rock above it (the sky shows through it; DawnSky lies in it). Submesh 0 M_QRock.
    /// </summary>
    private static Mesh CaveRock()
    {
        var s = new QuestSurface { UvScale = 2.6f };
        Color rock = new Color(0.5f, 0.52f, 0.6f);
        s.Paint = p =>
        {
            float up = Smooth(L.CaveFloor + 1f, L.CaveFloor + L.CaveHeight, p.y);
            float soot = 0.7f + 0.3f * QuestSurface.Noise(p * 1.3f, 95);
            float nearEmber = 1f - Smooth(1.5f, 5f, Vector3.Distance(p, L.CaveEmber));
            // Scorch: the rock round the dragon's bed is burnt black in tongues licking up the wall.
            float scorch = nearEmber * Mathf.Clamp01(0.4f + QuestSurface.Fbm(new Vector3(p.x * 0.9f, p.y * 0.35f, p.z * 0.9f), 3, 96));
            soot *= 1f - 0.55f * scorch;
            Color tint = Color.Lerp(rock, new Color(0.6f, 0.42f, 0.36f), nearEmber * 0.35f);
            // Polish, 22 Nov: a lighter rock (was 0.62 .. 0.26), so the moon's shaft, the embers and the dawn show the cave's shape.
            return QuestMeshKit.Tone(tint, Mathf.Lerp(0.95f, 0.5f, up) * soot, Mathf.Lerp(0.55f, 0.95f, Smooth(L.CaveFloor, L.CaveFloor + 1.2f, p.y)));
        };
        float z0 = L.CaveFrontZ - 0.4f, z1 = L.CaveBackZ;
        // The vault: u from the left foot over the top to the right foot, v along z; its front looks inward.
        const int around = 36, along = 30;
        Vector3 Shell(float u, float v)
        {
            float z = Mathf.Lerp(z0, z1, v);
            float a = Mathf.Lerp(-Mathf.PI * 0.5f, Mathf.PI * 0.5f, u);
            float up = L.CaveHeight * Mathf.Cos(a);
            float half = CaveHalfAt(up, z);
            var p = new Vector3(L.CaveX + Mathf.Sin(a) * half, L.CaveFloor + up - 0.1f, z);
            Vector3 inward = new Vector3(L.CaveX - p.x, L.CaveFloor + 3f - p.y, 0f).normalized;
            return p - inward * CaveRough(p);
        }
        s.Grid(around, along, (u, v) => Shell(1f - u, v), InRoofOpening);
        // The floor: uneven rock, laid out from above, lower toward the walls.
        s.GridFromAbove(28, 30, (u, v) =>
        {
            float x = Mathf.Lerp(L.CaveX - L.CaveHalfWidth, L.CaveX + L.CaveHalfWidth, u), z = Mathf.Lerp(z0, z1, v);
            var p = new Vector3(x, 0f, z);
            float edge = Smooth(L.CaveHalfWidth - 2.5f, L.CaveHalfWidth, Mathf.Abs(x - L.CaveX));
            float y = L.CaveFloor - 0.05f + (QuestSurface.Fbm(p * 0.7f, 3, 97) - 0.5f) * 0.18f * Smooth(1.2f, 2.5f, Mathf.Abs(x - L.CaveX)) - edge * 0.3f;
            return new Vector3(x, y, z);
        });
        // The back wall and the front wall (with the mouth's opening), both filling the vault's section.
        foreach ((float z, bool front) in new[] { (z1, false), (z0 + 0.05f, true) })
        {
            s.Grid(24, 20, (u, v) =>
            {
                float up = v * (L.CaveHeight + 0.4f);
                float half = CaveHalfAt(up, z) + 0.6f;
                float x = front ? Mathf.Lerp(L.CaveX + half, L.CaveX - half, u) : Mathf.Lerp(L.CaveX - half, L.CaveX + half, u);
                var p = new Vector3(x, L.CaveFloor - 0.2f + up, z);
                return p + new Vector3(0f, 0f, (front ? 1f : -1f) * -CaveRough(p) * 0.6f);
            }, c => front && InMouth(c.x, c.y, -0.05f));
        }
        // The chimney over the roof's opening: a rough tube up to where the sky card lies.
        float top = L.CaveFloor + L.CaveHeight;
        s.Grid(20, 4, (u, v) =>
        {
            float a = -u * Mathf.PI * 2f;
            float r = L.RoofOpeningRadius * Mathf.Lerp(1.05f, 0.9f, v);
            var p = new Vector3(L.FinalCrystal.x + Mathf.Cos(a) * r, top - 1.2f + v * 3.4f, L.FinalCrystal.z + Mathf.Sin(a) * r);
            Vector3 outward = new Vector3(p.x - L.FinalCrystal.x, 0f, p.z - L.FinalCrystal.z).normalized;
            return p + outward * (QuestSurface.Fbm(p * 1.2f, 2, 99) - 0.5f) * 0.4f;
        });
        return s.ToMesh("QCaveRock");
    }

    /// <summary>The crystal's mound (M_QRock): a low heap of broken black rock, flat on top where the crystal stands.</summary>
    private static Mesh CaveMound()
    {
        var b = new QuestPaintBuilder { UvScale = 1.1f };
        var s = new QuestSurface { UvScale = 1.1f };
        Vector3 c = L.FinalCrystal;
        Color rock = new Color(0.46f, 0.48f, 0.56f);
        s.Paint = p => QuestMeshKit.Tone(rock, 0.5f + 0.16f * QuestSurface.Noise(p * 2.5f, 101), Mathf.Lerp(0.5f, 1f, Mathf.Clamp01((p.y - L.CaveFloor) / 0.4f)));
        const float radius = 2.4f;
        s.GridFromAbove(22, 22, (u, v) =>
        {
            float x = Mathf.Lerp(c.x - radius, c.x + radius, u), z = Mathf.Lerp(c.z - radius, c.z + radius, v);
            float d = new Vector2(x - c.x, z - c.z).magnitude / radius;
            float t = Mathf.Clamp01((d - 0.3f) / 0.7f);
            float h = L.MoundHeight * (1f - t * t * (3f - 2f * t)) + (QuestSurface.Fbm(new Vector3(x, 0f, z) * 2.2f, 3, 103) - 0.5f) * 0.18f * Smooth(0.3f, 0.6f, d);
            return new Vector3(x, L.CaveFloor - 0.06f + Mathf.Max(0f, h), z);
        });
        return s.ToMesh("QCaveMound");
    }

    /// <summary>
    /// The final crystal (the FinalCrystal target's visual; M_QFinalCrystal): a huge dark spire leaning a little, with
    /// a ring of smaller ones round its foot, built round the target's origin on the mound's top. The crystal contract
    /// of QuestMeshKit.Crystal (uv.y = height / the cluster's height, colour r per facet) holds, for FX's shader.
    /// </summary>
    private static Mesh FinalCrystalMesh()
    {
        var b = new QuestPaintBuilder();
        var random = new System.Random(107);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float hs = L.MoundHeight + L.FinalCrystalHeight;
        var foot = new Vector3(0f, L.MoundHeight - 0.1f, 0f);
        QuestMeshKit.Crystal(b, foot, new Vector3(0.06f, 1f, 0.04f), 0.62f, L.FinalCrystalHeight, random, hs, true);
        for (int i = 0; i < 9; i++)
        {
            float a = i * Mathf.PI * 2f / 9f + Rand(-0.25f, 0.25f), d = Rand(0.45f, 0.95f);
            Vector3 at = foot + new Vector3(Mathf.Sin(a) * d, -0.05f, Mathf.Cos(a) * d);
            Vector3 axis = new Vector3(Mathf.Sin(a) * Rand(0.35f, 0.8f), 1f, Mathf.Cos(a) * Rand(0.35f, 0.8f));
            QuestMeshKit.Crystal(b, at, axis, Rand(0.14f, 0.3f), Rand(0.7f, 1.9f), random, hs, i % 2 == 0);
        }
        return b.ToPaintedMesh("QFinalCrystal");
    }

    /// <summary>
    /// Old bones of those who came before (M_QBone: old ivory; URP Lit, so the material is their colour): the great
    /// ribcage of some beast on its side by the right wall with its horned skull a little way off, long bones with
    /// their knuckled ends, and three human skulls, scattered round the walls and half sunk in the grit. Polish of
    /// 22 Nov: flattened, curved ribs and knuckled bones (they read as "sausages" before), the beast's skull added.
    /// Submesh 0 M_QBone.
    /// </summary>
    private static Mesh CaveBones()
    {
        var b = new QuestPaintBuilder { UvScale = 0.6f };
        var random = new System.Random(109);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float y = L.CaveFloor;

        // A long bone: a slim shaft with a knuckled end each side (two lobes, flattened).
        void LongBone(Vector3 a0, Vector3 a1, float thick)
        {
            Vector3 dir = (a1 - a0).normalized;
            Vector3 side = Vector3.Cross(dir, Vector3.up).sqrMagnitude > 1e-4f ? Vector3.Cross(dir, Vector3.up).normalized : Vector3.right;
            Taper(b, a0 + dir * thick * 1.2f, a1 - dir * thick * 1.2f, thick, thick * 0.85f, 6);
            foreach ((Vector3 end, float k) in new[] { (a0, 1f), (a1, 0.9f) })
            {
                Quaternion r = Quaternion.LookRotation(dir, Vector3.up);
                b.Place(end, r, new Vector3(1.0f, 0.62f, 0.75f));
                b.Sphere(new Vector3(-thick * 0.9f * k, 0f, 0f), thick * 1.45f * k, 7, 5);
                b.Sphere(new Vector3(thick * 0.9f * k, 0f, 0f), thick * 1.35f * k, 7, 5);
                b.ResetPlace();
            }
        }

        // The ribcage on its side by the right wall: a spine of knobbed vertebrae and broad, curved, flattened ribs.
        Vector3 spine0 = new Vector3(-2.6f, y + 0.14f, 115.9f), spine1 = new Vector3(-2.0f, y + 0.18f, 120.4f);
        for (int i = 0; i <= 14; i++)
        {
            Vector3 at = Vector3.Lerp(spine0, spine1, i / 14f);
            b.Place(at, Quaternion.LookRotation(spine1 - spine0, Vector3.up), Vector3.one);
            b.Sphere(Vector3.zero, 0.11f, 7, 5);
            b.Box(new Vector3(0.08f, 0.1f, 0f), new Vector3(0.05f, 0.16f, 0.07f));          // the spinous process
            b.ResetPlace();
        }
        for (int i = 0; i < 9; i++)
        {
            float t = (i + 0.5f) / 9f;
            Vector3 root = Vector3.Lerp(spine0, spine1, t);
            float len = Mathf.Lerp(1.55f, 1.0f, Mathf.Abs(t - 0.38f) * 1.6f);
            Vector3 prev = root;
            for (int k = 1; k <= 7; k++)
            {
                float a = k / 7f * 2.3f;
                Vector3 p = root + new Vector3(-Mathf.Sin(a) * len * 0.72f, Mathf.Sin(a * 0.85f) * len * 0.62f + 0.04f, Mathf.Cos(a) * 0.16f - 0.12f);
                // A rib is a flat band, not a rod: two tapers side by side.
                float w = Mathf.Lerp(0.05f, 0.03f, k / 7f);
                Taper(b, prev + new Vector3(0f, 0f, -w * 0.5f), p + new Vector3(0f, 0f, -w * 0.5f), w * 0.7f, w * 0.6f, 5);
                Taper(b, prev + new Vector3(0f, 0f, w * 0.5f), p + new Vector3(0f, 0f, w * 0.5f), w * 0.7f, w * 0.6f, 5);
                prev = p;
            }
        }
        // The beast's skull, horned, lying a little way from its ribs in the crystal's light, seen from the side: a long
        // braincase, a broad snout with its jaw, deep sockets (hollows in the shape), two thick horns sweeping back.
        {
            Vector3 at = new Vector3(-3.4f, y + 0.24f, 122.7f);
            Quaternion turn = Quaternion.Euler(-4f, -96f, 7f);
            b.Matrix = Matrix4x4.TRS(at, turn, Vector3.one) * Matrix4x4.Scale(new Vector3(0.78f, 0.7f, 1.15f));
            b.Sphere(Vector3.zero, 0.3f, 12, 8);                                                                  // the braincase
            b.Matrix = Matrix4x4.TRS(at, turn, Vector3.one);
            b.Box(new Vector3(0f, -0.05f, 0.5f), new Vector3(0.3f, 0.2f, 0.62f));                                   // the snout
            b.Box(new Vector3(0f, -0.04f, 0.83f), new Vector3(0.22f, 0.15f, 0.12f));                               // its blunt end
            b.Box(new Vector3(0f, -0.21f, 0.42f), new Vector3(0.22f, 0.07f, 0.66f));                               // the lower jaw
            b.Box(new Vector3(0f, 0.12f, 0.2f), new Vector3(0.36f, 0.08f, 0.24f));                                 // the brow over the sockets
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 h0 = new Vector3(side * 0.16f, 0.16f, -0.08f), h1 = h0 + new Vector3(side * 0.08f, 0.17f, -0.28f);
                Vector3 h2 = h1 + new Vector3(side * 0.04f, 0.04f, -0.3f), h3 = h2 + new Vector3(0f, -0.13f, -0.2f);
                Taper(b, h0, h1, 0.1f, 0.075f, 8);
                Taper(b, h1, h2, 0.075f, 0.045f, 8);
                Taper(b, h2, h3, 0.045f, 0.01f, 6);
            }
            b.ResetPlace();
        }
        // Long bones.
        for (int i = 0; i < 12; i++)
        {
            float side = random.Next(2) == 0 ? -1f : 1f;
            var at = new Vector3(L.CaveX + side * Rand(2.8f, 5.4f), y + 0.05f, Rand(111.5f, 124.5f));
            if (Vector3.Distance(at, L.CaveEmber) < 2.4f) continue;
            float yaw = Rand(0f, Mathf.PI * 2f), len = Rand(0.5f, 1.05f);
            Vector3 dir = new Vector3(Mathf.Sin(yaw), Rand(-0.04f, 0.08f), Mathf.Cos(yaw)) * len * 0.5f;
            LongBone(at - dir, at + dir, Rand(0.028f, 0.04f));
        }
        // Three human skulls: cranium, cheekbones, the upper jaw; dark sockets painted by shape (deep hollows).
        foreach (Vector3 at in new[] { new Vector3(-12.1f, y, 114.2f), new Vector3(-2.9f, y, 118.4f), new Vector3(-9.4f, y, 124.6f) })
        {
            b.Place(at + Vector3.up * 0.12f, Quaternion.Euler(Rand(-20f, 20f), Rand(0f, 360f), Rand(-15f, 15f)), new Vector3(0.82f, 0.86f, 1.0f));
            b.Sphere(new Vector3(0f, 0.02f, -0.02f), 0.13f, 10, 7);
            b.Box(new Vector3(0f, -0.07f, 0.09f), new Vector3(0.15f, 0.07f, 0.1f));
            b.Box(new Vector3(0f, -0.115f, 0.1f), new Vector3(0.11f, 0.03f, 0.07f));
            b.ResetPlace();
        }
        return b.ToPaintedMesh("QCaveBones");
    }

    /// <summary>
    /// The broken weapons of those who came before: a sword driven into the floor before the crystal, swords snapped
    /// and bent, a spear's shaft, a round shield with its iron rim and boss leaning on a stone, a dented helm.
    /// Submeshes: 0 M_Iron, 1 M_QPlank.
    /// </summary>
    private static Mesh CaveWeapons()
    {
        var b = new QuestPaintBuilder { UvScale = 0.5f };
        var random = new System.Random(113);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float y = L.CaveFloor;
        void Sword(float blade)
        {
            b.Box(new Vector3(0f, 0f, blade * 0.5f), new Vector3(0.065f, 0.012f, blade));
            b.Box(new Vector3(0f, 0f, -0.02f), new Vector3(0.26f, 0.035f, 0.045f));
            b.Box(new Vector3(0f, 0f, -0.13f), new Vector3(0.035f, 0.035f, 0.18f));
            b.Sphere(new Vector3(0f, 0f, -0.24f), 0.032f, 6, 4);
        }
        b.Submesh = 0;
        // Lying where they fell.
        foreach (Vector3 at in new[] { new Vector3(-10.4f, y, 114.6f), new Vector3(-3.8f, y, 117.0f), new Vector3(-4.6f, y, 124.6f), new Vector3(-12.2f, y, 117.8f), new Vector3(-8.6f, y, 125.0f) })
        {
            b.Tint = QuestMeshKit.Tone(Color.white, Rand(0.55f, 0.8f));
            b.Place(at + Vector3.up * 0.03f, Quaternion.Euler(Rand(-6f, 6f), Rand(0f, 360f), Rand(-8f, 8f)), Vector3.one);
            Sword(Rand(0.35f, 0.8f));
            b.ResetPlace();
        }
        // One driven point-down into the grit before the crystal, a little aslant: a hero's last stand.
        b.Place(new Vector3(-9.1f, y + 0.55f, 118.0f), Quaternion.Euler(84f, 20f, 6f), Vector3.one);
        Sword(0.82f);
        b.ResetPlace();
        // The round shield: its iron rim and boss (the boards are submesh 1), leaning on a stone at the right.
        Quaternion lean = Quaternion.Euler(-64f, -35f, 0f);
        Vector3 shieldAt = new Vector3(-4.4f, y + 0.36f, 119.6f);
        b.Place(shieldAt, lean, Vector3.one);
        b.Torus(0.4f, 0.025f, 20, 5);
        b.Sphere(new Vector3(0f, 0.035f, 0f), 0.09f, 10, 5);
        b.ResetPlace();
        // The helm, dented, on its side.
        b.Place(new Vector3(-3.3f, y + 0.12f, 114.9f), Quaternion.Euler(18f, Rand(0f, 360f), 75f), Vector3.one);
        b.Lathe(new[] { new Vector2(0.001f, 0.24f), new Vector2(0.09f, 0.22f), new Vector2(0.14f, 0.12f), new Vector2(0.15f, 0f), new Vector2(0.13f, 0f), new Vector2(0.12f, 0.11f) }, 12, true);
        b.ResetPlace();
        b.Submesh = 1;
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.8f);
        b.Place(shieldAt, lean, Vector3.one);
        b.Lathe(new[] { new Vector2(0.001f, 0.03f), new Vector2(0.39f, 0.02f), new Vector2(0.39f, -0.01f), new Vector2(0.001f, -0.01f) }, 18, false);
        b.ResetPlace();
        // A spear's shaft, broken in two.
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.65f);
        Taper(b, new Vector3(-4.8f, y + 0.04f, 112.4f), new Vector3(-3.4f, y + 0.04f, 113.6f), 0.025f, 0.025f, 5);
        Taper(b, new Vector3(-3.2f, y + 0.04f, 113.9f), new Vector3(-2.7f, y + 0.25f, 114.6f), 0.025f, 0.02f, 5);
        return b.ToPaintedMesh("QCaveWeapons");
    }

    /// <summary>
    /// The dragon's bed against the left wall (polish, 22 Nov: a visible source for the cave's ember light, where an
    /// orange blur hung before): a shallow hollow ringed by scorched, split stones, a bed of coals, most of them
    /// burnt black, some still glowing. Submeshes: 0 M_QRock (the stones, the charred lumps), 1 M_Coals (the live coals).
    /// </summary>
    private static Mesh CaveEmberBed()
    {
        var b = new QuestPaintBuilder { UvScale = 0.8f };
        var random = new System.Random(117);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Vector3 c = new Vector3(L.CaveEmber.x, L.CaveFloor, L.CaveEmber.z);
        Color stone = new Color(0.42f, 0.42f, 0.46f);
        // The ring of stones.
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI * 2f / 16f + Rand(-0.12f, 0.12f);
            float r = L.CaveEmberRadius * Rand(0.95f, 1.12f);
            Vector3 at = c + new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r * 0.82f);
            Vector3 size = new Vector3(Rand(0.35f, 0.6f), Rand(0.2f, 0.42f), Rand(0.3f, 0.5f));
            b.Submesh = 0;
            b.Tint = QuestMeshKit.Tone(stone, Rand(0.35f, 0.7f));
            QuestMeshKit.Stone(b, at + Vector3.up * size.y * 0.4f, Quaternion.Euler(Rand(-12f, 12f), a * Mathf.Rad2Deg + Rand(-25f, 25f), Rand(-14f, 14f)), size, 0.06f);
        }
        // The coals: lumps over the hollow, the live ones toward the middle.
        for (int i = 0; i < 52; i++)
        {
            float a = Rand(0f, Mathf.PI * 2f), r = Mathf.Sqrt(Rand(0f, 1f)) * L.CaveEmberRadius * 0.85f;
            Vector3 at = c + new Vector3(Mathf.Sin(a) * r, Rand(0.02f, 0.08f), Mathf.Cos(a) * r * 0.82f);
            bool live = Rand(0f, 1f) < Mathf.Lerp(0.75f, 0.12f, r / L.CaveEmberRadius);
            b.Submesh = live ? 1 : 0;
            b.Tint = QuestMeshKit.Tone(new Color(0.16f, 0.14f, 0.13f), Rand(0.6f, 1f));
            float s = Rand(0.06f, 0.16f);
            QuestMeshKit.Stone(b, at, Quaternion.Euler(Rand(0f, 40f), Rand(0f, 360f), Rand(0f, 40f)), new Vector3(s * 1.4f, s * 0.7f, s), 0.025f);
        }
        return b.ToPaintedMesh("QCaveEmberBed");
    }

    /// <summary>
    /// What the dragon hoarded: a low spill of old coins by its bed (they catch the embers' light as glints), a few
    /// loose ones across the floor, a cup on its side. Submesh 0 M_QBronze.
    /// </summary>
    private static Mesh CaveHoard()
    {
        var b = new QuestPaintBuilder { UvScale = 0.3f };
        var random = new System.Random(119);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Vector3 c = L.CaveHoard;
        for (int i = 0; i < 170; i++)
        {
            float a = Rand(0f, Mathf.PI * 2f), r = Mathf.Pow(Rand(0f, 1f), 0.7f) * 0.95f;
            float heap = Mathf.Max(0f, 0.22f * (1f - r / 0.95f));
            Vector3 at = c + new Vector3(Mathf.Sin(a) * r * 1.2f, heap + Rand(0f, 0.03f), Mathf.Cos(a) * r * 0.8f);
            b.Place(at, Quaternion.Euler(Rand(-35f, 35f), Rand(0f, 360f), Rand(-35f, 35f)), Vector3.one);
            b.Cylinder(0.028f, 0f, 0.006f, 6, true, false);
            b.ResetPlace();
        }
        for (int i = 0; i < 20; i++)
        {
            Vector3 at = c + new Vector3(Rand(-2.4f, 2.2f), 0.004f, Rand(-2.6f, 1.6f));
            b.Place(at, Quaternion.Euler(Rand(-4f, 4f), Rand(0f, 360f), Rand(-4f, 4f)), Vector3.one);
            b.Cylinder(0.028f, 0f, 0.006f, 6, true, false);
            b.ResetPlace();
        }
        // A cup on its side.
        b.Place(c + new Vector3(0.9f, 0.07f, -0.5f), Quaternion.Euler(0f, 40f, 84f), Vector3.one);
        b.Lathe(new[] { new Vector2(0.05f, 0f), new Vector2(0.03f, 0.02f), new Vector2(0.02f, 0.08f), new Vector2(0.06f, 0.12f), new Vector2(0.075f, 0.2f) }, 12, true);
        b.ResetPlace();
        return b.ToPaintedMesh("QCaveHoard");
    }
}
