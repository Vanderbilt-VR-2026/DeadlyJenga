#ifndef JUNCTION_LOOK_INCLUDED
#define JUNCTION_LOOK_INCLUDED
// Shared by the Sphinx Junction shaders so the map looks like the Blender Paintover Match render:
// the same sky light, sun, fill and ground bounce, and the same view transform (AgX, Medium High
// Contrast look, exposure +0.33). The numbers come from that Blender scene (see VISUAL-MATCH.md).

float4x4 _JunctionWorldToMap;   // world to map space, set every frame by JunctionDusk

// Map space (Unity metres) to the Blender frame the art was made in (x and height are larger there).
float3 JunctionToBlender(float3 m) { return float3(m.x * 1.103, m.z, m.y * 1.142 - .16); }

float3 JunctionSkyRay(float3 originWS, float3 directionWS)
{
    float3 direction=normalize(mul((float3x3)_JunctionWorldToMap,directionWS));
    float3 eye=mul(_JunctionWorldToMap,float4(originWS,1)).xyz;
    // The far desert lies beyond the freestanding ridges. The higher clouds
    // keep their direction as the player crosses the island.
    float along=dot(eye,direction);
    float travel=-along+sqrt(max(1,along*along+290.0*290.0-dot(eye,eye)));
    float3 horizon=normalize(eye+direction*travel);
    return normalize(lerp(horizon,direction,smoothstep(.12,.58,direction.y)));
}

// Map-space view direction for the skybox. The painting lies at infinity, so it does not move with the player.
float3 JunctionSkyDirection(float3 directionWS)
{
    return normalize(mul((float3x3)_JunctionWorldToMap, directionWS));
}

// The 4096 x 2048 painting is an equirectangular panorama: 360 degrees across and 180 degrees up.
// Its far horizon sits at 44.6% of the height. The left and right edges are blended to meet.
// The low painted sun stays in the southwest, aligned with the map lighting.
float2 JunctionPanoramaUV(float3 direction)
{
    float latitude = asin(clamp(direction.y, -.99999, .99999));
    float u = frac(.6325 + atan2(direction.x, direction.z) * .15915494);
    return float2(u, saturate(.446 + latitude * .31830989));
}

float3 JunctionZenith(float3 sky, float3 direction)
{
    return lerp(sky, float3(.048,.058,.165), smoothstep(.93,1.0,direction.y) * .35);
}

float3 JunctionPanorama(TEXTURE2D_PARAM(painting, paintingSampler), float3 direction, float mip)
{
    float3 sky = SAMPLE_TEXTURE2D_LOD(painting, paintingSampler, JunctionPanoramaUV(direction), mip).rgb;
    return JunctionZenith(sky, direction);
}

// Full-resolution skybox sample with proper mip selection. The u derivative is unwrapped
// so the seam at u = 0/1 does not drop to the smallest mip (a visible line).
float3 JunctionPanoramaFiltered(TEXTURE2D_PARAM(painting, paintingSampler), float3 direction)
{
    float2 uv = JunctionPanoramaUV(direction);
    float2 dx = ddx(uv), dy = ddy(uv);
    dx.x -= round(dx.x); dy.x -= round(dy.x);
    float3 sky = SAMPLE_TEXTURE2D_GRAD(painting, paintingSampler, uv, dx, dy).rgb;
    return JunctionZenith(sky, direction);
}

// Scene light (linear) to display colour (linear, ready for the sRGB target). The game runs without
// post-process tonemapping, so this is the only tone curve these surfaces get.
float3 JunctionAgx(float3 c)
{
    c = max(c * 1.2570, 1e-10);   // exposure 2^0.33
    float3 v = c.r * float3(.842479, .0423282, .0423757)
             + c.g * float3(.0784336, .878469, .0784336)
             + c.b * float3(.0792237, .0791661, .879143);
    v = saturate((log2(v) + 12.47393) / 16.5);
    v = saturate((v - .606) * 1.2 + .606);   // Medium High Contrast look
    float3 v2 = v * v, v4 = v2 * v2;
    v = 15.5 * v4 * v2 - 40.14 * v4 * v + 31.96 * v4 - 6.868 * v2 * v + .4298 * v2 + .1191 * v - .00232;
    v = v.r * float3(1.19688, -.0528969, -.0529716)
      + v.g * float3(-.0980209, 1.1519, -.0980435)
      + v.b * float3(-.0990297, -.0989612, 1.15107);
    return pow(saturate(v), 2.2);
}

#if defined(UNIVERSAL_LIGHTING_INCLUDED)
float _JunctionPyramidShadow;

float JunctionPyramidShade(float3 blenderPosition)
{
    // Project the 36 m base and capstone along the authored sunset direction.
    // The five inward edges describe that footprint at the 2.7 m plaza level.
    float2 p = blenderPosition.xy - float2(36.0, 16.5)
             + (blenderPosition.z - 2.7) * float2(1.3609, 1.2804);
    if (_JunctionPyramidShadow <= 0.0 || blenderPosition.z >= 5.5 ||
        any(p < float2(-29.0, -29.0)) || any(p > float2(60.0, 57.0))) return 0.0;

    float edge = min(dot(p, float2(.6428, .7660)) + 18.0,
                     dot(p, float2(-.7660, .6428)) + 18.0);
    edge = min(edge, dot(p, float2(.7660, -.6428)) + 18.0);
    edge = min(edge, dot(p, float2(-.8559, .5172)) + 20.56);
    edge = min(edge, dot(p, float2(.4229, -.9062)) + 23.92);
    float penumbra = .75 + .014 * max(0.0, p.x + p.y);
    return _JunctionPyramidShadow * smoothstep(-penumbra, penumbra, edge)
           * (1.0 - smoothstep(3.4, 5.5, blenderPosition.z));
}

// Diffuse light on a matte surface, as Cycles lit the Blender scene:
// low amber sun (strength 3.65), the sunset panorama all around (emission 1.18), the lavender
// fill from above, and copper light bounced up from the sand.
void JunctionLightTerms(float3 normalWS, float3 positionWS, out float3 direct, out float3 ambient)
{
    float up = normalize(mul((float3x3)_JunctionWorldToMap, normalWS)).y;
    Light sun = GetMainLight(TransformWorldToShadowCoord(positionWS));
    direct = float3(1.162, .860, .593) * saturate(dot(normalWS, sun.direction)) * sun.shadowAttenuation;
    // panorama sky light, warmed by light bounced between the sandstone surfaces (Cycles has
    // many bounces; this is matched by eye against the round-1 captures)
    float3 side = float3(.265, .093, .112), top = float3(.420, .165, .330);
    float3 sky = up >= 0 ? lerp(side, top, up) : side * (1 + up);
    float3 ground = float3(.330, .099, .043) * (1 - up) * .5;
    ambient = sky + ground;
}

#endif
#endif
