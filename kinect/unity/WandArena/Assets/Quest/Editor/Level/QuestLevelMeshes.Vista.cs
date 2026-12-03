using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// The open yard's view (a team decision of 21 Nov 2026; QUEST-SPEC-ACTS-2-3.md 5.0, 8.3): past the ruined right-hand
// wall the castle's mountain shoulder falls away to a valley full of cloud, and beyond it two rows of jagged, snow-lit
// peaks stand in the moonlight. Everything here is far away and never walked near: the ridges are one height field
// (two rows and great pyramid peaks carved by ridged noise; the cave rock's normal map gives the crags their light),
// the cloud sea a soft lumpy surface, both lit by the yard's moon through the level's shader with plain vertex
// colours (M_QVistaRock, M_QVistaCloud), casting no shadow; mist ribbons stand at the rows' feet. The sky's dome is
// built here too (SkyDomeVista): it follows the camera, so its painted ranges lie at infinity, and it is drawn before
// everything else, so the ridges stand in front of it at any distance.
public static partial class QuestLevelMeshes
{
    private static void VistaMeshes()
    {
        Save(VistaRidges());
        Save(VistaClouds());
        Save(VistaMist());
    }

    // ------------------------------------------------------------------ where the ridges may reach

    private static float[] vistaReach;

    /// <summary>The ridges' build numbers, for the scene build's log (QuestLevelBuilder.Vista.cs).</summary>
    public static string VistaStats = "";

    /// <summary>
    /// The largest radius at each of the sector's azimuth columns for which a point at height 'top' stays inside
    /// the far clip from every yard pose that has it in view (L.VistaPoses; a generous frustum).
    /// </summary>
    private static float[] VistaReach()
    {
        if (vistaReach != null) return vistaReach;
        List<(Vector3 at, Quaternion look)> poses = L.VistaPoses();
        vistaReach = new float[L.VistaAzCells + 1];
        for (int i = 0; i <= L.VistaAzCells; i++)
        {
            float az = Mathf.Lerp(L.VistaAz0, L.VistaAz1, i / (float)L.VistaAzCells) * Mathf.Deg2Rad;
            float reach = L.VistaR1;
            for (float r = L.VistaR0; r <= L.VistaR1; r += 0.5f)
            {
                bool inside = true;
                foreach (float y in new[] { L.VistaValley, 10f, 25f, 45f })
                {
                    var p = new Vector3(L.VistaCentre.x + Mathf.Sin(az) * r, y, L.VistaCentre.z + Mathf.Cos(az) * r);
                    if (!InsideFarClip(poses, p)) { inside = false; break; }
                }
                if (!inside) { reach = r - 0.5f; break; }
            }
            vistaReach[i] = reach;
        }
        // Smooth it so the outer edge does not zigzag.
        var smooth = new float[vistaReach.Length];
        for (int i = 0; i < smooth.Length; i++)
        {
            float m = float.MaxValue;
            for (int k = -3; k <= 3; k++) m = Mathf.Min(m, vistaReach[Mathf.Clamp(i + k, 0, smooth.Length - 1)]);
            smooth[i] = m;
        }
        vistaReach = smooth;
        return vistaReach;
    }

    /// <summary>True when p lies inside the far clip from every pose whose (widened) view holds it.</summary>
    public static bool InsideFarClip(List<(Vector3 at, Quaternion look)> poses, Vector3 p)
    {
        foreach ((Vector3 at, Quaternion look) in poses)
        {
            Vector3 v = Quaternion.Inverse(look) * (p - at);
            if (v.z <= 0f) continue;
            bool inView = Mathf.Abs(v.x) / v.z < Mathf.Tan(52f * Mathf.Deg2Rad) && Mathf.Abs(v.y) / v.z < Mathf.Tan(37f * Mathf.Deg2Rad);
            if (inView && v.z > L.VistaFarClip) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ the ridges

    /// <summary>A summit on a row: its azimuth, how much it rises above the row's crest, its half widths left and right (degrees).</summary>
    private struct Summit
    {
        public float az, rise, left, right;
        public Summit(float az, float rise, float left, float right) { this.az = az; this.rise = rise; this.left = left; this.right = right; }
        public float At(float a)
        {
            float d = a - az, w = d < 0f ? left : right;
            return rise * Mathf.Exp(-d * d / (w * w));
        }
    }

    private static readonly Summit[] NearPasses = { new Summit(43.5f, -3.5f, 3f, 3f), new Summit(64f, -3f, 2.5f, 3f), new Summit(78f, -2f, 3f, 3f) };

    /// <summary>Ridged noise along a row, 0..1: a serrated crest line, sharpened.</summary>
    private static float Serration(float az, int seed, float scale)
    {
        float sum = 0f, amp = 0.62f, f = scale;
        for (int o = 0; o < 3; o++)
        {
            float n = QuestSurface.Fbm(new Vector3(az * f, 0.37f * seed + o * 3.1f, 1.9f), 2, seed + o);
            float ridged = 1f - Mathf.Abs(2f * n - 1f);
            sum += amp * ridged * ridged;
            amp *= 0.45f;
            f *= 2.3f;
        }
        return sum;
    }

    /// <summary>The near row's crest line: radius (round L.VistaCentre) and height at azimuth az.</summary>
    // The rows stand nearer on the side station 8's turned view looks at (azimuth < ~50: inside its far clip) and
    // farther round toward station 9's view (azimuth 50 .. 75), where the range can lie deeper.
    private static float RowsOut(float az) => Smooth(46f, 62f, az);
    public static float NearRowRadius(float az) => L.VistaRowNear + 6f * RowsOut(az) + 3.5f * Mathf.Sin(az * 0.09f + 1.3f) + (QuestSurface.Fbm(new Vector3(az * 0.05f, 3.3f, 0f), 3, 821) - 0.5f) * 5f;
    public static float FarRowRadius(float az) => L.VistaRowFar + 10f * RowsOut(az) + 3f * Mathf.Sin(az * 0.06f + 0.4f) + (QuestSurface.Fbm(new Vector3(az * 0.04f, 5.1f, 0f), 3, 823) - 0.5f) * 6f;

    private static float NearCrest(float az)
    {
        float h = 7f + 6f * Serration(az, 825, 0.05f);
        foreach (Summit s in NearPasses) h += s.At(az);
        return h;
    }

    private static float FarCrest(float az)
    {
        float h = 17f + 9f * Serration(az, 827, 0.04f);
        return h;
    }

    /// <summary>
    /// A great peak standing out of a row: a pyramid of 'faces' planar faces (the steepest at the top) meeting in sharp
    /// arêtes, one arête pointed at the yard so the player sees a moonlit face beside a face in shadow.
    /// </summary>
    private struct Peak
    {
        public float az, top, size, turn;
        public int faces;
        public bool far;
        public Peak(float az, float top, float size, int faces, float turn, bool far)
        {
            this.az = az; this.top = top; this.size = size; this.faces = faces; this.turn = turn; this.far = far;
        }
    }

    // The far row's peaks: 40 fills station 8's gap right of the gatehouse, 63 is station 9's great peak; the near row
    // has two lower ones, darker, in front.
    private static readonly Peak[] GreatPeaks =
    {
        new Peak(26f, 30f, 20f, 3, 10f, true), new Peak(40.5f, 40f, 24f, 3, -8f, true), new Peak(52f, 31f, 18f, 4, 20f, true),
        new Peak(63f, 40f, 24f, 3, 12f, true), new Peak(77f, 32f, 21f, 4, -15f, true), new Peak(92f, 35f, 22f, 3, 5f, true),
        new Peak(106f, 28f, 20f, 3, -10f, true),
        new Peak(57f, 18f, 14f, 3, -20f, false), new Peak(84f, 17f, 13f, 4, 15f, false),
    };

    private static float PeakHeight(Peak k, float x, float z)
    {
        float r = k.far ? FarRowRadius(k.az) : NearRowRadius(k.az);
        float a = k.az * Mathf.Deg2Rad;
        float dx = x - (L.VistaCentre.x + Mathf.Sin(a) * r), dz = z - (L.VistaCentre.z + Mathf.Cos(a) * r);
        if (dx * dx + dz * dz > k.size * k.size * 2.2f) return L.VistaValley;
        // Face normals spread round; one arête (between two faces) points back at the yard (azimuth az + 180).
        float worst = 0f;
        float first = k.az + 180f + 180f / k.faces + k.turn;
        for (int f = 0; f < k.faces; f++)
        {
            float angle = (first + f * 360f / k.faces + (QuestSurface.Noise(new Vector3(k.az, f * 1.7f, 0f), 871) - 0.5f) * 30f) * Mathf.Deg2Rad;
            float width = k.size * (0.75f + 0.5f * QuestSurface.Noise(new Vector3(k.az * 0.3f, f * 2.3f, 1f), 873));
            worst = Mathf.Max(worst, (dx * Mathf.Sin(angle) + dz * Mathf.Cos(angle)) / width);
        }
        if (worst >= 1f) return L.VistaValley;
        return L.VistaValley + (k.top - L.VistaValley) * Mathf.Pow(1f - worst, 1.3f);
    }

    private static float SmoothMax(float a, float b, float k)
    {
        float h = Mathf.Clamp01(0.5f + 0.5f * (a - b) / k);
        return Mathf.Lerp(b, a, h) + k * h * (1f - h);
    }

    /// <summary>One row's envelope at signed distance t (metres outward from its crest line): 1 on the crest, falling to 0 at its foot.</summary>
    private static float RowProfile(float t, float front, float back)
    {
        float s = t < 0f ? -t / front : t / back;
        return s >= 1f ? 0f : Mathf.Pow(1f - s, 1.3f);
    }

    /// <summary>
    /// Mountain ground, 0..1: ridged multifractal noise over a warped plane (Musgrave's: each octave weighted by the
    /// one before, so crests stay sharp and the valleys smooth). Isotropic: ridges run every way, as real ones do.
    /// </summary>
    private static float RidgedField(float x, float z)
    {
        float wx = QuestSurface.Fbm(new Vector3(x * 0.017f, 0.3f, z * 0.017f), 3, 861) - 0.5f;
        float wz = QuestSurface.Fbm(new Vector3(x * 0.017f, 5.7f, z * 0.017f), 3, 863) - 0.5f;
        var q = new Vector3(x + wx * 28f, 0f, z + wz * 28f);
        float sum = 0f, norm = 0f, weight = 1f, freq = 0.032f, amp = 1f;
        for (int o = 0; o < 5; o++)
        {
            float n = QuestSurface.Noise(q * freq + new Vector3(o * 17.3f, o * 3.1f, o * 7.9f), 865 + o);
            float ridge = 1f - Mathf.Abs(2f * n - 1f);
            ridge *= ridge * weight;
            weight = Mathf.Clamp01(ridge * 1.7f);
            sum += ridge * amp;
            norm += amp;
            amp *= 0.52f;
            freq *= 2.07f;
        }
        return sum / norm;
    }

    /// <summary>
    /// The ground's height at world (x, z): the two rows' envelopes (crest lines round L.VistaCentre with their
    /// summits) carved by the ridged field, over a deep valley.
    /// </summary>
    public static float VistaHeight(float x, float z)
    {
        float dx = x - L.VistaCentre.x, dz = z - L.VistaCentre.z;
        float az = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, r = Mathf.Sqrt(dx * dx + dz * dz);
        float m = RidgedField(x, z);
        float pn = RowProfile(r - NearRowRadius(az), 12f, 9f), pf = RowProfile(r - FarRowRadius(az), 16f, 11f);
        float carve = Mathf.Clamp(0.86f + 0.5f * (m - 0.3f), 0.7f, 1.12f);
        float hn = L.VistaValley + (NearCrest(az) - L.VistaValley) * pn * carve;
        float hf = L.VistaValley + (FarCrest(az) - L.VistaValley) * pf * carve;
        float h = SmoothMax(hn, hf, 2f);
        foreach (Peak k in GreatPeaks) h = SmoothMax(h, PeakHeight(k, x, z) * Mathf.Clamp(0.92f + 0.3f * (m - 0.3f), 0.8f, 1.05f), 2.5f);
        float high = Mathf.Clamp01((h - L.CloudSea) / 16f);
        float crag = 1f - Mathf.Abs(2f * QuestSurface.Fbm(new Vector3(x * 0.13f, 0f, z * 0.13f), 3, 836) - 1f);
        float fine = 1f - Mathf.Abs(2f * QuestSurface.Fbm(new Vector3(x * 0.42f, 0f, z * 0.42f), 2, 837) - 1f);
        return h + ((crag - 0.62f) * 4.6f + (fine - 0.62f) * 2.2f) * high + (m - 0.3f) * 5f * high;
    }

    /// <summary>
    /// The ridges' colour at a point: snow above a ragged snow line on everything but the steepest faces, the
    /// summits white, rock showing in streaks and on the cliffs; dark rock below.
    /// </summary>
    private static Color VistaGround(Vector3 p, Vector3 normal)
    {
        float slope = Mathf.Acos(Mathf.Clamp(normal.y, -1f, 1f)) * Mathf.Rad2Deg;
        // The near row holds less snow (its dark rock stands in front of the paler far row: the range in layers).
        float r = new Vector2(p.x - L.VistaCentre.x, p.z - L.VistaCentre.z).magnitude;
        float az = Mathf.Atan2(p.x - L.VistaCentre.x, p.z - L.VistaCentre.z) * Mathf.Rad2Deg;
        float near = 1f - Smooth(NearRowRadius(az) + 4f, FarRowRadius(az) - 6f, r);
        float line = 7.5f + near * 4.5f + (QuestSurface.Fbm(new Vector3(p.x * 0.045f, 0f, p.z * 0.045f), 3, 841) - 0.5f) * 8f;
        float steep = Mathf.Clamp01((slope - 46f) / 14f);
        float streak = QuestSurface.Fbm(new Vector3(p.x * 0.3f, p.y * 0.12f, p.z * 0.3f), 3, 843);
        float bare = Mathf.Clamp01((streak - 0.56f) * 4f) * (1f - Mathf.Clamp01((p.y - line - 12f) / 6f));
        // Cliff bands: level ledges of rock where the snow does not hold.
        float band = Mathf.Abs(Mathf.Sin(p.y * 0.55f + QuestSurface.Fbm(new Vector3(p.x * 0.06f, 0f, p.z * 0.06f), 2, 849) * 6f));
        float cliff = Mathf.Clamp01((0.22f - band) * 6f) * Mathf.Clamp01((slope - 30f) / 12f);
        float snow = Mathf.Clamp01((p.y - line) / 2.5f) * (1f - steep) * (1f - bare * 0.85f) * (1f - cliff * 0.9f);
        snow = Mathf.Max(snow, Mathf.Clamp01((p.y - line - 12f) / 4f) * (1f - steep * 0.5f));
        Color rock = new Color(0.045f, 0.05f, 0.062f) * (0.8f + 0.4f * QuestSurface.Noise(p * 0.35f, 845));
        Color white = new Color(0.8f, 0.85f, 0.94f) * (0.9f + 0.1f * QuestSurface.Noise(p * 0.2f, 847));
        return Color.Lerp(rock, white, snow);
    }

    /// <summary>
    /// The ridges: the height field on a 1 m grid over the vista's sector (inside VistaReach, sinking into the valley
    /// toward its sides and its reach), shared vertices with smooth normals and a colour each (snow or rock), each cell
    /// split along the diagonal that keeps a crest or a gully. Below the cloud sea nothing is built. Submesh 0 M_QVistaRock.
    /// </summary>
    private static Mesh VistaRidges()
    {
        float[] reach = VistaReach();
        const float cell = 1f;
        float x0 = L.VistaCentre.x + L.VistaR0 * Mathf.Sin(L.VistaAz0 * Mathf.Deg2Rad) - 2f, x1 = L.VistaCentre.x + L.VistaR1 + 2f;
        float z0 = L.VistaCentre.z + L.VistaR1 * Mathf.Cos(L.VistaAz1 * Mathf.Deg2Rad) - 2f, z1 = L.VistaCentre.z + L.VistaR1 + 2f;
        int nx = Mathf.CeilToInt((x1 - x0) / cell), nz = Mathf.CeilToInt((z1 - z0) / cell);
        var grid = new Vector3[nx + 1, nz + 1];
        var inside = new bool[nx + 1, nz + 1];
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                float x = x0 + i * cell, z = z0 + j * cell;
                float dx = x - L.VistaCentre.x, dz = z - L.VistaCentre.z;
                float az = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, r = Mathf.Sqrt(dx * dx + dz * dz);
                if (az < L.VistaAz0 || az > L.VistaAz1 || r < L.VistaR0) continue;
                int column = Mathf.Clamp(Mathf.RoundToInt((az - L.VistaAz0) / (L.VistaAz1 - L.VistaAz0) * L.VistaAzCells), 0, L.VistaAzCells);
                if (r > reach[column]) continue;
                inside[i, j] = true;
                // The ground sinks into the valley toward the sector's sides and its outer reach: no cut face shows.
                float fade = Smooth(L.VistaAz0, L.VistaAz0 + 8f, az) * Smooth(L.VistaAz1, L.VistaAz1 - 8f, az) * Smooth(reach[column], reach[column] - 7f, r);
                grid[i, j] = new Vector3(x, L.VistaValley + (VistaHeight(x, z) - L.VistaValley) * fade, z);
            }
        // Shared vertices (smooth normals: the material's rock normal map gives the crags their light), only those a
        // kept cell uses; cells wholly under the cloud are left out.
        var index = new int[nx + 1, nz + 1];
        for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++) index[i, j] = -1;
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        int Vertex(int i, int j)
        {
            if (index[i, j] < 0) { index[i, j] = vertices.Count; vertices.Add(grid[i, j]); }
            return index[i, j];
        }
        void Triangle(int i0, int j0, int i1, int j1, int i2, int j2)
        {
            Vector3 a = grid[i0, j0], b = grid[i1, j1], c = grid[i2, j2];
            if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < L.CloudSea - 2.5f) return;        // under the clouds
            int ia = Vertex(i0, j0), ib = Vertex(i1, j1), ic = Vertex(i2, j2);
            // Wind it so its front looks up.
            if (Vector3.Cross(b - a, c - a).y >= 0f) triangles.AddRange(new[] { ia, ib, ic });
            else triangles.AddRange(new[] { ia, ic, ib });
        }
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                if (!inside[i, j] || !inside[i + 1, j] || !inside[i, j + 1] || !inside[i + 1, j + 1]) continue;
                // The diagonal whose middle stands higher is a crest: keep it as an edge.
                if (grid[i, j].y + grid[i + 1, j + 1].y > grid[i + 1, j].y + grid[i, j + 1].y) { Triangle(i, j, i + 1, j, i + 1, j + 1); Triangle(i, j, i + 1, j + 1, i, j + 1); }
                else { Triangle(i, j, i + 1, j, i, j + 1); Triangle(i + 1, j, i + 1, j + 1, i, j + 1); }
            }
        int insideCount = 0;
        float maxY = float.MinValue;
        foreach (bool k in inside) if (k) insideCount++;
        foreach (Vector3 v in vertices) maxY = Mathf.Max(maxY, v.y);
        float rMin = float.MaxValue, rMax = 0f;
        foreach (float r in reach) { rMin = Mathf.Min(rMin, r); rMax = Mathf.Max(rMax, r); }
        VistaStats = string.Format(System.Globalization.CultureInfo.InvariantCulture, "grid {0}x{1}, {2} points inside, reach {3:0.0}..{4:0.0} m, highest {5:0.0} m",
                                   nx, nz, insideCount, rMin, rMax, maxY);
        var mesh = new Mesh { name = "QVistaRidges" };
        if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        var uv = new List<Vector2>(vertices.Count);
        foreach (Vector3 v in vertices) uv.Add(new Vector2(v.x, v.z) * 0.08f);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        Vector3[] normals = mesh.normals;
        var colors = new Color32[vertices.Count];
        for (int k = 0; k < colors.Length; k++)
        {
            Color col = VistaGround(vertices[k], normals[k]);
            colors[k] = new Color32((byte)Mathf.Clamp(col.r * 255f, 0, 255), (byte)Mathf.Clamp(col.g * 255f, 0, 255), (byte)Mathf.Clamp(col.b * 255f, 0, 255), 255);
        }
        mesh.colors32 = colors;
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    // ------------------------------------------------------------------ the cloud sea and the mist

    /// <summary>
    /// The sea of cloud in the valley: a soft, lumpy surface at about L.CloudSea from below the drop out to the far
    /// row, round billows paler where they rise and grey in the troughs (smooth normals: the moon lights their
    /// tops). It hides the valley and the ridges' feet. Submesh 0 M_QVistaCloud.
    /// </summary>
    private static Mesh VistaClouds()
    {
        float[] reach = VistaReach();
        var s = new QuestSurface { UvScale = 12f };
        float Billow(Vector3 p)
        {
            float big = 1f - Mathf.Abs(2f * QuestSurface.Fbm(new Vector3(p.x * 0.05f, 0f, p.z * 0.05f), 3, 851) - 1f);
            float small = QuestSurface.Fbm(new Vector3(p.x * 0.17f, 1f, p.z * 0.17f), 3, 853);
            return (Mathf.Sqrt(big) - 0.7f) * 4.4f + (small - 0.5f) * 1.6f;
        }
        s.Paint = p =>
        {
            float lift = Mathf.Clamp01((p.y - (L.CloudSea - 2.2f)) / 3.6f);
            float v = Mathf.Lerp(0.2f, 0.52f, lift * lift);
            return new Color32((byte)(v * 200f), (byte)(v * 216f), (byte)(v * 245f), (byte)Mathf.Lerp(110f, 255f, lift));
        };
        int nu = L.VistaAzCells / 3, nv = 12;
        s.Grid(nu, nv, (u, v) =>
        {
            int column = Mathf.Clamp(Mathf.RoundToInt(u * L.VistaAzCells), 0, L.VistaAzCells);
            float az = Mathf.Lerp(L.VistaAz0, L.VistaAz1, u) * Mathf.Deg2Rad;
            float r = Mathf.Lerp(22f, reach[column] - 1f, v * v * 0.35f + v * 0.65f);
            var p = new Vector3(L.VistaCentre.x + Mathf.Sin(az) * r, 0f, L.VistaCentre.z + Mathf.Cos(az) * r);
            // Lower and calmer near the drop (it lies far below the parapet there, out of sight), full out in the valley.
            float out01 = Smooth(24f, 44f, r);
            p.y = L.CloudSea - 4f * (1f - out01) + Billow(p) * (0.35f + 0.65f * out01);
            return p;
        });
        Mesh mesh = s.ToMesh("QVistaClouds");
        // The grid's front looks down for this layout (u along the arc, v outward): turn every triangle up.
        int[] t = mesh.triangles;
        Vector3[] n = mesh.normals;
        if (n.Length > 0 && n[n.Length / 2].y < 0f)
        {
            for (int i = 0; i < t.Length; i += 3) { int k = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = k; }
            mesh.triangles = t;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
        }
        return mesh;
    }

    /// <summary>
    /// Two ribbons of mist standing in the valley, one in front of each row's foot (for the haze shader: uv.x along
    /// the ribbon, uv.y up it), so each row stands out of a glowing band of cloud and the farther one is paler:
    /// the layers of a range at night; and a tall thin veil before the far row. Submeshes: 0 M_QVistaMist (additive;
    /// its edges and top fade), 1 M_QVistaVeil (the same, smooth).
    /// </summary>
    private static Mesh VistaMist()
    {
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        var veil = new List<int>();
        void Ribbon(System.Func<float, float> radius, float bottom, float top, float az0, float az1, int cells, List<int> into = null)
        {
            int first = vertices.Count;
            for (int i = 0; i <= cells; i++)
            {
                float u = i / (float)cells;
                float az = Mathf.Lerp(az0, az1, u);
                float rad = az * Mathf.Deg2Rad, r = radius(az);
                var at = new Vector3(L.VistaCentre.x + Mathf.Sin(rad) * r, 0f, L.VistaCentre.z + Mathf.Cos(rad) * r);
                float wave = (QuestSurface.Fbm(new Vector3(az * 0.08f, bottom, 0f), 2, 855) - 0.5f) * 3f;
                vertices.Add(new Vector3(at.x, bottom, at.z));
                vertices.Add(new Vector3(at.x, top + wave, at.z));
                uvs.Add(new Vector2(u, 0f));
                uvs.Add(new Vector2(u, 1f));
            }
            for (int i = 0; i < cells; i++)
            {
                int a = first + i * 2;
                (into ?? triangles).AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });
            }
        }
        Ribbon(az => NearRowRadius(az) - 9.5f, L.CloudSea - 2f, L.CloudSea + 7f, L.VistaAz0 + 4f, L.VistaAz1 - 4f, 48);
        Ribbon(az => FarRowRadius(az) - 11f, L.CloudSea - 1f, L.CloudSea + 10f, L.VistaAz0 + 4f, L.VistaAz1 - 4f, 48);
        // A tall thin veil before the far row: it stands paler than the near one.
        Ribbon(az => FarRowRadius(az) - 9f, L.CloudSea, L.CloudSea + 40f, L.VistaAz0 + 4f, L.VistaAz1 - 4f, 48, veil);
        var mesh = new Mesh { name = "QVistaMist", subMeshCount = 2 };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.SetTriangles(veil, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // ------------------------------------------------------------------ the sky

    /// <summary>
    /// The sky's dome round its own origin (QuestSkyDome keeps it on the camera), radius L.VistaSkyRadius, facing
    /// in. Submesh 0: the starry dome above the band (M_QSky, its star texture tiled four times round and twice up,
    /// the night's gradient in its vertex colours divided by the texture's mean); submesh 1: the band round the
    /// horizon (M_QVistaSky: the painted far ranges, the cloud sea's far edge and the sky's glow over them, one
    /// panorama round). Between L.VistaBandFade0 and Fade1 the band fades out as the starry dome fades in (vertex
    /// alpha; both additive).
    /// </summary>
    private static Mesh SkyDomeVista()
    {
        var b = new QuestPaintBuilder();
        const int around = 72;
        float r = L.VistaSkyRadius;
        Vector3 Dir(float az, float el) => new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
        byte A(float el)
        {
            float t = Mathf.Clamp01((el * Mathf.Rad2Deg - L.VistaBandFade0) / (L.VistaBandFade1 - L.VistaBandFade0));
            return (byte)Mathf.RoundToInt(t * t * (3f - 2f * t) * 255f);
        }
        Color32 Upper(float az, float el)
        {
            Color c = L.VistaSkyTint(Dir(az, el)) / L.SkyStarTextureMean;
            return new Color32((byte)Mathf.Clamp(c.r * 255f, 0, 255), (byte)Mathf.Clamp(c.g * 255f, 0, 255), (byte)Mathf.Clamp(c.b * 255f, 0, 255), A(el));
        }
        Color32 Band(float el) => new Color32(255, 255, 255, (byte)(255 - A(el)));

        // Submesh 0: from the fade's start to the top.
        b.Submesh = 0;
        float[] upper = { L.VistaBandFade0, 29f, 31f, 33f, 35f, 39f, 45f, 52f, 60f, 70f, 80f, 90f };
        for (int j = 0; j + 1 < upper.Length; j++)
        {
            float e0 = upper[j] * Mathf.Deg2Rad, e1 = upper[j + 1] * Mathf.Deg2Rad;
            for (int i = 0; i < around; i++)
            {
                float a0 = i * Mathf.PI * 2f / around, a1 = (i + 1) * Mathf.PI * 2f / around;
                Vector2 Uv(float a, float e) => new Vector2(a / (Mathf.PI * 2f) * 4f, (e * Mathf.Rad2Deg + 10f) / 100f * 2f);
                b.QuadFacing(Dir(a0, e0) * r, Dir(a0, e1) * r, Dir(a1, e1) * r, Dir(a1, e0) * r, -(Dir(a0, e0) + Dir(a1, e1)),
                             Uv(a0, e0), Uv(a0, e1), Uv(a1, e1), Uv(a1, e0), Upper(a0, e0), Upper(a0, e1), Upper(a1, e1), Upper(a1, e0));
            }
        }
        // Submesh 1: the band, one panorama round (u = azimuth / 360), v over its elevations.
        b.Submesh = 1;
        float[] band = { -16f, -7f, -2.5f, -0.8f, 0f, 1f, 2.5f, 4.5f, 7f, 10f, 14f, 18f, 22f, 25f, 27f, 29f, 31f, 33f, 35f, 36f };
        for (int j = 0; j + 1 < band.Length; j++)
        {
            float e0 = band[j] * Mathf.Deg2Rad, e1 = band[j + 1] * Mathf.Deg2Rad;
            float v0 = (band[j] - L.VistaBandLow) / (L.VistaBandHigh - L.VistaBandLow), v1 = (band[j + 1] - L.VistaBandLow) / (L.VistaBandHigh - L.VistaBandLow);
            for (int i = 0; i < around; i++)
            {
                float a0 = i * Mathf.PI * 2f / around, a1 = (i + 1) * Mathf.PI * 2f / around;
                float u0 = i / (float)around, u1 = (i + 1) / (float)around;
                b.QuadFacing(Dir(a0, e0) * r, Dir(a0, e1) * r, Dir(a1, e1) * r, Dir(a1, e0) * r, -(Dir(a0, e0) + Dir(a1, e1)),
                             new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0),
                             Band(band[j] * Mathf.Deg2Rad), Band(band[j + 1] * Mathf.Deg2Rad), Band(band[j + 1] * Mathf.Deg2Rad), Band(band[j] * Mathf.Deg2Rad));
            }
        }
        Mesh mesh = b.ToPaintedMesh("QSkyDome");
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (2f * r + 2f));
        return mesh;
    }
}
