// Alpha-blended effect shader for smoke, dust clouds and blob shadows.
// _Lit = 1: the tint is lit by the ambient light, by the moon where the particle is inside a beam,
// and by the global lightning flash. _Lit = 0: plain tint (blob shadows).
Shader "Arena/FX/Alpha"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Lit ("Lit by ambient + moon beams", Range(0, 1)) = 1
        _SoftFade ("Soft fade distance (0 = off)", Float) = 0.4
        _NearFade ("Near camera fade distance (0 = off)", Float) = 0.6
        _Erode ("Noise erosion by vertex alpha", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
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
                float _Lit;
                float _SoftFade;
                float _NearFade;
                float _Erode;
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
                float4 uv : TEXCOORD0;
                float4 worldAndDepth : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.color = input.color;
                o.uv.xy = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.uv.zw = input.uv;
                o.worldAndDepth = float4(positionWS, -TransformWorldToView(positionWS).z);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.xy);
                float alpha = tex.a * i.color.a * _Color.a;
                if (_Erode > 0.0)
                {
                    float n = ArenaNoise(i.uv.zw * 1.3 + i.color.rg * 3.7);
                    float cut = (1.0 - i.color.a) * 1.05;
                    float eroded = tex.a * _Color.a * smoothstep(cut - 0.05, cut + 0.3, n * 0.7 + tex.a * 0.5);
                    alpha = lerp(alpha, eroded, _Erode);
                }

                float eyeDepth = i.worldAndDepth.w;
                alpha *= ArenaDepthFade(i.positionCS, eyeDepth, _SoftFade);
                if (_NearFade > 0.0) alpha *= saturate((eyeDepth - 0.1) / _NearFade);

                half3 rgb = tex.rgb * i.color.rgb * _Color.rgb;
                if (_Lit > 0.0)
                {
                    float moon = ArenaMoonMask(i.worldAndDepth.xyz, 2.0);
                    half3 light = _ArenaAmbient.rgb + moon * _ArenaMoonColor.rgb + _ArenaFlash;
                    rgb = lerp(rgb, rgb * light, _Lit);
                }
                rgb = MixFog(rgb, i.fog);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
