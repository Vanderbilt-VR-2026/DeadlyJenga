Shader "DeadlyJenga/Sphinx Junction/Dry flowing sand" {
 Properties { _SandTex ("Baked sand colour",2D)="white"{}
  [NoScaleOffset] _DetailTex ("Close sand detail: RG tilt, B brightness",2D)="gray"{}
  _DetailScale ("Detail tiles per metre",Float)=1.9
  _DetailFade ("Detail fade distance in metres",Float)=26 }
 SubShader { Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"} Pass {
 Tags { "LightMode"="UniversalForward" }
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
 #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 #include "JunctionLook.hlsl"
 TEXTURE2D(_SandTex); SAMPLER(sampler_SandTex);
 TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);
 float _DetailScale, _DetailFade;
 struct A {float4 p:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
 V vert(A i){V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.w=TransformObjectToWorld(i.p.xyz);o.n=TransformObjectToWorldNormal(i.n);o.p=TransformWorldToHClip(o.w);return o;}
 half4 frag(V i):SV_Target {
  UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
  float3 m=mul(_JunctionWorldToMap,float4(i.w,1)).xyz;
  float3 b=JunctionToBlender(m);
  clip(185-length(b.xy));   // the Blender sand is a 185 m disc
  // ripple bands, broad patches and the distance fade, baked from the Blender material
  float range = length(b.xy);
  float outerSand = smoothstep(48.0, 94.0, range);
  float2 drift = float2(sin(.053*b.y + .7*sin(.036*b.x)), sin(.041*b.x - .031*b.y));
  float3 albedo=SAMPLE_TEXTURE2D(_SandTex,sampler_SandTex,(b.xy+outerSand*drift*3.4)/370+.5).rgb;
  // quicksand stays readable as a hazard: slow whorls still stir the surface
  float2 x=m.xz;
  float2 uv=x/13+float2(.11*sin(x.y*.17),.12*sin(x.x*.14));
  float2 tile=floor(uv),p=frac(uv)-.5;
  float seed=frac(sin(dot(tile,float2(35.1,77.3)))*31247);
  p+=.16*sin(tile.yx*3.9+seed*5);
  float r=length(p),a=atan2(p.y,p.x);
  float whorl=cos((65+seed*31)*r+2*a+_Time.y*.72)*(1-smoothstep(.07,.36,r))*smoothstep(.2,.75,seed);
  albedo*=1+.16*whorl;
  // Close-range detail: two scales of one small tiling sand texture (grain and micro ripples).
  // It fades out with distance, so far sand keeps the smooth Blender look and does not shimmer.
  float eye=distance(GetCameraPositionWS(),i.w);
  float near=1-smoothstep(_DetailFade*.25,_DetailFade,eye);
  float mid=1-smoothstep(_DetailFade,_DetailFade*3,eye);
  float3 fine=SAMPLE_TEXTURE2D(_DetailTex,sampler_DetailTex,x*_DetailScale).rgb;
  float3 broad=SAMPLE_TEXTURE2D(_DetailTex,sampler_DetailTex,x*(_DetailScale*.23)+.37).rgb;
  float2 tilt=(fine.rg-.5)*(.22*near)+(broad.rg-.5)*(.12*mid);
  albedo*=lerp(1,.84+.32*fine.b,near*.8)*lerp(1,.9+.2*broad.b,mid*.6);
  float3 n=normalize(i.n+float3(tilt.x,0,tilt.y));
  float3 direct, ambient;
  JunctionLightTerms(n, i.w, direct, ambient);
  float shadow = JunctionPyramidShade(b);
  float3 light = albedo * (direct * (1.0 - .81 * shadow) + ambient * (1.0 - .17 * shadow));
  // Dust softens the contrast of the far dune field against the painted canyon.
  light = lerp(light, float3(.62,.31,.19), .42*smoothstep(70.0,183.0,range));
  return half4(JunctionAgx(light),1);
 }
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }}
