Shader "DeadlyJenga/CandyTintSurface"
{
    // Player-tinted candy for exported weapon studies (first use: the PvP Dagger v2 comparison).
    // Vertex colour = (cavity, zone blend, sparkle, opacity), or the fixed colour for Fixed zones.
    // UV0 = (metallic, smoothness, zone A, zone B). Zones: Light 0, Base 1, Dark 2, Fixed 3.
    Properties
    {
        _ShadeLight("Light shade", Color) = (.55,.86,.9,1)
        _ShadeBase("Base shade", Color) = (.28,.66,.73,1)
        _ShadeDark("Dark shade", Color) = (.06,.17,.2,1)
        [HideInInspector] _SrcBlend("Source Blend", Float) = 1
        [HideInInspector] _DstBlend("Destination Blend", Float) = 0
        [HideInInspector] _ZWrite("Depth Write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_local_fragment _ _CANDY_CRYSTAL

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _ShadeLight, _ShadeBase, _ShadeDark;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                half4 finish : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : TEXCOORD2;
                half4 finish : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.finish = input.finish;
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half3 Shade(half zone)
            {
                return zone < .5 ? _ShadeLight.rgb : zone < 1.5 ? _ShadeBase.rgb : _ShadeDark.rgb;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                bool fixedColor = input.finish.z > 2.5;
                half sparkle = fixedColor ? 1 : input.color.b;
                half3 albedo = fixedColor ? input.color.rgb :
                    lerp(Shade(input.finish.z), Shade(input.finish.w), input.color.g) * input.color.r * sparkle;
                half opacity = input.color.a;
                half3 emission = 0;
                half smoothness = input.finish.y;

                #if defined(_CANDY_CRYSTAL)
                    // Rock candy: brighter facets, a fresnel rim and small inner glints stand in for refraction.
                    half facing = saturate(abs(dot(normal, view)));
                    half fresnel = pow(1 - facing, 3);
                    half flash = pow(saturate(sparkle * 1.08 - .08), 10);
                    albedo *= lerp(.82, 1.18, sparkle);
                    emission = albedo * (.16 + .22 * fresnel) + flash * lerp(albedo, 1, .55) * .55;
                    opacity = lerp(.62, .94, saturate(fresnel + flash * .5));
                    smoothness = max(smoothness, .93);
                #endif

                InputData data = (InputData)0;
                data.positionWS = input.positionWS;
                data.normalWS = normal;
                data.viewDirectionWS = view;
                data.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                data.bakedGI = SampleSH(normal);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                data.shadowMask = half4(1,1,1,1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = input.finish.x;
                surface.smoothness = smoothness;
                surface.normalTS = half3(0,0,1);
                surface.emission = emission;
                surface.occlusion = 1;
                surface.alpha = opacity;
                half4 color = UniversalFragmentPBR(data, surface);
                color.rgb = MixFog(color.rgb, input.fogFactor);
                color.a = opacity;
                return color;
            }
            ENDHLSL
        }
    }
}
