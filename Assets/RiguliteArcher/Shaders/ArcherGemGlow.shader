// Emissive overlay for the bow's gem (L3): drawn on top of the normal atlas material as an extra material slot.
// Only the orange / gold pixels of the atlas light up (colour key), so the wooden plate around the gem stays as is.
Shader "RiguliteArcher/Gem Glow Overlay"
{
    Properties
    {
        _BaseMap ("Atlas", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission", Color) = (2.4, 1.3, 0.3, 1)
        _Pulse ("Pulse (set by script)", Range(0, 2)) = 1
        _KeyLow ("Key threshold", Range(0, 1)) = 0.28
        _KeyHigh ("Key full", Range(0, 1)) = 0.55
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
        ZWrite Off
        ZTest LEqual
        Offset -1, -1

        Pass
        {
            Name "ArcherGemGlow"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _EmissionColor;
                half _Pulse;
                half _KeyLow;
                half _KeyHigh;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 col = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                // warm & saturated (gem) vs brown wood / grey metal: red well above blue, and bright
                half warm = col.r - col.b;
                half key = smoothstep(_KeyLow, _KeyHigh, warm) * smoothstep(0.45, 0.75, col.r);
                return half4(col * _EmissionColor.rgb * key * _Pulse, 0);
            }
            ENDHLSL
        }
    }
}
