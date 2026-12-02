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
            #pragma shader_feature_local_fragment _ _KINGDOM_SNOW _KINGDOM_ICING _KINGDOM_PINE _KINGDOM_CANDY
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE3D(_KingdomWindowField);
            SAMPLER(sampler_KingdomWindowField);
            float3 _KingdomWindowOrigin, _KingdomWindowInverseSize;
            float _KingdomWindowStrength;

            half3 ScenicMoonlight(inout InputData input, inout SurfaceData surface)
            {
            #if defined(_KINGDOM_SNOW) || defined(_KINGDOM_ICING) || defined(_KINGDOM_PINE) || defined(_KINGDOM_CANDY)
                Light moon = GetMainLight(input.shadowCoord);
                half3 n = input.normalWS;
                half sky = saturate(n.y * .60 + .40);
                half edge = Pow4(1 - saturate(dot(n, input.viewDirectionWS)));
                half energy = saturate(max(moon.color.r, max(moon.color.g, moon.color.b)));
                half lit = lerp(.25, 1, moon.shadowAttenuation) * energy;
            #if defined(_KINGDOM_SNOW)
                float2 p = input.positionWS.xz;
                float broad = dot(p, float2(.36, .23)) + 1.25 * sin(dot(p, float2(-.19, .28)));
                float wind = dot(p, float2(-.64, .43)) + .65 * sin(p.x * .37);
                half mantle = saturate(.50 + sin(broad) * .34 + sin(wind) * .16);
                half ground = smoothstep(.36, .91, n.y);
                half2 slope = half2(cos(broad) * .17 + cos(wind) * .06, cos(broad) * .10 - cos(wind) * .05);
                input.normalWS = normalize(n + half3(slope.x, 0, slope.y) * ground);
                surface.albedo *= lerp(half3(.58, .76, .91), half3(.94, 1.02, 1.04), lerp(.63, mantle, ground));
                surface.smoothness *= lerp(.60, 1.25, mantle);
                return surface.albedo * half3(.027, .15, .28) * lit * (.28 + sky * .30 + edge * .28 + mantle * ground * .23);
            #elif defined(_KINGDOM_ICING)
                half sheen = saturate(dot(n, moon.direction) * .55 + .45);
                surface.albedo = lerp(surface.albedo, half3(.96, .90, .82), .16);
                surface.smoothness = saturate(surface.smoothness * 1.14 + sheen * .13);
                return surface.albedo * half3(.023, .09, .16) * lit * (.20 + sheen * .38 + edge * .62);
            #elif defined(_KINGDOM_CANDY)
                half3 halfway = SafeNormalize(moon.direction + input.viewDirectionWS);
                half glaze = pow(saturate(dot(n, halfway)), 22);
                half peak = max(surface.albedo.r, max(surface.albedo.g, surface.albedo.b));
                surface.albedo *= lerp(1.06, 1.24, saturate(peak));
                return (surface.albedo * (.08 + .16 * sky) + half3(.21, .29, .44) * glaze) * lit;
            #else
                half branches = saturate(dot(n, moon.direction) * .63 + .37);
                return half3(.004, .055, .086) * lit * sky * (.27 + branches * .49 + edge * .38);
            #endif
            #else
                return 0;
            #endif
            }

            half4 KingdomSurfaceLighting(InputData input, SurfaceData surface)
            {
                half3 moonlight = ScenicMoonlight(input, surface);
                half4 color = UniversalFragmentPBR(input, surface);
                half localWarmth = 0;
                float3 uvw = (input.positionWS - _KingdomWindowOrigin) * _KingdomWindowInverseSize;
                if (_KingdomWindowStrength > 0 && all(uvw > 0) && all(uvw < 1))
                {
                    half4 field = SAMPLE_TEXTURE3D(_KingdomWindowField, sampler_KingdomWindowField, uvw);
                    half3 direction = field.rgb * 2 - 1;
                    half coherence = saturate(length(direction));
                    half3 lightDir = SafeNormalize(direction + half3(0, .001, 0));
                    half intensity = field.a * _KingdomWindowStrength;
                    localWarmth = intensity;
                #if defined(_KINGDOM_PINE)
                    intensity *= .20;
                #elif defined(_KINGDOM_CANDY)
                    intensity *= .70;
                #endif
                    half3 warmth = half3(1, .55, .22);

                    BRDFData brdf;
                    InitializeBRDFData(surface, brdf);
                    color.rgb += LightingPhysicallyBased(brdf, warmth, lightDir, intensity * max(.38, coherence),
                        input.normalWS, input.viewDirectionWS);
                    color.rgb += surface.albedo * warmth * intensity * .25;
                }
                color.rgb += moonlight * (1 - saturate(localWarmth));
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
