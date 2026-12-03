Shader "DeadlyJenga/Creature Pose" {
Properties { _PoseTex("Poses",2D)="black"{} }
SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass {
 Tags {"LightMode"="UniversalForward"}
 Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.5
 #pragma multi_compile_instancing
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 TEXTURE2D(_PoseTex); SAMPLER(sampler_PoseTex);
 float4 _PoseTex_TexelSize, _PoseLow, _PoseSpan, _Frames;
 struct Input { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
 struct Output { float4 pos:SV_POSITION; float3 ws:TEXCOORD0; half3 color:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
 Output vert(Input v) {
    UNITY_SETUP_INSTANCE_ID(v);
    Output o; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float2 uv=float2(v.uv.x,(v.uv.y+_Frames.x)*_Frames.w);
    float3 a=SAMPLE_TEXTURE2D_LOD(_PoseTex,sampler_PoseTex,uv,0).rgb;
    uv.y+=( _Frames.y-_Frames.x)*_Frames.w;
    float3 b=SAMPLE_TEXTURE2D_LOD(_PoseTex,sampler_PoseTex,uv,0).rgb;
    o.ws=TransformObjectToWorld(_PoseLow.xyz+_PoseSpan.xyz*lerp(a,b,_Frames.z));
    o.pos=TransformWorldToHClip(o.ws);
    o.color=v.color.rgb;
    #ifndef UNITY_COLORSPACE_GAMMA
    o.color=SRGBToLinear(o.color);
    #endif
    return o;
 }
 half4 frag(Output i):SV_Target {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 n=normalize(cross(ddy(i.ws),ddx(i.ws)));
    n=faceforward(n,-GetWorldSpaceNormalizeViewDir(i.ws),n);
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.ws));
    half3 lit=max(SampleSH(n),half3(.17,.17,.17))+sun.color*(.15+.85*saturate(dot(n,sun.direction)))*sun.shadowAttenuation;
    return half4(i.color*lit,1);
 }
 ENDHLSL
 }
}
}
