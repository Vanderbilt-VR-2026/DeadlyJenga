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
            #include "LanternLake.hlsl"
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

                float3 localTown = i.world-float3(_ShrineCityOrigin.x,_ShrineCityOrigin.z,_ShrineCityOrigin.y);
                half wet = 1-smoothstep(-.03,.52,i.world.y-(_NinjaFogParams.w-.205));
                if (roof) c = lerp(half3(.019,.031,.054),half3(.051,.080,.134),detail.r);
                else if (red) c = half3(.30,.035,.017);
                else if (plaster) c = half3(.36,.259,.165);
                else if (stone) c = half3(.145,.156,.143);
                else c = c*c;
                if (marsh)
                {
                    half top = smoothstep(.15,.73,n.y);
                    half moss = smoothstep(.40,.68,detail.r)*top*(1-wet*.53);
                    half3 peat = lerp(half3(.103,.069,.036),half3(.037,.036,.021),wet);
                    c = lerp(peat,half3(.131,.178,.067),moss);
                }
                if (bamboo)
                {
                    half ring = smoothstep(.88,.97,frac(i.local.y*2.2));
                    c = lerp(half3(.068,.112,.024),half3(.184,.178,.062),ring);
                }
                half relief = roof ? .073h : (marsh || stone) ? .061h : .027h;
                half contact = lerp(.53h,1,smoothstep(.16h,.65h,detail.g));
                n = Relief(i.world,n,detail.g*relief);
                half3 albedo = c*lerp(.67h,1.18h,detail.r);
                Light moon = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 view = normalize(GetCameraPositionWS()-i.world);
                half diffuse = saturate(dot(n,moon.direction));
                half shadow = lerp(.12h,1,moon.shadowAttenuation);
                half3 ambient = lerp(half3(.185,.163,.151),half3(.29,.37,.56),saturate(n.y*.6h+.48h));
                half3 lit = albedo*(ambient*contact + moon.color*diffuse*shadow);
                half sheen = roof ? .083h : red ? .034h : (marsh || stone) ? .012h+.091h*wet : .015h;
                half3 halfway = normalize(view+moon.direction);
                lit += moon.color*pow(saturate(dot(n,halfway)),lerp(22,74,detail.b))*sheen*diffuse*shadow*contact;

                half warmth = 0;
                [unroll] for (int lamp=0;lamp<8;lamp++)
                {
                    float4 source = ShrineLamps[lamp];
                    float3 ray = source.xyz-localTown;
                    float distanceSquared = dot(ray,ray);
                    half bounce = .28h+.72h*saturate(dot(n,ray*rsqrt(max(.01,distanceSquared))));
                    warmth += exp2(-distanceSquared*.026)*bounce*source.w;
                }
                lit += sqrt(max(albedo,0))*half3(.72,.282,.065)*warmth*contact;
                lit = lerp(lit,half3(1.55,.70,.24)*lerp(.69,1.14,detail.r),emissive);
                float haze = smoothstep(90,390,distance(i.world,GetCameraPositionWS()))*.28;
                return half4(lerp(lit,half3(.032,.056,.089),haze),1);
            }
            ENDHLSL
        }
        UsePass "DeadlyJenga/Ninja/Lacquer/ShadowCaster"
    }
}
