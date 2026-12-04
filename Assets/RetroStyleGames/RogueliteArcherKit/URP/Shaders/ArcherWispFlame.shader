// Glossy magical flame body for the Wisp enemy (URP 17). UV0.y = 0 at the head front, 1 at the tail tip.
// Gradient body, wrap lighting, toon gloss, fresnel glow, flickering emissive tail, vertex flame motion,
// noise dissolve for the defeat. No textures.
Shader "RetroStyleGames/Archer/Wisp Flame"
{
    Properties
    {
        _HeadColor("Head Color", Color) = (0.36, 0.06, 0.66, 1)
        _TailColor("Tail Color", Color) = (0.62, 0.10, 0.80, 1)
        _ShadowColor("Shadow Color", Color) = (0.13, 0.02, 0.28, 1)
        _RimColor("Rim Glow", Color) = (0.85, 0.30, 1.0, 1)
        [HDR] _GlowColor("Inner Glow", Color) = (0.75, 0.15, 1.2, 1)
        _HighlightColor("Highlight Color", Color) = (1, 0.92, 1, 1)
        _Wrap("Diffuse Wrap", Range(0, 1)) = 0.45
        _Gloss("Gloss", Range(8, 512)) = 90
        _RimPower("Rim Power", Range(0.5, 8)) = 2.2
        _GlowStrength("Glow Strength", Range(0, 3)) = 0.55
        _FlickerSpeed("Flicker Speed", Range(0, 10)) = 3.5
        _FlameAmp("Tail Flame Amplitude", Range(0, 0.06)) = 0.022
        _HitFlash("Hit Flash", Range(0, 1)) = 0
        _Dissolve("Dissolve", Range(0, 1)) = 0
        [HDR] _DissolveEdge("Dissolve Edge", Color) = (1.6, 0.6, 2.2, 1)
        _Charge("Charge Glow", Range(0, 1)) = 0
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    CBUFFER_START(UnityPerMaterial)
        half4 _HeadColor, _TailColor, _ShadowColor, _RimColor, _GlowColor, _HighlightColor, _DissolveEdge;
        half _Wrap, _Gloss, _RimPower, _GlowStrength, _FlickerSpeed, _FlameAmp, _HitFlash, _Dissolve, _Charge;
    CBUFFER_END

    float Hash31(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
    float Noise3(float3 x)
    {
        float3 i = floor(x); float3 f = frac(x); f = f * f * (3 - 2 * f);
        return lerp(lerp(lerp(Hash31(i), Hash31(i + float3(1,0,0)), f.x), lerp(Hash31(i + float3(0,1,0)), Hash31(i + float3(1,1,0)), f.x), f.y),
                    lerp(lerp(Hash31(i + float3(0,0,1)), Hash31(i + float3(1,0,1)), f.x), lerp(Hash31(i + float3(0,1,1)), Hash31(i + float3(1,1,1)), f.x), f.y), f.z);
    }

    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float3 positionOS : TEXCOORD3; half fog : TEXCOORD4; UNITY_VERTEX_OUTPUT_STEREO };

    float3 Flame(float3 positionWS, float3 normalWS, float tail)
    {
        float t = _Time.y * _FlickerSpeed;
        float n = Noise3(positionWS * 9.0 + float3(0, -t * 1.3, t * 0.4)) - 0.5;
        float lateral = sin(t * 1.7 + tail * 6.0) * tail * tail;
        return positionWS + normalWS * n * _FlameAmp * smoothstep(0.2, 1.0, tail) * 2.0 + float3(lateral, 0, 0) * _FlameAmp * 0.8;
    }

    Varyings Vert(Attributes v)
    {
        Varyings o = (Varyings)0;
        UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
        float3 n = TransformObjectToWorldNormal(v.normalOS);
        float3 p = Flame(TransformObjectToWorld(v.positionOS.xyz), n, v.uv.y);
        o.positionWS = p; o.normalWS = n; o.uv = v.uv; o.positionOS = v.positionOS.xyz;
        o.positionCS = TransformWorldToHClip(p);
        o.fog = ComputeFogFactor(o.positionCS.z);
        return o;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "WispForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            half4 Frag(Varyings i) : SV_Target
            {
                float tail = i.uv.y;
                float t = _Time.y * _FlickerSpeed;
                float n = Noise3(i.positionOS * 7.0 + float3(0, -t, 0)) * 0.6 + Noise3(i.positionOS * 17.0 + float3(t * 0.5, -t * 1.6, 0)) * 0.4;
                float diss = n * 0.85 + (1 - tail) * 0.15;
                clip(diss - _Dissolve * 1.02);
                half edge = (1 - smoothstep(0.0, 0.08, diss - _Dissolve * 1.02)) * step(0.001, _Dissolve);

                float3 N = normalize(i.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half shadow = lerp(0.6, 1.0, l.shadowAttenuation);
                half NdotV = saturate(dot(N, V));
                half diff = saturate((dot(N, l.direction) + _Wrap) / (1 + _Wrap)) * shadow;
                half3 albedo = lerp(_HeadColor.rgb, _TailColor.rgb, smoothstep(0.1, 0.9, tail));
                half3 col = lerp(_ShadowColor.rgb, albedo, smoothstep(0.0, 0.85, diff)) * (l.color * 0.75 + SampleSH(N) * 0.55);

                half fres = pow(1 - NdotV, _RimPower);
                half flick = 0.75 + 0.5 * n;
                col += _RimColor.rgb * fres * 0.9;
                col += _GlowColor.rgb * _GlowStrength * (0.25 + 0.75 * smoothstep(0.3, 1.0, tail)) * flick * (0.4 + 0.6 * fres);

                float3 H = normalize(l.direction + V);
                half spec = smoothstep(0.35, 0.7, pow(saturate(dot(N, H)), _Gloss)) * shadow;
                float3 vsN = TransformWorldToViewNormal(N, true);
                half studio = smoothstep(0.93, 0.965, dot(vsN, normalize(float3(-0.45, 0.6, 0.66)))) * (1 - tail);
                col += _HighlightColor.rgb * saturate(spec + studio) * 0.9;

                col += _GlowColor.rgb * _Charge * (0.6 + 1.4 * fres) * flick;
                col = lerp(col, 1, _HitFlash * 0.8);
                col += _DissolveEdge.rgb * edge;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma vertex VertShadow
            #pragma fragment FragShadow
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct VS { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionOS : TEXCOORD1; };
            VS VertShadow(Attributes v)
            {
                VS o;
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float3 p = Flame(TransformObjectToWorld(v.positionOS.xyz), n, v.uv.y);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.uv = v.uv; o.positionOS = v.positionOS.xyz;
                return o;
            }
            half4 FragShadow(VS i) : SV_Target
            {
                float t = _Time.y * _FlickerSpeed;
                float n = Noise3(i.positionOS * 7.0 + float3(0, -t, 0)) * 0.6 + Noise3(i.positionOS * 17.0 + float3(t * 0.5, -t * 1.6, 0)) * 0.4;
                clip(n * 0.85 + (1 - i.uv.y) * 0.15 - _Dissolve * 1.02);
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDepth
            half FragDepth(Varyings i) : SV_Target
            {
                float t = _Time.y * _FlickerSpeed;
                float n = Noise3(i.positionOS * 7.0 + float3(0, -t, 0)) * 0.6 + Noise3(i.positionOS * 17.0 + float3(t * 0.5, -t * 1.6, 0)) * 0.4;
                clip(n * 0.85 + (1 - i.uv.y) * 0.15 - _Dissolve * 1.02);
                return i.positionCS.z;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
