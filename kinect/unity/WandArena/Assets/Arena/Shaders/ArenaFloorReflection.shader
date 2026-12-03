// Polished-floor mirror. PlanarReflection.cs renders the room from below the floor into _ArenaReflectionTex;
// this overlay adds that image on top of the lit floor, blurred by the floor's roughness map, bent by its
// normal map and weighted by fresnel (stronger at grazing angles).
Shader "Arena/FloorReflection"
{
    Properties
    {
        _BumpMap ("Floor normal map", 2D) = "bump" {}
        _MaskMap ("Floor mask (a = smoothness)", 2D) = "white" {}
        _Strength ("Strength", Float) = 1.7
        _F0 ("Reflectance at normal incidence", Range(0, 1)) = 0.08
        _Distort ("Normal distortion", Float) = 0.02
        _LodScale ("Blur by roughness (mip levels)", Float) = 4
        _MinLod ("Minimum blur (mip level)", Float) = 0.3
        _Smoothness ("Smoothness scale", Range(0, 1)) = 0.95
        _SmoothMin ("Smoothness of the roughest spot", Range(0, 1)) = 0.6
        [Toggle] _FlipU ("Flip U", Float) = 1
        [Toggle] _FlipV ("Flip V", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "ArenaCommon.hlsl"

            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);
            TEXTURE2D(_ArenaReflectionTex); SAMPLER(sampler_ArenaReflectionTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _BumpMap_ST;
                float _Strength;
                float _F0;
                float _Distort;
                float _LodScale;
                float _MinLod;
                float _Smoothness;
                float _SmoothMin;
                float _FlipU;
                float _FlipV;
            CBUFFER_END
            float _ArenaReflectionOn;   // 0 when the reflection camera is disabled (quality ladder)

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = input.uv * _BumpMap_ST.xy + _BumpMap_ST.zw;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv));
                // The map's smoothness is compressed upward: a polished floor, duller only in the joints.
                float smoothness = lerp(_SmoothMin, 1.0, SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv).a) * _Smoothness;
                float roughness = 1.0 - smoothness;

                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                if (_FlipU > 0.5) uv.x = 1.0 - uv.x;
                if (_FlipV > 0.5) uv.y = 1.0 - uv.y;
                // Distance to the camera scales the distortion down so far tiles do not swim.
                float3 toCamera = _WorldSpaceCameraPos - i.positionWS;
                float distance = length(toCamera);
                uv += normalTS.xy * (_Distort / max(1.0, distance * 0.25));

                float lod = _MinLod + roughness * _LodScale;
                half3 mirror = SAMPLE_TEXTURE2D_LOD(_ArenaReflectionTex, sampler_ArenaReflectionTex, uv, lod).rgb;

                float nDotV = saturate(toCamera.y / distance);
                float fresnel = _F0 + (1.0 - _F0) * pow(1.0 - nDotV, 5.0);
                float gloss = smoothness * smoothness;
                half3 rgb = mirror * (fresnel * gloss * _Strength * _ArenaReflectionOn) * ArenaFogFade(i.fog);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }
    }
}
