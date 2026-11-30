Shader "Candy Tropical/Meteor Rock (Blender v2)"
{
 // The approved v2 meteor rock: crust colour and crack glow baked in Blender (bake_v2_rocks.py).
 // Lit by one fixed light plus the orange heat of its own cracks, like the rock's glow light in the v2 scene.
 Properties {_ColorTex("Crust colour",2D)="gray"{} _GlowTex("Crack glow",2D)="black"{} _GlowScale("Glow scale (from the bake)",Float)=1 _GlowBoost("Glow boost",Float)=1 _CrustLift("Crust brightness",Float)=3}
 SubShader {Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass {HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 TEXTURE2D(_ColorTex);SAMPLER(sampler_ColorTex);TEXTURE2D(_GlowTex);SAMPLER(sampler_GlowTex);
 float _GlowScale,_GlowBoost,_CrustLift;
 struct A {float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct V {float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;float3 normal:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
 V vert(A i){V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.positionCS=TransformObjectToHClip(i.positionOS.xyz);o.uv=i.uv;o.normal=TransformObjectToWorldNormal(i.normalOS);return o;}
 half4 frag(V i):SV_Target{UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
  float3 crust=SAMPLE_TEXTURE2D(_ColorTex,sampler_ColorTex,i.uv).rgb;
  float3 glow=SAMPLE_TEXTURE2D(_GlowTex,sampler_GlowTex,i.uv).rgb*_GlowScale*_GlowBoost;
  float3 n=normalize(i.normal);
  float light=.18+.7*saturate(dot(n,normalize(float3(-.3,.8,-.5))));
  // The cracks light the crust around them orange.
  // The baked crust is very dark (it is lit by the meteor glow light in Blender), so it is lifted a little.
  float3 lit=crust*_CrustLift*(light+float3(.9,.32,.08)*.35);
  // Soft roll-off so very hot cracks stay orange-red instead of clipping to flat white.
  glow=1-exp(-glow);
  return half4(lit+glow*1.3,1);}
 ENDHLSL }
 }
}
