#ifndef CANDY_HOME_BACKDROP_LOOK_INCLUDED
#define CANDY_HOME_BACKDROP_LOOK_INCLUDED

float2 CandyHomeBackdropUv(float3 direction, float3 facing, float3 right)
{
    float forward = dot(direction, facing);
    float depth = sqrt(forward * forward + .1225);
    float2 uv = .5 + float2(dot(direction, right) / 1.28, direction.y / .72) / (2 * depth);
    return 1 - abs(frac(uv * .5) * 2 - 1);
}

half3 CandyHomeBackdropTint(half3 color, float3 direction)
{
    float3 hash = frac(floor(direction * 2048) * .1031);
    hash += dot(hash, hash.yzx + 33.33);
    float noise = frac((hash.x + hash.y) * hash.z) - .5;
    return lerp(color, half3(.12, .08, .18), .22) + noise / 255.0;
}

#endif
