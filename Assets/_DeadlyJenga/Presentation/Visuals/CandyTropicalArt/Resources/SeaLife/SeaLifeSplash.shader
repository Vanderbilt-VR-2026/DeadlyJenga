Shader "DeadlyJenga/Sea Life Splash"
{
    Properties
    {
        _Mode("Mark (ring, foam, sheet, droplets, mist)", Float) = 0
        [HideInInspector] _CrestStrength("Displacement foam strength", Range(0,1)) = 1
        [HideInInspector] _Waterline("Waterline (world Y)", Float) = 0
        [HideInInspector] _ClipAtSurface("Clip breach to its own waterline", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+60" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZTest LEqual
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Mode, _Waterline, _ClipAtSurface, _CrestStrength;
            CBUFFER_END
            struct A { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; float worldY:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.uv = i.uv;
                o.color = i.color;
                o.worldY = world.y;
                return o;
            }
            float hash(float2 p)
            {
                float3 q = frac(p.xyx * .1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float noise(float2 p)
            {
                float2 a = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(a), hash(a + float2(1, 0)), f.x), lerp(hash(a + float2(0, 1)), hash(a + 1), f.x), f.y);
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.uv - .5;
                float radius = length(p) * 2;
                float opacity = 0;
                half3 tint = i.color.rgb;
                if (_Mode < .5)
                {
                    float irregular = noise(p * 12 + 7);
                    float edge = radius + (irregular - .5) * .085;
                    float crest = 1 - smoothstep(.015, .075, abs(edge - .82));
                    float inner = 1 - smoothstep(.015, .065, abs(edge - .61));
                    opacity = (crest * (.18 + .72 * smoothstep(.23, .77, irregular)) + inner * (.08 + .19 * irregular)) * (1 - smoothstep(.90, .99, radius));
                }
                else if (_Mode < 1.5)
                {
                    float turbulence = noise(i.uv * 7) * .61 + noise(i.uv * 19 + 3) * .39;
                    float taper = 1 - smoothstep(.29, .98, radius + (.5 - turbulence) * .42);
                    float lace = 1 - smoothstep(.035, .15, abs(turbulence - .53));
                    opacity = taper * max(lace * .77, smoothstep(.51, .81, turbulence) * .56);
                }
                else if (_Mode < 2.5)
                {
                    float t = i.uv.y;
                    float wave = noise(float2(i.uv.x * 8.6, t * 3.2 + 11));
                    float fine = noise(float2(i.uv.x * 21 + t * .8, t * 9 + 19));
                    float side = 1 - smoothstep(.10, .50, abs(p.x + (wave - .5) * .30 + t * t * .16) + t * .067);
                    float tear = 1 - smoothstep(.29, .93, t + (wave - .50) * .61);
                    float filaments = smoothstep(.24 + t * .40, .83, fine + wave * .24);
                    opacity = side * tear * smoothstep(0, .095, t) * (.18 + .75 * filaments);
                    tint *= lerp(half3(.66, .86, .94), half3(1, 1, 1), filaments);
                }
                else if (_Mode < 3.5)
                {
                    float edge = length(float2(p.x * 2.35, p.y * 2));
                    float drop = 1 - smoothstep(.25, .96, edge);
                    float glint = 1 - smoothstep(.13, .68, length((p - float2(.13, .10)) * float2(4, 3)));
                    opacity = drop * (.38 + .59 * glint);
                    tint *= lerp(half3(.68, .86, .92), half3(1, 1, 1), glint);
                }
                else if (_Mode < 4.5)
                {
                    float wisp = noise(p * 4 + 8);
                    opacity = (1 - smoothstep(.24, .99, radius + (wisp - .5) * .2)) * (.34 + .64 * wisp);
                }
                else if (_Mode < 5.5)
                {
                    float rim = 1 - smoothstep(.04, .17, abs(radius - .76));
                    float glint = 1 - smoothstep(.05, .29, length((p + float2(.17, -.17)) * 2));
                    opacity = (rim * .60 + glint * .76) * (1 - smoothstep(.88, 1, radius));
                }
                else
                {
                    float along = i.uv.x, side = abs(p.y) * 2;
                    float grains = noise(float2(along * 19 - _Time.y * 1.9, i.uv.y * 5.0));
                    float crest = 1 - smoothstep(.13, .86, side + .14 * (grains - .5));
                    float edge = smoothstep(0, .045, along) * (1 - smoothstep(.25, 1, along));
                    float ruffle = .63 + .37 * smoothstep(.22, .78, grains);
                    opacity = crest * edge * ruffle * _CrestStrength;
                    tint *= lerp(half3(.63, .83, .92), half3(1, 1, 1), crest);
                }
                if (_ClipAtSurface < -.5)
                {
                    float depth = _Waterline - i.worldY;
                    clip(min(depth, _Waterline - GetCameraPositionWS().y + .02));
                    opacity *= smoothstep(0, .18, depth);
                }
                if (_ClipAtSurface > .5)
                {
                    // Transparent ocean does not write depth. The animal's own plane keeps airborne marks above it.
                    float height = i.worldY - _Waterline;
                    clip(min(height + .02, GetCameraPositionWS().y - _Waterline + .04));
                    opacity *= _Mode > 1.5 && _Mode < 5.5 ? smoothstep(-.02, .28, height) : 1;
                }
                return half4(tint, i.color.a * opacity);
            }
            ENDHLSL
        }
    }
}
