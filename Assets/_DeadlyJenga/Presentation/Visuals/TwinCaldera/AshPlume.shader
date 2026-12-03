Shader "DeadlyJenga/Caldera/AshPlume"
{
    Properties { [NoScaleOffset] _AshNoise("Ash density lattice", 3D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-50" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE3D(_AshNoise); SAMPLER(sampler_AshNoise);
            struct Input { float4 vertex:POSITION; float4 origin:TEXCOORD0; float4 shape:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Data { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float4 vent:TEXCOORD1; float4 shape:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            float4 skylineClip(float3 world)
            {
                float3 d=world-_WorldSpaceCameraPos;
                float len=max(.001,length(d));
                return TransformWorldToHClip(_WorldSpaceCameraPos+d*(min(len,400)+max(0,len-400)*.45)/len);
            }
            Data vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v); Data o; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(v.vertex.xyz);
                o.vent=float4(TransformObjectToWorld(v.origin.xyz),v.origin.w);
                o.shape=v.shape; o.pos=skylineClip(o.world);
                return o;
            }
            float cloudNoise(float3 p)
            {
                return SAMPLE_TEXTURE3D_LOD(_AshNoise,sampler_AshNoise,p/32,0).r;
            }
            struct Pixel { half4 color:SV_Target; float depth:SV_Depth; };
            Pixel frag(Data i)
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 ray=normalize(i.world-_WorldSpaceCameraPos);
                float3 pos=(i.world-i.vent.xyz)/i.vent.w;
                float seed=frac(dot(i.vent.xz,float2(.01273,.0319)));
                float3 sun=GetMainLight().direction;
                float3 lightColor=GetMainLight().color;
                float travelled=0, alpha=0, firstHit=-1;
                float3 color=0;
                [loop] for(int k=0;k<72;k++)
                {
                    float3 q=pos+ray*travelled;
                    if(q.y<-.016 || q.y>1.021 || travelled>1.7 || alpha>.985) break;
                    float h=saturate(q.y);
                    float2 axis=i.shape.xy*h*h + .045*h*float2(sin(h*9+seed*15),cos(h*7+seed*19));
                    float width=.014+i.shape.z*(.14*h+.85*smoothstep(.10,.83,h));
                    width*=1+.14*sin(h*(15+8*seed)+seed*29);
                    float2 offset=q.xz-axis;
                    float radial=length(offset);
                    float skip=radial-width*1.52;
                    if(skip>.009){travelled+=max(.006,skip*.62);continue;}
                    float3 flow=q*24+seed*19;
                    flow.y-=_Time.y*(.17+seed*.11);
                    float3 warp=float3(cloudNoise(flow*.53+9),cloudNoise(flow*.53+27),cloudNoise(flow*.53-11))-.5;
                    flow+=warp*2.1;
                    float coarse=cloudNoise(flow);
                    float fine=cloudNoise(flow*2.56+.85*coarse);
                    float curl=1-abs(fine*2-1);
                    float fluff=coarse*.54+curl*.30+cloudNoise(flow*5.11)*.16;
                    // Expanding, overlapping billows round off both the shoulder and the crown.
                    float waist=.014+.095*h;
                    float stem=length(offset)/waist;
                    float nearest=stem;
                    float3 rounded=float3(offset.x/waist,.12,offset.y/waist);
                    [unroll] for(int l=0;l<5;l++)
                    {
                        float layer=(l+1)*.165;
                        float phase=seed*31+l*2.4;
                        float2 shift=i.shape.xy*layer*layer+
                            float2(sin(phase),cos(phase*1.3))*layer*i.shape.z*.29;
                        float radius=i.shape.z*(.13+layer*.77);
                        float3 sphere=float3((q.x-shift.x)/radius,(q.y-layer)/(.115+.082*layer),
                            (q.z-shift.y)/radius);
                        float dist=length(sphere);
                        if(dist<nearest){nearest=dist;rounded=sphere;}
                    }
                    float edge=1.00+(fluff-.50)*1.72;
                    float density=saturate((edge-nearest)*3.4)*smoothstep(-.012,.012,q.y)
                        *(1-smoothstep(.88,1.0,h));
                    float stepSize=lerp(.005,.021,h);
                    float opacity=1-exp(-density*stepSize/(width*.25));
                    if(opacity>.001)
                    {
                        if(firstHit<0) firstHit=travelled;
                        float3 normal=normalize(rounded
                            +float3(coarse-.5,fine-.5,cloudNoise(flow+7)-.5)*1.4);
                        float lightDensity=cloudNoise(flow+sun*1.37);
                        float exposure=saturate(.23+.69*dot(normal,sun)+.83*(fluff-lightDensity));
                        float3 ash=float3(.005,.006,.011)+pow(exposure,1.7)*lightColor*float3(.21,.21,.24) + saturate(normal.y)*float3(.007,.009,.018);
                        float ventLight = exp(-h*11)*i.shape.w*(.39+.61*coarse);
                        ash+=float3(2.63,.59,.041)*ventLight;
                        ash += float3(.32,.032,.006)*exp(-h*5.7)*saturate(dot(normal,-sun)*.6+.35);
                        float haze=1-exp(-distance(i.vent.xyz,_WorldSpaceCameraPos)*.00073);
                        ash=lerp(ash,float3(.038,.016,.026),haze*.58);
                        color+=(1-alpha)*opacity*ash;
                        alpha+=(1-alpha)*opacity;
                    }
                    travelled+=stepSize;
                }
                clip(alpha-.009);
                float4 hit=skylineClip(i.world+ray*firstHit*i.vent.w);
                Pixel o; o.depth=hit.z/hit.w;
                #if defined(SHADER_API_GLCORE) || defined(SHADER_API_GLES3)
                o.depth=o.depth*.5+.5;
                #endif
                o.color=half4(color,alpha); return o;
            }
            ENDHLSL
        }
    }
}
