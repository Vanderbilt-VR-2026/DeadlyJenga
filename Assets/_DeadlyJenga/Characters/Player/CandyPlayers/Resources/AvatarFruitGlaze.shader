Shader "DeadlyJenga/Avatar/FruitGlaze"
{
    Properties
    {
        [MainColor] _BaseColor("Candy color", Color) = (1, 1, 1, 1)
        [HideInInspector] _FruitGlaze("Fruit finish", Float) = 1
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
            #pragma vertex LitPassVertex
            #pragma fragment Frag
            #pragma multi_compile_local_fragment _ _CANDY_CAVITY
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                InputData lighting;
                InitializeInputData(input, half3(0,0,1), lighting);
                InitializeBakedGIData(input, lighting);
                half3 n = lighting.normalWS;
                half3 v = lighting.viewDirectionWS;
                half3 fruit = saturate(_BaseColor.rgb);
                half edge = 1.0h - saturate(dot(n, v));
                half rim = edge * edge * (3.0h - 2.0h * edge);
                half crown = saturate(.5h + .5h * n.y);
                half3 juice = sqrt(fruit);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = fruit * (.84h + .21h * crown);
                surface.smoothness = saturate(_Smoothness + .025h);
                surface.normalTS = half3(0,0,1);
                surface.occlusion = 1;
                surface.alpha = 1;
                half3 color = UniversalFragmentPBR(lighting, surface).rgb;

                // Pigment glows inside the lower edge. Keep the center saturated.
                half lightLevel = saturate(.12h + 1.4h * max(color.r, max(color.g, color.b)));
                half lower = saturate(-n.y * 1.4h);
                color += (fruit * .36h + juice * .11h) * lower * rim * lightLevel;
                half3 reflection = reflect(-v, n);
                half sky = smoothstep(.24h, .82h, reflection.y);
                color += lerp(juice, half3(.75h,.92h,1), .52h) * lightLevel *
                         (.23h * rim + .12h * sky + .23h * sky * rim);

                // A broad overhead softbox produces a curved highlight as the player turns.
                half3 key = normalize(half3(-.44h, .82h, .36h));
                half3 ray = reflection - key;
                half shape = saturate(1.0h - dot(ray * half3(2.0h, 8.0h, 2.0h), ray));
                color += lightLevel * (.35h * shape * shape + .30h * Pow4(shape));
                #if defined(_CANDY_CAVITY)
                    color *= saturate(input.uv.y);
                #endif
                return half4(MixFog(color, lighting.fogCoord), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Universal Render Pipeline/Lit"
}
