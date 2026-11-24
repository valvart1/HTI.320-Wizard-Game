// The wisps of cloud round the crag at the title: big billboard puffs (particles) from T_QTitlePuff, a 2 x 2 atlas of
// puffs whose rg holds the surface's normal as seen from the front and b its thickness. The normal is taken into the
// world through the camera, so each puff is lit by the moon light like a lump of cloud (its moon side bright, its far
// side deep blue); where it is thin and we look toward the moon's disc it glows silver at its edge. Soft against the
// rock and the cloud below (depth texture), gone close to the camera, into the fog colour far off.
// QuestTitleFx sets _LightDir, _LightColor and _MoonDir.
Shader "Quest/TitleWisp"
{
    Properties
    {
        _MainTex ("Puffs (normal xy, thickness, alpha)", 2D) = "white" {}
        _Lit ("Moonlit cloud", Color) = (0.3, 0.36, 0.52, 1)
        _Shadow ("Shadowed cloud", Color) = (0.02, 0.03, 0.065, 1)
        [HDR] _Silver ("Silver edges", Color) = (0.45, 0.52, 0.78, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.4
        _SoftFade ("Soft against the scene (m)", Float) = 9
        _NearFade ("Gone near the camera (m)", Float) = 12
        _HazeDist ("Haze: metres at which it is half, power", Vector) = (900, 1.6, 0, 0)
        _MoonDir ("Toward the moon's disc (world)", Vector) = (0.956, 0.242, 0.169, 0)
        _LightDir ("Toward the moon light (world)", Vector) = (0.228, 0.47, -0.853, 0)
        [HDR] _LightColor ("Moon light", Color) = (0.66, 0.75, 0.92, 1)
        _Fade ("Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Arena/Shaders/ArenaCommon.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Lit;
                float4 _Shadow;
                float4 _Silver;
                float4 _HazeDist;
                float4 _MoonDir;
                float4 _LightDir;
                float4 _LightColor;
                float _Opacity;
                float _SoftFade;
                float _NearFade;
                float _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 worldAndDepth : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.color = input.color;
                o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.worldAndDepth = float4(positionWS, -TransformWorldToView(positionWS).z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float4 puff = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float2 nxy = puff.rg * 2.0 - 1.0;
                float3 nView = float3(nxy, sqrt(saturate(1.0 - dot(nxy, nxy))));      // view space: +z toward the camera
                float3 n = normalize(mul((float3x3)UNITY_MATRIX_I_V, nView));
                float3 p = i.worldAndDepth.xyz;
                float3 v = normalize(_WorldSpaceCameraPos - p);
                float3 l = normalize(_LightDir.xyz);
                float3 m = normalize(_MoonDir.xyz);

                float lit = saturate(dot(n, l) * 0.6 + 0.4);
                lit *= lit;
                float thick = puff.b;
                float3 color = lerp(_Shadow.rgb, _Lit.rgb * _LightColor.rgb * 1.5, saturate(lit * (0.45 + 0.55 * thick)));
                float towardMoon = pow(saturate(dot(-v, m) * 0.5 + 0.5), 6.0);
                color += _Silver.rgb * (1.0 - thick) * (0.15 + 1.2 * towardMoon) * puff.a;

                float dist = length(_WorldSpaceCameraPos - p);
                float haze = 1.0 - exp(-pow(max(dist / _HazeDist.x, 1e-4), _HazeDist.y) * 0.693);
                color = lerp(color, unity_FogColor.rgb * (1.0 + 0.5 * towardMoon), haze);

                float alpha = puff.a * i.color.a * _Opacity;
                alpha *= ArenaDepthFade(i.positionCS, i.worldAndDepth.w, _SoftFade);
                alpha *= saturate((i.worldAndDepth.w - 2.0) / max(_NearFade, 0.01));
                return half4(color, saturate(alpha) * _Fade);
            }
            ENDHLSL
        }
    }
}
