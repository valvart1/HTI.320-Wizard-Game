// Twinkling stars for the title's sky, over LEVEL's painted stars. The mesh (QuestTitleBuilder: QTitleStars) is a
// set of small quads; each quad's four corners share the star's direction (the vertex position, a unit vector)
// and differ in uv (-1..1). uv2 = (size in degrees, twinkle phase, brightness, warmth). QuestTitleFx keeps the
// object on the camera, as a sky dome; the shader puts each star _Radius metres away and turns its quad to the
// camera. Stars near the horizon and near the moon fade (_MoonDir); the brightest get a small cross of light.
// Drawn with the sky (queue Background + 5): solid things drawn later cover them.
Shader "Quest/TitleStars"
{
    Properties
    {
        [HDR] _Color ("Star light", Color) = (2.2, 2.3, 2.6, 1)
        _Radius ("Distance (m)", Float) = 16
        _MoonDir ("Toward the moon (world)", Vector) = (0.4, 0.5, 0.75, 0)
        _Twinkle ("Twinkle: amount, speed", Vector) = (0.55, 2.2, 0, 0)
        _Fade ("Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Background+5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _MoonDir;
                float4 _Twinkle;
                float _Radius;
                float _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 star : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 light : TEXCOORD1;       // colour x brightness x twinkle x fades
                float glint : TEXCOORD2;        // how much of the cross of light shows
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 dir = normalize(input.positionOS.xyz);
                float3 centreWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0)) + dir * _Radius;
                float3 centreVS = TransformWorldToView(centreWS);
                float size = radians(input.star.x) * _Radius;
                centreVS.xy += input.uv * size;
                o.positionCS = TransformWViewToHClip(centreVS);
                o.uv = input.uv;

                float t = _Time.y;
                float phase = input.star.y * 6.2831853;
                float elevation = dir.y;
                // Near the horizon the air shimmers more: faster, deeper twinkle.
                float low = 1.0 - smoothstep(0.05, 0.4, elevation);
                float speed = _Twinkle.y * (0.6 + input.star.y * 0.8) * (1.0 + low);
                float twinkle = 1.0 - _Twinkle.x * (0.5 + 0.5 * sin(t * speed + phase)) * (0.5 + 0.5 * sin(t * speed * 0.37 + phase * 3.1));
                twinkle *= 1.0 + 1.2 * pow(saturate(sin(t * 0.31 + phase * 7.0)), 40.0);       // now and then a flash
                float horizon = smoothstep(0.0, 0.12, elevation);
                float moon = smoothstep(cos(radians(9.0)), cos(radians(16.0)), dot(dir, normalize(_MoonDir.xyz)));
                float3 warm = lerp(float3(0.8, 0.88, 1.15), float3(1.15, 1.0, 0.82), input.star.w);
                o.light = _Color.rgb * warm * input.star.z * twinkle * horizon * moon * _Fade;
                o.glint = saturate((input.star.z - 0.75) * 4.0);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 c = i.uv;
                float r2 = dot(c, c);
                float dot_ = exp(-r2 * 9.0) + exp(-r2 * 40.0) * 1.5;
                float arms = (exp(-abs(c.x) * 26.0) * exp(-c.y * c.y * 2.2) + exp(-abs(c.y) * 26.0) * exp(-c.x * c.x * 2.2)) * 0.6 * i.glint;
                float shape = (dot_ + arms) * (1.0 - smoothstep(0.8, 1.0, sqrt(r2)));
                return half4(i.light * shape, 1.0);
            }
            ENDHLSL
        }
    }
}
