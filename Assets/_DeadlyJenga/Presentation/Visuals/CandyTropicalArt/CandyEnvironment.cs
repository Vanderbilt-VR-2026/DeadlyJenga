using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.CandyArt
{
    [ExecuteAlways]
    public sealed class CandyEnvironment : MonoBehaviour
    {
        public CandyArtProfile profile;
        public Transform foundation;
        public Renderer waterRenderer, sandRenderer;
        public Light sun;
        public bool applyLighting;
        MaterialPropertyBlock properties;
        DeadlyJenga.Core.IWorldQuery activeWorld;
        bool openWater,coastReady,showingCaldera;
        bool priorWaterHidden,priorSandHidden;
        Material priorSky, calderaSky;
        TwinCalderaLighting calderaLighting;
        Material tycoonSky, tycoonSkySource;
        static readonly Vector3 TycoonSun = new Vector3(48, -48, 0);

        Material TycoonDaySky(Material source)
        {
            if (!source) return source;
            if (tycoonSky && tycoonSkySource == source) return tycoonSky;
            if (tycoonSky) Destroy(tycoonSky);
            tycoonSkySource = source;
            tycoonSky = new Material(source) { name = "Tycoon soft coastal daylight" };
            tycoonSky.SetFloat("_CoastDay", 0);
            tycoonSky.SetFloat("_CoastalMountains", 1);
            tycoonSky.SetColor("_Zenith", new Color(.38f,.60f,.74f));
            tycoonSky.SetColor("_Horizon", new Color(.62f,.74f,.80f));
            tycoonSky.SetFloat("_CloudCover", .12f);
            tycoonSky.SetVector("_SunDirection", Quaternion.Euler(TycoonSun)*Vector3.back);
            return tycoonSky;
        }
        void RestoreCaldera()
        {
            if(!showingCaldera)return;
            showingCaldera=false;
            if(waterRenderer)waterRenderer.forceRenderingOff=priorWaterHidden;
            if(sandRenderer)sandRenderer.forceRenderingOff=priorSandHidden;
            bool ownsScene = Services.Session is not ILobbyControls &&
                SceneManager.GetActiveScene() == gameObject.scene;
            if (ownsScene && RenderSettings.skybox == calderaSky) RenderSettings.skybox = priorSky;
            calderaSky = null;
            calderaLighting?.Restore(ownsScene);
            calderaLighting=null;
            if(seaLife)seaLife.gameObject.SetActive(true);
        }
        DeadlyJenga.Presentation.FossilBasinScenery fossilBasin;
        CandySeaLife seaLife;
        object seaLifeWorld;
        MeshRenderer farChain;
        object farChainWorld;
        readonly System.Collections.Generic.List<Mesh> farChainMeshes=new();
        readonly System.Collections.Generic.List<Material> farChainMaterials=new();
        IWorldQuery arrivalReadyWorld;
        int arrivalReadyFrame = -1;

        internal bool ReadyForArrival(IWorldQuery world) =>
            isActiveAndEnabled && ReferenceEquals(world,arrivalReadyWorld) &&
            arrivalReadyFrame >= 0 && Time.frameCount > arrivalReadyFrame;
        CandyCatwalksCoast catwalksCoast;
        IWorldQuery coastWorld;
        Shader coastShader;
        static readonly int CoastEnabled = Shader.PropertyToID("_CatwalksCoast");
        internal DeadlyJenga.Core.IWorldQuery WorldOverride { get; set; }

        internal static CandyEnvironment ForMap(Component map)
        {
            if (!map) return null;
            foreach (var environment in FindObjectsByType<CandyEnvironment>(FindObjectsSortMode.None))
                if (environment.WorldOverride == null && environment.gameObject.scene == map.gameObject.scene)
                    return environment;
            return null;
        }
        internal bool DrivesMatchWorld =>
            isActiveAndEnabled && WorldOverride == null && Services.Session is not ILobbyControls &&
            Services.World is { } world &&
            (world is not Component map || map && map.gameObject.scene == gameObject.scene);

        void OnEnable() => Refresh();

        void Update()
        {
            if (Application.isPlaying && DrivesMatchWorld)
            {
                if (!coastReady)
                {
                    coastReady = true;
                    if (!GetComponent<CandyWaveContactVisual>()) gameObject.AddComponent<CandyWaveContactVisual>();
                    if (!GetComponent<CandyTsunamiVisuals>()) gameObject.AddComponent<CandyTsunamiVisuals>();
                    if (!GetComponent<CandyDisasterVisuals>()) gameObject.AddComponent<CandyDisasterVisuals>();
                    if (!GetComponent<CandySceneSkins>()) gameObject.AddComponent<CandySceneSkins>();
                    if (!GetComponent<CandyHazardLighting>()) gameObject.AddComponent<CandyHazardLighting>();
                    if (!GetComponent<CandyWaveFeedback>()) gameObject.AddComponent<CandyWaveFeedback>();
                }
            }
            Refresh();
        }
        void OnDisable()
        {
            RestoreCaldera();
            if (tycoonSky)
            {
                if (RenderSettings.skybox == tycoonSky) RenderSettings.skybox = tycoonSkySource;
                Destroy(tycoonSky);
                tycoonSky = null;
                tycoonSkySource = null;
            }
            coastReady=false;
            arrivalReadyWorld=null;
            arrivalReadyFrame=-1;
            ReleaseCoast();
            ReleaseFarChain();
        }

        // Q31: the soft painted far island chain all the way round the tropical maps.
        // Circuit sits in open sea, so its chain is fainter.
        void RefreshFarChain(IWorldQuery world,Vector3 origin,float waterLevel)
        {
            bool wanted=Application.isPlaying && isActiveAndEnabled && WorldOverride==null && world!=null && ApprovedTropicalCoast;
            if(!wanted || !ReferenceEquals(farChainWorld,world)) ReleaseFarChain();
            if(!wanted) return;
            if(!farChain)
            {
                farChainWorld=world;
                float faint=MatchChoices.MapId=="tidal-circuit"?.2f:0;
                farChain=CandyFarHorizon.BuildChain(transform,"Far painted island chain · visual only",Vector3.zero,0,
                    560,612,50,faint,farChainMeshes,farChainMaterials);
                if(!farChain) return;
            }
            farChain.transform.position=new Vector3(origin.x,waterLevel,origin.z);
        }

        void ReleaseFarChain()
        {
            farChainWorld=null;
            if(farChain) Destroy(farChain.gameObject);
            farChain=null;
            foreach(var mesh in farChainMeshes) if(mesh) Destroy(mesh);
            foreach(var material in farChainMaterials) if(material) Destroy(material);
            farChainMeshes.Clear(); farChainMaterials.Clear();
        }

        void ReleaseCoast()
        {
            catwalksCoast?.Dispose();
            catwalksCoast=null;
            coastWorld=null;
            if(!waterRenderer) return;
            properties ??=new MaterialPropertyBlock();
            waterRenderer.GetPropertyBlock(properties);
            properties.SetFloat(CoastEnabled,0);
            waterRenderer.SetPropertyBlock(properties);
        }

        internal static bool ApprovedTropicalCoast => MatchChoices.MapId is "castle" or "mode-walled-castle" or "mode-tycoon" or "tidal-circuit" or "block-spires";
        bool TwinSpiresCoast => MatchChoices.MapId == "block-spires";
        bool UsesCastleCoast => Application.isPlaying && WorldOverride==null &&
            MatchChoices.MapId is "tidal-circuit" or "castle" or "mode-castle-gaps" or "mode-castle-catwalks" or "mode-walled-castle" or "mode-tycoon" or "mode-castle-four-keeps" or "block-spires" or "block-spires-classic" or "mode-prismatic-citadel";

        void RefreshCoast(IWorldQuery world,CandySandbar terrain,Vector3 origin,float waterLevel)
        {
            bool enabled=UsesCastleCoast && coastReady && isActiveAndEnabled && world!=null &&
                (openWater ? MatchChoices.MapId=="tidal-circuit" : terrain && terrain.HeightMap);
            if(!enabled || !ReferenceEquals(coastWorld,world))
            {
                if(catwalksCoast!=null) ReleaseCoast();
                if(!enabled) return;
                coastWorld=world;
                if(!coastShader) coastShader=Resources.Load<Shader>("CandyScenery/CandyCatwalksCoast");
                if(coastShader) catwalksCoast=new CandyCatwalksCoast(transform,openWater?null:terrain,origin,waterLevel,coastShader,world,waterRenderer,sandRenderer);
            }
            catwalksCoast?.Animate();
        }

        // Gulls, dolphins and the whale for whichever map is active. Built once per map, sized to its radius,
        // and hidden with the ocean (indoor maps hide their water).
        void RefreshSeaLife(DeadlyJenga.Core.IWorldQuery world,Vector3 origin,float waterLevel)
        {
            if(!Application.isPlaying||world==null||WorldOverride!=null)return;
            if(!ReferenceEquals(seaLifeWorld,world)||!seaLife)
            {
                if(seaLife)Destroy(seaLife.gameObject);
                seaLifeWorld=world;
                var go=new GameObject("Sea life · visual only");
                go.transform.SetParent(transform,false);
                seaLife=go.AddComponent<CandySeaLife>();
                float radius=Mathf.Max(12,world.Radius);
                bool useCoastalCalls = ApprovedTropicalCoast;
                seaLife.Build(Mathf.Max(28,radius*1.7f),radius*2.3f+25,false,waterRenderer.transform,
                    gullCount:CandySeaLife.IslandGulls, sharedGullCalls:useCoastalCalls);
                if (useCoastalCalls) CandyAudio.MarinaGullAmbience.AttachIsland(seaLife, world);
            }
            seaLife.transform.position=new Vector3(origin.x,waterLevel,origin.z);
        }

        public void Refresh()
        {
            if(!profile || !waterRenderer || !sandRenderer) return;
            var world=WorldOverride??DeadlyJenga.Core.Services.World;
            if (WorldOverride==null && world is Component candidate && candidate.gameObject.scene!=gameObject.scene)
            {
                RestoreCaldera();
                if(catwalksCoast!=null) ReleaseCoast();
                ReleaseFarChain();
                return;
            }
            if(Application.isPlaying && WorldOverride==null && world is Component current &&
                current.TryGetComponent<TwinCalderaScenery>(out var caldera))
            {
                if(!showingCaldera)
                {
                    ReleaseCoast();
                    ReleaseFarChain();
                    priorWaterHidden=waterRenderer.forceRenderingOff;
                    priorSandHidden=sandRenderer.forceRenderingOff;
                    priorSky=RenderSettings.skybox;
                    calderaSky=caldera.sky;
                    showingCaldera=true;
                    var key=sun ? sun : RenderSettings.sun;
                    if (!key)
                    {
                        var baseline=FindAnyObjectByType<CandyArtBaseline>();
                        if (baseline && baseline.gameObject.scene==gameObject.scene)
                            key=baseline.sun;
                    }
                    calderaLighting=new TwinCalderaLighting(key);
                    if(seaLife)seaLife.gameObject.SetActive(false);
                    arrivalReadyWorld=world;
                    arrivalReadyFrame=Time.frameCount;
                }
                waterRenderer.forceRenderingOff=true;
                sandRenderer.forceRenderingOff=true;
                RenderSettings.skybox=caldera.sky;
                return;
            }
            RestoreCaldera();
            if(Application.isPlaying && world!=null && (!ReferenceEquals(activeWorld,world) ||
                (openWater && (!foundation || !foundation.gameObject.activeInHierarchy))))
            {
                activeWorld=world;
                fossilBasin=(world as Component)?.GetComponent<DeadlyJenga.Presentation.FossilBasinScenery>();
                openWater=false;
                if(world is MonoBehaviour map)
                {
                    float area=0;Transform floor=null;
                    float ceiling=world.WaterHeight(world.Center)+Mathf.Max(6,world.StepHeight*3);
                    foreach(var col in map.GetComponentsInChildren<Collider>())
                        if(!col.isTrigger && !col.attachedRigidbody && (col.gameObject.layer==DeadlyJenga.Core.Layers.Surface||col.gameObject.layer==0))
                        {var bounds=col.bounds;float surfaceArea=bounds.size.x*bounds.size.z;if(bounds.max.y<=ceiling&&surfaceArea>area){area=surfaceArea;floor=col.transform;}}
                    var scenery=map.GetComponent<DeadlyJenga.Presentation.VillageFlatScenery>();
                    openWater=fossilBasin || (scenery&&scenery.openWater);
                    foundation=floor;
                    var baseline=GetComponent<CandyArtBaseline>();if(baseline)baseline.map=map;
                    transform.position=world.Center;
                }
            }
            float radius=profile.fitIslandToFoundation && foundation ? Mathf.Max(foundation.lossyScale.x,foundation.lossyScale.z)*.5f : profile.islandRadius;
            radius=Mathf.Max(1,radius);
            var origin=transform.position;
            float waterLevel=world!=null?world.WaterHeight(origin):origin.y+profile.waterHeight;
            waterRenderer.transform.localPosition=new Vector3(0,waterLevel-origin.y,0);
            waterRenderer.transform.localScale=new Vector3(profile.oceanSize,1,profile.oceanSize);
            RefreshSeaLife(world,origin,waterLevel);
            RefreshFarChain(world,origin,waterLevel);
            var ocean=waterRenderer.GetComponent<CandyOceanSurface>();
            if(ocean)
            {
                ocean.profile=profile;
                ocean.TrackStorms=WorldOverride==null;
                ocean.DetailedExtent=openWater&&world!=null?world.Radius*1.45f+20:0;
                ocean.Refresh();
            }
            float sandTop=origin.y+profile.sandHeight;
            if(profile.alignSandToFoundation&&foundation)
            {
                var support=foundation.GetComponent<Collider>();
                if(support)sandTop=support.bounds.max.y;
            }
            sandRenderer.transform.position=new Vector3(origin.x,sandTop,origin.z);
            var terrain=sandRenderer.GetComponent<CandySandbar>();
            if(terrain&&!openWater)
            {
                terrain.CatwalksBeach=UsesCastleCoast;
                terrain.CompactSandbar = UsesCastleCoast && (TwinSpiresCoast || MatchChoices.MapId == "block-spires-classic");
                terrain.TwinSandbar = UsesCastleCoast && TwinSpiresCoast;
                terrain.CompactCastleBeach=UsesCastleCoast && MatchChoices.MapId == "mode-walled-castle";
                terrain.AuthoredBeach = terrain.CompactSandbar && foundation ? foundation.GetComponent<MeshCollider>() : null;
                terrain.BeachWaterOffset=waterLevel-sandTop;
                terrain.profile=profile;var baseline=GetComponent<CandyArtBaseline>();
                if(baseline)terrain.map=baseline.map;
                else if(foundation)terrain.map=foundation.GetComponentInParent<DeadlyJenga.Core.IMapFootprint>() as MonoBehaviour;
                terrain.Refresh();sandRenderer.transform.localScale=Vector3.one;
            }
            else sandRenderer.transform.localScale=new Vector3(radius*2*profile.islandAspect.x,1,radius*2*profile.islandAspect.y);
            RefreshCoast(world,terrain,origin,waterLevel);
            var water=fossilBasin && fossilBasin.tar ? fossilBasin.tar : profile.water;
            if(waterRenderer.sharedMaterial!=water)waterRenderer.sharedMaterial=water;
            if(sandRenderer.sharedMaterial!=profile.sand)sandRenderer.sharedMaterial=profile.sand;
            properties ??=new MaterialPropertyBlock();
            properties.Clear();
            properties.SetVector("_Island",new Vector4(origin.x,origin.z,radius*profile.islandAspect.x,radius*profile.islandAspect.y));
            properties.SetFloat("_Submersion",waterLevel-sandTop);
            properties.SetFloat("_SandTop",sandTop);
            properties.SetFloat("_SandDepth",catwalksCoast!=null?6.2f:profile.sandDepth);
            properties.SetFloat("_Plateau",profile.sandPlateau);
            properties.SetFloat("_WaterHeight",waterLevel);
            properties.SetFloat("_CoastalDetail",openWater?1:0);
            if(openWater)
            {
                properties.SetFloat("_SandTop",waterLevel-profile.sandDepth);
                properties.SetFloat("_HasTerrain",0);
            }
            else if(terrain&&terrain.HeightMap)
            {
                properties.SetTexture("_TerrainHeight",terrain.HeightMap);
                properties.SetVector("_TerrainBounds",new Vector4(origin.x,origin.z,terrain.HalfSize.x*2,terrain.HalfSize.y*2));
                properties.SetFloat("_HasTerrain",1);
            }
            else properties.SetFloat("_HasTerrain",0);
            properties.SetFloat("_WaveExtent",ocean?ocean.ActiveExtent:profile.waveExtent);
            properties.SetFloat("_WaveHeight",profile.waveHeight);
            properties.SetFloat("_WaveSpeed",profile.waveSpeed);
            properties.SetFloat("_WaveChop",profile.waveChop);
            if(profile.sky&&profile.sky.HasProperty("_Horizon"))properties.SetColor("_Horizon",profile.sky.GetColor("_Horizon"));
            if(fossilBasin && fossilBasin.tar)properties.SetColor("_Horizon",water.GetColor("_Horizon"));
            if(catwalksCoast!=null) catwalksCoast.SetWaterProperties(properties);
            else properties.SetFloat(CoastEnabled,0);
            bool coastDay = catwalksCoast != null && CandySceneSkins.Selected == CandySceneSkin.TropicalDay;
            bool tycoonDay = coastDay && ApprovedTropicalCoast;
            if (tycoonDay)
            {
                properties.SetColor("_BaseColor", new Color(.75f,.66f,.53f));
                properties.SetFloat("_Grain", .28f);
            }
            sandRenderer.SetPropertyBlock(properties);
            if (tycoonDay)
            {
                properties.SetFloat("_TycoonDayFinish", 1);
                properties.SetColor("_Deep", new Color(.10f,.43f,.56f));
                properties.SetColor("_Shallow", new Color(.33f,.71f,.73f));
                properties.SetFloat("_Glints", .11f);
                properties.SetColor("_Horizon", new Color(.62f,.74f,.80f));
            }
            waterRenderer.SetPropertyBlock(properties);
            var view = Services.Session?.ActiveCamera;
            bool showCoastReflections = coastDay && applyLighting && (!view || view.gameObject.scene == gameObject.scene)
                && Shader.GetGlobalFloat("_CandyOutage") < .5f;
            catwalksCoast?.SetDayReflections(showCoastReflections);
            bool terrainReady=openWater || !terrain || terrain.HeightMap;
            bool coastApplied=!UsesCastleCoast || openWater || catwalksCoast!=null;
            if(world!=null && waterRenderer.sharedMaterial && sandRenderer.sharedMaterial && terrainReady && coastApplied)
            {
                if(!ReferenceEquals(arrivalReadyWorld,world))
                {
                    arrivalReadyWorld=world;
                    arrivalReadyFrame=Time.frameCount;
                }
            }
            else
            {
                arrivalReadyWorld=null;
                arrivalReadyFrame=-1;
            }
            if(!applyLighting) return;
            Material sky=fossilBasin && fossilBasin.sky ? fossilBasin.sky : coastDay?catwalksCoast.DaySky(profile.sky):profile.sky;
            if (tycoonDay) sky = TycoonDaySky(sky);
            if(RenderSettings.skybox!=sky)RenderSettings.skybox=sky;
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=tycoonDay?new Color(.66f,.73f,.80f):new Color(.55f,.72f,.9f);
            RenderSettings.ambientEquatorColor=tycoonDay?new Color(.55f,.58f,.63f):new Color(.43f,.57f,.64f);
            RenderSettings.ambientGroundColor=tycoonDay?new Color(.39f,.36f,.33f):new Color(.3f,.3f,.36f);
            RenderSettings.ambientIntensity=1;
            if(sun)
            {
                sun.transform.rotation=fossilBasin
                    ? Quaternion.LookRotation(-DeadlyJenga.Presentation.FossilBasinScenery.SunDirection)
                    : tycoonDay ? Quaternion.Euler(TycoonSun)
                    : coastDay ? Quaternion.LookRotation(-CandyCatwalksCoast.SunDirection)
                    : Quaternion.Euler(profile.sunEuler);
                sun.color=tycoonDay?new Color(1f,.96f,.89f):coastDay?new Color(1f,.94f,.83f):profile.sunColor;
                sun.intensity=profile.sunIntensity*(tycoonDay?.85f:coastDay?1.12f:1);
            }
        }
    }
}
