Shader "DeadlyJenga/Caldera/AshSky"
{
    Properties
    {
        [NoScaleOffset] _SkyPanorama("Volcanic ash panorama", 2D) = "gray" {}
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

            sampler2D _SkyPanorama;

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
                float longitude = atan2(d.x, d.z);
                float latitude = asin(clamp(d.y, -1, 1));
                const float inversePi = .3183098862;
                float2 uv = float2(longitude * (.5 * inversePi), latitude * inversePi) + .5;
                float2 dx = ddx(uv);
                float2 dy = ddy(uv);
                dx.x -= round(dx.x);
                dy.x -= round(dy.x);
                float3 sky = tex2Dgrad(_SkyPanorama, uv, dx, dy).rgb;
                float bank = smoothstep(.0,.58,d.y);
                float3 tint = lerp(float3(.77,.64,.80),float3(.56,.55,.95),bank);
                return half4(sky*tint,1);
            }
            ENDCG
        }
    }
}
