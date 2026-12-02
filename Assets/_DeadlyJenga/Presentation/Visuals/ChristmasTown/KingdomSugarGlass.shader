Shader "DeadlyJenga/Kingdom Sugar Glass"
{
    Properties
    {
        _Tint ("Amber glass", Color) = (1,.46,.09,1)
        _PaintedGlass ("Painted sugar glass", 2D) = "white" {}
    }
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
                    // Each quadrant is an enamel design on glass. The frame and sill are solid geometry.
                    float2 tile = float2(i.display.z == 2 || i.display.z == 4, i.display.z <= 2);
                    float2 atlasUV = (tile + .015 + uv*.97)*.5;
                    // Plain panes take a quiet swatch of the same hand-painted honey glass.
                    if (i.display.z > 4.5) atlasUV = float2(.21,.85) + (uv-.5)*float2(.14,.12);
                    half3 enamel = SAMPLE_TEXTURE2D(_PaintedGlass, sampler_PaintedGlass, atlasUV).rgb;
                    color = half3(.09,.026,.008) + enamel * half3(1.52,1.24,1.04);
                    if (i.display.z > 4.5)
                    {
                        half softLight = saturate(1-length((uv-float2(.58,.45))*float2(.86,1.18)));
                        color = lerp(color*.62, half3(1.18,.73,.30), .24+.49*softLight);
                    }
                    color *= .79 + .21*reveal;
                    color += .025*ridge + .014*seeds;
                }
                color+=half3(.27,.30,.34)*edge;
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
