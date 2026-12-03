// The vision in the sanctum's round panel (QuestVisionFx, QUEST-SPEC-ACTS-2-3.md 3.5): the baked picture of the
// dragon's cave (T_QuestVision: rgb = the cave high in the cliff with the dark crystal's light, a = the dragon's
// silhouette, centred) forming out of a swirl of light. _Form 0..1: a swirling teal-gold mist that turns, slows
// and clears into the picture; _Bright its brightness (the crystal's burst pours into it); _Fade 0..1 its
// visibility; _Sil = the silhouette's place over the picture (x, y offset in the card's uv, z = its scale,
// w = how dark it is): QuestVisionFx moves it across the cave's light. Premultiplied: it darkens the panel a
// little and adds its light; a round mask with a bright, uneven rim. Drawn after the sanctum's light shafts and
// motes (queue Transparent+20), so the crystal's rays do not wash the picture out.
Shader "Quest/Vision"
{
    Properties
    {
        _MainTex ("Vision (rgb picture, a silhouette)", 2D) = "black" {}
        _NoiseTex ("Noise", 2D) = "gray" {}
        [HDR] _Color ("Mist colour", Color) = (0.6, 2.4, 2.1, 1)
        [HDR] _RimColor ("Rim colour", Color) = (2.2, 3.2, 3.0, 1)
        _Form ("Form", Range(0, 1)) = 0
        _Bright ("Brightness", Range(0, 6)) = 1
        _Fade ("Fade", Range(0, 1)) = 0
        _Sil ("Silhouette (offset xy, scale, darkness)", Vector) = (0.6, 0.1, 0.55, 0.95)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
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
                float4 _RimColor;
                float _Form;
                float _Bright;
                float _Fade;
                float4 _Sil;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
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

            float2 Rotate(float2 p, float a)
            {
                float s = sin(a), c = cos(a);
                return float2(p.x * c - p.y * s, p.x * s + p.y * c);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv - 0.5;
                float r = length(p);
                float t = _Time.y;
                float form = saturate(_Form);

                // The swirl: strong at the start, near the middle; it unwinds as the vision forms.
                float unwind = (1.0 - form) * (1.0 - form);
                float twist = unwind * (9.0 * (0.55 - r)) + 0.15 * sin(t * 0.7);
                float2 q = Rotate(p, twist + t * 0.6 * unwind);
                float n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, q * 1.3 + float2(t * 0.05, -t * 0.03)).r;
                float n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, Rotate(p, -twist * 0.6) * 2.4 + float2(-t * 0.04, t * 0.06)).g;

                // The picture, wavering a little (more while it forms), the silhouette over it.
                float2 wobble = (float2(n1, n2) - 0.5) * (0.02 + 0.12 * unwind);
                float2 uv = q * lerp(1.25, 1.0, form) + 0.5 + wobble;
                half3 picture = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                float2 suv = (uv - 0.5 - _Sil.xy) / max(_Sil.z, 0.05) + 0.5;
                float inside = step(0.0, suv.x) * step(suv.x, 1.0) * step(0.0, suv.y) * step(suv.y, 1.0);
                float sil = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, suv).a * inside;
                // The picture as a vision: brighter than the bake (a night scene), its darks lifted toward the mist's teal;
                // the dragon's shape stays dark against it.
                // (polish, 22 Nov) less lift and wash than before (x4 + x0.9 + teal 0.04): the bake's contrast survives
                // the sanctum's bloom; the cave's mouth and its light stand out of dark rock.
                picture = picture * picture * 3.0 + picture * 0.7 + _Color.rgb * 0.008;
                picture *= 1.0 - sil * _Sil.w;

                // The mist: bright curls of the crystal's light that the picture clears out of.
                float curls = saturate(n1 * 1.6 - 0.35) * saturate(n2 * 1.4 - 0.2);
                half3 mist = _Color.rgb * (0.15 + curls * 1.4) * (1.0 - r * 1.4);
                float reveal = saturate((form * 1.35 - (n1 * 0.5 + r * 0.6)) * 3.0);
                half3 colour = lerp(mist, picture * _Bright * (1.0 + 0.25 * curls), reveal);
                colour += mist * 0.15 * (1.0 - reveal) * _Bright;

                // A round panel: soft inside edge, a bright uneven rim of light.
                float edge = 0.47 + (n2 - 0.5) * 0.03;
                float mask = saturate((edge - r) * 40.0);
                float rim = exp(-abs(r - edge) * 70.0) * (0.6 + 0.6 * n1);
                half3 outCol = colour * mask + _RimColor.rgb * rim * (0.25 + 0.45 * (1.0 - form * 0.6));
                float alpha = mask * 0.97;
                outCol *= _Fade;
                alpha *= _Fade;
                outCol = MixFogColor(outCol, half3(0, 0, 0), i.fog);     // premultiplied: fog only dims it
                return half4(outCol, alpha);
            }
            ENDHLSL
        }
    }
}
