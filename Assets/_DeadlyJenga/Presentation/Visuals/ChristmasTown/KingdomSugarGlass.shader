Shader "DeadlyJenga/Kingdom Sugar Glass"
{
    Properties
    {
        _Tint ("Amber glass", Color) = (1,.46,.09,1)
        _VillagePrints ("Village enamel prints", 2D) = "white" {}
        _PaintedGlass ("Painted sugar glass", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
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
                float4 display:TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 positionCS:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                half fog:TEXCOORD2;
                float4 display:TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            TEXTURE2D(_VillagePrints);
            SAMPLER(sampler_VillagePrints);
            TEXTURE2D(_PaintedGlass);
            SAMPLER(sampler_PaintedGlass);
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
                half edge=Pow4(1-saturate(abs(dot(n,view))));
                float2 pane=abs(n.x)>abs(n.z) ? i.world.zy : i.world.xy;
                float ridge=sin(pane.x*12+sin(pane.y*4)*1.9);
                float seeds=sin(pane.x*28+pane.y*35)*cos(pane.y*27-pane.x*14);
                float glow=saturate(.67+.075*ridge+.10*seeds);
                half3 color=lerp(_Tint.rgb*.48,half3(1.35,.94,.47),glow);
                if (i.display.z > .5)
                {
                    float2 uv = saturate(i.display.xy);
                    // Measure in pane heights so the painted motif keeps its original proportions.
                    float aspect = max(.01, i.display.w);
                    float size = min(.43, aspect * .84);
                    float2 printUV = float2((uv.x-.5)*aspect/size+.5, (uv.y-.055)/size);
                    float2 margin = min(printUV, 1-printUV);
                    float ink = smoothstep(0, .12, min(margin.x, margin.y));
                    float2 sampleUV = saturate(printUV);
                    float2 tile = float2(i.display.z == 2 || i.display.z == 4, i.display.z <= 2);
                    float2 atlasUV = (tile + .015 + sampleUV*.97)*.5;
                    half3 enamel;
                    if (i.display.z > 4.5)
                    {
                        float artwork = round(i.display.z) - 5;
                        float2 panel = float2(fmod(artwork,4), 3-floor(artwork/4));
                        enamel = SAMPLE_TEXTURE2D(_VillagePrints, sampler_VillagePrints, (panel+.026+sampleUV*.948)*.25).rgb;
                    }
                    else enamel = SAMPLE_TEXTURE2D(_PaintedGlass, sampler_PaintedGlass, atlasUV).rgb;
                    float distanceToEdge = min(min(uv.x,1-uv.x)*aspect, min(uv.y,1-uv.y));
                    float border = .043*min(aspect,1);
                    half light = saturate(.75-.45*length((uv-float2(.48,.38))*float2(1,1.2))+.035*ridge);
                    half3 glass = lerp(half3(.46,.16,.037), half3(1.10,.69,.26), light);
                    color = lerp(glass, half3(.065,.022,.008)+enamel*half3(1.36,1.16,1.01), ink);
                    half3 casing = lerp(half3(.105,.039,.018), half3(.58,.29,.095),
                                        smoothstep(.16,.52,distanceToEdge/border));
                    color = lerp(casing,color,smoothstep(.72,1.25,distanceToEdge/border));
                    color += .010*seeds;
                }
                color+=half3(.27,.30,.34)*edge;
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
