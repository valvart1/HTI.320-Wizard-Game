// Moon light shafts. The mesh is a stack of quads across the nave ("depth slices"); every pixel of a slice
// asks the moon mask whether its point in space lies inside a beam. A per-pixel jitter of the sample point
// along the view ray hides the gaps between the slices.
Shader "Arena/LightShaft"
{
    Properties
    {
        [HDR] _Color ("Shaft colour", Color) = (0.71, 0.8, 1, 1)
        _Intensity ("Intensity per slice", Float) = 0.03
        _Blur ("Mask blur (mip level)", Float) = 2.5
        _SliceSpacing ("Slice spacing (m)", Float) = 1.03
        _Jitter ("Jitter (fraction of the spacing)", Range(0, 1)) = 0.7
        _StreakScale ("Streak tiling", Float) = 3
        _StreakAmount ("Streak contrast", Range(0, 1)) = 0.5
        _SoftFade ("Soft fade distance", Float) = 0.6
        _NearZ ("Fade in from z", Float) = 3
        _FarZ ("Full density at z", Float) = 9
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "ArenaCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _Blur;
                float _SliceSpacing;
                float _Jitter;
                float _StreakScale;
                float _StreakAmount;
                float _SoftFade;
                float _NearZ;
                float _FarZ;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 worldAndDepth : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.worldAndDepth = float4(positionWS, -TransformWorldToView(positionWS).z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.worldAndDepth.xyz;
                float3 viewDir = normalize(p - _WorldSpaceCameraPos);

                // Move the sample point up to half a slice spacing forwards or backwards along the view ray
                // (less than the full spacing: more jitter hides the slices better but shows as grain).
                float jitter = ArenaPixelNoise(i.positionCS.xy) - 0.5;
                float3 q = p + viewDir * (jitter * _Jitter * _SliceSpacing / max(abs(viewDir.z), 0.2));
                if (q.y < 0.0) return half4(0, 0, 0, 1);

                float4 glass = ArenaMoonSample(q, _Blur);

                // Streaks run along the beam: the noise is looked up where the light came through the glass.
                float s = (_ArenaMoonDir.w - q.z) / _ArenaMoonDir.z;
                float2 wall = (q + _ArenaMoonDir.xyz * s).xy;
                float streak = ArenaNoise(wall * _StreakScale * 0.1 + float2(_Time.y * 0.004, 0.0));
                float density = lerp(1.0, saturate(streak * 1.8), _StreakAmount);
                // Slow drifting haze along the beam.
                density *= 0.75 + 0.5 * ArenaNoise(q.xz * 0.11 + float2(0.0, _Time.y * 0.01));

                float ramp = smoothstep(_NearZ, _FarZ, q.z);
                float fade = ArenaDepthFade(i.positionCS, i.worldAndDepth.w, _SoftFade);
                half3 tint = lerp(_Color.rgb, _Color.rgb * glass.rgb * 1.3, 0.35);
                half3 rgb = tint * _ArenaShaftTint.rgb * (glass.a * density * ramp * fade * _Intensity * _ArenaShaftBoost);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }
    }
}
