#ifndef TWIN_CALDERA_NOISE
#define TWIN_CALDERA_NOISE
float hash21(float2 p)
{
    float3 q=frac(float3(p.xyx)*.1031);
    q+=dot(q,q.yzx+33.33);
    return frac((q.x+q.y)*q.z);
}
float noise2(float2 p)
{
    float2 i=floor(p), f=frac(p);
    f=f*f*(3-2*f);
    return lerp(lerp(hash21(i),hash21(i+float2(1,0)),f.x),
                lerp(hash21(i+float2(0,1)),hash21(i+1),f.x),f.y);
}
float2 calderaCurrentBend(float2 world)
{
    float2 p = world * .027;
    return float2(noise2(p),noise2(p+float2(34,17))) - .5;
}
float calderaOpenChannel(float2 current)
{
    float2 ridges = current * float2(.020,.038);
    float banks = abs(noise2(ridges) + (noise2(ridges*2.35+17)-.5)*.52 - .52);
    return 1-smoothstep(.028,.145,banks);
}
float strata(float2 p)
{
    return noise2(p)*.54 + noise2(p*2.13+13)*.27 + noise2(p*4.31-7)*.13 + noise2(p*9.1)*.06;
}

// Integrated density of a low ash layer along the view ray.
float calderaAsh(float3 eye, float3 world)
{
    float low = max(0,min(eye.y,world.y));
    float high = max(0,max(eye.y,world.y));
    float heightSpan = (high-low)*.064;
    float averageDensity = exp(-low*.064)
        * (heightSpan > .005 ? (1-exp(-heightSpan))/max(heightSpan,.005) : 1);
    return 1-exp(-distance(eye,world)*averageDensity*.009);
}

float2 calderaSkyUV(float3 direction)
{
    const float inversePi = .3183098862;
    return float2(atan2(direction.x,direction.z)*(.5*inversePi),
        asin(clamp(direction.y,-1,1))*inversePi)+.5;
}

float3 calderaSkyTint(float elevation)
{
    float bank = smoothstep(0,.58,elevation);
    return lerp(float3(.49,.24,.22),float3(.11,.105,.17),bank);
}

float2 calderaWrapGradient(float2 gradient)
{
    gradient.x -= round(gradient.x);
    return gradient;
}

const float calderaHorizonLatitude = .488;

float calderaHorizonBlend(float elevation)
{
    return smoothstep(-.068,0,elevation)*(1-smoothstep(.008,.096,elevation));
}
#endif
