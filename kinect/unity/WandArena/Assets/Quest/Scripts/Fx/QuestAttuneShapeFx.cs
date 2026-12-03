using System;
using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// A ring, an arc or a dashed ring of the wand attunement (QuestAttuneFx), drawn as a UI mesh: the line keeps its
    /// width in pixels at any radius (a scaled sprite would not), its edges are soft (one pixel of feather, so it is
    /// smooth on the overlay canvas, which has no anti-aliasing), and an arc fills clockwise from the top with round
    /// ends. Sizes are in the canvas' units (pixels of the 1280 x 720 reference), about the rect's centre.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class QuestAttuneShapeFx : MaskableGraphic
    {
        private float radius = 40f, width = 3f, fill = 1f, dashShare = 0.6f;
        private int dashes;
        private bool roundEnds;

        /// <summary>The ring: its radius and line width; fill 0..1 (clockwise from the top); dashes > 0 = that many dashes round the whole ring.</summary>
        public void Set(float newRadius, float newWidth, float newFill = 1f, int newDashes = 0, float newDashShare = 0.6f, bool round = false)
        {
            newFill = Mathf.Clamp01(newFill);
            if (Mathf.Abs(newRadius - radius) < 0.02f && Mathf.Abs(newWidth - width) < 0.02f && Mathf.Abs(newFill - fill) < 0.0005f &&
                newDashes == dashes && Mathf.Abs(newDashShare - dashShare) < 0.001f && round == roundEnds) return;
            radius = newRadius;
            width = newWidth;
            fill = newFill;
            dashes = newDashes;
            dashShare = newDashShare;
            roundEnds = round;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (radius <= 0.01f || width <= 0.01f) return;
            float scale = canvas != null ? Mathf.Max(canvas.scaleFactor, 0.25f) : 1f;
            float feather = 1.3f / scale;
            const float turn = Mathf.PI * 2f;
            if (dashes > 0)
            {
                for (int d = 0; d < dashes; d++)
                    Arc(vh, turn * d / dashes, turn * (d + Mathf.Clamp01(dashShare)) / dashes, feather, scale, roundEnds);
            }
            else if (fill >= 0.9995f) Arc(vh, 0f, turn, feather, scale, false);
            else if (fill > 0.0005f) Arc(vh, 0f, turn * fill, feather, scale, roundEnds);
        }

        /// <summary>One arc from angle 'from' to 'to' (radians, clockwise from the top): four rows of vertices (clear, solid, solid, clear).</summary>
        private void Arc(VertexHelper vh, float from, float to, float feather, float scale, bool caps)
        {
            float half = width * 0.5f, core = 1f;
            float r0, r1, r2, r3;
            if (width <= feather)
            {
                core = width / feather;
                r1 = r2 = radius;
                r0 = radius - feather;
                r3 = radius + feather;
            }
            else
            {
                r0 = radius - half - feather * 0.5f;
                r1 = radius - half + feather * 0.5f;
                r2 = radius + half - feather * 0.5f;
                r3 = radius + half + feather * 0.5f;
            }
            r0 = Mathf.Max(r0, 0f);
            r1 = Mathf.Max(r1, 0f);
            Color32 solid = color, clear = color;
            solid.a = (byte)Mathf.RoundToInt(solid.a * core);
            clear.a = 0;

            int n = Mathf.Clamp(Mathf.CeilToInt((to - from) * radius * scale / 5f), 3, 220);
            int start = vh.currentVertCount;
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)n);
                var dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                vh.AddVert(dir * r0, clear, Vector2.zero);
                vh.AddVert(dir * r1, solid, Vector2.zero);
                vh.AddVert(dir * r2, solid, Vector2.zero);
                vh.AddVert(dir * r3, clear, Vector2.zero);
            }
            for (int i = 0; i < n; i++)
            {
                int a = start + i * 4, b = a + 4;
                for (int k = 0; k < 3; k++)
                {
                    vh.AddTriangle(a + k, a + k + 1, b + k + 1);
                    vh.AddTriangle(a + k, b + k + 1, b + k);
                }
            }
            if (!caps || width <= feather) return;
            Cap(vh, from, -1f, half, feather, solid, clear);
            Cap(vh, to, 1f, half, feather, solid, clear);
        }

        /// <summary>A round end: half a disc at the arc's end, bulging along the arc's direction there (sign 1 = onward, -1 = back).</summary>
        private void Cap(VertexHelper vh, float angle, float sign, float half, float feather, Color32 solid, Color32 clear)
        {
            var radial = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            var tangent = new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle)) * sign;
            Vector2 centre = radial * radius;
            float inner = Mathf.Max(half - feather * 0.5f, 0f), outer = half + feather * 0.5f;
            const int steps = 8;
            int start = vh.currentVertCount;
            vh.AddVert(centre, solid, Vector2.zero);
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.PI * (i / (float)steps - 0.5f);          // -90 .. 90 degrees about the tangent
                Vector2 dir = tangent * Mathf.Cos(a) + radial * Mathf.Sin(a);
                vh.AddVert(centre + dir * inner, solid, Vector2.zero);
                vh.AddVert(centre + dir * outer, clear, Vector2.zero);
            }
            for (int i = 0; i < steps; i++)
            {
                int a = start + 1 + i * 2, b = a + 2;
                vh.AddTriangle(start, a, b);
                vh.AddTriangle(a, a + 1, b + 1);
                vh.AddTriangle(a, b + 1, b);
            }
        }
    }

    /// <summary>
    /// The attunement's pictures, painted once in code when the game starts (white, the shape in alpha, so the UI tints
    /// them): the crystal glyph of the design (its body and its lines, in one frame, so that the two lie exactly on each
    /// other and the heart is the frame's centre), the four-point star, the heart's dot, the soft glow, the diamonds,
    /// the key cap, the veil's gradient and a soft line. Each is painted from its distance function, one pixel of soft
    /// edge, with mipmaps (they show much smaller than they are painted). Kept for the whole run (the quest reloads its scene).
    ///
    /// The project renders in linear colour space, and there a translucent light thing on a dark ground comes out much
    /// brighter, and a dark veil much thinner, than the same alpha in the design's pictures (which are blended as a
    /// browser does, in gamma space). So the design's alphas are converted (Light, Dark below) and the soft pictures
    /// (the glow, the shade, the veil) are painted with the converted falloff: the picture is then the designed one.
    /// The veil's and the backings' own near-black colours are in their pictures, not in the UI's vertex colours:
    /// those are rounded to 8 bits AFTER the conversion to linear, which turns the night's deep blue into a dull teal.
    /// </summary>
    public static class QuestAttuneArt
    {
        /// <summary>The glyph's frame in the glyph's units (its half-height is 1, the heart at 0,0): half the frame's width and height.</summary>
        public const float FrameHalfWidth = 0.56f, FrameHalfHeight = 1.12f;

        /// <summary>The share of the soft line's height that is solid (a line of w pixels is drawn w / LineCore high).</summary>
        public const float LineCore = 0.5f;

        public static Texture2D Body, Lines, Star, Dot, Glow, Shade, Diamond, DiamondOpen, KeyCap, Veil, Line;

        /// <summary>
        /// The rounds' grip pictures (30 Nov): a figure in profile, facing the TV, the wand held out at the height one plays
        /// (GripPlay), and one aiming along the wand at eye level like a rifle (GripEye); a tick and a cross for them.
        /// </summary>
        public static Texture2D GripPlay, GripEye, Tick, Cross;

        /// <summary>True when the game blends in linear colour space (it does): the design's alphas are converted.</summary>
        public static bool LinearSpace { get; private set; }

        /// <summary>The design's night (the veil) and the soft dark behind a text.</summary>
        public static readonly Color Night = new Color(0x04 / 255f, 0x08 / 255f, 0x13 / 255f, 1f);
        public static readonly Color Backing = new Color(0x02 / 255f, 0x06 / 255f, 0x0C / 255f, 1f);

        /// <summary>The alpha that shows a light thing on a dark ground as the design's alpha does in its pictures.</summary>
        public static float Light(float alpha)
        {
            alpha = Mathf.Clamp01(alpha);
            return LinearSpace ? Mathf.GammaToLinearSpace(alpha) : alpha;
        }

        /// <summary>
        /// The alpha that makes a dark thing (the veil, a text's backing) cover as the design's alpha does in its
        /// pictures. (How much shows through depends on how bright the ground is: this is right for a ground of
        /// middling brightness, as the title's castle and clouds are.)
        /// </summary>
        public static float Dark(float alpha)
        {
            alpha = Mathf.Clamp01(alpha);
            const float ground = 0.4f;
            return LinearSpace ? 1f - Mathf.GammaToLinearSpace((1f - alpha) * ground) / Mathf.GammaToLinearSpace(ground) : alpha;
        }

        /// <summary>The Shade picture is painted for a backing of this alpha at its middle (the texts' backings).</summary>
        private const float ShadePeak = 0.8f;

        private static readonly Vector2[] Outline =
        {
            new Vector2(0f, 1f), new Vector2(0.46f, 0.42f), new Vector2(0.46f, -0.42f),
            new Vector2(0f, -1f), new Vector2(-0.46f, -0.42f), new Vector2(-0.46f, 0.42f),
        };

        // the two shoulders, the front face's edges, the four ridges to the points
        private static readonly float[] Facets =
        {
            -0.46f, 0.42f, 0.46f, 0.42f,    -0.46f, -0.42f, 0.46f, -0.42f,
            -0.17f, 0.42f, -0.17f, -0.42f,   0.17f, 0.42f, 0.17f, -0.42f,
            0f, 1f, -0.17f, 0.42f,           0f, 1f, 0.17f, 0.42f,
            0f, -1f, -0.17f, -0.42f,         0f, -1f, 0.17f, -0.42f,
        };

        /// <summary>The veil's alpha by height (design 3.1): v, alpha.</summary>
        private static readonly float[] VeilStops = { 0f, 0.88f, 0.40f, 0.80f, 0.62f, 0.94f, 1f, 0.94f };

        public static void Ensure()
        {
            LinearSpace = QualitySettings.activeColorSpace == ColorSpace.Linear;
            if (Body != null && Lines != null && Star != null && Dot != null && Glow != null && Shade != null && Diamond != null &&
                DiamondOpen != null && KeyCap != null && Veil != null && Line != null && GripPlay != null && GripEye != null &&
                Tick != null && Cross != null) return;

            const int gw = 256, gh = 512;
            float unit = gh / (2f * FrameHalfHeight);                 // pixels per glyph unit
            // an attunement crystal is 86 px high on the reference canvas: outline 3 px, facets 2 px there
            float outlineHalf = 0.5f * 3f / 43f, facetHalf = 0.5f * 2f / 43f;
            Body = Paint("QAttuneBody", gw, gh, true, (x, y) =>
            {
                var p = new Vector2((x - gw * 0.5f) / unit, (y - gh * 0.5f) / unit);
                return 0.5f - Convex(p, Outline) * unit;
            });
            Lines = Paint("QAttuneLines", gw, gh, true, (x, y) =>
            {
                var p = new Vector2((x - gw * 0.5f) / unit, (y - gh * 0.5f) / unit);
                float d = float.MaxValue;
                for (int i = 0; i < Outline.Length; i++)
                    d = Mathf.Min(d, Segment(p, Outline[i], Outline[(i + 1) % Outline.Length]) - outlineHalf);
                for (int i = 0; i < Facets.Length; i += 4)
                    d = Mathf.Min(d, Segment(p, new Vector2(Facets[i], Facets[i + 1]), new Vector2(Facets[i + 2], Facets[i + 3])) - facetHalf);
                return 0.5f - d * unit;
            });

            // the star: four thin rays (tips at 0.94 of the half size, the waist at 0.2 on the diagonals)
            const int ss = 128;
            var star = new Vector2[8];
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f, r = i % 2 == 0 ? 0.94f : 0.2f;
                star[i] = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
            }
            Star = Paint("QAttuneStar", ss, ss, true, (x, y) =>
            {
                var p = new Vector2((x - ss * 0.5f) / (ss * 0.5f), (y - ss * 0.5f) / (ss * 0.5f));
                return 0.5f - Polygon(p, star) * ss * 0.5f;
            });
            const int ds = 64;
            Dot = Paint("QAttuneDot", ds, ds, true, (x, y) =>
            {
                float r = Mathf.Sqrt((x - ds * 0.5f) * (x - ds * 0.5f) + (y - ds * 0.5f) * (y - ds * 0.5f));
                return 0.5f - (r - ds * 0.44f);
            });
            // the soft falloff (1 - r^2)^2: as light on the dark (Glow), and as a dark backing (Shade)
            const int gs = 128;
            Glow = Paint("QAttuneGlow", gs, gs, false, (x, y) => Light(Falloff(x, y, gs)), true);
            Shade = Paint("QAttuneShade", gs, gs, false, (x, y) => Dark(ShadePeak * Falloff(x, y, gs)) / Dark(ShadePeak), true, Backing);
            const int rs = 64;
            Diamond = Paint("QAttuneDiamond", rs, rs, true, (x, y) => 0.5f - Rhombus(x - rs * 0.5f, y - rs * 0.5f, rs * 0.31f, rs * 0.44f));
            DiamondOpen = Paint("QAttuneDiamondOpen", rs, rs, true, (x, y) =>
                0.5f - (Mathf.Abs(Rhombus(x - rs * 0.5f, y - rs * 0.5f, rs * 0.27f, rs * 0.40f)) - rs * 0.055f));
            const int ks = 96;
            KeyCap = Paint("QAttuneKeyCap", ks, ks, true, (x, y) =>
            {
                // a rounded square outline: 22 px across with a 1.5 px line on the reference canvas
                float half = ks * 0.44f, corner = ks * 0.16f, line = 0.5f * 1.5f / 22f * ks * 0.88f;
                float qx = Mathf.Abs(x - ks * 0.5f) - (half - corner), qy = Mathf.Abs(y - ks * 0.5f) - (half - corner);
                float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - corner;
                return 0.5f - (Mathf.Abs(d + line) - line);
            });
            const int vh = 256;
            Veil = Paint("QAttuneVeil", 4, vh, false, (x, y) =>
            {
                float v = y / vh;
                for (int i = 0; i + 3 < VeilStops.Length; i += 2)
                {
                    if (v > VeilStops[i + 2]) continue;
                    float t = Mathf.InverseLerp(VeilStops[i], VeilStops[i + 2], v);
                    return Dark(Mathf.Lerp(VeilStops[i + 1], VeilStops[i + 3], t * t * (3f - 2f * t)));
                }
                return Dark(VeilStops[VeilStops.Length - 1]);
            }, true, Night);
            // the grip pictures: 160 x 200 px, strokes as distance fields (1 px soft edge), y up
            GripPlay = Paint("QAttuneGripPlay", 160, 200, true, (x, y) => Figure(new Vector2(x, y), false));
            GripEye = Paint("QAttuneGripEye", 160, 200, true, (x, y) => Figure(new Vector2(x, y), true));
            Tick = Paint("QAttuneTick", 64, 64, true, (x, y) =>
            {
                var p = new Vector2(x, y);
                return 0.5f - (Mathf.Min(Segment(p, new Vector2(12f, 34f), new Vector2(26f, 18f)), Segment(p, new Vector2(26f, 18f), new Vector2(52f, 48f))) - 4.5f);
            });
            Cross = Paint("QAttuneCross", 64, 64, true, (x, y) =>
            {
                var p = new Vector2(x, y);
                return 0.5f - (Mathf.Min(Segment(p, new Vector2(16f, 16f), new Vector2(48f, 48f)), Segment(p, new Vector2(16f, 48f), new Vector2(48f, 16f))) - 4.5f);
            });
            const int lh = 32;
            Line = Paint("QAttuneLine", 4, lh, false, (x, y) =>
            {
                float t = Mathf.Abs(y - lh * 0.5f) / (lh * 0.5f);     // 0 on the axis, 1 at the edge
                return Mathf.Clamp01((1f - t) / (1f - LineCore));
            });
        }

        private static float Falloff(float x, float y, int size)
        {
            float r = Mathf.Sqrt((x - size * 0.5f) * (x - size * 0.5f) + (y - size * 0.5f) * (y - size * 0.5f)) / (size * 0.5f);
            if (r >= 1f) return 0f;
            float k = 1f - r * r;
            return k * k;
        }

        /// <summary>
        /// A picture of one colour (white unless 'tint' is given) with 'alpha' in its alpha. 'fine': 16 bits a channel
        /// (a soft falloff that ends in very small alphas would band in 8, and a near-black colour would not survive them).
        /// </summary>
        private static Texture2D Paint(string name, int width, int height, bool mips, Func<float, float, float> alpha, bool fine = false, Color? tint = null)
        {
            fine = fine && SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf);
            var texture = new Texture2D(width, height, fine ? TextureFormat.RGBAHalf : TextureFormat.RGBA32, mips)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            Color colour = tint ?? Color.white;
            if (fine)
            {
                // (a float picture is not converted when it is read: its colour is stored as the game blends it)
                if (LinearSpace) colour = colour.linear;
                var colors = new Color[width * height];
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                        colors[y * width + x] = new Color(colour.r, colour.g, colour.b, Mathf.Clamp01(alpha(x + 0.5f, y + 0.5f)));
                texture.SetPixels(colors);
            }
            else
            {
                Color32 c = colour;
                var pixels = new Color32[width * height];
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                        pixels[y * width + x] = new Color32(c.r, c.g, c.b, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha(x + 0.5f, y + 0.5f)) * 255f));
                texture.SetPixels32(pixels);
            }
            texture.Apply(mips, true);
            return texture;
        }

        /// <summary>
        /// A grip picture's alpha at p (px, 160 x 200, y up): a standing figure in profile facing right (the TV). atEye:
        /// the arm raised, the wand at the face and level with the eye (aiming along it); else the forearm forward at
        /// the waist and the wand pointing ahead, a little up (as one plays).
        /// </summary>
        private static float Figure(Vector2 p, bool atEye)
        {
            var shoulder = new Vector2(62f, 148f);
            var hip = new Vector2(62f, 92f);
            float body = Mathf.Min(Segment(p, new Vector2(62f, 154f), hip), Segment(p, hip, new Vector2(50f, 8f)));
            body = Mathf.Min(body, Segment(p, hip, new Vector2(76f, 8f)));
            body = Mathf.Min(body, Segment(p, shoulder, new Vector2(54f, 100f)));      // the other arm, hanging
            Vector2 elbow = atEye ? new Vector2(86f, 150f) : new Vector2(76f, 120f);
            Vector2 hand = atEye ? new Vector2(92f, 166f) : new Vector2(100f, 120f);
            Vector2 tip = atEye ? new Vector2(150f, 169f) : new Vector2(146f, 140f);
            body = Mathf.Min(body, Mathf.Min(Segment(p, shoulder, elbow), Segment(p, elbow, hand)));
            float d = body - 3.4f;
            d = Mathf.Min(d, (p - new Vector2(62f, 170f)).magnitude - 13f);           // the head
            d = Mathf.Min(d, Segment(p, hand, tip) - 2f);                              // the wand
            d = Mathf.Min(d, (p - tip).magnitude - 4.5f);                              // its tip
            return 0.5f - d;
        }

        /// <summary>The distance from p to the segment a-b.</summary>
        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 e = b - a, w = p - a;
            float t = Mathf.Clamp01(Vector2.Dot(w, e) / Mathf.Max(Vector2.Dot(e, e), 1e-8f));
            return (w - e * t).magnitude;
        }

        /// <summary>The signed distance to a convex polygon given clockwise (negative inside): the greatest distance to an edge's line.</summary>
        private static float Convex(Vector2 p, Vector2[] points)
        {
            float d = float.MinValue;
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 a = points[i], e = points[(i + 1) % points.Length] - a;
                var normal = new Vector2(-e.y, e.x).normalized;       // outward for a clockwise polygon (y up)
                d = Mathf.Max(d, Vector2.Dot(p - a, normal));
            }
            return d;
        }

        /// <summary>The signed distance to any simple polygon (negative inside).</summary>
        private static float Polygon(Vector2 p, Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float sign = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i], w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Mathf.Max(Vector2.Dot(e, e), 1e-8f));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) sign = -sign;
            }
            return sign * Mathf.Sqrt(d);
        }

        /// <summary>The signed distance to a rhombus with half-axes a (x) and b (y), about 0,0 (exact along its edges).</summary>
        private static float Rhombus(float x, float y, float a, float b)
        {
            return (Mathf.Abs(x) / a + Mathf.Abs(y) / b - 1f) * (a * b / Mathf.Sqrt(a * a + b * b));
        }
    }
}
