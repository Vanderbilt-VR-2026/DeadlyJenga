Shader "DeadlyJenga/Needlefrost/Sky" {
Properties { _Horizon("Polar horizon",2D)="black" {} }
SubShader { Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" }
Pass { Cull Off ZWrite Off
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_instancing
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
struct Input { float4 position:POSITION; float3 normal:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct Vary { float4 position:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float3 local:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
Vary vert(Input v) {
 UNITY_SETUP_INSTANCE_ID(v); Vary o=(Vary)0; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.world=TransformObjectToWorld(v.position.xyz); o.position=TransformWorldToHClip(o.world);
 o.normal=TransformObjectToWorldNormal(v.normal); o.local=v.position.xyz; return o;
}
float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
float noise(float2 p){float2 i=floor(p),f=frac(p); f=f*f*(3-2*f);
 return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}

TEXTURE2D(_Horizon); SAMPLER(sampler_Horizon);

// A narrow luminous lower hem trails into taller, softer folds.
float3 Curtain(float bearing,float elevation,float time,float offset,float height)
{
 float fold=bearing+offset;
 float drift=sin(3*fold+time*.081)+.42*sin(7*fold-time*.053);
 float hem=height+.048*drift+.022*sin(5*fold+drift+time*.12);
 float above=elevation-hem;
 float strandPhase=47*fold+2.7*drift+above*9-time*.19;
 float rays=.5+.5*cos(strandPhase+.78*sin(19*fold+time*.09));
 float activity=smoothstep(-.62,.85,cos(2*fold-time*.031)+.35*sin(3*fold));
 float shoulder=smoothstep(-.025,.016,above);
 float tail=exp(-max(above,0)*lerp(28,12,rays));
 float hemLight=exp(-abs(above)*91);
 float3 colour=lerp(float3(.012,.50,.27),float3(.08,.13,.38),smoothstep(.016,.19,above));
 return activity*(colour*shoulder*tail*(.28+.72*rays)+float3(.015,.16,.12)*hemLight);
}

half4 frag(Vary i):SV_Target {
 float3 d=normalize(i.local);
 float a=atan2(d.x,d.z);
 float skyElevation=.459+asin(clamp(d.y,-1,1))*1.67;
 float2 uv=float2(a*(3.0/6.2831853)+.53,saturate(skyElevation));
 float time=_Time.y;
 float skyMask=smoothstep(.046,.15,d.y);
 uv.y+=skyMask*(.009*sin(3*a+time*.073)+.005*sin(7*a-time*.097));
 float3 sky=SAMPLE_TEXTURE2D(_Horizon,sampler_Horizon,uv).rgb;
 sky*=lerp(float3(.55,.67,.89),float3(.73,.80,.98),smoothstep(.05,.44,d.y));
 float zenith=smoothstep(.79,1.12,skyElevation);
 sky=lerp(sky,float3(.004,.012,.047),zenith);
 float elevation=asin(clamp(d.y,-1,1));
 if(elevation>.08 && elevation<.95)
 {
   float fade=smoothstep(.08,.14,elevation)*(1-smoothstep(.70,.95,elevation));
   sky+=fade*(Curtain(a,elevation,time,.84,.235)+.58*Curtain(a,elevation,time,-1.72,.39));
 }
 if(d.y>.12)
 {
   // Project onto a disc so stars keep their shape across the azimuth seam and zenith.
   float2 field=d.xz*(115/(1+d.y));
   float2 cell=floor(field);
   float seed=hash(cell);
   float2 offset=float2(seed,hash(cell+17.3))*.54+.23;
   float width=max(.035,length(fwidth(field))*.46);
   float star=1-smoothstep(.028,.028+width,length(frac(field)-offset));
   sky+=float3(.54,.69,.94)*star*smoothstep(.90,.998,seed)*smoothstep(.12,.25,d.y)
       *saturate(.075/width);
 }
 float3 lunarAxis=normalize(float3(.27,.105,1));
 float moon=distance(d,lunarAxis);
 float2 lunarFace=float2(dot(d,normalize(float3(lunarAxis.z,0,-lunarAxis.x))),d.y-lunarAxis.y)/.024;
 float maria=noise(lunarFace*3.4+17)*.28+noise(lunarFace*11)*.13;
 float lunarShade=.68+.32*sqrt(saturate(1-dot(lunarFace,lunarFace)));
 sky+=float3(.044,.081,.15)*exp(-moon*32);
 sky+=float3(.82,.91,1)*(1-smoothstep(.023,.0245,moon))*(1-maria)*lunarShade;
 return half4(sky,1);
}
ENDHLSL
} } }
