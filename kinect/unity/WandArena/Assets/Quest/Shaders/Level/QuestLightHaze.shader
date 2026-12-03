// A sheet of lit air: a slice of moonbeam, a fog bank across a doorway or down in the pit, a glow behind
// something. Additive: colour x a soft-edged shape x slowly drifting noise. The sheet fades out where it meets
// geometry and near the camera, so it never shows as a flat card. It needs no texture of its own: the noise is
// the arena's shared tiling noise (_ArenaNoiseTex, set by MoonBeams.cs).
// The colour is called _Color so RoomReactions (warm glows) and QuestLighting (restored glows) can dim it.
Shader "Quest/Light/Haze"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Edge ("Soft edges as a part of the card: x sides, y bottom, z top; w = 1 makes it round", Vector) = (1, 0.2, 0.2, 0)
        _Noise ("Noise: xy = tiling across the card, z = amount 0..1, w = contrast (1 = soft, 3 = wisps)", Vector) = (1, 1, 0.6, 1)
        _Scroll ("Noise drift (xy, card sizes per second)", Vector) = (0.01, 0, 0, 0)
        _SoftFade ("Fade where it meets geometry (m)", Float) = 1
        _NearFade ("Fade near the camera (m)", Float) = 2.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Assets/Arena/Shaders/ArenaCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _Edge;
                float4 _Noise;
                float4 _Scroll;
                float _SoftFade;
                float _NearFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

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

            half4 frag(Varyings i) : SV_Target
            {
                // The shape: a box with soft sides, bottom and top, or a soft disc.
                float across = abs(i.uv.x - 0.5) * 2.0;
                float box = smoothstep(1.0, 1.0 - max(_Edge.x, 0.001), across)
                          * smoothstep(0.0, max(_Edge.y, 0.001), i.uv.y)
                          * smoothstep(1.0, 1.0 - max(_Edge.z, 0.001), i.uv.y);
                float disc = saturate(1.0 - length(i.uv - 0.5) * 2.0);
                float shape = lerp(box, disc * disc * (3.0 - 2.0 * disc), step(0.5, _Edge.w));

                // Two layers of noise drifting against each other: about 1 on average, so the noise only
                // moves the light around inside the sheet.
                float2 drift = _Scroll.xy * _Time.y;
                float2 uv = i.uv * _Noise.xy;
                float a = SAMPLE_TEXTURE2D(_ArenaNoiseTex, sampler_ArenaNoiseTex, uv + drift).r;
                float b = SAMPLE_TEXTURE2D(_ArenaNoiseTex, sampler_ArenaNoiseTex, uv * 1.7 + 0.37 - drift * 0.6).g;
                float alpha = shape * lerp(1.0, pow(max(a + b, 0.0001), _Noise.w), _Noise.z);

                alpha *= ArenaDepthFade(i.positionCS, i.eyeDepth, _SoftFade);
                if (_NearFade > 0.0) alpha *= saturate((i.eyeDepth - 0.08) / _NearFade);
                return half4(_Color.rgb * (alpha * _Color.a * ArenaFogFade(i.fog)), 1.0);
            }
            ENDHLSL
        }
    }
}
