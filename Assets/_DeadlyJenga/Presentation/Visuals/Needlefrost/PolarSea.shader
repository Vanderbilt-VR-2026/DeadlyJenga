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
float4 _NeedlefrostMoonlitLights[10];
half4 frag(Vary i):SV_Target {
 UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
 float2 p=i.world.xz;float t=_Time.y;
 float2 drift=float2(t*.23,-t*.13);
 float h=noise(p*float2(.047,.103)+drift*.24);
 float chop=noise(float2(p.x*.19+p.y*.10,p.y*.79-p.x*.26)-drift);
 float2 swellAxis=float2(.14,.61), crossAxis=float2(-.37,.72), rippleAxis=float2(.23,2.06);
 float a=dot(p,swellAxis)+h*3.7+t*1.02;
 float b=dot(p,crossAxis)+h*1.8-t*.79;
 float c=dot(p,rippleAxis)+chop*2.3+t*1.36;
 float swellLod=1-smoothstep(.37,1.93,max(fwidth(a),fwidth(b)));
 float lod=1-smoothstep(.35,1.7,fwidth(c));
 float2 slope=(swellAxis*cos(a)*.19+crossAxis*cos(b)*.081)*swellLod
    +rippleAxis*sin(c)*.053*lod;
 float2 windAxis=float2(2.37,-1.18);
 float wind=dot(p,windAxis)+chop*4.1+t*1.63;
 float windLod=1-smoothstep(.28,1.35,fwidth(wind));
 slope+=windAxis*cos(wind)*.043*windLod*(.32+.68*h);
 float3 n=normalize(float3(-slope.x,1,-slope.y));
 float3 v=SafeNormalize(GetWorldSpaceViewDir(i.world));
 float fresnel=pow(1-saturate(dot(n,v)),4);
 float3 water=lerp(float3(.0018,.005,.022),float3(.009,.034,.112),
     saturate(.21+(.26*sin(a)+.13*sin(b))*swellLod+.39*h));
 float reflectedAurora=1-smoothstep(.06,.29,abs(reflect(-v,n).y-.17));
 water+=fresnel*(float3(.006,.018,.055)+reflectedAurora*float3(.004,.035,.049));
 float channel=exp(-abs(p.x-12)*.29)*smoothstep(-49,-37,p.y)*(1-smoothstep(8,25,p.y));
 channel+=exp(-abs(p.x+135)*.36)*smoothstep(-50,-37,p.y)*(1-smoothstep(-14,8,p.y));
 water+=channel*float3(.002,.059,.105);
 float moonFacing=saturate(dot(n,SafeNormalize(v+float3(-.28,.45,.85))));
 float moon=pow(moonFacing,98);
 float silverBreaks=smoothstep(.38,.86,chop)*lerp(.73,1.15,sin(a)*.5+.5);
 water+=(moon*lerp(.044,.71,silverBreaks)+pow(moonFacing,23)*.042)*float3(.41,.64,1);
 float facet=sin(c);
 float crest=smoothstep(.79,.97,facet)*smoothstep(.51,.89,chop)*smoothstep(.36,.96,sin(a)+.4*sin(b));
 water+=crest*lod*swellLod*float3(.12,.21,.34);
 // Broken vertical reflections from the two approaches and the brig's stern lantern.
 [unroll] for(int k=0;k<3;k++){
   float4 lamp=_NeedlefrostMoonlitLights[k==2?5:k];
   float2 offset=p-lamp.xz;
   float2 forward=normalize(_WorldSpaceCameraPos.xz-lamp.xz+float2(.001,.001));
   float along=dot(offset,forward);
   float side=dot(offset,float2(-forward.y,forward.x));
   float ribbon=exp(-abs(side+sin(c)*.62)*1.25)*smoothstep(0,1.7,along)*saturate(1-along/14);
   float brokenReflection=smoothstep(.42,.88,chop)*lerp(.41,1,moonFacing);
   water+=ribbon*brokenReflection*max(lamp.w,0)*float3(.23,.106,.028);
 }
 if(_ContactFoam>.5){
   float wash=(1-i.rim)*1.04+(chop-.49)*1.44+.18*facet;
   float lace=1-smoothstep(.28,.65,abs(sin(c*1.8+b*.65)));
   clip(wash+lace*.16-.29);
   water=lerp(float3(.072,.24,.39),float3(.76,.91,1.04),smoothstep(.28,.70,wash+lace*.21));
 } else {
   float distantWater=distance(_WorldSpaceCameraPos.xz,p);
   float broadHaze=smoothstep(510,1130,distantWater)*(1-smoothstep(.055,.13,v.y));
   // Match the deep cobalt immediately below the mountain silhouettes in the sky texture.
   float3 horizonColor=float3(.0015,.025,.156);
   float offshoreBand=dot(p,float2(.024,.14))+h*2.8+t*.43;
   float distantCrests=smoothstep(.68,.98,sin(offshoreBand))*(1-smoothstep(.65,2.3,fwidth(offshoreBand)));
   water+=distantCrests*(1-swellLod)*float3(.010,.019,.037);
   water=lerp(water,horizonColor,broadHaze);
 }
 return half4(water,1); }
ENDHLSL
} } }
