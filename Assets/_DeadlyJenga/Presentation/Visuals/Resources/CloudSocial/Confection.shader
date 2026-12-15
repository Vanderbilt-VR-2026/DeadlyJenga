Shader "CloudSocial/Confection"
{
 Properties { _SkyTex("Apricot sky",2D)="white" {} }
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
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   float4 _ReadingLight;
   TEXTURE2D(_SkyTex); SAMPLER(sampler_SkyTex);
   struct Input { float3 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 finish:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Output { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float4 tint:COLOR; float2 finish:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
   Output Vert(Input i)
   {
    Output o=(Output)0;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.world=TransformObjectToWorld(i.p);
    o.pos=TransformWorldToHClip(o.world);
    o.normal=TransformObjectToWorldNormal(i.n);
    o.finish=i.finish;
    o.tint=float4(SRGBToLinear(i.c.rgb),i.c.a);
    return o;
   }
   float hash31(float3 p)
   {
    p=frac(p*.1031);
    p+=dot(p,p.yzx+33.33);
    return frac((p.x+p.y)*p.z);
   }
   float clouds(float3 p)
   {
    float3 q=floor(p),t=frac(p);
    t=t*t*(3-2*t);
    float3 x=float3(1,0,0),y=x.zxy,z=x.yzx;
    return lerp(lerp(lerp(hash31(q),hash31(q+x),t.x),lerp(hash31(q+y),hash31(q+x+y),t.x),t.y),
                lerp(lerp(hash31(q+z),hash31(q+x+z),t.x),lerp(hash31(q+y+z),hash31(q+x+y+z),t.x),t.y),t.z);
   }
   half4 Frag(Output i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 V=GetWorldSpaceNormalizeViewDir(i.world);
    float3 face=normalize(cross(ddy(i.world),ddx(i.world)));
    float3 N=normalize(i.normal);
    if(dot(N,face)<0)face=-face;
    N=normalize(lerp(N,face,1-smoothstep(.46,.84,dot(N,face))));
    if(dot(N,V)<0)N=-N;
    float dist=distance(i.world,GetCameraPositionWS());
    float finish=round(i.finish.y);
    float3 base=i.tint.rgb;
    if(finish==8)
    {
     float3 q=i.world*.44;
     float billow=.55*clouds(q)+.30*clouds(q*2.6)+.15*clouds(q*6);
     float light=saturate(.39+.38*dot(N,float3(-.55,.74,-.35))+.68*(billow-.5)+.012*clamp(i.world.y,-12,12));
     float3 mist=lerp(float3(.34,.28,.58),float3(.84,.79,1),smoothstep(.02,.65,light));
     mist=lerp(mist,float3(1,.985,.94),smoothstep(.52,.95,light));
     return half4(lerp(mist,float3(.69,.65,.94),smoothstep(150,470,dist)*.7),1);
    }
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
    float3 L=sun.direction;
    float nl=saturate(dot(N,L));
    float gloss=i.tint.a;
    float contact=1-.68*smoothstep(.025,.99,i.finish.x);
    float3 bounce=lerp(float3(.29,.14,.19),float3(.43,.54,.74),saturate(N.y*.5+.5));
    float3 key=sun.color*sun.shadowAttenuation;
    float3 color=base*(bounce*contact+key*nl*.78*lerp(.58,1,contact));
    float edge=pow(1-saturate(dot(N,V)),4);
    float spec=pow(saturate(dot(N,normalize(V+L))),lerp(18,210,gloss));
    float3 R=reflect(-V,N);
    float3 env=lerp(float3(.31,.12,.10),float3(.42,.63,.92),smoothstep(-.2,.45,R.y));
    if(finish==1 || finish==2 || finish==4 || finish==5)
    {
     float2 uv=.5+float2(atan2(R.x,R.z+.000001)/(2*PI),asin(clamp(R.y,-1,1))/PI);
     env=SAMPLE_TEXTURE2D_LOD(_SkyTex,sampler_SkyTex,uv,finish==5?5:3).rgb;
     float band=smoothstep(.08,.18,R.y)*(1-smoothstep(.19,.38,R.y));
     if(finish==1)
     {
      float3 metal=base*(.26+1.35*env+band*.92)*lerp(.25,1,smoothstep(-.18,.11,R.y));
      color=.46*color+metal*contact;
     }
     if(finish==4)color=lerp(color,env*.8*contact,.24+.46*edge);
     if(finish==2)color+=base*(.78+.32*saturate(R.y+.5))+.17*env;
     if(finish==5)color+=env*(.055+.27*edge);
    }
    if(finish==3)color+=base*1.75;
    if(finish==7)color+=base*.27;
    color+=key*spec*gloss*.76+env*edge*gloss*.48*contact;
    if(N.y>.7 && finish==0 && i.world.y>1.9 && i.world.y<3.1)
    {
     float2 tile=i.world.xz*1.25;
     float2 rim=abs(frac(tile)-.5);
     float seamDistance=max(rim.x,rim.y);
     float width=max(fwidth(seamDistance),.001);
     float joint=smoothstep(.49-width,.49+width,seamDistance)*(1-smoothstep(.03,.13,width));
     color*=1-.21*joint+.05*(hash31(float3(floor(tile),0))-.5);
     color+=env*(.022+.13*edge)*gloss*contact;
    }
    float3 lamp=_ReadingLight.xyz-i.world;
    color+=_ReadingLight.w*float3(1,.53,.12)*base*max(0,1-dot(lamp,lamp)*.17);
    if(dist<34)
    {
     float grain=hash31(floor(i.world*85));
     float crumb=finish==6 ? (clouds(i.world*18)-.5)*.36 : 0;
     color*=1+(crumb+(grain-.5)*.065)*(1-smoothstep(6,34,dist));
    }
    color=color/(1+.13*color);
    color=lerp(color,float3(.56,.73,.94),min(.83,1-exp(-.0000025*dist*dist)));
    return half4(color,1);
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 }
}
