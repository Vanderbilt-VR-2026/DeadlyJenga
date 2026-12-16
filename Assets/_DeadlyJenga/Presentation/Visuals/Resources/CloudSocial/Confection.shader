Shader "CloudSocial/Confection"
{
 Properties
 {
  _SkyTex("Apricot sky",2D)="white" {}
  _Terrace("Street lighting",2D)="black" {}
  _Relief("Architectural lighting",2D)="black" {}
  _Panels("District reflections",2D)="black" {}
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
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   float4 _ReadingLight, _Icing;
   float _Street, _Piped, _Roamer;
   float4 _Walkers[6];
   float4 _Shop, _ShopAxis, _Shopper[10];
   float4 _Axles[3];
   TEXTURE2D(_SkyTex); SAMPLER(sampler_SkyTex);
   TEXTURE2D(_Terrace); SAMPLER(sampler_Terrace);
   TEXTURE2D(_Relief); SAMPLER(sampler_Relief);
   TEXTURE2D(_Panels); SAMPLER(sampler_Panels);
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
   float3 district(float3 r,float3 p,float blur)
   {
    float2 uv=.5+float2(atan2(r.x,r.z+.00001)/(2*PI),asin(clamp(r.y,-1,1))/PI);
    float3 sky=SAMPLE_TEXTURE2D_LOD(_SkyTex,sampler_SkyTex,uv,blur+2).rgb;
    float k=p.x<-53?4:(p.x>37?(p.z>10?2:3):(p.z>42?5:(p.z<-43?1:(p.z<-18?7:(p.z>16?6:0)))));
    float2 cell=float2(fmod(k,2),floor(k*.5));
    float2 local=clamp(uv,float2(.008,.016),float2(.992,.984));
    float4 town=SAMPLE_TEXTURE2D_LOD(_Panels,sampler_Panels,(local+cell)*float2(.5,.25),blur);
    float facing=1-smoothstep(9,22,p.y);
    return lerp(sky,sky*(1-town.a)+town.rgb*.83,facing);
   }

   // 64 horizontal slices of baked occlusion, lantern spill and visibility toward the sun.
   float3 sliceLighting(float2 uv,float index)
   {
    float2 offset=float2(fmod(index,8),floor(index*.125));
    return SAMPLE_TEXTURE2D_LOD(_Relief,sampler_Relief,(offset+uv)*.125,0).rgb;
   }
   float3 architecturalLight(float3 p)
   {
    float layer=clamp(p.y*3-.5,0,62.999);
    float2 uv=clamp(.5+p.xz*.005,.001,.999);
    float3 samples=lerp(sliceLighting(uv,floor(layer)),sliceLighting(uv,floor(layer)+1),frac(layer));
    return samples*(1-smoothstep(19,21,p.y))*(1-smoothstep(96,99,max(abs(p.x),abs(p.z))));
   }
   // Broad ceiling disk plus a narrower pendant pool over the register.
   float3 counterLight(float3 p,float3 n,float3 v,float3 base,float gloss,float contact)
   {
    float2 x=_ShopAxis.xy,z=float2(-x.y,x.x);
    float2 rel=p.xz-_Shop.xy;
    float3 q=float3(dot(rel,x),p.y-2.62,dot(rel,z));
    float2 rim=_Shop.zw-abs(q.xz);
    float weight=smoothstep(-.12,.22,min(rim.x,rim.y))*(1-smoothstep(3.97,4.24,q.y));
    float3 normal=float3(dot(n.xz,x),n.y,dot(n.xz,z));
    float3 view=float3(dot(v.xz,x),v.y,dot(v.xz,z));
    float3 disk=float3(0,3.87,-.48)-q;
    float3 bar=float3(0,3.77,_Shop.w-2.32)-q;
    float3 l=disk*rsqrt(dot(disk,disk)+.18);
    float3 b=bar*rsqrt(dot(bar,bar)+.13);
    float fill=(.42+.72*saturate(dot(normal,l)))/(1+.115*dot(disk,disk));
    fill+=(.2+.62*saturate(dot(normal,b)))/(1+.24*dot(bar,bar));
    float3 reflection=reflect(-view,normal);
    float sparkle=pow(saturate(dot(reflection,l)),18)+.65*pow(saturate(dot(reflection,b)),24);
    float shelf=exp2(-4*abs(rim.x-.8))*saturate(normal.y+.4);
    float bounce=.35+.65*contact;
    float3 light=base*(float3(1,.77,.55)*(fill+.36*shelf)+float3(.085,.11,.17));
    return weight*bounce*(light+sparkle*gloss*float3(.49,.34,.22));
   }

   float3 temper(float3 c)
   {
    float3 bright=max(c-.68,0);
    return min(c,.68)+.32*bright/(bright+.32);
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
    float3 p=i.world;
    float gloss=i.tint.a;
    // The scroll mesh shares sugar trim and a cherry with the two biscuit colors.
    if(_Icing.a>0 && gloss<.4 && base.r>.31 && base.r<.53 && base.b<.05)
    {
     base=lerp(base,_Icing.rgb*(.57+1.32*base.r),.86);
     gloss=.74;
     finish=0;
    }
    float contact=1-.65*smoothstep(.025,.99,i.finish.x);
    float3 bake=SAMPLE_TEXTURE2D(_Terrace,sampler_Terrace,p.xz*.005+.5).rgb;
    float ground=(1-_ShopAxis.w-_Roamer)*(1-smoothstep(.18,.31,abs(p.y-2.71)))*smoothstep(.8,.98,N.y);
    float nearField=1-smoothstep(15,55,dist);
    float3 grainUV=p*2.6;
    float crumb=0;
    if(nearField>0)crumb=(clouds(grainUV)+.43*clouds(grainUV*6)-.715)*nearField;
    float tileShade=1;
    if(ground>.01 && finish!=1)
    {
     float cocoa=1-smoothstep(.18,.29,base.r);
     float2 tile=float2(p.x+p.z,p.z-p.x)*lerp(float2(.94,.94),float2(.78,1.56),cocoa);
     if(_Street<1.5)tile.x+=.5*fmod(abs(floor(tile.y)),2)*cocoa;
     float2 local=frac(tile)-.5;
     float2 side=abs(local);
     float seam=max(side.x,side.y);
     float aa=clamp(fwidth(seam),.003,.14);
     float fade=(1-smoothstep(.06,.14,aa))*(1-smoothstep(8,25,dist));
     float lineMask=smoothstep(.488-aa,.488+aa,seam)*fade;
     float slope=smoothstep(.435-aa,.48+aa,seam)*fade*.75;
     float2 bevel=sign(local)*step(side.yx,side);
     N=normalize(N+float3(bevel.x-bevel.y,0,bevel.x+bevel.y)*.22*slope*ground);
     float tone=hash31(float3(floor(tile),1))-.5;
     tileShade=1+ground*(tone*.113-.46*lineMask+.08*crumb);
     contact*=1-ground*.72*saturate(bake.r*1.75);
     [unroll] for(int j=0;j<3;j++)
     {
      float2 delta=p.xz-_Axles[j].xy;
      float2 axis=_Axles[j].zw;
      float2 along=float2(dot(delta,axis),dot(delta,axis.yx*float2(-1,1))*1.66);
      float amount=saturate(1-dot(along,along));
      contact*=1-.78*amount*amount*ground*step(.01,dot(axis,axis));
     }
     gloss=lerp(gloss,.69+.19*tone,ground);
     if(_Street>0 && dist<26)
     {
      float amount=ground*(1-smoothstep(12,25,dist));
      float2 corner=.5-side;
      if(_Street<1.5)
      {
       // One embossed panel per chocolate block, with a rolled inner lip.
       float bevelBand=smoothstep(.26-aa,.32+aa,seam)-smoothstep(.33-aa,.40+aa,seam);
       float inner=smoothstep(.27-aa,.33+aa,seam);
       float reliefTone=dot(bevel,float2(.95,.37))*bevelBand;
       tileShade*=1+amount*(.17*reliefTone+.16*inner-.085*bevelBand+.15*crumb);
       float2 axis=bevel*float2(.76,1.52);
       N=normalize(N-float3(axis.x-axis.y,0,axis.x+axis.y)*amount*bevelBand*.225);
       float groove=1-smoothstep(.008,.015+aa,abs(seam-.256));
       base*=1-.19*groove*amount;
      }
      else
      {
       // The promenade uses a square grid with enamel lozenges at shared corners.
       float2 keyCell=floor(tile+.5);
       float pick=hash31(float3(keyCell,5));
       float diamond=corner.x+corner.y;
       float border=1-smoothstep(.153-aa,.153+aa,diamond);
       float core=1-smoothstep(.111-aa,.111+aa,diamond);
       float dotCenter=1-smoothstep(.034-aa,.034+aa,length(corner));
       float3 enamel=lerp(float3(.023,.19,.18),float3(.28,.033,.048),step(.5,pick));
       float3 frame=float3(.97,.51,.082);
       float3 inlay=lerp(frame,enamel,core);
       float weight=amount*border*step(.62,pick);
       base=lerp(base,lerp(inlay,frame,dotCenter),weight);
       tileShade=lerp(tileShade*(1+amount*(.17*crumb+.16*tone)),1,weight);
       N=normalize(lerp(N,float3(0,1,0),weight));
       gloss=lerp(gloss,.87,weight);
      }
     }
    }
    if(finish==5)
    {
     float2 st=p.xz;
     float t=_Time.y*.47;
     float2 wave=sin(st*float2(1.7,2.3)+t+sin(st.yx*.78-t*.65));
     wave+=.45*sin(st.yx*5.8+wave*1.4+t*.83);
     N=normalize(N+float3(wave.x,0,wave.y)*.092);
     base*=float3(.72,.58,.57)*(1-.42*bake.b);
    }
    // Fine sugar pores and scored courses of biscuit along the building plinths.
    if(finish==6)
    {
     float2 block=float2(p.x+p.z,p.y*2.65);
     block.x+=.5*fmod(floor(block.y),2);
     float2 border=abs(frac(block)-.5);
     float joint=smoothstep(.46,.5,max(border.x,border.y));
     base*=1+crumb*.41-.24*joint*(1-abs(N.y))*nearField;
    }
    if(finish==0 && gloss<.6)base*=1+.115*crumb;
    float3 L=sun.direction;
    float nl=saturate(dot(N,L));
    float3 bounce=lerp(float3(.245,.132,.155),float3(.395,.47,.64),saturate(N.y*.5+.5));
    float visibility=min(sun.shadowAttenuation,1-ground*bake.g*.92);
    float3 relief=architecturalLight(p+N*.46);
    contact*=1-.48*smoothstep(.13,.83,relief.r);
    float occlusion=relief.b*(1-ground);
    visibility*=1-.70*occlusion;
    float3 key=sun.color*visibility;
    float3 color=base*tileShade*(bounce*contact+key*nl*.81*lerp(.46,1,contact));
    float edge=pow(1-saturate(dot(N,V)),4);
    float nh=saturate(dot(N,normalize(V+L)));
    float spec=pow(nh,lerp(18,200,gloss))+.2*pow(nh,22);
    float3 R=reflect(-V,N);
    float3 env=lerp(float3(.31,.12,.10),float3(.42,.63,.92),smoothstep(-.2,.45,R.y));
    if(finish==1 || finish==2 || finish==4 || finish==5 || ground>.1)
    {
     env=district(R,p,finish==4?1.15:(finish==1?2:3.7));
     if(finish==5)env=lerp(env,float3(.54,.32,.19),.28);
     float band=smoothstep(.04,.17,R.y)*(1-smoothstep(.18,.36,R.y));
     if(finish==1)
     {
      float3 metal=base*(.16+1.35*env+band*.82)*lerp(.35,1,smoothstep(-.38,.11,R.y));
      color=.34*color+metal*contact;
      color+=float3(1,.77,.36)*pow(saturate(dot(R,normalize(float3(-.8,.3,-.5)))),148)*2;
     }
     if(finish==4)color=lerp(color*float3(.62,.8,1),env*contact,.25+.42*edge);
     if(finish==2)
     {
      float flutes=sin((p.x+p.z+R.x*.13)*22)*.095;
      float2 pane=float2(p.x+p.z,p.y);
      if(_Shop.z>0)
      {
       float2 local=p.xz-_Shop.xy;
       pane.x=dot(local,_ShopAxis.xy)+.23*dot(V.xz,_ShopAxis.xy);
      }
      float fold=sin(pane.x*23+sin(pane.y*1.65)*.47);
      float slant=frac((pane.x+.54*pane.y+R.x*.29)*.69);
      float sheen=1-smoothstep(.035,.081,abs(slant-.45));
      color=base*(.43+.61*contact+flutes+.065*fold)+.28*env;
      color+=float3(1,.86,.62)*(.12*sheen+.16*edge);
     }
     if(finish==5)color+=env*(.081+.62*edge)+.045*spec;
     else color+=ground*env*(.018+.25*edge)*gloss*contact;
    }
    if(finish==3)color+=base*1.45;
    if(finish==7)color+=base*.29;
    color+=key*spec*gloss*.65+env*edge*gloss*.42*contact;
    // A fine sugar coat on the curved sweets, with a broad highlight at grazing angles.
    if(finish==0 && gloss>.51 && ground<.1 && nearField>0)
    {
     float frost=clouds(p*32);
     float glint=smoothstep(.79,.91,frost);
     float dissolve=1-smoothstep(2,9,dist);
     color+=glint*dissolve*(.12+edge)*visibility;
     color+=float3(.13,.075,.05)*(1-nl)*edge*contact;
     color*=1+(frost-.5)*dissolve*.115;
    }
    float3 lamp=_ReadingLight.xyz-i.world;
    color+=_ReadingLight.w*float3(1,.53,.12)*base*max(0,1-dot(lamp,lamp)*.17);
    float warmth=relief.g*(1-smoothstep(2.5,4.5,dist)*.15);
    color+=float3(1,.37,.085)*warmth*(.24+base*1.45)*contact;
    if(_Shop.z>0)
    {
     color+=counterLight(p,N,V,base,gloss,contact);
     if(_ShopAxis.w>0)
     {
      float sheen=pow(saturate(dot(R,normalize(float3(.35,.79,-.45)))),34);
      color+=float3(1,.84,.73)*(.055*edge+.27*sheen)*gloss+base*.075;
     }
     else if(ground>.4)
     {
      float4 feet=_Shopper[(int)_ShopAxis.z];
      float2 d=p.xz-feet.xy;
      float2 a=d-feet.zw,b=d+feet.zw;
      float under=exp2(-5.4*dot(d,d));
      float toe=exp2(-38*min(dot(a,a),dot(b,b)));
      color*=1-float3(.76,.83,.87)*(.51*under+.48*toe);
     }
    }
    if(ground>.1 && dist<22 && _Shop.z==0)
    {
     float4 shade=0;
     [unroll] for(int k=0;k<6;k+=3)
     {
      float4 x=p.x-_Walkers[k],z=p.z-_Walkers[k+1];
      float4 r=x*x+z*z;
      float4 soft=saturate(1-1.68*r);
      float4 tight=saturate(1-8.5*r);
      shade=max(shade,(.38*soft*soft+.45*tight*tight)*_Walkers[k+2]);
     }
     color*=1-ground*max(max(shade.x,shade.y),max(shade.z,shade.w))*float3(.82,.88,.95);
    }
    if(_Roamer>0)
    {
     float catchLight=pow(saturate(dot(R,float3(.36,.8,-.48))),24);
     color+=base*(.12+.12*saturate(N.y))+.15*edge*float3(1,.69,.42)+.27*catchLight*gloss;
    }
    color+=_Piped*(base*.26+float3(.086,.04,.01)*edge);
    color=temper(color);
    color=lerp(color,float3(.56,.73,.94),min(.83,1-exp(-.0000025*dist*dist)));
    return half4(color,1);
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 }
}
