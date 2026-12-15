Shader "Mainland/Glaze"
{
 Properties { _Courts ("Floor light", 2D) = "black" {}
 _FirstFloor ("First floor", Float) = -1
 _SkyTex ("Apricot daylight", 2D) = "white" {} }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
  Pass
  {
   Tags { "LightMode"="UniversalForward" }
   Cull Off
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   float _FirstFloor;
   TEXTURE2D(_Courts);
   SAMPLER(sampler_Courts);
   TEXTURE2D(_SkyTex);
   SAMPLER(sampler_SkyTex);
   struct Input { float3 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 light:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Output { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float4 tint:COLOR; float3 n:TEXCOORD1; float4 finish:TEXCOORD2; float3 local:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
   Output Vert(Input i)
   {
    Output o=(Output)0;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.local=i.p;
    o.world=TransformObjectToWorld(i.p);
    o.pos=TransformWorldToHClip(o.world);
    o.tint=float4(SRGBToLinear(i.c.rgb),i.c.a);
    o.n=mul((float3x3)unity_ObjectToWorld,i.n);
    float3 rgb=i.c.rgb*255;
    float gold=all(abs(rgb-float3(249,181,64))<1.5);
    float lamp=all(abs(rgb-float3(255,246,175))<1.5);
    o.finish=float4(gold,lamp,i.light.x,i.light.y);
    return o;
   }
   float3 Sky(float3 r,float blur)
   {
    float2 uv=.5+float2(atan2(r.x,r.z+1e-6)/(2*PI),asin(clamp(r.y,-1,1))/PI);
    return SAMPLE_TEXTURE2D_LOD(_SkyTex,sampler_SkyTex,uv,blur).rgb;
   }
   half4 Frag(Output i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 eye=GetCameraPositionWS()-i.world;
    float3 V=SafeNormalize(eye);
    float3 face=SafeNormalize(cross(ddy(i.world),ddx(i.world)));
    float3 N=dot(i.n,i.n)>.05?normalize(i.n):face;
    N=dot(N,V)<0?-N:N;
    float3 R=reflect(-V,N);
    float grazing=pow(1-saturate(dot(N,V)),4);
    float3 L=normalize(float3(.46,.81,-.38));
    float sun=saturate(dot(N,L));
    float gold=i.finish.x;
    float3 base=i.tint.rgb;
    float3 fill=lerp(float3(.38,.26,.23),float3(.7,.8,.96),N.y*.5+.5);
    float3 glow=i.finish.z*float3(.82,.47,.19);
    float3 result=base*(fill*.83+glow+sun*float3(.68,.55,.39));
    float3 env=Sky(R,lerp(5,3,gold));
    float bands=smoothstep(.03,.09,R.y)+.27*exp(-abs(R.y+.24)*14);
    env=lerp(float3(.18,.074,.034),env,bands);
    float studio=pow(saturate(dot(R,normalize(float3(-.6,.64,.45)))),20);
    float spec=pow(saturate(dot(R,L)),76)*1.6+.5*studio;
    float3 metal=(.23+env*1.32+spec+.56*sun+glow)*float3(1,.61,.17);
    result=lerp(result+spec*.46+env*(.043+.22*grazing),metal,gold);
    result*=i.tint.a;
    if(_FirstFloor>=0)
    {
     float floorId=floor((i.local.y+.14)/4.8);
     float height=i.local.y-4.8*floorId;
     float2 tileUV=i.local.xz/32+.5;
     if(height<1.6 && all(tileUV>.006) && all(tileUV<.994))
     {
      float id=_FirstFloor+floorId;
      float2 lookup=(float2(fmod(id,16),floor(id/16))+tileUV)/16;
      float2 illumination=SAMPLE_TEXTURE2D_LOD(_Courts,sampler_Courts,lookup,0).rg;
      result*=1-.74*illumination.r*(1-smoothstep(.03,.82,height));
      result+=base*illumination.g*float3(.61,.36,.14)*(1-smoothstep(0,1.6,height));
     }
     if(N.y>.93 && abs(height)<.015)
     {
      float2 slab=i.local.xz/1.25;
      float2 edge=abs(frac(slab+.5)-.5);
      float joint=smoothstep(0,.007,min(edge.x,edge.y));
      result*=.78+.22*joint;
     }
    }
    result=lerp(result,float3(1.84,1.46,.72),i.finish.y);
    float haze=smoothstep(40,520,length(eye))*.68;
    return half4(lerp(result,float3(.63,.79,.95),haze),1);
   }
   ENDHLSL
  }
 }
}
