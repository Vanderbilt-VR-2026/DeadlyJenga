Shader "DeadlyJenga/Caldera/AshPlume"
{
    Properties { [NoScaleOffset] _Column("Eruption column", 2D) = "white" {} }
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
            TEXTURE2D(_Column);
            SAMPLER(sampler_Column);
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
                float wisps=noise2(p*8.3+swirl*4.1);
                float pulse = pow(.5+.5*sin(_Time.y*.85+i.seed),3);
                float mirror = frac(i.seed*.37) < .5 ? -1 : 1;
                float2 uv = float2(.5+mirror*i.uv.x*.5,t);
                // The fountain sits at 44 percent of the source image width.
                float variant = step(.5,frac(i.seed*1.73));
                float drift = sin(t*9-_Time.y*.49+i.seed)*.017;
                uv += float2(drift + swirl.x*.023, (billow-.5)*.030) * smoothstep(0,.15,t);
                uv = saturate(uv);
                uv.x = (uv.x + variant)*.5;
                half4 column = SAMPLE_TEXTURE2D(_Column,sampler_Column,uv);
                float density = smoothstep(.025,.91,column.a) * (.69+.22*billow+.09*fine);
                float3 smoke = lerp(column.rgb * float3(.73,.60,.70),float3(.083,.043,.069),.25) * (.81+.36*billow);
                float vent = exp(-t*(17-4*pulse));
                smoke += float3(2.2,.32,.027)*vent*(.3+pulse)*i.shape.y;
                // Six staggered incandescent clasts rise and fall across the vent.
                float sparks = 0;
                [unroll] for (int k=0;k<6;k++)
                {
                    float seed = hash21(float2(k+1,i.seed));
                    float age = frac(_Time.y*(.28+.17*seed)+seed*8);
                    float2 path = float2((seed-.5)*1.52*age,
                        (.15+.21*seed)*4*age*(1-age));
                    float2 delta = (i.uv-float2(path.x,path.y))*float2(1,2.6);
                    sparks += (1-smoothstep(.006,.020,length(delta)))*(1-age);
                }
                float ember = saturate(sparks*i.shape.y);
                smoke = lerp(smoke,float3(3.7,.73,.09),ember);
                return half4(lerp(smoke,MixFog(smoke,i.fog),.23),max(density,ember));
            }
            ENDHLSL
        }
    }
}
