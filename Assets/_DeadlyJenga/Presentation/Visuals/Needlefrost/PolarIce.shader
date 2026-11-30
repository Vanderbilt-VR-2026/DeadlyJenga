Shader "DeadlyJenga/Needlefrost/Ice" {
Properties { _Tint("Ice colour", Color)=(.22,.55,.8,1)
_Grain("Glacier grain",2D)="white" {}
_Glow("Lamp",Float)=0
_Crystal("Crystal facets",Range(0,1))=0
_Metal("Bronze fitting",Float)=0
_SurfaceFinish("Moonlit surface finish",Float)=0
_FinishEmission("Moonlit emission",Float)=0
[HideInInspector] _Cull("Cull",Float)=2 }
SubShader { Tags { "RenderPipeline"="UniversalPipeline"  }
Pass {
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_instancing
#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
struct Input { float4 position:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct Vary { float4 position:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float3 local:TEXCOORD2; float2 uv:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
Vary vert(Input v) {
 UNITY_SETUP_INSTANCE_ID(v); Vary o=(Vary)0; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.world=TransformObjectToWorld(v.position.xyz); o.position=TransformWorldToHClip(o.world);
 o.normal=TransformObjectToWorldNormal(v.normal); o.local=v.position.xyz; o.uv=v.uv; return o;
}
TEXTURE2D(_Grain); SAMPLER(sampler_Grain);
CBUFFER_START(UnityPerMaterial)
float4 _Tint; float _Glow; float _Crystal; float _Metal; float _SurfaceFinish; float _FinishEmission;
CBUFFER_END
float4 _NeedlefrostMoonlitLights[8];
half4 frag(Vary i):SV_Target {
 UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
 float3 n=normalize(i.normal), v=normalize(GetWorldSpaceViewDir(i.world));
 float3 axis=abs(n);
 float2 uv=axis.y>max(axis.x,axis.z)?i.world.xz:(axis.x>axis.z?i.world.zy:i.world.xy);
 float3 strata=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,uv*.32).rgb;
 float top=saturate((n.y-.08)*1.2);
 float key=saturate(dot(n,normalize(float3(-.55,.8,-.45))));
 float shadow=MainLightRealtimeShadow(TransformWorldToShadowCoord(i.world));
 float rim=pow(1-saturate(dot(v,n)),3);
 float channel=exp(-.34*abs(i.world.x))*exp(-.12*abs(i.world.y-5));
 float3 practicalLight=0;
 [unroll] for(int j=0;j<8;j++){
   float4 lamp=_NeedlefrostMoonlitLights[j];
   float3 delta=lamp.xyz-i.world;
   float dist2=max(dot(delta,delta),.04);
   float lambert=.2+.8*saturate(dot(n,delta*rsqrt(dist2)));
   float range=saturate(1-dist2/92);
   float attenuation=abs(lamp.w)*lambert*range/(1+dist2*.14);
   practicalLight+=attenuation*(lamp.w>0?float3(1.45,.53,.14):float3(.02,.50,.95));
 }
 if(_SurfaceFinish<.5)
 {
   float3 ice=lerp(strata*(.43+.64*key)*(.6+_Tint.rgb),float3(.65,.82,.98)*(.75+.33*strata.g),top*.85);
   ice*=lerp(float3(.35,.49,.68),float3(1,1,1),shadow);
   ice+=rim*float3(.035,.13,.22);
   float facet=saturate(dot(n,normalize(float3(-.65,.38,-.66))));
   float glint=pow(saturate(dot(reflect(-v,n),normalize(float3(.3,.84,-.42)))),18);
   float3 crystal=lerp(float3(.018,.13,.38),float3(.48,.83,1.32),facet*.86+strata.b*.14);
   ice=lerp(ice,crystal+float3(.48,.85,1.2)*(rim+glint)+strata*.14,_Crystal*.91);
   float snowLip=smoothstep(.31,.49,i.local.y+(strata.g-.48)*.13)*(1-top);
   ice=lerp(ice,float3(.67,.83,1)*(.72+.33*strata.b),snowLip*.72*(1-_Crystal));
   ice+=channel*float3(0,.32,.58)+practicalLight;
   float3 amber=lerp(float3(1.35,.23,.025),float3(3.2,1.39,.25),saturate(.68*n.y+.56*strata.g+.1));
   ice=lerp(ice,_Tint.rgb*(.33+.85*key)+float3(1,.64,.24)*(glint+rim*.38),_Metal);
   return half4(lerp(ice,amber,_Glow),1);
 }

 float finish=_SurfaceFinish;
 float3 tint=_Tint.rgb;
 float3 moonDir=normalize(float3(-.55,.80,-.45));
 float3 halfway=normalize(moonDir+v);
 float highlight=saturate(dot(n,halfway));
 float light=.38+.68*key;
 float3 pattern=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,uv*.14+float2(.31,.72)).rgb;
 float frost=smoothstep(.23,.67,pattern.g*.65+strata.g*.35);
 float contrast=lerp(.74,1.13,pattern.g);
 float3 result=tint*light*contrast;
 float gloss=.055;
 float sharpness=18;

 if(finish<1.5)
 {
   float bands=sin(i.world.y*4.8+pattern.r*3.7+sin(i.world.x*.19)*.36);
   float seams=smoothstep(.56,.92,bands);
   float3 deep=tint*lerp(float3(.27,.45,.77),float3(.65,.91,1.22),frost);
   result=lerp(deep*light*(.83+seams*.43),float3(.46,.62,.81)*light,top*.92);
   gloss=lerp(.21,.027,top);
 }
 else if(finish<2.5)
 {
   result=tint*light*lerp(.76,1.08,frost);
   result=lerp(result,tint*light*.49,min(.36,pattern.r*.32)*(1-top));
 }
 else if(finish<3.5)
 {
   float slate=abs(frac(uv.y*4.6+pattern.r*.09)-.5);
   float slateLine=smoothstep(.36,.49,slate)*(1-saturate(fwidth(uv.y*4.6)));
   result=tint*light*lerp(.68,1.36,frost)*(1-slateLine*.24);
   gloss=.30; sharpness=38;
 }
 else if(finish<4.5)
 {
   float2 woodUV=uv*float2(.18,1.65);
   float grain=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,woodUV).r;
   float lines=sin(uv.y*9+grain*3);
   float rime=frost*top*.28;
   result=lerp(tint*light*(.57+.61*grain+.12*lines),float3(.32,.43,.57)*light,rime);
   gloss=.072;
 }
 else if(finish<5.5)
 {
   float2 weave=sin(uv*92);
   float textile=1+weave.x*weave.y*.055*(1-saturate(length(fwidth(uv*92))));
   result=tint*(.51+.55*abs(dot(n,moonDir)))*(.86+.22*pattern.g)*textile;
   gloss=.015;
 }
 else if(finish<6.5)
 {
   result=tint*light*contrast*.79;
   gloss=.48; sharpness=36;
 }
 else if(finish<7.5)
 {
   float centre=saturate(dot(n,v));
   float glaze=lerp(.72,1.19,centre*centre)*lerp(.78,1.15,pattern.g);
   return half4(tint*(.45+_FinishEmission)*glaze+pow(centre,9)*tint*.16,1);
 }
 else if(finish<8.5)
 {
   result=tint*light*lerp(.76,1.08,frost);
   gloss=.023;
 }
 else if(finish>12.5)
 {
   float2 panel=i.local.xy;
   float flutes=sin(panel.x*2.12)*.5+.5;
   float3 darkLacquer=tint*light*(.58+.35*frost+.18*flutes);
   float inlayDistance=abs(abs(panel.x)-4.75);
   float antialias=max(fwidth(inlayDistance),.008);
   float border=1-smoothstep(.035,.035+antialias,inlayDistance);
   float bands=1-smoothstep(.028,.028+antialias,abs(frac(panel.y*.36)-.5));
   float gilt=saturate(border+bands*.29)*abs(n.z);
   result=lerp(darkLacquer,float3(.57,.37,.16)*(.7+.53*key),gilt*.77);
   gloss=.22+gilt*.20; sharpness=36;
 }
 else if(finish>11.5)
 {
   float railDistance=abs(abs(i.uv.x-.5)-.39);
   float primaryInlay=1-smoothstep(.009,.009+max(fwidth(railDistance),.004),railDistance);
   float innerLine=1-smoothstep(.003,.003+max(fwidth(railDistance),.003),abs(railDistance-.026));
   float endCap=smoothstep(.21,.46,i.uv.y)*(1-smoothstep(.83,.97,i.uv.y));
   float inlay=saturate(primaryInlay+innerLine*.36*endCap)*smoothstep(.4,.85,n.y);
   result=lerp(tint*light*lerp(.82,1.05,frost),float3(.48,.30,.12)*(.68+.44*key),inlay);
   gloss=lerp(.026,.38,inlay); sharpness=34;
 }
 else if(finish>10.5)
 {
   float wave=sin(i.world.z*1.8+pattern.r*5+i.world.x*.42+_Time.y*.9);
   result=tint*lerp(.54,1.20,smoothstep(-1,1,wave));
   gloss=.38; sharpness=38;
 }
 else if(finish>9.5)
 {
   float cut=saturate(.5+.56*dot(n,normalize(float3(-.71,.35,.62))));
   float2 faultUV=uv*float2(.71,.40)+float2(uv.y*.29,-uv.x*.12);
   float3 fractureGrain=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,faultUV).rgb;
   float facets=lerp(.28,1.7,cut*cut);
   float fractures=smoothstep(.57,.79,fractureGrain.r-pattern.g*.23)*
       (1-saturate(length(fwidth(faultUV))*.65));
   float fissure=i.local.y*.43+(i.local.x+i.local.z*.61)*.67+fractureGrain.g*.72;
   float seam=abs(frac(fissure)-.5);
   float filament=(1-smoothstep(.025,.06+min(fwidth(fissure),.08),seam))*
       smoothstep(.39,.67,pattern.b)*(1-saturate(fwidth(fissure)*1.5));
   float3 edgeColor=float3(.26,.59,1);
   result=tint*facets*light + edgeColor*(fractures*.21+rim*.20);
   result+=lerp(float3(.015,.043,.12),float3(.23,.44,.73),pow(cut,5))+filament*edgeColor*.32;
   result+=tint*_FinishEmission;
   gloss=.73; sharpness=44;
 }
 float3 specular=pow(highlight,sharpness)*gloss*float3(.62,.80,1);
 float3 localLight=practicalLight+channel*float3(.01,.22,.4);
 return half4((result+specular)*lerp(.66,1,shadow)+min(localLight*.37,float3(.43,.26,.23)),1);
}
ENDHLSL
}
UsePass "Universal Render Pipeline/Lit/ShadowCaster"
} }
