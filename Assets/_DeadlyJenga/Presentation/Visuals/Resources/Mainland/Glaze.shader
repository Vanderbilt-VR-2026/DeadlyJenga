Shader "Mainland/Glaze"
{
 Properties
 {
  _SkyTex ("Apricot daylight",2D)="white"{}
  _Courts ("Floor light",2D)="black"{}
  _Bounce ("Room light",3D)=""{}
  _Finish ("Surface patterns",2D)="gray"{}
  _FloorEnd ("Floor limit",Float)=0
  _FirstFloor ("First floor",Float)=-1
 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
  Pass
  {
   Tags { "LightMode"="UniversalForward" }
   Cull Off
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_instancing
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
   #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_SkyTex); SAMPLER(sampler_SkyTex);
   TEXTURE2D(_Courts); SAMPLER(sampler_Courts);
   TEXTURE3D(_Bounce); SAMPLER(sampler_Bounce);
   TEXTURE2D(_Finish); SAMPLER(sampler_Finish);
   CBUFFER_START(UnityPerMaterial)
    float _FirstFloor;
    float _FloorEnd;
   CBUFFER_END
   struct Input { float3 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 light:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Output { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float4 tint:COLOR; float3 n:TEXCOORD1; float4 finish:TEXCOORD2; float3 local:TEXCOORD3; nointerpolation float decor:TEXCOORD4; UNITY_VERTEX_OUTPUT_STEREO };
   Output Vert(Input i)
   {
    Output o=(Output)0;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.local=i.p;
    o.decor=i.light.y;
    o.world=TransformObjectToWorld(i.p);
    o.pos=TransformWorldToHClip(o.world);
    o.tint=float4(SRGBToLinear(i.c.rgb),i.c.a);
    o.n=_FirstFloor<0?float3(0,0,0):mul((float3x3)unity_ObjectToWorld,i.n);
    float3 rgb=i.c.rgb*255;
    float gold=all(abs(rgb-float3(249,181,64))<1.5);
    float lamp=all(abs(rgb-float3(255,246,175))<1.5);
    float window=all(abs(rgb-float3(99,174,192))<1.5);
    o.finish=float4(gold,lamp,i.light.x,window);
    return o;
   }
   float3 Sky(float3 r,float blur)
   {
    float2 uv=.5+float2(atan2(r.x,r.z+1e-6)/(2*PI),asin(clamp(r.y,-1,1))/PI);
    return SAMPLE_TEXTURE2D_LOD(_SkyTex,sampler_SkyTex,uv,blur).rgb;
   }
   float Joint(float2 uv,float width)
   {
    float2 edge=abs(frac(uv+.5)-.5);
    float2 aa=max(fwidth(uv),.0001);
    float2 seamMask=saturate((width-edge)/aa+.5)*saturate(2*width/aa);
    return max(seamMask.x,seamMask.y);
   }
   float Ink(float d,float width,float aa)
   {
    return 1-smoothstep(width,width+aa,abs(d));
   }

   float3 Weave(float2 p,float style,float3 wool,float aa)
   {
    float x=abs(p.x);
    float2 q=float2(x,frac(p.y*.84+.5)-.5);
    float filigree;
    if(style<1)
     filigree=abs(length(q-float2(.45,0))-.39);
    else if(style<2)
     filigree=abs(q.x+abs(q.y)*.78-.74);
    else if(style<3)
     filigree=abs(x-.58-.14*cos(q.y*2*PI));
    else
     filigree=abs(max(x-.48,abs(q.y)*.78)-.32);
    float braid=Ink(x-.98,.012,aa)+Ink(x-.92,.006,aa)+Ink(x-1.25,.013,aa);
    float dotwork=Ink(length(float2(x-.97,frac(p.y*5)*.2-.1)),.026,aa);
    float motif=Ink(filigree,.012,aa)+.36*Ink(filigree-.048,.008,aa);
    return lerp(wool*(.92+.15*step(x,.94)),float3(.98,.52,.15),
        saturate(.64*braid+.9*dotwork+.36*motif)*saturate(.062/aa));
   }

   float3 Mural(float2 p,float seed)
   {
    float y=frac(p.y/4.8);
    float3 upper=lerp(float3(.018,.04,.18),float3(.015,.22,.30),frac(seed*.71));
    float3 horizon=lerp(float3(1,.23,.16),float3(1,.62,.23),frac(seed*.37));
    float3 paint=lerp(horizon,upper,smoothstep(.48,.86,y));
    float hill=.56+.052*sin(p.x*2.1+seed)+.024*cos(p.x*4.5);
    paint=lerp(paint,upper*1.35,1-smoothstep(hill,hill+.014,y));
    float2 stars=frac(p*float2(2.45,2.8))-.5;
    return paint+float3(1,.75,.37)*(1-smoothstep(.025,.081,length(stars)))*step(.7,y);
   }
   half4 Frag(Output i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 eye=GetCameraPositionWS()-i.world;
    float dist=length(eye);
    float3 V=SafeNormalize(eye);
    float3 face=SafeNormalize(cross(ddy(i.world),ddx(i.world)));
    float3 N=dot(i.n,i.n)>.05?normalize(i.n):face;
    if(max(abs(face.x),max(abs(face.y),abs(face.z)))>.99999)N=face;
    N=dot(N,V)<0?-N:N;
    float3 R=reflect(-V,N);
    float grazing=pow(1-saturate(dot(N,V)),4);
    float3 base=i.tint.rgb;
    float gold=i.finish.x;
    float3 localN=mul(N,(float3x3)unity_ObjectToWorld);
    float2 uv=abs(localN.y)>.65?i.local.xz:(abs(localN.x)>.65?i.local.zy:i.local.xy);
    float4 grain=SAMPLE_TEXTURE2D(_Finish,sampler_Finish,uv*.68)-.5;
    float floorId=max(0,floor((i.local.y+.14)/4.8));
    float h=i.local.y-4.8*floorId;
    float id=_FirstFloor+floorId;
    float shade=1, bulb=i.finish.z*.45, room=0, carpet=0;
    float2 pool=0;
    if(_FirstFloor>=0 && id<_FloorEnd)
    {
     float3 p=float3(i.local.xz,h)+localN.xzy*.34;
     room=(1-smoothstep(9.4,12.8,abs(p.x)))*(1-smoothstep(7.5,10.1,abs(p.y)));
     float3 coord=float3(p.xy/26+.5,(p.z+.3)/5.4);
     float3 offset=float3(fmod(id,8),fmod(floor(id/8),8),floor(id/64));
     float2 field=SAMPLE_TEXTURE3D_LOD(_Bounce,sampler_Bounce,(offset+clamp(coord,float3(.01,.01,.032),float3(.99,.99,.968)))/float3(8,8,3),0).rg;
     shade=1-.73*field.r*room;
     bulb+=field.g*room;
     float2 st=i.local.xz/32+.5;
     if(all(st>.005)&&all(st<.995))
     {
      pool=SAMPLE_TEXTURE2D_LOD(_Courts,sampler_Courts,(float2(fmod(id,16),floor(id/16))+st)/16,0).rg;
      shade*=1-.83*pool.r*(1-smoothstep(.025,.68,h));
      bulb+=pool.g*(.53-.42*sin(saturate(h/4.8)*PI));
     }
     float aa=max(.001,max(length(ddx(uv)),length(ddy(uv))));
     float style=fmod(id,4);
     if(i.decor==1)
     {
      carpet=1;
      base=Weave(i.local.xz,style,base,aa)*(1+.92*grain.b);
     }
     else if(i.decor==2)
     {
      base=Mural(i.local.xy,id);
      bulb+=.32;
     }
     else if(i.decor==3)
     {
      float u=uv.x;
      float rib=Ink(frac(u*1.5)-.5,.022,aa);
      float border=Ink(h-1.62,.027,aa)+Ink(h-1.71,.008,aa);
      base*=1-.115*rib;
      base=lerp(base,float3(.82,.44,.12),saturate(border)*.81);
     }
     else if(i.decor==4 && N.y<-.9)
     {
      float2 tile=frac(i.local.xz*.5)-.5;
      float frame=Ink(max(abs(tile.x),abs(tile.y))-.45,.008,aa*.5);
      base=lerp(base,float3(.79,.39,.095),frame*.48);
      base*=1-.23*smoothstep(.32,.5,max(abs(tile.x),abs(tile.y)));
     }
     else if(N.y>.94 && abs(h)<.16)
     {
      carpet=h>.016 && h<.11 && gold<.5;
      base*=1+lerp(.56*grain.g,.7*grain.b,carpet);
      if(carpet<.5)
      {
       float2 grid=i.local.xz/1.2;
       if(style==1 || style==3)grid=float2(grid.x+grid.y,grid.y-grid.x)*.7071;
       base*=1-.31*Joint(grid,.006);
       float2 diamond=abs(frac(grid+.5)-.5);
       base=lerp(base,float3(.08,.20,.19),.65*(1-smoothstep(.065,.065+aa,diamond.x+diamond.y)));
      }
     }
     else
     {
      float wood=base.r>base.g*1.35&&base.g>base.b*1.2&&gold<.5;
      base*=1+lerp(.15*grain.a,.36*grain.r,wood);
     }
    }
    else if(i.world.y<0)
    {
     base*=1+.5*grain.a;
     if(i.world.y>-.032 && i.world.y<-.024)base*=1-.32*Joint(uv*1.2,.009);
    }
    Light key=GetMainLight(TransformWorldToShadowCoord(i.world));
    float visibility=lerp(key.shadowAttenuation,1,GetMainLightShadowFade(i.world));
    float direct=saturate(dot(N,key.direction))*visibility;
    float3 fill=lerp(float3(.27,.16,.13),float3(.49,.64,.88),N.y*.5+.5);
    fill=lerp(fill,float3(.64,.51,.40),room*.55);
    float3 bounce=bulb*float3(1.56,.93,.46);
    float3 result=base*(fill+bounce+direct*float3(1.18,.93,.66));
    float rim=pow(saturate(dot(N,normalize(float3(.48,.7,-.62)))),5);
    float softbox=pow(saturate(dot(R,normalize(float3(-.35,.85,.32)))),32);
    result+=room*(base*rim*.33+float3(1,.8,.55)*softbox*.34*(1-.96*carpet));
    float3 env=Sky(R,lerp(5,2.8,gold));
    env=lerp(float3(.23,.105,.046),env,smoothstep(-.15,.3,R.y));
    env=lerp(env,float3(.75,.46,.24)*(.23+bulb),room*.75);
    float shine=pow(saturate(dot(R,key.direction)),86)*visibility*1.3;
    float band=pow(saturate(dot(R,normalize(float3(-.6,.64,.45)))),22);
    float edge=pow(saturate(1-abs(R.y-.4)),14);
    float glint=pow(saturate(1-abs(R.y+.19)),22);
    float3 metal=(.19+env*1.55+shine+band+softbox+.63*direct+bounce+edge*1.9+glint*1.25)*float3(1,.54,.094);
    result=lerp(result+(1-.88*carpet)*(shine*.32+band*.09+env*(.043+.24*grazing)),metal,gold);
    result*=shade*lerp(i.tint.a,1,.27);
    if(i.finish.w>.5)
    {
     float2 bay=float2(i.local.x+i.local.z,i.local.y)/float2(2.5,4.8);
     float2 pane=frac(bay);
     float seed=frac(sin(dot(floor(bay)+floor(unity_ObjectToWorld._m03),float2(42.17,13.71)))*1253);
     float3 viewer=mul(V,(float3x3)unity_ObjectToWorld);
     float2 slide=float2(abs(localN.z)>.5?viewer.x:viewer.z,viewer.y);
     float2 back=frac(bay-slide*float2(.6,.31));
     float3 glassRoom=lerp(float3(.034,.103,.13),float3(.39,.195,.085),seed);
     glassRoom*=.45+.85*smoothstep(.05,.82,back.y);
     float shelf=step(.24,back.y)*step(back.y,.56)*step(.18,back.x)*step(back.x,.82);
     glassRoom*=1-shelf*(.44+.34*step(.5,frac(back.x*7)));
     float lightBox=length((back-float2(.5,.73))*float2(.82,2.35));
     glassRoom+=float3(1,.65,.24)*(1-smoothstep(.035,.185,lightBox))*(.65+seed);
     glassRoom*=.5+.5*smoothstep(.04,.19,min(pane.x,1-pane.x));
     float slats=step(.7+.2*seed,pane.y)*smoothstep(.1,.9,frac(bay.y*24));
     result=lerp(glassRoom,Sky(R,3),.23+.39*grazing)+slats*.1;
     result*=1-.58*Joint(bay,.016);
    }
    result=lerp(result,float3(6.5,4.2,1.63),i.finish.y);
    float haze=smoothstep(24,410,dist)*.65;
    return half4(lerp(result,float3(.58,.72,.88),haze),1);
   }
   ENDHLSL
  }
  Pass
  {
   Name "ShadowCaster"
   Tags { "LightMode"="ShadowCaster" }
   ColorMask 0
   ZWrite On
   Cull Off
   HLSLPROGRAM
   #pragma vertex Cast
   #pragma fragment Depth
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   float3 _LightDirection;
   float4 Cast(float3 p:POSITION,float3 n:NORMAL):SV_POSITION
   {
    float3 world=TransformObjectToWorld(p);
    float3 N=SafeNormalize(mul((float3x3)unity_ObjectToWorld,n));
    float4 clipPos=TransformWorldToHClip(ApplyShadowBias(world,N,_LightDirection));
    return ApplyShadowClamping(clipPos);
   }
   half4 Depth():SV_Target { return 0; }
   ENDHLSL
  }
 }
}
