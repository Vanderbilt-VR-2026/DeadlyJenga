Shader "DeadlyJenga/Gingerbread Kingdom/Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Float) = 1
        _Smoothness("Smoothness", Range(0,1)) = .5
        _SmoothnessTextureChannel("Smoothness Source", Float) = 0
        _Metallic("Metallic", Range(0,1)) = 0
        _MetallicGlossMap("Metallic Gloss Map", 2D) = "white" {}
        _OcclusionMap("Occlusion Map", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0,1)) = 1
        [HDR] _EmissionColor("Emission", Color) = (0,0,0)
        _EmissionMap("Emission Map", 2D) = "white" {}
        [HideInInspector] _Surface("Surface", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _Cutoff("Cutoff", Float) = .5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Kingdom Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE3D(_KingdomWindowField);
            SAMPLER(sampler_KingdomWindowField);
            float3 _KingdomWindowOrigin, _KingdomWindowInverseSize;
            float _KingdomWindowStrength;

            half4 KingdomSurfaceLighting(InputData input, SurfaceData surface)
            {
                half4 color = UniversalFragmentPBR(input, surface);
                float3 uvw = (input.positionWS - _KingdomWindowOrigin) * _KingdomWindowInverseSize;
                if (_KingdomWindowStrength > 0 && all(uvw > 0) && all(uvw < 1))
                {
                    half4 field = SAMPLE_TEXTURE3D(_KingdomWindowField, sampler_KingdomWindowField, uvw);
                    half3 direction = field.rgb * 2 - 1;
                    half coherence = saturate(length(direction));
                    half3 lightDir = SafeNormalize(direction + half3(0, .001, 0));
                    half intensity = field.a * _KingdomWindowStrength;
                    half3 warmth = half3(1, .64, .31);

                    BRDFData brdf;
                    InitializeBRDFData(surface, brdf);
                    color.rgb += LightingPhysicallyBased(brdf, warmth, lightDir, intensity * max(.38, coherence),
                        input.normalWS, input.viewDirectionWS);
                    color.rgb += surface.albedo * warmth * intensity * .19;
                }
                return color;
            }

            // Keep URP's normal mapping, fog and stereo path, adding the window field to its lighting result.
            #ifndef REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #endif
            #define UniversalFragmentPBR KingdomSurfaceLighting
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
