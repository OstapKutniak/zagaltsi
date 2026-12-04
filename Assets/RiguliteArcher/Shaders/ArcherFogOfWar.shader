// Fog of war over a room that is not open yet (ArcherDungeon): a stack of flat layers, drifting noise in world space,
// soft ragged edges at the rectangle it covers. It is cleared by a circle that grows from a point (the gate):
// inside the circle nothing is drawn, the front itself glows.
Shader "RiguliteArcher/Fog Of War"
{
    Properties
    {
        _ColorA ("Dark", Color) = (0.05, 0.22, 0.12, 1)
        _ColorB ("Light", Color) = (0.30, 0.75, 0.38, 1)
        [HDR] _RimColor ("Front of the clearing", Color) = (0.6, 2.2, 0.8, 1)
        _Alpha ("Alpha of one layer", Range(0, 1)) = 0.28
        _Bounds ("World XZ min max", Vector) = (0, 0, 10, 10)
        _EdgeSoft ("Edge softness, m", Float) = 1.6
        _Origin ("Clearing starts at (world XZ)", Vector) = (0, 0, 0, 0)
        _Radius ("Cleared radius, m (negative = none)", Float) = -100
        _RimWidth ("Front width, m", Float) = 0.9
        _NoiseScale ("Noise scale", Float) = 0.45
        _Flow ("Drift speed", Float) = 0.12
        _HeightRange ("Layers from / to (world Y)", Vector) = (0, 2.7, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+30" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ArcherFogOfWar"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ColorA;
                half4 _ColorB;
                half4 _RimColor;
                float4 _Bounds;
                float4 _Origin;
                float4 _HeightRange;
                half _Alpha;
                float _EdgeSoft;
                float _Radius;
                float _RimWidth;
                float _NoiseScale;
                float _Flow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash(i), hash(i + float2(1.0, 0.0)), f.x), lerp(hash(i + float2(0.0, 1.0)), hash(i + float2(1.0, 1.0)), f.x), f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 ws = i.positionWS;
                float h = saturate((ws.y - _HeightRange.x) / max(_HeightRange.y - _HeightRange.x, 0.01));
                float t = _Time.y * _Flow;
                // every layer reads the noise a little aside of the one below: the stack looks like a volume
                float2 p = ws.xz * _NoiseScale + ws.y * float2(0.37, -0.21);
                float n1 = noise(p + float2(t, t * 0.6));
                float n2 = noise(p * 2.3 + float2(-t * 1.4, t * 0.9) + 17.0);
                float n = n1 * 0.62 + n2 * 0.38;

                float2 d = min(ws.xz - _Bounds.xy, _Bounds.zw - ws.xz);
                float edge = smoothstep(0.0, _EdgeSoft, min(d.x, d.y) + (n - 0.5) * _EdgeSoft * 0.9);

                float dist = distance(ws.xz, _Origin.xy) + (n - 0.5) * 2.2;
                float cut = smoothstep(_Radius, _Radius + _RimWidth * 0.35, dist);
                float rim = cut * (1.0 - smoothstep(_Radius + _RimWidth * 0.3, _Radius + _RimWidth, dist)) * step(0.001, _Radius);

                half3 col = lerp(_ColorA.rgb, _ColorB.rgb, smoothstep(0.25, 0.8, n) * (0.55 + 0.45 * h));
                col += _RimColor.rgb * rim;
                float a = saturate(_Alpha * (0.6 + 0.8 * n) * edge * cut + rim * 0.5 * edge);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
