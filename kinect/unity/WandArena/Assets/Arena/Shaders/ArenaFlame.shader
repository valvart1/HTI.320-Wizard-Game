// Candle and brazier flames. One mesh holds every flame as a quad whose four vertices all sit at the flame's
// base; the vertex shader spreads them into a quad that turns around the up axis to face the camera.
// Vertex data: uv0 = corner (0..1), uv1 = (width, height) in metres,
//              colour = (phase, ignite delay 0..1, turbulence 0..1, brightness).
// Globals from RoomReactions.cs:
//   _ArenaFlameIgnite  0 = all out, above 1.2 = all lit; flames light up near to far (the start of the show)
//   _ArenaFlameWake    0 = resting (small, dim), above 1.2 = awake; also a wave from near to far (player present)
//   _ArenaFlameDim, _ArenaFlameStretch  brightness and height multipliers for spell reactions
//   _ArenaFlameLean    xyz = world point the flames lean toward, w = how far (metres)
Shader "Arena/Flame"
{
    Properties
    {
        [HDR] _CoreColor ("Core", Color) = (6, 5.8, 5.1, 1)
        [HDR] _MidColor ("Body", Color) = (4, 2.2, 0.6, 1)
        [HDR] _EdgeColor ("Edge", Color) = (1.5, 0.35, 0.05, 1)
        _FlickerSpeed ("Flicker speed", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "ArenaCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _MidColor;
                float4 _EdgeColor;
                float _FlickerSpeed;
            CBUFFER_END
            float _ArenaFlameIgnite;
            float _ArenaFlameWake;
            float _ArenaFlameDim;
            float _ArenaFlameStretch;
            float4 _ArenaFlameLean;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 size : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;      // xy = corner, z = phase, w = turbulence
                float2 lit : TEXCOORD1;     // x = lit amount, y = fog
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 base = TransformObjectToWorld(input.positionOS.xyz);
                float phase = input.color.r * 6.2831853;
                float t = _Time.y * _FlickerSpeed;

                // Lit amount: the ignite wave passes each flame at its own delay.
                float lit = saturate((_ArenaFlameIgnite - input.color.g) * 6.0);
                // The wake wave lifts a resting flame to full size, with a short flare as it passes.
                float wake = (_ArenaFlameWake - input.color.g) * 6.0;
                float awake = saturate(wake);
                float front = exp(-(wake - 0.5) * (wake - 0.5) * 6.0) * step(0.0, wake);
                float dim = _ArenaFlameDim * lerp(0.4, 1.0, awake) * (1.0 + 0.7 * front) *
                            (0.9 + 0.1 * sin(t * 9.0 + phase * 3.0));

                float3 toCamera = _WorldSpaceCameraPos - base;
                float3 right = normalize(cross(float3(0, 1, 0), toCamera));
                float width = input.size.x * (0.9 + 0.1 * lit);
                float height = input.size.y * _ArenaFlameStretch * lerp(0.2, 1.0, lit) *
                               lerp(0.55, 1.0, awake) * (1.0 + 0.3 * front) * (0.92 + 0.08 * sin(t * 6.0 + phase));
                float up = input.uv.y;

                float3 p = base + right * ((input.uv.x - 0.5) * width) + float3(0, 1, 0) * (up * height);
                // The tip sways, and leans toward the lean point (the wand while a spell charges).
                float sway = sin(t * 4.3 + phase) * 0.12 + sin(t * 7.1 + phase * 1.7) * 0.06;
                p += right * (sway * width * up * up);
                float3 lean = _ArenaFlameLean.xyz - base;
                lean.y = 0.0;
                float leanLength = max(length(lean), 0.001);
                p += (lean / leanLength) * (_ArenaFlameLean.w * up * up * saturate(4.0 / leanLength));

                o.positionCS = TransformWorldToHClip(p);
                o.uv = float4(input.uv, phase, input.color.b);
                o.lit = float2(lit * dim * input.color.a, ComputeFogFactor(o.positionCS.z));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float x = i.uv.x * 2.0 - 1.0;
                float y = i.uv.y;
                float t = _Time.y * _FlickerSpeed;

                // Noise scrolling upward bends the flame; stronger toward the tip and for braziers.
                float n = ArenaNoise(float2(x * 0.25 + i.uv.z, y * 0.5 - t * 0.9 + i.uv.z));
                x += (n - 0.5) * (0.25 + i.uv.w) * y;

                // Teardrop: round at the base, pointed at the tip.
                float halfWidth = 0.62 * smoothstep(0.0, 0.16, y) * pow(saturate(1.0 - y), 0.65);
                float d = abs(x) / max(halfWidth, 0.001);
                float body = saturate(1.0 - d);
                body *= smoothstep(0.0, 0.05, y);

                // Hot core low in the flame, cooler edge and tip.
                float heat = body * lerp(1.3, 0.55, y);
                half3 rgb = lerp(_EdgeColor.rgb, _MidColor.rgb, smoothstep(0.05, 0.45, heat));
                rgb = lerp(rgb, _CoreColor.rgb, smoothstep(0.45, 0.95, heat));
                // A real candle flame is dim and bluish right above the wick.
                rgb = lerp(rgb, half3(0.25, 0.4, 1.2), (1.0 - smoothstep(0.0, 0.22, y)) * 0.6);
                // Brazier flames break up toward the tip.
                float tear = lerp(1.0, smoothstep(0.25, 0.75, n + (1.0 - y) * 0.8), i.uv.w);

                float alpha = smoothstep(0.0, 0.35, body) * tear * i.lit.x;
                return half4(rgb * alpha * ArenaFogFade(i.lit.y), 1.0);
            }
            ENDHLSL
        }
    }
}
