// A painted shadow: a card that only darkens what is behind it (the picture is multiplied by _Color where
// the shadow is full, by 1 where it is none). Only the moon casts real shadows in the temple, so the shadows
// that matter under a lamp are cards with this shader: the wedge a pillar throws away from the lantern, the
// band where it lands on the wall, the dark under the lantern's plinth (QuestLevelLighting.PillarShadow).
// Drawn before every other transparent thing, so haze, halos and dust lie over the shadow, not under it.
Shader "Quest/Light/Shadow"
{
    Properties
    {
        _Color ("What is left of the light in the shadow", Color) = (0.4, 0.42, 0.5, 1)
        _Edge ("Soft edges as a part of the card: x sides, y the end it starts at, z the end it fades out at; w = 1 makes it round", Vector) = (0.4, 0.05, 0.7, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-110" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend DstColor Zero
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Assets/Arena/Shaders/ArenaCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _Edge;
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
                float fog : TEXCOORD1;
            };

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
                float across = abs(i.uv.x - 0.5) * 2.0;
                float box = smoothstep(1.0, 1.0 - max(_Edge.x, 0.001), across)
                          * smoothstep(0.0, max(_Edge.y, 0.001), i.uv.y)
                          * smoothstep(1.0, 1.0 - max(_Edge.z, 0.001), i.uv.y);
                float disc = saturate(1.0 - length(i.uv - 0.5) * 2.0);
                float shadow = lerp(box, disc * disc * (3.0 - 2.0 * disc), step(0.5, _Edge.w));
                // Far away the fog has taken the picture over: nothing is left to darken.
                shadow *= ArenaFogFade(i.fog);
                return half4(lerp(float3(1.0, 1.0, 1.0), _Color.rgb, shadow), 1.0);
            }
            ENDHLSL
        }
    }
}
