Shader "DeadlyJenga/Sphinx Junction/Painted masonry"
{
 Properties { [HideInInspector] _JunctionPorchProbe("Local porch light", Vector) = (0,0,0,0) }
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
 #pragma multi_compile_local _ _JUNCTION_PORCH_LIGHT
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
 #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 #include "JunctionLook.hlsl"
 struct Input {float4 p:POSITION; float3 n:NORMAL; float4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID};
 CBUFFER_START(UnityPerMaterial)
 float4 _JunctionPorchProbe;
 CBUFFER_END
 struct Vary {float4 pos:SV_POSITION; float3 w:TEXCOORD0; float3 n:TEXCOORD1; float3 c:COLOR; float3 local:TEXCOORD2;
 #if defined(_JUNCTION_PORCH_LIGHT)
 float3 toPorchLight:TEXCOORD3;
 #endif
 UNITY_VERTEX_OUTPUT_STEREO};
 Vary vert(Input i) {Vary o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.w=TransformObjectToWorld(i.p.xyz); o.pos=TransformWorldToHClip(o.w); o.n=TransformObjectToWorldNormal(i.n); o.c=i.c.rgb; o.local=i.p.xyz;
 #if defined(_JUNCTION_PORCH_LIGHT)
 o.toPorchLight = TransformObjectToWorld(_JunctionPorchProbe.xyz) - o.w;
 #endif
 return o;}
 float hash31(float3 p) { return frac(sin(dot(p,float3(127.1,311.7,74.7)))*43758.5453); }
 float grain(float3 p) {
 float3 c=floor(p),f=frac(p); f=f*f*(3-2*f);
 return lerp(lerp(lerp(hash31(c),hash31(c+float3(1,0,0)),f.x),lerp(hash31(c+float3(0,1,0)),hash31(c+float3(1,1,0)),f.x),f.y),
             lerp(lerp(hash31(c+float3(0,0,1)),hash31(c+float3(1,0,1)),f.x),lerp(hash31(c+float3(0,1,1)),hash31(c+1),f.x),f.y),f.z);
 }
 // The Blender materials that glow, found by their exact colour: emission colour x strength.
 float3 Glow(float3 c,float3 key,float3 emission){return all(abs(c*255-key)<1.5)?emission:0;}
 float3 JunctionGlow(float3 c)
 {
 return Glow(c,float3(255,205,102),float3(5,3.05,.65))     // amber flame
 +Glow(c,float3(255,191,89),float3(4,2.08,.4))              // amber lantern glass
 +Glow(c,float3(255,223,115),float3(1.65,1.22,.28))         // gilded finish
 +Glow(c,float3(255,194,122),float3(6,2.28,.36))            // west lamp glass
 +Glow(c,float3(255,90,26),float3(12,.84,.12))              // glowing coals
 +Glow(c,float3(242,181,60),float3(.4,.17,.012))            // heaped gold
 +Glow(c,float3(54,183,176),float3(.018,.38,.32))           // sun-pool water
 +Glow(c,float3(242,214,168),float3(.95,.51,.27))           // warm interiors seen through storefront glass
 +Glow(c,float3(239,230,208),float3(.6,.41,.21));           // candle wax
 }
 float4 frag(Vary i,bool front:SV_IsFrontFace):SV_Target {
 // vertex colours are the Blender material colours, stored as sRGB bytes
 float3 albedo=SRGBToLinear(i.c)*(.97+.06*grain(i.local*6.3));
 float3 normal = normalize(i.n) * (front ? 1 : -1);
 float3 light = JunctionLight(albedo, normal, i.w) + JunctionGlow(i.c);
 #if defined(_JUNCTION_PORCH_LIGHT)
 // The general store owns this short-range spill, including when its body moves.
 float distanceSquared = dot(i.toPorchLight, i.toPorchLight);
 float facing = saturate(dot(normal, i.toPorchLight) * rsqrt(max(distanceSquared, .0001)));
 float falloff = saturate(1.0 - distanceSquared / 5.76);
 light += albedo * float3(1.0, .62, .28) * (.55 * facing * falloff * falloff / (distanceSquared + .35));
 #endif
 return float4(JunctionAgx(light),1);
 }
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
}
