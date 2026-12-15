Shader "CloudSocial/Kingdom"
{
 Properties { _MainTex("District",2D)="white" {} }
 SubShader
 {
  Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
  Cull Off
  Pass
  {
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_instancing
   #pragma multi_compile_local _ BANK COACH
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   struct V { float3 p:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct O { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 normal:TEXCOORD1; float4 color:TEXCOORD2; float3 world:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
   O Vert(V v)
   {
    O o=(O)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.world=TransformObjectToWorld(v.p);
    o.normal=TransformObjectToWorldNormal(v.n);
    o.pos=TransformWorldToHClip(o.world);
    o.uv=v.uv;
    o.color=v.color;
    return o;
   }
   half4 Frag(O i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 n=normalize(i.normal);
    float3 sun=normalize(float3(-.5,.7,-.35));
    float3 view=GetWorldSpaceNormalizeViewDir(i.world);
    float3 col;
    #if defined(BANK)
     float rim=pow(1-saturate(dot(n,view)),3);
     float lit=smoothstep(-.65,1,dot(n,sun)*.55+i.color.r*.95-.32);
     col=lerp(float3(.38,.34,.64),float3(1,.905,.88),lit);
     col+=float3(.12,.12,.14)*rim+.08*i.color.g;
    #elif defined(COACH)
     col=i.color.rgb*(.72+.38*saturate(dot(n,sun)))+i.color.a*float3(.6,.36,.06);
    #else
     float4 tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
     clip(tex.a-.43);
     col=tex.rgb;
     float pulse=.5+.5*sin(_Time.y*2.2+floor(i.uv.x*48)*42.3);
     col+=float3(.23,.12,.025)*pulse*saturate((col.r-.78)*5)*saturate((col.g-col.b)*4);
    #endif
    float haze=saturate((distance(i.world,GetCameraPositionWS())-120)*.00075);
    return half4(lerp(col,float3(.70,.70,.96),haze),1);
   }
   ENDHLSL
  }
 }
}
