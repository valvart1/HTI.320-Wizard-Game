// Light that dances on a floor, as under water: two nets of bright lines (the cell borders of the arena's
// shared noise texture, its blue channel) drift across each other. The pattern is laid out in world space, so
// it has the same scale whatever the size of the card; the card only fades it out toward its rim.
// Additive. The sanctum's floor wears it once the crystal is restored (QuestLevelLighting).
Shader "Quest/Light/Caustics"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Tile ("Pattern repeats per metre", Float) = 0.11
        _Scroll ("Drift of the two nets (xy and zw, repeats per second)", Vector) = (0.006, 0.004, -0.005, 0.006)
        _Sharp ("Line sharpness", Float) = 5
        _Rim ("Radius (part of the card) where the fade toward the rim starts", Range(0, 1)) = 0.25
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
                float4 _Scroll;
                float _Tile;
                float _Sharp;
                float _Rim;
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
                float2 ground : TEXCOORD1;      // world x and z
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.uv = input.uv;
                o.ground = positionWS.xz;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.ground * _Tile;
                float netA = SAMPLE_TEXTURE2D(_ArenaNoiseTex, sampler_ArenaNoiseTex, p + _Scroll.xy * _Time.y).b;
                float netB = SAMPLE_TEXTURE2D(_ArenaNoiseTex, sampler_ArenaNoiseTex, p * 1.31 + 0.37 + _Scroll.zw * _Time.y).b;
                float lines = pow(saturate(netA), _Sharp) + pow(saturate(netB), _Sharp);

                float radius = length(i.uv - 0.5) * 2.0;
                float alpha = lines * smoothstep(1.0, _Rim, radius);
                return half4(_Color.rgb * (alpha * _Color.a * ArenaFogFade(i.fog)), 1.0);
            }
            ENDHLSL
        }
    }
}
