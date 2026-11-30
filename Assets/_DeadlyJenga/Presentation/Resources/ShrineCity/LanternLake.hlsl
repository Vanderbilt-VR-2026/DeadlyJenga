#ifndef SHRINE_CITY_LANTERN_LAKE
#define SHRINE_CITY_LANTERN_LAKE

// The painted shore is projected at the lake edge. Sky detail remains angular.
float3 LakeSky(float3 origin, float3 ray, float4 lake, TEXTURE2D_PARAM(panorama, samp))
{
    float2 offset = origin.xz-lake.xy;
    float2 dir = ray.xz;
    float a = max(dot(dir,dir),.00001);
    float b = dot(offset,dir);
    float hit = max(0,(-b+sqrt(max(0,b*b+a*(lake.z*lake.z-dot(offset,offset)))))/a);
    float2 radial = offset+hit*dir;
    float angle = atan2(radial.x,radial.y);
    float u = frac(.589+angle*.15915494);
    float h = origin.y+hit*ray.y-lake.w;
    float apparentHeight = atan2(h,146);
    float angularHeight = atan2(ray.y,sqrt(a));
    float height = lerp(apparentHeight,angularHeight+.23,smoothstep(.18,.48,angularHeight));
    float v = saturate(.27+height*1.23);
    float3 sky = SAMPLE_TEXTURE2D_LOD(panorama,samp,float2(u,v),0).rgb;
    float3 moon = float3(lake.x-lake.z*.65,lake.w+26,lake.y+lake.z*.76);
    float chord = length(ray-normalize(moon-origin));
    float disc = 1-smoothstep(.0062,.0070,chord);
    sky += float3(.17,.102,.049)*exp(-chord*75);
    return lerp(sky,float3(1.48,1.11,.69),disc);
}

// Coordinates are the emissive mesh centroids of the front row and shrine steps.
// w weights the larger shoji and hall fixtures separately from the gate lamps.
static const float4 ShrineLamps[8] =
{
    float4(-19,1.7,-84.7,1.15), float4(17,1.9,-86.7,1.15),
    float4(-10,2.2,-76.7,.88), float4(10,2.2,-76.7,.88),
    float4(-5.5,1.1,-34.3,.95), float4(5.5,1.1,-34.3,.95),
    float4(-7.7,3.7,-20.6,1.25), float4(7.7,3.7,-20.6,1.25)
};
#endif
