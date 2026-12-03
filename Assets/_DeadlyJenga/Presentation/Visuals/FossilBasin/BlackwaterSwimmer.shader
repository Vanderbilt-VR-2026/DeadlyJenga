Shader "DeadlyJenga/Blackwater Spinosaurus"
{

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Vertex { float4 pos:POSITION; half3 normal:NORMAL; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varying { float4 pos:SV_POSITION; half3 normal:TEXCOORD0; half3 color:COLOR; half fog:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Varying vert(Vertex v)
            {
                Varying o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=TransformObjectToHClip(v.pos.xyz);
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.color=v.color.rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    o.color=SRGBToLinear(o.color);
                #endif
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 frag(Varying i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                Light sun=GetMainLight();
                half3 n=normalize(i.normal);
                half3 light=max(SampleSH(n),half3(.23,.22,.25))+sun.color*(.18+.82*saturate(dot(n,sun.direction)));
                return half4(MixFog(i.color*light,i.fog),1);
            }
            ENDHLSL
        }
    }
}
