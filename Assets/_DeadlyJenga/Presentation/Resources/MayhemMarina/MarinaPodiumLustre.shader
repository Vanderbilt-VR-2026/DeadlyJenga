Shader "Candy Tropical/Marina Podium Lustre"
{
    Properties
    {
        _BaseColor ("Metal tint", Color) = (1, .72, .23, 1)
        _Metallic ("Metallic", Range(0, 1)) = .22
        _Smoothness ("Smoothness", Range(0, 1)) = .72
        _Lustre ("Reflection card strength", Range(0, 1)) = .45
        [Normal] _BumpMap ("Brushed grain", 2D) = "bump" {}
        _BumpScale ("Grain strength", Range(0, 1)) = .40
        [HideInInspector] _BaseMap ("Shadow source", 2D) = "white" {}
        [HideInInspector] _Cutoff ("Shadow alpha cutoff", Float) = .5
        [HideInInspector] _Cull ("Cull mode", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "PodiumForward"
            Tags { "LightMode"="UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Metallic, _Smoothness, _Lustre, _BumpScale;
                float4 _BumpMap_ST;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half3 tangentWS : TEXCOORD2;
                half3 bitangentWS : TEXCOORD3;
                float2 grainUv : TEXCOORD4;
                half fog : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs frame = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = frame.normalWS;
                output.tangentWS = frame.tangentWS;
                output.bitangentWS = frame.bitangentWS;
                output.grainUv = TRANSFORM_TEX(input.uv, _BumpMap);
                output.fog = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 geometric = normalize(input.normalWS);
                half2 brush = (SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.grainUv).rg * 2 - 1) * _BumpScale;
                half3 normal = normalize(geometric + input.tangentWS * brush.x + input.bitangentWS * brush.y);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half directional = saturate(dot(normal, sun.direction)) * sun.shadowAttenuation;
                half3 tint = _BaseColor.rgb;
                half3 ambient = max(SampleSH(geometric), half3(.28, .28, .28));
                half3 baseLight = tint * ((1 - _Metallic) * ambient + sun.color * directional * .62);

                // Stable broad highlight lobes are evaluated per eye, in world space.
                // They provide a brushed reflection even without a probe or bloom.
                half3 reflected = reflect(-view, normal);
                half nearCard = smoothstep(.68, .97, dot(reflected, half3(-.25, .32, -.914)));
                half overheadCard = smoothstep(.54, .96, dot(reflected, half3(.38, .55, .743)));
                half grazing = pow(1 - saturate(dot(normal, view)), 3);
                half3 metalTint = lerp(half3(.61, .64, .69), tint, .78);
                half reflectance = _Lustre * (_Smoothness * (.83 * nearCard + .57 * overheadCard) + grazing * .13);
                return half4(MixFog(baseLight + metalTint * reflectance, input.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
