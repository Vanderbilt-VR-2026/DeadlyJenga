#ifndef CANDY_SHORE_LAP_INCLUDED
#define CANDY_SHORE_LAP_INCLUDED
// Water laps up the sand quickly and slides back slowly: -1 (pulled back) to 1 (furthest up).
// The timing drifts along the shore, so the whole edge never moves at once. Same in both eyes.
float CandyShoreLap(float2 position)
{
    float drift=dot(position,float2(.043,.029))+.21*sin(dot(position,float2(.11,-.07)));
    float phase=frac(_Time.y*.16+drift);
    return smoothstep(0,.22,phase)*(1-smoothstep(.3,1,phase))*2-1;
}
#endif
