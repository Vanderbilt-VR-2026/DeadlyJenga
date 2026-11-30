#ifndef SHRINE_CITY_LANTERN_LAKE
#define SHRINE_CITY_LANTERN_LAKE

// The cylinder puts the tree line at the real waterline from both roof and street height.
// Its radius and the moon position are shared by the view and its water reflection.
float3 LakeSky(float3 origin, float3 ray, float4 lake, TEXTURE2D_PARAM(panorama, samp))
{
    float2 eye = origin.xz-lake.xy;
    float2 dir = ray.xz;
    float a = max(dot(dir,dir),.00001);
    float b = dot(eye,dir);
    float t = max(0,(-b+sqrt(max(0,b*b+a*(lake.z*lake.z-dot(eye,eye)))))/a);
    float3 shore = origin+t*ray;
    float2 radial = shore.xz-lake.xy;
    float angle = atan2(radial.x,radial.y);
    float u = frac(.432+angle*.159155+.19*sin(angle));
    float h = shore.y-lake.w;
    float v = saturate(.214+h/49);
    float3 painted = SAMPLE_TEXTURE2D_LOD(panorama,samp,float2(u,v),0).rgb;
    // The painted shoreline has useful terrain only in its horizon band.
    // The high sky stays in angular coordinates so moving the review camera
    // does not generate a dark cylindrical ceiling above the lake.
    float elevation = saturate(ray.y);
    float3 zenith = lerp(float3(.037,.075,.144),float3(.009,.019,.058),sqrt(elevation));
    float3 headroom = max(painted*1.36,zenith*.67);
    float3 sky = lerp(headroom,zenith,smoothstep(.16,.55,elevation));
    float3 moon = float3(lake.x-lake.z*.65,lake.w+18,lake.y+lake.z*.76);
    float chord = length(ray-normalize(moon-origin));
    float disc = 1-smoothstep(.0046,.0057,chord);
    sky += float3(.15,.09,.035)*exp(-chord*82);
    return lerp(sky,float3(1.15,.83,.46),disc);
}
#endif
