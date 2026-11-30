Shader "DeadlyJenga/Kingdom Sugar Glass"
{
    Properties { _Tint ("Amber glass", Color) = (1,.46,.09,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input
            {
                float4 positionOS:POSITION;
                float3 normalOS:NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 positionCS:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                half fog:TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            CBUFFER_END
            Output Vert(Input i)
            {
                Output o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(i.normalOS);
                o.fog=ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n=normalize(i.normal);
                half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                half edge=Pow4(1-saturate(dot(n,view)));
                float2 pane=abs(n.x)>abs(n.z) ? i.world.zy : i.world.xy;
                float ridge=sin(pane.x*12+sin(pane.y*4)*1.9);
                float seeds=sin(pane.x*28+pane.y*35)*cos(pane.y*27-pane.x*14);
                float glow=saturate(.55+.26*ridge+.075*seeds);
                half3 color=lerp(_Tint.rgb*.48,half3(1.35,.94,.47),glow);
                color+=half3(.42,.37,.25)*edge;
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
