Shader "DeadlyJenga/Shrine City/Layered Surfaces"
{
    Properties
    {
        _Ceramic("Ceramic detail",2D)="gray"{}
        _Timber("Timber detail",2D)="gray"{}
        _Mineral("Mineral detail",2D)="gray"{}
        _Surface("Surface type",Float)=0
        _Cull("Cull",Float)=0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../NinjaScenery/NinjaCommon.hlsl"
            TEXTURE2D(_Ceramic); SAMPLER(sampler_Ceramic);
            TEXTURE2D(_Timber); SAMPLER(sampler_Timber);
            TEXTURE2D(_Mineral); SAMPLER(sampler_Mineral);
            float4 _ShrineCityOrigin;
            CBUFFER_START(UnityPerMaterial)
            half _Surface, _Cull;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 local : TEXCOORD1;
                half3 normal : TEXCOORD2;
                half3 objectNormal : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.local = input.positionOS.xyz;
                o.world = TransformObjectToWorld(o.local);
                o.positionCS = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(input.normalOS);
                o.objectNormal = input.normalOS;
                o.color = input.color;
                return o;
            }
            half3 Relief(float3 p, half3 n, float height)
            {
                float3 x = ddx(p), y = ddy(p);
                float3 a = cross(y,n), b = cross(n,x);
                float d = dot(x,a);
                float3 surfaceGradient = sign(d)*(ddx(height)*a + ddy(height)*b);
                return normalize(n - clamp(surfaceGradient / max(abs(d),.00001),-.27,.27));
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.normal);
                half3 c = i.color.rgb;
                half emissive = _Surface < .5h ? saturate((1-i.color.a)*2) : 0;
                bool roof = (_Surface > 1.5h && _Surface < 2.5h) || (_Surface < .5h && c.b > c.r*1.42h);
                bool marsh = _Surface > 3.5h && _Surface < 4.5h;
                bool bamboo = _Surface > 4.5h;
                bool stone = (_Surface > 2.5h && _Surface < 3.5h) ||
                    (_Surface < .5h && c.r > .07h && c.r < .28h && c.g > c.r*.89h && c.b > c.r*.88h);
                bool red = (_Surface > .5h && _Surface < 1.5h) || (c.r > c.g*3.1h && c.r > .27h);
                bool plaster = _Surface < .5h && !roof && !stone && !red && abs(i.objectNormal.y)<.34h &&
                    c.r>.34h && c.r<.43h && c.g>.16h && c.g<.24h;
                float3 a = abs(i.objectNormal);
                float2 vertical = float2(a.x > a.z ? i.local.z : i.local.x,i.local.y);
                float2 uv = a.y>.6 ? i.local.xz : vertical;
                // Compute derivatives before selecting a family so broken pieces can use the same mip policy.
                float2 sx = ddx(uv), sy = ddy(uv);
                float2 roofUv = (a.y > .25 ? i.local.xz : vertical)*.44;
                float2 roofDx = ddx(roofUv), roofDy = ddy(roofUv);
                const float2 woodScale = float2(.56,.28);
                half3 detail;
                if (roof)
                    detail = SAMPLE_TEXTURE2D_GRAD(_Ceramic,sampler_Ceramic,roofUv,roofDx,roofDy).rgb;
                else if (stone || marsh || plaster || emissive>.05h)
                    detail = SAMPLE_TEXTURE2D_GRAD(_Mineral,sampler_Mineral,uv*.60,sx*.60,sy*.60).rgb;
                else
                    detail = SAMPLE_TEXTURE2D_GRAD(_Timber,sampler_Timber,uv*woodScale,sx*woodScale,sy*woodScale).rgb;

                half wet = (1-smoothstep(.05,.56,i.world.y-_NinjaFogParams.w));
                if (roof) c = _Surface > 1.5h ? half3(.105,.157,.23) : lerp(c,half3(.112,.158,.216),.48);
                if (red) c = half3(.46,.056,.028);
                if (plaster) c = half3(.57,.433,.320);
                if (stone) c = half3(.233,.25,.258);
                if (marsh)
                {
                    half turf = smoothstep(.13,.46,i.world.y-_NinjaFogParams.w)*smoothstep(.42,.91,n.y);
                    c = lerp(lerp(half3(.245,.191,.128),half3(.113,.121,.090),wet*.78),half3(.154,.244,.100),turf);
                }
                if (bamboo)
                {
                    half ring = smoothstep(.89,.98,frac(i.local.y*2.2));
                    c = lerp(half3(.24,.315,.139),half3(.39,.36,.179),ring);
                }
                half relief = roof ? .067h : (marsh || stone) ? .043h : .028h;
                n = Relief(i.world,n,detail.g*relief);
                half3 albedo = c*lerp(.31h,1.12h,detail.r);
                Light moon = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 view = normalize(GetCameraPositionWS()-i.world);
                half diffuse = saturate(dot(n,moon.direction));
                half shadow = lerp(.22h,1,moon.shadowAttenuation);
                half3 ambient = lerp(_NinjaGroundAmb.rgb,_NinjaSkyAmb.rgb,n.y*.5h+.5h);
                half3 lit = albedo * (ambient * (.67h + .40h*saturate(n.y)) + moon.color*diffuse*shadow);
                half sheen = roof ? .11h : red ? .18h : (marsh || stone) ? .024h+.10h*wet : .039h;
                half3 halfway = normalize(view+moon.direction);
                lit += moon.color*pow(saturate(dot(n,halfway)),lerp(18,64,detail.b))*sheen*diffuse*shadow;

                // Existing shoji and the hall entrance supply the warm pools, with world-space falloff.
                float2 localTown = i.world.xz-_ShrineCityOrigin.xy;
                half hall = exp(-dot(localTown-float2(0,-34),localTown-float2(0,-34))*.008);
                half quay = exp(-dot(localTown-float2(-26,-57),localTown-float2(-26,-57))*.013);
                half forecourt = exp(-dot(localTown-float2(0,-82),localTown-float2(0,-82))*.007);
                half lampHeight = exp(-max(0,i.world.y-_NinjaFogParams.w-5)*.11);
                half reflectedWarmth = (hall*1.12h + quay*.82h + forecourt*.63h)*lampHeight;
                lit += sqrt(max(albedo,0))*half3(.34,.123,.030)*reflectedWarmth;
                lit = lerp(lit,half3(1.45,.66,.20)*lerp(.68,1.05,detail.r),emissive);
                return half4(NinjaFog(lit,i.world),1);
            }
            ENDHLSL
        }
        UsePass "DeadlyJenga/Ninja/Lacquer/ShadowCaster"
    }
}
