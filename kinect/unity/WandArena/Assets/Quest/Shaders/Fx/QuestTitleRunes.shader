// The title's rune circle (design C's circle, drawn in the shader so its lines stay sharp at any size): the outer
// ring, a dotted ring that turns, a second ring, a band of runes turning slowly (the arena's T_RuneRingB), an inner
// ring holding a hexagram that turns the other way, ticks at the four diagonal points, and four nodes at the top,
// right, bottom and left with the spells' gesture icons from the HUD's atlas (T_QGestureIcons: 0 thrust = Ignite,
// 1 circle = Shield, 2 zigzag = Disintegration, 3 swipe up = Levitation; decision 48, one gesture, one spell; the
// builder sets each node's colour to its spell's). Two soft highlights orbit the rings.
// The mesh is the arena's Quad (unit quad, uv 0..1, facing -z); the drawing works in the mockup's units: the quad
// is 120 x 120 (the outer ring at radius 47), its middle 0, y up. QuestTitleFx drives:
//   _Reveal  0..1  the circle draws itself in from the top, clockwise (a player stands ready)
//   _Trace   0..1  the start: a bright head runs once round from the top; behind it the lines burn bright
//   _Flare   0..    extra light and width at the end of the trace
//   _Burst   0..1  the circle widens, its lines break into short pieces that go out (the sparks are particles)
//   _Alpha   0..1  overall
// Premultiplied alpha: the lines add light (alpha 0), the nodes' dark discs and a faint veil darken what is behind.
Shader "Quest/TitleRunes"
{
    Properties
    {
        _IconTex ("Gesture icons (QuestHudAtlas, shape in alpha)", 2D) = "white" {}
        _RuneTex ("Ring of runes (alpha)", 2D) = "black" {}
        [HDR] _Color ("Lines", Color) = (1.2, 1.0, 2.0, 1)
        [HDR] _TraceColor ("Traced lines", Color) = (3.2, 2.9, 4.6, 1)
        [HDR] _Rune0 ("Top rune (Ignite)", Color) = (2.6, 1.2, 0.36, 1)
        [HDR] _Rune1 ("Right rune (Shield, circle)", Color) = (2.2, 2.3, 2.45, 1)
        [HDR] _Rune2 ("Bottom rune (Disintegration)", Color) = (1.6, 1.0, 2.8, 1)
        [HDR] _Rune3 ("Left rune (Levitation, swipe up)", Color) = (1.0, 1.65, 2.6, 1)
        _Width ("Line width factor", Float) = 1.25
        _Glow ("Soft glow round the lines", Float) = 0.26
        _Veil ("Darkening inside the circle", Range(0, 1)) = 0.08
        _Reveal ("Drawn in (0..1)", Range(0, 1)) = 1
        _Trace ("Trace (0..1)", Range(0, 1)) = 0
        _Flare ("Flare", Float) = 0
        _Burst ("Burst (0..1)", Range(0, 1)) = 0
        _Alpha ("Alpha", Range(0, 1)) = 1
        _NoiseTex ("Noise (r = fbm)", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+40" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_IconTex); SAMPLER(sampler_IconTex);
            TEXTURE2D(_RuneTex); SAMPLER(sampler_RuneTex);
            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _TraceColor;
                float4 _Rune0;
                float4 _Rune1;
                float4 _Rune2;
                float4 _Rune3;
                float _Width;
                float _Glow;
                float _Veil;
                float _Reveal;
                float _Trace;
                float _Flare;
                float _Burst;
                float _Alpha;
            CBUFFER_END

            static const float TAU = 6.2831853;
            static const float NodeR = 43.5;        // the nodes' centres
            static const float NodeSize = 5.2;      // their discs' radius
            static const float IconHalf = 4.3;      // half the icon's box
            static const float RuneHalf = 40.0;     // T_RuneRingB's half size in the drawing (its outer circle at about 39)

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 p : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.p = (input.uv - 0.5) * 120.0;     // room round the drawing for the burst to widen into
                return o;
            }

            // A line of half-width w at distance d, anti-aliased over about a pixel (px = units per pixel).
            float Stroke(float d, float w, float px)
            {
                float core = 1.0 - smoothstep(w - px * 0.5, w + px * 0.75, d);
                return core * saturate(w * 2.0 / max(px * 1.2, 1e-4));    // thinner than a pixel: fainter, not flickering
            }

            float Halo(float d, float w)
            {
                return exp(-max(d - w, 0.0) / 0.8) * _Glow;
            }

            float2 Rotate(float2 p, float a)
            {
                float c = cos(a), s = sin(a);
                return float2(p.x * c - p.y * s, p.x * s + p.y * c);
            }

            float Segment(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a, ba = b - a;
                float h = saturate(dot(pa, ba) / max(dot(ba, ba), 1e-5));
                return length(pa - ba * h);
            }

            // Distance to an equilateral triangle's edges (circumradius R, one corner at angle a0 from the top).
            float Triangle(float2 p, float R, float a0)
            {
                float d = 1e5;
                [unroll] for (int k = 0; k < 3; k++)
                {
                    float a = a0 + k * TAU / 3.0, b = a0 + (k + 1) * TAU / 3.0;
                    d = min(d, Segment(p, float2(sin(a), cos(a)) * R, float2(sin(b), cos(b)) * R));
                }
                return d;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 p = i.p / (1.0 + 0.18 * _Burst);            // the burst widens the circle
                float px = max(fwidth(i.p.x), fwidth(i.p.y));
                float r = length(p);
                float angle = frac(atan2(p.x, p.y) / TAU + 1.0);     // 0 at the top, growing clockwise
                float w = _Width * (1.0 + 0.5 * _Flare);

                // ---- the nodes: four discs at the cardinal points; the rings stop short of them
                bool side = abs(p.x) > abs(p.y);
                float2 node = side ? float2(sign(p.x) * NodeR, 0.0) : float2(0.0, sign(p.y) * NodeR);
                int nodeIndex = side ? (p.x > 0.0 ? 1 : 3) : (p.y > 0.0 ? 0 : 2);
                float dn = length(p - node);
                float clear = smoothstep(NodeSize + 0.4, NodeSize + 1.1, dn);

                // ---- the trace: the lines behind the head burn bright (and wider), most of all just behind it
                float traced = 0.0, head = 0.0;
                if (_Trace > 0.0)
                {
                    traced = smoothstep(_Trace + 0.002, _Trace - 0.01, angle) * smoothstep(0.0, 0.01, angle);
                    float behind = frac(_Trace - angle + 1.0);
                    float tail = exp(-behind / 0.22);
                    traced *= 0.45 + 0.55 * tail;
                    head = _Trace < 1.0 ? exp(-behind / 0.02) * (smoothstep(4.0, 0.0, abs(r - 47.0)) + smoothstep(3.5, 0.0, abs(r - 40.5)) * 0.7) : 0.0;
                    traced = max(traced, step(1.0, _Trace) * 0.75);
                }
                float wo = w * (1.0 + 0.8 * traced);

                // ---- outer lines (rings that the trace and the orbiting highlights run along)
                float outer = 0.0, inner = 0.0, glow = 0.0;
                float d;
                d = abs(r - 47.0);  outer += Stroke(d, 0.25 * wo, px) * clear;       glow += Halo(d, 0.25 * wo) * clear;
                d = abs(r - 40.5);  outer += Stroke(d, 0.2 * wo, px) * clear;        glow += Halo(d, 0.2 * wo) * clear * 0.7;
                float along = (angle + t * 0.012) * TAU * 44.0;                     // the dotted ring turns slowly clockwise
                float dash = smoothstep(0.55, 0.25, abs(frac(along / 2.2) * 2.2 - 0.6));
                d = abs(r - 44.0);  outer += Stroke(d, 0.16 * wo, px) * dash * clear;
                float eighth = frac(angle * 8.0 + 0.5) - 0.5;                       // ticks at the diagonals
                float diagonal = step(0.2, abs(frac(angle * 4.0 + 0.5) - 0.5));
                d = abs(eighth) * (TAU / 8.0) * r;
                outer += Stroke(d, 0.17 * wo, px) * step(42.6, r) * step(r, 48.2) * diagonal;
                d = abs(dn - NodeSize);
                outer += Stroke(d, 0.17 * w, px);                                   // the nodes' rims
                glow += Halo(d, 0.17 * w) * 0.5;

                // ---- inner drawing: the ring of runes (turning clockwise), the inner ring, the hexagram (turning back)
                float spin = t * 0.03;
                float2 ru = Rotate(p, spin) / (2.0 * RuneHalf) + 0.5;
                float runes = SAMPLE_TEXTURE2D(_RuneTex, sampler_RuneTex, ru).a * step(r, RuneHalf);
                inner += runes * 0.8;
                d = abs(r - 29.0);  inner += Stroke(d, 0.15 * w, px) * 0.8;        glow += Halo(d, 0.15 * w) * 0.4;
                float back = -t * 0.045;
                d = min(Triangle(p, 29.0, back), Triangle(p, 29.0, back + TAU / 6.0));
                inner += Stroke(d, 0.12 * w, px) * 0.6;
                d = abs(r - 5.0);   inner += Stroke(d, 0.1 * w, px) * 0.35;         // a small ring at the heart

                // ---- the reveal: drawn in clockwise from the top; the inner drawing follows a little later
                float drawn = smoothstep(_Reveal * 1.08 + 0.002, _Reveal * 1.08 - 0.03, angle);
                float innerIn = saturate(_Reveal * 1.6 - 0.6);
                float rh = (angle - _Reveal * 1.08) / 0.012;
                float revealHead = exp(-rh * rh) * step(0.001, _Reveal) * step(_Reveal, 0.98)
                                 * (smoothstep(1.5, 0.0, abs(r - 47.0)) + smoothstep(1.5, 0.0, abs(r - 40.5)));

                // ---- two soft highlights orbiting the rings, so the circle never stands still
                float orbit = pow(saturate(0.5 + 0.5 * cos((angle - t * 0.07) * TAU * 2.0)), 8.0);
                float hum = 1.0 + 0.6 * orbit + 0.08 * sin(t * 1.7);

                // ---- the burst breaks the lines into short pieces that go out one by one: the circle is cut into
                //      160 pieces round and bands across, each with its own moment
                float breakUp = 1.0;
                if (_Burst > 0.0)
                {
                    float2 cell = float2(floor(angle * 160.0), floor(r / 2.5));
                    float h = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
                    breakUp = saturate((h - _Burst * 1.1) * 8.0 + 0.5);
                }

                float3 base = _Color.rgb * hum;
                float3 hot = _TraceColor.rgb;
                // The lines' cores break into pieces; their soft glow fades as a whole (a glow cut into pieces would
                // leave dark holes in the light round it).
                float3 color = (lerp(base, hot, traced) * outer * drawn + lerp(base * 0.85, hot * 0.7, traced) * inner * innerIn) * breakUp
                             + base * glow * (drawn * 0.8 + innerIn * 0.2) * (1.0 + traced * 0.6) * (1.0 - _Burst);
                color *= 1.0 + _Flare * 1.2;
                color += hot * (head * 4.0 + revealHead * 1.0);

                // ---- the icons in the nodes
                float alpha = 0.0;
                float nodeAngle = nodeIndex * 0.25;
                float nodeShown = smoothstep(nodeAngle - 0.01, nodeAngle + 0.03, _Reveal * 1.08);
                float2 iconUv = (p - node) / (2.0 * IconHalf) + 0.5;
                if (all(iconUv > 0.0) && all(iconUv < 1.0))
                {
                    float2 cellUv = float2((nodeIndex + iconUv.x) * 0.25, 0.75 + iconUv.y * 0.25);
                    float icon = SAMPLE_TEXTURE2D(_IconTex, sampler_IconTex, cellUv).a;
                    float4 tint = nodeIndex == 0 ? _Rune0 : nodeIndex == 1 ? _Rune1 : nodeIndex == 2 ? _Rune2 : _Rune3;
                    // A node blazes up as the trace's head reaches it.
                    float lit = _Trace > nodeAngle - 0.005 ? 1.0 + 2.2 * exp(-(_Trace - nodeAngle) / 0.07) : 1.0;
                    float pulse = 0.85 + 0.15 * sin(t * 2.1 + nodeIndex * 1.7);
                    color += tint.rgb * icon * lit * pulse * nodeShown * (1.0 + _Flare) * (1.0 - _Burst);
                }
                // The nodes' dark discs, with a faint glow of the rune's colour inside.
                float disc = 1.0 - smoothstep(NodeSize - 0.3, NodeSize + 0.2, dn);
                float4 runeTint = nodeIndex == 0 ? _Rune0 : nodeIndex == 1 ? _Rune1 : nodeIndex == 2 ? _Rune2 : _Rune3;
                float fadeOut = 1.0 - _Burst;
                color += runeTint.rgb * disc * 0.05 * nodeShown * fadeOut;
                alpha += disc * 0.8 * nodeShown * fadeOut;
                // A faint veil inside the circle, so the lines read over the castle.
                alpha += _Veil * (1.0 - smoothstep(44.0, 47.5, r)) * (0.4 + 0.6 * smoothstep(0.0, 40.0, r)) * drawn * fadeOut;

                return half4(color * _Alpha, saturate(alpha) * _Alpha);
            }
            ENDHLSL
        }
    }
}
