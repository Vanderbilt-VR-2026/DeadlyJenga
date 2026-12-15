Shader "CloudSocial/Lamplight"
{
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
  Pass
  {
   Cull Off ZWrite Off Blend One One ColorMask RGB
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct Input { float3 pos:POSITION; float3 corner:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Output { float4 pos:SV_POSITION; float3 halo:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   Output Vert(Input v)
   {
    Output o=(Output)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 view=TransformWorldToView(TransformObjectToWorld(v.pos));
    float r=v.corner.z;
    float fade=(1-smoothstep(36,86,-view.z))*smoothstep(.6,2,-view.z);
    view.z+=r*.55;
    view.xy+=v.corner.xy*(2.3*r+.08);
    o.pos=mul(UNITY_MATRIX_P,float4(view,1));
    o.halo=float3(v.corner.xy,fade);
    return o;
   }
   half4 Frag(Output i):SV_Target
   {
    float2 uv=i.halo.xy;
    float r=dot(uv,uv);
    float heat=exp2(-r*6)*.24+exp2(-r*28)*.61;
    float flare=exp2(-abs(uv.y)*54-r*5)*.095;
    return half4(float3(1,.49,.115)*(heat+flare)*i.halo.z*saturate(1-r),0);
   }
   ENDHLSL
  }
 }
}
