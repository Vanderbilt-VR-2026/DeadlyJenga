Shader "DeadlyJenga/Sphinx Junction/Distant painted rock"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Attributes { float4 p:POSITION; float4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 pos:SV_POSITION; float3 local:TEXCOORD0; float3 color:COLOR; float dist:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws=TransformObjectToWorld(i.p.xyz);
                o.pos=TransformWorldToHClip(ws); o.local=i.p.xyz; o.color=i.c.rgb;
                o.dist=distance(GetCameraPositionWS(),ws);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                float bed=i.local.y+.30*sin(.17*i.local.x)+.18*sin(.23*i.local.z);
                float strata=.027*sin(2.7*bed)+.018*sin(5.4*bed+.6);
                float haze=.11+.22*smoothstep(75,220,i.dist)+.10*(1-smoothstep(0,8,i.local.y));
                float3 color=lerp(i.color+strata,float3(.92,.63,.56),haze);
                return half4(SRGBToLinear(saturate(color)),1);
            }
            ENDHLSL
        }
    }
}
