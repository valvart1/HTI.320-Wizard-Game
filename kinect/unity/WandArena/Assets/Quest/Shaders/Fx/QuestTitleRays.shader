// The moon's rays at the title: soft beams of moonlight in the haze. Each beam (QTitleRays, QuestTitleBuilder.Sky.cs)
// is one quad whose four corners all hold its foot on the cloud tops; the vertex shader stretches it along the
// direction of the moon's disc (_MoonDir) and turns it about that line to face the camera. Lines parallel to the
// moon's direction meet at the moon in the picture, so the beams fan out from the disc, and they stay put in the world
// (the dive flies past them). uv = (across -1..1, along 0..1 from the foot), uv2 = (length m, width m, strength, seed).
// Additive, faint at the foot (in the cloud), brightest a little above it, fading toward the moon; dust drifting in
// them; soft where they meet the rock and the clouds (depth texture). QuestTitleFx sets _MoonDir and _Fade.
Shader "Quest/TitleRays"
{
    Properties
    {
        _NoiseTex ("Noise (r = fbm, g = finer fbm)", 2D) = "gray" {}
        [HDR] _Color ("Moonlight in the haze", Color) = (0.11, 0.13, 0.19, 1)
        _MoonDir ("Toward the moon's disc (world)", Vector) = (0.956, 0.242, 0.169, 0)
        _Soft ("Soft against the scene (m)", Float) = 30
        _Fade ("Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-45" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Arena/Shaders/ArenaCommon.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _MoonDir;
                float _Soft;
                float _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 beam : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uvAndBeam : TEXCOORD0;       // xy = across, along; z = strength, w = seed
                float eyeDepth : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 foot = TransformObjectToWorld(input.positionOS.xyz);
                float3 dir = normalize(_MoonDir.xyz);
                float3 toCamera = _WorldSpaceCameraPos - foot;
                float3 side = normalize(cross(dir, toCamera));
                // The beam widens a little toward the moon (as it would from a source far off, seen in haze).
                float width = input.beam.y * lerp(0.7, 1.3, input.uv.y);
                float3 positionWS = foot + dir * (input.beam.x * input.uv.y) + side * (width * input.uv.x);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.uvAndBeam = float4(input.uv, input.beam.z, input.beam.w);
                o.eyeDepth = -TransformWorldToView(positionWS).z;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float across = i.uvAndBeam.x, along = i.uvAndBeam.y, seed = i.uvAndBeam.w;
                float body = exp(-across * across * 3.0);
                float ends = smoothstep(0.0, 0.08, along) * (1.0 - smoothstep(0.25, 1.0, along));
                // streaks of denser haze along the beam, and dust drifting through it
                float streak = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(across * 0.35 + seed * 7.0, along * 0.6 + _Time.y * 0.004)).r;
                float dust = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(across * 0.8 + seed * 3.0 - _Time.y * 0.01, along * 4.0 + _Time.y * 0.02)).g;
                float light = body * ends * (0.55 + 0.7 * streak) * (0.8 + 0.4 * dust) * i.uvAndBeam.z;
                light *= ArenaDepthFade(i.positionCS, i.eyeDepth, _Soft);
                return half4(_Color.rgb * light * _Fade, 1.0);
            }
            ENDHLSL
        }
    }
}
