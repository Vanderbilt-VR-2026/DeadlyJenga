Shader "Candy Tropical/Headset Overlay"
{
    Properties
    {
        _BaseColor("Color", Color) = (1,1,1,1)
        [HideInInspector] _Fullscreen("Fullscreen", Float) = 0
        [HideInInspector] _PreviewTex("Travel preview", 2D) = "black" {}
        [HideInInspector] _PreviewForward("Preview forward", Vector) = (0,0,1,0)
        [HideInInspector] _PreviewRight("Preview right", Vector) = (1,0,0,0)
        [HideInInspector] _PreviewMix("Travel preview blend", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Overlay+90" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../CandyHomeBackdropLook.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _Fullscreen;
            float _PreviewMix;
            float4 _PreviewForward, _PreviewRight;
            CBUFFER_END
            TEXTURE2D(_PreviewTex);
            SAMPLER(sampler_PreviewTex);
            struct Attributes { float3 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = _Fullscreen > 0.5
                    ? float4(input.positionOS.xy * 2.0, UNITY_NEAR_CLIP_VALUE, 1.0)
                    : TransformObjectToHClip(input.positionOS);
                output.uv = input.positionOS.xy + 0.5;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_PreviewMix <= 0) return _BaseColor;
                float3 viewRay = mul(UNITY_MATRIX_I_P, float4(input.uv * 2 - 1, UNITY_NEAR_CLIP_VALUE, 1)).xyz;
                float3 direction = normalize(mul((float3x3)UNITY_MATRIX_I_V, viewRay));
                float2 uv = CandyHomeBackdropUv(direction, _PreviewForward.xyz, _PreviewRight.xyz);
                half3 backdrop = CandyHomeBackdropTint(SAMPLE_TEXTURE2D(_PreviewTex, sampler_PreviewTex, uv).rgb, direction);
                return half4(lerp(_BaseColor.rgb, backdrop, _PreviewMix), _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
