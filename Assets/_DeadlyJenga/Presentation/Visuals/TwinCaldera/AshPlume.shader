Shader "DeadlyJenga/Caldera/AshPlume"
{
    // A soft, rolling ash column. Each plume is a vertical strip that turns to face the
        // camera: uv.x runs across (-1..1), uv.y up (0..1), uv2 = (half width, glow, site seed).
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-50" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CalderaNoise.cginc"
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; float3 shape:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Data { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float2 shape:TEXCOORD1; float fog:TEXCOORD2; float seed:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };

            Data vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v); Data o; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 axis=TransformObjectToWorld(v.vertex.xyz);
                float3 toCam=_WorldSpaceCameraPos-axis; toCam.y=0;
                float3 side=normalize(cross(float3(0,1,0),normalize(toCam+float3(.001,0,0))));
                float3 world=axis+side*v.uv.x*v.shape.x;
                float3 d=world-_WorldSpaceCameraPos; float len=length(d);
                float pulled=len>400?400+(len-400)*.45:len;
                world=_WorldSpaceCameraPos+d*(pulled/max(len,.001));
                o.pos=TransformWorldToHClip(world);
                o.uv=v.uv; o.shape=v.shape.xy; o.fog=ComputeFogFactor(o.pos.z);
                o.seed=v.shape.z;
                return o;
            }

            half4 frag(Data i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t=i.uv.y;
                float2 p=float2(i.uv.x*1.58,t*4.65-_Time.y*.13)+i.seed*float2(13.7,8.9);
                float2 swirl=float2(noise2(p*.73+9),noise2(p*.88-7))-.5;
                float billow=strata(p+swirl*.91);
                float fine=noise2(p*4.2+swirl*2.4);
                float rootWidth=lerp(.41,1,smoothstep(0,.26,t));
                float x=abs(i.uv.x/rootWidth+swirl.x*.20);
                float edge=1-smoothstep(.16+.43*billow,1,x);
                float body=edge*smoothstep(0,.016,t)*(1-smoothstep(.58,1,t));
                float clump=smoothstep(.25,.69,billow*.82+fine*.18);
                float density=saturate(body*(.29+.85*clump));
                float rim=saturate(.54+billow*.48-i.uv.x*.21);
                float3 smoke=lerp(float3(.025,.013,.035),float3(.13,.061,.111),rim);
                smoke+=i.shape.y*float3(.97,.16,.022)*exp(-t*26)*(.51+.49*billow);
                return half4(lerp(smoke,MixFog(smoke,i.fog),.28),density);
            }
            ENDHLSL
        }
    }
}
