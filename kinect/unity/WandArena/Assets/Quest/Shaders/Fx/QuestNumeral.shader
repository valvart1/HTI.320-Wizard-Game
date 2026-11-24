// One numeral of the run's code, burnt into the hall's door (QuestCodeDoorFx). The atlas T_QFxNumerals holds the
// digits 1-9 in a 3 x 3 grid (the script picks the cell through _MainTex_ST); each cell has three layers:
// r = the stroke's hot core, g = its soft halo, b = the charred groove around it, wider and ragged.
// _Reveal (0..1) burns the numeral in from below with a noisy front (the lantern's light reaching the door);
// _Glow is the embers' brightness (it flickers a little by itself), _Flare an extra flash (a key, the right
// code); _FlareColor tints the flare (gold for a key, red for a wrong code). Premultiplied: the charred groove
// darkens the wood, the embers add light.
Shader "Quest/Numeral"
{
    Properties
    {
        _MainTex ("Digits (r core, g halo, b char)", 2D) = "black" {}
        _NoiseTex ("Noise", 2D) = "gray" {}
        [HDR] _Color ("Ember colour", Color) = (2.8, 1.25, 0.38, 1)
        [HDR] _FlareColor ("Flare colour", Color) = (8, 7, 5, 1)
        _CharColor ("Char colour", Color) = (0.03, 0.018, 0.012, 1)
        _Reveal ("Reveal", Range(0, 1)) = 0
        _Glow ("Glow", Range(0, 4)) = 1
        _Flare ("Flare", Range(0, 4)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Assets/Arena/Shaders/ArenaCommon.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float4 _FlareColor;
                float4 _CharColor;
                float _Reveal;
                float _Glow;
                float _Flare;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;      // xy = the atlas, zw = the card
                float fog : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv.xy = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.uv.zw = input.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 layers = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.xy);
                float n = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, i.uv.zw * float2(0.7, 1.05) + float2(0.13, 0.0)).r;
                // The burning front climbs the card: below it the numeral is there, above it not yet.
                float front = _Reveal * 1.5 - 0.25;
                float shown = saturate((front - (i.uv.w * 0.8 + n * 0.45)) * 8.0);
                float edge = saturate(1.0 - abs(front - (i.uv.w * 0.8 + n * 0.45)) * 9.0) * step(0.001, _Reveal) * step(_Reveal, 0.999);

                float flicker = 0.88 + 0.12 * sin(_Time.y * 7.3 + n * 9.0) * sin(_Time.y * 3.1 + n * 5.0);
                // Embers breathe along the stroke: brighter and darker patches drifting slowly.
                float coal = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, i.uv.zw * float2(1.6, 2.4) + float2(_Time.y * 0.03, -_Time.y * 0.05)).g;
                float ember = layers.r * shown * (_Glow * flicker) * (0.55 + 0.9 * coal);
                float halo = layers.g * shown * (_Glow * 0.45 + _Flare * 0.6);
                float charA = saturate(layers.b * shown * 0.92);
                float3 light = _Color.rgb * (ember + halo) + _FlareColor.rgb * (layers.r * 0.5 + layers.g * 0.35) * shown * _Flare
                               + _Color.rgb * edge * layers.b * 1.5;
                float3 rgb = _CharColor.rgb * charA * (1.0 - saturate(ember)) + light * ArenaFogFade(i.fog);
                return half4(rgb, charA);
            }
            ENDHLSL
        }
    }
}
