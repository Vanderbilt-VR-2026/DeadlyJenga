Shader "Candy Tropical/Pickup FX"
{
    // One glow shader for every pickup effect. Colours come from vertex colours.
    // Mode 0: textured sprite or pad (texture alpha darkens, rgb glows).
    // Mode 1: ribbon. uv.x runs tail (0) to head (1), uv.y runs across.
    // Mode 2: light column. A quad that turns around Y to face the camera.
    // Mode 3: rising rings. uv2.x is each ring's phase; rings climb, shrink and fade.
    Properties
    {
        _MainTex ("Pattern", 2D) = "white" {}
        [HDR] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Mode ("Mode", Float) = 0
        _Rise ("Rings: speed, start height, end height, end scale", Vector) = (.32, -.38, .62, .45)
        _Near ("Fade out closer than this (m)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        ZTest LEqual

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _BaseColor;
                float4 _Rise;
                float _Mode, _Near;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 local = input.positionOS.xyz;
                float4 color = input.color;
                float3 world;
                if (_Mode > 2.5)
                {
                    float t = frac(_Time.y * _Rise.x + input.uv2.x);
                    local.xz *= lerp(1, _Rise.w, t);
                    local.y += lerp(_Rise.y, _Rise.z, t);
                    color.a *= sin(t * PI);
                    world = TransformObjectToWorld(local);
                }
                else if (_Mode > 1.5)
                {
                    float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                    float3 toCamera = _WorldSpaceCameraPos - origin;
                    toCamera.y = 0;
                    float3 right = normalize(cross(float3(0, 1, 0), toCamera + float3(.0001, 0, 0)));
                    world = origin + right * local.x + float3(0, local.y, 0);
                }
                else
                {
                    world = TransformObjectToWorld(local);
                }
                output.positionWS = world;
                output.positionCS = TransformWorldToHClip(world);
                output.color = color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 rgb;
                half alpha = 0;
                if (_Mode < .5)
                {
                    half4 pattern = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, TRANSFORM_TEX(input.uv, _MainTex));
                    rgb = pattern.rgb * input.color.rgb * input.color.a;
                    alpha = pattern.a * input.color.a;
                }
                else if (_Mode > 1.5 && _Mode < 2.5)
                {
                    half across = 1 - abs(input.uv.x * 2 - 1);
                    half rise = 1 - input.uv.y;
                    half shape = across * across * rise * rise * smoothstep(0, .06, input.uv.y);
                    rgb = input.color.rgb * input.color.a * shape;
                }
                else
                {
                    half u = input.uv.x;
                    half across = 1 - abs(input.uv.y * 2 - 1);
                    half profile = across * across;
                    half core = pow(across, 6);
                    half along = pow(u, 1.8) * smoothstep(1, .95, u);
                    half strength = along * (profile * .8 + core * 1.2) * input.color.a;
                    rgb = lerp(input.color.rgb, half3(1, 1, 1), core * along * .6) * strength;
                }

                half fade = _BaseColor.a;
                if (_Near > 0)
                    fade *= saturate((distance(input.positionWS, _WorldSpaceCameraPos) - _Near * .5) / _Near);
                return half4(rgb * _BaseColor.rgb * fade, alpha * fade);
            }
            ENDHLSL
        }
    }
}
