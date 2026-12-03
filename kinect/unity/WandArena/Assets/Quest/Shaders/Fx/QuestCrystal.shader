// The crystal. QuestCrystalFx.cs raises _Power from 0 to 1 as it wakes (Ignite since decision 48; Restoration before).
//  - powerless: smoky dark quartz. Two layers of structure lie inside it (pale veils 10 cm deep, a slower
//    cloud 38 cm deep); they shift against each other when the camera moves, which is what makes the stone
//    look deep. Its edges catch the moon (a cold rim), and far inside, around the crystal's axis, an ember
//    glows and fades slowly.
//  - restored: light climbs from the foot to the tip behind a bright front. Behind the front the crystal
//    shines from inside: a bright core along its axis, veins where the two layers cross, facets that sparkle
//    one by one, and a faint rainbow on the rims. The brightest point stays near _Peak, so bloom does not
//    swallow the shape.
// The stone itself is lit like every other surface (moon with shadows, the room's point lights, ambient, fog):
// the forward pass fills URP's InputData and SurfaceData and lets URP's Blinn-Phong lighting do the work.
// Heights are world space: _BaseY is the foot, _Height the crystal's height, so the small shards around the
// big one light up as the front passes their height.
// Vertex colour r is a random number per facet (the sparkle's timing); a mesh without vertex colours reads 1,
// and then the facet's own direction tells the facets apart.
Shader "Quest/Crystal"
{
    Properties
    {
        [HDR] _Color ("Colour of the restored light", Color) = (0.85, 4, 3, 1)
        _BaseColor ("Smoky quartz", Color) = (0.05, 0.055, 0.075, 1)
        _LitColor ("Restored quartz", Color) = (0.45, 0.75, 0.72, 1)
        _Specular ("Highlight colour", Color) = (0.36, 0.40, 0.48, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.82
        [HDR] _RimColor ("Rim that catches the moon", Color) = (0.20, 0.28, 0.50, 1)
        [HDR] _EmberColor ("Ember deep inside while powerless", Color) = (0.035, 0.30, 0.25, 1)
        _NoiseTex ("Noise (r = fbm, g = finer fbm)", 2D) = "gray" {}
        _Power ("Restored: 0 = powerless, 1 = to the tip", Range(0, 1)) = 0
        _Glow ("Brightness of the restored light", Float) = 1
        _Wake ("Stirring: the dormant part answers the wand (0..1)", Range(0, 1)) = 0
        _Peak ("Brightest the crystal's own light may get", Float) = 6
        _Core ("Middle of the crystal (world x, y, z)", Vector) = (0, 2, 46, 0)
        _CoreRadius ("Radius of the bright core (m)", Float) = 0.28
        _BaseY ("World height of the foot (m)", Float) = 0.9
        _Height ("Height (m)", Float) = 2.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        // The same block in every pass, so the SRP batcher accepts the shader.
        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 _BaseColor;
            float4 _LitColor;
            float4 _Specular;
            float4 _RimColor;
            float4 _EmberColor;
            float4 _Core;
            float _Smoothness;
            float _Power;
            float _Glow;
            float _Wake;
            float _Peak;
            float _CoreRadius;
            float _BaseY;
            float _Height;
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
            // Light layers (URP rendering layers for lights), as in Quest/Surface (QUEST-SPEC-ACTS-2-3.md 8.3).
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #pragma multi_compile_fog

            #define _SPECULAR_COLOR 1       // URP's Blinn-Phong only adds highlights when this is defined
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 fogAndFacet : TEXCOORD2;     // x = fog factor, y = the facet's random number
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_FOG_FRAGMENT)
                    o.fogAndFacet.x = 0.0;      // URP then works the fog out per pixel
                #else
                    o.fogAndFacet.x = ComputeFogFactor(o.positionCS.z);
                #endif
                o.fogAndFacet.y = input.color.r;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 normal = normalize(i.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float fresnel = pow(1.0 - saturate(dot(normal, view)), 3.0);
                float t = _Time.y;

                // ---- inside the stone: two points on the line of sight, bent a little toward the surface normal
                //      as glass bends light. Their distance from the surface is the parallax between the layers.
                float3 into = normalize(-view - normal * 0.35);
                float3 shallow = i.positionWS + into * 0.10;
                float3 deep = i.positionWS + into * 0.38;
                float na = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, shallow.xy * 0.9 + shallow.z * 0.37 + float2(0.0, -t * 0.012)).r;
                float nb = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(deep.z + deep.x * 0.41, deep.y) * 0.5 + float2(0.3, -t * 0.02)).g;
                float veil = smoothstep(0.5, 0.8, na);                  // pale wisps close under the surface
                float cloud = nb;                                       // slow cloud far inside
                float veins = smoothstep(0.06, 0.0, abs(na - nb));      // thin lines where the two layers cross

                // How close the deep point is to the crystal's axis (the core) and to its middle (the ember).
                float2 fromAxis = deep.xz - _Core.xz;
                float axis = dot(fromAxis, fromAxis);
                float core = exp(-axis / max(_CoreRadius * _CoreRadius, 1e-4));
                float up = (deep.y - _Core.y) / max(_Height * 0.22, 0.01);
                float heart = exp(-axis / 0.05 - up * up);

                // ---- the front of light: below it the crystal is restored. A little ragged, so it is not a ruler line.
                float height = (i.positionWS.y - _BaseY) / max(_Height, 0.01) + (cloud - 0.5) * 0.08;
                float front = _Power * 1.3 - 0.1;                   // under the foot at 0, past the tip at 1
                float restored = smoothstep(front, front - 0.1, height);
                float band = exp(-pow((height - front) / 0.03, 2.0)) * saturate(_Power * 20.0);

                // ---- facets: one random number each, from the vertex colour and the facet's direction
                float facet = frac(i.fogAndFacet.y * 7.31 + dot(floor(normal * 5.0 + 0.5), float3(0.137, 0.271, 0.419)));
                float twinkle = pow(0.5 + 0.5 * sin(t * (1.2 + facet * 2.6) + facet * 40.0), 12.0);
                float glint = pow(saturate(dot(normal, normalize(view + float3(0.25, 0.8, -0.2)))), 48.0);
                float sparkle = twinkle * step(0.5, facet) * 0.7 + glint * 0.7;

                // The restored crystal shines by itself and takes little light from outside: its own lamp stands
                // right next to it and would bleach it white.
                float outside = 1.0 - 0.93 * restored;
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = lerp(_BaseColor.rgb * (0.55 + 0.9 * cloud) + veil * 0.035, _LitColor.rgb * (0.7 + 0.6 * cloud), restored) * outside;
                surface.specular = _Specular.rgb * max(outside, 0.25);
                surface.smoothness = _Smoothness;
                surface.occlusion = 1.0;
                surface.alpha = 1.0;

                // Powerless: milky veils and the ember show where we look straight into a face; the rim is cold moonlight.
                float sleeping = 1.0 - restored;
                float pulse = 0.35 + 0.65 * (0.5 + 0.5 * sin(t * 0.8));
                // The ember's colour also lies faintly in the whole cloud, so the stone is a dull dark green and never
                // a black shape. _Wake (aimed at, or filling) brightens all of it and adds a rim in the spell's colour.
                float3 asleep = _RimColor.rgb * (fresnel * (0.35 + 0.65 * saturate(normal.y * 0.5 + 0.5)) + veil * (1.0 - fresnel) * 0.10)
                              + _EmberColor.rgb * (heart * pulse + 0.07 + 0.16 * cloud + veil * 0.15) * (1.0 - fresnel);
                // (Kept well below the restored look: an aimed-at crystal must not seem solved already.)
                asleep = asleep * (1.0 + 1.1 * _Wake) + _Color.rgb * (fresnel * 0.3 + core * 0.07 * pulse) * _Wake;
                // Restored: core, veins and sparkling facets in the spell's colour, a rainbow fringe on the rims.
                float inner = (0.14 + 0.3 * cloud + veil * 0.3 + veins * 0.9 + core * 1.5) * (0.78 + 0.44 * facet);
                float3 fringe = 0.5 + 0.5 * cos(6.2831853 * (fresnel * 1.3 + float3(0.0, 0.33, 0.67)) + 1.0);
                float brightest = max(_Color.r, max(_Color.g, _Color.b));
                float3 awake = _Color.rgb * (inner + sparkle + fresnel * 0.7) + fringe * (fresnel * brightest * 0.35);
                float3 emission = asleep * sleeping + (awake * restored + _Color.rgb * band * 2.0) * _Glow;
                // Keeps the hue while limiting the brightest channel.
                emission *= min(1.0, _Peak / max(max(emission.r, max(emission.g, emission.b)), 1e-4));
                surface.emission = emission;

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = normal;
                inputData.viewDirectionWS = view;
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogAndFacet.x);
                inputData.bakedGI = SampleSH(normal);                   // the scene's ambient light
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1.0, 1.0, 1.0, 1.0);

                half4 color = UniversalFragmentBlinnPhong(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, 1.0);
            }
            ENDHLSL
        }

        // The moon is the only light with shadows; this pass puts the crystal into its shadow map.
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
