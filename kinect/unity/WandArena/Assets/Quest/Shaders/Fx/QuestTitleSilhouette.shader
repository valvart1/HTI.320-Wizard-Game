// The dragon in the title's prologue, far off against the moonlit sky: a dark shape (the real model, skinned and
// flying), all but black, with only a thin cold rim where its edges turn toward the moon's disc, so the wings and the
// neck read against the sky and it is a black cut-out when it crosses the moon. QuestTitleFx sets _MoonDir.
Shader "Quest/TitleSilhouette"
{
    Properties
    {
        _Color ("Body", Color) = (0.012, 0.014, 0.024, 1)
        [HDR] _RimColor ("Rim toward the moon", Color) = (0.7, 0.8, 1.15, 1)
        _MoonDir ("Toward the moon's disc (world)", Vector) = (0.956, 0.242, 0.169, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 _RimColor;
            float4 _MoonDir;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Silhouette"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 m = normalize(_MoonDir.xyz);
                float rim = pow(1.0 - saturate(dot(n, v)), 3.0) * saturate(dot(n, m) * 0.7 + 0.3);
                float3 color = _Color.rgb + _RimColor.rgb * rim;
                // far off the dark softens into the haze (the scene's fog), less than other things: it must read
                color = lerp(color, MixFog(color, i.fog), 0.5);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }
    }
}
