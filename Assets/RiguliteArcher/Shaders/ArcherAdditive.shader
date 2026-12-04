// Additive glow for the archer's rune VFX (particles, trails, billboards, the ground rune ring).
// Texture = white shapes with alpha; colour comes from _Color (HDR, so it can feed Bloom) x vertex colour.
Shader "RiguliteArcher/Additive Glow"
{
    Properties
    {
        _MainTex ("Texture (alpha = shape)", 2D) = "white" {}
        [HDR] _Color ("Color", Color) = (1, 0.62, 0.18, 1)
        _Intensity ("Intensity", Float) = 1
        _SoftFade ("Fade into geometry (m, 0 = off; needs Depth Texture on)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ArcherAdditive"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half _Intensity;
                float _SoftFade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; float4 screenPos : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a;
                half fade = 1;
                if (_SoftFade > 0)
                {
                    // soft edge where the quad meets the floor / walls (needs the camera depth texture; harmless without it)
                    float2 suv = i.screenPos.xy / max(i.screenPos.w, 1e-4);
                    float sceneZ = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                    float z = i.screenPos.w;
                    fade = saturate((sceneZ - z) / _SoftFade);
                }
                half3 c = _Color.rgb * i.color.rgb * (a * i.color.a * _Color.a * _Intensity * fade);
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
}
