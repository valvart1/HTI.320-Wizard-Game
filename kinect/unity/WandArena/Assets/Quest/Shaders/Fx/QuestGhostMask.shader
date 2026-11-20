// Draws nothing, only depth: the invisible body that a Quest/Ghost outline needs behind it when the object
// itself is not there. QuestPlankMarker.cs puts it in the bridge slot, so the outline there is a ring around
// the plank's silhouette and not a filled shape. It is drawn after the opaque scene and the ordinary effects
// (queue Transparent+1), just before the outline (Transparent+2).
Shader "Quest/GhostMask"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+1" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
