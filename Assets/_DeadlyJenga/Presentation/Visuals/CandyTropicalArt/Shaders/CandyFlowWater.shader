// Cheap moving water for slides, rivers and pools (one pass, no depth texture, no reflections).
// The ripple texture scrolls twice along the flow. Flow follows the mesh's V direction,
// or runs downhill when the surface has no UVs. Foam sits along the banks (U = 0 and U = 1).
Shader "Candy Tropical/Flow Water"
{
    Properties
    {
        [MainTexture] _BaseMap("Ripple Map", 2D) = "white" {}
        [MainColor] _BaseColor("Water Tint", Color) = (0.44,0.84,0.9,1)
        _RimColor("Grazing Tint", Color) = (0.86,0.98,1,1)
        _FoamColor("Foam", Color) = (1,0.98,0.94,1)
        _PatternScale("Ripple Tiles per Metre", Float) = 0.28
        _FlowSpeed("Flat Flow Speed (m/s)", Float) = 0.45
        _SlideSpeed("Slide Flow Speed (m/s)", Float) = 2.6
        _RippleStrength("Ripple Normal Strength", Range(0,1)) = 0.32
        _FoamWidth("Bank Foam Width (m)", Float) = 0.32
        _Sparkle("Sparkle", Range(0,2)) = 0.9
        _Smoothness("Smoothness", Range(0,1)) = 0.82
        _LoopCenter("Flat Flow Circles Around (world XZ)", Vector) = (0,0,0,0)
        [HideInInspector] _MetallicGlossMap("Surface Finish", 2D) = "white" {}
        [HideInInspector] _Cull("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _RimColor, _FoamColor;
            float4 _LoopCenter;
            float _PatternScale, _FlowSpeed, _SlideSpeed, _RippleStrength, _FoamWidth, _Sparkle, _Smoothness, _Cull;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "FlowWater"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fog : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = input.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half Luma(half3 c) { return dot(c, half3(0.2126h, 0.7152h, 0.0722h)); }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 pos = i.positionWS;
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);

                // World direction of +U and +V on this triangle (both are flat per triangle).
                float3 dp1 = ddx(pos), dp2 = ddy(pos);
                float2 du1 = ddx(i.uv), du2 = ddy(i.uv);
                float det = du1.x * du2.y - du1.y * du2.x;
                float spread = dot(du1, du1) + dot(du2, du2);
                bool mapped = spread > 1e-16 && abs(det) > spread * 1e-3;
                float3 alongU = 0, alongV = 0;
                if (mapped)
                {
                    float inv = 1.0 / det;
                    alongU = (dp1 * du2.y - dp2 * du1.y) * inv;
                    alongV = (dp2 * du1.x - dp1 * du2.x) * inv;
                }

                // Flow direction: along V, else downhill, else a gentle drift. Sloped water always runs downhill.
                float3 downhill = float3(0, -1, 0) - n * -n.y;
                float slopeSin = length(downhill);
                float3 tv = alongV - n * dot(alongV, n);
                float3 flow;
                if (mapped && dot(tv, tv) > 1e-10) flow = normalize(tv);
                else if (slopeSin > 0.15) flow = downhill / slopeSin;
                else flow = normalize(cross(n, float3(0, 0, 1)) + float3(1e-4, 0, 0));
                if (slopeSin > 0.05 && dot(flow, downhill) < 0) flow = -flow;
                // Flat water (the lazy river) circles one way around the park, whichever way its panels were built.
                else if (slopeSin <= 0.05)
                {
                    float2 r = pos.xz - _LoopCenter.xy;
                    if (dot(flow.xz, float2(-r.y, r.x)) < 0) flow = -flow;
                }
                float3 across = normalize(cross(n, flow));

                float slope = saturate(slopeSin * 3);
                float speed = lerp(_FlowSpeed, _SlideSpeed, slope);
                float stretch = lerp(1, 0.45, slope);
                float t = _Time.y;
                // Slides use a frame along the slope; flat water uses plain world XZ so panels join without seams.
                bool sloped = slopeSin > 0.05;
                float2 p = sloped ? float2(dot(pos, across), dot(pos, flow)) : pos.xz;
                float2 dir = sloped ? float2(0, 1) : normalize(flow.xz + float2(1e-5, 0));
                // Flow-map style: two copies scroll and restart half a cycle apart, so neighbouring
                // panels with slightly different directions never drift far apart.
                const float cycle = 2.0;
                float phaseA = frac(t / cycle), phaseB = frac(t / cycle + 0.5);
                float blendB = abs(1 - 2 * phaseA);
                float2 travel = dir * speed * cycle;
                float2 pa = p - travel * phaseA, pb = p - travel * phaseB + 0.43;
                float2 q1a = float2(pa.x, pa.y * stretch) * _PatternScale;
                float2 q1b = float2(pb.x, pb.y * stretch) * _PatternScale;
                // Second layer: larger, world-locked, drifting slowly. Continuous everywhere.
                float2 q2 = float2(p.x * 0.87 + 0.37, p.y * stretch * 0.9 - t * 0.05) * _PatternScale * 1.31;
                q2 = float2(q2.x * 0.94 - q2.y * 0.34, q2.x * 0.34 + q2.y * 0.94) + float2(0.11 * sin(t * 0.21), 0);
                half3 c1 = lerp(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, q1a).rgb,
                    SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, q1b).rgb, blendB);
                half3 c2 = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, q2).rgb;
                half l1 = Luma(c1), l2 = Luma(c2);
                half3 albedo = _BaseColor.rgb * (c1 + c2) * 0.54h;

                // Small analytic ripples bend the normal; they fade out with distance to avoid stereo shimmer.
                float3 cameraPos = GetCameraPositionWS();
                half detail = 1 - smoothstep(22.0, 70.0, distance(cameraPos, pos));
                float2 k1 = float2(0.62, 0.78), k2 = float2(-0.5, 0.87), k3 = float2(0.96, -0.28);
                float2 grad = k1 * lerp(cos(dot(q1a, k1) * 41.0), cos(dot(q1b, k1) * 41.0), blendB)
                    + k2 * cos(dot(q2, k2) * 33.0) * 0.7 + k3 * cos(dot(q2, k3) * 23.0 + t * 1.3) * 0.5;
                float3 tx = sloped ? across : float3(1, 0, 0), ty = sloped ? flow : float3(0, 0, 1);
                float3 normal = normalize(n + (tx * grad.x + ty * grad.y) * _RippleStrength * detail);

                float4 shadowCoord = TransformWorldToShadowCoord(pos);
                Light sun = GetMainLight(shadowCoord);
                float3 view = normalize(cameraPos - pos);
                half shadow = sun.shadowAttenuation * sun.distanceAttenuation;
                half3 ambient = SampleSH(normal);
                half ndl = saturate(dot(normal, sun.direction));
                half3 color = albedo * (ambient + sun.color * ndl * shadow);

                // Fresnel lifts grazing water from turquoise toward a light sky tint.
                half fresnel = pow(1 - saturate(dot(normal, view)), 4);
                color = lerp(color, _RimColor.rgb * (ambient + sun.color * 0.55h), fresnel * 0.65h);

                half nh = saturate(dot(normal, normalize(view + sun.direction)));
                half spec = pow(nh, lerp(64.0, 256.0, _Smoothness)) * 0.9h;
                half sparkle = smoothstep(0.72h, 0.9h, l1 * l2) * pow(nh, 24) * _Sparkle * detail;
                color += sun.color * (spec + sparkle) * shadow;

                // Bank foam measured in metres from U = 0 and U = 1, broken up by the flow.
                if (mapped)
                {
                    float edge = min(i.uv.x, 1 - i.uv.x) * length(alongU);
                    float wobble = 0.09 * sin(dot(p, dir) * 5.0 - t * 2.5) + 0.05 * sin(dot(p, float2(1.7, 1.1)) * 6.0 - t * 3.7);
                    half foam = (1 - smoothstep(0, _FoamWidth, edge + wobble)) * (0.7h + 0.3h * l1);
                    half3 foamLit = _FoamColor.rgb * saturate(ambient + sun.color * shadow * 0.8h);
                    color = lerp(color, foamLit, foam);
                }

                color = MixFog(color, i.fog);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex shadowVert
            #pragma fragment shadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct ShadowVaryings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            ShadowVaryings shadowVert(ShadowAttributes input)
            {
                ShadowVaryings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirection = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirection = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = positionCS;
                return o;
            }

            half4 shadowFrag(ShadowVaryings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex depthVert
            #pragma fragment depthFrag
            #pragma multi_compile_instancing

            struct DepthAttributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct DepthVaryings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            DepthVaryings depthVert(DepthAttributes input)
            {
                DepthVaryings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half depthFrag(DepthVaryings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}
