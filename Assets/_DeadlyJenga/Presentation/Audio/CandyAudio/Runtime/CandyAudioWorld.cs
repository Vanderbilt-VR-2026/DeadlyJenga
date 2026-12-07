using UnityEngine;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.CandyArt;
using UnityEngine.InputSystem;

namespace DeadlyJenga.CandyAudio
{
    // Scene discovery and ambience coordinator; observes the current demo only.
    public sealed class CandyAudioWorld : MonoBehaviour
    {
        public static CandyAudioWorld Instance {get;private set;}
        public float WaterHeight {get;private set;}=-.12f;
        public bool musicEnabled=true;
        CandyAudioBank ownedBank;
        DeadlyJenga.Polar.NeedlefrostArt polarMap;
        bool underIce;
        Transform brigHull;
        float nextGust, ropeAt;
        ISessionInfo countdownSession;
        int countdownKind, countdownSecond = int.MaxValue;
#if UNITY_EDITOR
        CandyWalledAudioBubble walledBubble;
        public static bool NearWalledCollisionListenerForDiagnostics { get; set; }
        public string WalledAudioBubbleDiagnostics => walledBubble?.Report ?? "unavailable";
        public bool WalledAudioBubbleReady => walledBubble is { Scans: > 0 } && walledBubble.ScannedBodies == (Services.World?.Blocks.Count ?? 0);
        public int WalledAudioBubbleAttached => walledBubble?.Attached ?? 0;
        public bool WalledAudioBubbleIsNear => walledBubble?.IsNear == true;
        void UpdateWalledAudioBubble(CandyAudioEngine engine)
        {
            if (walledBubble == null && !NearWalledCollisionListenerForDiagnostics) return;
            var map = Services.World;
            bool walled = map != null && MatchChoices.MapId == "mode-walled-castle";
            if (walledBubble != null && (!walled || !ReferenceEquals(map, walledBubble.Map)))
            {
                walledBubble.Dispose();
                walledBubble = null;
            }
            if (walled && NearWalledCollisionListenerForDiagnostics)
                walledBubble ??= new CandyWalledAudioBubble(map);
            walledBubble?.Update(engine, Services.Session, NearWalledCollisionListenerForDiagnostics);
        }
#endif
        public bool PolarActive => polarMap && polarMap.isActiveAndEnabled;
        public float PolarSeaHeight => polarMap.transform.TransformPoint(Vector3.up*.08f).y;
        ISessionInfo session;CandyOceanSurface ocean;float scanAt,windAt,exposure=1,tension;
        readonly System.Collections.Generic.Dictionary<Vector3Int,float> leanCells=new System.Collections.Generic.Dictionary<Vector3Int,float>();
        readonly System.Collections.Generic.Dictionary<Vector3Int,float> splashCells=new System.Collections.Generic.Dictionary<Vector3Int,float>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]static void ResetStatics()
        {
            Instance=null;
#if UNITY_EDITOR
            NearWalledCollisionListenerForDiagnostics = false;
#endif
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if(Instance)return;
            var go=new GameObject("Candy Audio — presentation only");DontDestroyOnLoad(go);
            var engine=go.AddComponent<CandyAudioEngine>();var bank=Resources.Load<CandyAudioBank>("CandyAudio/Default");var copy=bank?Instantiate(bank):null;engine.Configure(copy);go.AddComponent<CandyAudioWorld>().ownedBank=copy;go.AddComponent<CandyAudioStudio>();
        }
        void Awake(){Instance=this;}
        public static bool Near(Vector3 p,float range=80)
        {var e=CandyAudioEngine.Instance;return e&&e.Hears(p,range);}
        void UpdateCountdown(ISessionInfo active)
        {
            int kind = 0;
            float time = 0;
            var frame = MatchRuntime.Current?.Frame;
            var experience = active as IGameExperienceControls;
            bool visiting = (active as ILobbyMatchVisitControls)?.VisitingLobby == true;
            if (active != null && !visiting)
            {
                if (active is not ILobbyControls && frame?.phase == RoundPhase.Countdown)
                {
                    kind = 1;
                    time = frame.remaining;
                }
                else if (active is ILobbyControls && experience?.GamePhase == RoomGamePhase.Selected)
                {
                    kind = 2;
                    time = experience.CountdownSeconds;
                }
                else if (active is not ILobbyControls && frame?.phase == RoundPhase.Results &&
                    experience?.GamePhase == RoomGamePhase.Results)
                {
                    kind = 3;
                    time = experience.CountdownSeconds;
                }
                else if (active is ILobbyControls lobby && lobby.StartPending &&
                    lobby.SetupHint != null && lobby.SetupHint.StartsWith("MATCH STARTING IN ", System.StringComparison.Ordinal) &&
                    int.TryParse(lobby.SetupHint.Substring(18).TrimEnd('.'), out int legacySeconds))
                {
                    kind = 4;
                    time = legacySeconds;
                }
            }

            if (!ReferenceEquals(active, countdownSession) || kind != countdownKind)
            {
                countdownSession = active;
                countdownKind = kind;
                countdownSecond = int.MaxValue;
            }
            int second = Mathf.CeilToInt(time);
            if (kind == 0 || second > 5 || second < 1 || second >= countdownSecond) return;
            countdownSecond = second;
            CandySoundSuite.Local(second == 1 ? CandySound.MatchCountdownStart : CandySound.MatchCountdownTick);
        }

        void Update()
        {
            var engine=CandyAudioEngine.Instance;
#if UNITY_EDITOR
            UpdateWalledAudioBubble(engine);
#endif
            if(!engine||!engine.bank)return;
            UpdateCountdown(Services.Session);
            if(Time.time>=scanAt)
            {
                scanAt=Time.time+.75f;
                session=Services.Session;var map=Services.World;
                polarMap=map is Component mapRoot && mapRoot ? mapRoot.GetComponent<DeadlyJenga.Polar.NeedlefrostArt>() : null;
                if (PolarActive && !brigHull)
                {
                    brigHull=polarMap.transform.Find("Generated Castle Blocks/Ship hull • sea ice");
                    nextGust=Time.time+3;
                    ropeAt=0;
                }
                underIce=polarMap && engine.Listener && map.IsSheltered(engine.Listener.position);
                if(!ocean)ocean=FindFirstObjectByType<CandyOceanSurface>();
                if(ocean)WaterHeight=ocean.transform.position.y;
                if(session==null||map==null)return;
                if (MatchChoices.MapId == "mode-tycoon" && map is ISyncedWorld park && park.Root &&
                    !park.Root.TryGetComponent<WaterparkSoundscape>(out _))
                    park.Root.gameObject.AddComponent<WaterparkSoundscape>();
#if UNITY_EDITOR
                bool sampleWithoutContact = CandyBlockAudio.SkipWalledCollisionListenerForDiagnostics &&
                    MatchChoices.MapId == "mode-walled-castle";
#endif
                foreach (var body in map.Blocks)
                {
                    if (!body) continue;
                    if (body.TryGetComponent<CandyBlockAudioPose>(out var existingPose))
                    {
#if UNITY_EDITOR
                        if (walledBubble != null && existingPose is not CandyBlockAudio)
                            walledBubble.Add(body.transform, existingPose);
#endif
                        continue;
                    }
#if UNITY_EDITOR
                    if (sampleWithoutContact || walledBubble != null)
                    {
                        var pose = body.gameObject.AddComponent<CandyBlockAudioPose>();
                        walledBubble?.Add(body.transform, pose);
                        continue;
                    }
#endif
                    body.gameObject.AddComponent<CandyBlockAudio>();
                }
                for(int i=0;i<Tracked.Movers.Count;i++)if(Tracked.Movers[i] is Component mover&&mover&&!mover.TryGetComponent<CandyPlayerAudio>(out _))mover.gameObject.AddComponent<CandyPlayerAudio>();
                for(int i=0;i<Tracked.Flyers.Count;i++)if(Tracked.Flyers[i] is Component flyer&&flyer&&!flyer.TryGetComponent<CandyHandAudio>(out _))flyer.gameObject.AddComponent<CandyHandAudio>();
                if(leanCells.Count>128)leanCells.Clear();if(splashCells.Count>128)splashCells.Clear();
            }
            if(session==null||!engine.Listener)return;
            // Desktop demo menu feedback. Future world-space buttons call the
            // public Play(UiClick, ..., local:true) API on their actual activation.
            if(session.MenuOpen&&Mouse.current!=null&&Mouse.current.leftButton.wasPressedThisFrame)
                engine.Play(CandySound.UiClick,engine.Listener.position,.4f,GetInstanceID(),1,true);
            if(Time.time>=windAt)
            {
                windAt=Time.time+.55f;int blocked=0;var p=engine.Listener.position;
                const int mask=~((1<<Layers.Survivor)|(1<<Layers.Block));
                for(int i=0;i<4;i++)if(Physics.Raycast(p,Quaternion.Euler(0,i*90,0)*Vector3.forward,3.5f,mask,QueryTriggerInteraction.Ignore))blocked++;
                if(Physics.Raycast(p,Vector3.up,4,mask,QueryTriggerInteraction.Ignore))blocked++;
                exposure=1-blocked/5f;
            }
            bool waterpark = MatchChoices.MapId == "mode-tycoon" && Services.World != null;
            if (PolarActive)
            {
                IceCastleAmbience.Mix(engine, polarMap.transform, underIce);
                ShipSounds(engine);
            }
            else if (!GingerbreadSoundscape.Active && !EgyptianCowboySoundscape.Active)
            {
                float height = Mathf.Max(0, engine.Listener.position.y - WaterHeight);
                if (!CalderaSoundscape.Active)
                    engine.Loop(CandySound.BeachWind, engine.Listener, Mathf.Lerp(.12f, .7f, exposure) * Mathf.Lerp(.7f, 1, Mathf.Clamp01(height / 35)), true, 1, 1 - exposure);
                // Twin Caldera has a lava sea with its own soundscape, so no ocean surf there.
                float surf = (CalderaSoundscape.Active || ExtinctionSoundscape.Active) ? 0 : Mathf.Lerp(.65f, .16f, Mathf.Clamp01(height / 45));
                var coast = waterpark ? CandySound.WaterparkCoast : CandySound.Surf;
                engine.Loop(coast, engine.Listener, surf, true, 1, (1 - exposure) * .6f);
            }
            if (musicEnabled && !CalderaSoundscape.HasScore && !CandyHomeMusic.Active && !CandyLobbyMusic.Active)
            {
                float intensity = Mathf.Lerp(1, .78f, tension);
                if (PolarActive)
                {
                    var score = IceCastleAmbience.Score;
                    if (engine.TryGetCue(score.sound, out var authored)) score = authored;
                    engine.LoopCue(score, polarMap.transform, intensity, local: true, startAtBeginning: true);
                }
                else if (EgyptianCowboySoundscape.Active)
                    EgyptianCowboySoundscape.PlayScore(engine, intensity);
                else
                    engine.Loop(MapMusic(engine), transform, intensity, true);
            }
            tension=Mathf.MoveTowards(tension,0,Time.deltaTime*.1f);
        }
        // The current map's match music (also the lobby live-map bed, Q111).
        internal static CandySound MapMusic(CandyAudioEngine engine)
        {
            bool waterpark = MatchChoices.MapId == "mode-tycoon" && Services.World != null;
            return ExtinctionSoundscape.Active ? CandySound.LastLightOverTheBasin
                : MatchChoices.MapId == "mode-gingerbread-kingdom" ? CandySound.GingerbreadMusic
                : MatchRuntime.Current != null && MatchChoices.MapId == "block-spires" ? CandySound.PileupMusic
                : MatchRuntime.Current != null && MatchChoices.MapId == "tidal-circuit" ? CandySound.ObstacleCircuitMusic
                : MatchRuntime.Current != null && MatchChoices.MapId == "castle" ? CandySound.CargoMusic
                : MatchRuntime.Current != null && MatchChoices.MapId == "mode-walled-castle" ? CandySound.WalledCastleMusic
                : waterpark && engine.TryGetCue(CandySound.WaterparkMusic, out _)
                    ? CandySound.WaterparkMusic : CandySound.Music;
        }
        public void Lean(Vector3 position,float amount)
        {
            var cell=Vector3Int.FloorToInt(position/12);
            if(leanCells.TryGetValue(cell,out float until)&&Time.time<until)return;
            leanCells[cell]=Time.time+3;tension=Mathf.Max(tension,amount);
            CandyAudioEngine.Instance.Play(CandySound.StructureLean,position,Mathf.Lerp(.4f,1,amount),cell.GetHashCode(),Mathf.Lerp(1.1f,.8f,amount));
        }
        void ShipSounds(CandyAudioEngine engine)
        {
            if (!brigHull || !brigHull.gameObject.activeInHierarchy) return;
            // Imported ship geometry is expressed in hull-local metres.
            if (Time.time >= nextGust)
            {
                nextGust=Time.time+Random.Range(14f,27f);
                engine.PlayCue(IceCastleAmbience.DescribeAction(IceCastleAmbience.Action.Sail),
                    brigHull.TransformPoint(new Vector3(-96,15.19f,-27.98f)),.84f,brigHull.GetInstanceID());
                ropeAt=Time.time+Random.Range(2.9f,4.6f);
            }
            if (ropeAt>0 && Time.time>=ropeAt)
            {
                ropeAt=0;
                engine.PlayCue(IceCastleAmbience.DescribeAction(IceCastleAmbience.Action.Rope),
                    brigHull.TransformPoint(new Vector3(-78.4f,15.84f,-30.49f)),.74f,brigHull.GetInstanceID());
            }
        }

        public void Splash(Vector3 position,float strength,int owner,bool player=false,bool polarSlab=false)
        {
            position.y=polarSlab && PolarActive ? PolarSeaHeight : WaterHeight;var cell=Vector3Int.FloorToInt(position/5);
            if(!player&&splashCells.TryGetValue(cell,out float until)&&Time.time<until)return;
            splashCells[cell]=Time.time+.13f;
            if (polarSlab && PolarActive)
            {
                CandyAudioEngine.Instance.PlayCue(IceCastleAmbience.DescribeAction(IceCastleAmbience.Action.Slab),position,strength,owner);
                return;
            }
            CandyAudioEngine.Instance.Play(player?CandySound.PlayerSplash:CandySound.BlockSplash,position,strength,owner,Mathf.Lerp(1.15f,.8f,strength));
        }
        void OnDestroy()
        {
#if UNITY_EDITOR
            walledBubble?.Dispose();
#endif
            if(Instance==this)Instance=null;if(ownedBank)Destroy(ownedBank);
        }
    }
}
