Shader "DeadlyJenga/Fossil Basin"
{
    Properties
    {
        [NoScaleOffset] _MineralField("Mineral pigment and fine relief", 2D)="gray" {}
        _Surface("Surface", Float)=0
        [HideInInspector] _Cull("Cull", Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct In { float4 pos:POSITION; float3 normal:NORMAL; half4 color:COLOR; float4 lamp:TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out { float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; half4 color:COLOR; float3 local:TEXCOORD2; float3 lamp:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
            TEXTURE2D(_MineralField); SAMPLER(sampler_MineralField);
            CBUFFER_START(UnityPerMaterial)
            float _Surface;
            CBUFFER_END
            Out vert(In v)
            {
                Out o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(v.pos.xyz);o.local=v.pos.xyz;
                o.lamp=mul((float3x3)GetObjectToWorldMatrix(),v.lamp.xyz);
                o.pos=TransformWorldToHClip(o.world);o.normal=TransformObjectToWorldNormal(v.normal);o.color=v.color;return o;
            }
            float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
            float noise(float2 p)
            {
                float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            float paletteMatch(float3 rgb, float3 entry)
            {
                float3 delta=abs(rgb*255-entry);
                return 1-saturate(max(delta.x,max(delta.y,delta.z)));
            }
            float3 boneNormal(float3 normal, float3 dx, float3 dy, float height)
            {
                float3 tangentX=cross(dy,normal);
                float3 tangentY=cross(normal,dx);
                float area=dot(dx,tangentX);
                float3 gradient=(ddx(height)*tangentX+ddy(height)*tangentY)*sign(area);
                return normalize(normal-clamp(gradient/max(abs(area),1e-7),-.55,.55));
            }
            half4 frag(Out i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 ray=normalize(i.world-GetCameraPositionWS());
                float3 sun=normalize(float3(-.31,.096,.94));
                if(_Surface>1.5)
                {
                    float h=max(0,ray.y);
                    float3 sky=lerp(float3(.96,.30,.19),float3(.135,.095,.37),smoothstep(-.03,.25,h));
                    float2 uv=ray.xz/(h+.12);
                    float cloud=noise(uv*float2(1.7,3.7))*.68+noise(uv*5.6)*.32;
                    sky=lerp(sky,float3(.98,.31,.33),smoothstep(.49,.71,cloud)*smoothstep(.005,.12,h)*.74);
                    float ridge=-.027+.022*noise(ray.xz*48)+.016*noise(ray.xz*100);
                    sky=lerp(sky,float3(.23,.095,.17),1-smoothstep(ridge-.003,ridge,ray.y));
                    float glow=saturate(dot(ray,sun));
                    return half4(sky+float3(1,.52,.18)*pow(glow,120)+float3(1,.92,.65)*smoothstep(.99956,.99975,glow),1);
                }
                if(_Surface>.5)
                {
                    float2 p=i.world.xz;
                    float wave=noise(p*float2(.86,3.3)+_Time.y*.10)*.65+noise(p*float2(1.7,8)-_Time.y*.17)*.35;
                    float shine=smoothstep(.64,.83,wave);
                    float reflected=pow(saturate(dot(normalize(ray.xz),normalize(sun.xz))),32);
                    return half4(float3(.023,.017,.033)+wave*float3(.016,.012,.024)+shine*(float3(.09,.055,.085)+reflected*float3(.73,.28,.07)),1);
                }
                // Lit like the Blender target renders: a low warm sun, a violet sky fill and a warm sand bounce.
                float3 n=normalize(i.normal);
                float3 light=normalize(float3(-.677,.388,-.626));
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 shadowCoord=ComputeScreenPos(TransformWorldToHClip(i.world));
                #else
                float4 shadowCoord=TransformWorldToShadowCoord(i.world);
                #endif
                float shadow=GetMainLight(shadowCoord,i.world,half4(1,1,1,1)).shadowAttenuation;
                float contact=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.pos)).indirectAmbientOcclusion;
                float3 c=i.color.rgb;
                // The central three skeletons use the cortical ivory palette entry (245,215,166).
                float cortical=paletteMatch(c,float3(245,215,166));
                float exhibitBone=paletteMatch(c,float3(238,214,172));
                float tooth=paletteMatch(c,float3(250,236,205));
                float cartilage=paletteMatch(c,float3(214,186,146));
                float2 grain=i.local.xz+float2(.36,.63)*i.local.y;
                float weather=noise(grain*7);
                float fine=noise(grain*28);
                float patina=weather+.25*fine;
                float mineral=abs(noise(grain*2.3+noise(grain*6)*.17)-.5);
                float vein=(1-smoothstep(.005,.023,mineral))*smoothstep(.40,.7,noise(grain*4.3));
                float bone=smoothstep(.52,.71,c.g)*smoothstep(.62,.81,c.r)*smoothstep(.5,.58,c.b);
                float pore=smoothstep(.76,.91,noise(grain*64));
                float stain=smoothstep(.38,.78,noise(grain*1.6+noise(grain*5)*.3));
                // Oxidized teal: deeper and greener than the old candy cyan.
                float teal=saturate((min(c.g,c.b)-c.r-.15)*5);
                float clay=smoothstep(.19,.34,c.r-c.g)*smoothstep(.49,.73,c.r)*(1-smoothstep(.46,.55,c.g));
                c=lerp(c,c*float3(1.42,.89,.84),teal);
                // Lantern glass (warm yellow, little blue) glows.
                float glass=smoothstep(.95,.99,c.r)*smoothstep(.78,.82,c.g)*(1-smoothstep(.5,.58,c.b));
                // Weathered cream bone: stained cavities, pores and darker undersides.
                float under=saturate(-n.y);
                c*=1-bone*(vein*.16+pore*.07+stain*.06+under*.12);
                // Cream-pink ivory like the Blender bone material.
                c=lerp(c,saturate(lerp(c,float3(.96,.85,.68),.55)*float3(1.04,1.0,1.02)+.03),bone);
                float3 pigment=c;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                pigment=SRGBToLinear(pigment);
                #endif
                // The Blender material uses object-space mineral color at 3.5 and bump at 28.
                // Member-local coordinates keep the weathering attached when a fossil falls.
                float3 weights=abs(TransformWorldToObjectNormal(n));
                weights*=weights;
                weights/=max(.001,weights.x+weights.y+weights.z);
                float2 field=SAMPLE_TEXTURE2D(_MineralField,sampler_MineralField,i.local.yz).rg*weights.x
                    +SAMPLE_TEXTURE2D(_MineralField,sampler_MineralField,i.local.zx).rg*weights.y
                    +SAMPLE_TEXTURE2D(_MineralField,sampler_MineralField,i.local.xy).rg*weights.z;
                float mineralRamp=saturate((field.r-.30)/.40);
                float3 mineralColor=lerp(float3(.50,.47,.40),float3(.78,.73,.62),mineralRamp);
                float height=(field.r-.5)*.013+(field.g-.5)*.032;
                float3 dx=ddx(i.world),dy=ddy(i.world);
                float3 reliefNormal=boneNormal(n,dx,dy,height);
                // Negative normal divergence marks recessed parts of the curved bone.
                float curvature=dot(ddx(n),dx)/max(dot(dx,dx),1e-5)+dot(ddy(n),dy)/max(dot(dy,dy),1e-5);
                float crevice=smoothstep(.12,1.4,-curvature);
                float3 litNormal=normalize(lerp(n,reliefNormal,bone*.72));
                float ndl=dot(litNormal,light);
                float key=saturate(ndl)*(.22+.78*shadow);
                float skyward=.5+.5*litNormal.y;
                float3 ambient=float3(.40,.52,1)*.34*skyward+float3(1,.51,.28)*.24*(1.15-skyward);
                // Keep bounce in cast shadows while separating the shaded sides of clay and teal blocks.
                ambient*=1-max(clay*(1-glass),teal)*(.20*(1-saturate(ndl))+.18*(1-shadow));
                // Bones wrap the light softly, so their shaded side stays cream.
                float wrap=saturate((ndl+.50)/1.50)*(.40+.60*shadow);
                float3 keyColor=lerp(float3(1.23,.82,.53),float3(.91,.75,.65),bone);
                // Sunset bounce on deck edges and fill underneath the galleries.
                ambient+=clay*float3(.095,.050,.035)*skyward+teal*float3(.034,.095,.10);
                float cavity=1-i.color.a;
                float3 bounce=bone*lerp(float3(.265,.18,.165),float3(.32,.23,.20),skyward);
                bounce*=1-.70*cavity;
                float3 lit=pigment*((ambient+bounce)*lerp(1,contact,.88)+lerp(key,wrap,bone*.30)*keyColor*lerp(1,contact,.22))*(.94+.09*patina);
                float glossy=lerp(.06,.085,bone)*pow(saturate(dot(litNormal,normalize(light-ray))),lerp(24,32,bone))*shadow;
                float3 surface=lit+glossy*float3(1,.7,.45);
                // Roll off lit ivory above the shade range, preserving its color ratios.
                float peak=max(surface.r,max(surface.g,surface.b));
                float excess=max(0,peak-.35);
                float rolloff=excess-(excess/(1+5.5*excess));
                surface*=1-bone*rolloff/max(peak,.001);
                // Keep the mineral variation visible through the highlight shoulder.
                float nearDetail=1-smoothstep(15,46,length(i.world-GetCameraPositionWS()));
                float3 relief=lerp(1,mineralColor/float3(.64,.60,.51),lerp(.24,.80,nearDetail));
                relief*=1-.22*crevice-.08*(1-shadow);
                // The Blender AO node blends toward umber inside overlapping bones.
                relief*=lerp(float3(1,1,1),float3(.29,.22,.18),cavity);
                surface*=lerp(1,relief,bone*.90);
                // The original faceoff uses cortical fossil under a sun and two broad area lights.
                float sandFill=saturate(.5+.5*dot(litNormal,normalize(float3(-.33,.759,-.561))));
                float violetFill=saturate(.5+.5*dot(litNormal,normalize(float3(.385,.682,.622))));
                float3 fossilLight=float3(.29,.26,.30)
                    +sandFill*float3(.53,.29,.18)+violetFill*float3(.21,.22,.34)
                    +float3(1,.69,.43)*wrap*1.50;
                // Keep the different Blender pigments under the same sun, sand bounce and sky fill.
                float3 fossilPigment=lerp(float3(.77,.56,.34),mineralColor,exhibitBone);
                fossilPigment=lerp(fossilPigment,lerp(float3(.70,.62,.48),float3(.90,.84,.70),mineralRamp),tooth);
                fossilPigment=lerp(fossilPigment,lerp(float3(.42,.35,.27),float3(.66,.57,.44),mineralRamp),cartilage);
                float3 fossilSurface=fossilPigment*fossilLight*lerp(1,contact,.65);
                fossilSurface*=lerp(float3(1,1,1),float3(.47,.36,.30),cavity);
                fossilSurface*=lerp(.93,1.07,mineralRamp);
                // A soft shoulder preserves contour on the broadest sunlit ribs.
                fossilSurface/=1+.36*fossilSurface;
                // Match the warm ivory exposure in the Blender faceoff overview.
                surface=lerp(surface,fossilSurface*float3(.78,.68,.82),saturate(cortical+exhibitBone+tooth+cartilage));
                float lampDistanceSq=dot(i.lamp,i.lamp);
                float lampFacing=saturate(dot(n,i.lamp)*rsqrt(max(.01,lampDistanceSq)));
                float spill=lampFacing*(1-smoothstep(.3,3.8,lampDistanceSq))/(.65+lampDistanceSq);
                return half4(surface+spill*float3(.52,.21,.045)*pigment+glass*pigment*float3(1.8,1.12,.50),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
