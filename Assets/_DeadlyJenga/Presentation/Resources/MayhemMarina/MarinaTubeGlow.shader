Shader "Mayhem Marina/Gable tube glow"
{
    Properties { _MainTex ("Tube emission", 2D) = "black" {} _Intensity ("Halo intensity", Float) = 1 }
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" }
        Pass {
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            half _Intensity;
            struct Input { float3 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Output Vert(Input input)
            {
                Output output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Output input) : SV_Target
            {
                half3 glow = SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,input.uv).rgb;
                return half4(glow * half3(.75,1.8,2.2) * _Intensity,0);
            }
            ENDHLSL
        }
    }
}
