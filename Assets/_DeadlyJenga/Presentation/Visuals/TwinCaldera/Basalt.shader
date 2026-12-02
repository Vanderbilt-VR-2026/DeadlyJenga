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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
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
                float lavaBounce : TEXCOORD6;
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
                // Anchor fracture patterns to each piece through pulls and rebuilds.
                o.stone += float3(hash21(v.kind.yy+7),hash21(v.kind.yy+29),hash21(v.kind.yy+51))*17;
                o.normal = TransformObjectToWorldNormal(v.normal);
                // Sample the glowing current beside the face once per vertex.
                float height = max(0,o.world.y-_CalderaLavaLevel);
                float2 source = o.world.xz + o.normal.xz * min(9,2+.66*height);
                float channel = calderaOpenChannel(source + calderaCurrentBend(source)*_CalderaCurrentWarp);
                o.lavaBounce = (.16+.84*channel) * exp(-height*.13);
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

            // The two glowing inner banks are broad sources. Rough, squared-off
            // faces scatter them; smoother facets return a brighter moving glint.
            float BankHighlight(float2 bank, float3 world, float3 normal, float3 view, float rough)
            {
                float3 delta = float3(bank.x,_CalderaLavaLevel+.35,bank.y)-world;
                float range2 = max(dot(delta,delta),.01);
                float3 lightDir = delta*rsqrt(range2);
                float facing = saturate((dot(normal,lightDir)+.18)/1.18);
                float3 halfDir = normalize(lightDir+view+float3(0,.0001,0));
                float gloss = pow(saturate(dot(halfDir,normal)),lerp(46,9,rough));
                float falloff = 1/(1+range2*.013);
                return falloff*facing*(.07+gloss*(1.4-.75*rough));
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
                float exposed = smoothstep(.22,.57,surface.g);
                float3 albedo = rock * (.32 + surface.r * 1.37) * (.62 + .61 * mineral)
                    * (.78 + .44 * growth);
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                float3 key = GetMainLight().direction;
                const float3 horizon = float3(-.35,.079,.935);
                float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(i.world));
                shadow = lerp(shadow, 1, GetMainLightShadowFade(i.world));
                float keyLight = saturate(dot(n, key)) * shadow;
                // Give exposed corners a grazing sky reflection with a broken mineral lip.
                float3 edgeDistance = .5 - abs(i.cutEdge);
                edgeDistance += abs(normalize(i.localNormal)) * .65;
                float bevel = 1-smoothstep(.006,.050,min(edgeDistance.x,min(edgeDistance.y,edgeDistance.z)));
                float slabEdge = 1-smoothstep(.02,.29,min(edgeDistance.x,min(edgeDistance.y,edgeDistance.z)));
                float cut = smoothstep(.28,.56,surface.r);
                float skyLight = saturate(face.y * .64 + .37);
                float meltLight = (.16 + 2.38 * exp(-max(0, i.world.y - _CalderaLavaLevel) * .085))
                    * saturate(.15 - face.y * .98 + .07*(n.y-face.y));
                meltLight *= (.32+.74*slabEdge) * (.64+.60*shear.r) * (.70+.40*noise2(i.world.xz*.057+float2(_Time.y*.026,0)));
                // Below an overhang only outward-facing broken ledges catch the strong lava reflection.
                float underside = saturate(-face.y);
                meltLight *= 1 - underside*(.67-.25*slabEdge);
                float horizonLight = saturate(dot(n,horizon));
                float3 light = (float3(.045,.041,.054) + skyLight * float3(.34,.37,.49)) * (.52+.48*exposed)
                    + keyLight * float3(.81,.75,.78) + meltLight * float3(1.23,.30,.064)
                    + horizonLight * float3(.37,.13,.18);
                float glint = pow(saturate(dot(n, normalize(view + key))), lerp(104,13,roughness));
                float edge = pow(1-saturate(dot(face,view)),4);
                float3 reflected = glint * shadow * (.080 - .069 * roughness) * float3(.84,.65,.70)
                    + (.018 + .042 * (1-roughness)) * edge * light * exposed;
                float fissure = (1 - smoothstep(.22,.39,surface.g))*smoothstep(.34,.63,mineral);
                float contact = exp(-max(0,i.world.y - _CalderaLavaLevel) * .48);
                float heat = fissure * fractureHeat * (.022 + contact * 1.65);
                float coolFill = saturate(dot(n,normalize(float3(-.65,.67,.35))));
                float cleavage = smoothstep(.21,.55,surface.r);
                float upward = smoothstep(.22,.83,face.y);
                albedo *= lerp(float3(.61,.58,.64),float3(1.15,1.19,1.24),upward);
                float deckShade = lerp(1,.48,upward);
                float3 color = albedo * light * (.48+.69*cleavage) * deckShade + reflected;
                color *= 1-.46*recess;
                float skyCatch = saturate(dot(n,normalize(float3(-.48,.56,.67))));
                float3 skyReflection = float3(.040,.051,.071) * skyCatch * (.23+.77*shadow);
                color += skyReflection*(shelf+.30*slabEdge)*(1-.70*upward);
                float upright = saturate(1-abs(face.y)*1.6);
                color += upright * float3(.019,.012,.017) * (.20+.80*shelf) * (.40+.60*skyCatch);
                color += coolFill * float3(.029,.035,.047) * (cut*.68+bevel*.89) * (.22+.78*shadow);
                color *= lerp(.63,1.0,shadow);
                float lip = smoothstep(.55,.70,shear.g);
                color += lip * saturate(dot(n,normalize(view+key))) * float3(.027,.032,.038) * shadow;
                float ember = smoothstep(.11,.30,.50-shear.g)*smoothstep(.45,.72,growth);
                color += (bevel*.36 + ember)*cut*float3(.89,.065,.004)*meltLight;
                // Trace the view reflection down to the sea. Only a facet whose
                // reflected direction meets an incandescent channel catches amber.
                float3 ray = reflect(-view,n);
                float height = max(.15,i.world.y-_CalderaLavaLevel);
                float reach = height/max(.035,-ray.y);
                float2 hit = i.world.xz + ray.xz*min(reach,120);
                float2 current = hit + calderaCurrentBend(hit)*_CalderaCurrentWarp;
                float channel = calderaOpenChannel(current);
                float visibility = smoothstep(.025,.22,-ray.y)*(1-smoothstep(60,120,reach));
                float polish = lerp(.14,.86,1-roughness)*(.32+.68*shelf)*(1-.72*recess);
                float fresnel = .12+.88*pow(1-saturate(dot(n,view)),3);
                float reflection = channel*visibility*polish*fresnel;
                color += reflection*float3(2.05,.55,.071);
                float bankGlint = BankHighlight(float2(-11,-7),i.world,n,view,roughness)
                    + BankHighlight(float2(12,8),i.world,n,view,roughness);
                color += bankGlint*(.24+.76*shelf)*(1-.72*recess)*float3(2.15,.58,.073);
                // A broken bevel can collect direct spill even outside the reflection.
                float spill = i.lavaBounce*saturate(.53-.88*n.y)*slabEdge;
                color += spill*(.21+.79*shelf)*float3(.31,.065,.009);
                color += heat * float3(1.92,.39,.032);
                float ash = calderaAsh(_WorldSpaceCameraPos,i.world);
                float3 litAsh = lerp(float3(.057,.031,.065),float3(.13,.041,.039),contact);
                return half4(lerp(color,litAsh,ash*.20),1);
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
