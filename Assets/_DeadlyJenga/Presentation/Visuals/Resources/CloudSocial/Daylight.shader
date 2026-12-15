Shader "CloudSocial/Daylight"
{
 SubShader
 {
  Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
  Cull Off ZWrite Off
  Pass
  {
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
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
    float light=saturate(dot(d,normalize(float3(-.5,.7,-.35))));
    float3 c=lerp(float3(1,.82,.81),float3(.15,.6,1),smoothstep(-.12,.32,d.y));
    c=lerp(c,float3(.036,.21,.75),smoothstep(.25,1,d.y));
    c=lerp(c,float3(.29,.54,.91),smoothstep(.04,.68,-d.y));
    return half4(c+float3(1,.76,.55)*(pow(light,22)*.55+pow(light,1500)*4),1);
   }
   ENDHLSL
  }
 }
}
