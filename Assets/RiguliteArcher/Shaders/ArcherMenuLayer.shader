// The main menu: every flat picture - the forest layers and the fog between them, shadows on the grass, the logo,
// the buttons. Texture x tint, optionally sunk into a fog colour, scrolled, and faded out toward its bottom / top.
// Draw order comes from the render queue of the material (ArcherMenu sets it).
Shader "RiguliteArcher/Menu Layer"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (1, 1, 1, 1)
        _FogColor ("Fog colour (alpha = how deep in the fog)", Color) = (0, 0, 0, 0)
        _Scroll ("Scroll (uv per second)", Vector) = (0, 0, 0, 0)
        _Fade ("Fade: bottom from-to, top from-to (v)", Vector) = (0, 0, 1, 1)
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test", Float) = 8
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Blend (10 normal, 1 additive)", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha [_DstBlend]
        ZWrite Off
        ZTest [_ZTest]
        Cull Off

        Pass
        {
            Name "ArcherMenuLayer"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _FogColor;
                float4 _Scroll;
                float4 _Fade;
                float _ZTest;
                float _DstBlend;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 uv0 : TEXCOORD1; half4 color : COLOR; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex) + _Scroll.xy * _Time.y;
                o.uv0 = v.uv;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half3 c = lerp(t.rgb * _Color.rgb * i.color.rgb, _FogColor.rgb, _FogColor.a);
                half a = t.a * _Color.a * i.color.a;
                if (_Fade.y > _Fade.x) a *= smoothstep(_Fade.x, _Fade.y, i.uv0.y);
                if (_Fade.w > _Fade.z) a *= 1.0 - smoothstep(_Fade.z, _Fade.w, i.uv0.y);
                return half4(c, a);
            }
            ENDHLSL
        }
    }
}
