Shader "DeadlyJenga/Avatar/FruitGlaze"
{
    Properties
    {
        [MainColor] _BaseColor("Candy color", Color) = (1, 1, 1, 1)
        _Smoothness("Polish", Range(0,1)) = .78
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _Cutoff("Cutoff", Float) = .5
        [HideInInspector] _BaseMap("Base", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Glaze"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 ambientFog : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS);
                o.positionWS = pos.positionWS;
                o.positionCS = pos.positionCS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.ambientFog = half4(SampleSH(o.normalWS), ComputeFogFactor(pos.positionCS.z));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.normalWS);
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(i.positionWS));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #endif
                Light sun = GetMainLight(shadowCoord);
                half3 direct = sun.color * sun.distanceAttenuation * sun.shadowAttenuation;
                half nl = dot(n, sun.direction);
                half edge = 1.0h - saturate(dot(n, v));
                half fresnel = edge * edge * edge;
                half3 fruit = saturate(_BaseColor.rgb);
                half3 ambient = max(i.ambientFog.rgb, half3(.095h,.10h,.13h));
                half3 diffuse = ambient + direct * saturate((nl + .32h) * .76h);
                // Dense pigment at the base and a brighter crown, in world space.
                half3 color = fruit * diffuse * (.86h + .19h * n.y);
                half3 juice = sqrt(fruit);
                half back = saturate(-nl) * edge;
                color += juice * (direct * (.36h * back) + ambient * (.42h * edge));

                // Broad tinted reflection beneath a narrow white glaze.
                half3 reflected = reflect(-v, n);
                half highlight = saturate(dot(reflected, sun.direction));
                half broad = Pow4(highlight);
                half tight = Pow4(broad);
                half polish = lerp(tight * tight, Pow4(tight), _Smoothness);
                color += direct * (juice * broad * .115h + polish * .86h) * saturate(4.0h * nl);
                half sky = smoothstep(.16h, .76h, reflected.y);
                half3 skyColor = half3(.68h,.85h,1.0h);
                half3 lightLevel = min(ambient + direct * .36h, 1.2h);
                color += skyColor * lightLevel * (sky * .105h + fresnel * (.18h + .58h * sky));
                return half4(MixFog(color, i.ambientFog.w), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Universal Render Pipeline/Lit"
}
