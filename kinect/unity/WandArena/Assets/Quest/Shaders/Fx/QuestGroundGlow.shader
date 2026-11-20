// Light that lies on the ground: a pattern (rune circle, hexagons, a soft pool of light) projected straight
// down onto whatever is under the card, like a decal. The card itself is only the window the pattern is seen
// through: every pixel looks up where the scene behind it lies (depth texture), and draws the pattern for
// that point. So the light follows uneven rock, and where there is no ground under the card (over the chasm)
// nothing is drawn at all.
// The mesh is the arena's FloorQuad (unit quad in its xz plane, y = up), scaled to the pattern's size.
// Used by QuestLevitationFx.cs (rune circle), QuestPlankMarker.cs (glow on the bridgeheads) and
// QuestBarrierFx.cs (the barrier's light on the floor).
Shader "Quest/GroundGlow"
{
    Properties
    {
        _MainTex ("Pattern (shape in alpha)", 2D) = "white" {}
        [HDR] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Level ("Brightness", Float) = 1
        _Contact ("Ground this far above or below the card still takes the light (m)", Float) = 0.3
        _Wipe ("Radial wipe (1 = all visible)", Range(0, 1)) = 1
        _Pulse ("Wave along the pattern's v: amount, waves, speed", Vector) = (0, 1, 1, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Assets/Arena/Shaders/ArenaCommon.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float4 _Pulse;
                float _Level;
                float _Contact;
                float _Wipe;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 rayAndDepth : TEXCOORD0;     // xyz = from the camera to the card (world), w = eye depth of the card
                float fog : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.rayAndDepth = float4(positionWS - _WorldSpaceCameraPos, -TransformWorldToView(positionWS).z);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // The point of the scene behind this pixel, in the card's own space (x, z = on the pattern, y = above it).
                float2 screenUv = GetNormalizedScreenSpaceUV(i.positionCS);
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUv), _ZBufferParams);
                float3 sceneWS = _WorldSpaceCameraPos + i.rayAndDepth.xyz * (sceneDepth / i.rayAndDepth.w);
                float3 local = TransformWorldToObject(sceneWS);
                float2 uv = local.xz + 0.5;

                // Nothing outside the pattern, and nothing on things far above or below the card (y is metres:
                // the card is only scaled in x and z).
                float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
                float contact = saturate(1.0 - abs(local.y) / max(_Contact, 0.001));
                float alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv * _MainTex_ST.xy + _MainTex_ST.zw).a * inside * contact;

                // Radial wipe around the middle (a rune circle drawing itself).
                if (_Wipe < 1.0)
                {
                    float2 c = uv - 0.5;
                    float angle = atan2(c.x, c.y) / 6.2831853 + 0.5;
                    alpha *= smoothstep(_Wipe + 0.02, _Wipe - 0.02, angle) * step(0.001, _Wipe);
                }
                // A wave of brightness that travels along v (the barrier's light pulsing out over the floor).
                alpha *= 1.0 + _Pulse.x * sin((uv.y * _Pulse.y + _Time.y * _Pulse.z) * 6.2831853);

                return half4(_Color.rgb * (alpha * _Level * ArenaFogFade(i.fog)), 1.0);
            }
            ENDHLSL
        }
    }
}
