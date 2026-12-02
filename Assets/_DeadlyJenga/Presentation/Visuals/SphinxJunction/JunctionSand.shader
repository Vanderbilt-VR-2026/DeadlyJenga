Shader "DeadlyJenga/Sphinx Junction/Dry flowing sand" {
 Properties { _SandTex ("Baked sand colour",2D)="white"{} }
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
 struct A {float4 p:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
 V vert(A i){V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.w=TransformObjectToWorld(i.p.xyz);o.n=TransformObjectToWorldNormal(i.n);o.p=TransformWorldToHClip(o.w);return o;}
 float hash21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
 float valueNoise(float2 p){float2 c=floor(p),f=frac(p);f=f*f*(3-2*f);
  return lerp(lerp(hash21(c),hash21(c+float2(1,0)),f.x),lerp(hash21(c+float2(0,1)),hash21(c+1),f.x),f.y);}
 half4 frag(V i):SV_Target {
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
  // fine matte grain, like the Blender bump (noise 6.3 per metre, strength 0.21)
  float2 g=b.xy*6.3;
  float h=valueNoise(g), hx=valueNoise(g+float2(.35,0)), hy=valueNoise(g+float2(0,.35));
  float3 n=normalize(i.n+.06*float3(h-hx,0,h-hy));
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
