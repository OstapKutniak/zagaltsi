// Soft stylized lit shader driven by FBX vertex colours (sRGB). Used for the hero dummy, enemy eyes and arrows.
// Hit flash, self-illumination for eyes, dithered fade for defeats. No textures.
Shader "RetroStyleGames/Archer/Character Toon"
{
    Properties
    {
        _Tint("Tint", Color) = (1, 1, 1, 1)
        _ShadowTint("Shadow Tint", Color) = (0.62, 0.62, 0.78, 1)
        _Wrap("Diffuse Wrap", Range(0, 1)) = 0.35
        _RimColor("Rim Color", Color) = (1, 1, 1, 1)
        _RimStrength("Rim Strength", Range(0, 1)) = 0.18
        _Gloss("Gloss", Range(8, 256)) = 48
        _Specular("Specular", Range(0, 1)) = 0.12
        _SelfIllum("Self Illumination", Range(0, 1)) = 0.0
        _HitFlash("Hit Flash", Range(0, 1)) = 0
        _Fade("Fade", Range(0, 1)) = 1
        _Charge("Charge Glow", Range(0, 1)) = 0
        [HDR] _ChargeColor("Charge Color", Color) = (1.6, 0.55, 2.0, 1)
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    CBUFFER_START(UnityPerMaterial)
        half4 _Tint, _ShadowTint, _RimColor, _ChargeColor;
        half _Wrap, _RimStrength, _Gloss, _Specular, _SelfIllum, _HitFlash, _Fade, _Charge;
    CBUFFER_END
    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : COLOR; half fog : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
    Varyings Vert(Attributes v)
    {
        Varyings o = (Varyings)0;
        UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.color = v.color;
        o.fog = ComputeFogFactor(o.positionCS.z);
        return o;
    }
    void DitherFade(float4 positionCS)
    {
        float2 p = floor(positionCS.xy);
        float d = frac(dot(p, float2(0.0671, 0.00584)) * 52.98);
        if (_Fade < 0.999) clip(_Fade - d - 0.001);
    }
    ENDHLSL
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            half4 Frag(Varyings i) : SV_Target
            {
                DitherFade(i.positionCS);
                half3 albedo = SRGBToLinear(i.color.rgb) * _Tint.rgb;
                float3 N = normalize(i.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half diff = saturate((dot(N, l.direction) + _Wrap) / (1 + _Wrap));
                diff = smoothstep(0.05, 0.75, diff) * lerp(0.35, 1.0, l.shadowAttenuation);
                half3 light = lerp(_ShadowTint.rgb * 0.5, l.color * 0.88, diff) + SampleSH(N) * 0.36;
                half3 col = albedo * light;
                half3 H = normalize(l.direction + V);
                col += pow(saturate(dot(N, H)), _Gloss) * _Specular * l.color * l.shadowAttenuation;
                col += _RimColor.rgb * pow(1 - saturate(dot(N, V)), 3) * _RimStrength;
                col = lerp(col, albedo, _SelfIllum);
                col += _ChargeColor.rgb * _Charge * albedo * 0.8;   // dark parts (pupil) stay dark
                col = lerp(col, 1, _HitFlash * 0.8);
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex VertShadow
            #pragma fragment FragShadow
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 VertShadow(Attributes v) : SV_POSITION
            {
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            half4 FragShadow(float4 positionCS : SV_POSITION) : SV_Target { DitherFade(positionCS); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDepth
            half FragDepth(Varyings i) : SV_Target { DitherFade(i.positionCS); return i.positionCS.z; }
            ENDHLSL
        }
    }
    FallBack Off
}
