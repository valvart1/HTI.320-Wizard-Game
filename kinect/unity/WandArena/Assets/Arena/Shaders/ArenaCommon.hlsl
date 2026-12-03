// Shared helpers for the Arena effect shaders: the moon beam mask, noise, depth fade and fog.
// The globals are set from C# (MoonBeams.cs, PlanarReflection.cs, RoomReactions.cs, FlashController.cs).
#ifndef ARENA_COMMON_INCLUDED
#define ARENA_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

TEXTURE2D(_ArenaWindowTex);   SAMPLER(sampler_ArenaWindowTex);   // stained glass: rgb colour, a = glass (1) or stone (0)
TEXTURE2D(_ArenaNoiseTex);    SAMPLER(sampler_ArenaNoiseTex);    // tiling noise: r = fbm, g = finer fbm, b = cells
float4 _ArenaWindowRect;      // the wall rectangle the window texture covers: x0, y0, 1/width, 1/height
float4 _ArenaMoonDir;         // xyz = unit vector from the scene toward the moon, w = z of the window wall
float4 _ArenaMoonColor;       // moon colour x intensity, for smoke and dust lit by the beams
float4 _ArenaAmbient;         // ambient colour for lit particles
float _ArenaShaftBoost;       // 1 at rest; the presence ramp and lightning flashes change it
float4 _ArenaShaftTint;       // white at rest; a spell can colour the shafts (MoonBeams.Tint)
float _ArenaFlash;            // extra white light on lit particles during a lightning flash
float _ArenaReflectionPass;   // 1 while the planar reflection camera renders (it has no depth texture)

// How much moonlight reaches the world position p: follows the light back to the window wall and looks up
// the glass there. lod blurs the result (the same function draws soft shafts and crisp dust motes).
float4 ArenaMoonSample(float3 p, float lod)
{
    float s = (_ArenaMoonDir.w - p.z) / _ArenaMoonDir.z;
    float3 q = p + _ArenaMoonDir.xyz * s;
    float2 uv = (q.xy - _ArenaWindowRect.xy) * _ArenaWindowRect.zw;
    float4 glass = SAMPLE_TEXTURE2D_LOD(_ArenaWindowTex, sampler_ArenaWindowTex, uv, lod);
    float inside = step(0.0, s) * step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
    return glass * inside;
}

float ArenaMoonMask(float3 p, float lod)
{
    return ArenaMoonSample(p, lod).a;
}

float ArenaNoise(float2 uv)
{
    return SAMPLE_TEXTURE2D(_ArenaNoiseTex, sampler_ArenaNoiseTex, uv).r;
}

float ArenaHash21(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// Screen-door noise that is stable per pixel (Jimenez' interleaved gradient noise).
float ArenaPixelNoise(float2 pixel)
{
    return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
}

// 0 where the surface touches the scene behind it, 1 when it is 'distance' metres in front.
// positionCS is the SV_POSITION input of the fragment shader, eyeDepth the fragment's view-space depth.
float ArenaDepthFade(float4 positionCS, float eyeDepth, float distance)
{
    if (_ArenaReflectionPass > 0.5 || distance <= 0.0) return 1.0;
    float2 uv = GetNormalizedScreenSpaceUV(positionCS);
    float sceneDepth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
    return saturate((sceneDepth - eyeDepth) / distance);
}

// Additive effects fade out in fog instead of taking the fog colour.
float ArenaFogFade(float fogFactor)
{
    return ComputeFogIntensity(fogFactor);
}

#endif
