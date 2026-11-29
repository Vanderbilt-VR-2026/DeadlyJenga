Shader "Candy Tropical/Pickup Core"
{
    // Opaque candy for the powerup cores. Vertex colour = candy colour, vertex alpha = how much it glows.
    // The dark ink outline is part of the mesh (an inside-out shell with zero glow).
    Properties
    {
        _Glow ("Glow", Float) = 1
        _Edge ("Edge light", Color) = (.62, .95, 1, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Edge;
                float _Glow;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 light = normalize(_MainLightPosition.xyz);
                half wrap = saturate(dot(normal, light) * .5 + .5);
                half3 albedo = input.color.rgb;
                half glow = input.color.a;
                half3 lit = albedo * (.42 + .58 * wrap * saturate(_MainLightColor.rgb));
                half fresnel = pow(1 - saturate(dot(normal, view)), 3) * saturate(glow * 4);
                half gloss = pow(saturate(dot(normal, normalize(light + view))), 40) * .45 * saturate(glow * 4);
                half3 color = lit + albedo * glow * .9 * _Glow + _Edge.rgb * fresnel * .8 * _Glow + gloss;
                return half4(color, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
