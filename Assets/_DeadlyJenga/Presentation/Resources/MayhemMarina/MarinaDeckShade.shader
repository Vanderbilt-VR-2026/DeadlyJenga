Shader "DeadlyJenga/Marina/FilteredDaylight"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-90" "RenderType"="Transparent" }
        Pass
        {
            Blend DstColor Zero
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Input { float4 position : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 position : SV_POSITION; float2 deck : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Output Vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(v.position.xyz);
                o.deck = v.position.xz;
                return o;
            }
            half4 Frag(Output i) : SV_Target
            {
                // The sun comes from the open left side of the pavilion.
                float2 p = i.deck;
                float arch = 1 - saturate((p.x - 4) * (p.x - 4) * .014);
                half shade = smoothstep(-5.8,-2.2,p.x) * smoothstep(-.9,1.7,p.y - arch);
                shade *= 1 - smoothstep(7.2,7.83,abs(p.x));
                float stripe = (p.y - .65 * arch) / 1.3416;
                half soft = min(.235, .105 + fwidth(stripe));
                half band = smoothstep(.25 - soft, .25 + soft, abs(frac(stripe) - .5));
                half3 filterColor = lerp(half3(.76,.79,.86), half3(.48,.64,.73), band);
                // Diffuse contact at the fixed plinth and cabinet bases.
                float2 d = max(abs(p - float2(0,8.62)) - 1.24, 0);
                half contact = 1 - smoothstep(0,.68,length(d));
                contact = max(contact, smoothstep(9.8,10.9,p.y) * (1 - smoothstep(5.6,6.3,abs(p.x))));
                return half4(lerp(1.0, filterColor, shade) * (1 - .32 * contact), 1);
            }
            ENDHLSL
        }
    }
}
