// Additive effect shader for particles, glow cards, ribbons and trails.
// colour = texture x HDR tint x vertex colour; fades near geometry, near the camera and in fog.
Shader "Arena/FX/Additive"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (1, 1, 1, 1)
        _SoftFade ("Soft fade distance (0 = off)", Float) = 0.3
        _NearFade ("Near camera fade distance (0 = off)", Float) = 0
        _Erode ("Noise erosion by vertex alpha", Range(0, 1)) = 0
        _NoiseScale ("Erosion noise tiling", Float) = 1.5
        _Scroll ("UV scroll (xy per second)", Vector) = (0, 0, 0, 0)
        _MoonMask ("Only visible in moon beams", Range(0, 1)) = 0
        _Wipe ("Radial wipe (1 = all visible)", Range(0, 1)) = 1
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
            #include "ArenaCommon.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float4 _Scroll;
                float _SoftFade;
                float _NearFade;
                float _Erode;
                float _NoiseScale;
                float _MoonMask;
                float _Wipe;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float4 uv : TEXCOORD0;          // xy = texture uv, zw = raw uv
                float4 worldAndDepth : TEXCOORD1; // xyz = world position, w = eye depth
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.color = input.color;
                o.uv.xy = input.uv * _MainTex_ST.xy + _MainTex_ST.zw + _Scroll.xy * _Time.y;
                o.uv.zw = input.uv;
                o.worldAndDepth = float4(positionWS, -TransformWorldToView(positionWS).z);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.xy);
                float alpha = tex.a * i.color.a;

                // Erosion: as the vertex alpha falls, the noise eats holes instead of the whole sprite fading.
                if (_Erode > 0.0)
                {
                    float n = ArenaNoise(i.uv.zw * _NoiseScale + i.color.rg * 3.7);
                    float cut = (1.0 - i.color.a) * 1.05;
                    float eroded = tex.a * smoothstep(cut - 0.05, cut + 0.25, n * 0.7 + tex.a * 0.5);
                    alpha = lerp(alpha, eroded, _Erode);
                }

                // Radial wipe around the quad centre (rune circles drawing themselves).
                if (_Wipe < 1.0)
                {
                    float2 c = i.uv.zw - 0.5;
                    float angle = atan2(c.x, c.y) / 6.2831853 + 0.5;
                    alpha *= smoothstep(_Wipe + 0.02, _Wipe - 0.02, angle) * step(0.001, _Wipe);
                }

                float eyeDepth = i.worldAndDepth.w;
                alpha *= ArenaDepthFade(i.positionCS, eyeDepth, _SoftFade);
                if (_NearFade > 0.0) alpha *= saturate((eyeDepth - 0.08) / _NearFade);
                if (_MoonMask > 0.0) alpha *= lerp(1.0, ArenaMoonMask(i.worldAndDepth.xyz, 1.0) * _ArenaShaftBoost, _MoonMask);

                half3 rgb = tex.rgb * i.color.rgb * _Color.rgb * (alpha * _Color.a);
                rgb *= ArenaFogFade(i.fog);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }
    }
}
