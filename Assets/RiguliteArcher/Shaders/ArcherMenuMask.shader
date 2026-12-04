// The main menu: an invisible shape standing where something is painted on the flat picture (the log, the stump).
// It draws nothing - it only writes depth, so whatever part of a 3D character is behind it stays hidden and the
// painting shows there instead. Drawn after the painting and before the characters (ArcherMenu sets the queue).
Shader "RiguliteArcher/Menu Mask"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry-60" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Mask"
            Tags { "LightMode" = "UniversalForward" }
            ColorMask 0
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
