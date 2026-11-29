Shader "DeadlyJenga/Sphinx Junction/Canyon sunset" {
 Properties { _MainTex ("Panorama",2D)="white"{} }
 SubShader { Tags {"Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"} Cull Off ZWrite Off Pass {
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "JunctionLook.hlsl"
 TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
 struct A {float4 p:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID};struct V {float4 p:SV_POSITION;float3 d:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
 V vert(A i){V o; UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.p=TransformObjectToHClip(i.p.xyz);o.d=i.p.xyz;return o;}
 half4 frag(V i):SV_Target
 {
  // In Blender the panorama is painted on a 235 m sphere around the map centre. Find where this
  // view ray meets that sphere and read the same spot of the image (its UVs repeat 3.7 times around).
  float3 eye=JunctionToBlender(mul(_JunctionWorldToMap,float4(_WorldSpaceCameraPos,1)).xyz);
  float3 m=mul((float3x3)_JunctionWorldToMap,normalize(i.d));
  float3 d=normalize(float3(m.x*1.103,m.z,m.y*1.142));
  float b=dot(eye,d), c=dot(eye,eye)-235.0*235.0;
  float3 p=eye+d*(-b+sqrt(max(b*b-c,0)));
  float azimuth=atan2(p.y,p.x)*57.29578, elevation=asin(clamp(p.z/235.0,-1,1));
  float2 uv=float2(1.2864-.010297*azimuth,.5+atan(3.6*tan(elevation))*.3183099);
  float3 sky=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,uv,0).rgb*1.18;
  return half4(JunctionAgx(sky),1);
 }
 ENDHLSL
 }}}
