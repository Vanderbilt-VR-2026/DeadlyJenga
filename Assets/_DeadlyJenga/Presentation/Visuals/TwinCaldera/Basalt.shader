Shader "DeadlyJenga/Caldera/Basalt"
{
    Properties
    {
        [NoScaleOffset] _Cleavage("Sheared basalt albedo, relief, roughness", 2D) = "gray" {}
        [NoScaleOffset] _RockSurface("Basalt albedo, relief, roughness", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CalderaNoise.cginc"

            TEXTURE2D(_RockSurface);
            SAMPLER(sampler_RockSurface);
            TEXTURE2D(_Cleavage);

            float _CalderaLavaLevel, _CalderaCurrentWarp;

            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 kind : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Data
            {
                float4 pos : SV_POSITION;
                float3 stone : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 world : TEXCOORD2;
                float3 localNormal : TEXCOORD3;
                float kind : TEXCOORD4;
                float3 cutEdge : TEXCOORD5;
                float4 lavaBanks : TEXCOORD6;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float channelAt(float2 world)
            {
                return calderaOpenChannel(world + calderaCurrentBend(world)*_CalderaCurrentWarp);
            }

            Data vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Data o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(v.vertex.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.stone = v.vertex.xyz * float3(
                    length(unity_ObjectToWorld._m00_m10_m20),
                    length(unity_ObjectToWorld._m01_m11_m21),
                    length(unity_ObjectToWorld._m02_m12_m22));
                // Anchor fracture patterns to each piece through pulls and rebuilds.
                o.stone += float3(hash21(v.kind.yy+7),hash21(v.kind.yy+29),hash21(v.kind.yy+51))*17;
                o.normal = TransformObjectToWorldNormal(v.normal);
                // Four patches on the lava plane. Their relative brightness determines
                // which side catches light, even as a fallen piece spins.
                float h = max(0,o.world.y-_CalderaLavaLevel);
                float r = 3 + .72*h;
                float2 dx = float2(r,0), dz = dx.yx;
                float2 at = o.world.xz;
                o.lavaBanks = (.055 + float4(channelAt(at+dx),channelAt(at-dx),
                    channelAt(at+dz),channelAt(at-dz))) / (1 + .085*h + .002*h*h);
                o.localNormal = v.normal;
                o.kind = v.kind.x;
                o.cutEdge = v.vertex.xyz;
                return o;
            }

            float3 SampleRockSurface(float3 p, float3 n)
            {
                // Triplanar weights keep texture scale consistent across leaned fins and cut faces.
                float3 weights = pow(abs(normalize(n)), 5);
                weights /= max(.001, dot(weights, float3(1,1,1)));
                float3 x = SAMPLE_TEXTURE2D(_RockSurface, sampler_RockSurface, p.zy).rgb;
                float3 y = SAMPLE_TEXTURE2D(_RockSurface, sampler_RockSurface, p.xz).rgb;
                float3 z = SAMPLE_TEXTURE2D(_RockSurface, sampler_RockSurface, p.xy).rgb;
                return x * weights.x + y * weights.y + z * weights.z;
            }

            float3 ReliefNormal(float3 geometric, float3 world, float height, float strength)
            {
                float3 dx = ddx(world);
                float3 dy = ddy(world);
                float3 tangent = cross(dy, geometric);
                float3 bitangent = cross(geometric, dx);
                float area = dot(dx, tangent);
                float3 gradient = tangent * ddx(height) + bitangent * ddy(height);
                return normalize(geometric - gradient * sign(area) * strength / max(abs(area), 1e-6));
            }

            half4 frag(Data i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 face = normalize(i.normal);
                float3 p = i.stone * .23 + float3(.37,.12,.71);
                float3 rock = float3(.065,.062,.070);
                float fractureHeat = .32;
                float relief = .17;
                float roughnessScale = 1;
                float2 layers = float2(i.stone.x + i.stone.z * .63, i.stone.y);
                float mineral = noise2(layers * float2(.64,2.2));
                if (i.kind > 4.5)
                {
                    rock = float3(.073,.036,.028);
                    p *= 1.27;
                    relief = .23;
                    fractureHeat = 1.55;
                }
                else if (i.kind > 3.5)
                {
                    rock = float3(.18,.056,.029);
                    p *= 2.12;
                    relief = .28;
                    roughnessScale = 1.16;
                    fractureHeat = .37;
                }
                else if (i.kind > 2.5)
                {
                    rock = float3(.027,.025,.042);
                    p *= float3(.88,.63,.88);
                    relief = .052;
                    roughnessScale = .51;
                    fractureHeat = .19;
                }
                else if (i.kind > 1.5)
                {
                    rock = float3(.21,.165,.126);
                    p *= float3(1.06,1.56,1.06);
                    relief = .24;
                    roughnessScale = 1.13;
                    fractureHeat = .047;
                }
                else if (i.kind > .5)
                {
                    rock = float3(.065,.078,.114);
                    p *= float3(1.25,.62,1.25);
                    relief = .12;
                    fractureHeat = .097;
                }

                float3 surface = SampleRockSurface(p, i.localNormal);
                // Select the dominant material plane per flat-shaded face. The sample
                // stays with the slab when a support is pulled or the deck rotates.
                float3 axis = abs(i.localNormal);
                float2 cutUV = axis.y >= max(axis.x,axis.z) ? p.xz : (axis.x > axis.z ? p.zy : p.xy);
                cutUV += .034 * float2(mineral,noise2(layers*.48));
                float3 shear = SAMPLE_TEXTURE2D(_Cleavage,sampler_RockSurface,cutUV*1.73).rgb;
                float reliefMap = surface.g*.32 + shear.g*.68;
                surface = lerp(surface,shear,.60);
                // A recessed fracture has a dark shelf and a narrow stone lip above it.
                float recess = 1-smoothstep(.31,.49,shear.g);
                float shelf = smoothstep(.50,.64,shear.g);
                float3 n = ReliefNormal(face, i.world, reliefMap + .18*shelf - .12*recess, relief*.82);
                float roughness = saturate(surface.b * roughnessScale);
                float growth = noise2(layers * float2(.23,.43) + 14);
                float3 albedo = rock * (.32 + surface.r * 1.37) * (.62 + .61 * mineral)
                    * (.78 + .44 * growth);
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                // Local currents make sharp highlights; the surrounding lava sea also
                // lights the slopes and those slopes reflect onto upper decks.
                float3 distances = .5 - abs(i.cutEdge) + abs(normalize(i.localNormal))*.65;
                float edge = 1-smoothstep(.012,.20,min(distances.x,min(distances.y,distances.z)));
                float h = max(0,i.world.y-_CalderaLavaLevel);
                float slope = (.7+h)/(3+.72*h);
                float4 facing = saturate((float4(n.x,-n.x,n.z,-n.z)-n.y*slope)*rsqrt(1+slope*slope));
                float irradiance = dot(i.lavaBanks,facing)*.39;
                float energy = dot(i.lavaBanks,float4(.25,.25,.25,.25));
                float3 source = normalize(float3(i.lavaBanks.x-i.lavaBanks.y,
                    -max(.04,energy*2*slope),i.lavaBanks.z-i.lavaBanks.w));
                float3 halfway = normalize(view + source + float3(0,.0001,0));
                float sheen = pow(saturate(dot(n,halfway)),lerp(54,11,roughness));
                float pulse = .93+.07*sin(_Time.y*1.18 + growth*5 + i.world.x*.13);
                float broken = (.28+.72*shelf)*(1-.69*recess);
                float secondary = energy*(.033+.09*edge);
                float3 color = albedo*(irradiance+secondary)*float3(2.35,.47,.058);
                color += irradiance*(edge*.79 + sheen*(1-.70*roughness))*
                    broken*float3(.97,.20,.016);
                color += secondary*edge*broken*float3(.21,.041,.006);
                // Secondary bounce outlines only the split ends and raised stone lips.
                // Cool lava crust and intact parts of a deck stay dark.
                float lip = smoothstep(.47,.68,shear.g) * smoothstep(.27,.55,shear.r);
                float crown = saturate(n.y+.24);
                float warmEdge = (edge*.85 + .15*lip) * (.19+.81*lip);
                float reflectedHeat = sqrt(energy)*warmEdge*(.13+.87*crown);
                color += reflectedHeat * float3(.23,.042,.003);
                // Approximate broad interreflection from lit basalt around the player.
                // The sea subtends a large angle even at summit height. Deep mineral
                // cuts admit less of that returning light than raised cleavage faces.
                float seaAngle = rsqrt(1 + h*h*.0007);
                float reflectedField = seaAngle*(.68+.72*sqrt(energy));
                float3 bankDirection = normalize(float3(i.lavaBanks.x-i.lavaBanks.y+.035,
                    .38, i.lavaBanks.z-i.lavaBanks.w-.025));
                float wrap = .66+.34*dot(n,bankDirection);
                float cavity = (1-.60*recess)*(.82+.18*shelf);
                color += albedo*reflectedField*wrap*cavity*float3(2.65,.85,.19);
                // Polished fracture lips catch the reflection at grazing angles.
                float bankSheen = pow(saturate(dot(n,normalize(view+bankDirection))),lerp(38,8,roughness));
                color += reflectedField*broken*(.26*bankSheen+.12*edge)*float3(.42,.14,.032);
                color *= pulse;
                float contact = exp(-h*.51);
                float fissure = (1-smoothstep(.22,.39,surface.g))*smoothstep(.34,.63,mineral);
                color += fissure*contact*fractureHeat*float3(2.5,.46,.026);
                float ash = calderaAsh(_WorldSpaceCameraPos,i.world);
                float3 litAsh = float3(.034,.006,.001)*energy;
                return half4(lerp(color,litAsh,ash*.16),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
    }
}
