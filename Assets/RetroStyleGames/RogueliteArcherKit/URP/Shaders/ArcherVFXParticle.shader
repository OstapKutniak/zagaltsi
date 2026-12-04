// Procedural particle shapes for the character VFX (URP 17): soft orb, flame tongue, ring and droplet.
// Colour = particle vertex colour x tint x intensity. Additive or alpha blending via _SrcBlend/_DstBlend. No textures.
Shader "RetroStyleGames/Archer/VFX Particle"
{
    Properties
    {
        [HDR] _TintColor("Tint", Color) = (1, 1, 1, 1)
        _Intensity("Intensity", Range(0, 8)) = 1.5
        [Enum(Orb,0,Flame,1,Ring,2,Droplet,3)] _Shape("Shape", Float) = 0
        _Softness("Softness", Range(0.05, 1)) = 0.5
        _CoreWhite("White Core", Range(0, 1)) = 0.35
        _FlickerSpeed("Flicker Speed", Range(0, 20)) = 8
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Dst Blend", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Name "VFXForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _TintColor; half _Intensity, _Shape, _Softness, _CoreWhite, _FlickerSpeed, _SrcBlend, _DstBlend;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; half fog : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p);
                o.color = v.color; o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv.xy - 0.5;
                float seed = i.uv.z;
                half a, core;
                if (_Shape < 0.5)       // soft orb
                {
                    float r = length(uv) * 2;
                    a = pow(saturate(1 - r), 1 + _Softness * 2);
                    core = pow(saturate(1 - r * 1.8), 2);
                }
                else if (_Shape < 1.5)  // flame tongue, tip toward +V (stretched billboards point it along motion)
                {
                    float y = uv.y + 0.5;
                    float wob = sin(y * 7 + _Time.y * _FlickerSpeed + seed * 40) * 0.07 * y;
                    float w = lerp(0.42, 0.0, pow(y, 0.8)) * (1 - pow(saturate(0.25 - y) * 4, 2));
                    float d = abs(uv.x - wob) / max(w, 1e-3);
                    a = saturate(1 - d) * saturate(y * 6) * saturate((1 - y) * 3);
                    a = pow(a, 0.6 + _Softness);
                    core = saturate(1 - d * 1.8) * saturate(1 - y * 1.6);
                }
                else if (_Shape < 2.5)  // ring / shock wave
                {
                    float r = length(uv) * 2;
                    a = saturate(1 - abs(r - 0.78) / (0.08 + _Softness * 0.2)) * step(r, 1);
                    core = a * a;
                }
                else                    // droplet / blob with a tiny highlight
                {
                    float r = length(uv * float2(1, 0.9)) * 2;
                    a = smoothstep(1.0, 1.0 - _Softness * 0.5, r);
                    core = smoothstep(0.32, 0.12, length(uv - float2(-0.13, 0.15)) * 2);
                }
                half3 col = i.color.rgb * _TintColor.rgb * _Intensity;
                col = lerp(col, _Intensity * half3(1, 1, 1), core * _CoreWhite);
                half alpha = saturate(a * i.color.a * _TintColor.a);
                col = MixFogColor(col, half3(0, 0, 0), i.fog);
                return half4(col * alpha, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
