Shader "DeadlyJenga/Shrine City/Layered Surfaces"
{
    Properties
    {
        _Ceramic("Ceramic detail",2D)="gray"{}
        _Timber("Timber detail",2D)="gray"{}
        _Mineral("Mineral detail",2D)="gray"{}
        _Shoji("Paper fibre and transmission",2D)="gray"{}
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
            TEXTURE2D(_Shoji); SAMPLER(sampler_Shoji);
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
            // Broad emitters approximate the existing paper panels. The nearest point on the
            // window band preserves soft angular falloff along the full gallery.
            half PanelDiffuse(float3 position, half3 normal, float4 panel, float reach)
            {
                float3 source = float3(clamp(position.x,-panel.w,panel.w),panel.x,panel.y);
                float3 ray = source-position;
                float distanceSquared = dot(ray,ray);
                float inverseDistance = rsqrt(max(.18,distanceSquared));
                half facing = saturate(dot(normal,ray*inverseDistance)*.68h+.32h);
                half projected = .50h+.50h*abs(ray.z)*inverseDistance;
                return panel.z * facing * projected * exp2(-distanceSquared*reach);
            }

            half HallContact(float3 p, half up)
            {
                float x = abs(p.x);
                float nearestColumn = min(abs(x-3.782),min(abs(x-11.59),abs(x-19.52)));
                float nearestRow = min(abs(p.z+24.4),min(abs(p.z+3.4),abs(p.z-17.6)));
                float vertical = (1-smoothstep(1.0,2.8,p.y))*smoothstep(-.16,.25,p.y);
                half floorFacing = smoothstep(.30,.86,up);
                half eaveFacing = smoothstep(.19,.82,-up);
                float underEaves = exp2(-.72*(p.y-8.88)*(p.y-8.88));
                float shadow = exp2(-1.95*(nearestColumn*nearestColumn+nearestRow*nearestRow));
                return 1-shadow*(.49h*vertical*floorFacing+.27h*underEaves*eaveFacing);
            }

            half3 SoftHighlights(half3 color)
            {
                half peak = max(max(color.r,color.g),color.b);
                half shoulder = max(peak-.76h,0);
                half rolled = peak - shoulder*shoulder/(1.12h+shoulder);
                return color*rolled/max(peak,.0001h);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 view = normalize(GetCameraPositionWS()-i.world);
                half3 n = normalize(i.normal);
                // The baked roof and paper shells are double-sided. Shade the visible face.
                n *= dot(n,view) < 0 ? -1 : 1;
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
                bool paper = emissive > .2h && c.r > .65h && c.g > .32h;
                float3 a = abs(i.objectNormal);
                float2 vertical = float2(a.x > a.z ? i.local.z : i.local.x,i.local.y);
                float2 uv = a.y > .66 ? i.local.xz : vertical;
                float2 sx = ddx(uv), sy = ddy(uv);
                // Derivatives before material selection keep the same mip policy on an intact or fallen piece.
                float2 tileScale = float2(.355,.29);
                float roofFace = smoothstep(-.09,.56,n.y);
                float roofSeams = roofFace * (1-smoothstep(.13,.44,max(length(sx),length(sy))));
                const float2 woodScale = float2(.49,.39);
                half3 detail;
                if (roof)
                    detail = SAMPLE_TEXTURE2D_GRAD(_Ceramic,sampler_Ceramic,uv*tileScale,sx*tileScale,sy*tileScale).rgb;
                else if (paper)
                    detail = SAMPLE_TEXTURE2D_GRAD(_Shoji,sampler_Shoji,uv*.77,sx*.77,sy*.77).rgb;
                else if (stone || marsh || plaster)
                    detail = SAMPLE_TEXTURE2D_GRAD(_Mineral,sampler_Mineral,uv*.60,sx*.60,sy*.60).rgb;
                else
                    detail = SAMPLE_TEXTURE2D_GRAD(_Timber,sampler_Timber,uv*woodScale,sx*woodScale,sy*woodScale).rgb;
                if (roof) detail.r = lerp(.61h,detail.r,.33h+.67h*roofSeams);
                if (red) detail.r = lerp(.61h,detail.r,.59h);

                float3 localTown = i.world-float3(_ShrineCityOrigin.x,_ShrineCityOrigin.z,_ShrineCityOrigin.y);
                half wet = 1-smoothstep(-.03,.52,i.world.y-(_NinjaFogParams.w-.205));
                if (roof) c = lerp(half3(.019,.031,.054),half3(.051,.080,.134),detail.r);
                else if (red)
                {
                    half wear = saturate((.58h-detail.r)*3.6h+wet*.30h);
                    c = lerp(half3(.262,.034,.018),half3(.149,.046,.024),wear*.65h);
                }
                else if (plaster)
                {
                    half damp = saturate(wet*.48h+(.61h-detail.r)*2.4h);
                    c = lerp(half3(.42,.324,.224),half3(.217,.162,.105),damp);
                }
                else if (stone) c = half3(.145,.156,.143);
                else c = c*c;
                if (marsh)
                {
                    half top = smoothstep(.15,.73,n.y);
                    half moss = smoothstep(.54,.68,detail.r)*top*(1-wet*.84);
                    half3 peat = lerp(half3(.103,.069,.036),half3(.037,.036,.021),wet);
                    c = lerp(peat,half3(.131,.178,.067),moss);
                }
                if (bamboo)
                {
                    half ring = smoothstep(.88,.97,frac(i.local.y*2.2));
                    c = lerp(half3(.068,.112,.024),half3(.184,.178,.062),ring);
                }
                half relief = roof ? .029h + .065h*roofSeams : (marsh || stone) ? .069h : .022h;
                if (paper) relief = .006h;
                if (red) relief = .015h;
                half contact = lerp(.62h,1,smoothstep(.32h,.62h,detail.g));
                if (roof) contact = lerp(.95h,contact,roofSeams);
                n = Relief(i.world,n,detail.g*relief);
                half3 albedo = c*lerp(.67h,1.18h,detail.r);
                Light moon = GetMainLight(TransformWorldToShadowCoord(i.world));
                half diffuse = saturate(dot(n,moon.direction));
                half shadow = lerp(.12h,1,moon.shadowAttenuation);
                half3 ambient = lerp(half3(.167,.174,.203),half3(.30,.42,.64),
                    saturate(n.y*.58h+.50h));
                half footing = HallContact(localTown,n.y);
                half3 lit = albedo*(ambient*contact*footing + moon.color*diffuse*shadow);

                half sheen = roof ? lerp(.012h,.081h,roofFace) : red ? .033h :
                    (marsh || stone) ? .008h+.057h*wet : .009h;
                half3 halfway = normalize(view+moon.direction);
                half rough = max(detail.b,.28h);
                half grazingGlaze = lerp(1,1.65h,pow(1-saturate(dot(n,view)),3));
                half lobe = pow(saturate(dot(n,halfway)),lerp(112,12,rough));
                lit += moon.color*lobe*sheen*diffuse*shadow*contact*grazingGlaze;

                half warmth = 0;
                [unroll] for (int lamp=0;lamp<8;lamp++)
                {
                    float4 source = ShrineLamps[lamp];
                    float3 ray = source.xyz-localTown;
                    float distanceSquared = dot(ray,ray);
                    half bounce = .28h+.72h*saturate(dot(n,ray*rsqrt(max(.01,distanceSquared))));
                    warmth += exp2(-distanceSquared*.026)*bounce*source.w;
                }
                // The existing lower and upper window bands light the floor and the soffits
                // on opposite sides. A small interior return from the lanterns lifts the beams.
                // Limit extra lighting work to the hall and its approaches.
                UNITY_BRANCH
                if (abs(localTown.x)<37 && localTown.y<33 && localTown.z>-54 && localTown.z<30)
                {
                    half hallMask = (1-smoothstep(29,37,abs(localTown.x)))
                        *(1-smoothstep(29,33,localTown.y))
                        *smoothstep(-54,-46,localTown.z)*(1-smoothstep(22,30,localTown.z));
                    half lower = PanelDiffuse(localTown,n,float4(3.50,-20.65,1.52,15.55),.022);
                    half upper = PanelDiffuse(localTown,n,float4(16.05,-21.1,1.21,13.9),.023);
                    half interior = PanelDiffuse(localTown,n,float4(4.70,-3.4,.84,14.8),.012);
                    half floorReturn = PanelDiffuse(localTown,n,float4(.62,-23.5,.79,15.55),.023)
                        * (.30h+.70h*saturate(-n.y));
                    half arch = lower + upper + interior + floorReturn;
                    float2 fromEntry = localTown.xz-float2(0,-19);
                    half aperture = exp2(-.004*dot(fromEntry,fromEntry))*smoothstep(-1.0,3.0,localTown.y);
                    half skyReturn = aperture*saturate(-n.z*.35h+.47h);
                    half3 timber = lerp(albedo,sqrt(max(albedo,0)),.60h);
                    lit += (albedo*half3(.12,.22,.37)*skyReturn
                         + timber*half3(.76,.40,.18)*arch*footing)*hallMask*contact;
                }
                lit += sqrt(max(albedo,0))*half3(.45,.194,.065)*warmth*contact;
                if (paper)
                {
                    half scatter = smoothstep(.46h,.91h,detail.r);
                    half3 transmitted = lerp(half3(.61,.265,.109),half3(1.02,.59,.30),scatter);
                    transmitted *= .77h+.23h*saturate(dot(n,view));
                    lit = lerp(lit,transmitted,emissive*.92h);
                }
                else
                    lit = lerp(lit,half3(1.37,.66,.25),emissive);
                lit = SoftHighlights(lit);
                float haze = smoothstep(90,390,distance(i.world,GetCameraPositionWS()))*.28;
                return half4(lerp(lit,half3(.032,.056,.089),haze),1);
            }
            ENDHLSL
        }
        UsePass "DeadlyJenga/Ninja/Lacquer/ShadowCaster"
    }
}
