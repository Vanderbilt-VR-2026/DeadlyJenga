Shader "DeadlyJenga/Marina Sailcloth"
{
 // The lobby canopy from the Blender art pass: cream and teal cabana stripes that let sunlight through.
 // uv0.x is the stripe coordinate in metres. uv1.x says what the vertex is: 0 cloth, 1 valance, 2 rope.
 Properties
 {
  _Cream("Cream stripe",Color)=(1,.89,.67,1)
  _Teal("Teal stripe",Color)=(.035,.56,.58,1)
  _Rope("Rope",Color)=(.57,.46,.30,1)
  _Stripe("Stripe width (m)",Float)=.6708
  _Cover("Cloth cover cream, teal, valance cream, valance teal",Vector)=(.61,.78,.80,.91)
  _Glow("Sunlight through the cloth",Float)=.85
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent"}
  Pass
  {
   Name "Sailcloth"
   Tags {"LightMode"="UniversalForward"}
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile_fog
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial)
   half4 _Cream,_Teal,_Rope,_Cover;
   float _Stripe,_Glow;
   CBUFFER_END
   struct A {float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0;float2 kind:TEXCOORD1;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct V {float4 positionCS:SV_POSITION;float3 world:TEXCOORD0;float3 normal:TEXCOORD1;float2 uv:TEXCOORD2;float kind:TEXCOORD3;float fog:TEXCOORD4;UNITY_VERTEX_OUTPUT_STEREO};
   V vert(A i)
   {
    V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.world=TransformObjectToWorld(i.positionOS.xyz);o.normal=TransformObjectToWorldNormal(i.normalOS);
    o.positionCS=TransformWorldToHClip(o.world);o.uv=i.uv;o.kind=i.kind.x;o.fog=ComputeFogFactor(o.positionCS.z);
    return o;
   }
   half4 frag(V i,bool front:SV_IsFrontFace):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 n=normalize(front?i.normal:-i.normal);
    float3 view=normalize(GetWorldSpaceViewDir(i.world));
    bool rope=i.kind>1.5,valance=i.kind>.5&&!rope;
    // Soft-edged stripes so they don't shimmer at a distance.
    float s=i.uv.x/_Stripe,w=fwidth(s)+.02;
    float teal=saturate((abs(frac(s*.5)-.5)*2-.5)/w+.5);
    half3 albedo=rope?_Rope.rgb:lerp(_Cream.rgb,_Teal.rgb,teal);
    // A narrow raspberry welt and gold piping on each cream stripe.
    float border=abs(abs(frac(s*.5)-.5)*2-.5);
    float aa=max(fwidth(s),.001);
    float piping=1-smoothstep(.014,.014+aa,border);
    float seam=(1-smoothstep(.04,.04+aa,border)) * saturate(1-aa*6);
    if(!rope) albedo=lerp(albedo,lerp(half3(.86,.07,.12),half3(1,.64,.18),piping),seam);
    float cover=rope?1:lerp(valance?_Cover.z:_Cover.x,valance?_Cover.w:_Cover.y,teal);
    // Fine weave: threads stop a little more light than the gaps between them.
    float2 phase=i.uv*float2(900,750);
    float2 visible=1-smoothstep(.65,2.8,fwidth(phase));
    float weave=sin(phase.x)*sin(phase.y)*visible.x*visible.y;
    albedo*=1+.035*weave;
    cover=rope?1:saturate(cover+.06*weave);
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
    float shadow=sun.shadowAttenuation;
    float lit=saturate(dot(n,sun.direction));
    // Light coming from the far side glows through the cloth (seen from underneath).
    float through=saturate(dot(-n,sun.direction))*_Glow*(1-cover*.55);
    half3 ambient=SampleSH(n);
    half3 color=albedo*(ambient+sun.color*(lit*shadow+through));
    // Seen against the bright sky, the cloth blocks less than it would if it were solid.
    float edge=1-saturate(dot(n,view));
    color+=half3(.15,.10,.06)*edge*edge*shadow;
    float alpha=rope?1:lerp(cover,1,seam);
    color=MixFog(color,i.fog);
    return half4(color,alpha);
   }
   ENDHLSL
  }
 }
}
