// The young dragon's fireball (QuestDragonFx): a roiling ball of fire drawn on one quad that always faces the
// camera (the quad is turned in the vertex shader, so no script has to). Inside: a white-hot core, an orange
// body whose flames churn outward (two layers of the noise texture flowing in polar coordinates), a ragged dark
// red rim. _Turn bends the colours to the Shield's silver-white once the ball is struck back; _Heat scales the
// whole ball (it sputters while it is held short of the ward). Additive: it is a light in a dark corridor.
Shader "Quest/Fireball"
{
    Properties
    {
        _NoiseTex ("Noise (r fbm, g finer fbm)", 2D) = "gray" {}
        [HDR] _Color ("Flame colour", Color) = (2.6, 0.78, 0.2, 1)
        [HDR] _HotColor ("Core colour", Color) = (3.2, 2.1, 0.9, 1)
        [HDR] _RimColor ("Rim colour", Color) = (1.3, 0.22, 0.04, 1)
        [HDR] _TurnColor ("Turned back (the Shield's silver-white)", Color) = (3.2, 3.4, 3.7, 1)
        _Turn ("Turned back", Range(0, 1)) = 0
        _Heat ("Heat", Range(0, 2)) = 1
        _Churn ("Churn speed", Float) = 1
        _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+1" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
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

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseTex_ST;
                float4 _Color;
                float4 _HotColor;
                float4 _RimColor;
                float4 _TurnColor;
                float _Turn;
                float _Heat;
                float _Churn;
                float _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 worldAndDepth : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                // A camera-facing quad of the object's scale, centred on its origin.
                float3 centre = TransformObjectToWorld(float3(0, 0, 0));
                float size = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float3 positionWS = centre + (right * input.positionOS.x + up * input.positionOS.y) * size;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.uv = input.uv;
                o.worldAndDepth = float4(positionWS, -TransformWorldToView(positionWS).z);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * 2.0 - 1.0;
                float r = length(p);
                float angle = atan2(p.y, p.x) / 6.2831853;
                float t = _Time.y * _Churn + _Seed;
                // Flames churn outward: the noise flows along the radius, two speeds, slowly turning.
                float n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(angle * 3.0 + t * 0.07, r * 1.3 - t * 0.55)).r;
                float n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(angle * 5.0 - t * 0.11 + 0.37, r * 2.4 - t * 0.9)).g;
                float n = n1 * 0.6 + n2 * 0.4;
                // A ragged edge: the ball's radius wanders with the noise.
                float edge = 0.62 + (n - 0.5) * 0.55;
                float body = saturate((edge - r) / 0.28);
                float core = saturate(1.0 - r / (0.34 + (n2 - 0.5) * 0.12));
                core *= core;
                float rim = saturate(1.0 - abs(r - edge) / 0.12) * (1.0 - core);
                // Licks of flame beyond the edge.
                float licks = saturate((n1 - 0.55) * 3.0) * saturate(1.0 - (r - edge) / 0.3) * step(edge, r);

                float3 fire = _Color.rgb * body * (0.55 + n * 0.9) + _HotColor.rgb * core + _RimColor.rgb * (rim + licks * 0.8);
                float3 turned = _TurnColor.rgb * (body * (0.35 + n * 0.5) + core * 1.2) + _TurnColor.rgb * 0.25 * (rim + licks);
                float3 rgb = lerp(fire, turned, _Turn) * _Heat;
                rgb *= ArenaDepthFade(i.positionCS, i.worldAndDepth.w, 0.25);
                rgb *= ArenaFogFade(i.fog);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }
    }
}
