Shader "Candy Tropical/Pickup Bubble"
{
    // A thin soap-film candy shell. The middle stays almost clear; the rim and film carry the glow.
    Properties
    {
        _RimLow ("Lower rim", Color) = (1, .45, .78, 1)
        _RimHigh ("Upper rim", Color) = (.25, .90, 1, 1)
        _Center ("Centre opacity", Range(0, .2)) = .03
        _Glow ("Glow", Float) = 1
        _Egg ("Egg taper", Range(0, 1)) = 0
        _Film ("Iridescence", Range(0, 1)) = .6
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        Cull Back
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

            CBUFFER_START(UnityPerMaterial)
                float4 _RimLow, _RimHigh;
                float _Center, _Glow, _Egg, _Film;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 local = input.positionOS.xyz;
                float3 normal = input.normalOS;
                // Egg shape: narrow the top half and tip its normals up a little.
                float top = saturate(local.y * 2);
                local.xz *= 1 - _Egg * top * .38;
                normal = normalize(float3(normal.x, normal.y + _Egg * top * .35, normal.z));
                output.positionWS = TransformObjectToWorld(local);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(normal);
                output.positionOS = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half facing = saturate(dot(normal, view));
                half edge = 1 - facing;
                half rim = edge * edge * edge;

                // Rim colour runs from the lower colour at the bottom to the upper colour at the top.
                float3 local = input.positionOS;
                half height = smoothstep(-.42, .42, local.y);
                half3 tint = lerp(_RimLow.rgb, _RimHigh.rgb, height);

                // Fake thin film: a rainbow keyed on the view angle plus a little moving noise.
                float time = _Time.y;
                float noise = sin(local.x * 9.1 + time * .7) * sin(local.y * 7.3 - time * .5) * sin(local.z * 8.7 + 1.7);
                float hue = facing * 1.7 + noise * .3 + time * .04;
                half3 film = .5 + .5 * cos(6.28318 * (hue + float3(0, .33, .67)));
                half band = smoothstep(.2, .7, edge) * (1 - rim * .6) * _Film;

                half3 glintDir = normalize(view + half3(-.45, .7, -.2));
                half glint = pow(saturate(dot(normal, glintDir)), 48);

                half3 color = tint * rim * 1.25 + film * band * .22 + lerp(half3(1, 1, 1), film, .35) * glint * .7;
                half alpha = saturate(_Center + rim * .42 + band * .05 + glint * .25);
                return half4(color * _Glow, alpha);
            }
            ENDHLSL
        }
    }
}
