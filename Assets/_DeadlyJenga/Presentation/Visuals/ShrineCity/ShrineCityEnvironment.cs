using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.NinjaArt
{
    // Shrine City's night: moonlit lake sky, castle-ocean water, moonlight, fog and ambient light while the map exists.
    // The town's own art (World) is drawn with the lacquer shader, which reads the _Ninja* globals set here.
    // Everything is put back when the map goes away. Look only: no colliders.
    [DefaultExecutionOrder(985)]
    public sealed class ShrineCityEnvironment : MonoBehaviour
    {
        static readonly int FogColor = Shader.PropertyToID("_NinjaFogColor"), FogFar = Shader.PropertyToID("_NinjaFogFar"),
            FogParams = Shader.PropertyToID("_NinjaFogParams"), SkyAmb = Shader.PropertyToID("_NinjaSkyAmb"),
            GroundAmb = Shader.PropertyToID("_NinjaGroundAmb"), Warm = Shader.PropertyToID("_NinjaWarm"),
            Wind = Shader.PropertyToID("_NinjaWind"), Blood = Shader.PropertyToID("_NinjaBlood");
        static readonly Color Fog = new Color(.07f, .085f, .14f), FarFog = new Color(.12f, .12f, .21f);
        public static readonly Vector3 MoonDirection = new Vector3(.402f, .309f, .862f).normalized;

        readonly List<Object> owned = new List<Object>();
        readonly Dictionary<Light, bool> sunStates = new Dictionary<Light, bool>();
        readonly Dictionary<Renderer, bool> hiddenRenderers = new Dictionary<Renderer, bool>();
        readonly Dictionary<CandyArt.CandyEnvironment, bool> environments = new Dictionary<CandyArt.CandyEnvironment, bool>();
        Transform scenery; Light moon; Material sky, water;
        IWorldQuery world;
        ShrineCitySurfaces surfaces;
        static readonly int CityOrigin = Shader.PropertyToID("_ShrineCityOrigin");
        static readonly int[] ScopedGlobals = { FogColor,FogFar,FogParams,SkyAmb,GroundAmb,Warm,Wind,CityOrigin };
        readonly Vector4[] previousGlobals = new Vector4[ScopedGlobals.Length];
        float previousBlood;
        float waterLevel; bool captured, previousFog;
        Material previousSky; Color previousFogColor, previousAmbientSky, previousAmbientEquator, previousAmbientGround;
        FogMode previousFogMode; float previousFogStart, previousFogEnd; AmbientMode previousAmbient; SphericalHarmonicsL2 previousProbe;

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            previousSky = RenderSettings.skybox; previousFog = RenderSettings.fog; previousFogColor = RenderSettings.fogColor; previousFogMode = RenderSettings.fogMode;
            previousFogStart = RenderSettings.fogStartDistance; previousFogEnd = RenderSettings.fogEndDistance; previousAmbient = RenderSettings.ambientMode;
            previousAmbientSky = RenderSettings.ambientSkyColor; previousAmbientEquator = RenderSettings.ambientEquatorColor;
            previousAmbientGround = RenderSettings.ambientGroundColor; previousProbe = RenderSettings.ambientProbe;
            captured = true;
            world = GetComponent<IWorldQuery>() ?? Services.World;
            for (int i=0;i<ScopedGlobals.Length;i++)
                previousGlobals[i]=Shader.GetGlobalVector(ScopedGlobals[i]);
            previousBlood=Shader.GetGlobalFloat(Blood);
            waterLevel = world != null ? world.WaterHeight(transform.position) : transform.position.y;
            Build();
            Apply();
            SetGlobals();
        }

        void Build()
        {
            scenery = new GameObject("Visual - Shrine City night").transform;
            scenery.SetParent(transform, false);
            T Resource<T>(string name) where T : Object => Resources.Load<T>("ShrineCity/" + name);
            var panorama = Resource<Texture2D>("Fuji Night");
            surfaces = new ShrineCitySurfaces(Resource<Shader>("LayeredSurfaces"),
                Resource<Texture2D>("Ceramic"),Resource<Texture2D>("Timber"),Resource<Texture2D>("Mineral"),Resource<Texture2D>("Shoji"));
            var lake = new Vector4(transform.position.x, transform.position.z, 260, waterLevel);
            sky = new Material(Resource<Shader>("MoonlitSky") ?? NinjaFx.Find("MoonlitLakeSky")) { name = "Shrine City moon sky" }; owned.Add(sky);
            sky.SetTexture("_Panorama", panorama);
            sky.SetVector("_Lake", lake);

            var lakeShader = Resource<Shader>("MoonlitWater");
            if (lakeShader)
            {
                water = new Material(lakeShader) { name = "Shrine City moonlit lake" };
                owned.Add(water);
                water.SetVector("_Lake",lake);
                water.SetTexture("_Panorama",panorama);
                water.SetTexture("_MarshBanks",Resource<Texture2D>("Marsh Banks"));
                water.SetTexture("_Spectrum",Resources.Load<Texture2D>("CandyScenery/CatwalksWaterSpectrum"));
                const float size = 700;
                var grid = CandyArt.CandyOceanSurface.Create(Application.isMobilePlatform ? 64 : 96, size, 160); owned.Add(grid);
                var surface = new GameObject("Visual - moonlit lake");
                surface.transform.SetParent(scenery, false);
                surface.transform.position = new Vector3(transform.position.x, waterLevel, transform.position.z);
                surface.transform.localScale = new Vector3(size, 1, size);
                surface.AddComponent<MeshFilter>().sharedMesh = grid;
                var r = surface.AddComponent<MeshRenderer>(); r.sharedMaterial = water;
                r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            moon = new GameObject("Light - moon").AddComponent<Light>();
            moon.transform.SetParent(transform, false);
            moon.type = LightType.Directional;
            moon.transform.rotation = Quaternion.LookRotation(-new Vector3(MoonDirection.x, .62f, MoonDirection.z).normalized);
            moon.color = new Color(.54f, .71f, 1); moon.intensity = 1.25f; moon.shadows = LightShadows.Soft; moon.shadowStrength = .91f;
        }

        void Apply()
        {
            if (sky) RenderSettings.skybox = sky;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 40; RenderSettings.fogEndDistance = 420;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            var probe = new SphericalHarmonicsL2(); probe.AddAmbientLight(new Color(.15f, .16f, .26f)); RenderSettings.ambientProbe = probe;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.gameObject.scene == gameObject.scene && light.type == LightType.Directional && light != moon && !light.transform.IsChildOf(transform))
                { if (!sunStates.ContainsKey(light)) sunStates.Add(light, light.enabled); light.enabled = false; }
            if (CandyArt.CandyEnvironment.ForMap(this) is CandyArt.CandyEnvironment env && env)
            {
                if (!environments.ContainsKey(env)) environments.Add(env, env.applyLighting);
                env.applyLighting = false;
                foreach (var r in env.GetComponentsInChildren<Renderer>(true)) { if (!hiddenRenderers.ContainsKey(r)) hiddenRenderers.Add(r, r.enabled); r.enabled = false; }
            }
        }

        // Fog reaches further than the old Shrine Town (the city is about 210 x 240 m).
        void SetGlobals()
        {
            Shader.SetGlobalColor(FogColor, Fog); Shader.SetGlobalColor(FogFar, FarFog);
            Shader.SetGlobalVector(FogParams, new Vector4(60, 520, .07f, waterLevel));
            Shader.SetGlobalColor(SkyAmb, new Color(.31f, .36f, .49f));
            Shader.SetGlobalColor(GroundAmb, new Color(.22f, .171f, .143f));
            Shader.SetGlobalVector(Warm, new Vector4(.42f, .16f, .05f, 6.5f));
            Shader.SetGlobalVector(Wind, new Vector4(.22f, 1.25f, .8f, .6f));
            Shader.SetGlobalFloat(Blood, 0);
            Shader.SetGlobalVector(CityOrigin,new Vector4(transform.position.x,transform.position.z,transform.position.y,0));
            RenderSettings.fogColor = Fog;
            RenderSettings.ambientSkyColor = new Color(.2f, .23f, .36f);
            RenderSettings.ambientEquatorColor = new Color(.13f, .12f, .18f); RenderSettings.ambientGroundColor = new Color(.09f, .06f, .06f);
        }

        float nextApply;
        void LateUpdate()
        {
            if (!captured) return;
            SetGlobals();
            surfaces?.Apply(transform,world);
            // Other systems may switch the day sun or candy island back on; keep the night.
            if (Time.unscaledTime >= nextApply) { nextApply = Time.unscaledTime + 2; Apply(); }
        }

        void OnDisable()
        {
            if (!captured) return;
            captured = false;
            surfaces?.Dispose(); surfaces=null;
            for (int i=0;i<ScopedGlobals.Length;i++) Shader.SetGlobalVector(ScopedGlobals[i],previousGlobals[i]);
            Shader.SetGlobalFloat(Blood,previousBlood);
            foreach (var pair in sunStates) if (pair.Key) pair.Key.enabled = pair.Value; sunStates.Clear();
            foreach (var pair in environments) if (pair.Key) pair.Key.applyLighting = pair.Value; environments.Clear();
            foreach (var pair in hiddenRenderers) if (pair.Key) pair.Key.enabled = pair.Value; hiddenRenderers.Clear();
            RenderSettings.skybox = previousSky; RenderSettings.fog = previousFog; RenderSettings.fogColor = previousFogColor; RenderSettings.fogMode = previousFogMode;
            RenderSettings.fogStartDistance = previousFogStart; RenderSettings.fogEndDistance = previousFogEnd; RenderSettings.ambientMode = previousAmbient;
            RenderSettings.ambientSkyColor = previousAmbientSky; RenderSettings.ambientEquatorColor = previousAmbientEquator;
            RenderSettings.ambientGroundColor = previousAmbientGround; RenderSettings.ambientProbe = previousProbe;
            if (scenery) Destroy(scenery.gameObject);
            if (moon) Destroy(moon.gameObject);
            foreach (var o in owned) if (o) Destroy(o); owned.Clear();
        }
    }
}
