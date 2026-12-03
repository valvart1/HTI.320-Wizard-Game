// God rays around a light source: one camera-facing card on which rays fan out from the middle and slowly
// turn. Two layers of noise are looked up by the ANGLE around the middle; where both are bright there is a
// ray. Additive, with the same fades as Quest/Light/Haze. The restored crystal wears it (QuestLevelLighting).
Shader "Quest/Light/Rays"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Rays ("xy = how often each noise layer repeats around the circle (whole numbers), zw = turns per second", Vector) = (2, 1, 0.006, 0.004)
        _Shape ("x = radius (part of the card) where the rays start, y = ray sharpness", Vector) = (0.12, 2, 0, 0)
        _SoftFade ("Fade where it meets geometry (m)", Float) = 1.5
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
                float4 _Rays;
                float4 _Shape;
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
                float2 fromMiddle = i.uv - 0.5;
                float radius = length(fromMiddle) * 2.0;                             // 0 in the middle, 1 at the card's edge
                float angle = atan2(fromMiddle.y, fromMiddle.x) / 6.2831853 + 0.5;   // 0..1 once around

                // Mip level 0 by hand: the angle jumps from 1 to 0 on one line, which would otherwise pick the
                // smallest mip there and draw a seam.
                float a = SAMPLE_TEXTURE2D_LOD(_ArenaNoiseTex, sampler_ArenaNoiseTex, float2(angle * _Rays.x + _Time.y * _Rays.z, 0.21), 0).r;
                float b = SAMPLE_TEXTURE2D_LOD(_ArenaNoiseTex, sampler_ArenaNoiseTex, float2(angle * _Rays.y - _Time.y * _Rays.w, 0.67), 0).g;
                float rays = pow(saturate(a * b * 2.5), _Shape.y);

                float reach = saturate(1.0 - radius);
                float alpha = rays * reach * reach * smoothstep(0.0, max(_Shape.x, 0.001), radius);

                alpha *= ArenaDepthFade(i.positionCS, i.eyeDepth, _SoftFade);
                if (_NearFade > 0.0) alpha *= saturate((i.eyeDepth - 0.08) / _NearFade);
                return half4(_Color.rgb * (alpha * _Color.a * ArenaFogFade(i.fog)), 1.0);
            }
            ENDHLSL
        }
    }
}
