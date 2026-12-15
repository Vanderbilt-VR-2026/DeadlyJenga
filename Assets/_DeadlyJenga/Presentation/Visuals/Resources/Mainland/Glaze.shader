Shader "Mainland/Glaze"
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
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   struct Input { float3 p:POSITION; float4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Output { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 tint:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
   Output Vert(Input i)
   {
    Output o=(Output)0;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.world=TransformObjectToWorld(i.p);
    o.pos=TransformWorldToHClip(o.world);
    o.tint=SRGBToLinear(i.c.rgb);
    return o;
   }
   half4 Frag(Output i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 V=GetCameraPositionWS()-i.world;
    float3 N=normalize(cross(ddy(i.world),ddx(i.world)));
    N=dot(N,V)<0?-N:N;
    float3 L=normalize(float3(.45,.86,-.33));
    float3 light=float3(.58,.53,.63)+.16*N.y+float3(.62,.57,.44)*saturate(dot(N,L));
    float shine=pow(saturate(dot(normalize(L+normalize(V)),N)),32)*.09;
    float haze=smoothstep(40,520,length(V))*.68;
    return half4(lerp(i.tint*light+shine,float3(.63,.79,.95),haze),1);
   }
   ENDHLSL
  }
 }
}
