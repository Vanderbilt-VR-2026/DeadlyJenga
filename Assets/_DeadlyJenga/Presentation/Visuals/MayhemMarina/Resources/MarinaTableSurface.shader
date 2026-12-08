Shader "DeadlyJenga/Marina/Table Surface"
{
    Properties
    {
        _BaseColor("Deep", Color) = (.03,.23,.44,1)
        _Shallow("Shallow", Color) = (.06,.67,.67,1)
        _Edge("Crest", Color) = (.81,.98,.94,1)
        _Kind("Surface kind", Float) = 0
        _Island("Island center and radii", Vector) = (0,0,0,0)
        [NoScaleOffset] _Terrain("Authored ground", 2D) = "white" {}
        _UseTexture("Use authored ground", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Terrain);
            SAMPLER(sampler_Terrain);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _Shallow, _Edge;
                float4 _Island;
                float _Kind, _UseTexture;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }

            float2 CellOffset(float2 cell)
            {
                return frac(sin(float2(dot(cell, float2(127.1, 311.7)),
                    dot(cell, float2(269.5, 183.3)))) * 43758.5453);
            }

            half3 Lava(float2 uv, float time)
            {
                float2 p = uv * 18 + float2(.18, -.11) * time;
                p += .38 * sin(p.yx * .83);
                float2 cell = floor(p);
                float nearest = 8;
                float next = 8;
                [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float2 offset = float2(x, y);
                    float2 vectorToCell = offset + CellOffset(cell + offset) - frac(p);
                    float d = dot(vectorToCell, vectorToCell);
                    next = min(next, max(nearest, d));
                    nearest = min(nearest, d);
                }
                float crack = 1 - smoothstep(.018, .145, next - nearest);
                float glow = crack * (.74 + .26 * sin(p.x * .9 + p.y + time * .8));
                return lerp(_BaseColor.rgb * (.88 + nearest * .46), lerp(_Shallow.rgb, _Edge.rgb, glow), glow);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.uv;
                float time = _Time.y;
                if (_Kind == 1) return half4(Lava(uv, time), 1);
                float a = sin(uv.x * 38 + uv.y * 31 + sin(uv.y * 14) * 2.3);
                float b = sin(uv.y * 54 - uv.x * 24 + sin(uv.x * 21) * 1.7);
                if (_Kind == 2 || _Kind == 4)
                {
                    half3 sand = lerp(_BaseColor.rgb, _Shallow.rgb, .6 + .15 * a + .12 * b);
                    if (_UseTexture > .5)
                        sand = SAMPLE_TEXTURE2D(_Terrain, sampler_Terrain, uv).rgb * (.92 + .08 * a);
                    return half4(sand, 1);
                }

                float2 shore = (uv - .5 - _Island.xy) / max(_Island.zw, .001);
                float radius = length(shore);
                float hasIsland = step(.005, min(_Island.z, _Island.w));
                float shallows = hasIsland * (1 - smoothstep(.87, 1.48, radius));
                float wave = .5 + .24 * sin(a * 1.7 + time * 1.12) + .25 * sin(b * 1.9 - time * .78);
                half3 water = lerp(_BaseColor.rgb, _Shallow.rgb, saturate(.2 + .66 * shallows + .14 * wave));
                float streak = smoothstep(.78, .96, wave) * (.14 + .30 * shallows);
                float wash = hasIsland * (1 - smoothstep(.015, .085, abs(radius - 1.05 + a * .023)));
                float ice = _Kind == 3 ? .15 * smoothstep(.58, .94, a * b) : 0;
                return half4(lerp(water, _Edge.rgb, saturate(streak + .24 * wash + ice)), 1);
            }
            ENDHLSL
        }
    }
}
