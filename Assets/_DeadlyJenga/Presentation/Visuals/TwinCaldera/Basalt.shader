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
                float3 p = i.stone * .47;
                float3 surface = SurfaceData(p, i.localNormal);
                float3 n = ReliefNormal(face, i.world, surface.g, .16);
                float3 rock = float3(.104,.069,.091);
                float fractureHeat = .32;
                float roughness = surface.b;
                if (i.kind > 4.5)
                {
                    rock = float3(.081,.045,.039); fractureHeat = 1.35;
                }
                else if (i.kind > 3.5)
                {
                    rock = float3(.19,.068,.039); fractureHeat = .43;
                }
                else if (i.kind > 2.5)
                {
                    rock = float3(.032,.029,.049); roughness *= .49; fractureHeat = .24;
                }
                else if (i.kind > 1.5)
                {
                    rock = float3(.24,.187,.143); fractureHeat = .054;
                }
                else if (i.kind > .5)
                {
                    rock = float3(.082,.091,.126); fractureHeat = .11;
                }

                float2 layers = float2(i.stone.x + i.stone.z * .63, i.stone.y);
                float mineral = noise2(layers * float2(.64,2.2));
                float3 albedo = rock * (.43 + surface.r * 1.22) * (.72 + .43 * mineral);
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                const float3 key = float3(-.42,.72,-.55);
                float keyLight = saturate(dot(n, key));
                float skyLight = saturate(n.y * .52 + .48);
                float meltLight = (.17 + 1.25 * exp(-max(0, i.world.y) * .105))
                    * saturate(.42 - n.y * .68);
                float3 light = float3(.20,.17,.34) + skyLight * float3(.34,.32,.49)
                    + keyLight * float3(.82,.57,.45) + meltLight * float3(1.47,.35,.07);
                float glint = pow(saturate(dot(n, normalize(view + key))), lerp(80,16,roughness));
                float3 reflected = glint * (.12 - .10 * roughness) * float3(.80,.59,.67);
                float fissure = 1 - smoothstep(.24,.39,surface.g);
                float contact = exp(-max(0,i.world.y) * .74);
                float heat = fissure * fractureHeat * (.018 + contact * 1.25);
                float3 color = albedo * light + reflected + heat * float3(1.65,.24,.022);
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
