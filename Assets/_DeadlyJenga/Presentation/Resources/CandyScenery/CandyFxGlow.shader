// Additive glow for runtime effects (powerup auras, Iron Suit thrusters).
// Loaded from Resources, so it ships in Quest builds (URP's Particles/Unlit found by name did not).
// _Flame 0: vertex colour x soft texture (trails, rings, sparks).
// _Flame 1: a stretched sphere reads as a soft flame: bright core, faded rim, fading towards the tip.
// _Body 0: pure additive light. Towards 1 the colour also covers what is behind it, so thin ribbons stay
// readable on bright sand and sky on Quest, where there is no bloom to make additive light glow (Q93).
Shader "Candy Tropical/Fx Glow"
{
    Properties
    {
        _BaseMap ("Soft mask", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _Flame ("Flame mode", Float) = 0
        _Body ("Cover behind (0 additive)", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        // Premultiplied: with _Body 0 this is the same as additive (SrcAlpha One).
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float _Flame;
            float _Body;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float3 normalWS : TEXCOORD1;
                float3 viewWS : TEXCOORD2;
                float height : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color * _BaseColor;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewWS = GetWorldSpaceViewDir(positionWS);
                // Built-in sphere: y runs -0.5 (nozzle side after stretching) to 0.5 (tip).
                output.height = input.positionOS.y + .5;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_Flame < .5)
                {
                    float mask = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                    float a = saturate(input.color.a * mask);
                    return half4(input.color.rgb * a, a * _Body);
                }
                float facing = saturate(abs(dot(normalize(input.normalWS), normalize(input.viewWS))));
                float core = pow(facing, 1.6);
                float along = saturate(input.height);
                float flicker = .85 + .15 * sin(_Time.y * 47 + along * 19);
                float fade = (1 - smoothstep(.35, 1, along)) * smoothstep(0, .08, along);
                // Meshes like the built-in sphere carry no vertex colours, so flames use the tint alone.
                float3 color = lerp(_BaseColor.rgb, float3(1, 1, 1), core * core * .55);
                float glow = saturate(core * fade * flicker * _BaseColor.a * 1.4);
                return half4(color * glow, glow * _Body);
            }
            ENDHLSL
        }
    }
}
