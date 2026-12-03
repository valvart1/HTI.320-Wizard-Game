// The moon's glow at the title, added to LEVEL's moon disc and halo: a soft halo, slow rays that turn and
// breathe, and the faint 22-degree ice ring (red inside, blue outside, as real moon halos are). One card (the
// arena's Quad) that QuestTitleFx keeps between the camera and the moon's disc, facing the camera. _Card.x is
// the card's half size in degrees, so the ring sits at 22 degrees whatever the card's size.
// Drawn with the sky (queue Background + 10): after the sky's dome, before every solid thing, which covers it.
Shader "Quest/TitleMoon"
{
    Properties
    {
        _NoiseTex ("Noise (r = fbm, g = finer fbm)", 2D) = "gray" {}
        [HDR] _Color ("Glow", Color) = (0.55, 0.62, 0.85, 1)
        [HDR] _RayColor ("Rays", Color) = (0.5, 0.58, 0.85, 1)
        _Card ("Half size (deg), disc radius (deg), ray length, ring strength", Vector) = (30, 1.9, 0.55, 0.07)
        _Fade ("Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Background+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _RayColor;
                float4 _Card;
                float _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv * 2.0 - 1.0;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float deg = length(i.uv) * _Card.x;                 // degrees from the moon's middle
                float disc = _Card.y;
                float angle = atan2(i.uv.y, i.uv.x) / 6.2831853 + 0.5;

                // the glow: a tight bright skirt round the disc and a wide soft one
                float out_ = max(deg - disc, 0.0);
                float glow = exp(-out_ / 1.6) * 0.55 + exp(-out_ / 7.0) * 0.22 + exp(-out_ / 18.0) * 0.06;
                glow *= smoothstep(disc * 0.6, disc * 1.05, deg);   // the disc itself is LEVEL's

                // the rays: streaks along the angle, two layers turning slowly against each other, breathing
                // (soft, broad streaks: the noise read along the angle at a low frequency, its distance from the
                //  moon blurring it a little more as the rays fade)
                float a1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(angle * 5.0 + t * 0.0021, t * 0.006 + deg * 0.004)).r;
                float a2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(angle * 9.0 - t * 0.0037, 0.5 + t * 0.009)).g;
                float rays = saturate(a1 * 1.3 - 0.4) * saturate(a1 * 1.3 - 0.4) * 1.3 + saturate(a2 * 1.3 - 0.5) * saturate(a2 * 1.3 - 0.5) * 0.7;
                float reach = _Card.z * _Card.x;
                rays *= exp(-out_ / max(reach * 0.35, 0.1)) * smoothstep(disc * 0.9, disc * 1.6, deg);
                rays *= 0.8 + 0.2 * sin(t * 0.4);

                // the 22-degree ring: faint, red inside, blue outside
                float r1 = (deg - 21.4) / 0.9, r2 = (deg - 22.4) / 1.2, r3 = (deg - 23.6) / 1.6;
                float3 ring = float3(1.0, 0.75, 0.6) * exp(-r1 * r1)
                            + float3(0.75, 0.85, 1.0) * exp(-r2 * r2)
                            + float3(0.55, 0.7, 1.1) * exp(-r3 * r3) * 0.6;
                ring *= _Card.w;

                float edge = 1.0 - smoothstep(_Card.x * 0.92, _Card.x * 0.995, deg);
                float3 color = (_Color.rgb * glow + _RayColor.rgb * rays + ring) * edge;
                return half4(color * _Fade, 1.0);
            }
            ENDHLSL
        }
    }
}
