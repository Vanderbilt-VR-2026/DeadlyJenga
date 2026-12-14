using System.Collections;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina : MonoBehaviour
    {
        public static readonly Vector3 Arrival=new(-10,ArrivalTop+.03f,-8);
        // Showtime Plaza: one open deck between the arrival island and the cinema.
        public static readonly Vector3 PlazaCenter = new(0, .71f, -3.6f);
        public const float PlazaRadius = 7.2f;
        public const float CinemaFloor = 1.86f;
        const float CinemaFront = -2.2f;
        const float CinemaBack = 11.9f;
        const float PlayScreenDepth = 11.1f;
        public static readonly Vector3 CinemaTable = new(0, CinemaFloor + DeadlyJenga.Presentation.LobbyLiveMap.PlinthHeight, PlayScreenDepth - 1.2f - DeadlyJenga.Presentation.LobbyLiveMap.PlinthBase * .5f);
        // The style stage (wardrobe) stands on the cinema's right side, where the podium was; its vanity backs onto the right edge.
        static readonly Quaternion StyleStageTurn = Quaternion.Euler(0, 90, 0);
        static readonly Quaternion FameTurn = Quaternion.identity;
        public static readonly Vector3 Wardrobe = new(5.85f, CinemaFloor + .12f, 1.6f);
        public static readonly Vector3 PlayScreen=new(0,3.85f,PlayScreenDepth);
        // Q60: the cinema (main terminal) is as tall as the JOIN/HOST cabinets, floor to hood top,
        // and centred between them. Everything on it, UI included, shrinks by the same amount.
        public const float CabinetTop = 4.51f;
        const float CinemaFrameHeight = 3.50f;
        public const float CinemaScale = (CabinetTop - CinemaFloor) / CinemaFrameHeight;
        static Vector3 CinemaPivot => new(0, 3.85f, 11.16f);
        public static Vector3 CinemaCenter => new(0, (CabinetTop + CinemaFloor) * .5f, 11.16f);
        public static Vector3 CinemaFrameSize => new Vector3(7.48f, CinemaFrameHeight, .26f) * CinemaScale;
        public static Vector3 FitCinema(Vector3 p) => CinemaCenter + (p - CinemaPivot) * CinemaScale;
        public static readonly Vector3 CodeKeyboard = new(-4.87f, 2.84f, 10.30f);
        public static readonly Quaternion CodeKeyboardFacing = Quaternion.Euler(61, 0, 0);
        // The wardrobe controls are a tablet on a stand, just off the stage to the player's left, tilted up.
        public static readonly Vector3 StyleScreen = new Vector3(Wardrobe.x, CinemaFloor, Wardrobe.z) + StyleStageTurn * new Vector3(-.78f, 1.10f, .32f);
        public static readonly Quaternion StyleScreenFacing = StyleStageTurn;
        public static readonly Quaternion StyleTabletFacing = StyleStageTurn * Quaternion.Euler(0, -81, 0) * Quaternion.Euler(28, 0, 0);
        public static readonly Vector3 StyleMirror = new Vector3(7.15f, CinemaFloor + 1.12f, Wardrobe.z);
        public static readonly Quaternion StyleMirrorFacing = StyleStageTurn * Quaternion.Euler(7, 0, 0);
        // The compact recent-match board sits behind the winners' steps.
        // The last-match board hangs where the cinema sign was, readable from the plaza and from inside.
        public static readonly Vector3 FameBoard = new(0, 6.2f, CinemaFront - .25f);
        public static readonly Quaternion FameFacing = FameTurn;
        // The winners' podium stands down at plaza level in a gap in the middle of the entrance ramp,
        // right under the board, facing the plaza.
        internal static readonly Vector3 FamePodium = new(0, .71f, CinemaFront - .6f);
        internal static readonly Vector3[] FameSteps = { new(0,.6f,0), new(-1.15f,.4f,0), new(1.15f,.26f,0) };
        internal const float FameStepCap = .16f;
        // Each winners' step carries a round piston head that swings 60 degrees (30 each way), slowly
        // and smoothly. The statue on it turns by the same angle, so both use this one function.
        internal static float FamePivot(int step, float time) => 30f * Mathf.Sin(time * .45f + step * 2.1f);
        public bool Built {get;private set;}
        public int RenderTriangles=>mesh?.RenderTriangles??0;
        public int CollisionTriangles=>mesh?.CollisionTriangles??0;
        public Mesh WalkableMesh=>mesh?.CollisionMesh;
        MarinaMesh mesh;
        Transform visual;
        ILobbyControls controls;
        readonly List<Material> extraMaterials=new();
        readonly List<Mesh> extraMeshes=new();
        readonly Dictionary<string,Transform> anchors=new();
        const float OceanLevel = -.12f;
        const float SeabedDepth = 1.55f;
        const string CoastalSpectrum = "CandyScenery/CatwalksWaterSpectrum";
        Renderer ocean;
        MaterialPropertyBlock oceanProperties;
        [SerializeField, HideInInspector] Texture2D coastalWaterSpectrum;
        bool waitingForCoastalWater;
        Material poolWater, signMaterial;
        Vector3 waterOrigin = new(float.PositiveInfinity, 0, 0);
        Cubemap marinaReflection;
        Renderer paintedHorizon, paintedResorts;
        void LateUpdate()
        {
            UpdateGiftShopCandy();
            if (waterOrigin == transform.position) return;
            waterOrigin = transform.position;
            if (ocean)
            {
                var center = transform.TransformPoint(Vector3.forward * 3);
                oceanProperties.SetVector("_Island", new Vector4(center.x, center.z, 24, 23));
                oceanProperties.SetFloat("_WaterHeight", center.y + OceanLevel);
                oceanProperties.SetFloat("_SandTop", center.y + OceanLevel - SeabedDepth);
                PlaceShallows();
                ocean.SetPropertyBlock(oceanProperties);
                if(marinaSky && marinaSky.HasProperty("_CoastWaterLevel"))
                    marinaSky.SetFloat("_CoastWaterLevel",center.y+OceanLevel);
            }
            if (poolWater)
            {
                var center = transform.TransformPoint(new Vector3(17, .61f, -8));
                poolWater.SetVector("_Island", new Vector4(center.x, center.z, 6, 5.16f));
                poolWater.SetFloat("_WaterHeight", center.y);
                poolWater.SetFloat("_SandTop", center.y - .72f);
            }
        }
        Material previousSky,marinaSky;
        CandyEnvironment coastalEnvironment;
        AmbientMode previousAmbientMode;
        Color previousSkyColor,previousEquatorColor,previousGroundColor,previousFogColor;
        float previousAmbientIntensity,previousFogDensity;
        FogMode previousFogMode;
        bool previousFog,ownsLighting;
        SphericalHarmonicsL2 previousProbe;
        bool visiting, matchFog;
        Camera visitingCamera;
        float matchOutage, matchWaveWet, matchWaveContact, matchRipple, matchPlasticSky;
        Vector4 matchOceanScroll;
        static readonly int VisitWaveWet = Shader.PropertyToID("_DJWaveInside");
        static readonly int VisitWaveContact = Shader.PropertyToID("_DJWaveContactActive");
        static readonly int VisitWaveRipple = Shader.PropertyToID("_SurgeRippleReady");
        static readonly int VisitPlasticSky = Shader.PropertyToID("_CastlePlasticSkyWeight");
        static readonly int VisitOceanScroll = Shader.PropertyToID("_CandyOceanScroll");
        readonly List<Renderer> visitMatchWater = new();
        readonly List<Renderer> hiddenMatchWater = new();
        readonly List<Light> visitMatchSun = new();
        readonly List<Light> disabledMatchSun = new();
        readonly List<Volume> visitMatchVolumes = new();
        readonly List<Volume> disabledMatchVolumes = new();
        float nextVisitLightingScan;

        void CollectVisitMatchWater()
        {
            visitMatchWater.Clear();
            if (Services.World is not Component match || !match || match.gameObject.scene == gameObject.scene)
                return;
            var environment = CandyEnvironment.ForMap(match);
            if (environment && environment != coastalEnvironment)
            {
                if (environment.waterRenderer) visitMatchWater.Add(environment.waterRenderer);
                if (environment.sandRenderer) visitMatchWater.Add(environment.sandRenderer);
            }

            // The custom map water and foam renderers live under their own map root.
            foreach (var candidate in match.GetComponentsInChildren<Renderer>())
            {
                var material = candidate.sharedMaterial;
                if (material && material.shader && material.shader.name is
                    "Candy Tropical/Ocean" or "Candy Tropical/Flow Water" or "Candy Tropical/Scenic Surface" or
                    "DeadlyJenga/Needlefrost/Sea" or "DeadlyJenga/Caldera/Lava" or
                    "DeadlyJenga/Shrine City/Moonlit Water" or "DeadlyJenga/Ninja/Water")
                    visitMatchWater.Add(candidate);
            }
        }

        void CollectVisitMatchLighting()
        {
            visitMatchSun.Clear();
            visitMatchVolumes.Clear();
            nextVisitLightingScan = Time.unscaledTime + 1;
            if (Services.World is not Component match || !match || match.gameObject.scene == gameObject.scene)
                return;
            var scene = match.gameObject.scene;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional && light.gameObject.scene == scene)
                    visitMatchSun.Add(light);
            foreach (var volume in FindObjectsByType<Volume>(FindObjectsSortMode.None))
                if (volume.isGlobal && volume.gameObject.scene == scene)
                    visitMatchVolumes.Add(volume);
        }

        Material matchSky;
        Light previousSun, matchSun;
        bool visitSunEnabled;
        AmbientMode matchAmbientMode;
        FogMode matchFogMode;
        Color matchSkyColor, matchEquatorColor, matchGroundColor, matchFogColor;
        float matchAmbientIntensity, matchReflectionIntensity, previousReflectionIntensity, matchFogDensity;
        SphericalHarmonicsL2 matchAmbientProbe;
        void OnEnable()
        {
            GameEvents.Emoted+=Residence;
            RenderPipelineManager.beginCameraRendering+=BeginVisitCamera;
            RenderPipelineManager.endCameraRendering+=EndVisitCamera;
        }
        void OnDisable()
        {
            GameEvents.Emoted-=Residence;
            RenderPipelineManager.beginCameraRendering-=BeginVisitCamera;
            RenderPipelineManager.endCameraRendering-=EndVisitCamera;
            RestoreVisitCamera();
            RestoreLighting();
        }
        void BeginVisitCamera(ScriptableRenderContext context, Camera camera)
        {
            if (visitingCamera || camera != (controls as ISessionInfo)?.ActiveCamera) return;
            if (!visiting)
            {
                if (ownsLighting && ReferenceEquals(Services.Session, controls) &&
                    (RenderSettings.skybox != marinaSky || RenderSettings.fogMode != FogMode.Exponential ||
                     !Mathf.Approximately(RenderSettings.reflectionIntensity, 1)))
                    ApplyMarinaLook();
                return;
            }
            if (Time.unscaledTime >= nextVisitLightingScan) CollectVisitMatchLighting();
            visitingCamera = camera;
            matchFog = RenderSettings.fog;
            matchFogMode = RenderSettings.fogMode;
            matchFogColor = RenderSettings.fogColor;
            matchFogDensity = RenderSettings.fogDensity;
            matchSky = RenderSettings.skybox;
            matchSun = RenderSettings.sun;
            matchReflectionIntensity = RenderSettings.reflectionIntensity;
            matchOutage = Shader.GetGlobalFloat("_CandyOutage");
            matchWaveWet = Shader.GetGlobalFloat(VisitWaveWet);
            matchWaveContact = Shader.GetGlobalFloat(VisitWaveContact);
            matchRipple = Shader.GetGlobalFloat(VisitWaveRipple);
            matchPlasticSky = Shader.GetGlobalFloat(VisitPlasticSky);
            matchOceanScroll = Shader.GetGlobalVector(VisitOceanScroll);
            ClearMatchShaderState();
            foreach (var renderer in visitMatchWater)
                if (renderer && !renderer.forceRenderingOff)
                {
                    renderer.forceRenderingOff = true;
                    hiddenMatchWater.Add(renderer);
                }
            foreach (var light in visitMatchSun)
                if (light && light.enabled)
                {
                    light.enabled = false;
                    disabledMatchSun.Add(light);
                }
            foreach (var volume in visitMatchVolumes)
                if (volume && volume.enabled)
                {
                    volume.enabled = false;
                    disabledMatchVolumes.Add(volume);
                }

            matchAmbientMode = RenderSettings.ambientMode;
            matchSkyColor = RenderSettings.ambientSkyColor;
            matchEquatorColor = RenderSettings.ambientEquatorColor;
            matchGroundColor = RenderSettings.ambientGroundColor;
            matchAmbientIntensity = RenderSettings.ambientIntensity;
            matchAmbientProbe = RenderSettings.ambientProbe;
            ApplyMarinaLook();
            if (coastalEnvironment && coastalEnvironment.sun)
            {
                visitSunEnabled = coastalEnvironment.sun.enabled;
                coastalEnvironment.sun.enabled = true;
            }
        }

        static void ClearMatchShaderState()
        {
            Shader.SetGlobalFloat("_CandyOutage", 0);
            Shader.SetGlobalFloat(VisitWaveWet, 0);
            Shader.SetGlobalFloat(VisitWaveContact, 0);
            Shader.SetGlobalFloat(VisitWaveRipple, 0);
            Shader.SetGlobalFloat(VisitPlasticSky, 0);
            Shader.SetGlobalVector(VisitOceanScroll, Vector4.zero);
        }

        void EndVisitCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == visitingCamera) RestoreVisitCamera();
        }

        void RestoreVisitCamera()
        {
            if (ReferenceEquals(visitingCamera, null)) return;
            visitingCamera = null;
            RenderSettings.fog = matchFog;
            RenderSettings.fogMode = matchFogMode;
            RenderSettings.fogColor = matchFogColor;
            RenderSettings.fogDensity = matchFogDensity;
            RenderSettings.skybox = matchSky;
            RenderSettings.sun = matchSun;
            RenderSettings.reflectionIntensity = matchReflectionIntensity;
            Shader.SetGlobalFloat("_CandyOutage", matchOutage);
            Shader.SetGlobalFloat(VisitWaveWet, matchWaveWet);
            Shader.SetGlobalFloat(VisitWaveContact, matchWaveContact);
            Shader.SetGlobalFloat(VisitWaveRipple, matchRipple);
            Shader.SetGlobalFloat(VisitPlasticSky, matchPlasticSky);
            Shader.SetGlobalVector(VisitOceanScroll, matchOceanScroll);
            foreach (var renderer in hiddenMatchWater)
                if (renderer) renderer.forceRenderingOff = false;
            hiddenMatchWater.Clear();
            foreach (var light in disabledMatchSun)
                if (light) light.enabled = true;
            disabledMatchSun.Clear();
            foreach (var volume in disabledMatchVolumes)
                if (volume) volume.enabled = true;
            disabledMatchVolumes.Clear();
            RenderSettings.ambientMode = matchAmbientMode;
            RenderSettings.ambientSkyColor = matchSkyColor;
            RenderSettings.ambientEquatorColor = matchEquatorColor;
            RenderSettings.ambientGroundColor = matchGroundColor;
            RenderSettings.ambientIntensity = matchAmbientIntensity;
            RenderSettings.ambientProbe = matchAmbientProbe;
            if (coastalEnvironment && coastalEnvironment.sun) coastalEnvironment.sun.enabled = visitSunEnabled;
        }

        void Residence(GameObject owner,string state)
        {
            if(owner!=gameObject)return;
            if(state is "LobbyParked" or "LobbyResumed" or "LobbyVisitOpened")
            {
                RestoreVisitCamera();
                visiting=state=="LobbyVisitOpened";
                if (visiting)
                {
                    CollectVisitMatchWater();
                    CollectVisitMatchLighting();
                }
                else
                {
                    visitMatchWater.Clear();
                    visitMatchSun.Clear();
                    visitMatchVolumes.Clear();
                }
            }
            if (state=="LobbyParked")
            {
                RestoreLighting();
                if (visual) visual.gameObject.SetActive(false);
                HideLegacyGround(coastalEnvironment);
            }
            else if (state=="LobbyResumed" || state=="LobbyVisitOpened")
            {
                bool resumed=state=="LobbyResumed";
                if (resumed)
                {
                    ApplyLighting(coastalEnvironment);
                    ClearMatchShaderState();
                }
                if (visual) visual.gameObject.SetActive(true);
                if (volumeProfile && visual && visual.GetComponentInChildren<Volume>() is Volume grading) grading.enabled=resumed;
            }
        }
        void RestoreLighting()
        {
            if(!ownsLighting)return;ownsLighting=false;
            if(RenderSettings.skybox!=marinaSky)return;
            RenderSettings.skybox=previousSky;RenderSettings.ambientMode=previousAmbientMode;
            RenderSettings.ambientSkyColor=previousSkyColor;RenderSettings.ambientEquatorColor=previousEquatorColor;RenderSettings.ambientGroundColor=previousGroundColor;RenderSettings.ambientIntensity=previousAmbientIntensity;RenderSettings.ambientProbe=previousProbe;
            RenderSettings.fog=previousFog;RenderSettings.fogMode=previousFogMode;RenderSettings.fogColor=previousFogColor;RenderSettings.fogDensity=previousFogDensity;
            RenderSettings.sun = previousSun;
            RenderSettings.reflectionIntensity = previousReflectionIntensity;
        }
        static void ApplyDaylightAmbient()
        {
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.50f, .72f, .98f);
            RenderSettings.ambientEquatorColor = new Color(.45f, .61f, .72f);
            RenderSettings.ambientGroundColor = new Color(.53f, .34f, .29f);
            RenderSettings.ambientIntensity = 1;
            var ambient = new SphericalHarmonicsL2();
            ambient.AddAmbientLight(new Color(.26f, .25f, .29f));
            ambient.AddDirectionalLight(Vector3.up, new Color(.54f, .81f, 1f), .54f);
            ambient.AddDirectionalLight(new Vector3(.56f, .31f, -.85f).normalized, new Color(.67f, .92f, 1f), .32f);
            ambient.AddDirectionalLight(new Vector3(-.77f, .29f, .52f).normalized, new Color(1f, .68f, .48f), .20f);
            ambient.AddDirectionalLight(new Vector3(.24f, -.85f, -.46f).normalized, new Color(1, .62f, .42f), .14f);
            RenderSettings.ambientProbe = ambient;
        }

        static void HideLegacyGround(CandyEnvironment environment)
        {
            if (!environment) return;
            if (environment.sandRenderer) environment.sandRenderer.gameObject.SetActive(false);
            if (environment.waterRenderer) environment.waterRenderer.gameObject.SetActive(false);
        }
        internal bool ReadyForArrival => Built && isActiveAndEnabled && visual && visual.gameObject.activeInHierarchy && !waitingForCoastalWater;

        VolumeProfile volumeProfile;
        public Transform Anchor(string id)=>anchors.TryGetValue(id,out var point)?point:null;

        public void Build(ILobbyControls lobby,CandyEnvironment environment)
        {
            if(Built)return;controls=lobby;mesh=new MarinaMesh();PalmCrowns.Clear();ResetBakedArrivalReport();
            visual=new GameObject("Visual · Mayhem Marina").transform;visual.SetParent(transform,false);
            PrepareDisplayLooks();
            LoadStudio();
            ShoreAndCourts();ShowtimePlaza();Pavilion();StyleStage();HallOfFame();GardenLounge();ArrivalSeating();
            mesh.UseLocalPlantFinishes = studio != null;
            Planting();
            mesh.UseLocalPlantFinishes = false;
            GiftShopWing();
            BuildGiftShopCandy();
            if (candyShop != null && !GetComponent<DeadlyJenga.Presentation.CandyEquipmentView>())
                gameObject.AddComponent<DeadlyJenga.Presentation.CandyEquipmentView>();
            MarshAndBeach();BoatDock();
            mesh.Disk(new Vector3(0, OceanLevel - SeabedDepth - .12f, 3), 38, .12f, MarinaFinish.Sand, false, 80);
            if (UseBlenderArt) PavilionTrim();
            mesh.Flush(visual,transform.TransformPoint(Vector3.up*OceanLevel).y);
            BuildShoreHeights();
            if(controls!=null)controls.SetFloor(mesh.CollisionMesh,visual);
            BlenderArtPass();
            if (BlenderArt) CanopyShade();
            Environment(environment);PaintedHorizon();Water(environment);CruiseShips();Signs();
            Shader.SetGlobalVector(FrondBreezeId,FrondBreeze);
            Mark("Arrival",Arrival);Mark("Wardrobe",Wardrobe);Mark("Play screen",PlayScreen);
            Mark("Play interaction",new Vector3(0,1.285f,3.4f));Mark("Lounge",new Vector3(13,1.28f,5));
            Mark("Beacon Walk", Vector3.Lerp(BeaconWalkStart, BeaconWalkEnd, .5f));
            Mark("Pool",new Vector3(17,.3f,-8));Mark("Roof terrace",new Vector3(-8,.38f,18.5f));
            Mark("Showtime plaza",PlazaCenter);Mark("Last match",FameBoard);
            Mark("Overview camera",new Vector3(-29,18,-39));Mark("Arrival camera",new Vector3(-11,3.1f-ArrivalDrop,-8.9f));
            // Lobby footsteps (Q54): sand and wood art under the feet, plus the arrival couch circle as wood.
            DeadlyJenga.CandyAudio.CandyLobbyFootsteps.Register(visual,(Arrival,5.35f));
            Built=true;
        }
        void Mark(string id,Vector3 position)
        {var point=new GameObject("Marina anchor · "+id).transform;point.SetParent(visual,false);point.localPosition=position;anchors[id]=point;}
        void Environment(CandyEnvironment environment)
        {
            coastalEnvironment=environment;
            var skyShader=Resources.Load<Shader>("CandyScenery/CandyScenicSky");
            var panorama=Resources.Load<Texture2D>("CandyScenery/CatwalksDayPanorama");
            if(skyShader && panorama)
            {
                marinaSky=new Material(skyShader){name="Marina · Catwalks coastal sky"};
                extraMaterials.Add(marinaSky);
                marinaSky.SetFloat("_CoastDay",1);
                marinaSky.SetFloat("_CoastHasPanorama",1);
                marinaSky.SetTexture("_CoastPanorama",panorama);
                marinaSky.SetColor("_Zenith",new Color(.018f,.25f,.82f));
                marinaSky.SetColor("_Horizon",new Color(.27f,.67f,1));
                marinaSky.SetVector("_SunDirection",CandyCatwalksCoast.SunDirection);
                marinaSky.SetColor("_SunColor",new Color(1,.90f,.74f));
                marinaSky.SetFloat("_CoastWaterLevel",transform.position.y+OceanLevel);
            }
            else marinaSky=Resources.Load<Material>("MayhemMarina/MarinaSky");
            ApplyLighting(environment);
            var grading = new GameObject("Marina candy daylight grade");
            grading.transform.SetParent(visual, false);
            var volume = grading.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 3;
            volumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.profile = volumeProfile;
            volumeProfile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var color = volumeProfile.Add<ColorAdjustments>();
            color.postExposure.Override(-.06f);
            color.contrast.Override(5f);
            color.saturation.Override(6f);
            if (!Application.isMobilePlatform)
            {
                var bloom = volumeProfile.Add<Bloom>();
                bloom.intensity.Override(.075f);
                bloom.threshold.Override(1.55f);
                bloom.scatter.Override(.48f);
            }

            AddMarinaReflection();
            Accent("Cinema", new Vector3(1.8f, 5.25f, 4.6f), new Color(.62f, .91f, 1f), 5.4f, 8.5f);
            Accent("Garden lounge", new Vector3(-15, 3.9f, 4.75f), new Color(1f, .73f, .46f), 2.8f, 5.5f);
            Accent("Arrival", PlazaCenter + new Vector3(2.85f, 3.65f, -2.2f), new Color(.54f, .91f, 1f), 4.2f, 6.8f);
            Accent("West terrace", new Vector3(-13.8f, 6.65f, 17.9f), new Color(1f, .76f, .56f), 3.2f, 6.2f);
        }

        void AddMarinaReflection()
        {
            marinaReflection = CreateMarinaReflection();
            var fixture = new GameObject("Marina coastal softbox reflection");
            fixture.transform.SetParent(visual, false);
            fixture.transform.localPosition = new Vector3(0, 4, 3);
            var probe = fixture.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = marinaReflection;
            probe.size = new Vector3(56f, 24f, 65f);
            probe.blendDistance = 2f;
            probe.intensity = .96f;
        }

        static Cubemap CreateMarinaReflection()
        {
            const int size = 64;
            bool hdr = SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf);
            var cube = new Cubemap(size, hdr ? TextureFormat.RGBAHalf : TextureFormat.RGBA32, true)
            {
                name = "Marina coastal softboxes",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            var sky = new Color(.32f, .54f, .90f);
            var coast = new Color(.13f, .38f, .46f);
            var sand = new Color(.25f, .14f, .095f);
            // The sun, long fabric canopy and bright opening towards the water
            // form different highlights on polished candy and brushed metal.
            var key = CandyCatwalksCoast.SunDirection;
            var strip = new Vector3(.82f, .17f, .55f).normalized;
            var across = Vector3.Cross(Vector3.up, strip).normalized;
            var fill = new Vector3(.55f, .38f, -.74f).normalized;
            for (int face = 0; face < 6; face++)
            {
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) * (2f / size) - 1f;
                    float v = (y + .5f) * (2f / size) - 1f;
                    var ray = CubemapRay((CubemapFace)face, u, v).normalized;
                    Color pixel = ray.y < 0f
                        ? Color.Lerp(coast, sand, Mathf.SmoothStep(0f, 1f, -ray.y))
                        : Color.Lerp(coast, sky, Mathf.SmoothStep(0f, 1f, ray.y));
                    float keyFalloff = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.92f, .996f, Vector3.Dot(ray, key)));
                    float fillFalloff = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.78f, .98f, Vector3.Dot(ray, fill)));
                    pixel += new Color(2.9f, 2.35f, 1.74f) * keyFalloff;
                    pixel += new Color(.30f, .54f, .66f) * fillFalloff;
                    float window = Mathf.Max(Mathf.Abs(Vector3.Dot(ray, across)) * 6, Mathf.Abs(ray.y - .17f) * 2.15f);
                    if (Vector3.Dot(ray, strip) > 0)
                        pixel += new Color(.94f, 1.91f, 2.3f) * Mathf.SmoothStep(1, 0, (window - .65f) / .35f);
                    float canopy = Mathf.Max(Mathf.Abs(ray.x + .12f) * 1.8f, Mathf.Abs(ray.z + .34f) * 8);
                    if (ray.y > 0)
                        pixel += new Color(2.1f, 1.65f, 1.15f) * Mathf.SmoothStep(1, 0, (canopy - .62f) / .38f);
                    pixel.a = 1f;
                    pixels[y * size + x] = pixel;
                }
                cube.SetPixels(pixels, (CubemapFace)face);
            }
            cube.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return cube;
        }

        static Vector3 CubemapRay(CubemapFace face, float u, float v) => face switch
        {
            CubemapFace.PositiveX => new Vector3(1, -v, -u),
            CubemapFace.NegativeX => new Vector3(-1, -v, u),
            CubemapFace.PositiveY => new Vector3(u, 1, v),
            CubemapFace.NegativeY => new Vector3(u, -1, -v),
            CubemapFace.PositiveZ => new Vector3(u, -v, 1),
            _ => new Vector3(-u, -v, -1)
        };

        Light Accent(string zone, Vector3 position, Color color, float intensity, float range)
        {
            var fixture = new GameObject("Marina light · " + zone);
            fixture.transform.SetParent(visual, false);
            fixture.transform.localPosition = position;
            var light = fixture.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }
        void ApplyLighting(CandyEnvironment environment)
        {
            if(!ownsLighting)
            {
                previousSky=RenderSettings.skybox;previousAmbientMode=RenderSettings.ambientMode;previousSkyColor=RenderSettings.ambientSkyColor;previousEquatorColor=RenderSettings.ambientEquatorColor;previousGroundColor=RenderSettings.ambientGroundColor;previousAmbientIntensity=RenderSettings.ambientIntensity;previousProbe=RenderSettings.ambientProbe;
                previousFog=RenderSettings.fog;previousFogMode=RenderSettings.fogMode;previousFogColor=RenderSettings.fogColor;previousFogDensity=RenderSettings.fogDensity;
                previousSun = RenderSettings.sun;
                previousReflectionIntensity = RenderSettings.reflectionIntensity;
            }
            if(environment)
            {
                // Match skins own a temporary profile and update global ambient lighting every frame.
                var matchSkins = environment.GetComponent<CandySceneSkins>();
                if (matchSkins) matchSkins.enabled = false;
                HideLegacyGround(environment);
                environment.enabled=false;
                var sun=environment.sun;
                if (sun)
                {
                    sun.transform.rotation = Quaternion.LookRotation(-CandyCatwalksCoast.SunDirection);
                    sun.color = new Color(1, .925f, .82f);
                    sun.intensity = 1.39f;
                    sun.shadows = LightShadows.Soft;
                    sun.shadowStrength = .86f;
                    sun.shadowBias = .026f;
                    sun.shadowNormalBias = .19f;
                }
            }
            ApplyMarinaLook();
            if(Services.Session?.ActiveCamera)Services.Session.ActiveCamera.GetUniversalAdditionalCameraData().requiresDepthTexture=true;
            ownsLighting=true;
        }
        void ApplyMarinaLook()
        {
            ApplyDaylightAmbient();
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(.53f,.77f,.91f);
            RenderSettings.fogDensity = .00078f;
            RenderSettings.reflectionIntensity = 1;
            if (marinaSky) RenderSettings.skybox = marinaSky;
            if (coastalEnvironment && coastalEnvironment.sun) RenderSettings.sun = coastalEnvironment.sun;
        }

        void Water(CandyEnvironment environment)
        {
            var profile = environment ? environment.profile : null;
            var poolShader = Shader.Find("DeadlyJenga/Marina Water");
            var oceanMaterial = profile ? profile.water : null;
            if (!oceanMaterial && poolShader) oceanMaterial = CreateBasinWater(poolShader);
            if (oceanMaterial)
            {
                float size = profile ? Mathf.Max(100, profile.oceanSize) : 1800;
                float extent = profile ? Mathf.Clamp(profile.waveExtent, 16, size * .4f) : 80;
                // The retained lobby must keep its authored look even when the match changes a water material.
                if(profile && oceanMaterial == profile.water)
                {
                    oceanMaterial=new Material(oceanMaterial){name="Marina ocean material (retained)"};
                    extraMaterials.Add(oceanMaterial);
                }
                var oceanMesh = CandyOceanSurface.Create(profile ? profile.waterResolution : 96, size, extent);
                extraMeshes.Add(oceanMesh);
                ocean = WaterSurface("Marina ocean", new Vector3(0, OceanLevel, 3), oceanMesh, oceanMaterial);
                ocean.transform.localScale = new Vector3(size, 1, size);
                var fauna = new GameObject("Marina ocean wildlife").transform;
                fauna.SetParent(visual,false);
                fauna.localPosition = Vector3.up*OceanLevel;
                fauna.gameObject.AddComponent<CandySeaLife>().Build(32,64,false,ocean.transform,marinaBeach:true,gullCount:CandySeaLife.MarinaBeachGulls);
                oceanProperties = new MaterialPropertyBlock();
                oceanProperties.SetFloat("_HasTerrain", 0);
                oceanProperties.SetFloat("_Submersion", SeabedDepth);
                oceanProperties.SetFloat("_SandDepth", profile ? profile.sandDepth : 3);
                oceanProperties.SetFloat("_Plateau", profile ? profile.sandPlateau : .85f);
                oceanProperties.SetFloat("_WaveExtent", extent);
                oceanProperties.SetFloat("_WaveHeight", profile ? profile.waveHeight : .12f);
                oceanProperties.SetFloat("_WaveSpeed", profile ? profile.waveSpeed : .55f);
                oceanProperties.SetFloat("_WaveChop", profile ? profile.waveChop : .25f);
                oceanProperties.SetColor("_Horizon", RenderSettings.fogColor);
                coastalWaterSpectrum = Resources.Load<Texture2D>(CoastalSpectrum);
                if (coastalWaterSpectrum) SetCoastalWater(coastalWaterSpectrum);
                ApplyShallows();
                StartCoroutine(FinishCoastalWater());
            }
            LateUpdate();
        }

        IEnumerator FinishCoastalWater()
        {
            // Rebind the original profile when the new lobby camera is available after scene activation.
            waitingForCoastalWater = true;
            var session = controls as ISessionInfo;
            float deadline = Time.unscaledTime + 2f;
            while (session != null && !session.ActiveCamera && Time.unscaledTime < deadline) yield return null;
            yield return null;
            if (!coastalWaterSpectrum)
            {
                var request = Resources.LoadAsync<Texture2D>(CoastalSpectrum);
                yield return request;
                coastalWaterSpectrum = request.asset as Texture2D;
            }
            if (ocean && coastalWaterSpectrum)
            {
                SetCoastalWater(coastalWaterSpectrum);
                ocean.SetPropertyBlock(oceanProperties);
            }
            waitingForCoastalWater = false;
        }

        void SetCoastalWater(Texture2D spectrum)
        {
            // Reuse the castle's water shading without its offshore geometry or render cameras.
            var panorama = Resources.Load<Texture2D>("CandyScenery/CatwalksDayPanorama");
            var caustics = Resources.Load<Texture2D>("CandyScenery/CatwalksRefractedLight");
            oceanProperties.SetFloat("_CatwalksCoast", 1);
            oceanProperties.SetFloat("_CoastDayWater", 1);
            oceanProperties.SetTexture("_CoastSpectrum", spectrum);
            oceanProperties.SetVector("_CoastSun", CandyCatwalksCoast.SunDirection);
            oceanProperties.SetFloat("_CoastHasPanorama", panorama ? 1 : 0);
            if (panorama) oceanProperties.SetTexture("_CoastPanorama", panorama);
            if (caustics) oceanProperties.SetTexture("_CoastCaustics", caustics);
            oceanProperties.SetFloat("_CoastReflectionReady", 0);
            var absent = new Vector4(-100000, -100000, 1, 1);
            foreach (var region in new[] { "_ReefA", "_ReefB", "_ReefC", "_ReefD", "_CoastIslet", "_CoastIsletB", "_CoastIsletC" })
                oceanProperties.SetVector(region, absent);
        }
        Renderer WaterSurface(string label, Vector3 position, Mesh surface, Material material)
        {
            var go = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(visual, false);
            go.transform.localPosition = position;
            go.GetComponent<MeshFilter>().sharedMesh = surface;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return renderer;
        }
        Material CreateBasinWater(Shader shader)
        {
            var material = new Material(shader) { name = "Marina turquoise water" };
            material.SetColor("_Shallow", new Color(.035f, .65f, .62f));
            material.SetColor("_Deep", new Color(.025f, .24f, .48f));
            material.SetColor("_Foam", new Color(.9f, 1, .97f));
            material.SetFloat("_FoamStrength", .22f);
            material.SetFloat("_Glints", .34f);
            material.SetFloat("_Shine", .88f);
            material.SetFloat("_WaveHeight", .025f);
            material.SetFloat("_WaveSpeed", .55f);
            material.SetFloat("_WaveChop", .25f);
            material.SetFloat("_WaveExtent", 72);
            material.SetFloat("_SandDepth", 3);
            material.SetFloat("_HasTerrain", 0);
            material.SetFloat("_Submersion", .72f);
            material.SetFloat("_Plateau", .85f);
            extraMaterials.Add(material);
            return material;
        }
        // Palm fronds sway in one shared breeze, worked out in the frond shader (no per-palm scripts).
        // x: how far a frond tip moves (m), y: sway speed, zw: wind direction across the ground.
        public static readonly int FrondBreezeId = Shader.PropertyToID("_MarinaBreeze");
        public static readonly Vector4 FrondBreeze = new(.11f, 1.3f, .8f, .6f);
        static Shader frondSway;
        static Material Breezy(Material leaf)
        {
            if (!frondSway) frondSway = Resources.Load<Shader>("MayhemMarina/MarinaFrondSway");
            if (!frondSway || !frondSway.isSupported) return leaf;
            var keywords = leaf.shaderKeywords;
            leaf.shader = frondSway;
            leaf.shaderKeywords = keywords;
            return leaf;
        }

        void Signs()
        {

            Sign("SHOWTIME PLAZA", OnPlaza(-114, 4.7f, PlazaTop - PlazaCenter.y + .018f), .05f,
                new Color(.23f, .16f, .10f), new Vector3(90, 66, 0));
        }
        TextMesh Sign(string text,Vector3 position,float size,Color color,Vector3? rotation=null)
        {
            var go=new GameObject("Marina lettering · "+text);go.transform.SetParent(visual,false);go.transform.localPosition=position;go.transform.localEulerAngles=rotation??Vector3.zero;
            var t=go.AddComponent<TextMesh>();t.text=text;t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");t.fontSize=100;t.characterSize=size;t.anchor=TextAnchor.MiddleCenter;t.alignment=TextAlignment.Center;t.color=color;t.fontStyle=FontStyle.Bold;var renderer = go.GetComponent<MeshRenderer>();
            if (!signMaterial)
            {
                var shader = Resources.Load<Shader>("VillageLettering");
                if (shader)
                {
                    signMaterial = new Material(shader) { name = "Marina depth-tested lettering" };
                    extraMaterials.Add(signMaterial);
                }
            }
            renderer.sharedMaterial = signMaterial ? signMaterial : t.font.material;
            if (signMaterial) go.AddComponent<ChristmasTownText>();
            return t;
        }
        void OnDestroy()
        {ReleaseGiftShopCandy();mesh?.Dispose();if(shoreHeights)Destroy(shoreHeights);foreach(var m in extraMeshes)if(m)Destroy(m);foreach(var m in extraMaterials)if(m)Destroy(m);if(volumeProfile)Destroy(volumeProfile);if(marinaReflection)Destroy(marinaReflection);RestoreLighting();if(visual)Destroy(visual.gameObject);}
    }
}
