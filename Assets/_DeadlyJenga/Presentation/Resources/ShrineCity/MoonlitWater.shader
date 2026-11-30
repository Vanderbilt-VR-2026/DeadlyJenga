Shader "DeadlyJenga/Shrine City/Moonlit Water"
{
    Properties
    {
        _Panorama("Lake horizon", 2D)="black"{}
        _Spectrum("Water spectrum", 2D)="gray"{}
        _Lake("Map origin and authored waterline", Vector)=(0,0,260,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "LanternLake.hlsl"
            TEXTURE2D(_Panorama); SAMPLER(sampler_Panorama);
            TEXTURE2D(_Spectrum); SAMPLER(sampler_Spectrum);
            CBUFFER_START(UnityPerMaterial)
            float4 _Lake;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(input.positionOS.xyz);
                // Optical waterline. Map water queries and the water surface transform retain their original height.
                float2 p=o.world.xz-_Lake.xy;
                o.world.y-=.205;
                o.world.y+=(sin(dot(p,float2(.31,.17))-_Time.y*.71)*.027+
                            sin(dot(p,float2(-.13,.51))-_Time.y*.94)*.016)*saturate(1-length(p)/_Lake.z);
                o.positionCS=TransformWorldToHClip(o.world);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p=i.world.xz-_Lake.xy;
                clip(_Lake.z-length(p));
                float3 eye=GetCameraPositionWS();
                float3 view=normalize(eye-i.world);
                float time=_Time.y;
                float range=distance(eye,i.world);
                float4 swell=SAMPLE_TEXTURE2D(_Spectrum,sampler_Spectrum,p*.041+float2(.011,.006)*time);
                float4 ripples=SAMPLE_TEXTURE2D(_Spectrum,sampler_Spectrum,p*.146+float2(-.020,.013)*time);
                float2 slope=(swell.rg-.5)*.115+(ripples.rg-.5)*.074*(1-smoothstep(32,115,range));
                float3 normal=normalize(float3(slope.x,1,slope.y));
                float3 reflection=reflect(-view,normal);
                float3 sky=LakeSky(i.world,reflection,_Lake,TEXTURE2D_ARGS(_Panorama,sampler_Panorama));
                float grazing=pow(1-saturate(dot(view,normal)),3);
                float3 deep=float3(.016,.048,.078);
                float3 shore=float3(.027,.078,.081);
                float3 water=lerp(shore,deep,smoothstep(39,152,length(p)))*(.83+.36*swell.b+.18*ripples.b);
                float movingCrests=smoothstep(.66,.96,swell.b+.18*(ripples.b-.5));
                float3 color=lerp(water,sky,.20+.60*grazing) + float3(.012,.024,.041)*movingCrests;
                float3 moon=normalize(float3(_Lake.x-.65*_Lake.z,_Lake.w+18,_Lake.y+.76*_Lake.z)-i.world);
                float glint=pow(saturate(dot(normal,normalize(moon+view))),350)*(.33+.72*ripples.a);
                color+=float3(.74,.53,.30)*glint;
                // Soft broken reflection from the existing warm shore and hall windows.
                float2 hall=(p-float2(0,-34))*float2(.23,.083);
                float amber=exp(-dot(hall,hall))*(.22+.78*pow(saturate(swell.b*1.24),3));
                color+=float3(.13,.065,.025)*amber*(.31+.69*grazing);
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
