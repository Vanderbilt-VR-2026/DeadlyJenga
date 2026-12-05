// Sea life splash marks (Q99): a ripple ring, a foam patch and a rising water sheet, all drawn on pooled
// particles. Unlit, no textures, no camera depth and no lights, so it costs the same on Quest as on PC.
// _Mode: 0 = ripple ring, 1 = foam patch, 2 = water sheet. The particle colour carries tint and fade.
Shader "DeadlyJenga/Sea Life Splash"
{
    Properties { _Mode("Mark (0 ring, 1 foam, 2 sheet)", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+60" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Mode;
            struct A { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.uv = i.uv; o.color = i.color;
                return o;
            }
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 a = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(a), hash(a + float2(1, 0)), f.x), lerp(hash(a + float2(0, 1)), hash(a + 1), f.x), f.y);
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.uv - .5;
                float r = length(p) * 2, alpha;
                if (_Mode < .5)
                {
                    // A broken white ring of churned water with a faint disturbed disc inside it.
                    float n = noise(float2(atan2(p.y, p.x) * 3.5 + 7, r * 4));
                    float band = 1 - smoothstep(0, .1 + .06 * n, abs(r - .84));
                    float inside = (1 - smoothstep(.15, .84, r)) * .22 * n;
                    alpha = saturate(band * (.55 + .45 * n) + inside) * step(r, 1);
                }
                else if (_Mode < 1.5)
                {
                    // Lacy foam: blotches that thin out toward a ragged edge.
                    float n = noise(i.uv * 7) * .6 + noise(i.uv * 19 + 3) * .4;
                    float edge = 1 - smoothstep(.4, 1, r + (.5 - n) * .45);
                    alpha = edge * smoothstep(.28, .6, n + .12);
                }
                else
                {
                    // A sheet of white water: soft sides, solid base, a ragged top that tears into spray.
                    float n = noise(float2(i.uv.x * 5, i.uv.y * 3 + 11));
                    float side = 1 - smoothstep(.22, .5, abs(p.x) + (.5 - n) * .14);
                    float top = 1 - smoothstep(.5, 1, i.uv.y + (n - .5) * .4);
                    alpha = side * top * smoothstep(0, .1, i.uv.y) * (.65 + .35 * n);
                }
                return half4(i.color.rgb, i.color.a * alpha);
            }
            ENDHLSL
        }
    }
}
