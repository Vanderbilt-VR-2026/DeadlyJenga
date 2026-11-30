Shader "DeadlyJenga/ChristmasTown/Window spill pool"
{
    Properties
    {
        _Color("Warm spill", Color) = (1,.6,.3,1)
        _Contact("Snow contact shade", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Contact;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half2 offset = input.uv * 2 - 1;
                half2 center = offset - half2(0, .12);
                half warm = saturate(1 - dot(center, center) * 1.24);
                half2 edge = offset + half2(0, .39);
                edge.y *= 2.8;
                half contact = saturate(1 - dot(edge, edge));
                return half4(_Color.rgb * (_Color.a * warm * warm * warm), _Contact * contact * contact);
            }
            ENDHLSL
        }
    }
}
