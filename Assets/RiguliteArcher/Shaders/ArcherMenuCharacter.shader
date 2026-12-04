// The main menu: a 3D character by the campfire. The atlas, lit by the night around and by the fire - a soft
// two-step light from where the fire is (ArcherMenu sets _ArcherMenuFire and the flicker), plus a cold rim.
Shader "RiguliteArcher/Menu Character"
{
    Properties
    {
        _BaseMap ("Atlas", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        [HDR] _FireColor ("Firelight", Color) = (1.5, 0.78, 0.32, 1)
        _FireRange ("Firelight halves at (m)", Float) = 1.6
        _Night ("Night light", Color) = (0.16, 0.22, 0.34, 1)
        _RimColor ("Cold rim", Color) = (0.2, 0.34, 0.6, 1)
        _Wrap ("Light wraps around", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        float4 _ArcherMenuFire;
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _FireColor;
            half4 _Night;
            half4 _RimColor;
            float _FireRange;
            half _Wrap;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                float3 n = normalize(i.normalWS);
                float3 toFire = _ArcherMenuFire.xyz - i.positionWS;
                float dist = length(toFire);
                half ndl = saturate((dot(n, toFire / max(dist, 1e-3)) + _Wrap) / (1.0 + _Wrap));
                ndl = smoothstep(0.02, 0.5, ndl) * 0.75 + ndl * 0.25;
                float r = dist / max(_FireRange, 0.01);
                half atten = 1.0 / (1.0 + r * r);
                half3 light = _Night.rgb + _FireColor.rgb * (ndl * atten * _ArcherMenuFire.w);
                float3 v = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);
                half rim = pow(1.0 - saturate(dot(n, v)), 3.0) * saturate(n.y * 0.6 + 0.5);
                return half4(albedo * (light + _RimColor.rgb * rim), 1);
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
