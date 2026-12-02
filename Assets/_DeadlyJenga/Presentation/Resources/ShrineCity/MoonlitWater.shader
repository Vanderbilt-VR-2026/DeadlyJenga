Shader "DeadlyJenga/Shrine City/Moonlit Water"
{
    Properties
    {
        _Panorama("Lake horizon", 2D)="black"{}
        _Spectrum("Water spectrum", 2D)="gray"{}
        _MarshBanks("Authored shore mask", 2D)="black"{}
        _Lake("Map origin and authored waterline", Vector)=(0,0,260,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "LanternLake.hlsl"
            TEXTURE2D(_Panorama); SAMPLER(sampler_Panorama);
            TEXTURE2D(_Spectrum); SAMPLER(sampler_Spectrum);
            TEXTURE2D(_MarshBanks); SAMPLER(sampler_MarshBanks);
            CBUFFER_START(UnityPerMaterial)
            float4 _Lake;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(input.positionOS.xyz);
                // Optical waterline. Map water queries and the water surface transform retain their original height.
                float2 p=o.world.xz-_Lake.xy;
                o.world.y-=.205;
                o.world.y+=(sin(dot(p,float2(.31,.17))-_Time.y*.71)*.027+
                            sin(dot(p,float2(-.13,.51))-_Time.y*.94)*.016)*saturate(1-length(p)/_Lake.z);
                o.positionCS=TransformWorldToHClip(o.world);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p=i.world.xz-_Lake.xy;
                clip(_Lake.z-length(p));
                float3 eye=GetCameraPositionWS();
                float3 view=normalize(eye-i.world);
                float time=_Time.y;
                float range=distance(eye,i.world);
                float2 swellUV = float2(dot(p,float2(.94,.34)),dot(p,float2(-.34,.94)));
                float2 rippleUV = float2(dot(p,float2(.63,-.78)),dot(p,float2(.78,.63)));
                float4 swell = SAMPLE_TEXTURE2D(_Spectrum,sampler_Spectrum,
                    swellUV*float2(.030,.048)+float2(.009,.004)*time);
                float4 ripples = SAMPLE_TEXTURE2D(_Spectrum,sampler_Spectrum,
                    rippleUV*float2(.107,.177)+float2(-.019,.011)*time+(swell.rg-.5)*.085);
                float2 bankUV = .5+p/280;
                float2 bank = SAMPLE_TEXTURE2D(_MarshBanks,sampler_MarshBanks,bankUV).rg;
                bank *= step(max(abs(p.x),abs(p.y)),139.0);
                float openLake = smoothstep(45,145,length(p))*(1-bank.x);
                float2 slope = (swell.rg-.5)*lerp(.037,.088,openLake)
                    +(ripples.rg-.5)*lerp(.018,.047,openLake)*(1-smoothstep(32,115,range));
                float3 normal=normalize(float3(slope.x,1,slope.y));
                float3 reflection=reflect(-view,normal);
                float3 sky=LakeSky(i.world,reflection,_Lake,TEXTURE2D_ARGS(_Panorama,sampler_Panorama));
                float grazing=pow(1-saturate(dot(view,normal)),3);
                float3 deep = float3(.010,.029,.048);
                float3 shore = float3(.018,.041,.040);
                float3 water = lerp(shore,deep,smoothstep(39,152,length(p)));
                float speckle = smoothstep(.21,.79,swell.b*.73+ripples.b*.27);
                float bankFade = bank.x*(.23+.77*speckle);
                water = lerp(water,float3(.027,.039,.035),bankFade*.58);
                float crest = smoothstep(.49,.87,swell.b*.67+ripples.b*.33);
                float3 color = lerp(water,sky,.10+.54*grazing);
                color += float3(.009,.015,.025)*crest*(.15+.85*openLake);
                color += float3(.004,.007,.006)*bank.y*crest*speckle;
                float3 moon = normalize(float3(_Lake.x-.65*_Lake.z,_Lake.w+26,_Lake.y+.76*_Lake.z)-i.world);
                float glint = pow(saturate(dot(normal,normalize(moon+view))),440)*(.35+.65*ripples.a);
                color += float3(.59,.44,.27)*glint;

                float amber = 0;
                float2 facing = view.xz * rsqrt(max(dot(view.xz,view.xz),.0001));
                float2 across = float2(-facing.y,facing.x);
                [unroll] for (int lamp=0;lamp<8;lamp++)
                {
                    float4 source = ShrineLamps[lamp];
                    float2 d = p-source.xz;
                    float along = dot(d,facing);
                    float crosswise = dot(d,across) + (ripples.r-.5)*.75;
                    float weight = smoothstep(-.6,.9,along)*(1-smoothstep(1.6,8.0,along));
                    amber += exp2(-crosswise*crosswise*1.45)*weight*source.w;
                }
                color += float3(.72,.26,.059)*amber*(.29+.71*grazing)
                         *lerp(.24,1,smoothstep(.30,.78,ripples.a));
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
