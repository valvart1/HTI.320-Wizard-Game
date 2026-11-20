// An outline of light around a mesh's silhouette, with no filled faces: the "inverted hull". The mesh is drawn
// a little larger and only its far side (Cull Front), so wherever the object itself (or Quest/GhostMask) has
// written depth the hull is hidden, and what stays visible is a thin ring all around the silhouette.
// QuestPlankAura.cs uses it for the rim of the levitated plank, QuestPlankMarker.cs for the plank-shaped
// outline in the bridge slot.
// The mesh is a "hull" made by QuestFxMeshes.Hull: its second uv set holds, per vertex, the direction to move
// in so that every face shifts outward by the same distance (a mitre; plain normals would open gaps at hard edges).
Shader "Quest/Ghost"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (0.6, 2.2, 4, 1)
        _Width ("Outline width (m)", Float) = 0.012
        _Pixels ("Least width on screen (pixels at 720p)", Float) = 2.5
        _Level ("Brightness", Float) = 1
        _Flow ("Light running along the outline (0 = even)", Range(0, 1)) = 0.35
        _FloorY ("World height the outline never goes below (the ground the object lies on)", Float) = -1000
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+2" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Assets/Arena/Shaders/ArenaCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Width;
                float _Pixels;
                float _Level;
                float _Flow;
                float _FloorY;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 mitre : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float along : TEXCOORD0;
                float fog : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 outward = TransformObjectToWorldDir(input.mitre, false);     // keeps the mitre's length
                // Never thinner than _Pixels on screen: one pixel covers this many metres at the vertex's depth.
                float eyeDepth = -TransformWorldToView(positionWS).z;
                float metresPerPixel = 2.0 * eyeDepth / (unity_CameraProjection._m11 * 720.0);
                positionWS += outward * max(_Width, _Pixels * metresPerPixel);
                // An object lying on the ground: its underside would grow into the ground and the outline would be
                // lost there. Kept just above the ground, the underside draws the outline on it instead.
                positionWS.y = max(positionWS.y, _FloorY);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.along = input.positionOS.z;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // A slow wave of light runs along the object's long axis (z).
                float wave = 0.5 + 0.5 * sin(i.along * 2.4 - _Time.y * 3.0);
                float amount = _Level * (1.0 - _Flow + _Flow * 2.0 * wave * wave);
                return half4(_Color.rgb * (amount * ArenaFogFade(i.fog)), 1.0);
            }
            ENDHLSL
        }
    }
}
