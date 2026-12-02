Shader "DeadlyJenga/Kingdom Sugar Glass"
{
    Properties { _Tint ("Amber glass", Color) = (1,.46,.09,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input
            {
                float4 positionOS:POSITION;
                float3 normalOS:NORMAL;
                float3 display:TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 positionCS:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                half fog:TEXCOORD2;
                float3 display:TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            CBUFFER_END
            Output Vert(Input i)
            {
                Output o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.display=i.display;
                o.world=TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(i.normalOS);
                o.fog=ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n=normalize(i.normal);
                half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                half edge=Pow4(1-saturate(dot(n,view)));
                float2 pane=abs(n.x)>abs(n.z) ? i.world.zy : i.world.xy;
                float ridge=sin(pane.x*12+sin(pane.y*4)*1.9);
                float seeds=sin(pane.x*28+pane.y*35)*cos(pane.y*27-pane.x*14);
                float glow=saturate(.67+.075*ridge+.10*seeds);
                half3 color=lerp(_Tint.rgb*.48,half3(1.35,.94,.47),glow);
                if (i.display.z > .5)
                {
                    float2 uv = saturate(i.display.xy);
                    float reveal = smoothstep(0, .12, min(min(uv.x, 1-uv.x), min(uv.y, 1-uv.y)));
                    float lamp = exp2(-8 * dot(uv-float2(.62,.57), uv-float2(.62,.57)));
                    color = lerp(half3(.38,.12,.035), half3(1.30,.78,.32), .28 + .68*lamp);
                    color *= .66 + .34 * reveal;
                    if (i.display.z > 1.5 && i.display.z < 2.5)
                    {
                        // Two rows of preserve jars, each with a shoulder and a short lid.
                        float2 jar = float2(frac(uv.x*5)-.5, frac(uv.y*3.5));
                        float radius = lerp(.30,.19,smoothstep(.46,.62,jar.y));
                        float jars = (1-smoothstep(radius-.03,radius+.03,abs(jar.x))) *
                            smoothstep(.12,.16,jar.y)*(1-smoothstep(.65,.69,jar.y));
                        float shelf = 1-smoothstep(.09,.14,jar.y);
                        color *= lerp(half3(1,1,1), half3(.58,.27,.14), max(jars,shelf)*(1-smoothstep(.53,.59,uv.y)));
                    }
                    else if (i.display.z > 2.5)
                    {
                        float2 hearth = (uv-float2(.5,.23))*float2(2.6,3.2);
                        float arch = 1-smoothstep(.93,1,length(hearth));
                        color *= 1-.65*arch;
                        float coals = exp2(-10*dot(hearth,hearth*float2(.5,2)));
                        color += half3(1,.32,.046)*coals;
                    }
                    else
                    {
                        float hem = .10 + .18*uv.y*uv.y;
                        float curtain = 1-smoothstep(hem,hem+.025,min(uv.x,1-uv.x));
                        color *= lerp(half3(1,1,1),half3(.56,.32,.24),curtain);
                    }
                    color += .025*ridge + .014*seeds;
                }
                color+=half3(.27,.30,.34)*edge;
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
