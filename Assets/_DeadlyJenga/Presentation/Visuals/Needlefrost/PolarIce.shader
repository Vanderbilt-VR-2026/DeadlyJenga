Shader "DeadlyJenga/Needlefrost/Ice" {
Properties { _Tint("Ice colour", Color)=(.22,.55,.8,1)
_Grain("Glacier grain",2D)="white" {}
_Glow("Lamp",Float)=0
_Crystal("Crystal facets",Range(0,1))=0
_Metal("Bronze fitting",Float)=0
_SurfaceFinish("Moonlit surface finish",Float)=0
_FinishEmission("Moonlit emission",Float)=0
_RoseWindow("Rose window tracery",Float)=0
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
struct Vary { float4 position:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float3 local:TEXCOORD2; float3 uv:TEXCOORD3; float3 localNormal:TEXCOORD4; UNITY_VERTEX_OUTPUT_STEREO };
Vary vert(Input v) {
 UNITY_SETUP_INSTANCE_ID(v); Vary o=(Vary)0; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.world=TransformObjectToWorld(v.position.xyz); o.position=TransformWorldToHClip(o.world);
 o.normal=TransformObjectToWorldNormal(v.normal); o.local=v.position.xyz;
 o.uv=float3(v.uv,v.normal.y); o.localNormal=v.normal; return o;
}
TEXTURE2D(_Grain); SAMPLER(sampler_Grain);
CBUFFER_START(UnityPerMaterial)
float4 _Tint; float _Glow; float _Crystal; float _Metal; float _SurfaceFinish; float _FinishEmission; float _RoseWindow;
CBUFFER_END
float4 _NeedlefrostMoonlitLights[10];

float2 SurfaceCoordinates(float3 position, float3 normal)
{
   float3 axis=abs(normal);
   return axis.y>max(axis.x,axis.z)?position.xz:(axis.x>axis.z?position.zy:position.xy);
}

// Surface gradient in world space, with a bounded slope at hard mesh and texture edges.
float3 ReliefNormal(float3 n, float3 world, float height)
{
   float3 dx=ddx(world), dy=ddy(world);
   float3 across=cross(dy,n), along=cross(n,dx);
   float determinant=dot(dx,across);
   float3 gradient=(ddx(height)*across+ddy(height)*along)*sign(determinant);
   float magnitude=length(gradient);
   return SafeNormalize(n-gradient/max(max(abs(determinant),magnitude*2.5),1e-9));
}

float3 FlameLight(float heat, float pulse)
{
   float3 gold=lerp(float3(1.36,.15,.020),float3(2.7,.82,.12),heat);
   return lerp(gold,float3(4.6,1.85,.58),smoothstep(.73,1,heat))*pulse;
}

// The upper edge is the intersection of two arcs. Below their springline the sides are straight.
float LancetDistance(float2 p, float halfWidth, float baseHeight, float springline)
{
   float arch = length(float2(abs(p.x) + halfWidth * .9, max(0, p.y - springline))) - halfWidth * 1.9;
   return max(arch, baseHeight - p.y);
}

float InlayRun(float2 alongAcross, float start, float end, float spacing)
{
   float edge = abs(abs(alongAcross.y) - spacing);
   float along = max(start - alongAcross.x, alongAcross.x - end);
   return max(edge, along + .15);
}

float InlayMedallion(float2 fromCenter)
{
   float octagon = max(max(abs(fromCenter.x),abs(fromCenter.y)),dot(abs(fromCenter),float2(.7071,.7071)));
   float radius = abs(octagon - 1.12);
   float diamond = abs(abs(fromCenter.x)+abs(fromCenter.y)-.66);
   return min(radius,diamond);
}

half4 frag(Vary i):SV_Target {
 UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
 float3 n=normalize(i.normal), v=normalize(GetWorldSpaceViewDir(i.world));
 if(i.uv.x < -30.5 && i.uv.x >= -32.1 && _SurfaceFinish==1)
 {
   float2 rockUv=SurfaceCoordinates(i.local,i.localNormal);
   float grain=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,rockUv*.085).g;
   float moon=saturate(dot(n,normalize(float3(-.55,.8,-.45))));
   float snow=smoothstep(.41,.78,n.y+(grain-.5)*.53+i.local.y*.002);
   float3 rock=lerp(float3(.021,.046,.099),float3(.073,.129,.196),grain);
   float3 shelf=lerp(float3(.035,.14,.25),float3(.18,.34,.48),grain);
   float3 land=lerp(i.uv.x < -31.5?shelf:rock,float3(.51,.68,.85),snow)*(.43+.63*moon);
   float mist=.15+.16*i.uv.y+.19*(1-smoothstep(0,11,i.local.y));
   return half4(lerp(land,float3(.059,.119,.227),mist),1);
 }
 float2 uv=_SurfaceFinish<.5?SurfaceCoordinates(i.world,n):SurfaceCoordinates(i.local,i.localNormal);
 float3 strata=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,uv*.32).rgb;
 float top=saturate((n.y-.08)*1.2);
 float key=saturate(dot(n,normalize(float3(-.55,.8,-.45))));
 float shadow=MainLightRealtimeShadow(TransformWorldToShadowCoord(i.world));
 float rim=pow(1-saturate(dot(v,n)),3);
 float channel=exp(-.34*abs(i.world.x))*exp(-.12*abs(i.world.y-5));
 float3 practicalLight=0;
 float3 practicalDirection=0;
 [unroll] for(int j=0;j<10;j++){
   float4 lamp=_NeedlefrostMoonlitLights[j];
   float3 delta=lamp.xyz-i.world;
   float dist2=max(dot(delta,delta),.04);
   float3 incident=delta*rsqrt(dist2);
   float lambert=.12+.88*saturate(dot(n,incident));
   float range=saturate(1-dist2/120);
   float attenuation=abs(lamp.w)*lambert*range*range/(1+dist2*.10);
   practicalLight+=attenuation*(lamp.w>0?float3(1.36,.57,.17):float3(.026,.59,1.15));
   practicalDirection+=incident*attenuation;
 }
 if(_SurfaceFinish<.5)
 {
   float3 ice=lerp(strata*(.43+.64*key)*(.6+_Tint.rgb),float3(.65,.82,.98)*(.75+.33*strata.g),top*.85);
   float tideLine=1-smoothstep(-.8,2.4,i.world.y+(strata.r-.5)*1.9);
   ice*=lerp(float3(1,1,1),float3(.32,.58,.81),tideLine*(1-top));
   ice*=lerp(float3(.35,.49,.68),float3(1,1,1),shadow);
   ice+=rim*float3(.035,.13,.22);
   float facet=saturate(dot(n,normalize(float3(-.65,.38,-.66))));
   float glint=pow(saturate(dot(reflect(-v,n),normalize(float3(.3,.84,-.42)))),18);
   float3 crystal=lerp(float3(.018,.13,.38),float3(.48,.83,1.32),facet*.86+strata.b*.14);
   ice=lerp(ice,crystal+float3(.48,.85,1.2)*(rim+glint)+strata*.14,_Crystal*.91);
   float snowLip=smoothstep(.31,.49,i.local.y+(strata.g-.48)*.13)*(1-top);
   ice=lerp(ice,float3(.67,.83,1)*(.72+.33*strata.b),snowLip*.72*(1-_Crystal));
   ice+=channel*float3(0,.32,.58)+practicalLight;
   float flameCore=smoothstep(.19,.93,saturate(.66*dot(n,v)+.25*strata.g+.08));
   float3 amber=FlameLight(flameCore,.97+.05*sin(_Time.y*5.8+i.world.x*.71+i.world.z*.31));
   ice=lerp(ice,_Tint.rgb*(.33+.85*key)+float3(1,.64,.24)*(glint+rim*.38),_Metal);
   return half4(lerp(ice,amber,_Glow),1);
 }

 float finish=_SurfaceFinish;
 float3 tint=_Tint.rgb;
 float3 moonDir=normalize(float3(-.55,.80,-.45));
 float3 halfway=normalize(moonDir+v);
 float light=.22+.86*key+.10*top;
 float3 pattern=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,uv*.14+float2(.31,.72)).rgb;
 float frost=smoothstep(.23,.67,pattern.g*.65+strata.g*.35);
 float contrast=lerp(.74,1.13,pattern.g);
 float3 result=tint*light*contrast;
 float gloss=.09;
 float roughness=.56;
 float relief=(strata.g-.5)*.009+(pattern.r-.5)*.022;
 float metal=0;
 float3 emission=0;

 if(finish<1.5)
 {
   float strataHeight=i.local.y+(pattern.r-.5)*.75+sin(uv.x*.15)*.59;
   float bandPhase=strataHeight*2.45+strata.b*.64;
   float bands=sin(bandPhase);
   float seams=smoothstep(.58,.94,bands)*(1-saturate(fwidth(bandPhase)*.36));
   float fracturePhase=uv.x*.44+strataHeight*.13+pattern.b*.91;
   float fracture=abs(frac(fracturePhase)-.5);
   float veins=(1-smoothstep(.018,.042+min(fwidth(fracturePhase),.12),fracture))*
       smoothstep(.34,.66,strata.g)*(1-saturate(fwidth(fracturePhase)*2));
   float weathering=smoothstep(.29,.67,strata.g*.47+pattern.g*.53);
   float3 deep=tint*lerp(float3(.18,.34,.68),float3(.64,.98,1.34),weathering);
   float blueCore=smoothstep(.24,.68,(1-pattern.b)*.53+strata.b*.39);
   deep=deep*(.77+seams*.37)+float3(.036,.125,.25)*(veins+blueCore*.49);
   float rimeLip=smoothstep(.32,1.22,i.local.y+(strata.g-.49)*.82);
   deep=lerp(deep,float3(.37,.52,.72)*(.72+.28*frost),rimeLip*.44);
   float3 snow=lerp(float3(.29,.44,.67),float3(.56,.72,.91),frost);
   result=lerp(deep,snow,top*.92)*light;
   gloss=lerp(.36+weathering*.21,.085,top);
   roughness=lerp(.25+weathering*.13,.66,top);
   relief+=.018*seams-.012*veins;
 }
 else if(finish<2.5)
 {
   float2 masonry=float2(uv.x*.55,i.local.y*.82);
   masonry.x+=floor(masonry.y)*.5;
   float2 joint=abs(frac(masonry)-.5);
   float joints=max(joint.x,joint.y);
   float reliefLod=1-saturate(length(fwidth(masonry))*1.9);
   float scored=smoothstep(.452,.494,joints)*reliefLod;
   float bevel=smoothstep(.405,.454,joint.y)*(1-smoothstep(.454,.482,joint.y))*reliefLod;
   float face=(1-top)*smoothstep(.045,.26,tint.r);
   float coldShade=lerp(.72,1,smoothstep(.19,.77,key));
   result=tint*light*lerp(.69,1.02,frost)*lerp(1,coldShade,face);
   result*=1-scored*face*.56;
   result+=float3(.075,.10,.14)*bevel*face*(.35+key);
   gloss=lerp(.27,.08,frost*face);
   roughness=lerp(.39,.64,frost);
   relief+=face*(-.034*scored+.014*bevel);
 }
 else if(finish<3.5)
 {
   float slateRow=i.local.y*3.4+pattern.r*.065;
   float slateAcross=(i.local.x+i.local.z*.59)*2.5;
   float rowEdge=abs(frac(slateRow)-.5);
   float tileEdge=abs(frac(slateAcross+floor(slateRow)*.5)-.5);
   float tileLod=1-saturate(max(fwidth(slateRow),fwidth(slateAcross))*1.8);
   float deepest=max(smoothstep(.42,.495,rowEdge),smoothstep(.454,.495,tileEdge)*.62)*tileLod;
   float lip=smoothstep(.31,.40,rowEdge)*(1-smoothstep(.40,.46,rowEdge))*tileLod;
   float frostDust=smoothstep(.49,.76,pattern.b*.57+strata.g*.43);
   result=tint*light*lerp(.58,1.32,frost)*(1-deepest*.40);
   result+=float3(.08,.14,.26)*lip*(.22+.78*frostDust);
   result+=float3(.024,.051,.10)*rim*(.48+.52*frostDust);
   gloss=lerp(.44,.20,frostDust); roughness=lerp(.28,.49,frostDust);
   relief+=.018*lip-.014*deepest;
 }
 else if(finish<4.5)
 {
   float2 woodUV=uv*float2(.18,1.65);
   float grain=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,woodUV).r;
   float lines=sin(uv.y*9+grain*3);
   float rime=frost*top*.28;
   result=lerp(tint*light*(.57+.61*grain+.12*lines),float3(.32,.43,.57)*light,rime);
   gloss=.14; roughness=.49;
 }
 else if(finish<5.5)
 {
   float2 weave=sin(uv*92);
   float textile=1+weave.x*weave.y*.055*(1-saturate(length(fwidth(uv*92))));
   result=tint*(.51+.55*abs(dot(n,moonDir)))*(.86+.22*pattern.g)*textile;
   float panelPhase=uv.x*.79+uv.y*.12;
   float seamDistance=abs(frac(panelPhase)-.5);
   float seam=(1-smoothstep(.012,.035+fwidth(panelPhase),seamDistance))*
       (1-saturate(fwidth(panelPhase)*4));
   result*=.92+.08*cos(panelPhase*6.283)-seam*.26;
   gloss=.015;
 }
 else if(finish<6.5)
 {
   result=tint*light*contrast*.79;
   gloss=.72; roughness=.29; metal=.84;
   relief*=.37;
 }
 else if(finish<7.5)
 {
   float centre=saturate(dot(n,v));
   float glaze=lerp(.53,1.13,centre*centre)*lerp(.63,1.16,pattern.g);
   float paneAcross=(i.local.x+i.local.z*.49)*1.32;
   float diagonal=paneAcross+i.local.y*1.51;
   float crosswise=paneAcross-i.local.y*1.51;
   float leadDistance=min(abs(frac(diagonal)-.5),abs(frac(crosswise)-.5));
   float leading=(1-smoothstep(.016,.035+min(fwidth(diagonal),.1),leadDistance))*
       (1-saturate(fwidth(diagonal)*1.75));
   float warm=smoothstep(.58,.91,tint.r);
   float source=1-smoothstep(.30,.73,abs(frac(paneAcross)-.5)+abs(frac(i.local.y*.31)-.5)*.77);
   float pulse=.97+.04*sin(_Time.y*4.1+i.world.x*.21+i.world.z*.38);
   float3 glass=lerp(float3(.048,.87,1.92),float3(2.14,.63,.10),warm)*(.38+_FinishEmission*.53)*glaze;
   glass+=lerp(float3(.54,1.31,1.68),float3(2.43,1.10,.36),warm)*source*pow(centre,2)*glaze*.85;
   glass*=pulse;
   if(_RoseWindow>.5)
   {
     float2 rose=(i.local.xy-float2(0,7.5))/2.4;
     float radius=length(rose);
     float angle=atan2(rose.y,rose.x);
     float spoke=abs(sin(angle*6))*radius;
     float petals=abs(radius-(.58+.13*cos(angle*6)));
     float tracery=min(min(spoke,petals),min(abs(radius-.82),abs(radius-.24)));
     float lead=1-smoothstep(.02,.02+clamp(fwidth(tracery),.009,.08),tracery);
     float roseTint=smoothstep(.25,.86,radius)*(.37+.63*cos(angle*3)*cos(angle*3));
     float3 stained=lerp(glass*.97,float3(1.11,.31,.075),roseTint*.58);
     stained=lerp(stained,float3(.15,.27,.5),smoothstep(.72,.98,radius)*.62);
     return half4(lerp(stained,stained*.22+float3(.12,.067,.027),lead*.81),1);
   }
   return half4(lerp(glass,glass*.21+float3(.08,.034,.012),leading*warm*.83),1);
 }
 else if(finish<8.5)
 {
   result=tint*light*lerp(.76,1.08,frost);
   float polished=smoothstep(.43,.71,pattern.r*.61+strata.b*.39);
   gloss=lerp(.08,.38,polished);
   roughness=lerp(.66,.31,polished);
   if(i.uv.x>2 && i.uv.z>.61)
   {
     float2 paving=i.uv.xy-float2(256,0);
     float2 course=paving*float2(.74,1.06);
     float courseLod=1-saturate(length(fwidth(course))*2);
     course.x+=floor(course.y)*.5;
     float2 border=abs(frac(course)-.5);
     float edge=max(border.x,border.y);
     float joint=smoothstep(.458,.49,edge)*courseLod;
     result*=1-.32*joint;
     result+=float3(.042,.071,.106)*smoothstep(.41,.455,edge)*(1-joint)*courseLod;
     relief-=joint*.025;
     float inlayDistance=16;
     if(paving.x < -119)
     {
       inlayDistance=min(InlayRun(float2(paving.y,paving.x+154),-25,8,1.36),
           InlayRun(float2(paving.y,paving.x+126),-25,8,1.36));
       inlayDistance=min(inlayDistance,InlayRun(float2(paving.x,paving.y-8),-154,-113,1.32));
       inlayDistance=min(inlayDistance,InlayMedallion(paving-float2(-154,-10)));
     }
     else if(paving.x < -42)
       inlayDistance=InlayRun(float2(paving.x,paving.y-8),-120,-43,1.32);
     else if(paving.x > -25)
     {
       inlayDistance=min(InlayRun(float2(paving.y,paving.x),-33,-9,1.48),
           InlayRun(float2(paving.x,paving.y+18),-21,23,1.29));
       inlayDistance=min(inlayDistance,InlayMedallion(paving-float2(0,-15)));
     }
     float outlineWidth=max(length(fwidth(paving))*.53,.022);
     float metalStroke=1-smoothstep(.14,.14+outlineWidth,inlayDistance);
     float undercut=1-smoothstep(.22,.22+outlineWidth,inlayDistance);
     result*=1-undercut*.41;
     float3 burnished=lerp(float3(.37,.20,.062),float3(.76,.48,.20),frost);
     result=lerp(result,burnished*(.65+key*.43),metalStroke);
     gloss=lerp(gloss,.72,metalStroke);
     roughness=lerp(roughness,.27,metalStroke);
     metal=metalStroke*.85;
     relief-=undercut*.009;
   }
 }
 else if(finish>12.5)
 {
   float2 panel=i.local.xy;
   float flutes=sin(panel.x*2.12)*.5+.5;
   float3 darkLacquer=tint*light*(.48+.35*frost+.13*flutes);
   float front=smoothstep(.72,.95,-n.z);
   float2 sidePane=float2(abs(panel.x)-3.35,panel.y);
   float cutout=min(LancetDistance(panel,1.50,-7.9,.85),LancetDistance(sidePane,.83,-7.45,-1.2));
   float aa=max(fwidth(cutout),.025);
   float casing=(1-smoothstep(.22,.22+aa,abs(cutout-.10)))*front;
   float openGlass=(1-smoothstep(-.24,-.24+aa,cutout))*front;
   float paneX=abs(panel.x)<2.25?panel.x:sidePane.x;
   float mullion=(1-smoothstep(.055,.055+aa,abs(paneX)))*
       (1-smoothstep(-.34,-.34+aa,cutout));
   float bars=1-smoothstep(.035,.035+aa,abs(frac((panel.y+panel.x*.11)*.58)-.5));
   float paneGlow=smoothstep(-7.9,2.7,panel.y)*(.49+.51*pattern.r);
   float recess=smoothstep(-.26,-.02,-cutout)*(1-smoothstep(.10,.47,-cutout));
   float3 honey=lerp(float3(.24,.055,.009),float3(3.8,1.31,.29),paneGlow);
   honey*=1-saturate(mullion*.88+bars*.63+recess*.72);
   result=lerp(darkLacquer,float3(.47,.29,.11)*(.60+.6*key),casing);
   float archivolt=abs(cutout-.59);
   float surround=(1-smoothstep(.13,.13+aa,archivolt))*front;
   result=lerp(result,float3(.073,.17,.32)*(.62+key),surround*.88);
   relief+=surround*.056;
   result*=1-openGlass;
   emission=honey*openGlass;
   gloss=.26+casing*.39; roughness=.38-casing*.12;
   metal=casing*.61;
 }
 else if(finish>11.5)
 {
   float railDistance=abs(abs(i.uv.x-.5)-.39);
   float primaryInlay=1-smoothstep(.009,.009+max(fwidth(railDistance),.004),railDistance);
   float innerLine=1-smoothstep(.003,.003+max(fwidth(railDistance),.003),abs(railDistance-.026));
   float endCap=smoothstep(.21,.46,i.uv.y)*(1-smoothstep(.83,.97,i.uv.y));
   float inlay=saturate(primaryInlay+innerLine*.36*endCap)*smoothstep(.4,.85,n.y);
   result=lerp(tint*light*lerp(.82,1.05,frost),float3(.48,.30,.12)*(.68+.44*key),inlay);
   float noseDistance=min(abs(i.uv.y),abs(1-i.uv.y));
   float nose=1-smoothstep(.025,.065+fwidth(i.uv.y),noseDistance);
   float bevel=smoothstep(.025,.065,noseDistance)*(1-smoothstep(.065,.12,noseDistance));
   float tread=smoothstep(.4,.85,n.y)*(1-inlay);
   result=result*(1-.46*nose*tread)+float3(.09,.15,.19)*bevel*tread;
   relief+=tread*(.009*bevel-.019*nose);
   float polished=smoothstep(.42,.68,pattern.r*.56+strata.b*.44);
   gloss=lerp(lerp(.09,.31,polished),.78,inlay);
   roughness=lerp(lerp(.64,.36,polished),.25,inlay);
   metal=inlay*.84;
 }
 else if(finish>10.5)
 {
   float wave=sin(i.world.z*1.8+pattern.r*5+i.world.x*.42+_Time.y*.9);
   result=tint*lerp(.54,1.20,smoothstep(-1,1,wave));
   gloss=.63; roughness=.22;
 }
 else if(finish>9.5)
 {
   float cut=saturate(.5+.56*dot(n,normalize(float3(-.71,.35,.62))));
   float2 faultUV=uv*float2(.71,.40)+float2(uv.y*.29,-uv.x*.12);
   float3 fractureGrain=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,faultUV).rgb;
   float facets=lerp(.17,1.54,cut*cut);
   float fractures=smoothstep(.57,.79,fractureGrain.r-pattern.g*.23)*
       (1-saturate(length(fwidth(faultUV))*.65));
   float fissure=i.local.y*.43+(i.local.x+i.local.z*.61)*.67+fractureGrain.g*.72;
   float seam=abs(frac(fissure)-.5);
   float filament=(1-smoothstep(.025,.06+min(fwidth(fissure),.08),seam))*
       smoothstep(.39,.67,pattern.b)*(1-saturate(fwidth(fissure)*1.5));
   float3 edgeColor=float3(.26,.59,1);
   float depth=smoothstep(.35,.73,pattern.b*.69+fractureGrain.b*.31);
   result=tint*facets*light*lerp(.63,1.12,depth);
   float internalFace=saturate(dot(reflect(-v,n),normalize(float3(.61,.23,-.76))));
   result+=float3(.028,.14,.30)*internalFace*internalFace*(.36+.64*depth);
   result+=lerp(float3(.009,.025,.096),float3(.15,.32,.66),pow(cut,4));
   emission=edgeColor*(fractures*.18+filament*.39+rim*.32)+tint*_FinishEmission;
   gloss=.96; roughness=lerp(.18,.31,depth);
   relief=relief*.19+filament*.004;
 }
 float3 surfaceNormal=ReliefNormal(n,i.world,relief);
 float3 reflected=reflect(-v,surfaceNormal);
 float fresnel=Pow4(1-saturate(dot(v,surfaceNormal)));
 float3 skyReflection=lerp(float3(.025,.061,.16),float3(.23,.41,.74),saturate(reflected.y*.74+.39));
 float aurora=1-smoothstep(.045,.19+roughness*.18,abs(reflected.y-.21+reflected.x*.21));
 float skyGleam=pow(saturate(dot(reflected,SafeNormalize(float3(.22,.78,-.60)))),lerp(16,3,roughness));
 skyReflection+=aurora*float3(.028,.35,.51)*(1-roughness)+skyGleam*float3(.19,.32,.54);
 float highlight=saturate(dot(surfaceNormal,halfway));
 float hotspot=pow(highlight,lerp(112,13,roughness));
 float broad=pow(highlight,lerp(23,5,roughness));
 float3 reflectionTint=lerp(float3(.53,.70,1),float3(1,.66,.30),metal);
 float3 specular=reflectionTint*gloss*(hotspot*1.38+broad*.22)*(.34+.66*key);
 specular+=skyReflection*reflectionTint*(.12+fresnel*.57+metal*.24)*gloss;
 float practicalHighlight=saturate(dot(reflected,SafeNormalize(practicalDirection)));
 specular+=min(practicalLight,1.35)*gloss*pow(practicalHighlight,lerp(54,8,roughness))*.67;
 float3 localLight=practicalLight+channel*float3(.01,.12,.24);
 float3 lit=result*lerp(float3(.47,.60,.78),float3(1,1,1),shadow);
 lit*=.90+.18*saturate(.45+dot(surfaceNormal-n,moonDir)*2);
 lit+=min(localLight,float3(1.04,.68,.79))*(.34+result*.48);
 return half4(lit+specular*lerp(.62,1,shadow)+emission,1);
}
ENDHLSL
}
UsePass "Universal Render Pipeline/Lit/ShadowCaster"
} }
