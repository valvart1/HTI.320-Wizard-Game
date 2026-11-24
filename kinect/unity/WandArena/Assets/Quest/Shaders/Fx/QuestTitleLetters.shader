// The title's carved letters (TitleLetters.obj / TitleSubtitle.obj, built in Blender from IM Fell English).
// Moon-silver metal, lit by the scene's moon: QuestTitleFx sets _MoonDir (world, toward the moon's disc) and
// _MoonColor every frame, so the highlights sit on the edges that face the moon the player sees.
//  - the letter faces: a silver gradient from the top of the letters to their foot (the mockup's #fff -> #6c79a8),
//    a soft reflection of the night sky, and the moon's diffuse light
//  - the bevels: a chrome-like reflection (bright band above the horizon, dark below), the moon's highlight
//  - a cool fresnel glow on the rims (the emissive edge; bloom spreads it)
//  - a slow light sweep: a diagonal band that crosses the letters every _Sweep.y seconds
//  - forming (_Form 0..1, at the title's start): a ragged bright front runs from the left; behind it the letters are
//  - the dissolve (_Dissolve 0..1): another such front; behind it the letters are gone (QuestTitleFx emits the
//    motes there)
// Object space: x along the text (_Extent.x .. _Extent.y), y up (_Extent.z .. _Extent.w), the face toward -z.
Shader "Quest/TitleLetters"
{
    Properties
    {
        _Top ("Silver at the top", Color) = (1, 1, 1, 1)
        _Mid ("Silver in the middle", Color) = (0.875, 0.898, 0.984, 1)
        _Low ("Silver lower down", Color) = (0.62, 0.667, 0.84, 1)
        _Foot ("Silver at the foot", Color) = (0.42, 0.475, 0.66, 1)
        _Exposure ("Brightness of the face", Float) = 1.0
        _SkyTint ("Sky the bevels reflect", Color) = (0.55, 0.65, 0.95, 1)
        [HDR] _RimColor ("Fresnel glow", Color) = (0.45, 0.65, 1.4, 1)
        _RimPower ("Fresnel power", Float) = 3
        [HDR] _SweepColor ("Light sweep", Color) = (1.6, 1.7, 2.0, 1)
        _Sweep ("Sweep: width, period (s), slant, offset (s)", Vector) = (0.05, 7.5, 0.35, 1.5)
        _MoonDir ("Toward the moon (world)", Vector) = (0.4, 0.5, 0.75, 0)
        [HDR] _MoonColor ("Moon light", Color) = (0.9, 0.95, 1.2, 1)
        _Extent ("Object box: x min, x max, y min, y max", Vector) = (-3.6, 3.6, -0.6, 0.6)
        _NoiseTex ("Noise (r = fbm, g = finer fbm)", 2D) = "gray" {}
        _Form ("Forming front (0 = none yet, 1 = whole)", Range(0, 1)) = 1
        _Dissolve ("Dissolve front (0 = whole, 1 = gone)", Range(0, 1)) = 0
        [HDR] _EdgeColor ("Dissolve edge", Color) = (2.2, 2.6, 4.0, 1)
        _Fade ("Brightness (the start fade, 0..1)", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        // The same block in every pass, so the SRP batcher accepts the shader.
        CBUFFER_START(UnityPerMaterial)
            float4 _Top;
            float4 _Mid;
            float4 _Low;
            float4 _Foot;
            float4 _SkyTint;
            float4 _RimColor;
            float4 _SweepColor;
            float4 _Sweep;
            float4 _MoonDir;
            float4 _MoonColor;
            float4 _Extent;
            float4 _EdgeColor;
            float _Exposure;
            float _RimPower;
            float _Dissolve;
            float _Form;
            float _Fade;
        CBUFFER_END

        // How far a point is inside what shows (> 0 = it shows): the letters form from the left behind one ragged
        // front (_Form) and dissolve from the left behind another (_Dissolve).
        float DissolveLeft(float3 positionOS)
        {
            if (_Dissolve <= 0.0 && _Form >= 1.0) return 1.0;
            float x = (positionOS.x - _Extent.x) / max(_Extent.y - _Extent.x, 1e-3);
            float2 uv = positionOS.xy * float2(0.9, 0.9);
            float n = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv, 0).r * 0.6
                    + SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv * 3.1 + 0.37, 0).g * 0.4;
            float v = x * 0.82 + n * 0.3;
            float gone = v - lerp(-0.12, 1.2, _Dissolve);
            float formed = lerp(-0.15, 1.17, _Form) - v;
            return min(gone, formed);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 faceWS : TEXCOORD3;          // the letters' face direction (object -z) in the world
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionOS = input.positionOS.xyz;
                o.faceWS = TransformObjectToWorldDir(float3(0.0, 0.0, -1.0));
                return o;
            }

            // The night sky as a mirror sees it (view space, y up): dark blue overhead, a pale band just above the
            // horizon, and the dark land and clouds below it.
            float3 Sky(float3 r)
            {
                float y = r.y;
                float3 overhead = _SkyTint.rgb * 0.22;
                float3 band = float3(1.0, 1.0, 1.05) * 1.25;
                float3 below = _SkyTint.rgb * 0.06;
                float3 c = lerp(below, overhead, smoothstep(-0.08, 0.02, y));
                float b1 = (y - 0.10) / 0.10, b2 = (y + 0.05) / 0.05;
                c += band * exp(-b1 * b1);
                c += float3(0.6, 0.7, 1.0) * 0.35 * exp(-b2 * b2);      // the cloud sea's bright edge
                return c;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float left = DissolveLeft(i.positionOS);
                clip(left);

                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 l = normalize(_MoonDir.xyz);
                float3 face = normalize(i.faceWS);
                float facing = saturate(dot(n, face));
                float flat = pow(facing, 24.0);                 // 1 on the faces, 0 on the bevels and sides
                float ndv = saturate(dot(n, v));

                // ---- the silver of the face: a gradient down the letters
                float h = saturate((i.positionOS.y - _Extent.z) / max(_Extent.w - _Extent.z, 1e-3));
                float3 silver = lerp(_Foot.rgb, _Low.rgb, smoothstep(0.0, 0.35, h));
                silver = lerp(silver, _Mid.rgb, smoothstep(0.3, 0.62, h));
                silver = lerp(silver, _Top.rgb, smoothstep(0.6, 1.0, h));

                // ---- what the metal mirrors (view space, so the band always lies across the letters)
                float3 r = reflect(-v, n);
                float3 rv = mul((float3x3)UNITY_MATRIX_V, r);
                float3 mirror = Sky(rv);

                // ---- the moon: soft light on the faces, sharp highlights on the bevels
                float ndl = dot(n, l);
                float wrap = saturate(ndl * 0.5 + 0.5);
                float3 hv = normalize(l + v);
                float spec = pow(saturate(dot(n, hv)), 90.0) * 2.4 + pow(saturate(dot(n, hv)), 18.0) * 0.25;

                // the metal is not quite even: a faint cloudiness over the faces
                float grain = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, i.positionOS.xy * float2(0.55, 1.4) + 0.13).g;
                float3 faceColor = silver * _Exposure * (0.78 + 0.32 * wrap) * (0.9 + 0.2 * grain) + mirror * 0.08;
                float3 bevelColor = mirror * lerp(float3(0.7, 0.75, 0.9), silver, 0.5) + silver * 0.12;
                float3 color = lerp(bevelColor, faceColor, flat);
                color += _MoonColor.rgb * spec * (1.0 - flat * 0.85);

                // ---- the emissive edge: fresnel on the rims, a little brighter toward the top of the letters
                float rim = pow(1.0 - ndv, _RimPower) * (1.0 - flat * 0.9);
                color += _RimColor.rgb * rim * (0.6 + 0.6 * h);

                // ---- the light sweep: a slanted band that crosses the letters, brightest on the bevels
                float span = _Extent.y - _Extent.x;
                float s = (i.positionOS.x - _Extent.x) / max(span, 1e-3) + (i.positionOS.y - _Extent.z) / max(span, 1e-3) * _Sweep.z * 4.0;
                float phase = frac((_Time.y + _Sweep.w) / max(_Sweep.y, 0.1));
                float at = phase * 2.2 - 0.4;                   // the band is on the letters for about 40 % of the period
                float sb = (s - at) / max(_Sweep.x, 1e-3);
                float band = exp(-sb * sb);
                color += _SweepColor.rgb * band * (0.28 + 1.0 * (1.0 - flat));

                // ---- the bright edge of the forming and the dissolving front
                if (_Dissolve > 0.0 || _Form < 1.0)
                {
                    float edge = 1.0 - smoothstep(0.0, 0.05, left);
                    color = lerp(color, color * 0.6, edge) + _EdgeColor.rgb * edge * edge;
                }
                return half4(color * _Fade, 1.0);
            }
            ENDHLSL
        }

        // Depth: URP's depth texture (soft particles, the ambient occlusion) sees the letters.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionOS : TEXCOORD0; };

            Varyings vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.positionOS = positionOS.xyz;
                return o;
            }

            half frag(Varyings i) : SV_Target
            {
                clip(DissolveLeft(i.positionOS));
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionOS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.positionOS = input.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                clip(DissolveLeft(i.positionOS));
                return half4(normalize(i.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
