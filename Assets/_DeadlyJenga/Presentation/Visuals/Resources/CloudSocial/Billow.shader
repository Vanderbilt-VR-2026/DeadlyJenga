Shader "CloudSocial/Billow"
{
 Properties { _MainTex("Cumulus",2D)="white" {} }
 SubShader
 {
  Tags { "RenderType"="Transparent" "Queue"="Transparent-50" }
  Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
  Pass
  {
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   struct V { float3 p:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct O { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   O Vert(V v)
   {
    O o=(O)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=TransformObjectToHClip(v.p);
    o.uv=v.uv;
    return o;
   }
   half4 Frag(O i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    half4 puff=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
    puff.rgb=lerp(puff.rgb,half3(.73,.72,.98),.14);
    return puff;
   }
   ENDHLSL
  }
 }
}
