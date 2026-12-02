Shader "DeadlyJenga/Sphinx Junction/Painted masonry"
{
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
 Pass {
 Tags { "LightMode"="UniversalForward" }
 // Blender draws both sides; some exported pieces face inward, so draw both sides here too
 Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
 #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 #include "JunctionLook.hlsl"
 struct Input {float4 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 contact:TEXCOORD1; float3 chamber:TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID};
 float4 _JunctionStoreSpill, _JunctionSheriffSpill;
 float4 _JunctionSaloonSpill, _JunctionSphinxSpillLeft, _JunctionSphinxSpillRight, _JunctionHallSpill;
 TEXTURE2D(_JunctionSurfaceDetail); SAMPLER(sampler_JunctionSurfaceDetail);
 TEXTURE2D(_JunctionGlassPanorama); SAMPLER(sampler_JunctionGlassPanorama);
 float _JunctionSurfaceStrength;
 struct Vary {float4 pos:SV_POSITION; float3 w:TEXCOORD0; float3 n:TEXCOORD1; float3 c:COLOR; float3 local:TEXCOORD2; float3 localNormal:TEXCOORD3; float2 contact:TEXCOORD4; float3 chamber:TEXCOORD5; UNITY_VERTEX_OUTPUT_STEREO};
 Vary vert(Input i) {Vary o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.w=TransformObjectToWorld(i.p.xyz); o.pos=TransformWorldToHClip(o.w); o.n=TransformObjectToWorldNormal(i.n); o.c=i.c.rgb; o.local=i.p.xyz; o.localNormal=i.n;
 o.contact=i.contact; o.chamber=i.chamber; return o;}
 float hash31(float3 p) { return frac(sin(dot(p,float3(127.1,311.7,74.7)))*43758.5453); }
 float grain(float3 p) {
 float3 c=floor(p),f=frac(p); f=f*f*(3-2*f);
 return lerp(lerp(lerp(hash31(c),hash31(c+float3(1,0,0)),f.x),lerp(hash31(c+float3(0,1,0)),hash31(c+float3(1,1,0)),f.x),f.y),
             lerp(lerp(hash31(c+float3(0,0,1)),hash31(c+float3(1,0,1)),f.x),lerp(hash31(c+float3(0,1,1)),hash31(c+1),f.x),f.y),f.z);
 }
 // The Blender materials that glow, found by their exact colour: emission colour x strength.
 float3 Glow(float3 c,float3 key,float3 emission){return all(abs(c*255-key)<1.5)?emission:0;}
 float3 JunctionGlow(float3 c)
 {
 return Glow(c,float3(255,205,102),float3(5,3.05,.65))     // amber flame
 +Glow(c,float3(255,191,89),float3(4,2.08,.4))              // amber lantern glass
 +Glow(c,float3(255,223,115),float3(1.65,1.22,.28))         // gilded finish
 +Glow(c,float3(255,194,122),float3(6,2.28,.36))            // west lamp glass
 +Glow(c,float3(255,90,26),float3(12,.84,.12))              // glowing coals
 +Glow(c,float3(242,181,60),float3(.4,.17,.012))            // heaped gold
 +Glow(c,float3(54,183,176),float3(.018,.38,.32))           // sun-pool water
 +Glow(c,float3(242,214,168),float3(.17,.075,.035))         // warm backing behind the glazing
 +Glow(c,float3(239,230,208),float3(.6,.41,.21));           // candle wax
 }

 float PorchSpill(float4 lamp, float3 position, float3 normal)
 {
     float3 offset = lamp.xyz - position;
     float distanceSquared = dot(offset, offset);
     if (distanceSquared >= lamp.w) return 0.0;
     float fade = 1.0 - distanceSquared / lamp.w;
     float facing = saturate(dot(normal, offset) * rsqrt(max(distanceSquared, .0001)));
     // A small diffuse bounce holds the nearby floor and trim in the same pool.
     return fade * fade * lerp(.08, 1.0, facing) / (distanceSquared + .46);
 }

 float3 SurfacePattern(Vary i, float fade)
 {
     float3 uv = i.local * .45;
     float3 gx = ddx(uv), gy = ddy(uv);
     if (fade <= 0.0) return 0.0;
     float3 weights = abs(normalize(i.localNormal));
     weights *= weights;
     weights *= weights;
     weights /= max(dot(weights, float3(1.0, 1.0, 1.0)), .0001);
     float3 x = SAMPLE_TEXTURE2D_GRAD(_JunctionSurfaceDetail, sampler_JunctionSurfaceDetail, uv.zy, gx.zy, gy.zy).rgb;
     float3 y = SAMPLE_TEXTURE2D_GRAD(_JunctionSurfaceDetail, sampler_JunctionSurfaceDetail, uv.xz, gx.xz, gy.xz).rgb;
     float3 z = SAMPLE_TEXTURE2D_GRAD(_JunctionSurfaceDetail, sampler_JunctionSurfaceDetail, uv.xy, gx.xy, gy.xy).rgb;
     return (x * weights.x + y * weights.y + z * weights.z - .5) * fade;
 }

 float3 ReliefNormal(float3 position, float3 normal, float height)
 {
     float3 dx = ddx(position), dy = ddy(position);
     float3 u = cross(dy, normal), v = cross(normal, dx);
     float det = dot(dx, u);
     float3 slope = (ddx(height) * u + ddy(height) * v) * sign(det) / max(abs(det), 1e-8);
     slope *= min(1.0, .23 / max(length(slope), .0001));
     return normalize(normal - slope);
 }

 float3 SunsetFinish(Vary i, float3 normal, float3 albedo, float noise, float3 emission)
 {
     // The bake carries material colours but no roughness or weathering. Use the
     // sandstone and turquoise colour families to restore those surface differences.
     float solid = 1.0 - saturate(4.0 * max(emission.r, max(emission.g, emission.b)));
     float stone = solid * smoothstep(.12, .26, i.c.g - i.c.b)
                         * smoothstep(.44, .64, i.c.g) * smoothstep(.64, .81, i.c.r);
     float teal = solid * smoothstep(.04, .29, min(i.c.g, i.c.b) - i.c.r);
     float timber = solid * (1.0 - stone) * smoothstep(.07, .25, i.c.r - i.c.g) * smoothstep(.24, .46, i.c.r);
     float distanceToEye = distance(i.w, GetCameraPositionWS());
     float fade = _JunctionSurfaceStrength * (1.0 - smoothstep(14.0, 36.0, distanceToEye));
     float3 detail = SurfacePattern(i, fade);
     float grainDetail = dot(detail, float3(stone, timber, teal));
     normal = ReliefNormal(i.w, normal, .016 * grainDetail);
     float course = i.local.y * 13.0 + i.local.x * .39 + i.local.z * .29;
     float strata = sin(course + noise * 1.9) * (1.0 - smoothstep(.45, 1.9, fwidth(course)));
     albedo *= 1.0 + grainDetail * .61 + stone * (.095 * strata + .16 * (noise - .5))
                   + teal * .14 * (noise - .5);

     // Painted lotus frieze below the chamber sconces, registered to each stone bay.
     float bandY = (i.chamber.y - 2.91) / .40;
     float edge = max(fwidth(bandY), .015);
     float band = smoothstep(0, edge, bandY) * (1-smoothstep(1-edge, 1, bandY));
     band *= (1-smoothstep(3.02, 3.24, abs(i.chamber.x))) * stone;
     float u = abs(frac(i.chamber.z / .82) - .5) * 2;
     float outline = abs(u - (.12 + .56 * saturate(bandY))) - .08;
     float petals = 1 - smoothstep(-edge, edge, outline);
     float border = 1 - smoothstep(.05, .10, min(bandY,1-bandY));
     float3 pigment = lerp(float3(.025,.195,.18),float3(.73,.39,.095),max(border,petals));
     albedo = lerp(albedo,pigment,band * (.77 + .14*noise));
     // Reflected light reveals the green underside of the general-store canopy.
     float3 porchOffset = i.w - _JunctionStoreSpill.xyz;
     float soffit = step(.01,_JunctionStoreSpill.w) * (1-smoothstep(8,22,dot(porchOffset,porchOffset)))
                  * smoothstep(.48,.9,-normal.y) * smoothstep(-.38,.10,porchOffset.y);
     albedo = lerp(albedo,float3(.035,.19,.132)*(.86+.26*noise),soffit*.90);

     float3 direct, ambient;
     JunctionLightTerms(normal, i.w, direct, ambient);
     float3 mapPosition = mul(_JunctionWorldToMap, float4(i.w, 1.0)).xyz;
     float shadow = JunctionPyramidShade(JunctionToBlender(mapPosition));
     direct *= 1.0 - .81 * shadow;
     ambient *= 1.0 - .17 * shadow;
     // Cooler skylight holds detail in the shaded trim while amber light sculpts
     // the front of the landmarks. Keep the established lamp and window colours.
     float3 dusk = (ambient * float3(.86, 1.17, 1.42) + float3(.008, .014, .020))
                   * (1.0 - .78 * i.contact.x);
     float3 sun = direct * float3(1.035, .96, .89);
     float3 light = albedo * lerp(direct + ambient, sun + dusk, solid);
     float grazing = 1.0 - saturate(dot(normal, GetWorldSpaceNormalizeViewDir(i.w)));
     light += sun * (grazing * grazing) * (stone * .026 + teal * .12);
     if (all(abs(i.c * 255.0 - float3(52,64,74)) < 1.5))
         light += (.025 + .18 * grazing * grazing) * float3(.86,.77,.66) * (.35 + .65*saturate(normal.y));
     float street = 1.08 * PorchSpill(_JunctionStoreSpill, i.w, normal)
                  + .87 * PorchSpill(_JunctionSheriffSpill, i.w, normal);
     float chamber = PorchSpill(_JunctionSphinxSpillLeft, i.w, normal) + PorchSpill(_JunctionSphinxSpillRight, i.w, normal);
     float hall = PorchSpill(_JunctionHallSpill, i.w, normal);
     float saloon = PorchSpill(_JunctionSaloonSpill, i.w, normal);
     float3 spill = float3(1.0, .62, .28) * (street + 4.8 * hall)
                  + float3(1.0, .57, .19) * (2.4 * chamber)
                  + float3(1.0, .50, .18) * (1.9 * saloon);
     // Warm indirect light from visible lantern meshes and their painted surrounds.
     // The diffuse response includes a little neutral fill, especially on dark red wood.
     float3 bounceTint = lerp(albedo, sqrt(max(albedo, 0.0)), .46);
     light += bounceTint * (spill + i.contact.y * float3(2.8, 1.68, .72));
     light += soffit * PorchSpill(_JunctionStoreSpill, i.w, normal) * float3(.83,1.08,.69);
     if (all(abs(i.c * 255.0 - float3(242, 214, 168)) < 1.5))
     {
         float3 reflected = reflect(-GetWorldSpaceNormalizeViewDir(i.w), normal);
         float3 localRay = normalize(mul((float3x3)_JunctionWorldToMap, reflected));
         float elevation = asin(clamp(localRay.y,-.9999,.9999));
         float2 uv = float2(1.2864-.5900*atan2(localRay.z,localRay.x),.5+atan(3.6*tan(elevation))*.31831);
         float3 reflection = SAMPLE_TEXTURE2D_LOD(_JunctionGlassPanorama,sampler_JunctionGlassPanorama,uv,2).rgb;
         light = light*.14 + float3(.64,.34,.14) + reflection*(.26+.50*grazing);
     }
     return light + emission;
 }

 float4 frag(Vary i,bool front:SV_IsFrontFace):SV_Target {
 UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
 // vertex colours are the Blender material colours, stored as sRGB bytes
 float noise = grain(i.local * 6.3);
 float3 albedo = SRGBToLinear(i.c) * (.97 + .06 * noise);
 float3 normal = normalize(i.n) * (front ? 1 : -1);
 float3 light = SunsetFinish(i, normal, albedo, noise, JunctionGlow(i.c));
 return float4(JunctionAgx(light),1);
 }
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
}
