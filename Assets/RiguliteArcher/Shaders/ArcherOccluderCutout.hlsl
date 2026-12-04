#ifndef ARCHER_OCCLUDER_CUTOUT_INCLUDED
#define ARCHER_OCCLUDER_CUTOUT_INCLUDED

// Dithered see-through for objects between the camera and the Rigulite Archer.
//   _OccluderFade : 0..1, cuts a soft circle around the character on screen (the rest of the object stays solid)
//   _OccluderFull : 0..1, enables the near-camera dissolve (parts of the object close to the lens fade by distance)
// Globals set by ArcherOccluderFader:
//   _ArcherCutoutWS     xyz = character focus point (world), w = circle radius as a fraction of screen height
//   _ArcherCutoutParams x = soft edge (fraction of the radius), y = how much of the object stays inside the circle,
//                       z = distance from the camera where the near fade starts (fully gone closer), w = fade length

half _OccluderFade;
half _OccluderFull;
float4 _ArcherCutoutWS;
float4 _ArcherCutoutParams;

float ArcherBayer4(float2 pixel)
{
    uint2 q = (uint2)pixel & 3;
    const float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    return (m[q.y * 4 + q.x] + 0.5) / 16.0;
}

void ArcherOccluderClip(float4 positionCS)
{
    if (_OccluderFade <= 0.001 && _OccluderFull <= 0.001)
        return;

    // fragment and character both in raw pixel-uv space (same convention as SV_Position), so flips cancel out
    float2 pixelUV = positionCS.xy / _ScaledScreenParams.xy;
    float4 hcs = TransformWorldToHClip(_ArcherCutoutWS.xyz);
    float2 ndc = hcs.xy / max(hcs.w, 1e-4);
    #if UNITY_UV_STARTS_AT_TOP
    float2 heroUV = float2(ndc.x * 0.5 + 0.5, 0.5 - ndc.y * 0.5);
    #else
    float2 heroUV = ndc * 0.5 + 0.5;
    #endif

    float2 d = pixelUV - heroUV;
    d.x *= _ScaledScreenParams.x / _ScaledScreenParams.y;
    float r = length(d);
    float radius = max(_ArcherCutoutWS.w, 1e-3);
    float inside = 1.0 - smoothstep(radius * (1.0 - _ArcherCutoutParams.x), radius, r);

    // only cut what is in front of the character (a wall behind him, or the floor, stays whole)
    float eyeDepth = LinearEyeDepth(positionCS.z, _ZBufferParams);
    inside *= saturate((hcs.w - 0.15 - eyeDepth) / 0.2);

    float keep = saturate(_ArcherCutoutParams.y);
    float visible = 1.0 - inside * _OccluderFade * (1.0 - keep);

    // near the camera: dissolve by per-pixel distance, so a column the camera brushes thins out gradually
    // (the part right at the lens is gone, the part a metre away is solid) instead of vanishing as a whole
    float nearVisible = smoothstep(_ArcherCutoutParams.z, _ArcherCutoutParams.z + max(_ArcherCutoutParams.w, 1e-3), eyeDepth);
    visible *= lerp(1.0, nearVisible, _OccluderFull);
    clip(visible - ArcherBayer4(positionCS.xy));
}

#endif
