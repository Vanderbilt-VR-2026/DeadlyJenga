// Molten lava sea for Twin Caldera, built like the candy ocean: a static grid with slow
// swells in the vertex shader. The colour comes from a temperature value: cooled crust
// rafts drift on top, cracks and open channels glow from red up to yellow-white.
Shader "DeadlyJenga/Caldera/Lava"
{
    Properties
    {
        _PlateSize("Crust raft size (m)",Float)=2.45
        _Drift("Drift XZ (m/s)",Vector)=(.48,-.19,0,0)
        _Warp("Current bend (m)",Float)=21
        _SwellHeight("Swell height (m)",Range(0,.4))=.13
        _SwellSpeed("Swell speed",Range(0,1))=.35
        _SwellExtent("Detailed swell extent (m)",Float)=110
        _Glow("Glow strength",Range(0,3))=1
        _ShieldFoot("Left cone footprint (center XZ, half size)",Vector)=(-23,1.5,19,27)
        _SpireFoot("Right cone footprint (center XZ, half size)",Vector)=(22.6,4.6,17,24)
        _ShoreHeat("Heat where rock meets lava",Range(0,1))=.31
        _ShoreFalloff("Shore glow falloff (m)",Float)=7
        [NoScaleOffset] _SkyPanorama("Ash horizon panorama", 2D) = "gray" {}
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            Name "Lava"
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CalderaNoise.cginc"
            CBUFFER_START(UnityPerMaterial)
            float4 _Drift,_ShieldFoot,_SpireFoot;
            float _PlateSize,_Warp,_SwellHeight,_SwellSpeed,_SwellExtent,_Glow,_ShoreHeat,_ShoreFalloff;
            CBUFFER_END
            TEXTURE2D(_SkyPanorama);
            SAMPLER(sampler_SkyPanorama);
            struct Attributes{float4 positionOS:POSITION;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct Varyings{float4 positionCS:SV_POSITION;float3 world:TEXCOORD0;float3 normal:TEXCOORD1;float fog:TEXCOORD2;UNITY_VERTEX_OUTPUT_STEREO};

            // Thick lava rolls slowly: long, low swells with no chop.
            void Swell(float2 direction,float wavelength,float amplitude,float2 p,float time,inout float height,inout float2 slope)
            {
                float k=6.2831853/wavelength,phase=k*dot(direction,p)-time*sqrt(9.81*k)*.18;
                float s,c;sincos(phase,s,c);
                height+=amplitude*s;slope+=direction*amplitude*k*c;
            }
            Varyings vert(Attributes i)
            {
                Varyings o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world=TransformObjectToWorld(i.positionOS.xyz);
                float fade=1-smoothstep(_SwellExtent*.7,_SwellExtent,max(abs(world.x),abs(world.z)));
                float a=_SwellHeight*fade,t=_Time.y*_SwellSpeed,height=0;float2 slope=0;
                Swell(float2(.83,.55),23,a*.55,world.xz,t,height,slope);
                Swell(float2(-.42,.91),14,a*.30,world.xz,t*.9,height,slope);
                Swell(float2(.17,-.98),37,a*.35,world.xz,t*.7,height,slope);
                world.y+=height;
                o.world=world;o.normal=normalize(float3(-slope.x,1,-slope.y));
                o.positionCS=TransformWorldToHClip(world);o.fog=ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float RoundBox(float2 p,float4 box,float radius)
            {
                float2 d=abs(p-box.xy)-(box.zw-radius);
                return length(max(d,0))+min(max(d.x,d.y),0)-radius;
            }
            float3 HeatColor(float t)
            {
                float3 color = lerp(float3(.062,.006,.008),float3(.76,.049,.003),smoothstep(.09,.46,t));
                color = lerp(color,float3(1.55,.25,.008),smoothstep(.39,.72,t));
                color = lerp(color,float3(2.4,.70,.045),smoothstep(.70,.94,t));
                color = lerp(color,float3(3.2,1.35,.25),smoothstep(.92,1.08,t));
                return color * _Glow;
            }

            half4 frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 world = i.world.xz;
                float time = _Time.y;
                float eye = distance(i.world,_WorldSpaceCameraPos);
                float2 broad = world * .027;
                float2 bend = float2(noise2(broad),noise2(broad+float2(34,17))) - .5;
                float2 current = world + bend * _Warp;
                // Bounded cross-current motion prevents the spatial warp stretching with uptime.
                float2 moving = current - _Drift.xy*time + float2(bend.y,-bend.x)*sin(time*.14)*2.4;
                float2 ridges = float2(current.x*.020,current.y*.038);
                float banks = abs(noise2(ridges) + (noise2(ridges*2.35+17)-.5)*.52 - .52);
                float river = 1-smoothstep(.028,.145,banks);
                float shore = min(RoundBox(world,_ShieldFoot,9),RoundBox(world,_SpireFoot,9));
                float rim = _ShoreHeat * exp(-abs(shore)/max(.5,_ShoreFalloff));
                float opening = saturate(river*.67+rim*.56);

                // Stretch and break the crust along the current. The moving creases
                // kink at both scales, so individual cells do not read as a grid.
                float2 folded = float2(moving.x*.72,moving.y*1.16);
                folded += (float2(noise2(moving*.39),noise2(moving*.43+12))-.5)*2.05;
                float2 p = folded / max(.5,_PlateSize);
                float2 cell = floor(p), f = frac(p);
                float closest = 8, next = 8, age = 0;
                [unroll] for (int x=-1; x<=1; x++)
                [unroll] for (int y=-1; y<=1; y++)
                {
                    float2 offset = float2(x,y);
                    float2 id = cell + offset;
                    float2 delta = offset + .09 + .82*float2(hash21(id),hash21(id+57)) - f;
                    float dist = dot(delta,delta);
                    if (dist < closest)
                    {
                        next = closest;
                        closest = dist;
                        age = hash21(id+113);
                    }
                    else next = min(next,dist);
                }
                float edge = next-closest;
                float crease = edge + (noise2(moving*1.43)-.5)*.13;
                float aa = max(.006,fwidth(crease)*1.25);
                float fissureField = noise2(moving*.24+17);
                float width = lerp(.012,.121,opening)*lerp(.48,1.42,fissureField);
                float cracks = 1-smoothstep(width,width+aa,crease);
                float warmEdges = 1-smoothstep(width,width+.26,crease);
                float churn = noise2(float2(moving.x*.41,moving.y*1.43)+float2(time*.18,-time*.41));
                float flowRibbons = noise2(float2(moving.x*.16,moving.y*.67)+float2(0,-time*.23));
                float stripped = smoothstep(.37,.72,opening-age*.57+flowRibbons*.16);
                float cooling = smoothstep(.28,.74,age + .29 * flowRibbons - .36 * opening);
                float islands = smoothstep(.27,.69,churn*.62 + age*.38 + .12*noise2(moving*.83));
                float molten = max(cracks * (1 - .68 * cooling), stripped * islands * (.33+.50*warmEdges));
                float detail = 1-smoothstep(135,580,eye);
                float grain = noise2(moving*3.6);
                float temperature = .21 + .34*opening + .23*churn + .24*flowRibbons;
                float2 foam = moving*.7;
                float2 bubbleCell = floor(foam);
                float pulse = frac(time*.44+hash21(bubbleCell));
                float bubbleRadius = .10+pulse*.19;
                float bubbleDistance = length(frac(foam)-.5);
                float pop = (1-smoothstep(.018,.055,abs(bubbleDistance-bubbleRadius)))*(1-pulse);
                temperature += .14*pop*detail*smoothstep(.47,.75,opening);
                float3 melt = HeatColor(temperature)*float3(1.31,.54,.30);
                float3 crust = float3(.030,.012,.021) * (.55+.66*grain+.47*age);
                crust += HeatColor(.14+warmEdges*.23) * warmEdges * .22;
                float3 normal = normalize(i.normal+float3(grain-.5,0,churn-.5)*.18*detail);
                float3 view = normalize(_WorldSpaceCameraPos-i.world);
                float glancing = pow(1-saturate(dot(normal,view)),4);
                crust += glancing * float3(.060,.020,.028);
                float emberBed=smoothstep(.37,.85,opening)*smoothstep(.42,.81,flowRibbons);
                float3 closeColor = lerp(crust,melt,molten);
                closeColor += float3(.41,.022,.002)*emberBed*(.26+.74*warmEdges);
                float farThread = smoothstep(.45,.86,flowRibbons*.58+churn*.42);
                float3 farColor = lerp(float3(.058,.010,.019),HeatColor(.43+.31*opening)*float3(1,.57,.36),
                    .10 + opening*(.19+.63*farThread));
                float3 color = lerp(farColor,closeColor,detail);
                float ash = calderaAsh(_WorldSpaceCameraPos,i.world);
                color = lerp(color,float3(.19,.048,.053),ash*.26);
                color = lerp(color,MixFog(color,i.fog),.42);
                if (eye > 160)
                {
                    float2 uv = calderaSkyUV(-view);
                    float3 sky = SAMPLE_TEXTURE2D_LOD(_SkyPanorama,sampler_SkyPanorama,uv,1).rgb;
                    float3 horizon = SAMPLE_TEXTURE2D_LOD(_SkyPanorama,sampler_SkyPanorama,
                        float2(uv.x,calderaHorizonLatitude),1).rgb;
                    sky = lerp(sky,horizon,calderaHorizonBlend(-view.y));
                    color = lerp(color,sky*calderaSkyTint(-view.y),smoothstep(260,1150,eye));
                }
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
