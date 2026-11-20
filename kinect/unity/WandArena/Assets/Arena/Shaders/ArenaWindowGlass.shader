// The glowing stained-glass windows: an unlit cutout card on the end wall. _ArenaWindowBoost (global)
// makes the glass flare during a lightning flash.
Shader "Arena/WindowGlass"
{
    Properties
    {
        _MainTex ("Glass (rgb) and cutout (a)", 2D) = "white" {}
        [HDR] _Color ("Glow", Color) = (3.5, 3.5, 3.5, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "ArenaCommon.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
            CBUFFER_END
            float _ArenaWindowBoost;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                clip(tex.a - 0.5);
                half3 rgb = tex.rgb * _Color.rgb * max(_ArenaWindowBoost, 0.05);
                // Fog thins the glow a little but never tints it: the windows are the light source.
                rgb *= lerp(1.0, ArenaFogFade(i.fog), 0.5);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }
    }
}
