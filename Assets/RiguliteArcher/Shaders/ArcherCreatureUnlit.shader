// A creature whose light is painted into its texture (the bat): the texture as it is, plus what the kit's
// ArcherCharacterVisual drives on every enemy - a white flash when hit and a glow while an attack is charged.
Shader "RiguliteArcher/Creature Unlit"
{
    Properties
    {
        _BaseMap ("Texture (light painted in)", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _HitFlash ("Hit Flash", Range(0, 1)) = 0
        _Fade ("Fade (not used)", Range(0, 1)) = 1
        _Dissolve ("Dissolve (not used)", Range(0, 1)) = 0
        _Charge ("Charge Glow", Range(0, 1)) = 0
        [HDR] _ChargeColor ("Charge Color", Color) = (1.5, 0.5, 2.2, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ChargeColor;
            half _HitFlash;
            half _Fade;
            half _Dissolve;
            half _Charge;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 viewWS : TEXCOORD2; half fog : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = _WorldSpaceCameraPos.xyz - positionWS;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                // the charge shows on the outline first, then fills in
                half rim = 1.0 - saturate(dot(normalize(i.normalWS), normalize(i.viewWS)));
                c += _ChargeColor.rgb * (_Charge * (0.2 + 0.8 * rim * rim));
                c = lerp(c, half3(1, 1, 1), _HitFlash * 0.85);
                c = MixFog(c, i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
