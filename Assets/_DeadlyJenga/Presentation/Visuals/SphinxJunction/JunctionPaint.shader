Shader "DeadlyJenga/Sphinx Junction/Painted masonry"
{
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
 Pass {
 Tags { "LightMode"="UniversalForward" }
 // Blender draws both sides; some exported pieces face inward, so draw both sides here too
 Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
 #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 #include "JunctionLook.hlsl"
 struct Input {float4 p:POSITION; float3 n:NORMAL; float4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct Vary {float4 pos:SV_POSITION; float3 w:TEXCOORD0; float3 n:TEXCOORD1; float3 c:COLOR; float3 local:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO};
 Vary vert(Input i) {Vary o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.w=TransformObjectToWorld(i.p.xyz); o.pos=TransformWorldToHClip(o.w); o.n=TransformObjectToWorldNormal(i.n); o.c=i.c.rgb; o.local=i.p.xyz; return o;}
 float hash31(float3 p) { return frac(sin(dot(p,float3(127.1,311.7,74.7)))*43758.5453); }
 float grain(float3 p) {
 float3 c=floor(p),f=frac(p); f=f*f*(3-2*f);
 return lerp(lerp(lerp(hash31(c),hash31(c+float3(1,0,0)),f.x),lerp(hash31(c+float3(0,1,0)),hash31(c+float3(1,1,0)),f.x),f.y),
             lerp(lerp(hash31(c+float3(0,0,1)),hash31(c+float3(1,0,1)),f.x),lerp(hash31(c+float3(0,1,1)),hash31(c+1),f.x),f.y),f.z);
 }
 float4 frag(Vary i,bool front:SV_IsFrontFace):SV_Target {
 // vertex colours are the Blender material colours, stored as sRGB bytes
 float3 albedo=SRGBToLinear(i.c)*(.97+.06*grain(i.local*6.3));
 float luminous=step(.97,i.c.r)*step(.84,i.c.g);   // flames and lit glass
 float3 light=JunctionLight(albedo,normalize(i.n)*(front?1:-1),i.w)+albedo*luminous*2.5;
 return float4(JunctionAgx(light),1);
 }
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
}
