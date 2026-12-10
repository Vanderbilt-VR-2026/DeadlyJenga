using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandLobby
    {
        public static IslandLobby Persistent {get;private set;}
        public bool MatchResident {get;private set;}
        public bool Retained {get;private set;}
        bool duplicate, preserveVisitOnReturn;
        internal bool PlayerAlreadyInMarina => NetworkActors.Alive(Player) && Player.gameObject.activeInHierarchy &&
            (VisitOwner || preserveVisitOnReturn || ReferenceEquals(Services.Session,this));
        readonly Dictionary<string,GameObject> visitingBots=new();
        readonly HashSet<string> seenVisitingBots=new();
        readonly List<string> departedVisitingBots=new();
        float nextVisitingBotRefresh;
        bool roundBotsReturned;

        internal void RefreshRoundReturnBots(CastlePlaySession owner)
        {
            if (!MatchResident || !owner || owner.Modes?.Frame == null) return;
            ReadResidentCandyPhase(owner);
            if (owner.Modes.Frame.phase == RoundPhase.Results)
            {
                if (!roundBotsReturned) nextVisitingBotRefresh = 0;
                roundBotsReturned = true;
                RefreshVisitingBots(owner, true);
            }
            else if (roundBotsReturned)
            {
                roundBotsReturned = false;
                ClearVisitingBots();
            }
        }

        void RefreshVisitingBots(CastlePlaySession owner, bool results = false)
        {
            if(Time.unscaledTime<nextVisitingBotRefresh)return;
            nextVisitingBotRefresh=Time.unscaledTime+(results ? .2f : 1f);
            var frame=owner?.Modes?.Frame;
            if(frame==null)return;
            if(lobbyBots==null)CreateLobbyPopulation();
            if(lobbyBots==null)return;
            lobbyBots.Running=true;
            seenVisitingBots.Clear();
            int newBots = 0;
            foreach(var row in frame.players)
            {
                if (!row.bot || !results && (row.alive || row.dying || row.role != "spectator")) continue;
                var source = owner.Modes.FindActor(row.id)?.gameObject;
                if (source && source.GetComponent<IEnemyActor>()?.IsEnemy == true) continue;
                if (!seenVisitingBots.Add(row.id)) continue;
                if ((!visitingBots.TryGetValue(row.id, out var existing) || !existing) && (!results || newBots < 4))
                {
                    var root=lobbyBots.SpawnOne();
                    if(!root)continue;
                    newBots++;
                    root.name=row.name;
                    if(source && source.GetComponent<IAvatarAppearance>() is { } actorAppearance &&
                        root.GetComponent<IAvatarAppearance>() is { } appearance)
                        appearance.ApplyAppearance(actorAppearance.Appearance);
                    foreach(var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if(component is INetworkActor actor)NetworkActors.Local.Remove(actor);
                        if(component is IMovementState mover)Tracked.Movers.Remove(mover);
                    }
                    root.GetComponent<IModeActor>()?.SetIdentity("lobby-bot-"+row.id,row.name,-1,row.color);
                    visitingBots[row.id]=root;
                }
                if(!results && seenVisitingBots.Count>=8)break;
            }
            departedVisitingBots.Clear();
            foreach(var pair in visitingBots)
                if(!seenVisitingBots.Contains(pair.Key))departedVisitingBots.Add(pair.Key);
            foreach(var id in departedVisitingBots)
            {
                if(visitingBots[id])Destroy(visitingBots[id]);
                visitingBots.Remove(id);
            }
        }
        void ClearVisitingBots()
        {
            nextVisitingBotRefresh=0;
            if(visitingBots.Count==0)return;
            if(lobbyBots!=null){lobbyBots.Running=false;lobbyBots.Clear();}
            visitingBots.Clear();
        }
        void OnEnable()
        {
            GameEvents.HomeStarted += HomeOpened;
            GameEvents.RoundStarted += RestockCandy;
        }
        void OnDisable()
        {
            GameEvents.HomeStarted -= HomeOpened;
            GameEvents.RoundStarted -= RestockCandy;
        }
        void HomeOpened(GameObject home){if(Persistent==this)ParkForMatch();}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetResidence(){Persistent=null;Current=null;}
        void Start()
        {
            if (duplicate) return;
            RetainRoots();
            // Animals keep world-space movement targets, so spawn after moving the retained lobby.
            PopulateLobbyWildlife();
        }
        void RetainRoots()
        {
            if(Retained||duplicate)return;
            var scene=gameObject.scene;
            foreach(var root in scene.GetRootGameObjects())if(root!=gameObject)root.transform.SetParent(transform,true);
            DontDestroyOnLoad(gameObject);
            transform.position+=new Vector3(1000,0,1000);
            Retained=true;
            if(MatchResident)GameEvents.RaiseEmoted(gameObject,"LobbyParked");
        }
        internal void ParkForMatch()
        {
            if(duplicate)return;
            RetainRoots();
            if(MatchResident&&!VisitOwner)return;
            preserveVisitOnReturn=false;
            networkTestBotsConnection=-1;
            CancelDeparture();MatchResident=true;VisitOwner=null;
            if(Current==this)Current=null;
            if(lobbyBots!=null){lobbyBots.AutoFill=false;lobbyBots.Running=false;lobbyBots.Clear();}
            if(lobbyHands!=null){lobbyHands.Running=false;lobbyHands.Clear();}
            ClearPeers();
            if(Voice){Voice.ResetLobbyAudio();Voice.enabled=false;}
            SetPlayerPresent(false);
            GameEvents.RaiseEmoted(gameObject,"LobbyParked");
        }
        void SetPlayerPresent(bool present)
        {
            if(!NetworkActors.Alive(Player))return;
            if(!present)Player.InputSuspended=true;
            Player.gameObject.SetActive(present);
            if(Player.ViewCamera)Player.ViewCamera.enabled=present;
            foreach(var listener in Player.gameObject.GetComponentsInChildren<AudioListener>(true))listener.enabled=present;
        }
        internal bool BeginMatchVisit(CastlePlaySession owner)
        {
            if(!owner||VisitOwner&&VisitOwner!=owner)return false;
            ParkForMatch();VisitOwner=owner;
            SetPlayerPresent(true);
            foreach(var component in Player.gameObject.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if(component is INetworkActor actor)NetworkActors.Local.Remove(actor);
                if(component is IMovementState mover)Tracked.Movers.Remove(mover);
            }
            var identity=owner.Player.gameObject.GetComponent<IModeActor>();
            if(identity!=null)Player.gameObject.GetComponent<IModeActor>()?.SetIdentity("lobby-visitor",identity.DisplayName,-1,identity.Color);
            if (owner.EliminatedLobbySpectator)
            {
                var transport=owner.GetComponent<CastleFusionSession>();
                int slot=transport?transport.LocalVisitorSpawnSlot:UsesMarinaSpawns?3:2;
                if (TryMarinaSpawnPose(slot,out var pose,out _,Player.gameObject)!=MarinaSpawnResult.Accepted)
                    pose=new CastleLanProtocol.Pose(SafeSpawnPoint(),Quaternion.identity);
                var tv=transform.TransformPoint(UsesMarinaSpawns?new Vector3(5.48f,1.86f,7.35f):new Vector3(-4.8f,.12f,-4.7f));
                var towards=Vector3.ProjectOnPlane(tv-pose.position,Vector3.up);
                Player.Place(pose.position,towards.sqrMagnitude>.01f?Quaternion.LookRotation(towards):pose.rotation);
            }
            else if(Player.transform.position.y<-.9f||(Player.transform.position-Center).sqrMagnitude>900)PlaceLocalLobbyArrival();
            SetupHint="The match is still running. Return whenever you are ready.";
            HostHint=JoinHint="Match in progress.";
            GameEvents.RaiseEmoted(gameObject,"LobbyVisitOpened");
            SetMenu(false);return true;
        }
        internal void EndMatchVisit(CastlePlaySession owner, bool returningWithRoom = false)
        {
            if(VisitOwner!=owner)return;
            preserveVisitOnReturn=returningWithRoom&&PlayerAlreadyInMarina;
            VisitOwner=null;
            if(!preserveVisitOnReturn)ClearPeers();
            if(!roundBotsReturned)ClearVisitingBots();
            if(!preserveVisitOnReturn)
            {
                SetPlayerPresent(false);
                GameEvents.RaiseEmoted(gameObject,"LobbyParked");
            }
        }
        internal void ResumeAfterMatch()
        {
            bool retainPlayer=PlayerAlreadyInMarina;
            preserveVisitOnReturn=false;
            MatchResident=false;VisitOwner=null;roundBotsReturned=false;ClearVisitingBots();departing=false;
            Current=this;Services.Session=this;Services.World=this;
            Room.ResumeLobbyConnection(retainPlayer);
            if (Room.Connected)
            {
                var remaining=new HashSet<string>();
                foreach(var peer in Room.Runner.ActivePlayers)remaining.Add(peer.ToString());
                foreach(var id in new List<string>(peers.Keys))
                    if(!remaining.Contains(id))RemovePeer(id);
            }
            SetPlayerPresent(true);
            if(lobbyBots==null)CreateLobbyPopulation();
            if(Voice)Voice.enabled=true;
            else if(DeadlyJenga.CastleSocial.SocialWorld.AiVoicesEnabled){Voice=gameObject.AddComponent<DeadlyJenga.CastleSocial.SocialWorld>();Voice.Initialize(this);}
            if (retainPlayer)
            {
                foreach (var component in Player.gameObject.GetComponentsInChildren<MonoBehaviour>())
                {
                    if (!component.isActiveAndEnabled) continue;
                    if (component is INetworkActor actor && !NetworkActors.Local.Contains(actor)) NetworkActors.Local.Add(actor);
                    if (component is IMovementState mover && !Tracked.Movers.Contains(mover)) Tracked.Movers.Add(mover);
                }
                KeepCurrentMarinaArrival();
            }
            else PlaceLocalLobbyArrival(returning:true);
            refreshInputOnReturn=true;
            PopulateLobbyWildlife();
            GameEvents.RaiseEmoted(gameObject,"LobbyResumed");
            UpdateControls();SetMenu(false);
        }
        void CreateLobbyPopulation()
        {
            BotSystems.Create(gameObject,new BotSetup{player=Player,survivorPrefab=catalog.survivorPrefab,isPlayingHand=()=>false},out lobbyBots,out lobbyHands);
        }
    }
}
