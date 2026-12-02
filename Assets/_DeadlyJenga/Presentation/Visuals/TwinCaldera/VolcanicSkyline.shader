Shader "DeadlyJenga/Caldera/VolcanicSkyline"
{
    Properties
    {
        [NoScaleOffset] _RockSurface("Basalt albedo, relief, roughness", 2D) = "gray" {}
    }
    // The eroded background volcanoes from Blender. Vertex colour: R = lava river glow,
    // G = pale ash dust. Terrain beyond 400 m is pulled toward the camera so it stays
    // inside the far clip while keeping the same size on screen.
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CalderaNoise.cginc"
            TEXTURE2D(_RockSurface);
            SAMPLER(sampler_RockSurface);
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 coneXZ:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Data { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float3 paint:TEXCOORD2; float fog:TEXCOORD3; float dist:TEXCOORD4; float2 coneXZ:TEXCOORD5; UNITY_VERTEX_OUTPUT_STEREO };

            float3 PullIn(float3 world)
            {
                float3 v=world-_WorldSpaceCameraPos; float d=length(v);
                float pulled=d>400?400+(d-400)*.45:d;
                return _WorldSpaceCameraPos+v*(pulled/max(d,.001));
            }

            Data vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v); Data o; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(v.vertex.xyz);
                o.dist=length(o.world-_WorldSpaceCameraPos);
                o.pos=TransformWorldToHClip(PullIn(o.world));
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.coneXZ=v.coneXZ;
                o.paint=v.color.rgb; o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }

            float3 ErodedNormal(float3 world, float3 n, float relief, float strength)
            {
                float3 dx=ddx(world), dy=ddy(world);
                float3 tangent=cross(dy,n), across=cross(n,dx);
                float area=dot(dx,tangent);
                float3 gradient=tangent*ddx(relief)+across*ddy(relief);
                return normalize(n-gradient*strength*sign(area)/max(abs(area),1e-4));
            }

            half4 frag(Data i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n=normalize(i.normal);
                float height=i.world.y;
                float radialLength=length(i.coneXZ);
                float2 radial=i.coneXZ/max(radialLength,3);
                float2 gullyCoordinates=radial*17+height*float2(.018,.023);
                float gullies=strata(gullyCoordinates + 2.9 * float2(strata(i.world.xz*.032),strata(i.world.zx*.045+11)));
                float eroded=1-pow(saturate(1-gullies),2);
                float2 strataUV=float2(i.world.x+i.world.z*.71,height+i.world.z*.35)*.041;
                float3 surface=SAMPLE_TEXTURE2D(_RockSurface,sampler_RockSurface,strataUV).rgb;
                float coarse=strata(float2(i.world.x+i.world.z,height*2.7)*.018);
                float relief=eroded*.72+surface.g*.23+coarse*.16;
                float reliefStrength=4.2*(1-smoothstep(340,1550,i.dist)*.59)
                    *smoothstep(3,21,radialLength);
                n=ErodedNormal(i.world,n,relief,reliefStrength);
                float key=saturate(dot(n,float3(-.66,.40,-.63)));
                float rim=saturate(dot(n,float3(-.35,.079,.935)));
                float floorGlow=exp(-max(0,height)*.018);
                float porosity=smoothstep(.29,.63,surface.r);
                float3 albedo=lerp(float3(.019,.013,.021),float3(.095,.063,.079),coarse*.7+porosity*.30);
                albedo*=.54+.54*eroded;
                float ashMask=saturate(i.paint.g)*smoothstep(.37,.88,n.y)*(.45+.55*coarse);
                albedo=lerp(albedo,float3(.09,.063,.079),ashMask*.65);
                float3 light=float3(.32,.29,.47)+key*float3(.91,.57,.45)
                    +rim*float3(.44,.18,.12)+floorGlow*float3(.44,.092,.025);
                float3 rock=albedo*light;
                // Narrow hot cores run through branching tongues of cooler slag.
                float streak=strata(float2(radial.x*33+radial.y*16,height*.049-_Time.y*.12));
                float lava=saturate(i.paint.r*(.61+streak*.65)+(surface.r-.47)*.085);
                float branches = strata(i.world.xz*.12 + height*.032);
                lava *= lerp(.32,1.28,smoothstep(.19,.78,branches + .24*gullies));
                float channel=smoothstep(.12,.56,lava);
                float core=smoothstep(.42,.91,lava);
                float3 heat=lerp(float3(.49,.037,.004),float3(2.32,.61,.042),core);
                heat*=.79+streak*.35;
                float finger = 1-smoothstep(.018,.085,abs(gullies-.48));
                float tributary = finger*smoothstep(.08,.51,i.paint.r)*(1-core);
                rock = lerp(rock,heat,max(channel,tributary*.81));
                rock += floorGlow*float3(.024,.006,.002)*eroded;
                rock += float3(.042,.049,.070)*key*porosity*eroded;
                float haze=1-exp(-i.dist*.00073);
                // Ash between the map and the outer range veils the high-contrast
                // gullies behind the crossing while the nearer vents stay distinct.
                float veil=smoothstep(420,860,i.dist);
                rock=lerp(rock,float3(.074,.033,.051),max(haze*.55,veil*.86));
                float stormHeight=smoothstep(10,170,height);
                float3 northMist=lerp(float3(.092,.032,.043),float3(.048,.024,.040),stormHeight);
                rock=lerp(rock,northMist,i.paint.b*(.59+.20*stormHeight));
                return half4(lerp(rock,MixFog(rock,i.fog),.12),1);
            }
            ENDHLSL
        }
    }
}
