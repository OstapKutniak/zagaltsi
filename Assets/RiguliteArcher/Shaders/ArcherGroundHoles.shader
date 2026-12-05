// The kit's Soft Ground Grid (RetroStyleGames/Archer/Soft Ground Grid, unchanged otherwise) cut open under the pit
// traps: ArcherDungeon puts the pits' 1 x 1 m squares into the global _ArcherGroundHoles (xz min, xz max).
// The pit goes deeper than the ground lies under the rooms, so without the cut the ground covers its bottom.
Shader "RiguliteArcher/Ground With Holes" {
 Properties {
  _ColorA("Shadow green A",Color)=(0.10,0.19,0.15,1)
  _ColorB("Shadow green B",Color)=(0.13,0.23,0.18,1)
  _Bounds("World XZ min max",Vector)=(-4,-4,16,14)
  _CellSize("Cell size metres",Float)=1
 }
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10"}
  Pass {
   Name "ShadowedGround"
   Tags {"LightMode"="UniversalForward"}
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   Cull Back
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.0
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial)
   half4 _ColorA;half4 _ColorB;float4 _Bounds;float _CellSize;
   CBUFFER_END
   float4 _ArcherGroundHoles[16];float _ArcherGroundHoleCount;
   struct Attributes {float4 positionOS:POSITION;};
   struct Varyings {float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;};
   Varyings vert(Attributes i){Varyings o;o.positionWS=TransformObjectToWorld(i.positionOS.xyz);o.positionCS=TransformWorldToHClip(o.positionWS);return o;}
   float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float noise(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}
   half4 frag(Varyings i):SV_Target {
    for(int k=0;k<16;k++){if(k>=(int)_ArcherGroundHoleCount)break;float4 h=_ArcherGroundHoles[k];if(all(i.positionWS.xz>h.xy)&&all(i.positionWS.xz<h.zw))discard;}
    float2 p=i.positionWS.xz/max(_CellSize,.001);
    float2 warp=float2(noise(p*5.3),noise(p*4.7+19))-.5;
    float2 q=p+warp*.12;
    float soft=lerp(.09,.34,noise(p*.8+8));
    float checker=smoothstep(-soft,soft,sin(q.x*PI)*sin(q.y*PI));
    half3 color=lerp(_ColorA.rgb,_ColorB.rgb,checker);
    color*=lerp(.94,1.06,noise(p*.55));
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.positionWS));
    color*=lerp(.64,.90,sun.shadowAttenuation);
    float2 d=min(i.positionWS.xz-_Bounds.xy,_Bounds.zw-i.positionWS.xz);
    float edge=min(d.x,d.y)+(noise(p*2)-.5)*.5;
    float alpha=smoothstep(0,1.1,edge);
    return half4(color,alpha);
   }
   ENDHLSL
  }
 }
}
