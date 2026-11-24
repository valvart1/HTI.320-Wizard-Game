// The clouds under the castle at the title, and the mist over them: one pass over the whole picture (the mesh's
// corners are the screen's corners, QTitleCloudScreen), drawn before the title's other transparent things.
//
// The clouds are a volume, not a sheet (a sheet read as a sea: a flat plane, a hard horizon, a pattern that scrolled
// like waves, a sheen under the moon, the crag and the mountains standing in it with a waterline). A field of billows
// (T_QTitleCloudField, baked by QuestTitleBuilder.Sky.cs: rounded domes of many sizes) gives the height of the cloud's
// top over every point of the ground plan, between a floor and a ceiling (_Levels). Each pixel's view ray is walked
// down through that slab in a few strides (_Steps): long ones while the cloud is far below the ray, short ones as it
// comes near (the secant through the last two looks says where), one more look where the ray goes in. The cloud is thin
// at its top and dense a little under it (_Scale.z), so a billow's edge is soft, the billows hide one another and the
// feet of the crag and the mountains as real lumps do, and they shift against each other when the camera moves.
// The light is the moon's disc: at the point the ray meets, a look a few metres toward the moon gives the slope
// there (its side toward the moon is silver, its far side dark), a longer look tells whether a neighbour stands in the
// light's way, and the clefts between the billows are dark. Thin edges seen toward the moon shine (the silver
// lining). Nothing reflects: no sheen, no glint, no path of light under the moon.
// The two sizes of billows drift at different speeds, so the lumps grow, merge and sink instead of sliding past like
// waves. Round the castle the billows are lower and flatter (_Near, _NearShape: LEVEL's rule, no cloud near the
// terrace).
// The mist: an air that is thick at the clouds' top and thins upward (_Mist), in uneven veils, under a thinner, taller
// haze (_Haze). It lies over the far clouds, the crag's foot and the feet of the mountains; far off the deck melts
// into it, and it stands a few degrees up into the sky over the horizon, so there is no line where the clouds end.
// Reads the camera's depth texture: whatever is solid ends the ray. QuestTitleFx sets _MoonDir, _LightRel, _Glow,
// _Steps and _Fade.
Shader "Quest/TitleClouds"
{
    Properties
    {
        _FieldTex ("Cloud field (r = large billows, g = small billows, b = veils)", 2D) = "gray" {}
        _Lit ("Moonlit cloud", Color) = (0.424, 0.461, 0.601, 1)
        _Shadow ("Shadowed cloud", Color) = (0.137, 0.165, 0.255, 1)
        _Deep ("Deep between the billows", Color) = (0.052, 0.078, 0.129, 1)
        [HDR] _Edge ("Silver edges toward the moon", Color) = (0.75, 0.82, 1.05, 1)
        _Levels ("Heights (m): floor, large billows, small billows, ceiling", Vector) = (-52, 38, 18, 4)
        _Scale ("Tiles per metre: large, small; soft edge (m); density (1/m)", Vector) = (0.000667, 0.0025, 2.5, 0.25)
        _Wind ("Drift (m/s): large x, z; small x, z", Vector) = (1.1, 0.45, 0.6, 1.15)
        _Near ("Round the castle: centre x, z; radius from, to (m)", Vector) = (0, 45, 95, 330)
        _NearShape ("Round the castle: the mean top (m), lower by (m), billows' height (share)", Vector) = (-21, 5, 0.55, 0)
        _Mist ("Mist: level (m), scale height (m), density at the level (1/m), veils (0..1)", Vector) = (-18, 10, 0.0015, 0.6)
        _Haze ("Haze over the mist: scale height (m), density at the mist's level (1/m), reach (m); both under the level (share)", Vector) = (80, 0.0005, 60000, 0.3)
        _MistColor ("Mist and haze (times the fog colour)", Color) = (0.8, 0.81, 0.86, 1)
        _Far ("Far: the walk ends (m), fog density, veil tiles per metre, toward the moon brighter by", Vector) = (2600, 0.0009, 0.0011, 0.6)
        _Light ("Light: near look (m), far look (m), least elevation (sine), follow the scene's light (0..1)", Vector) = (5, 45, 0.2, 0.7)
        _Shade ("Light: the slope's range (from, to), the neighbour's shadow (from, to)", Vector) = (0, 0.6, -0.1, 0.15)
        _Shade2 ("Light: clefts (gain, power), light low on a billow (0..1), silver rim", Vector) = (1.6, 2, 0.3, 0.5)
        _Walk ("Walk: jitter (0..1), reach of a stride (0..1), least stride (m), least stride (share of the distance)", Vector) = (0.2, 0.9, 2, 0.012)
        _Walk2 ("Walk: longest stride (even strides), stride inside (m), finer at the crossing (mips), coarseness", Vector) = (2.5, 5, 5, 0.5)
        _Fine ("Fineness: least sine of the view, bias, the far look's mips, lit from this opacity", Vector) = (0.08, 1, 2, 0.02)
        _Steps ("Strides through the cloud", Float) = 16
        _MoonDir ("Toward the moon's disc (world)", Vector) = (0.956, 0.242, 0.169, 0)
        _LightRel ("The scene's light now, relative to the title's own (rgb)", Vector) = (1, 1, 1, 0)
        _Glow ("The castle's own light on the clouds (rgb), reach (m)", Vector) = (0, 0, 0, 220)
        _Fade ("Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-60" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Assets/Arena/Shaders/ArenaCommon.hlsl"

            #define MAX_STEPS 24

            TEXTURE2D(_FieldTex); SAMPLER(sampler_FieldTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _FieldTex_TexelSize;
                float4 _Lit;
                float4 _Shadow;
                float4 _Deep;
                float4 _Edge;
                float4 _Levels;
                float4 _Scale;
                float4 _Wind;
                float4 _Near;
                float4 _NearShape;
                float4 _Mist;
                float4 _Haze;
                float4 _MistColor;
                float4 _Far;
                float4 _Light;
                float4 _Shade;
                float4 _Shade2;
                float4 _Walk;
                float4 _Walk2;
                float4 _Fine;
                float4 _MoonDir;
                float4 _LightRel;
                float4 _Glow;
                float _Steps;
                float _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                // The mesh's corners are the screen's corners: the pass covers the whole picture.
                o.positionCS = float4(input.positionOS.xy, 0.5, 1.0);
                return o;
            }

            // The cloud's top (world y) over a point of the ground plan. lod: the two fields' mip levels.
            float Top(float2 xz, float2 lod)
            {
                float t = _Time.y;
                float2 a = (xz - _Wind.xy * t) * _Scale.x;
                float2 b = xz - _Wind.zw * t;
                b = float2(b.x * 0.891 - b.y * 0.454, b.x * 0.454 + b.y * 0.891) * _Scale.y;      // turned 27 degrees: no shared grid
                float large = SAMPLE_TEXTURE2D_LOD(_FieldTex, sampler_FieldTex, a, lod.x).r;
                float small = SAMPLE_TEXTURE2D_LOD(_FieldTex, sampler_FieldTex, b, lod.y).g;
                float h = _Levels.x + _Levels.y * large + _Levels.z * small * (0.35 + 0.65 * large);
                float away = smoothstep(_Near.z, _Near.w, length(xz - _Near.xy));
                float near = _NearShape.x - _NearShape.y + (h - _NearShape.x) * _NearShape.z;
                return lerp(near, h, away);
            }

            // The fields' mip levels for a footprint of 'metres' on the ground.
            float2 Lod(float metres)
            {
                return log2(max(metres * _Scale.xy * _FieldTex_TexelSize.z, 1.0));
            }

            // The integral of clamp(s / soft, 0, 1) over s (s = metres under the cloud's top).
            float Dense(float s, float soft)
            {
                float a = clamp(s, 0.0, soft);
                return a * a / (2.0 * soft) + max(s - soft, 0.0);
            }

            // The mean of clamp(s / soft, 0, 1) along a stretch whose ends are sa and sb under the top.
            float MeanDensity(float sa, float sb, float soft)
            {
                float ds = sb - sa;
                return abs(ds) > 1e-3 ? (Dense(sb, soft) - Dense(sa, soft)) / ds : saturate(sa / soft);
            }

            // How much of an air lies along a ray of length t (optical depth): the air is 'thick' (1/m) at _Mist.x, thins
            // upward by the scale height 'height', and under _Mist.x (down between the billows) it is 'pool' times as
            // thick as at it. The camera is above _Mist.x.
            float AirAlong(float3 ro, float3 rd, float t, float height, float thick, float pool)
            {
                // the stretch above the level, and what is left of the ray under it
                float tLevel = rd.y < -1e-4 ? max(ro.y - _Mist.x, 0.0) / -rd.y : 1e9;
                float above = min(t, tLevel);
                float k = clamp(rd.y * above / height, -30.0, 30.0);
                float density = thick * exp(-max(ro.y - _Mist.x, 0.0) / height);
                float along = abs(k) > 1e-3 ? (1.0 - exp(-k)) / k : 1.0;
                return density * above * along + thick * pool * max(t - tLevel, 0.0);
            }

            // The mist (in veils) and the haze over it along a ray of length t.
            float MistAlong(float3 ro, float3 rd, float t, float veils)
            {
                return AirAlong(ro, rd, t, _Mist.y, _Mist.z, _Haze.w) * veils + AirAlong(ro, rd, min(t, _Haze.z), _Haze.x, _Haze.y, _Haze.w);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
            #if UNITY_REVERSED_Z
                float raw = SampleSceneDepth(uv);
            #else
                float raw = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, SampleSceneDepth(uv));
            #endif
                float3 ro = _WorldSpaceCameraPos;
                float3 toScene = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP) - ro;
                float sceneDist = length(toScene);
                float3 rd = toScene / max(sceneDist, 1e-4);
                // Nothing solid there (the sky's dome writes no depth): the ray goes on.
                float tScene = sceneDist > _ProjectionParams.z * 0.97 ? 1e6 : sceneDist;

                float3 moon = normalize(_MoonDir.xyz);
                float3 light = normalize(float3(moon.x, max(moon.y, _Light.z), moon.z));
                float toward = saturate(dot(rd, moon));
                float3 relative = lerp(float3(1.0, 1.0, 1.0), max(_LightRel.rgb, 0.0), _Light.w);
                float3 mistColor = unity_FogColor.rgb * _MistColor.rgb * (1.0 + _Far.w * toward * toward * toward)
                                   * lerp(float3(1.0, 1.0, 1.0), relative, 0.5);

                // ---- the slab between the floor and the ceiling
                float dy = abs(rd.y) < 1e-4 ? (rd.y < 0.0 ? -1e-4 : 1e-4) : rd.y;
                float ta = (_Levels.w - ro.y) / dy, tb = (_Levels.x - ro.y) / dy;
                float tEnter = max(min(ta, tb), 0.0);
                float tFloor = dy < 0.0 ? tb : 1e6;
                float tEnd = min(tScene, _Far.x);
                float tExit = min(max(ta, tb), tEnd);

                float3 cloud = float3(0.0, 0.0, 0.0);       // premultiplied
                float through = 1.0;                         // what still passes
                float tSum = 0.0;
                if (tExit > tEnter + 0.01)
                {
                    float steps = clamp(_Steps, 4.0, float(MAX_STEPS));
                    float base = (tExit - tEnter) / steps;
                    float flatLength = length(rd.xz);
                    float soft = _Scale.z, sigma = _Scale.w;
                    float reach = max(_Levels.y + _Levels.z, 1.0);
                    // A pixel's footprint on the cloud a metre away, stretched where the view grazes: what the light reads.
                    float pixel = 2.0 / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y) * _Fine.y / sqrt(max(abs(rd.y), _Fine.x));

                    float t0 = tEnter + base * _Walk.x * 0.5 * ArenaPixelNoise(i.positionCS.xy);
                    float stride = base;
                    float s0 = Top(ro.xz + rd.xz * t0, Lod(stride * flatLength * _Walk2.w)) - (ro.y + rd.y * t0);
                    UNITY_LOOP
                    for (int k = 0; k < MAX_STEPS; k++)
                    {
                        if (float(k) >= steps || through < 0.02 || t0 >= tExit - 1e-3) break;
                        float t1 = min(t0 + stride, tExit);
                        // The fields are read as coarsely as the stride is long, so no billow slips between two looks.
                        float2 lod = Lod((t1 - t0) * flatLength * _Walk2.w);
                        float s1 = Top(ro.xz + rd.xz * t1, lod) - (ro.y + rd.y * t1);

                        // Where the ray goes into the cloud in this stride: one finer look at the secant's point.
                        bool crossing = s0 < 0.0 && s1 > 0.0;
                        float fc = crossing ? s0 / (s0 - s1) : 0.5;
                        float tc = lerp(t0, t1, fc);
                        float sc = lerp(s0, s1, fc);
                        if (crossing) sc = Top(ro.xz + rd.xz * tc, max(Lod(tc * pixel), lod - _Walk2.z)) - (ro.y + rd.y * tc);

                        float depth = MeanDensity(s0, sc, soft) * (tc - t0) + MeanDensity(sc, s1, soft) * (t1 - tc);
                        float a = 1.0 - exp(-sigma * depth);
                        if (a > _Fine.w)
                        {
                            float tHit = t0;
                            if (crossing) tHit = sc >= 0.0 ? lerp(t0, tc, saturate(s0 / (s0 - sc))) : lerp(tc, t1, saturate(sc / (sc - s1)));
                            float3 p = ro + rd * tHit;
                            float2 fine = Lod(tHit * pixel);
                            float here = Top(p.xz, fine) - p.y;

                            // The slope toward the moon (a near look), and a neighbour in the light's way (a far one).
                            float3 q1 = p + light * _Light.x, q2 = p + light * _Light.y;
                            float g1 = (here - (Top(q1.xz, fine) - q1.y)) / _Light.x;
                            float g2 = (max(here, 0.0) - (Top(q2.xz, fine + _Fine.z) - q2.y)) / _Light.y;
                            float lit = smoothstep(_Shade.x, _Shade.y, g1) * smoothstep(_Shade.z, _Shade.w, g2);
                            // High on a billow the sky's light reaches; down in the clefts it does not (high and low
                            // as the billows are there: round the castle they are lower and flatter).
                            float away = smoothstep(_Near.z, _Near.w, length(p.xz - _Near.xy));
                            float low = lerp(_NearShape.x - _NearShape.y + (_Levels.x - _NearShape.x) * _NearShape.z, _Levels.x, away);
                            float open = saturate((p.y - low) / (reach * lerp(_NearShape.z, 1.0, away)) * _Shade2.x);
                            float3 c = lerp(_Deep.rgb, _Shadow.rgb, pow(open, _Shade2.y));
                            c += _Lit.rgb * relative * (lit * lerp(_Shade2.z, 1.0, open) * (1.0 + 0.9 * toward * toward));
                            // The silver rim of a billow's moon side, and the silver lining: thin cloud between the eye and the moon.
                            c += _Edge.rgb * relative * (_Shade2.w * lit * lit * lit * open * (0.5 + 1.5 * toward * toward)
                                                         + pow(toward, 5.0) * (1.0 - a) * (1.0 - a) * (0.25 + 0.75 * lit));
                            // The castle's own light on the billows round it (the prologue's golden beats).
                            float2 fromCastle = (p.xz - _Near.xy) / max(_Glow.w, 1.0);
                            c += _Glow.rgb * (open * exp(-dot(fromCastle, fromCastle)));

                            cloud += c * (through * a);
                            tSum += tHit * (through * a);
                            through *= 1.0 - a;
                        }

                        // The next stride. Outside: toward where the cloud's top will be met, by the secant through the
                        // last two looks and by the ray's own fall (were the top level from here on), never past either.
                        float closing = (s1 - s0) / max(t1 - t0, 1e-3);
                        float predicted = closing > 1e-4 ? -s1 / closing : 1e6;
                        float level = -s1 / max(-rd.y, 0.02);
                        float least = max(_Walk.z, t1 * _Walk.w);
                        stride = s1 < 0.0 ? clamp(min(predicted, level) * _Walk.y, least, max(base * _Walk2.x, least)) : max(least, _Walk2.y);
                        t0 = t1;
                        s0 = s1;
                    }
                    // Out of strides before the slab's end (a ray that skims far over the tops): it meets the far cloud.
                    if (through >= 0.02 && rd.y < 0.0 && t0 < tExit - 1e-3 && tExit < tEnd - 1e-3)
                    {
                        cloud += lerp(_Deep.rgb, _Shadow.rgb, 0.5) * through;
                        tSum += max(t0, min(tFloor, _Far.x)) * through;
                        through = 0.0;
                    }
                }
                // The floor: under the billows the cloud is closed and dark.
                if (tFloor <= tEnd && through > 0.0)
                {
                    cloud += _Deep.rgb * through;
                    tSum += tFloor * through;
                    through = 0.0;
                }

                // ---- the air: the scene's fog and the mist over the clouds, the mist over what lies behind them
                float covered = 1.0 - through;
                float tCloud = tSum / max(covered, 1e-4);
                float veil = SAMPLE_TEXTURE2D_LOD(_FieldTex, sampler_FieldTex, (ro.xz + rd.xz * min(tScene, 900.0)) * _Far.z
                                                  + float2(_Time.y * 0.004, rd.y * 0.6 - _Time.y * 0.0025), 1.0).b;
                float veils = lerp(1.0, 0.35 + 1.3 * veil, _Mist.w);
                float fog = _Far.y * tCloud;
                float airCloud = 1.0 - exp(-fog * fog - MistAlong(ro, rd, tCloud, veils));
                cloud = lerp(cloud, mistColor * covered, airCloud);
                float airBehind = 1.0 - exp(-MistAlong(ro, rd, tScene, veils));

                float3 color = cloud + mistColor * (through * airBehind);
                float alpha = covered + through * airBehind;
                return half4(color * _Fade, saturate(alpha) * _Fade);
            }
            ENDHLSL
        }
    }
}
