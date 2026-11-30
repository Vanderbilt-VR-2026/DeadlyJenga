Shader "DeadlyJenga/Caldera/Basalt"
{
    Properties
    {
        [NoScaleOffset] _RockSurface("Basalt albedo, relief, roughness", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CalderaNoise.cginc"

            TEXTURE2D(_RockSurface);
            SAMPLER(sampler_RockSurface);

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
                UNITY_VERTEX_OUTPUT_STEREO
            };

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
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.localNormal = v.normal;
                o.kind = v.kind.x;
                return o;
            }

            float3 SurfaceData(float3 p, float3 n)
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
                float3 p = i.stone * .43;
                float3 rock = float3(.087,.059,.083);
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

                float3 surface = SurfaceData(p, i.localNormal);
                float3 n = ReliefNormal(face, i.world, surface.g, relief);
                float roughness = saturate(surface.b * roughnessScale);
                float growth = noise2(layers * float2(.23,.43) + 14);
                float exposed = smoothstep(.22,.57,surface.g);
                float3 albedo = rock * (.32 + surface.r * 1.37) * (.62 + .61 * mineral)
                    * (.78 + .44 * growth);
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                const float3 key = float3(-.45,.73,-.51);
                const float3 horizon = float3(-.35,.079,.935);
                float keyLight = saturate(dot(n, key));
                float skyLight = saturate(n.y * .52 + .48);
                float meltLight = (.17 + 1.25 * exp(-max(0, i.world.y) * .105))
                    * saturate(.42 - n.y * .68);
                float horizonLight = saturate(dot(n,horizon));
                float3 light = (float3(.19,.15,.31) + skyLight * float3(.39,.38,.62)) * (.59+.41*exposed)
                    + keyLight * float3(.92,.63,.50) + meltLight * float3(1.86,.41,.086)
                    + horizonLight * float3(.42,.12,.083);
                float glint = pow(saturate(dot(n, normalize(view + key))), lerp(104,13,roughness));
                float edge = pow(1-saturate(dot(face,view)),4);
                float3 reflected = glint * (.14 - .12 * roughness) * float3(.84,.65,.70)
                    + (.018 + .042 * (1-roughness)) * edge * light * exposed;
                float fissure = (1 - smoothstep(.22,.39,surface.g))*smoothstep(.34,.63,mineral);
                float contact = exp(-max(0,i.world.y) * .74);
                float heat = fissure * fractureHeat * (.022 + contact * 1.65);
                float3 color = albedo * light + reflected + heat * float3(1.82,.28,.022);
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
