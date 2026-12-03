// Scorch mark on the floor: dark soot (texture alpha) plus glowing cracks (texture rgb) that cool down.
// Drawn before the floor reflection overlay, so the polished floor still mirrors over the soot.
Shader "Arena/Scorch"
{
    Properties
    {
        _MainTex ("Cracks (rgb) and soot (a)", 2D) = "black" {}
        [HDR] _HotColor ("Hot crack colour", Color) = (4, 1.6, 0.4, 1)
        _SootColor ("Soot colour", Color) = (0.02, 0.016, 0.014, 1)
        _Heat ("Heat (0 = cold)", Float) = 1
        _Fade ("Soot opacity", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-120" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "ArenaCommon.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _HotColor;
                float4 _SootColor;
                float _Heat;
                float _Fade;
            CBUFFER_END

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
                float soot = tex.a * _Fade * _SootColor.a;
                // The cracks flicker a little while hot.
                float flicker = 0.85 + 0.15 * sin(_Time.y * 23.0 + i.uv.x * 40.0);
                half3 hot = tex.rgb * _HotColor.rgb * (_Heat * flicker) * ArenaFogFade(i.fog);
                return half4(_SootColor.rgb * soot + hot, soot);
            }
            ENDHLSL
        }
    }
}
