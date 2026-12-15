Shader "Mainland/Windows"
{
 Properties { _SkyTex ("Apricot daylight", 2D) = "white" {} }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
  Pass
  {
   Tags { "LightMode"="UniversalForward" }
   Cull Off
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_SkyTex);
   SAMPLER(sampler_SkyTex);
   struct Input { float3 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 light:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Output { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float4 tint:COLOR; float3 n:TEXCOORD1; float4 finish:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
   Output Vert(Input i)
   {
    Output o=(Output)0;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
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
    float3 reflected=Sky(float3(R.x,max(.025,R.y),R.z),2);
    float sheen=pow(saturate(dot(R,normalize(float3(.46,.81,-.38)))),96);
    return half4(float3(.05,.27,.31)+.62*reflected+sheen,.135+.35*grazing);
   }
   ENDHLSL
  }
 }
}
