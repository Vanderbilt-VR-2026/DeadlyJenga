// Far painted island chain: unlit and alpha-blended, with soft edges and haze so no card edge shows.
// uv0 samples the painting. uv1: x runs 0..1 along each arc, y from its foot to its top, z is its haze.
Shader "Candy Tropical/Far Horizon Strip"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Painted strip",2D)="black"{}
        _Haze("Extra haze for the whole strip",Range(0,1))=0
        _Mist("Extra mist at the waterline",Range(0,1))=.55
        _EdgeFade("Fade length at the arc ends",Range(.01,.5))=.14
        _FootFade("Fade height above the waterline",Range(.01,.5))=.07
        _HazeColor("Haze colour when fog is off",Color)=(.55,.80,.95,1)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-40" "IgnoreProjector"="True"}
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            half _Haze,_Mist,_EdgeFade,_FootFade;
            half4 _HazeColor;
            CBUFFER_END
            float _CandyOutage;
            struct A {float4 position:POSITION;float2 uv:TEXCOORD0;float3 arc:TEXCOORD1;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct V {float4 position:SV_POSITION;float2 uv:TEXCOORD0;float3 arc:TEXCOORD1;float fog:TEXCOORD2;UNITY_VERTEX_OUTPUT_STEREO};
            V vert(A i)
            {
                V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position=TransformObjectToHClip(i.position.xyz);
                o.uv=i.uv;o.arc=i.arc;o.fog=ComputeFogFactor(o.position.z);
                return o;
            }
            half4 frag(V i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 paint=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                half3 haze=unity_FogColor.rgb;
                #else
                half3 haze=_HazeColor.rgb;
                #endif
                // Soft silhouette: drop the faint halo, keep a smooth edge, and let the edge melt into haze.
                half alpha=smoothstep(.42,.86,paint.a);
                half3 color=lerp(haze,paint.rgb,smoothstep(.55,.95,paint.a));
                // Distance haze, thicker near the water so the foot of the chain dissolves into sea mist.
                half mist=(1-smoothstep(0,.42,i.arc.y))*_Mist;
                half amount=saturate(i.arc.z+_Haze);
                color=lerp(color,haze,saturate(amount+mist*(1-amount)));
                // No hard card edges: fade the arc ends and the very bottom.
                alpha*=smoothstep(0,_EdgeFade,i.arc.x)*smoothstep(0,_EdgeFade,1-i.arc.x);
                alpha*=smoothstep(0,_FootFade,i.arc.y);
                color*=lerp(1,.025,saturate(_CandyOutage));
                return half4(MixFog(color,i.fog),alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
