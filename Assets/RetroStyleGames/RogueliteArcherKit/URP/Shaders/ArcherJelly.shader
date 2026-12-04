// Stylized jelly for the Gel enemy (URP 17). Transparent body with fake thickness, light scatter,
// fresnel rim, soft toon highlight, parallax inner core and rising bubbles. No textures.
Shader "RetroStyleGames/Archer/Jelly"
{
    Properties
    {
        _BaseColor("Body Color", Color) = (0.06, 0.62, 1.0, 1)
        _DeepColor("Deep Color", Color) = (0.0, 0.22, 0.62, 1)
        _CoreColor("Inner Core Color", Color) = (0.0, 0.08, 0.42, 1)
        _RimColor("Rim Color", Color) = (0.55, 0.95, 1.0, 1)
        _ScatterColor("Light Scatter Color", Color) = (0.30, 0.95, 1.0, 1)
        _HighlightColor("Highlight Color", Color) = (1, 1, 1, 1)
        _Opacity("Center Opacity", Range(0, 1)) = 0.8
        _RimPower("Rim Power", Range(0.5, 8)) = 2.4
        _RimStrength("Rim Strength", Range(0, 3)) = 1.0
        _Wrap("Diffuse Wrap", Range(0, 1)) = 0.55
        _ScatterStrength("Scatter Strength", Range(0, 3)) = 0.8
        _BaseGlow("Base Glow", Range(0, 2)) = 0.55
        _Gloss("Gloss", Range(8, 512)) = 140
        _HighlightSize("Studio Highlight Size", Range(0, 1)) = 0.45
        _CoreHeight("Core Height (m)", Float) = 0.16
        _CoreRadius("Core Radius (m)", Float) = 0.15
        _CoreStrength("Core Strength", Range(0, 1)) = 0.5
        _BubbleStrength("Bubble Strength", Range(0, 1)) = 0.55
        _WobbleAmp("Wobble Amplitude", Range(0, 0.03)) = 0.005
        _WobbleSpeed("Wobble Speed", Range(0, 10)) = 3.2
        _HitFlash("Hit Flash", Range(0, 1)) = 0
        _Fade("Fade", Range(0, 1)) = 1
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

    CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor, _DeepColor, _CoreColor, _RimColor, _ScatterColor, _HighlightColor;
        half _Opacity, _RimPower, _RimStrength, _Wrap, _ScatterStrength, _BaseGlow, _Gloss, _HighlightSize;
        float _CoreHeight, _CoreRadius;
        half _CoreStrength, _BubbleStrength, _WobbleAmp, _WobbleSpeed, _HitFlash, _Fade;
    CBUFFER_END

    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; half fog : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };

    float3 PivotWS() { return float3(UNITY_MATRIX_M[0].w, UNITY_MATRIX_M[1].w, UNITY_MATRIX_M[2].w); }
    float ObjScale() { return length(float3(UNITY_MATRIX_M[0].y, UNITY_MATRIX_M[1].y, UNITY_MATRIX_M[2].y)); }

    float3 Wobble(float3 positionWS, float3 normalWS)
    {
        float h = saturate((positionWS.y - PivotWS().y) / (0.3 * max(ObjScale(), 1e-3)));
        float s = sin(_Time.y * _WobbleSpeed + positionWS.y * 14.0 + positionWS.x * 9.0) +
                  0.5 * sin(_Time.y * _WobbleSpeed * 1.7 + positionWS.z * 11.0);
        return positionWS + normalWS * s * _WobbleAmp * h;
    }

    Varyings Vert(Attributes v)
    {
        Varyings o = (Varyings)0;
        UNITY_SETUP_INSTANCE_ID(v);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
        float3 n = TransformObjectToWorldNormal(v.normalOS);
        float3 p = Wobble(TransformObjectToWorld(v.positionOS.xyz), n);
        o.positionWS = p; o.normalWS = n; o.uv = v.uv;
        o.positionCS = TransformWorldToHClip(p);
        o.fog = ComputeFogFactor(o.positionCS.z);
        return o;
    }

    // Distance from sphere centre c to the view ray entering at p (direction -V), 1 when the ray passes through it.
    half RaySphere(float3 p, float3 V, float3 c, float r)
    {
        float3 d = c - p;
        float along = dot(d, -V);
        float dist = length(cross(V, d));
        return step(0.0, along) * saturate(1.0 - dist / r);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        // Inner back faces: dark volume seen through the front surface.
        Pass
        {
            Name "JellyBack"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front ZWrite Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBack
            #pragma multi_compile_fog
            half4 FragBack(Varyings i) : SV_Target
            {
                float3 N = -normalize(i.normalWS);
                Light l = GetMainLight();
                half3 amb = SampleSH(N);
                half3 c = _DeepColor.rgb * (amb + l.color * 0.35) + _ScatterColor.rgb * _BaseGlow * 0.25 * (1 - saturate(i.uv.y * 3));
                c = lerp(c, 1, _HitFlash * 0.6);
                half a = _Opacity * 0.55 * _Fade;
                c = MixFog(c, i.fog);
                return half4(c * a, a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "JellyForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back ZWrite On
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // transparent: no screen-space shadow variant (that texture only holds opaque depth)
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            half4 Frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half shadow = lerp(0.55, 1.0, l.shadowAttenuation);
                half NdotV = saturate(dot(N, V));
                half NdotL = dot(N, l.direction);

                // body colour: thicker centre is deeper, light wraps around the soft volume
                half thick = pow(NdotV, 1.4);
                half3 albedo = lerp(_BaseColor.rgb, _DeepColor.rgb, thick * 0.55);
                half diff = saturate((NdotL + _Wrap) / (1 + _Wrap)) * shadow;
                half3 amb = SampleSH(N);
                half3 col = albedo * (l.color * diff * 0.85 + amb * 0.9);

                // inner depth: parallax core and slowly rising bubbles inside the body
                float s = max(ObjScale(), 1e-3);
                float3 pivot = PivotWS();
                half core = RaySphere(i.positionWS, V, pivot + float3(0, _CoreHeight * s, 0), _CoreRadius * s);
                col = lerp(col, _CoreColor.rgb * (amb + l.color * 0.4), smoothstep(0, 1, core) * _CoreStrength);
                half bub = 0;
                [unroll] for (int k = 0; k < 3; k++)
                {
                    float ph = frac(_Time.y * (0.10 + 0.03 * k) + k * 0.37);
                    float3 c = pivot + float3(sin(k * 2.1 + 0.6) * 0.09, 0.05 + ph * 0.24, cos(k * 1.7 + 0.3) * 0.07 - 0.03) * s;
                    half r = RaySphere(i.positionWS, V, c, (0.016 + 0.006 * k) * s);
                    bub += smoothstep(0.0, 0.6, r) * sin(ph * PI) * 0.8;
                }
                col += _RimColor.rgb * bub * _BubbleStrength;

                // light scatter: back light through the jelly and a luminous base
                half sss = pow(saturate(dot(V, -normalize(l.direction + N * 0.45))), 3) * _ScatterStrength * l.shadowAttenuation;
                half baseGlow = (1 - smoothstep(0.0, 0.38, i.uv.y)) * _BaseGlow;
                col += _ScatterColor.rgb * (sss * l.color + baseGlow * (0.4 + 0.6 * NdotV));

                // fresnel rim
                half fres = pow(1 - NdotV, _RimPower);
                col += _RimColor.rgb * fres * _RimStrength;

                // highlights: soft toon key highlight + fixed studio blob so the gloss reads from the top-down camera
                float3 H = normalize(l.direction + V);
                half spec = smoothstep(0.30, 0.65, pow(saturate(dot(N, H)), _Gloss)) * shadow;
                float3 vsN = TransformWorldToViewNormal(N, true);
                // elongated curved streak (upper left) + small secondary dot, distinct from the round eyes
                float2 hv = vsN.xy - float2(-0.40, 0.50);
                float2 hr = float2(dot(hv, float2(0.80, 0.60)), dot(hv, float2(-0.60, 0.80)));
                hr.y += hr.x * hr.x * 0.9;   // bend the streak along the dome
                half studio = (1 - smoothstep(0.65, 1.0, length(hr / (float2(0.36, 0.085) * (0.6 + _HighlightSize))))) * step(0.0, vsN.z);
                half studio2 = (1 - smoothstep(0.55, 1.0, length((vsN.xy - float2(0.02, 0.70)) / (0.035 * (0.6 + _HighlightSize))))) * 0.35;
                half hl = saturate(spec * 0.6 + studio + studio2);

                half a = lerp(_Opacity, 1, saturate(fres * 1.3));
                col = lerp(col, 1, _HitFlash * 0.75);
                a = saturate(a + _HitFlash * 0.3) * _Fade;
                half3 outc = col * a + _HighlightColor.rgb * hl * _Fade;
                a = saturate(a + hl * 0.5 * _Fade);
                outc = MixFog(outc, i.fog);
                return half4(outc, a);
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
            float4 VertShadow(Attributes v) : SV_POSITION
            {
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            half4 FragShadow() : SV_Target { clip(_Fade - 0.5); return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
