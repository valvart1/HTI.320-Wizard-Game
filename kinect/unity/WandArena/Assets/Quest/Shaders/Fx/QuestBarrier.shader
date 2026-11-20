// The magical barrier: a wall of slowly flowing runes and hexagonal cells. QuestBarrierFx.cs animates it.
//  - runes drift up and down in columns, the cells breathe, a slow shimmer runs through all of it
//  - brighter along its border (the stone frame) and a hand's width from the floor and walls, but it fades
//    to nothing where it touches them (depth fade), so there is no hard cut line
//  - Disintegration: cracks of light run out from _Origin (_CrackRadius), then a white-hot front runs outward
//    from the same point (_Burn) and the cells behind it let go one by one
// The mesh is the unit quad (uv 0..1) scaled to the wall's size; _Size tells the shader that size in metres.
// Blending is premultiplied: rgb is light added to the picture, alpha is how much the wall veils what is behind.
Shader "Quest/Barrier"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1.6, 1.0, 3.2, 1)
        [HDR] _HotColor ("Crack and burn-edge colour", Color) = (6, 5, 8, 1)
        _RuneTex ("Rune atlas (4x4 glyphs, shape in alpha)", 2D) = "black" {}
        _NoiseTex ("Noise (r = fbm, g = finer fbm)", 2D) = "gray" {}
        _CrackTex ("Cracks around a centre, coarse (rgb)", 2D) = "black" {}
        _CrackTexB ("Cracks around a centre, fine (rgb)", 2D) = "black" {}
        _Size ("Wall size in metres (width, height)", Vector) = (4.4, 4.6, 0, 0)
        _CellSize ("Hex cell size (m)", Float) = 0.55
        _RuneSize ("Rune size (m)", Float) = 0.42
        _Veil ("How much the wall hides what is behind it", Range(0, 1)) = 0.3
        _SoftFade ("Soft fade distance at floor and walls (m)", Float) = 0.3
        _Level ("Overall brightness", Float) = 1
        _Highlight ("Aimed at (0..1)", Float) = 0
        _Origin ("Disintegration origin (m from the wall's centre)", Vector) = (0, 0, 0, 0)
        _CrackRadius ("How far the cracks have run (m)", Float) = 0
        _CrackGlow ("Crack brightness", Float) = 0
        _Burn ("Burnt-away radius (m); -2 = intact", Float) = -2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Assets/Arena/Shaders/ArenaCommon.hlsl"

            TEXTURE2D(_RuneTex);    SAMPLER(sampler_RuneTex);
            TEXTURE2D(_NoiseTex);   SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_CrackTex);   SAMPLER(sampler_CrackTex);
            TEXTURE2D(_CrackTexB);  SAMPLER(sampler_CrackTexB);
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _HotColor;
                float4 _Size;
                float4 _Origin;
                float _CellSize;
                float _RuneSize;
                float _Veil;
                float _SoftFade;
                float _Level;
                float _Highlight;
                float _CrackRadius;
                float _CrackGlow;
                float _Burn;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.uv = input.uv;
                o.eyeDepth = -TransformWorldToView(positionWS).z;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float HexDistance(float2 p)
            {
                p = abs(p);
                return max(dot(p, float2(0.5, 0.8660254)), p.x);
            }

            // xy = position inside the cell, zw = cell id (its centre).
            float4 HexCell(float2 uv)
            {
                const float2 r = float2(1.0, 1.7320508);
                const float2 h = r * 0.5;
                float2 a = uv - r * floor(uv / r) - h;
                float2 b = (uv - h) - r * floor((uv - h) / r) - h;
                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                return float4(gv, uv - gv);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = (i.uv - 0.5) * _Size.xy;         // metres on the wall, from its centre
                float t = _Time.y;

                // ---- the frame: brighter toward the border
                float2 toEdge = _Size.xy * 0.5 - abs(p);
                float frame = exp(-min(toEdge.x, toEdge.y) * 2.5);

                // ---- a slow shimmer: two noise fields sliding over each other
                float n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p * 0.11 + float2(t * 0.013, t * 0.031)).r;
                float n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p * 0.17 + float2(-t * 0.021, t * 0.009)).g;
                float shimmer = n1 * n2 * 2.0;

                // ---- hexagonal cells: thin lines, and each cell breathes at its own pace
                float4 cell = HexCell(p / _CellSize);
                float cellEdge = 0.5 - HexDistance(cell.xy);            // 0 on the border, 0.5 in the middle
                float id = ArenaHash21(cell.zw + 17.0);
                float lines = smoothstep(0.045, 0.01, cellEdge);
                float breathe = 0.5 + 0.5 * sin(t * (0.5 + id * 1.2) + id * 40.0);
                float fill = breathe * breathe * breathe * 0.22;

                // ---- runes: a grid of glyphs; every column drifts up or down at its own speed
                float2 g = p / _RuneSize;
                float2 gradX = ddx(g) * 0.25, gradY = ddy(g) * 0.25;    // taken before frac(): no seams between glyphs
                float column = floor(g.x);
                g.y += t * (ArenaHash21(float2(column, 3.0)) - 0.5) * 0.5 + ArenaHash21(float2(column, 9.0)) * 16.0;
                float2 rc = floor(g);
                float rh = ArenaHash21(rc + 0.5);
                float glyph = 4.0 + floor(ArenaHash21(rc + 5.3) * 11.99);   // cells 4..15 of the atlas are the decorative runes
                float2 atlasUv = (float2(fmod(glyph, 4.0), floor(glyph * 0.25)) + frac(g)) * 0.25;
                float rune = SAMPLE_TEXTURE2D_GRAD(_RuneTex, sampler_RuneTex, atlasUv, gradX, gradY).a;
                float twinkle = 0.5 + 0.5 * sin(t * (0.6 + rh * 1.7) + rh * 60.0);
                rune *= step(0.45, rh) * (0.25 + 0.75 * twinkle * twinkle);     // about half the places hold a rune

                // Aimed at: the lattice and the border light up, so the wall visibly answers the wand. Only a
                // little: the pointer rests on the wall most of the time, and a wall that is washed out to
                // white hides the sanctum and the crystal behind it, which are the reason to break it.
                float glow = lines * (0.36 + 0.22 * _Highlight) + fill * (1.0 + 0.3 * _Highlight) + rune * 1.5 + shimmer * 0.25
                           + frame * (0.55 + 0.5 * _Highlight);
                float veil = _Veil * saturate(0.55 + shimmer * 0.5 + frame * 0.6);

                // ---- disintegration (skipped while the wall is intact)
                float3 hot = 0.0;
                float gone = 0.0;
                if (_CrackGlow > 0.0 || _Burn > -1.0)
                {
                    float2 q = p - _Origin.xy;
                    float dist = length(q);
                    // Two crack drawings around the origin; the second is turned by 60 degrees and larger.
                    float crack = SAMPLE_TEXTURE2D(_CrackTex, sampler_CrackTex, q / 5.0 + 0.5).r;
                    float2 turned = float2(q.x * 0.5 - q.y * 0.8660254, q.x * 0.8660254 + q.y * 0.5);
                    crack = max(crack, SAMPLE_TEXTURE2D(_CrackTexB, sampler_CrackTexB, turned / 7.5 + 0.5).r * 0.85);
                    float reach = smoothstep(_CrackRadius, _CrackRadius - 0.5, dist);
                    float tip = 1.0 + 2.0 * smoothstep(_CrackRadius - 0.9, _CrackRadius - 0.2, dist);   // the running end is the brightest
                    crack *= reach;

                    // The fire front is ragged (noise) and runs ahead along the cracks. Behind it the wall does not
                    // melt evenly: each hexagonal cell glows hot and then lets go as a whole, a little before or
                    // after the front reaches its middle (QuestBarrierFx.cs sends a shard flying from the same place).
                    float burning = step(-1.0, _Burn);
                    float burn = _Burn - (dist + (n2 - 0.5) * 1.1 - crack * 0.7);         // above 0 = the front has passed
                    float cellBurn = _Burn - (length(cell.zw * _CellSize - _Origin.xy) + (id - 0.5) * 0.5);
                    gone = smoothstep(0.0, 0.05, cellBurn) * burning;
                    float rim = exp(-abs(burn) * 16.0) * burning;                         // the white-hot line of the front
                    float heat = saturate(1.0 + cellBurn * 1.6) * burning;                // a cell glows hotter just before it goes
                    hot = (_HotColor.rgb * (crack * tip * _CrackGlow + rim * 1.2 + heat * heat * heat * 0.3)
                           + _Color.rgb * heat * heat * 1.2) * (1.0 - gone);
                }

                // ---- where the wall meets stone: fade out at the contact, a seam of light just before it
                float2 screenUv = GetNormalizedScreenSpaceUV(i.positionCS);
                float behind = LinearEyeDepth(SampleSceneDepth(screenUv), _ZBufferParams) - i.eyeDepth;   // metres to the scene behind the wall
                float soft = saturate(behind / max(_SoftFade, 0.001));
                float seam = soft * exp(-behind * 3.0);

                float level = _Level * (1.0 + _Highlight * 0.1);
                float3 rgb = _Color.rgb * (glow + seam * 1.2) * level * (1.0 - gone) + hot;
                float fade = soft * ArenaFogFade(i.fog);
                return half4(rgb * fade, veil * (1.0 - gone) * saturate(_Level) * fade);
            }
            ENDHLSL
        }
    }
}
