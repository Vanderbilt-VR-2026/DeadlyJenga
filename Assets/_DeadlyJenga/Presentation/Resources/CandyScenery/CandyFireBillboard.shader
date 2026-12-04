// Fire v2 engulfing fire mass: an upright billboard playing the flipbook baked from the approved fire-v2 simulation
// (bake_v2_fire.py: flames + black smoke, 4x4 frames, PREMULTIPLIED alpha so the glow is kept as light). The bake
// is shown as it is. Each billboard starts at its own frame (from its position), plays at its own speed, and frames crossfade.
// The quad is flat, so CandyDisasterVisuals puts each fire area's build-up strength (0..1) in the instance's z scale.
Shader "Candy Tropical/Fire Billboard"
{
    Properties { _FireAtlas("Fire mass flipbook (4x4)",2D)="black"{} _Fps("Frames per second",Float)=12 _Glow("Flame brightness",Float)=1 _Fade("Fade",Range(0,1))=1 }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+6" "RenderType"="Transparent"}
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_FireAtlas); SAMPLER(sampler_FireAtlas);
            CBUFFER_START(UnityPerMaterial)
            float _Fps,_Glow,_Fade;
            CBUFFER_END
            struct A {float4 positionOS:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct V {float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;float seed:TEXCOORD1;float eye:TEXCOORD2;float growth:TEXCOORD3;UNITY_VERTEX_OUTPUT_STEREO};
            V vert(A i)
            {
                V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world=TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(world);o.uv=i.uv;o.eye=-TransformWorldToView(world).z;
                float3 origin=TransformObjectToWorld(float3(0,0,0));o.seed=frac(dot(origin.xz,float2(.173,.311)));
                o.growth=saturate(length(float3(UNITY_MATRIX_M._m02,UNITY_MATRIX_M._m12,UNITY_MATRIX_M._m22)));
                return o;
            }
            half4 Cell(float2 uv,uint k){k&=15u;float2 cell=float2(k&3u,3u-(k>>2u));return SAMPLE_TEXTURE2D(_FireAtlas,sampler_FireAtlas,(cell+saturate(uv)*.996+.002)/4);}
            half4 frag(V i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float speed=.8+.4*frac(i.seed*7.31);
                float phase=frac((_Time.y*_Fps*speed)/16.0+i.seed)*16.0;
                uint k0=min((uint)floor(phase),15u),k1=(k0+1u)&15u;
                half4 fire=lerp(Cell(i.uv,k0),Cell(i.uv,k1),frac(phase));
                // Soft base and sides so the sheet blends into blocks and its neighbours, and it fades out when the
                // viewer is right inside it. (A scene-depth soft edge hid the whole sheet, and costs a depth texture on Quest.)
                float soft=smoothstep(0,.05,i.uv.y)*smoothstep(0,.18,i.uv.x)*smoothstep(1,.82,i.uv.x)*smoothstep(1,.9,i.uv.y);
                soft*=saturate((i.eye-2.5)/6.0);
                float fade=_Fade*soft*i.growth;
                return half4(fire.rgb*_Glow*fade,fire.a*fade);
            }
            ENDHLSL
        }
    }
}
