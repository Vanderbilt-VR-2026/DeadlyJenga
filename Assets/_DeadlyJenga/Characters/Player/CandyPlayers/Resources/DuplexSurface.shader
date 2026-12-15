Shader "DeadlyJenga/DuplexSurface"
{
    Properties
    {
        [HideInInspector] _SrcBlend("Source Blend", Float) = 1
        [HideInInspector] _DstBlend("Destination Blend", Float) = 0
        [HideInInspector] _ZWrite("Depth Write", Float) = 1
        [HideInInspector] _CandySpent("Candy spent", Float) = 0
        [HideInInspector] _BitePhase("Bite phase", Float) = 0
        [HideInInspector] _IndicatorLevel("Indicator level", Float) = 1
        [HideInInspector] _BlasterBodyTint("Blaster body tint", Color) = (1, 1, 1, 0)
        [HideInInspector] _BlasterCharge("Blaster remaining charge", Float) = 1
        [HideInInspector] _BlasterVentFlash("Blaster red refill flash", Float) = 0
        [HideInInspector] _ChaingunBarrelHeat("Chaingun barrel heat", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_local_fragment _ _DUPLEX_GLASS _ALIEN_RING_GLASS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half _IndicatorLevel;
            float _CandySpent;
            float _BitePhase;
            half4 _BlasterBodyTint;
            half _BlasterCharge;
            half _BlasterVentFlash;
            half _ChaingunBarrelHeat;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float4 finish : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half3 normalOS : TEXCOORD3;
                half4 color : TEXCOORD4;
                float4 finish : TEXCOORD5;
                half fogFactor : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // The five pulp meshes share coordinates. Carve a continuous scalloped
                // edge across their seams, retaining the curved flesh against the rind.
                float tag = input.finish.w;
                float3 p = input.positionOS;
                if (tag == 12 && _BitePhase > 0)
                {
                    float u = (p.z + .030) / .086;
                    // Blend adjacent bite times over the leading edge, even across section boundaries.
                    float station = clamp(floor(u), 0, 4);
                    float d = u - station;
                    float localTime = _BitePhase - station * .1;
                    float first = smoothstep(.207, .247, localTime);
                    float next = smoothstep(.307, .347, localTime);
                    float span = saturate((d - .20) / .46);
                    float blend = span * span * (3 - 2 * span);
                    float bite = station < 4 ? lerp(first, next, blend) : first;
                    float grow = smoothstep(.69, .823, _BitePhase - saturate(u/4) * .113);
                    float cut = bite * (1 - grow);
                    float arc = saturate(abs((p.z - .143) / .216));
                    float floorY = .044 + .057 * arc * arc + .036 * pow(arc, 8);
                    float tooth = .0026 * cos(31.416*u + 14*p.x);
                    float scallop = .011 * (1 - cos(6.2832*u));
                    float edge = min(.165, floorY + .006 + scallop + tooth + .005 * abs(p.x)*16);
                    float depth = saturate((p.y - floorY) / (.165 - floorY));
                    input.positionOS.y = lerp(p.y, min(p.y, lerp(floorY, edge, depth)), cut);
                    input.positionOS.x *= 1 - cut * .17;
                    float slope = .804*sin(6.2832*u) - .95*sin(31.416*u + 14*p.x);
                    if (station < 4)
                        slope += (first - next) * 6*span*(1-span) * (.165-edge) / .03956;
                    input.normalOS = normalize(lerp(input.normalOS, float3(.1*sign(p.x),1,-slope),
                        saturate(cut * 2) * saturate(input.normalOS.y)));
                    input.color.rgb = lerp(input.color.rgb, half3(1,.26,.19), cut*depth);
                }
                // Indexed jawbreakers, toffee rounds and paired candy charges.
                if (tag >= 30)
                {
                    float threshold = tag >= 50 ? (tag-49)/6 : (tag-29)/14;
                    if (_CandySpent + .0001 >= threshold) input.positionOS = float3(0,0,0);
                }
                if (tag == 18 && _CandySpent > 0)
                    input.positionOS.y = lerp(p.y, .064, .94 * _CandySpent);
                if (tag == 15 && _CandySpent > 0)
                    input.positionOS.y = lerp(p.y, .104, .95 * _CandySpent);
                if (tag == 14 && _CandySpent > 0)
                {
                    float angle = _CandySpent * TWO_PI;
                    float2 q = p.xz - float2(0,.146);
                    input.positionOS.xz = float2(q.x*cos(angle)-q.y*sin(angle), q.x*sin(angle)+q.y*cos(angle)) + float2(0,.146);
                    float2 n = input.normalOS.xz;
                    input.normalOS.xz = float2(n.x*cos(angle)-n.y*sin(angle), n.x*sin(angle)+n.y*cos(angle));
                }
                if ((tag == 16 && _CandySpent >= .5) || (tag == 17 && _CandySpent >= 1))
                    input.color.rgb *= .18;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.positionOS = input.positionOS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.normalOS = input.normalOS;
                output.color = input.color;
                output.finish = input.finish;
                // Tint the authored crimson coating while preserving the neutral trim and emitters.
                half red = input.color.r;
                half secondary = max(input.color.g, input.color.b);
                if (_BlasterBodyTint.a > 0 && red > .08 && red > 2.4 * secondary && input.finish.z < .1)
                    output.color.rgb = _BlasterBodyTint.rgb * red;
                if (input.finish.w < -.5)
                {
                    half lit = saturate(_BlasterCharge * 5 + input.finish.w + 1);
                    half3 blue = lerp(half3(.018, .036, .057), half3(.04, .5, 1), lit);
                    if (_BlasterVentFlash > 0)
                    {
                        output.color.rgb = half3(1, .028, .008) * lerp(.08, 1, _BlasterVentFlash);
                        output.finish.z = 2.4 * _BlasterVentFlash;
                    }
                    else
                    {
                        output.color.rgb = blue;
                        output.finish.z = lerp(.15, 1.4, lit);
                    }
                }
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half Twill(float2 uv)
            {
                float2 cell = floor(uv);
                float2 grain = frac(uv);
                half across = step(2, fmod(cell.x + cell.y + 4096, 4));
                half cord = lerp(sin(grain.x * PI), sin(grain.y * PI), across);
                half contrast = saturate(1 - max(fwidth(uv.x), fwidth(uv.y)));
                return lerp(1, lerp(.79, 1.25, cord), contrast);
            }

            float Hash(float2 uv)
            {
                float3 p = frac(float3(uv.xyx) * .1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            half3 CandyColor(float id)
            {
                half3 phase = half3(0, .667, .333);
                return .15 + .85 * saturate(abs(frac(id + phase) * 6 - 3) - 1);
            }

            half4 Splat(float2 position, float scale, half density)
            {
                float2 cell = floor(position * scale + .5);
                float2 grid = frac(position * scale + .5) - .5;
                float seed = Hash(cell);
                float2 shift = float2(Hash(cell + 12.71),Hash(cell - 21.9)) - .5;
                float2 delta = grid - shift * .32;
                float edge = (.18 + .27 * seed) * density;
                float broken = (Hash(floor(position * scale * 17.0)) - .5) * .12;
                half coverage = (1 - smoothstep(edge - .045, edge + .027, length(delta) + broken));
                return half4(CandyColor(Hash(cell + 5.9)), coverage * (.44 + .56 * seed));
            }

            half PeppermintBand(float phase, float low, float high, float width)
            {
                return saturate((phase - low) / width + .5) *
                    saturate((high - phase) / width + .5);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                #if defined(_ALIEN_RING_GLASS)
                    // The authored tint stays even across the faces of each transparent disc.
                    return half4(MixFog(input.color.rgb, input.fogFactor), input.color.a);
                #else
                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 albedo = lerp(half3(.025,.045,.034), input.color.rgb, _IndicatorLevel);
                half opacity = input.color.a;
                half3 emission = albedo * input.finish.z * _IndicatorLevel;

                #if defined(_DUPLEX_GLASS)
                    half fresnel = pow(1 - saturate(abs(dot(normal, view))), 3);
                    opacity = lerp(opacity, .65, fresnel);
                    if (input.finish.w > .5)
                    {
                        float2 radial = float2(input.positionOS.x,
                            input.positionOS.y - (input.positionOS.y > 0 ? .06 : -.06));
                        float2 uv = float2(atan2(radial.y, radial.x) / TWO_PI * .22, input.positionOS.z);
                        half density = .5 + .5 * sin(uv.y * 25 + sin(uv.x * 50));
                        half4 large = Splat(uv, 19, lerp(.55, 1, density));
                        half4 small = Splat(uv + float2(.08, .017), 116, lerp(.34, .9, density));
                        half4 paint = large.a > small.a ? large : small;
                        albedo = lerp(albedo, paint.rgb, paint.a);
                        opacity = lerp(opacity, .9, paint.a);
                        emission += paint.rgb * paint.a * .30;
                    }
                #else
                    if (input.finish.w >= 9.5)
                    {
                        // Interpolation can move a constant material code by a fraction of an ULP.
                        input.finish.w = round(input.finish.w);
                        float3 p = input.positionOS;
                        float2 uv = p.zy + p.x * float2(.37,.71);
                        if (input.finish.w == 10)
                        {
                            half4 fleck = Splat(uv, 106, .74);
                            albedo = lerp(albedo, fleck.rgb, fleck.a);
                        }
                        else if (input.finish.w == 11)
                        {
                            float2 waffle = float2(uv.x + uv.y, uv.x - uv.y) * 82;
                            float2 cell = abs(frac(waffle) - .5);
                            half ridge = smoothstep(.32,.47,max(cell.x,cell.y));
                            half clarity = saturate(1 - max(fwidth(waffle.x), fwidth(waffle.y)));
                            albedo *= lerp(1, .68 + .52*ridge, clarity);
                        }
                        else if (input.finish.w == 12 || input.finish.w == 13)
                        {
                            half crystal = Hash(floor(uv*420));
                            half clarity = saturate(1 - length(fwidth(uv))*300);
                            albedo *= 1 + (crystal-.5)*.32*clarity;
                            albedo += step(.94,crystal)*.21*clarity;
                        }
                    }
                    else if (input.finish.w >= 1.5)
                    {
                        // The bat packs the unwrapped candy stripe phase per corner.
                        float phase = frac(input.finish.z);
                        float width = max(.009, fwidth(input.finish.z));
                        half3 ivory;
                        half red;
                        if (input.finish.w >= 2.5)
                        {
                            ivory = half3(.88, .76, .65);
                            red = PeppermintBand(phase, .19, .49, width) *
                                (1 - saturate((input.finish.w - 3) * 4));
                        }
                        else
                        {
                            ivory = half3(.87, .80, .67);
                            red = saturate(PeppermintBand(phase, .46, .74, width) +
                                PeppermintBand(phase, .81, .83, width) +
                                PeppermintBand(phase, .89, .91, width));
                        }
                        albedo = lerp(ivory, half3(.54, .012, .036), red);
                        emission = 0;
                    }
                    else if (input.finish.w > .5)
                    {
                        half3 weight = abs(input.normalOS);
                        weight *= weight;
                        weight /= max(.001, dot(weight, half3(1,1,1)));
                        float3 tile = input.positionOS * 340;
                        half weave = dot(weight, half3(Twill(tile.yz), Twill(tile.xz), Twill(tile.xy)));
                        albedo *= weave;
                    }
                #endif

                InputData data = (InputData)0;
                data.positionWS = input.positionWS;
                data.normalWS = normal;
                data.viewDirectionWS = view;
                data.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                data.bakedGI = SampleSH(normal);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                data.shadowMask = half4(1,1,1,1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = input.finish.x;
                surface.smoothness = input.finish.y;
                surface.normalTS = half3(0,0,1);
                half heat = smoothstep(.18, .96, _ChaingunBarrelHeat);
                // Keep colored coatings readable under low ambient light.
                half rim = 1 - saturate(dot(normal,view));
                emission += albedo * (.055 + .12 * rim * rim * surface.smoothness);
                surface.emission = emission + half3(1.25, .20, .035) * (heat * heat);
                surface.occlusion = 1;
                surface.alpha = opacity;
                half4 color = UniversalFragmentPBR(data, surface);
                color.rgb = MixFog(color.rgb, input.fogFactor);
                color.a = opacity;
                return color;
                #endif
            }
            ENDHLSL
        }
    }
}
