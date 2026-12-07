// The Wisp as a piece of fire (ArcherWispFlame builds the mesh): matte, lit from inside, no gloss.
// Four flat tones - a pale heart, hot pink, the violet flame, a dark edge - picked by how hot the spot is (the body is hot, a tongue
// cools toward its tip), how much it faces the camera (the middle glows, the outline is dark) and a noise that
// crawls upward. The tongues wriggle in the vertex stage: a wave runs from the root to the tip, the tip stretches
// and shrinks, and the whole flame leans against the motion (_WispBend, set by the script).
// Mesh: uv0 = (along the tongue 0..1, phase, tongue length, 1 for a tongue / 0 for the body), uv1 = the tongue's
// root (w: an extra phase), uv2 = its direction. The flamelets are mesh particles drawn by the same shader:
// the particle system fills the same slots (ArcherWispFlame.Flamelets sets the vertex streams), so every
// small tongue wriggles as the big ones do, each in its own phase; their vertex alpha is the heat, so they
// cool as they fade. No keywords, no textures.
Shader "RiguliteArcher/Wisp Fire"
{
    Properties
    {
        _CoreColor ("Heart", Color) = (1.0, 0.80, 0.96, 1)
        _HotColor ("Hot", Color) = (0.90, 0.40, 1.0, 1)
        _MidColor ("Flame", Color) = (0.56, 0.17, 0.92, 1)
        _TipColor ("Flame at the tips", Color) = (0.36, 0.20, 0.95, 1)
        _OuterColor ("Edge", Color) = (0.20, 0.07, 0.50, 1)
        _MidAt ("Flame starts at", Range(0, 1)) = 0.40
        _HotAt ("Hot starts at", Range(0, 1.5)) = 0.86
        _CoreAt ("Heart starts at", Range(0, 1.5)) = 1.08
        _HeatAlong ("Cooling toward the tip", Range(0, 1)) = 1
        _Animate ("Wriggle (0 for particles)", Range(0, 1)) = 1
        _Wave ("Wave size", Range(0, 0.4)) = 0.16
        _WaveSpeed ("Wave speed", Range(0, 12)) = 4.6
        _Flicker ("Tip flicker", Range(0, 0.4)) = 0.11
        _Breathe ("Surface breathing", Range(0, 0.06)) = 0.028
        _Hide ("Hide (the pack's own body)", Range(0, 1)) = 0
        _HitFlash ("Hit Flash", Range(0, 1)) = 0
        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _Charge ("Charge", Range(0, 1)) = 0
        _WispBend ("Lean (world)", Vector) = (0, 0, 0, 0)
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    CBUFFER_START(UnityPerMaterial)
        half4 _CoreColor, _HotColor, _MidColor, _TipColor, _OuterColor;
        float4 _WispBend;
        half _MidAt, _HotAt, _CoreAt, _HeatAlong, _Animate, _Wave, _WaveSpeed, _Flicker, _Breathe, _Hide, _HitFlash, _Dissolve, _Charge;
    CBUFFER_END

    float Hash31(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
    float Noise3(float3 x)
    {
        float3 i = floor(x); float3 f = frac(x); f = f * f * (3 - 2 * f);
        return lerp(lerp(lerp(Hash31(i), Hash31(i + float3(1,0,0)), f.x), lerp(Hash31(i + float3(0,1,0)), Hash31(i + float3(1,1,0)), f.x), f.y),
                    lerp(lerp(Hash31(i + float3(0,0,1)), Hash31(i + float3(1,0,1)), f.x), lerp(Hash31(i + float3(0,1,1)), Hash31(i + float3(1,1,1)), f.x), f.y), f.z);
    }

    struct Attributes
    {
        float4 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 uv : TEXCOORD0;
        float4 root : TEXCOORD1;
        float3 axis : TEXCOORD2;
        half4 color : COLOR;
    };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float3 rel : TEXCOORD2;      // the place on the flame, for the noise (moves with the Wisp)
        half2 heat : TEXCOORD3;      // x: heat 0..1, y: vertex alpha
    };

    Varyings Vert(Attributes v)
    {
        Varyings o = (Varyings)0;
        float s = v.uv.x, phase = v.uv.y + v.root.w, len = v.uv.z;
        float tongue = v.uv.w * _Animate;
        float3 pos = v.positionOS.xyz;
        // going out: the tongues draw back into the body, then the body shrinks away
        float gone = saturate(_Dissolve * 1.7) * tongue;
        pos = lerp(pos, v.root.xyz, gone * gone);
        pos *= lerp(1.0, 1.0 - smoothstep(0.45, 1.0, _Dissolve), _Animate);
        float3 p = TransformObjectToWorld(pos);
        float3 n = TransformObjectToWorldNormal(v.normalOS);
        float3 axis = TransformObjectToWorldDir(v.axis);
        float t = _Time.y * _WaveSpeed * (1.0 + _Charge * 1.6);
        float k = pow(max(s, 0.0), 1.35) * len * tongue * (1.0 - gone);
        // a wave from the root to the tip, in two directions so the tongue snakes and does not just swing
        float a = t - s * 5.2 + phase * 6.2832;
        float b = t * 1.37 - s * 7.9 + phase * 11.0;
        float3 wave = float3(sin(a) + 0.45 * sin(b * 1.9), 0.25 * sin(b), cos(a * 0.83 + 1.3) + 0.45 * cos(b * 1.6));
        p += wave * (_Wave * (1.0 + _Charge * 0.6)) * k;
        // the tip stretches and shrinks; a charged shot draws the flame up
        float flick = sin(t * 2.1 + phase * 17.0) * 0.6 + sin(t * 3.3 + phase * 5.0) * 0.4;
        p += axis * (flick * _Flicker + _Charge * 0.28) * s * len * tongue * (1.0 - gone);
        // leaning against the motion: the further along the tongue, the more it trails
        p += _WispBend.xyz * (s * s * tongue * (0.55 + len));
        // the surface itself breathes a little
        float3 rel = p - TransformObjectToWorld(float3(0, 0, 0));
        float breathe = Noise3(rel * 7.0 + float3(0, -t * 0.55, t * 0.2)) - 0.5;
        p += n * breathe * _Breathe * _Animate * (0.35 + s);
        o.positionWS = p;
        o.normalWS = n;
        o.rel = rel;
        // a short lick stays hot to its tip, the long tail cools all the way
        o.heat = half2(1.0 - s * _HeatAlong * lerp(1.0, saturate(0.3 + len * 0.8), v.uv.w), v.color.a);
        o.positionCS = lerp(TransformWorldToHClip(p), float4(2, 2, 2, 1), step(0.5, _Hide));
        return o;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "WispFire"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half facing = saturate(dot(N, V));
                float t = _Time.y;
                // flame licks crawling upward
                float n = Noise3(i.rel * float3(6.5, 4.2, 6.5) + float3(0, -t * 1.9, 0)) * 0.65
                        + Noise3(i.rel * float3(13.0, 9.0, 13.0) + float3(t * 0.4, -t * 3.1, 0)) * 0.35;
                half heat = i.heat.x * i.heat.y;
                half rim = 1.0 - facing;
                half v = heat * 0.5 + facing * 0.62 - rim * rim * rim * 0.34 + (n - 0.5) * 0.5 + _Charge * 0.12;
                half3 col = _OuterColor.rgb;
                col = lerp(col, lerp(_TipColor.rgb, _MidColor.rgb, saturate(heat * 1.5)), smoothstep(_MidAt - 0.025, _MidAt + 0.025, v));
                col = lerp(col, _HotColor.rgb, smoothstep(_HotAt - 0.03, _HotAt + 0.03, v));
                col = lerp(col, _CoreColor.rgb, smoothstep(_CoreAt - 0.035, _CoreAt + 0.035, v));
                // a little depth inside each tone, so the flat tones do not read as paper
                col *= 0.92 + 0.14 * facing;
                col += _HotColor.rgb * _Charge * 0.16;
                col = lerp(col, half3(1, 1, 1), _HitFlash * 0.85);
                return half4(col, 1);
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
            half FragDepth(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
    FallBack Off
}
