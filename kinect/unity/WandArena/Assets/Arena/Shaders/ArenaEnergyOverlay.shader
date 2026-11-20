// Energy overlay drawn over a target with the target's own mesh (ArenaTarget.cs enables it only while needed).
// _Rim: fresnel outline (aim cue, hit glow); _Fill: whole-surface flash; _Arcs: crawling electric lines;
// _Aura: soft noise rising over the surface (levitation).
Shader "Arena/EnergyOverlay"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Rim ("Rim", Float) = 0
        _RimPower ("Rim power", Float) = 2.5
        _Fill ("Fill", Float) = 0
        _Arcs ("Arcs", Float) = 0
        _Aura ("Aura", Float) = 0
        _Inflate ("Inflate (m)", Float) = 0.004
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            ZTest LEqual
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "ArenaCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Rim;
                float _RimPower;
                float _Fill;
                float _Arcs;
                float _Aura;
                float _Inflate;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz) + o.normalWS * _Inflate;
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = normalize(_WorldSpaceCameraPos - i.positionWS);
                float fresnel = pow(saturate(1.0 - abs(dot(n, v))), _RimPower);
                float amount = _Rim * fresnel + _Fill;

                if (_Arcs > 0.0)
                {
                    // Thin lines where two scrolling noise fields cross a threshold: they crawl over the surface.
                    float t = _Time.y;
                    float a = ArenaNoise(i.positionWS.xy * 0.9 + float2(t * 1.7, -t * 2.3) + floor(t * 14.0) * 0.37);
                    float b = ArenaNoise(i.positionWS.zy * 1.1 + float2(-t * 2.1, t * 1.3));
                    float arc = smoothstep(0.06, 0.0, abs(a - b));
                    amount += _Arcs * (arc * 3.0 + fresnel * 0.5);
                }
                if (_Aura > 0.0)
                {
                    float t = _Time.y;
                    float a = ArenaNoise(float2(i.positionWS.x + i.positionWS.z, i.positionWS.y - t * 0.35) * 0.8);
                    amount += _Aura * (fresnel * (0.5 + a) + a * a * 0.25);
                }
                return half4(_Color.rgb * amount * ArenaFogFade(i.fog), 1.0);
            }
            ENDHLSL
        }
    }
}
