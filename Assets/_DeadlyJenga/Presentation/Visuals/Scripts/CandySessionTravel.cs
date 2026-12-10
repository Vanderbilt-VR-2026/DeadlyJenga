using System.Collections.Generic;
using DeadlyJenga.Core;
using DeadlyJenga.CandyArt;
using Unity.XR.CompositionLayers;
using Unity.XR.CompositionLayers.Extensions;
using Unity.XR.CompositionLayers.Layers;
using Unity.XR.CompositionLayers.Services;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;

namespace DeadlyJenga.Presentation
{
    public sealed class CandySessionTravel : MonoBehaviour
    {
        static CandySessionTravel current;
        readonly List<CandySummoningColumn> columns=new List<CandySummoningColumn>();
        readonly HashSet<int> targets=new HashSet<int>();
        float nextBotRefresh;
        MeshRenderer curtain;
        Mesh columnMesh, curtainMesh;
        Material columnMaterial, curtainMaterial;
        static readonly int CurtainColor=Shader.PropertyToID("_BaseColor");
        static readonly int CurtainFullscreen=Shader.PropertyToID("_Fullscreen");
        static readonly int CurtainPreview=Shader.PropertyToID("_PreviewTex");
        static readonly int CurtainPreviewMix=Shader.PropertyToID("_PreviewMix");
        static readonly Color TravelWhite = new(.985f,.99f,1,1);
        CompositionLayer panorama;
        CandyMapTravelPreview mapPreview;
        GameObject pendingPreviewLobby;
        bool playMapTravel;
        int whiteFrames, lastWhiteFrame = -1;
        Texture panoramaTexture;
        float started,duration,finishTime,finishFrom,fade,arrivalFade;
        Camera revealCamera;
        IWorldQuery revealWorld;
        Component visitLobby;
        CandyEnvironment visitEnvironment;
        DeadlyJenga.CandyArt.Marina.MayhemMarina visitMarina;
        bool coverLobbyVisit, visitTimeoutReported;
        readonly List<Canvas> coveredVisitCanvases=new();
        readonly HashSet<Canvas> coveredTravelCanvases=new();
        float nextCanvasCheck;
        bool hidingTravelCanvases;

        void UpdateTravelCanvases(bool covered)
        {
            if (!covered)
            {
                if (hidingTravelCanvases) RestoreTravelCanvases();
                return;
            }
            if (hidingTravelCanvases && Time.unscaledTime < nextCanvasCheck) return;
            hidingTravelCanvases = true;
            nextCanvasCheck = Time.unscaledTime + .15f;
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!canvas.enabled || canvas.transform.IsChildOf(transform)) continue;
                canvas.enabled = false;
                coveredTravelCanvases.Add(canvas);
            }
        }

        void RestoreTravelCanvases()
        {
            foreach (var canvas in coveredTravelCanvases)
                if (canvas) canvas.enabled = true;
            coveredTravelCanvases.Clear();
            hidingTravelCanvases = false;
        }

        void HideVisitCanvases()
        {
            if(!visitLobby)return;
            foreach(var canvas in visitLobby.GetComponentsInChildren<Canvas>(true))
                if(canvas.enabled)
                {
                    canvas.enabled=false;
                    coveredVisitCanvases.Add(canvas);
                }
        }

        void RestoreVisitCanvases()
        {
            foreach(var canvas in coveredVisitCanvases)
                if(canvas)canvas.enabled=true;
            coveredVisitCanvases.Clear();
        }
        float revealRequestedAt, arrivalReadyAt, arrivalRevealTime;
        int readyRenderFrame = -1, readyFrames;
        bool awaitingDepartureReveal, arrivalSettled;
        const float RevealTimeout = 3.5f, RevealHardLimit = 8f;
        int smoothFrames;
        bool finishing,arrival,visualArrival,replayQueuedArrival;float columnHeight=150,arrivalTime,arrivalTick;
        GameObject queuedVisualArrival;
        public float FadeAmount=>fade;
        public bool Arriving=>arrival;
        internal static bool TutorialViewCovered => current && current.FadeAmount > .08f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen()
        {current=null;GameEvents.DepartureStarted-=Begin;GameEvents.DepartureStarted+=Begin;GameEvents.Emoted-=ArrivalCue;GameEvents.Emoted+=ArrivalCue;
         GameEvents.Emoted-=LobbyVisitCue;GameEvents.Emoted+=LobbyVisitCue;
         GameEvents.HomeStarted-=Prewarm;GameEvents.HomeStarted+=Prewarm;GameEvents.LobbyStarted-=Prewarm;GameEvents.LobbyStarted+=Prewarm;}
        // Shaders and the tall departure mesh are loaded once, before any travel, so the first frame after a click stays cheap.
        static Shader columnShader,overlayShader;
        static Mesh departureMesh;
        static void Prewarm(GameObject _)
        {
            if(!columnShader)columnShader=Resources.Load<Shader>("CandyScenery/CandySummoningColumn");
            if(!overlayShader)overlayShader=Resources.Load<Shader>("CandyScenery/CandyHeadsetOverlay");
            if(!departureMesh){departureMesh=CandySummoningColumn.CreateMesh(150);departureMesh.hideFlags=HideFlags.DontSave;}
        }
        void ReleaseColumnMesh(){if(columnMesh&&columnMesh!=departureMesh)Destroy(columnMesh);columnMesh=null;}
        static void ArrivalCue(GameObject who,string cue)
        {
            if((cue!="SpawnArrival"&&cue!="PlayerArrival")||!who||who!=Services.Session?.Player?.gameObject)return;
            bool visualOnly=cue=="PlayerArrival";
            if(visualOnly&&current)
            {
                if(!current.visualArrival&&(current.finishing||current.awaitingDepartureReveal))current.queuedVisualArrival=who;
                return;
            }
            if(!current)
            {
                var go=new GameObject("Visual - player arrival beacon");DontDestroyOnLoad(go);current=go.AddComponent<CandySessionTravel>();
                current.arrival=true;current.visualArrival=visualOnly;current.arrivalFade=visualOnly?0:1;current.duration=visualOnly?1.2f:3;current.started=Time.unscaledTime;current.Build();
            }
            else{current.visualArrival=visualOnly;current.StartArrival();}
        }
        static void LobbyVisitCue(GameObject who, string cue)
        {
            if (cue != "LobbyVisitOpened" || !who || who.GetComponent<IWorldQuery>() is not Component world ||
                who.GetComponent<ISessionInfo>()?.ActiveCamera == null) return;
            if (current)
            {
                var obsolete = current;
                current = null;
                obsolete.gameObject.SetActive(false);
                Destroy(obsolete.gameObject);
            }
            var go = new GameObject("Visual - lobby visit cover");
            DontDestroyOnLoad(go);
            current = go.AddComponent<CandySessionTravel>();
            current.coverLobbyVisit = true;
            current.visitLobby = world;
            current.HideVisitCanvases();
            current.visitEnvironment = who.GetComponent<DeadlyJenga.CastlePrototype.IslandLobbyView>()?.Environment;
            current.visitMarina = who.GetComponent<DeadlyJenga.CandyArt.Marina.MayhemMarina>();
            current.started = Time.unscaledTime;
            current.duration = .3f;
            current.RevealAfterTravel();
            current.Build();
        }

        static void Begin(float seconds)
        {
            if(current&&!current.finishing&&!current.arrival&&!current.coverLobbyVisit&&!current.awaitingDepartureReveal)return;
            if(current)
            {
                var obsolete=current;current=null;
                obsolete.gameObject.SetActive(false);Destroy(obsolete.gameObject);
            }
            var go=new GameObject("Visual - player summoning beacon");DontDestroyOnLoad(go);
            current=go.AddComponent<CandySessionTravel>();
            current.started=Time.unscaledTime;current.duration=Mathf.Max(.3f,seconds);current.Build();
        }
        void OnEnable()
        {GameEvents.Emoted+=Emoted;GameEvents.LobbyStarted+=Lobby;GameEvents.HomeStarted+=Lobby;RenderPipelineManager.beginCameraRendering+=ForCamera;RenderPipelineManager.endCameraRendering+=AfterCamera;}
        // Home has no session: there the headset state and the main camera are used.
        static ISessionInfo LiveSession=>Services.Session is Object owner&&!owner?null:Services.Session;
        static bool HeadsetView=>LiveSession?.IsVR??XRSettings.isDeviceActive;
        static Camera ViewCamera=>LiveSession!=null?LiveSession.ActiveCamera:Camera.main;
        void ForCamera(ScriptableRenderContext context,Camera camera)
        {
            if(!curtain)return;
            bool active=fade>.001f&&ViewCamera==camera;
            curtain.forceRenderingOff=!active;
            if(!active)return;
            // HUD owners can enable their own canvas in Update. Keep those under the
            // cover at the actual camera render, even between full scene scans.
            foreach (var canvas in coveredTravelCanvases)
                if (canvas) canvas.enabled = false;

            // The shader covers both eye viewports in clip space. This position is only for renderer culling.
            curtain.transform.position=camera.transform.position;
            // Anchor against the active eye if scene travel switched cameras after LateUpdate.
            mapPreview?.Anchor(camera, curtainMaterial);
        }
        void AfterCamera(ScriptableRenderContext context,Camera camera)
        {
            if(pendingPreviewLobby && curtain && !curtain.forceRenderingOff && fade>=.999f &&
                camera==ViewCamera && lastWhiteFrame!=Time.frameCount)
            {
                lastWhiteFrame=Time.frameCount;
                whiteFrames++;
            }
            if(!awaitingDepartureReveal && (!arrival || visualArrival || arrivalReadyAt>=0))return;
            var world = coverLobbyVisit ? visitLobby as IWorldQuery : Services.World;
            if(camera != ViewCamera || world is not Component map) return;
            if (coverLobbyVisit && camera != visitLobby.GetComponent<ISessionInfo>()?.ActiveCamera) return;
            if(world!=revealWorld || camera!=revealCamera)
            {
                revealWorld=world;
                revealCamera=camera;
                readyFrames=0;
                readyRenderFrame=-1;
            }
            if(readyRenderFrame==Time.frameCount)return;
            var marina = coverLobbyVisit ? visitMarina : map.GetComponent<DeadlyJenga.CandyArt.Marina.MayhemMarina>();
            var environment = coverLobbyVisit ? visitEnvironment :
                map.GetComponent<DeadlyJenga.CastlePrototype.IslandLobbyView>()?.Environment ?? CandyEnvironment.ForMap(map);
            if (marina ? !marina.ReadyForArrival : environment && !environment.ReadyForArrival(world))
            {
                readyFrames=0;
                return;
            }
            readyRenderFrame=Time.frameCount;
            readyFrames++;
        }

        // Reveal only once the new place draws and its first heavy frames have passed, so no hitch is seen.
        bool RevealReady(float now,float requestedAt)
        {
            float waited=now-requestedAt;bool settled=smoothFrames>=4;
            if (coverLobbyVisit)
                return readyFrames >= 2 && waited >= .35f && (settled || waited >= RevealTimeout)
                    || waited >= RevealHardLimit && !visitMarina && !visitEnvironment;
            return (readyFrames >= 2 && waited >= .35f && settled) ||
                (readyFrames >= 2 && waited >= RevealTimeout) || !XRSettings.isDeviceActive && waited >= RevealHardLimit;
        }

        void Emoted(GameObject who,string emote)
        {
            if(emote=="PlayMapTravelPreview"&&who&&!playMapTravel)
            {
                playMapTravel=true;
                pendingPreviewLobby=who;
                return;
            }
            if(emote=="LobbyResumed"&&!arrival&&!finishing&&fade>.001f)
            {
                // A travel home holds the white until the returned lobby draws, then fades it out.
                RevealAfterTravel();
                return;
            }
            if(emote=="LobbyResumed"||emote=="LobbyVisitOpened")
            {
                if(coverLobbyVisit && emote=="LobbyVisitOpened")return;
                if(!visualArrival)
                {
                    Finish(true);
                    finishFrom=fade=0;
                    if(curtain)curtain.forceRenderingOff=true;
                }
                return;
            }
            if(emote=="TravelArrived"&&!arrival)RevealAfterTravel();
            else if(emote=="DepartureCancelled"&&!arrival)Finish(false);
            else if(emote=="SpawnArrivalSettled"&&arrival&&!visualArrival&&who==Services.Session?.Player?.gameObject)
                arrivalSettled=true;
        }
        void RevealAfterTravel()
        {
            awaitingDepartureReveal=true;
            revealRequestedAt=Time.unscaledTime;
            readyFrames=0;
            foreach(var column in columns)if(column)column.SetVisible(false);
        }
        void Lobby(GameObject who)
        {
            // A new lobby reached by a beam travel keeps the white until it has drawn.
            if(who&&!arrival&&!finishing&&fade>.001f&&who.GetComponent<ISessionInfo>() is { } lobby&&ReferenceEquals(Services.Session,lobby))
            {RevealAfterTravel();return;}
            Finish(false);
        }
        void Finish(bool arrived)
        {
            if(finishing)return;
            awaitingDepartureReveal=false;finishing=true;finishTime=0;finishFrom=fade;
            if(arrived)foreach(var column in columns)if(column)column.SetVisible(false);
        }
        void Build()
        {
            if(arrival){arrivalTime=0;arrivalTick=Time.unscaledTime;arrivalReadyAt=-1;}
            Prewarm(null);
            var shader=columnShader;
            if(shader && !coverLobbyVisit)
            {
                columnMaterial=new Material(shader){enableInstancing=true};
                columnHeight=arrival?ArrivalHeight():150;columnMesh=arrival?CandySummoningColumn.CreateMesh(columnHeight):departureMesh;
                var player=Services.Session?.Player;
                if(NetworkActors.Alive(player))AddTarget(player.transform,targets);
                else if(!arrival&&LiveSession==null)AddViewer();
                if(!visualArrival)foreach(var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude,FindObjectsSortMode.None))
                {
                    if(!(behaviour is INetworkActorView actor)||!actor.NetworkActive||actor.NetworkKind!=NetworkKinds.Survivor)continue;
                    AddTarget(behaviour.transform,targets);
                }
            }
            var overlay=overlayShader;
            if(overlay)
            {
                var go=new GameObject("Stereo white arrival fade",typeof(MeshFilter),typeof(MeshRenderer));
                go.transform.SetParent(transform,false);
                curtainMesh=new Mesh{name="Travel fade quad"};
                curtainMesh.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(-.5f,.5f,0),new Vector3(.5f,.5f,0)};
                curtainMesh.triangles=new[]{0,2,1,1,2,3};
                curtainMesh.bounds=new Bounds(Vector3.zero,Vector3.one*8);
                go.GetComponent<MeshFilter>().sharedMesh=curtainMesh;
                curtain=go.GetComponent<MeshRenderer>();
                curtainMaterial=new Material(overlay){renderQueue=4999};
                curtainMaterial.SetFloat(CurtainFullscreen,1);
                curtain.sharedMaterial=curtainMaterial;
                curtain.shadowCastingMode=ShadowCastingMode.Off;
                curtain.receiveShadows=false;
                curtain.allowOcclusionWhenDynamic=false;
                curtain.forceRenderingOff=true;
            }
            BuildHeadsetPanorama();
            AddBots();Render();
        }

        void BuildHeadsetPanorama()
        {
            if (!XRSettings.isDeviceActive || CompositionLayerManager.Instance?.LayerProvider == null) return;
            LayerData data;
            var pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = TravelWhite;
            if (OpenXRRuntime.IsExtensionEnabled("XR_KHR_composition_layer_cube"))
            {
                var cube = new Cubemap(4, TextureFormat.RGBA32, false);
                for (int face = 0; face < 6; face++) cube.SetPixels(pixels, (CubemapFace)face);
                cube.Apply(false, true);
                panoramaTexture = cube;
                data = new CubeProjectionLayerData();
            }
            else if (OpenXRRuntime.IsExtensionEnabled("XR_KHR_composition_layer_equirect2"))
            {
                var sphere = new Texture2D(8, 2, TextureFormat.RGBA32, false);
                sphere.SetPixels(pixels);
                sphere.Apply(false, true);
                panoramaTexture = sphere;
                data = FullTravelSphere();
            }
            else return;

            var cover = new GameObject("OpenXR 360 white travel cover");
            cover.transform.SetParent(transform,false);
            cover.SetActive(false);
            panorama = cover.AddComponent<CompositionLayer>();
            panorama.ChangeLayerDataType(data);
            panorama.Order = 100;
            cover.AddComponent<TexturesExtension>().LeftTexture = panoramaTexture;
        }

        static EquirectMeshLayerData FullTravelSphere() => new()
        {
            Radius = 0,
            CentralHorizontalAngleInDegrees = 360,
            UpperVerticalAngleInDegrees = 90,
            LowerVerticalAngleInDegrees = -90
        };
        // On Home there is no body, so the beam rises around the menu camera's floor point.
        void AddViewer()
        {
            var eye=Camera.main;
            if(!eye)return;
            var floor=eye.transform.parent?eye.transform.parent:eye.transform;
            AddTarget(floor,targets);
            if(columns.Count>0&&columns[columns.Count-1].Target==floor)columns[columns.Count-1].SetRiderCamera(eye);
        }
        float ArrivalHeight()
        {
            var motion=Services.Session?.Player?.gameObject.GetComponent<IMovementState>();
            return Mathf.Max(.6f,motion?.Height??1.7f)+.75f;
        }
        void StartArrival()
        {
            foreach(var column in columns)if(column){column.SetVisible(false);column.gameObject.SetActive(false);Destroy(column.gameObject);}columns.Clear();
            ReleaseColumnMesh();
            queuedVisualArrival=null;replayQueuedArrival=false;
            arrivalFade=visualArrival?0:1;
            awaitingDepartureReveal=false;
            arrivalSettled=false;
            arrivalReadyAt=-1;
            arrivalRevealTime=0;
            readyFrames=0;
            readyRenderFrame=-1;
            arrival=true;finishing=false;started=arrivalTick=Time.unscaledTime;arrivalTime=0;duration=visualArrival?1.2f:3;columnHeight=ArrivalHeight();
            columnMesh=CandySummoningColumn.CreateMesh(columnHeight);
            if(columnMaterial)
            {
                targets.Clear();var player=Services.Session?.Player;
                if(NetworkActors.Alive(player))AddTarget(player.transform,targets);
                if(!visualArrival)foreach(var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude,FindObjectsSortMode.None))
                {
                    if(!(behaviour is INetworkActorView actor)||!actor.NetworkActive||actor.NetworkKind!=NetworkKinds.Survivor)continue;
                    AddTarget(behaviour.transform,targets);
                }
            }
            AddBots();Render();
        }
        void AddBots()
        {
            if(visualArrival)return;
            var bots=Services.Session?.SurvivorBots;
            if(bots==null||!columnMesh||!columnMaterial)return;
            foreach(var bot in bots.Members)
            {
                if(!bot||!bot.activeInHierarchy)continue;
                var actor=bot.GetComponent<IModeActor>();
                if(actor!=null&&!actor.Alive)continue;
                AddTarget(bot.transform,targets);
            }
        }
        void AddTarget(Transform target,HashSet<int> targets)
        {
            if(!target||!targets.Add(target.GetInstanceID()))return;
            var go=new GameObject("Summoning column - "+target.name);go.transform.SetParent(transform,false);
            var column=go.AddComponent<CandySummoningColumn>();
            column.Initialize(target,columnMesh,columnMaterial,columns.Count,columnHeight,arrival);
            var localPlayer=Services.Session?.Player;
            if (NetworkActors.Alive(localPlayer)&&localPlayer.transform==target)
                column.SetRiderCamera(localPlayer.ViewCamera);
            columns.Add(column);
        }
        void LateUpdate()
        {
            smoothFrames=Time.unscaledDeltaTime<.05f?smoothFrames+1:0;
            if (coverLobbyVisit && (!visitLobby ||
                (LiveSession as ILobbyMatchVisitControls)?.VisitingLobby != true))
            {
                fade = 0;
                Destroy(gameObject);
                return;
            }
            if(!finishing&&Time.unscaledTime>=nextBotRefresh)
            {nextBotRefresh=Time.unscaledTime+.1f;AddBots();}
            if(arrival&&!finishing){float now=Time.unscaledTime;arrivalTime=visualArrival?now-started:arrivalTime+Mathf.Clamp(now-arrivalTick,0,.05f);arrivalTick=now;}
            float nowUnscaled=Time.unscaledTime;
            // Loading artwork can upload a cold texture. Defer it until the player has seen white.
            if(whiteFrames>=2&&pendingPreviewLobby&&!finishing&&!arrival&&!awaitingDepartureReveal)
            {
                var lobby=pendingPreviewLobby;
                pendingPreviewLobby=null;
                mapPreview=CandyMapTravelPreview.Create(transform,lobby);
                if(mapPreview!=null&&curtainMaterial)
                    curtainMaterial.SetTexture(CurtainPreview,mapPreview.Backdrop);
            }
            if (awaitingDepartureReveal)
            {
                if (RevealReady(nowUnscaled, revealRequestedAt)) Finish(true);
                else if (coverLobbyVisit && !visitTimeoutReported && nowUnscaled - revealRequestedAt >= RevealHardLimit)
                    RecoverLobbyVisit();
            }
            if(arrival&&!visualArrival&&!finishing)
            {
                if(arrivalReadyAt<0 && RevealReady(nowUnscaled,started))arrivalReadyAt=nowUnscaled;
                if(arrivalReadyAt>=0)arrivalRevealTime+=Mathf.Min(Time.unscaledDeltaTime,.05f);
                if(arrivalSettled && arrivalRevealTime>=.5f)Finish(false);
            }
            if(visualArrival&&arrival&&!finishing&&arrivalTime>=duration)Finish(false);
            // Safety net if travel never arrives; long Quest loads stay covered.
            float rescueWait=arrival?8:playMapTravel?36:20;
            if(!finishing&&!awaitingDepartureReveal&&Time.unscaledTime-started>duration+rescueWait)Finish(false);
            if(finishing)finishTime+=Mathf.Min(Time.unscaledDeltaTime,.05f);
            Render();if(finishing&&finishTime>.65f){replayQueuedArrival=true;Destroy(gameObject);}
        }
        void RecoverLobbyVisit()
        {
            visitTimeoutReported = true;
            GameEvents.RaiseEmoted(visitLobby.gameObject, "LobbyVisitRevealTimedOut");
            if ((LiveSession as ILobbyMatchVisitControls)?.VisitingLobby == true) return;

            // The match took back the view. Keep it white until its camera has drawn again.
            coverLobbyVisit = false;
            RestoreVisitCanvases();
            RevealAfterTravel();
        }

        void Render()
        {
            float elapsed=arrival?arrivalTime:Time.unscaledTime-started,p=Mathf.Clamp01(elapsed/Mathf.Max(.3f,duration));
            float end=finishing?Mathf.Clamp01(finishTime/.6f):0;
            if(finishing)fade=finishFrom*(1-Mathf.SmoothStep(0,1,end));
            else if(arrival)fade=arrivalFade*(1-Mathf.SmoothStep(0,1,arrivalRevealTime/.5f));
            else if(awaitingDepartureReveal)fade=1;
            else fade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(Mathf.Max(0,duration-.36f),duration-.11f,elapsed));
            float previewMix=0;
            if(mapPreview!=null)
            {
                previewMix = !arrival && !finishing && !awaitingDepartureReveal
                    ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.2f, 2.2f, elapsed)) *
                        (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(6.8f, 7.7f, elapsed)))
                    : 0;
                mapPreview.Render(ViewCamera, curtainMaterial, previewMix, elapsed);
            }
            float strength=finishing?1-Mathf.SmoothStep(0,1,Mathf.Clamp01(finishTime/.35f)):arrival?1:Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.12f,p));
            var session = Services.Session;
            var rider = session?.Player;
            foreach (var column in columns)
            {
                if (!column) continue;
                if (NetworkActors.Alive(rider) && column.Target == rider.transform)
                    column.SetRiderCamera(session.ActiveCamera ? session.ActiveCamera : rider.ViewCamera);
                column.Render(arrival ? -elapsed : elapsed, arrival ? 1 : p, awaitingDepartureReveal?0:strength);
            }
            if(curtain)
            {
                var color=TravelWhite;
                color.a=fade;
                curtainMaterial.SetColor(CurtainColor,color);
                curtainMaterial.SetFloat(CurtainPreviewMix, mapPreview?.Backdrop ? previewMix : 0);
                // Transparent world-space UI sorts by layer/order before material queue.
                // The travel preview's own canvas is at short.MaxValue - 7.
                int order = previewMix > 0 ? short.MaxValue - 8 : short.MaxValue;
                if (curtain.sortingOrder != order) curtain.sortingOrder = order;
                int queue=previewMix>0?4900:4999;
                if(curtainMaterial.renderQueue!=queue)curtainMaterial.renderQueue=queue;
            }
            if(coverLobbyVisit&&fade<.98f&&coveredVisitCanvases.Count>0)RestoreVisitCanvases();
            // The opaque compositor layer remains directional coverage while Unity is between renders.
            // Regular stereo rendering handles the ramp in and out.
            bool solidWhite=fade>=.999f&&previewMix<=0;
            UpdateTravelCanvases(fade>=.98f && !visualArrival);
            if (panorama && panorama.gameObject.activeSelf != solidWhite)
                panorama.gameObject.SetActive(solidWhite);
        }
        void OnGUI()
        {
            if(HeadsetView||fade<=0||curtain&&ViewCamera)return;
            GUI.depth=-10000;if(Event.current.type!=EventType.Repaint)return;
            var matrix=GUI.matrix;var color=GUI.color;
            try{GUI.matrix=Matrix4x4.identity;GUI.color=new Color(.985f,.99f,1,fade);GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);}
            finally{GUI.matrix=matrix;GUI.color=color;}
        }
        void OnDestroy()
        {
            GameEvents.Emoted-=Emoted;GameEvents.LobbyStarted-=Lobby;GameEvents.HomeStarted-=Lobby;
            RenderPipelineManager.beginCameraRendering-=ForCamera;
            RenderPipelineManager.endCameraRendering-=AfterCamera;
            if(columnMaterial)Destroy(columnMaterial);ReleaseColumnMesh();
            if(curtainMaterial)Destroy(curtainMaterial);if(curtainMesh)Destroy(curtainMesh);
            if(panoramaTexture)Destroy(panoramaTexture);
            mapPreview?.Dispose();
            RestoreTravelCanvases();
            RestoreVisitCanvases();
            if(current==this)
            {
                current=null;
                if(replayQueuedArrival&&Application.isPlaying&&queuedVisualArrival&&queuedVisualArrival.activeInHierarchy&&queuedVisualArrival==Services.Session?.Player?.gameObject)
                    ArrivalCue(queuedVisualArrival,"PlayerArrival");
            }
        }
    }
}
