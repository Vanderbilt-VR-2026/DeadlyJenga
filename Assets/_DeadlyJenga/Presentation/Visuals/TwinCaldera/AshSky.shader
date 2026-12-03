Shader "DeadlyJenga/Caldera/AshSky"
{
    Properties
    {
        [NoScaleOffset] _SkyPanorama("Volcanic ash panorama", 2D) = "gray" {}
        [NoScaleOffset] _RidgeAtlas("Far volcanic skyline", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "CalderaNoise.cginc"

            sampler2D _SkyPanorama;
            sampler2D _RidgeAtlas;

            struct SkyData
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            SkyData vert(appdata_base v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                SkyData o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.vertex);
                o.direction = v.vertex.xyz;
                return o;
            }

            half4 frag(SkyData i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.direction);
                float2 uv = calderaSkyUV(d);
                float2 dx = calderaWrapGradient(ddx(uv));
                float2 dy = calderaWrapGradient(ddy(uv));
                float3 sky = tex2Dgrad(_SkyPanorama,uv,dx,dy).rgb;
                // The volume bake ends at elevation zero. Dissolve the last
                // cloud bank into a palette sample just beneath that boundary.
                if (abs(d.y) < .096)
                {
                    float2 horizonUV = float2(uv.x,calderaHorizonLatitude);
                    float3 horizon = tex2Dgrad(_SkyPanorama,horizonUV,
                        float2(dx.x,0),float2(dy.x,0)).rgb;
                    sky = lerp(sky,horizon,calderaHorizonBlend(d.y));
                }
                sky *= calderaSkyTint(d.y);
                float2 ridgeDx = float2(dx.x,ddx(d.y)*3.074);
                float2 ridgeDy = float2(dy.x,ddy(d.y)*3.074);
                if (d.y > -.012 && d.y < .15)
                {
                    float elevation = saturate((d.y+.012)/.162);
                    float2 ridgeUV = float2(uv.x,.501+elevation*.498);
                    float4 ridge = tex2Dgrad(_RidgeAtlas,ridgeUV,ridgeDx,ridgeDy);
                    sky = lerp(sky,ridge.rgb*float3(.43,.33,.43),ridge.a*.83);
                }
                return half4(sky,1);
            }
            ENDCG
        }
    }
}
