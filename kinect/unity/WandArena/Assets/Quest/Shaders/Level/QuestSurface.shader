// The temple's stone, rock and wood. A plain PBR surface (colour, normal and mask maps, lit by URP's own
// UniversalFragmentPBR: moon with its cookie and shadows, every point light, ambient light, fog) with two
// additions that a level built from code needs:
//  - the mesh's vertex colour: rgb tints the surface (every stone its own shade, the pit darker with depth),
//    a is ambient occlusion baked by the mesh generators (creases, joints, under ledges);
//  - "macro variation": a slow noise in world space changes brightness and hue over metres, so a texture
//    that repeats every metre or two never shows its repeat;
//  - "detail": the normal map a second time, several times smaller. One layer alone looks smooth and blown
//    up where the camera stands close to a surface (the rock at the player's feet); the second gives it grain;
//  - "cavity": the photo's own occlusion darkens the colour in joints and hollows, so large blocks keep
//    their mortar lines under flat, warm light.
// Five texture samples, no parallax. The mask is packed as URP/Lit's: r metallic, g occlusion, a smoothness.
Shader "Quest/Surface"
{
    Properties
    {
        _BaseMap ("Colour", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Brightness ("Brightness (a pale stone from a dark photo)", Float) = 1
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        _MaskMap ("Mask (r metallic, g occlusion, a smoothness)", 2D) = "white" {}
        _Metallic ("Metallic (times the mask's r)", Range(0, 1)) = 0
        _Smoothness ("Smoothness (times the mask's a)", Range(0, 1)) = 0.5
        _NoiseTex ("Macro noise (r = brightness, g = hue)", 2D) = "gray" {}
        _MacroScale ("Macro noise: metres per tile", Float) = 9
        _MacroContrast ("Macro noise: brightness variation", Range(0, 1)) = 0.25
        _MacroTint ("Macro noise: tint of the patches", Color) = (1, 1, 1, 1)
        _VertexOcclusion ("Vertex occlusion also darkens direct light", Range(0, 1)) = 0.6
        _DetailScale ("Detail: the normal map again, this many times smaller (0 = off)", Float) = 0
        _DetailStrength ("Detail: strength", Float) = 0.6
        _Cavity ("Cavity: the mask's occlusion darkens joints and hollows", Range(0, 1)) = 0
        [ToggleOff(_ENVIRONMENTREFLECTIONS_OFF)] _EnvironmentReflections ("Reflect the surroundings", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        // The same block in every pass, so the SRP batcher accepts the shader.
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float4 _MacroTint;
            float _Brightness;
            float _BumpScale;
            float _Metallic;
            float _Smoothness;
            float _MacroScale;
            float _MacroContrast;
            float _VertexOcclusion;
            float _DetailScale;
            float _DetailStrength;
            float _Cavity;
            float _EnvironmentReflections;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // The lighting set-ups this project's URP asset can ask for (the build strips the ones it never uses).
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            // The moon only enters through three openings painted into its cookie: without this the whole
            // temple would stand in moonlight.
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            // Light layers (URP rendering layers for lights): the stair shaft and the gate chamber are lit only by
            // their own lights. Without this variant a surface ignores the layers (QUEST-SPEC-ACTS-2-3.md 8.3).
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #pragma multi_compile_fog
            // Set on materials that must not mirror the reflection cubemap (rough stone in a dark room).
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;       // w = the bitangent's sign
                float2 uv : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                float4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                VertexNormalInputs frame = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = frame.normalWS;
                o.tangentWS = float4(frame.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.color = input.color;
                #if defined(_FOG_FRAGMENT)
                    o.fogFactor = 0.0;      // URP then works the fog out per pixel
                #else
                    o.fogFactor = ComputeFogFactor(o.positionCS.z);
                #endif
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv);
                // The fine layer: its slopes are added to the first layer's (off while _DetailScale is 0).
                half3 detailTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv * _DetailScale + 0.37), _DetailStrength);
                normalTS = normalize(half3(normalTS.xy + detailTS.xy * step(0.001, _DetailScale), normalTS.z));
                // The height is mixed into both coordinates, so walls vary too and not only floors.
                float2 macroUv = (i.positionWS.xz + i.positionWS.y * float2(0.37, 0.61)) / max(_MacroScale, 0.01);
                half2 macro = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, macroUv).rg;

                half occlusion = i.color.a;
                half3 albedo = base.rgb * _BaseColor.rgb * i.color.rgb * _Brightness;
                albedo *= 1.0 + (macro.r - 0.5) * 2.0 * _MacroContrast;
                albedo = lerp(albedo, albedo * _MacroTint.rgb, macro.g);
                // Point lights cast no shadows here, so a crease would be as bright as the wall next to it:
                // the baked occlusion also darkens the surface itself a little.
                albedo *= lerp(1.0, occlusion, _VertexOcclusion);
                albedo *= lerp(1.0, mask.g * mask.g, _Cavity);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = mask.r * _Metallic;
                surface.smoothness = mask.a * _Smoothness;
                surface.occlusion = mask.g * occlusion;
                surface.normalTS = normalTS;
                surface.alpha = 1.0;

                float3 normalWS = normalize(i.normalWS);
                float3 tangentWS = normalize(i.tangentWS.xyz);
                float3 bitangentWS = cross(normalWS, tangentWS) * i.tangentWS.w;
                normalWS = normalize(normalTS.x * tangentWS + normalTS.y * bitangentWS + normalTS.z * normalWS);

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogFactor);
                inputData.bakedGI = SampleSH(normalWS);                 // the scene's ambient light
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1.0, 1.0, 1.0, 1.0);

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, 1.0);
            }
            ENDHLSL
        }

        // The moon is the only light with shadows; this pass puts the surface into its shadow map.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;     // set by URP while it renders the shadow map

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };

            float4 vert(Attributes input) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                return ApplyShadowClamping(positionCS);
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        // Depth only: URP's depth texture (the soft edges of glow cards and of the barrier read it).
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }
    }
}
