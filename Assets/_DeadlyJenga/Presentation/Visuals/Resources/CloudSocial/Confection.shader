Shader "CloudSocial/Confection"
{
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
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   float4 _ReadingLight;
   struct Input { float3 p:POSITION; float3 n:NORMAL; float4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Output { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float4 tint:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
   Output Vert(Input i)
   {
    Output o=(Output)0;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.world=TransformObjectToWorld(i.p);
    o.pos=TransformWorldToHClip(o.world);
    o.normal=TransformObjectToWorldNormal(i.n);
    o.tint=float4(SRGBToLinear(i.c.rgb),i.c.a);
    return o;
   }
   half4 Frag(Output i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 V=GetWorldSpaceNormalizeViewDir(i.world);
    float3 face=normalize(cross(ddy(i.world),ddx(i.world)));
    float3 N=normalize(lerp(i.normal,face,1-smoothstep(.42,.82,abs(dot(i.normal,face)))));
    if(dot(N,V)<0)N=-N;
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
    float3 L=sun.direction;
    float nl=saturate(dot(N,L));
    float gloss=i.tint.a;
    float3 base=i.tint.rgb;
    float3 bounce=lerp(float3(.30,.16,.24),float3(.41,.54,.72),saturate(N.y*.5+.5));
    float3 color=base*(bounce+sun.color*nl*sun.shadowAttenuation*.76);
    float edge=pow(1-saturate(dot(N,V)),4);
    float spec=pow(saturate(dot(N,normalize(V+L))),lerp(12,158,gloss));
    color+=sun.color*spec*gloss*sun.shadowAttenuation*.52+float3(.64,.87,1)*edge*gloss*.34;
    float dist=distance(i.world,GetCameraPositionWS());
    float3 lamp=_ReadingLight.xyz-i.world;
    color+=_ReadingLight.w*float3(1,.53,.12)*base*max(0,1-dot(lamp,lamp)*.17);
    float3 R=reflect(-V,N);
    float strip=smoothstep(.79,.98,R.y*.65+R.z*.72);
    color+=float3(.21,.27,.34)*strip*gloss*gloss;
    float grain=frac(52.982*frac(dot(floor(i.world*115),float3(.06711,.00584,.037))));
    color*=1+(grain-.5)*.085*saturate(1-dist*.055);
    color=color/(1+.16*color);
    color=lerp(color,float3(.56,.73,.94),min(.83,1-exp(-.0000025*dist*dist)));
    return half4(color,1);
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 }
}
