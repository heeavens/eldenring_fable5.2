#ifndef ASHFALL_LIT_WIND_DATA
#define ASHFALL_LIT_WIND_DATA

// Wraps HDRP's Lit vertex hook: the stock function is renamed, then called before wind is applied.
#define ApplyVertexModification ApplyVertexModificationBase
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"
#undef ApplyVertexModification

float4 _AshfallWind;        // xy direction, z strength, w speed
float4 _AshfallInteractor;  // xyz world position, w radius
float _WindBase, _WindHeight, _WindAmount, _WindFlutter, _WindInteract;

float3 AshfallWindOffset(float3 positionOS, float3 absWS, float time)
{
    float h = saturate((positionOS.y - _WindBase) / max(_WindHeight, 0.001));
    float mask = h * h * _WindAmount;
    float2 dir = normalize(_AshfallWind.xy + float2(0.0001, 0.0));
    float strength = _AshfallWind.z;
    float t = time * _AshfallWind.w;
    float gust = sin(dot(absWS.xz, dir) * 0.12 - t * 1.3) * 0.5 + 0.5;
    float sway = sin(dot(absWS.xz, float2(0.31, 0.27)) + t * 2.1) * 0.6 + sin(absWS.x * 0.9 - t * 3.7 + absWS.z * 0.7) * 0.4;
    float2 bend = dir * (gust * 0.7 + 0.3 + sway * 0.35) * strength * mask;
    float3 flutter = float3(sin(absWS.z * 6.1 + t * 9.0), sin(absWS.x * 5.3 + t * 7.7), sin(absWS.x * 7.9 - t * 8.3)) * (_WindFlutter * h * strength);
    float3 offset = float3(bend.x, -dot(bend, bend) * 0.35, bend.y) + flutter;

    float3 toVertex = absWS - _AshfallInteractor.xyz;
    float dist = length(toVertex.xz);
    float push = saturate(1.0 - dist / max(_AshfallInteractor.w, 0.001)) * saturate(1.0 - abs(toVertex.y) * 0.5);
    push *= mask * _WindInteract;
    offset.xz += normalize(toVertex.xz + float2(0.0001, 0.0)) * push * 1.1;
    offset.y -= push * 0.45;
    return offset;
}

void ApplyVertexModification(AttributesMesh input, float3 normalWS, inout float3 positionRWS, float3 timeParameters)
{
    ApplyVertexModificationBase(input, normalWS, positionRWS, timeParameters);
    positionRWS += AshfallWindOffset(input.positionOS, GetAbsolutePositionWS(positionRWS), timeParameters.x);
}

#endif
