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
            #include "CalderaNoise.cginc"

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
                float2 uv = calderaSkyUV(d);
                float3 sky = tex2Dgrad(_SkyPanorama,uv,calderaWrapGradient(ddx(uv)),
                    calderaWrapGradient(ddy(uv))).rgb;
                return half4(sky*calderaSkyTint(d.y),1);
            }
            ENDCG
        }
    }
}
