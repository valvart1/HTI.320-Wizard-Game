using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WandDemo
{
    /// <summary>
    /// All the "art" of the demo, generated in code: materials, textures and a few simple meshes.
    ///
    /// Materials are copies of four template materials that the scene references (DemoBootstrap's fields).
    /// Referencing them from the scene is what makes Unity include their shaders in a build; a shader that
    /// only appears in Shader.Find(...) would be stripped and everything would turn magenta.
    /// </summary>
    public static class DemoArt
    {
        public static readonly int ColorId = Shader.PropertyToID("_Color");
        public static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        public static readonly int TintColorId = Shader.PropertyToID("_TintColor");
        private static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");

        private static Material litTemplate;      // Standard, opaque
        private static Material glowTemplate;     // Standard with emission (_EMISSION keyword on)
        private static Material additiveTemplate; // Legacy Shaders/Particles/Additive: glows, sparks, lines
        private static Material alphaTemplate;    // Sprites/Default: alpha-blended smoke

        private static readonly Dictionary<PrimitiveType, Mesh> PrimitiveMeshes = new Dictionary<PrimitiveType, Mesh>();
        private static Mesh crystalMesh;

        /// <summary>Soft round dot (white, alpha falls off from the center). Particles and glows.</summary>
        public static Texture2D SoftDot { get; private set; }

        /// <summary>Ring with a dot in the middle, for the on-screen wand cursor.</summary>
        public static Texture2D Reticle { get; private set; }

        /// <summary>Shared additive material with the soft dot: particles (colored by the particle color).</summary>
        public static Material AdditiveDot { get; private set; }

        /// <summary>Shared additive material with a soft-edged stripe: lines and trails (colored per line).</summary>
        public static Material AdditiveLine { get; private set; }

        /// <summary>Shared alpha-blended material with the soft dot: grey smoke particles.</summary>
        public static Material Smoke { get; private set; }

        private static Texture2D glowLineTexture;
        private static Texture2D hexTexture;
        private static Texture2D floorTexture;

        /// <summary>Called once by DemoBootstrap before anything is built. Null templates fall back to Shader.Find.</summary>
        public static void Init(Material lit, Material glow, Material additive, Material alpha)
        {
            litTemplate = lit != null ? lit : new Material(FindShader("Standard"));
            glowTemplate = glow != null ? glow : MakeGlowTemplate();
            additiveTemplate = additive != null ? additive : new Material(FindShader("Legacy Shaders/Particles/Additive"));
            alphaTemplate = alpha != null ? alpha : new Material(FindShader("Sprites/Default"));

            SoftDot = MakeSoftDot(64);
            Reticle = MakeReticle(64);
            glowLineTexture = MakeGlowLine(64);
            hexTexture = MakeHexGrid();
            floorTexture = MakeFloorTiles(256);

            AdditiveDot = NewAdditive(SoftDot, "Additive dot");
            AdditiveLine = NewAdditive(glowLineTexture, "Additive line");
            Smoke = new Material(alphaTemplate) { name = "Smoke", mainTexture = SoftDot };
        }

        // ------------------------------------------------------------------ materials

        /// <summary>Plain lit surface (floor, pillars).</summary>
        public static Material NewLit(Color color, float smoothness = 0.15f, Texture2D texture = null)
        {
            var m = new Material(litTemplate) { name = "Lit", color = color };
            m.SetFloat(GlossinessId, smoothness);
            m.SetFloat(MetallicId, 0f);
            if (texture != null) m.mainTexture = texture;
            return m;
        }

        /// <summary>Lit surface that can also glow (crystals, dummies: their emission flashes when hit).</summary>
        public static Material NewGlow(Color color, Color emission, float smoothness = 0.5f)
        {
            var m = new Material(glowTemplate) { name = "Glow", color = color };
            m.SetColor(EmissionColorId, emission);
            m.SetFloat(GlossinessId, smoothness);
            m.SetFloat(MetallicId, 0f);
            return m;
        }

        /// <summary>A new additive material (its own copy, so it can be faded on its own).</summary>
        public static Material NewAdditive(Texture texture, string name = "Additive")
        {
            var m = new Material(additiveTemplate) { name = name, mainTexture = texture };
            SetAdditiveColor(m, Color.white, 1f);
            return m;
        }

        /// <summary>Additive material for the shield bubble: a glowing hexagon grid.</summary>
        public static Material NewShieldMaterial()
        {
            Material m = NewAdditive(hexTexture, "Shield");
            m.mainTextureScale = new Vector2(14f, 4f); // 14 x 4 tiles around the sphere keep the hexagons regular
            return m;
        }

        /// <summary>
        /// Colors an additive (Particles/Additive) material. brightness 1 = the color as is, 0 = invisible,
        /// up to 2 = over-bright. The shader computes 2 * vertexColor * _TintColor * texture.
        /// </summary>
        public static void SetAdditiveColor(Material m, Color color, float brightness)
        {
            float b = Mathf.Max(0f, brightness) * 0.5f;
            m.SetColor(TintColorId, new Color(color.r * b, color.g * b, color.b * b, 0.5f));
        }

        /// <summary>Stone floor texture (generated).</summary>
        public static Texture2D FloorTexture => floorTexture;

        // ------------------------------------------------------------------ objects and meshes

        /// <summary>A GameObject with a mesh and a material but no collider (add colliders only where needed).</summary>
        public static GameObject CreateMeshObject(string name, Mesh mesh, Material material, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return go;
        }

        /// <summary>Unity's built-in primitive mesh (cube, sphere, ...). Cached.</summary>
        public static Mesh PrimitiveMesh(PrimitiveType type)
        {
            if (PrimitiveMeshes.TryGetValue(type, out Mesh mesh) && mesh != null) return mesh;
            // CreatePrimitive is the portable way to get the built-in mesh; the temporary object is thrown away.
            GameObject temp = GameObject.CreatePrimitive(type);
            temp.SetActive(false);
            mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temp);
            PrimitiveMeshes[type] = mesh;
            return mesh;
        }

        /// <summary>A long eight-sided gem (an elongated octahedron), flat shaded, about 0.5 x 1 x 0.5 m.</summary>
        public static Mesh CrystalMesh
        {
            get
            {
                if (crystalMesh == null) crystalMesh = MakeCrystalMesh(0.25f, 0.55f, 0.35f);
                return crystalMesh;
            }
        }

        private static Mesh MakeCrystalMesh(float radius, float top, float bottom)
        {
            var ring = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                ring[i] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            }
            var tip = new Vector3(0f, top, 0f);
            var bottomTip = new Vector3(0f, -bottom, 0f);

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                AddFacet(vertices, normals, triangles, tip, ring[i], ring[(i + 1) % 4]);
                AddFacet(vertices, normals, triangles, bottomTip, ring[i], ring[(i + 1) % 4]);
            }

            var mesh = new Mesh { name = "Crystal" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // One flat triangle; the winding is fixed so the face points away from the mesh center.
        private static void AddFacet(List<Vector3> vertices, List<Vector3> normals, List<int> triangles,
                                     Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(normal, (a + b + c) / 3f) < 0f)
            {
                (b, c) = (c, b);
                normal = -normal;
            }
            int start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            normals.Add(normal);
            normals.Add(normal);
            normals.Add(normal);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }

        // ------------------------------------------------------------------ textures

        private static Texture2D NewTexture(int width, int height, bool mipmaps, TextureWrapMode wrap, string name)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, mipmaps)
            {
                name = name,
                wrapMode = wrap,
                filterMode = FilterMode.Bilinear,
            };
        }

        private static Texture2D MakeSoftDot(int size)
        {
            Texture2D tex = NewTexture(size, size, false, TextureWrapMode.Clamp, "Soft dot");
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                float a = Mathf.Pow(1f - d, 2.2f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeReticle(int size)
        {
            Texture2D tex = NewTexture(size, size, false, TextureWrapMode.Clamp, "Reticle");
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float ring = 1f - Mathf.Clamp01(Mathf.Abs(d - 0.8f) / 0.08f);
                float dot = 1f - Mathf.Clamp01((d - 0.1f) / 0.06f);
                float a = Mathf.Max(ring, dot);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        // Across the line (v) it is bright in the middle and fades to the edges; along the line (u) it is constant.
        private static Texture2D MakeGlowLine(int size)
        {
            Texture2D tex = NewTexture(4, size, false, TextureWrapMode.Clamp, "Glow line");
            var pixels = new Color32[4 * size];
            for (int y = 0; y < size; y++)
            {
                float v = Mathf.Abs((y + 0.5f) / size * 2f - 1f); // 0 in the middle, 1 at the edges
                float soft = Mathf.Pow(1f - v, 1.6f);
                float core = Mathf.Pow(1f - v, 8f);
                float a = Mathf.Clamp01(0.55f * soft + core);
                for (int x = 0; x < 4; x++) pixels[y * 4 + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        // Tileable hexagon grid: bright edges, faint fill. 2 x 2 hexagon periods; height/width = sqrt(3).
        private static Texture2D MakeHexGrid()
        {
            const int width = 128;
            const int height = 222;
            Texture2D tex = NewTexture(width, height, true, TextureWrapMode.Repeat, "Hex grid");
            var pixels = new Color32[width * height];
            var period = new Vector2(1f, 1.7320508f);
            Vector2 half = period * 0.5f;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var p = new Vector2((x + 0.5f) / width * 2f, (y + 0.5f) / height * 2f * period.y);
                Vector2 a = Mod(p, period) - half;
                Vector2 b = Mod(p - half, period) - half;
                Vector2 g = a.sqrMagnitude < b.sqrMagnitude ? a : b; // position inside the nearest hexagon
                g = new Vector2(Mathf.Abs(g.x), Mathf.Abs(g.y));
                float hexRadius = Mathf.Max(g.x * 0.5f + g.y * 0.8660254f, g.x); // "hexagonal distance"
                float edge = 0.5f - hexRadius;                                    // 0 on the edge
                float line = 1f - Mathf.Clamp01(edge / 0.045f);
                float glow = 1f - Mathf.Clamp01(edge / 0.18f);
                float value = Mathf.Clamp01(line + 0.35f * glow + 0.08f);
                pixels[y * width + x] = new Color32(255, 255, 255, (byte)(value * 255f));
            }
            tex.SetPixels32(pixels);
            tex.Apply(true);
            return tex;
        }

        private static Vector2 Mod(Vector2 p, Vector2 m)
        {
            return new Vector2(p.x - m.x * Mathf.Floor(p.x / m.x), p.y - m.y * Mathf.Floor(p.y / m.y));
        }

        // Dark stone slabs: 4 x 4 slabs with grout lines, each slab a slightly different shade, a bit of noise.
        private static Texture2D MakeFloorTiles(int size)
        {
            Texture2D tex = NewTexture(size, size, true, TextureWrapMode.Repeat, "Floor tiles");
            var pixels = new Color32[size * size];
            int slab = size / 4;
            var random = new System.Random(7);
            var shades = new float[16];
            for (int i = 0; i < shades.Length; i++) shades[i] = 0.75f + 0.25f * (float)random.NextDouble();
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int sx = x % slab, sy = y % slab;
                int edgeDistance = Mathf.Min(Mathf.Min(sx, slab - 1 - sx), Mathf.Min(sy, slab - 1 - sy));
                float grout = edgeDistance < 2 ? 0.35f : (edgeDistance < 4 ? 0.75f : 1f);
                float noise = 0.85f + 0.3f * Mathf.PerlinNoise(x * 0.09f, y * 0.09f);
                float v = shades[(y / slab) * 4 + x / slab] * grout * noise;
                pixels[y * size + x] = new Color32((byte)(v * 92f), (byte)(v * 96f), (byte)(v * 112f), 255);
            }
            tex.SetPixels32(pixels);
            tex.Apply(true);
            return tex;
        }

        // ------------------------------------------------------------------ fallbacks

        private static Material MakeGlowTemplate()
        {
            var m = new Material(FindShader("Standard"));
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return m;
        }

        private static Shader FindShader(string name)
        {
            Shader shader = Shader.Find(name);
            if (shader == null)
            {
                Debug.LogWarning("[WandDemo] Shader \"" + name + "\" not found (stripped from the build?). " +
                                 "Run Wand Demo > Create Demo Scene so the scene references the demo materials.");
                shader = Shader.Find("Sprites/Default");
            }
            return shader;
        }

        /// <summary>Turns off shadows on a renderer (effects should never cast or receive them).</summary>
        public static void NoShadows(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
