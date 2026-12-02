Shader "DeadlyJenga/Caldera/DistantRidges"
{
    Properties
    {
        [NoScaleOffset] _RidgeAtlas("Painted volcanic ridge layers", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_RidgeAtlas);
            SAMPLER(sampler_RidgeAtlas);

            struct Attributes
            {
                float4 position : POSITION;
                float3 ridge : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 ridge : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(v.position.xyz);
                float3 ray = world-_WorldSpaceCameraPos;
                float meters = length(ray);
                float projected = min(685,655+(meters-1000)*.065);
                o.pos = TransformWorldToHClip(_WorldSpaceCameraPos+ray*(projected/max(1,meters)));
                o.ridge = v.ridge;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 ridge = SAMPLE_TEXTURE2D(_RidgeAtlas,sampler_RidgeAtlas,i.ridge.xy);
                float edge = min(i.ridge.z,1-i.ridge.z);
                ridge.a *= smoothstep(0,.15,edge)*.86;
                ridge.rgb *= float3(.43,.33,.43);
                return ridge;
            }
            ENDHLSL
        }
    }
}
