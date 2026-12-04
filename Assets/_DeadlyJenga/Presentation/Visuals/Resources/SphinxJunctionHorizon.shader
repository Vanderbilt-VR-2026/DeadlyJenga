// Sphinx Junction far desert: the open sand floor out to the horizon (and the pushed-out dune ridges),
// and the curved painted horizon strips. Both melt into the painted sunset panorama with distance.
Shader "DeadlyJenga/Sphinx Junction/Far desert and horizon strips"
{
    Properties
    {
        [NoScaleOffset] _StripTex ("Painted strip atlas", 2D) = "white" {}
        _Strip ("0 = sand floor, 1 = painted strip", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../SphinxJunction/JunctionLook.hlsl"
            TEXTURE2D(_StripTex); SAMPLER(sampler_StripTex);
            TEXTURE2D(_JunctionGlassPanorama); SAMPLER(sampler_JunctionGlassPanorama);
            float _Strip;
            struct A { float4 p:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; float3 n:TEXCOORD1; float2 uv:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.w = TransformObjectToWorld(i.p.xyz); o.n = TransformObjectToWorldNormal(i.n);
                o.uv = i.uv; o.p = TransformWorldToHClip(o.w);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 m = mul(_JunctionWorldToMap, float4(i.w, 1)).xyz;
                float range = length(m.xz);
                float3 view = i.w - GetCameraPositionWS();
                float distanceToEye = length(view);
                // What the painted panorama shows in this direction: the far end of every fade.
                float3 painted = JunctionPanorama(TEXTURE2D_ARGS(_JunctionGlassPanorama, sampler_JunctionGlassPanorama),
                    JunctionSkyDirection(view / distanceToEye), 3);
                if (_Strip > .5)
                {
                    half4 art = SAMPLE_TEXTURE2D(_StripTex, sampler_StripTex, i.uv);
                    clip(art.a - .57);
                    float haze = .42 + .4 * smoothstep(380.0, 620.0, distanceToEye);   // soft, far silhouettes
                    return half4(lerp(art.rgb, painted, haze), 1);
                }
                // Open sand: the same colour, light and dust the 185 m Blender disc ends with.
                float3 direct, ambient;
                JunctionLightTerms(normalize(i.n), i.w, direct, ambient);
                float3 sand = float3(.474, .229, .082) * (1 + .05 * sin(m.x * .043 + sin(m.z * .031) * 2));
                float3 light = lerp(sand * (direct + ambient), float3(.62, .31, .19), .42);
                float3 lit = JunctionAgx(light);
                return half4(lerp(lit, painted, smoothstep(230.0, 900.0, range)), 1);
            }
            ENDHLSL
        }
    }
}
