Shader "Candy Tropical/Body Feedback"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        _SandTex ("Shared island sand", 2D) = "white" {}
        _Masks ("Ink and sweat masks", 2D) = "black" {}
        _State ("Fatigue / lost health / sprint / sand", Vector) = (0,0,0,0)
        _Powerups ("Jump / speed", Vector) = (0,0,0,0)
        _Ink ("Player ink", Color) = (0,1,1,1)
        _Recovery ("Healing", Float) = 0
        _Impact ("Impact", Float) = 0
        _Bearing ("Hit direction", Vector) = (0,0,0,0)
        _FeedbackTime ("Unscaled clock", Float) = 0
        _DeathKind ("Sand 1 / water 2", Float) = 0
        _Age ("Death age", Float) = 0
        _Wipe ("Return to play", Float) = 0
        _StaminaStyle ("Stamina look: 0 original, 1 revised", Float) = 0
        _StaminaRecover ("Stamina recovering", Float) = 0
        _HeadView ("Head view: tangents, lens mode, line width", Vector) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Masks); SAMPLER(sampler_Masks);
            TEXTURE2D(_SandTex); SAMPLER(sampler_SandTex);
            CBUFFER_START(UnityPerMaterial)
            half4 _State, _Ink, _Bearing, _Powerups;
            half _Recovery, _Impact, _DeathKind, _Wipe, _StaminaStyle, _StaminaRecover;
            float _Age, _FeedbackTime;
            float4 _HeadView;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float4 screen:TEXCOORD0; float3 head:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world=TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(world);
                o.screen=ComputeScreenPos(o.positionCS);
                // The ray from this eye in the head mesh's own axes: both eyes see the same edge, far away.
                float3 ray=world-GetCameraPositionWS();
                float3x3 axes=(float3x3)GetObjectToWorldMatrix();
                o.head=float3(dot(ray,normalize(axes._m00_m10_m20)),dot(ray,normalize(axes._m01_m11_m21)),dot(ray,normalize(axes._m02_m12_m22)));
                return o;
            }
            // VR: a head-fixed view whose edges sit well inside the lens. PC (and canvas use): the screen itself.
            float2 ViewUV(Varyings i)
            {
                if (_HeadView.z>.5) return i.head.xy/max(i.head.z,1e-4)/_HeadView.xy*.5+.5;
                return i.screen.xy/i.screen.w;
            }
            // In VR the view runs past the masks' edges; mirror them there instead of smearing the last pixel.
            float2 Mirror(float2 uv) { return 1-abs(1-abs(uv)); }
            // Premultiplied accumulation, converted once for the UI blend at the end.
            void Layer(inout half4 result, half3 color, half alpha)
            {
                alpha=saturate(alpha);
                result.rgb=color*alpha+result.rgb*(1-alpha);
                result.a=alpha+result.a*(1-alpha);
            }
            float Grain(float2 p)
            {
                float3 q=frac(float3(p.xyx)*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float Smooth(float2 p)
            {
                float2 cell=floor(p);float2 f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(Grain(cell),Grain(cell+float2(1,0)),f.x),lerp(Grain(cell+float2(0,1)),Grain(cell+1),f.x),f.y);
            }
            // Revised stamina look: same tunnel, haze and sweat, with softer layered falloff,
            // a slow breathing edge, syrupy warm haze and glossy beaded sweat. Center stays clear.
            void StaminaRevised(inout half4 result, float2 uv, float2 p, half edge, half fatigue)
            {
                float angle=atan2(p.y,p.x);
                // Slow breathing (faster when tired) and a soft uneven edge; no jitter for VR comfort.
                float breath=sin(_FeedbackTime*lerp(1.3,2.6,fatigue))*.018*fatigue;
                float wobble=(Smooth(float2(angle*1.6+11,_FeedbackTime*.12))-.5)*.07;
                half shaped=edge+wobble-breath;
                half inner=lerp(1.04,.6,fatigue);
                // Warm syrup haze first: a caramel band just inside the dark ring, slowly flowing.
                float flow=Smooth(float2(angle*3+_FeedbackTime*.35,edge*4-_FeedbackTime*.5))*.6
                    +Smooth(float2(angle*7-_FeedbackTime*.2,edge*9))*.4;
                half band=smoothstep(inner-.3,inner,shaped)*(1-smoothstep(inner+.05,inner+.3,shaped));
                Layer(result,half3(1,.6,.28),band*fatigue*(.08+.10*flow));
                Layer(result,half3(.98,.86,.7),smoothstep(.5,1.1,edge)*fatigue*.03);
                // Dark tunnel in two layers on top: a soft warm-dark penumbra, then a deep core at the frame.
                half penumbra=smoothstep(inner-.04,inner+.42,shaped);
                penumbra*=penumbra*(3-2*penumbra);
                half core=smoothstep(inner+.14,inner+.52,shaped);
                Layer(result,half3(.05,.02,.03),penumbra*(.32+.5*fatigue));
                Layer(result,half3(.006,.003,.012),core*(.4+.55*fatigue));
                // Sweat: beaded drops that slide at different speeds, darker rim and a bright glint.
                half near=smoothstep(.5,1.05,edge);
                float column=floor(uv.x*14);
                float speed=.02+Grain(float2(column,4))*.035;
                float2 suv=float2(uv.x,frac(uv.y+_FeedbackTime*speed));
                half4 sweat=SAMPLE_TEXTURE2D(_Masks,sampler_Masks,Mirror(suv));
                half4 lower=SAMPLE_TEXTURE2D(_Masks,sampler_Masks,Mirror(suv+float2(0,.006)));
                half body=sweat.a;
                half rim=saturate(lower.a-sweat.a)*2;
                Layer(result,half3(.08,.16,.2),(sweat.b*.24+rim*.35)*near*fatigue);
                Layer(result,half3(.78,.93,1),body*near*fatigue*.55);
                half glint=pow(saturate(body*1.25-.25),6);
                Layer(result,half3(1,1,1),glint*near*fatigue*.9);
                // Recovery: the ring loosens outward with a brief cool, clean exhale at the rim.
                half exhale=smoothstep(.95,1.3,edge)*_StaminaRecover;
                Layer(result,half3(.75,.95,1),exhale*.16);
            }
            void ImpactPaint(inout half4 result, float2 p)
            {
                float2 bearing=_Bearing.xy;
                float bLenSq=dot(bearing,bearing);
                float isDirectional=step(.01,bLenSq);
                float2 safeDir=bearing*rsqrt(max(bLenSq,1e-5));
                float2 inward=-safeDir;
                float2 tangent=float2(-inward.y,inward.x);
                float2 local=p-safeDir*.94;
                float size=lerp(.64,1,_Impact);
                float2 splat=float2(dot(local,tangent)*1.85,dot(local,inward)*3.1)/size;
                float2 distorted=splat+float2(.075*sin(splat.y*19),.085*sin(splat.x*22));
                float shape=1-length(distorted);
                // Detached droplets extend the impact along the edge.
                shape=max(shape,.19-length((splat-float2(-1.13,.36))*float2(.8,1)));
                shape=max(shape,.13-length(splat-float2(1.27,.08)));
                shape=max(shape,.16-length((splat-float2(.59,.99))*float2(1,.75)));
                float antialias=max(fwidth(shape),.001);
                half coat=smoothstep(-antialias,antialias,shape);
                half bevel=smoothstep(0,.15,shape)*(1-smoothstep(.15,.47,shape));
                float2 slope=float2(ddx(shape),ddy(shape))/max(fwidth(shape),.001);
                float3 normal=normalize(float3(-slope*bevel*2.6,1));
                half glint=pow(saturate(dot(normal,normalize(float3(-.31,.44,1)))),26);
                half3 baseColor=lerp(_Ink.rgb,half3(1,.32,.66),.38);
                half3 paint=baseColor*(.66+.48*smoothstep(0,.45,shape));
                paint+=half3(1,.92,.85)*glint*.85;
                half dirAlpha=coat*smoothstep(0,.42,_Impact)*.96;
                half radial=length(p*float2(1,.92));
                half omniAlpha=smoothstep(.55,1.05,radial)*.7*smoothstep(0,.42,_Impact);
                Layer(result,paint,lerp(omniAlpha,dirAlpha,isDirectional));
            }
            half4 Frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv=ViewUV(i);
                float2 p=uv*2-1;
                half4 result=0;
                half edge=length(p*float2(1,.92));
                if (_DeathKind<.5)
                {
                    // Jump (grape) and speed (lime) tint the edges; wide enough to notice while moving.
                    half peripheral = smoothstep(.42, 1.18, edge);
                    half rim = smoothstep(.85, 1.3, edge);
                    // A slow glow that breathes and drifts around the rim, so a running boost reads as alive.
                    float around = atan2(p.y, p.x);
                    half breathe = .82 + .18 * sin(_FeedbackTime * 2.4);
                    half drift = .75 + .25 * sin(around * 3 + _FeedbackTime * 1.6);
                    Layer(result, half3(.61,.27,1), (peripheral * .30 + rim * .22 * drift) * breathe * _Powerups.x);
                    Layer(result, half3(.66,1,.12), (peripheral * .28 + rim * .20 * (1.5 - drift)) * breathe * _Powerups.y);
                    half fatigue=_State.x;
                    if (_StaminaStyle>.5 && (fatigue>.001 || _StaminaRecover>.001))
                        StaminaRevised(result,uv,p,edge,fatigue);
                    else if (fatigue>.001)
                    {
                        // Tunnel vision: the dark ring moves in and gets darker as grip runs out.
                        half inner=lerp(1.04,.6,fatigue);
                        half closing=smoothstep(inner,inner+.42,edge);
                        Layer(result,half3(.012,.008,.025),closing*(.3+.66*fatigue));
                        // Heat haze: a faint warm veil that drifts over the edges, never the center.
                        half haze=fatigue*(.08+.04*sin(uv.y*21+_FeedbackTime*1.7)+.03*sin(uv.x*13-_FeedbackTime*1.1));
                        half hazeEdge=smoothstep(.5,1.1,edge);
                        Layer(result,half3(.95,.86,.74),haze*hazeEdge);
                        // Sweat runs down the screen and gathers near the edges.
                        half near=smoothstep(.45,1.05,edge);
                        half4 sweat=SAMPLE_TEXTURE2D(_Masks,sampler_Masks,Mirror(float2(uv.x,frac(uv.y+_FeedbackTime*.03))));
                        Layer(result,half3(.11,.27,.31),sweat.b*near*fatigue*.32);
                        Layer(result,half3(.82,.97,1),sweat.a*near*fatigue*.9);
                    }
                    if (_State.z>.001)
                    {
                        // Sprint focus: the periphery goes pale and soft, and the view narrows.
                        // The pale sprint veil fades as fatigue rises, so it never greys out the dark stamina tunnel.
                        float s=_State.z*(1-.8*saturate(_State.x));
                        float shake=0; // no jitter: it is uncomfortable in VR
                        half narrow=smoothstep(.62-.2*s+shake,1.1,edge);
                        // A gentle stride rhythm in the veil, and faint wind streaks sliding out at the very rim.
                        half stride=.88+.12*sin(_FeedbackTime*6.5);
                        Layer(result,half3(.88,.97,1),narrow*s*.34*stride);
                        // Wider, softer halo stands in for blur (no scene grab pass).
                        Layer(result,half3(.95,1,1),smoothstep(.3,.9,edge+shake)*s*.12);
                        float spoke=atan2(p.y,p.x)*9.549;
                        half streak=pow(saturate(1-abs(frac(spoke)-.5)*4),2)*step(.45,Grain(float2(floor(spoke),5)));
                        half travel=frac(edge*1.6-_FeedbackTime*1.3+Grain(float2(floor(spoke),7)));
                        Layer(result,half3(1,1,1),streak*smoothstep(.85,1.15,edge)*smoothstep(.2,.6,travel)*(1-travel)*s*.22);
                    }
                    if (_State.y>.001)
                    {
                        // Glossy candy-paint splatter: bright shifting colors, wet highlights, drips and sugar sparkle.
                        half4 masks=SAMPLE_TEXTURE2D(_Masks,sampler_Masks,Mirror(uv));
                        half damage=saturate(_State.y*1.3);
                        half growth=saturate((damage-masks.g)*6);
                        half blob=smoothstep(.02,.06,masks.r);
                        half ink=blob*growth;
                        // Drips run down from paint above them and get longer as health drops.
                        float cols=26;
                        float column=floor(uv.x*cols);
                        float dripLen=(.04+Grain(float2(column,3))*.16)*saturate(damage*1.4);
                        half dripShape=1-smoothstep(.1,.42,abs(frac(uv.x*cols)-.5)*2);
                        half2 dripMask=SAMPLE_TEXTURE2D(_Masks,sampler_Masks,Mirror(float2(uv.x,saturate(uv.y+dripLen*.55)))).rg;
                        half above=smoothstep(.02,.06,dripMask.r)*saturate((damage-dripMask.g)*6);
                        half drip=above*dripShape*step(.35,Grain(float2(column,9)))*(1-ink);
                        half coat=saturate(ink+drip);
                        // Pretty candy palette around the player's own color.
                        half hueMix=frac(masks.r*3.1+Grain(floor(uv*float2(5,4)))*.55);
                        half3 pink=half3(1,.38,.74), mint=half3(.35,1,.78), sun=half3(1,.88,.35), grape=half3(.66,.45,1);
                        half3 color=lerp(_Ink.rgb,pink,smoothstep(.12,.34,hueMix));
                        color=lerp(color,sun,smoothstep(.34,.52,hueMix));
                        color=lerp(color,mint,smoothstep(.52,.72,hueMix));
                        color=lerp(color,grape,smoothstep(.72,.92,hueMix));
                        color=lerp(color,_Ink.rgb*1.15,.35);
                        // Fake a rounded wet surface from the blob mask gradient.
                        float2 slope=float2(ddx(masks.r),ddy(masks.r))*38;
                        float3 normal=normalize(float3(-slope,1));
                        float3 lightDir=normalize(float3(-.45,.7,.6));
                        float3 halfway=normalize(lightDir+float3(0,0,1));
                        half gloss=pow(saturate(dot(normal,halfway)),48)*(.55+.45*saturate(masks.r*2));
                        half rim=(1-smoothstep(.04,.14,masks.r))*blob;
                        half depth=saturate(masks.r*1.6);
                        color*=.78+.3*depth;
                        color=lerp(color,half3(1,1,1),rim*.28);
                        color+=gloss*half3(1,.97,1);
                        half sparkle=step(.985,Grain(floor(uv*float2(260,150))))*(.5+.5*sin(_FeedbackTime*5+Grain(floor(uv*160))*40));
                        color+=sparkle*ink*half3(1,1,1)*.9;
                        color=lerp(color,half3(.7,1,.85),_Recovery*.2);
                        Layer(result,color,coat*.95);
                        // Low health: a soft heartbeat in a candy-red rim, stronger as health drops.
                        half danger=saturate((_State.y-.35)/.45);
                        half pulse=pow(.5+.5*sin(_FeedbackTime*7.2),2);
                        Layer(result,half3(1,.16,.32),smoothstep(.72,1.25,edge)*danger*(.10+.22*pulse));
                    }
                    if (_Impact>.001) ImpactPaint(result,p);
                    Layer(result,half3(.35,1,.76),smoothstep(.88,1.25,edge)*_Recovery*.22);
                    result *= smoothstep(.28, .55, edge);
                }
                if (_State.w>.001 || (_DeathKind>.5 && _DeathKind<1.5))
                {
                    half dead=_DeathKind>.5 ? saturate(_Age/.32) : 0;
                    float progress=_State.w;
                    float level=lerp(.015+progress*.37,1.15,dead);
                    float wave=sin(uv.x*7+1)*.025+sin(uv.x*19+_FeedbackTime*.4)*.012+sin(uv.x*43)*.005;
                    float bank=max(level-uv.y+wave,(abs(p.x)-1+progress*.25-uv.y*.22)*.55);
                    half sand=smoothstep(-.009,.009,bank);
                    half ridge=1-smoothstep(.008,.055,abs(bank));
                    half3 grains=SAMPLE_TEXTURE2D(_SandTex,sampler_SandTex,uv*float2(1.4,.9)).rgb;
                    half dune=.86+.09*sin(uv.y*17+sin(uv.x*9)*2);
                    half3 color=grains*dune+half3(.15,.09,.025)*ridge;
                    color*=1-.16*exp(-abs(bank-.05)*35);
                    Layer(result,color,sand);
                }
                if (_DeathKind>1.5)
                {
                    half fall=saturate(_Age/.45);
                    half3 water=lerp(half3(.015,.48,.58),half3(.006,.045,.15),saturate(fall*.7+(1-uv.y)*.4));
                    half rays=pow(saturate(sin(uv.x*24+sin(uv.y*5+_FeedbackTime)*.6)),6)*uv.y*.07;
                    float2 grid=uv*float2(7,5)+float2(0,-_Age*.9);
                    float2 id=floor(grid);
                    float seed=Grain(id);
                    float2 cell=frac(grid)-float2(.2+seed*.6,.2+Grain(id+19)*.6);
                    float bubble=length(cell*float2(1,1.2));
                    float radius=.045+seed*.065;
                    half ring=(1-smoothstep(.006,.017,abs(bubble-radius)))*smoothstep(.45,1,edge);
                    ring*=step(.43,seed)*(.35+.65*saturate(-cell.x/radius+cell.y/radius));
                    Layer(result,water+rays,lerp(.3,.96,fall));
                    Layer(result,half3(.49,.9,1),ring*.38*(1-fall*.65));
                }
                result.rgb/=max(result.a,.0001);
                result.a*=1-saturate(_Wipe);
                return result;
            }
            ENDHLSL
        }
    }
}
