// The main menu: the painted clearing (ground, log, stump, fire pit). One painting, made for exactly the menu
// camera, is laid over the real geometry by screen position - so the picture stays a flat 2D painting, while the
// log and the stump keep true depth and hide whatever part of a 3D character is behind them.
// Away from the fire the picture sinks into the dark and then lets the forest behind show through.
Shader "RiguliteArcher/Menu Plate"
{
    Properties
    {
        _Plate ("Painting (as the menu camera sees it)", 2D) = "black" {}
        _PlateAspect ("Aspect of the painting (width / height)", Float) = 1.7778
        _Dark ("Darkness around the clearing", Color) = (0.012, 0.022, 0.035, 1)
        _FadeStart ("Light fades from (m from the fire)", Float) = 2.6
        _FadeEnd ("... to dark at (m)", Float) = 4.8
        _AlphaStart ("Ground dissolves from (m)", Float) = 3.8
        _AlphaEnd ("... to nothing at (m)", Float) = 6.0
        [HDR] _Warm ("Firelight added near the fire", Color) = (0.9, 0.36, 0.08, 1)
        _WarmRadius ("... within (m)", Float) = 2.4
        _Night ("Grass out of the firelight (tint)", Color) = (0.15, 0.24, 0.38, 1)
        _LightStart ("Firelight weakens from (m)", Float) = 0.7
        _LightEnd ("... to night at (m)", Float) = 2.8
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry-60" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_Plate);
        SAMPLER(sampler_Plate);
        float4 _ArcherMenuFire;         // xyz: where the fire is, w: its flicker (about 1)
        CBUFFER_START(UnityPerMaterial)
            float4 _Plate_ST;
            half4 _Dark;
            half4 _Warm;
            float _PlateAspect;
            float _FadeStart;
            float _FadeEnd;
            float _AlphaStart;
            float _AlphaEnd;
            float _WarmRadius;
            half4 _Night;
            float _LightStart;
            float _LightEnd;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 screenPos : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.screenPos.xy / max(i.screenPos.w, 1e-4);
                // the painting is 16:9 with the vertical field of view of the camera: on another screen shape it
                // keeps its height and is cropped or runs out at the sides (where the clearing is dark anyway)
                uv.x = (uv.x - 0.5) * ((_ScreenParams.x / _ScreenParams.y) / _PlateAspect) + 0.5;
                half3 c = SAMPLE_TEXTURE2D(_Plate, sampler_Plate, saturate(uv)).rgb;
                // a screen wider than the painting: no smeared edge, the clearing just ends in the dark
                half inside = smoothstep(0.0, 0.07, uv.x) * smoothstep(0.0, 0.07, 1.0 - uv.x);
                float d = distance(i.positionWS.xz, _ArcherMenuFire.xz);
                half near = saturate(1.0 - d / max(_WarmRadius, 0.01));
                half flick = lerp(1.0, _ArcherMenuFire.w, near);
                c *= flick * (1.0 + _Warm.rgb * (near * near));
                c *= lerp(_Night.rgb, half3(1, 1, 1), 1.0 - smoothstep(_LightStart, _LightEnd, d));
                c = lerp(_Dark.rgb, c, inside * (1.0 - smoothstep(_FadeStart, _FadeEnd, d)));
                return half4(c, 1.0 - smoothstep(_AlphaStart, _AlphaEnd, d));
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
