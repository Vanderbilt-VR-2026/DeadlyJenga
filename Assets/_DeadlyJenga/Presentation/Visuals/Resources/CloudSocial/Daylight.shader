Shader "CloudSocial/Daylight"
{
 Properties { _SkyTex ("Apricot sky", 2D) = "white" {} }
 SubShader
 {
  Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
  Cull Off ZWrite Off
  Pass
  {
   HLSLPROGRAM
   #pragma multi_compile_instancing
   #pragma target 3.0
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURE2D(_SkyTex);
   SAMPLER(sampler_SkyTex);
   struct V { float3 p:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct O { float4 p:SV_POSITION; float3 d:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   O Vert(V v)
   {
    O o=(O)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.p=TransformObjectToHClip(v.p);o.d=v.p;return o;
   }
   half4 Frag(O o):SV_Target
   {
    float3 d=normalize(o.d);
    float longitude=atan2(d.x,abs(d.x)+abs(d.z)<1e-7 ? 1.0 : d.z);
    float2 uv=0.5+float2(longitude/(2*PI),asin(clamp(d.y,-1.0,1.0))/PI);
    // Keep the panorama wrap from selecting a blurry mip along the seam.
    float2 gx=ddx(uv), gy=ddy(uv);
    gx.x-=round(gx.x);
    gy.x-=round(gy.x);
    return half4(SAMPLE_TEXTURE2D_GRAD(_SkyTex,sampler_SkyTex,uv,gx,gy).rgb,1);
   }
   ENDHLSL
  }
 }
}
