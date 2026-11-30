Shader "DeadlyJenga/Needlefrost/Sea" {
Properties { _ContactFoam("Contact foam",Float)=0 }
SubShader { Tags { "RenderPipeline"="UniversalPipeline"  }
Pass { Cull Off
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_instancing
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
struct Input { float4 position:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct Vary { float4 position:SV_POSITION; float3 world:TEXCOORD0; float rim:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
Vary vert(Input v) {
 UNITY_SETUP_INSTANCE_ID(v); Vary o=(Vary)0; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.world=TransformObjectToWorld(v.position.xyz);
 float2 p=o.world.xz; float t=_Time.y;
 o.world.y+=(sin(dot(p,float2(.57,.86))+t*1.47)*.075+sin(dot(p,float2(-.91,.31))-t*1.1)*.048)
     *saturate(1-length(p)/105);
 o.position=TransformWorldToHClip(o.world);
 o.rim=v.uv.x; return o;
}
float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
float noise(float2 p){float2 i=floor(p),f=frac(p); f=f*f*(3-2*f);
 return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}

CBUFFER_START(UnityPerMaterial)
float _ContactFoam;
CBUFFER_END
float4 _NeedlefrostMoonlitLights[8];
half4 frag(Vary i):SV_Target {
 UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
 float2 p=i.world.xz;float t=_Time.y;
 float2 drift=float2(t*.23,-t*.13);
 float h=noise(p*.19+drift*.24);
 float chop=noise(p*1.2-drift);
 float a=dot(p,float2(.11,.52))+h*5.8+t*1.2;
 float b=dot(p,float2(-.68,.21))+h*4.3-t*.79;
 float c=dot(p,float2(.76,2.1))+chop*3.4+t*1.36;
 float lod=1-saturate(length(fwidth(p))*1.22);
 float2 slope=float2(.11,.52)*cos(a)*.16+float2(-.68,.21)*cos(b)*.095
    +float2(.76,2.1)*sin(c)*.045*lod;
 float3 n=normalize(float3(-slope.x,1,-slope.y));
 float3 v=SafeNormalize(GetWorldSpaceViewDir(i.world));
 float fresnel=pow(1-saturate(dot(n,v)),4);
 float3 water=lerp(float3(.004,.010,.030),float3(.013,.039,.115),saturate(.20+.24*sin(a)+.18*sin(b)+.38*h));
 water+=fresnel*float3(.009,.021,.044);
 float channel=exp(-abs(p.x-12)*.29)*smoothstep(-49,-37,p.y)*(1-smoothstep(8,25,p.y));
 channel+=exp(-abs(p.x+135)*.36)*smoothstep(-50,-37,p.y)*(1-smoothstep(-14,8,p.y));
 water+=channel*float3(.002,.059,.105);
 float moon=pow(saturate(dot(n,SafeNormalize(v+float3(-.28,.45,.85)))),94);
 float silverBreaks=smoothstep(.32,.81,chop);
 water+=moon*lerp(.02,.36,silverBreaks)*float3(.30,.50,.81);
 float facet=sin(c);
 float crest=smoothstep(.84,.98,facet)*smoothstep(.61,.90,chop)*smoothstep(.36,.96,sin(a)+.4*sin(b));
 water+=crest*lod*float3(.12,.19,.28);
 // Broken vertical reflections from the two approaches and the brig's stern lantern.
 [unroll] for(int k=0;k<3;k++){
   float4 lamp=_NeedlefrostMoonlitLights[k==2?5:k];
   float2 offset=p-lamp.xz;
   float2 forward=normalize(_WorldSpaceCameraPos.xz-lamp.xz+float2(.001,.001));
   float along=dot(offset,forward);
   float side=dot(offset,float2(-forward.y,forward.x));
   float ribbon=exp(-abs(side+sin(c)*.62)*1.25)*smoothstep(0,1.7,along)*saturate(1-along/14);
   water+=ribbon*smoothstep(.56,.90,chop)*max(lamp.w,0)*float3(.14,.065,.019);
 }
 if(_ContactFoam>.5){
   float foam=(1-i.rim)*1.06+(chop-.55)*1.36+.14*facet;
   clip(foam-.33);
   water=lerp(float3(.046,.16,.25),float3(.67,.84,.97),smoothstep(.33,.73,foam));
 }
 return half4(water,1); }
ENDHLSL
} } }
