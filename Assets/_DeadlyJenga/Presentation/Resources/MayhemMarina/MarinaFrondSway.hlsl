#ifndef MARINA_FROND_SWAY_INCLUDED
#define MARINA_FROND_SWAY_INCLUDED

// One shared breeze for every palm frond in the lobby, set once by MayhemMarina:
// x = how far a frond tip moves (m), y = speed, zw = wind direction across the ground.
// While it is zero (never set), nothing moves.
float4 _MarinaBreeze;

// sway.x: 0 at the crown, 1 at the frond tip. sway.y: each palm's own phase.
float3 MarinaFrondSway(float3 positionOS, float2 sway)
{
    float3 world = TransformObjectToWorld(positionOS);
    float t = _TimeParameters.x * _MarinaBreeze.y + sway.y;
    // A slow lean that comes and goes, plus a small quicker flutter along the leaflets.
    float gust = 0.7 + 0.3 * sin(t * 0.31);
    float bend = sin(t) * gust + 0.3 * sin(t * 2.7 + world.x * 0.9 + world.z * 0.7);
    float reach = _MarinaBreeze.x * sway.x;
    float3 offsetWS = float3(_MarinaBreeze.z, 0, _MarinaBreeze.w) * (bend * reach);
    offsetWS.y = -abs(bend) * 0.35 * reach;
    return positionOS + mul((float3x3)GetWorldToObjectMatrix(), offsetWS);
}

#endif
