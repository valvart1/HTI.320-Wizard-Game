// The shield: a dome of hexagonal cells seen from the inside. ShieldSpell.cs animates the properties.
//  - cells pop in as a wave spreading from _Origin (where the circle was drawn), each with a white edge flash
//  - a screen-space mask keeps the middle of the view almost clear, so the targets stay readable
//  - a bright seam where the dome meets the floor and props (depth intersection)
//  - up to four ripples (_Ripple0.._Ripple3: xyz = world position on the dome, w = start time)
//  - cells flicker out one by one when _Dissolve goes 0 -> 1
Shader "Arena/ShieldDome"
{
    Properties
    {
        [HDR] _Color ("Cell line colour", Color) = (0.55, 1.98, 3, 1)
        [HDR] _FlashColor ("Pop-in flash colour", Color) = (3, 3.4, 4, 1)
        [HDR] _RippleColor ("Ripple colour", Color) = (4, 3.3, 1.9, 1)
        _CellSize ("Cell size (m)", Float) = 0.42
        _LineWidth ("Line width", Range(0.005, 0.2)) = 0.03
        _Fill ("Cell fill", Range(0, 1)) = 0.035
        _CenterClear ("Brightness at screen centre", Range(0, 1)) = 0.15
        _Radius ("Dome radius (m)", Float) = 3.8
        _Origin ("Wave origin (world)", Vector) = (0, 1.5, 3.8, 0)
        _Wave ("Wave distance (m)", Float) = 100
        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _Seam ("Seam brightness", Float) = 2.5
        _SeamWidth ("Seam width (m)", Float) = 0.12
        _Ripple0 ("Ripple 0", Vector) = (0, 0, 0, -100)
        _Ripple1 ("Ripple 1", Vector) = (0, 0, 0, -100)
        _Ripple2 ("Ripple 2", Vector) = (0, 0, 0, -100)
        _Ripple3 ("Ripple 3", Vector) = (0, 0, 0, -100)
        _ShieldTime ("Unscaled time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+30" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Front      // the camera stands inside the dome

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "ArenaCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _FlashColor;
                float4 _RippleColor;
                float4 _Origin;
                float4 _Ripple0;
                float4 _Ripple1;
                float4 _Ripple2;
                float4 _Ripple3;
                float _CellSize;
                float _LineWidth;
                float _Fill;
                float _CenterClear;
                float _Radius;
                float _Wave;
                float _Dissolve;
                float _Seam;
                float _SeamWidth;
                float _ShieldTime;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float4 worldAndDepth : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.positionOS = input.positionOS.xyz;
                o.worldAndDepth = float4(positionWS, -TransformWorldToView(positionWS).z);
                return o;
            }

            float HexDistance(float2 p)
            {
                p = abs(p);
                return max(dot(p, float2(0.5, 0.8660254)), p.x);
            }

            // xy = position inside the cell, zw = cell id (its centre).
            float4 HexCell(float2 uv)
            {
                const float2 r = float2(1.0, 1.7320508);
                const float2 h = r * 0.5;
                float2 a = uv - r * floor(uv / r) - h;
                float2 b = (uv - h) - r * floor((uv - h) / r) - h;
                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                return float4(gv, uv - gv);
            }

            float Ripple(float3 p, float4 ripple)
            {
                float age = _ShieldTime - ripple.w;
                if (age < 0.0 || age > 1.6) return 0.0;
                float d = distance(p, ripple.xyz);
                float ring = d - age * 3.2;
                // Two trailing rings, fading with age and distance.
                float wave = exp(-ring * ring * 30.0) + 0.5 * exp(-(ring + 0.35) * (ring + 0.35) * 30.0);
                return wave * saturate(1.0 - age / 1.6) * saturate(1.5 - d * 0.25);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.positionOS);
                float3 p = i.worldAndDepth.xyz;

                // Azimuth / elevation mapping in metres along the dome surface.
                float azimuth = atan2(dir.x, dir.z);
                float elevation = asin(saturate(dir.y));
                float2 uv = float2(azimuth, elevation) * (_Radius / _CellSize);
                float4 cell = HexCell(uv);
                float edge = 0.5 - HexDistance(cell.xy);      // 0 on the cell border, 0.5 in the middle
                float id = ArenaHash21(cell.zw + 17.0);

                // Where is this cell's centre on the dome (to time its pop-in)?
                float2 centre = cell.zw * (_CellSize / _Radius);
                float3 centreDir = float3(sin(centre.x) * cos(centre.y), sin(centre.y), cos(centre.x) * cos(centre.y));
                float3 originDir = normalize(_Origin.xyz - TransformObjectToWorld(float3(0, 0, 0)));
                float arc = acos(clamp(dot(centreDir, originDir), -1.0, 1.0)) * _Radius;
                float since = _Wave - arc - id * 0.9;         // metres the wave is past this cell
                float present = step(0.0, since) * step(_Dissolve * 1.05, id + 0.05 * sin(_ShieldTime * 40.0 + id * 90.0));
                float flash = saturate(1.0 - since / 2.2) * step(0.0, since);

                float ripples = Ripple(p, _Ripple0) + Ripple(p, _Ripple1) + Ripple(p, _Ripple2) + Ripple(p, _Ripple3);

                float lines = smoothstep(_LineWidth, _LineWidth * 0.25, edge);
                float glow = smoothstep(0.22, 0.0, edge) * 0.25;
                float caustic = ArenaNoise(uv * 0.07 + float2(_ShieldTime * 0.03, _ShieldTime * 0.017));
                float fill = _Fill * (0.4 + 1.2 * caustic) + flash * flash * 0.14;

                // Readability: nearly clear in the middle of the screen, full strength toward the edges and the floor.
                float2 screen = GetNormalizedScreenSpaceUV(i.positionCS) * 2.0 - 1.0;
                screen.x *= _ScreenParams.x / _ScreenParams.y * 0.75;
                float mask = lerp(_CenterClear, 1.0, smoothstep(0.3, 1.25, length(screen)));
                mask = max(mask, 0.55 * exp(-p.y * 1.4));
                mask = saturate(mask + ripples * 0.6 + flash * 0.3);

                half3 rgb = _Color.rgb * (lines + glow + fill) * mask * present;
                rgb += _FlashColor.rgb * (flash * (lines * 0.8 + 0.03)) * present;
                rgb += _RippleColor.rgb * ripples * (0.04 + lines * 0.9) * step(0.0, since);

                // Seam where the dome cuts through the floor and props.
                if (_ArenaReflectionPass < 0.5)
                {
                    float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                    float sceneDepth = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                    float seam = saturate(1.0 - (sceneDepth - i.worldAndDepth.w) / _SeamWidth);
                    float floorBand = exp(-p.y * 9.0);
                    rgb += _Color.rgb * (seam * seam + floorBand * 0.6) * _Seam * step(0.0, _Wave - arc) * (1.0 - _Dissolve);
                }
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }
    }
}
