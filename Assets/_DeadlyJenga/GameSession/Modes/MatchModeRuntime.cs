using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    [DefaultExecutionOrder(250)]
    public sealed partial class MatchModeRuntime : MonoBehaviour, IMatchRuntime, IActorSinkState, IModeActorRuleReader, IBotObjectives, IBotObjectiveExecution, IMysteryControls, IMatchReviewControls
    {
        CastlePlaySession session;
        ModeSimulation simulation;
        readonly Dictionary<string,IModeActor> actors=new Dictionary<string,IModeActor>(StringComparer.Ordinal);
        readonly Dictionary<GameObject,string> actorIds=new Dictionary<GameObject,string>();
        readonly Dictionary<Rigidbody,int> blockIds=new Dictionary<Rigidbody,int>();
        readonly Dictionary<string,float> sinkStarted=new Dictionary<string,float>();
        readonly Dictionary<string,float> transitionUntil=new Dictionary<string,float>();
        readonly Dictionary<string,EliminationOutcome> delayedOutcomes=new Dictionary<string,EliminationOutcome>();
        readonly Dictionary<string, ActorRuleCache> ruleCache = new Dictionary<string, ActorRuleCache>();
        readonly ModeRules observedRulesScratch = new ModeRules();
        static readonly ModeActorRuleView lobbyObservedRules = new ModeActorRuleView(new ModeRules
        { teamCount = 1, island = IslandRule.Walkable, deathEnabled = false });

        struct ActorRuleCache
        {
            public ModeRules mutableRules;
            public ModeActorRuleView observed;
            public UnobservedRuleValues observedBase;
            public GameObject actor;
            public bool authority, hasObserved;
        }
        // These fields are not overridden per actor. Freeze their shallow values at the first observer read
        // so a later public caller receives the same complete snapshot even if the source is edited in place.
        readonly struct UnobservedRuleValues
        {
            readonly SpawnRule spawn;
            readonly ScoreMetric metric;
            readonly int tickets;
            readonly int flagTarget;
            readonly bool defaultDagger;
            readonly bool blockDestruction;
            readonly bool sameHumanTeam;
            readonly bool friendlyFire;
            readonly bool flagWinByTwo;
            readonly bool starterInfected;
            readonly float hillInterval;
            readonly float hillRadius;
            readonly float claimSeconds;
            readonly float reclaimSeconds;
            readonly float claimDecaySeconds;
            readonly float pointsPerBlockSecond;
            readonly float handPowerSeconds;
            readonly float roundSeconds;
            readonly float countdownSeconds;
            readonly float victorySeconds;
            readonly float sinkSpeed;
            readonly string environmentSkin;
            readonly bool automaticDisasters;
            readonly float disasterMinInterval;
            readonly float disasterMaxInterval;
            readonly float disasterLateInterval;
            readonly float disasterWarningSeconds;
            readonly int maxConcurrentDisasters;
            readonly float lanternTarget;
            readonly float lanternHoldSeconds;
            readonly float lanternIdleSeconds;
            readonly float gongInterval;
            readonly float gongSeconds;
            readonly MysterySettings mystery;

            public UnobservedRuleValues(ModeRules source)
            {
                spawn = source.spawn;
                metric = source.metric;
                tickets = source.tickets;
                flagTarget = source.flagTarget;
                defaultDagger = source.defaultDagger;
                blockDestruction = source.blockDestruction;
                sameHumanTeam = source.sameHumanTeam;
                friendlyFire = source.friendlyFire;
                flagWinByTwo = source.flagWinByTwo;
                starterInfected = source.starterInfected;
                hillInterval = source.hillInterval;
                hillRadius = source.hillRadius;
                claimSeconds = source.claimSeconds;
                reclaimSeconds = source.reclaimSeconds;
                claimDecaySeconds = source.claimDecaySeconds;
                pointsPerBlockSecond = source.pointsPerBlockSecond;
                handPowerSeconds = source.handPowerSeconds;
                roundSeconds = source.roundSeconds;
                countdownSeconds = source.countdownSeconds;
                victorySeconds = source.victorySeconds;
                sinkSpeed = source.sinkSpeed;
                environmentSkin = source.environmentSkin;
                automaticDisasters = source.automaticDisasters;
                disasterMinInterval = source.disasterMinInterval;
                disasterMaxInterval = source.disasterMaxInterval;
                disasterLateInterval = source.disasterLateInterval;
                disasterWarningSeconds = source.disasterWarningSeconds;
                maxConcurrentDisasters = source.maxConcurrentDisasters;
                lanternTarget = source.lanternTarget;
                lanternHoldSeconds = source.lanternHoldSeconds;
                lanternIdleSeconds = source.lanternIdleSeconds;
                gongInterval = source.gongInterval;
                gongSeconds = source.gongSeconds;
                mystery = source.mystery;
            }

            public void CopyValuesTo(ModeRules target)
            {
                target.spawn = spawn;
                target.metric = metric;
                target.tickets = tickets;
                target.flagTarget = flagTarget;
                target.defaultDagger = defaultDagger;
                target.blockDestruction = blockDestruction;
                target.sameHumanTeam = sameHumanTeam;
                target.friendlyFire = friendlyFire;
                target.flagWinByTwo = flagWinByTwo;
                target.starterInfected = starterInfected;
                target.hillInterval = hillInterval;
                target.hillRadius = hillRadius;
                target.claimSeconds = claimSeconds;
                target.reclaimSeconds = reclaimSeconds;
                target.claimDecaySeconds = claimDecaySeconds;
                target.pointsPerBlockSecond = pointsPerBlockSecond;
                target.handPowerSeconds = handPowerSeconds;
                target.roundSeconds = roundSeconds;
                target.countdownSeconds = countdownSeconds;
                target.victorySeconds = victorySeconds;
                target.sinkSpeed = sinkSpeed;
                target.environmentSkin = environmentSkin;
                target.automaticDisasters = automaticDisasters;
                target.disasterMinInterval = disasterMinInterval;
                target.disasterMaxInterval = disasterMaxInterval;
                target.disasterLateInterval = disasterLateInterval;
                target.disasterWarningSeconds = disasterWarningSeconds;
                target.maxConcurrentDisasters = maxConcurrentDisasters;
                target.lanternTarget = lanternTarget;
                target.lanternHoldSeconds = lanternHoldSeconds;
                target.lanternIdleSeconds = lanternIdleSeconds;
                target.gongInterval = gongInterval;
                target.gongSeconds = gongSeconds;
                target.mystery = mystery;
            }
        }

        SessionStats stats;
        RoundStatAnalyzer analyzer;
        MatchFrame frame=new MatchFrame();
        float nextSample,nextHill;
        int lastBlocks=-1;
        bool wasAuthority;
        readonly HashSet<string> connectedHumans=new HashSet<string>();
        readonly HashSet<GameObject> localBotRoots=new HashSet<GameObject>();
        readonly Dictionary<string,float> pendingBotHealth=new Dictionary<string,float>();
        readonly Dictionary<string,float> pendingSpawns=new Dictionary<string,float>();
        public ModeRules Rules => Authority ? simulation?.Rules ?? frame.rules : frame.rules;
        public MatchFrame Frame => frame;
        public string LocalActorId => session&&session.Network?session.Network.LocalParticipantId:"local";
        public bool Authority => session&&session.HasWorldAuthority;
        public PostGameReport LatestReport {get;private set;}
        public SessionStatsSnapshot LatestStats {get;private set;}
        public event Action<string,EliminationOutcome> RemoteEliminated;
        public event Action<string,Vector3,float> RemoteImpact;
        public event Action<string> CommandRequested;
        public Camera OverrideCamera { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void RegisterDefaults()=>ModeDefaults.Create=mode=>MatchSetup.DefaultModeRules(mode,MatchSetup.SelectedMap);

        public void Initialize(CastlePlaySession owner)=>Initialize(owner,false);
        public void Initialize(CastlePlaySession owner,bool deferInitialStart)
        {
            session=owner;MatchRuntime.Current=this;InitializeEnemyActions();
            BotObjectives.Current=this;
            if(session.Network)session.Network.ParticipantLeft+=OnParticipantConnectionLeft;
            wasAuthority=Authority;
            var initial=MatchSetup.DefaultModeRules(ParseMode(MatchSetup.ModeId),MatchSetup.SelectedMap);
            var lobby=IslandRoomConnection.Instance;
            if(MatchSetup.FromLobby&&lobby&&lobby.Setup.rules.mode==initial.mode)initial=lobby.Setup.rules;
            initial.sameHumanTeam=MatchChoices.SameHumanTeam;
            simulation=new ModeSimulation(initial);
            simulation.Eliminated+=OnEliminated;
            simulation.DeathRecorded+=OnCombatDeath;
            GameEvents.Damaged+=OnOtherDamage;
            GameEvents.HazardStarted+=OnAutomaticPhysicsChanged;
            GameEvents.HazardEnded+=OnAutomaticPhysicsChanged;
            simulation.PhaseChanged+=OnPhase;
            simulation.OwnershipChanged+=OnOwnership;
            simulation.PowerFinished+=OnPowerFinished;
            ConfigureStatCollectors();
            RefreshBlocks();SampleActors();
            simulation.Hill=HighestSupport();
            if(Authority){if(!deferInitialStart){simulation.StartRound();SetFlagHomes();foreach(var p in simulation.Participants)if(p.frame.alive&&p.frame.role!="spectator")Respawn(p.frame.id,p.frame.role);}frame=simulation.Snapshot();PublishEnemyActions();PublishEquipment();}
            lateBotSpawnsArmed=true;
        }
        public static GameModeKind ParseMode(string id)
        {
            switch((id??"").ToLowerInvariant())
            {
                case "survival":case "classic":return GameModeKind.Survival;
                case "kingofthehill":case "king-of-hill":case "hill":return GameModeKind.KingOfHill;
                case "blockcontrol":case "red-blue":case "teams":return GameModeKind.BlockControl;
                case "captureflag":case "capture-the-flag":case "ctf":return GameModeKind.CaptureFlag;
                case "infection":return GameModeKind.Infection;
                case "vip":return GameModeKind.Vip;
                case "teamtickets":case "last-team-standing":return GameModeKind.TeamTickets;
                case "mystery":case "murder-mystery":return GameModeKind.MurderMystery;
                case "ninja":case "shadow-lantern":return GameModeKind.Ninja;
                default:return GameModeKind.Demo;
            }
        }
        void OnDestroy()
        {
            ClearPreloadedHazard();
            GameEvents.Damaged-=OnOtherDamage;
            GameEvents.HazardStarted-=OnAutomaticPhysicsChanged;
            GameEvents.HazardEnded-=OnAutomaticPhysicsChanged;
            ResetObjectiveDirector("Session destroyed");
            ClearPickupTargets();ClearDemoCameras();ClearEnemyActions();equipmentAnnouncements.Clear();
            ClearMysteryBodies();
            if(ReferenceEquals(MatchRuntime.Current,this))MatchRuntime.Current=null;
            if(ReferenceEquals(BotObjectives.Current,this))BotObjectives.Current=null;
            if(session&&session.Network)session.Network.ParticipantLeft-=OnParticipantConnectionLeft;
            if(simulation!=null){simulation.Eliminated-=OnEliminated;simulation.DeathRecorded-=OnCombatDeath;simulation.PhaseChanged-=OnPhase;simulation.OwnershipChanged-=OnOwnership;simulation.PowerFinished-=OnPowerFinished;}
        }
        public IModeActor FindActor(string id)=>id!=null&&actors.TryGetValue(id,out var actor)&&NetworkActors.Alive(actor)?actor:null;
        public Transform FindParticipantRoot(string id)
        {
            if(string.IsNullOrEmpty(id)||session==null)return null;
            if(id==LocalActorId)return session.PlayingHand?session.Hand?.transform:session.Player?.transform;
            var actor=FindActor(id);if(actor!=null&&localBotRoots.Contains(actor.gameObject))return actor.transform;
            var remote=session.Network?session.Network.ParticipantTransform(id):null;
            return remote?remote:actor?.transform;
        }
        public void RegisterRemote(string id,GameObject root)
        {
            if(!root||string.IsNullOrEmpty(id))return;
            var actor=root.GetComponentInChildren<IModeActor>(true);if(actor==null)return;
            Register(id,actor,false);
        }
        public void UnregisterRemote(string id){if(actors.TryGetValue(id,out var a)){if(NetworkActors.Alive(a)){if(Authority)DropEquipment(id,a.transform.position);actorIds.Remove(a.gameObject);}actors.Remove(id);}simulation?.Remove(id);}
        void Register(string id,IModeActor actor,bool local)
        {
            if(string.IsNullOrEmpty(id)||!NetworkActors.Alive(actor))return;
            var pendingExperience=RoomGameExperience.ForManagedMatch(session);
            if(Authority&&pendingExperience&&!pendingExperience.ParticipationMappingReady)return;
            if(actorIds.TryGetValue(actor.gameObject,out var previousId)&&previousId!=id){mystery?.Rekey(previousId,id);actors.Remove(previousId);simulation?.Remove(previousId);}
            actors[id]=actor;actorIds[actor.gameObject]=id;
            if(!Authority)return;
            bool fresh=simulation.Find(id)==null;
            var identity=!actor.IsBot&&MatchSetup.FromLobby&&IslandRoomConnection.Instance?IslandRoomConnection.Instance.IdentityFor(id):null;
            bool enemy = actor.gameObject.TryGetComponent<IEnemyActor>(out var enemyActor) && enemyActor.IsEnemy;
            var experience=RoomGameExperience.ForManagedMatch(session);
            bool deferred=experience&&!enemy&&!actor.IsBot&&!experience.IsLaunchedActor(id);
            var p=enemy?simulation.RegisterEnemy(id,new Color(.035f,.045f,.065f)):simulation.Register(id,identity?.color??(actor.IsBot&&fresh?NextBotColor():actor.Color),actor.IsBot,local,deferred);
            if(!deferred&&!enemy&&p!=null&&p.frame.alive&&MysteryActive&&mystery.Role(id)==MysteryRole.Random)mystery.RegisterLate(id);
            if(fresh&&identity!=null)simulation.PreserveIdentity(id,identity.noun);
            if(p!=null)actor.SetIdentity(id,p.frame.name,p.frame.team,p.frame.color);
            if(!deferred&&fresh&&!local&&!actor.IsBot&&p!=null&&!p.frame.dying&&p.frame.role=="survivor")pendingSpawns[id]=Time.time+.3f;
            // Central-tower maps (Cargo) keep the bot fill's own placement for late bots; arena-wide
            // structures and layouts that lift starts onto the blocks (Walled Castle) use the mode spawn.
            if(lateBotSpawnsArmed&&fresh&&!local&&!enemy&&actor.IsBot&&p!=null&&p.frame.alive&&p.frame.role=="survivor"&&
                Services.World!=null&&(StructureSpansArena(Services.World)||AuthoredLayout() is { topSpawns:true }))lateBotSpawns[id]=Time.time+.1f;
        }
        void Update()
        {
            if(session==null||simulation==null)return;
            var pendingExperience=RoomGameExperience.ForManagedMatch(session);
            if(Authority&&pendingExperience&&!pendingExperience.ParticipationMappingReady)return;
            if(!Authority&&wasAuthority){ResetObjectiveDirector("Authority lost");ResetBlaster();}
            if(Authority&&!wasAuthority)RestoreAuthorityState(frame);
            wasAuthority=Authority;
            if(Authority)ConstrainManagedParticipation();
            if(supportCursor>=0)RefreshSupportGoals();
            if(Authority)simulation.Tick(Time.deltaTime);
            if(Authority)TickMystery(Time.deltaTime);
            TickRemoteRecovery(Time.deltaTime);
            TickRandomPickups();TickEquipment(Time.deltaTime);TickEnemyActions(Time.deltaTime);
            TickBlaster(Time.deltaTime);
            TickTransitions();TickSpectatorInput();
            if(Authority)TickLateBotSpawns();
            if(Authority&&pendingSpawns.Count>0)
            {
                var ready=new List<string>();foreach(var spawn in pendingSpawns)if(Time.time>=spawn.Value)ready.Add(spawn.Key);
                foreach(var id in ready){pendingSpawns.Remove(id);if(CuratedActorDeferred(id))continue;ResetRemoteHealth(id);RemoteEliminated?.Invoke(id,EliminationOutcome.Respawn);}
            }
            if(Time.unscaledTime<nextSample)return;
            nextSample=Time.unscaledTime+.2f;
            RefreshBlocks();SampleActors();
            if(Authority)
            {
                ruleCache.Clear();
                TickIsland();TickFlagGravity();TickLanternWorld();
                TickDisasters();
                if(Rules.mode!=GameModeKind.Demo&&Time.time>=nextHill){simulation.Hill=HighestSupport();nextHill=Time.time+Rules.hillInterval;}
                frame=simulation.Snapshot();PublishEnemyActions();
                frame.blaster=CaptureBlaster();PublishEquipment();
                if(MysteryActive)frame.mystery=MysteryFrame();
                frame.mysteryReplay=finalReplay;
                WriteDisasterFrame();
                CaptureStats();
                if(simulation.Phase==RoundPhase.Playing)RefreshBotDirector();
            }
            ApplyFrames();TickCamera();
        }
        IWorldQuery blockWorld;
        void RefreshBlocks()
        {
            var blocks=Services.World?.Blocks;if(blocks==null)return;
            if(ReferenceEquals(blockWorld,Services.World)&&lastBlocks==blocks.Count&&blockIds.Count>0)return;
            blockWorld=Services.World;
            blockIds.Clear();for(int i=0;i<blocks.Count;i++)if(blocks[i])blockIds[blocks[i]]=i;
            lastBlocks=blocks.Count;
        }
        void SampleActors()
        {
            var pendingExperience=RoomGameExperience.ForManagedMatch(session);
            if(Authority&&pendingExperience&&!pendingExperience.ParticipationMappingReady)return;
            connectedHumans.Clear();connectedHumans.Add(LocalActorId);localBotRoots.Clear();
            if(NetworkActors.Alive(session.Player))Register(LocalActorId,session.Player.gameObject.GetComponent<IModeActor>(),true);
            if(session.SurvivorBots!=null)foreach(var member in session.SurvivorBots.Members)
            {
                if(!member)continue;localBotRoots.Add(member);var actor=member.GetComponent<IModeActor>();if(actor==null)continue;
                string id=member.GetComponent<ISocialBot>()?.NetworkId??actor.ActorId;
                if(string.IsNullOrEmpty(id))id="actor:"+member.GetInstanceID();Register(id,actor,false);RestoreBotHealth(id,actor);
            }
            foreach(var networkActor in NetworkActors.Local)
            {
                if(!NetworkActors.Alive(networkActor)||!(networkActor is Component component)||!component)continue;
                var actor=component.GetComponent<IModeActor>();if(actor==null||ReferenceEquals(actor,session.Player))continue;
                string id=actor.gameObject.GetComponent<ISocialBot>()?.NetworkId??actor.ActorId;
                if(string.IsNullOrEmpty(id))id="actor:"+component.GetInstanceID();
                Register(id,actor,actor.IsLocal);
            }
            if(session.Network)foreach(var peer in session.Network.HumanPositions())
            {
                connectedHumans.Add(peer.Key);if(peer.Key==LocalActorId)continue;
                var t=session.Network.ParticipantTransform(peer.Key);if(t)RegisterRemote(peer.Key,t.gameObject);
                var state=simulation.Find(peer.Key);
                var kind=t?t.GetComponent<INetworkActor>()?.NetworkKind:null;
                if(Authority&&state!=null&&Rules.mode==GameModeKind.Demo&&(kind==NetworkKinds.Hand||kind==NetworkKinds.Survivor))state.frame.role=kind==NetworkKinds.Hand?"hand":"survivor";
                if(Authority&&state==null&&t&&t.GetComponent<INetworkActor>()?.NetworkKind==NetworkKinds.Hand)
                {bool deferred=CuratedActorDeferred(peer.Key);state=simulation.Register(peer.Key,ModeNames.Colors[(peer.Key.GetHashCode()&int.MaxValue)%ModeNames.Colors.Length],false,false,deferred);if(state!=null&&!deferred)state.frame.role="hand";}
                if(Authority&&state!=null&&state.frame.role=="hand"){state.frame.position=peer.Value;state.frame.viewPosition=peer.Value+Vector3.up*2;}
            }
            var stale=new List<string>();
            foreach(var pair in actors)
            {
                var actor=pair.Value;if(!NetworkActors.Alive(actor)){stale.Add(pair.Key);continue;}
                if(!Authority)continue;
                int standing=-1;
                if(actor.Grounded&&actor.StandingNormal.y>=.65f&&actor.StandingBody)blockIds.TryGetValue(actor.StandingBody,out standing);
                if(!actor.StandingBody||!blockIds.ContainsKey(actor.StandingBody))standing=-1;
                var pose=actor.ViewPose;
                bool local=pair.Key==LocalActorId;
                float health=local||localBotRoots.Contains(actor.gameObject)?actor.Health/Mathf.Max(1,actor.MaxHealth):RemoteHealth(pair.Key);
                if(simulation.Find(pair.Key)?.frame.dying==true)health=0;
                simulation.Observe(pair.Key,actor.transform.position,pose.rotation,actor.transform.position.y-(Services.World?.WaterHeight(actor.transform.position)??0),health,actor.Grounded,standing);
                var p=simulation.Find(pair.Key);if(p!=null)p.frame.viewPosition=pose.position;
                if(p!=null&&local&&!p.frame.dying)
                {
                    if(Rules.mode==GameModeKind.Demo)p.frame.role=session.PlayingHand?"hand":"survivor";
                    if(session.PlayingHand&&p.frame.role=="hand"){p.frame.position=session.Hand.transform.position;p.frame.viewPosition=session.Hand.ViewCamera.transform.position;}
                }
                if(!local&&!actor.IsBot)ObserveRemoteFall(pair.Key,actor);
            }
            foreach(string id in stale){if(connectedHumans.Contains(id))actors.Remove(id);else UnregisterRemote(id);}
        }
        public void Configure(ModeRules rules)
        {
            if(!SessionDevelopmentPolicy.CanRequestLocal(session)||!ModeFrameValidation.Rules(rules))return;
            if(!Authority){CommandRequested?.Invoke("configure:"+JsonUtility.ToJson(rules));return;}
            ConfigureDevelopmentAuthorized(rules);
        }
        void ConfigureDevelopmentAuthorized(ModeRules rules)
        {
            if(!SessionDevelopmentPolicy.CanExecuteServer(session)||!ModeFrameValidation.Rules(rules))return;
            ResetObjectiveDirector("Rules configured");
            if(rules.mode!=Rules.mode)ResetBlaster();
            bool structural=simulation.Tune(rules);nextHill=0;ruleCache.Clear();RefreshBlocks();
            MatchSetup.ModeId=ModeId(Rules.mode);
            if(structural)
            {
                ConfigureStatCollectors();ResetEquipment();
                LatestReport=null;sinkStarted.Clear();DemoDisasters.StopAll(session);MatchSetup.FillRecommended(session);
                if(Rules.mode!=GameModeKind.Demo){session.SetSeaSpirit(false);if(session.PlayingHand)session.SetRoleForMode(false);}
                foreach(var b in blockIds.Keys)if(b)b.GetComponent<IBlockOwnership>()?.SetOwner(-1,Color.white);
                SampleActors();SetFlagHomes();
            }
            frame=simulation.Snapshot();PublishEnemyActions();frame.blaster=CaptureBlaster();PublishEquipment();ApplyFrames();
        }
        public void StartRound()
        {
            var experience=RoomGameExperience.ForManagedMatch(session);
            if(experience){experience.RequestRematch();return;}
            if(!SessionDevelopmentPolicy.CanRequestLocal(session)&&!SessionDevelopmentPolicy.CanRematch(session,frame.phase))return;
            if(!Authority){CommandRequested?.Invoke("start");return;}
            StartRoundAuthoritative();
        }
        internal bool StartCuratedRound()
        {
            if(!Authority||!RoomGameExperience.TryConsumeCuratedStartPermit(session))return false;
            StartRoundAuthoritative();return true;
        }
        bool CuratedActorDeferred(string id)=>RoomGameExperience.ForManagedMatch(session)?.ShouldSuspendActor(id)==true;
        void ConstrainManagedParticipation()
        {
            var experience=RoomGameExperience.ForManagedMatch(session);if(!experience||simulation==null)return;
            foreach(var p in simulation.Participants)if(!p.frame.bot)
            {
                bool deferred=!experience.IsLaunchedActor(p.frame.id);
                simulation.SetDeferredParticipation(p.frame.id,deferred);
                if(deferred){pendingSpawns.Remove(p.frame.id);transitionUntil.Remove(p.frame.id);delayedOutcomes.Remove(p.frame.id);sinkStarted.Remove(p.frame.id);}
            }
        }
        void StartRoundAuthoritative()
        {
            if(!Authority)return;
            (session.SurvivorBots as IEnemyPopulation)?.ClearEnemies();
            var enemyIds=new List<string>();foreach(var enemy in simulation.Enemies)enemyIds.Add(enemy.frame.id);
            foreach(var id in enemyIds)UnregisterRemote(id);
            ResetEquipment();plasma.Clear();plasmaImpacts.Clear();shotCooldowns.Clear();
            LatestReport=null;restoredHistory=false;pendingBotHealth.Clear();transitionUntil.Clear();delayedOutcomes.Clear();sinkStarted.Clear();
            if(Rules.mode!=GameModeKind.Demo){session.SetSeaSpirit(false);if(session.PlayingHand)session.SetRoleForMode(false);}
            DemoDisasters.StopAll(session);
            (Services.World as IRebuildable)?.Rebuild();
            session.HandBots?.MapRebuilt();session.SurvivorBots?.MapRebuilt();
            lastBlocks=-1;RefreshBlocks();ruleCache.Clear();
            SampleActors();ConstrainManagedParticipation();simulation.StartRound();ConstrainManagedParticipation();SetFlagHomes();
            simulation.Hill=HighestSupport();
            foreach(var p in simulation.Participants)if(p.frame.alive&&p.frame.role!="spectator")Respawn(p.frame.id,p.frame.role);
            frame=simulation.Snapshot();PublishEnemyActions();
            frame.blaster=CaptureBlaster();PublishEquipment();
        }
        public void ActivateHandPower(float seconds)
        {if(!SessionDevelopmentPolicy.CanRequestLocal(session))return;if(Authority)simulation.HandPower(LocalActorId,seconds);else CommandRequested?.Invoke("hand:"+seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));}
        public void NextSpectator(int step)
        {if(Authority)simulation.NextSpectator(LocalActorId,step);else CommandRequested?.Invoke("spectate:"+step);}
        public void ReturnToLobby()
        {
            var experience=RoomGameExperience.ForManagedMatch(session);
            if(experience){if(experience.Room.LocalIsLobbyHost)experience.RequestReturn();else if(session)session.VisitLobby();return;}
            var room=IslandRoomConnection.Instance;
            if(room&&room.Connected)
            {
                if(room.IsHost){room.ReturnMatchToLobby();return;}
                if(session)session.VisitLobby();return;
            }
            IslandRoomConnection.Ensure().ReturnMatchToLobby();
        }
        public bool HandleEliminated(GameObject who,GameObject source)
        {
            if(!who||!actorIds.TryGetValue(who,out string id))return false;
            if(!Authority)return true;
            DropEquipment(id,who.transform.position);
            string killer=null;if(source)actorIds.TryGetValue(source,out killer);
            if(MysteryActive&&who.GetComponent<IEnemyActor>()?.IsEnemy!=true)
            {
                if(killer!=null)RecordMysteryReplay(killer,id,mystery.Role(killer)==MysteryRole.Murderer);
                mystery.NaturalDeath(id);
            }
            simulation.Kill(id,killer);return true;
        }
        public string CaptureFrameJson()=>JsonUtility.ToJson(frame);
        int liveOrdnanceRevision = -1;
        float liveOrdnanceUntil;

        internal void ResetLiveOrdnance()
        {
            liveOrdnanceRevision = -1;
            liveOrdnanceUntil = 0;
        }

        internal void ReceiveLiveOrdnance(int revision, string epoch, RoundPhase phase,
            EquipmentProjectileFrame[] projectiles, BlasterFrame blaster)
        {
            if (Authority || revision < frame.revision || revision < liveOrdnanceRevision ||
                phase != frame.phase || epoch != frame.equipmentEpoch || !ModeFrameValidation.Ordnance(projectiles, blaster))
                return;
            liveOrdnanceRevision = revision;
            liveOrdnanceUntil = Time.unscaledTime + .35f;
            frame.weaponProjectiles = projectiles;
            frame.blaster = blaster;
        }

        public bool ReceiveFrameJson(string json)
        {
            if(Authority||string.IsNullOrEmpty(json)||json.Length>512000)return false;
            MatchFrame incoming;try{incoming=JsonUtility.FromJson<MatchFrame>(json);}catch{return false;}
            if(incoming==null||incoming.revision<=frame.revision||!ModeFrameValidation.Frame(incoming,Services.World?.Blocks?.Count??0))return false;
            if (incoming.phase == frame.phase && incoming.equipmentEpoch == frame.equipmentEpoch &&
                incoming.revision <= liveOrdnanceRevision && Time.unscaledTime < liveOrdnanceUntil)
            {
                incoming.weaponProjectiles = frame.weaponProjectiles;
                incoming.blaster = frame.blaster;
            }
            else ResetLiveOrdnance();
            HideConfirmedPickup(incoming);
            foreach(var flag in incoming.flags)if(string.IsNullOrEmpty(flag.carrier))flag.carrier=null;
            frame=incoming;MatchSetup.ModeId=ModeId(frame.rules.mode);ApplyFrames();TickCamera();return true;
        }
        void ApplyFrames()
        {
            SyncLocalTimedHand();
            ApplyMysteryBodies();
            ruleCache.Clear();
            if(Authority)foreach(var enemy in simulation.Enemies){var body=FindActor(enemy.frame.id);if(body!=null)body.ApplyModeRules(RulesFor(body.gameObject));}
            foreach(var f in frame.players)
            {
                if(!Authority&&session.Network){var peer=session.Network.ParticipantTransform(f.id);if(peer)RegisterRemote(f.id,peer.gameObject);}
                var actor=FindActor(f.id);if(actor==null)continue;
                actor.SetIdentity(f.id,f.name,f.team,f.color);actor.ApplyModeRules(RulesFor(actor.gameObject));
            }
            foreach(var c in frame.claims)
            {
                var blocks=Services.World?.Blocks;if(blocks==null||c.block<0||c.block>=blocks.Count||!blocks[c.block])continue;
                Color color=c.owner>=0&&c.owner<frame.teams.Length?frame.teams[c.owner].color:Color.white;
                blocks[c.block].GetComponent<IBlockOwnership>()?.SetOwner(c.owner,color);
            }
        }
        public void GetSinkState(GameObject actor, out bool sinking, out float progress)
        {
            if (Authority && !session.VisitingLobby && actor && actorIds.TryGetValue(actor, out var id))
            {
                if (ruleCache.TryGetValue(id, out var cached))
                {
                    if (cached.mutableRules != null)
                    {
                        sinking = cached.mutableRules.sinking;
                        progress = cached.mutableRules.sinkProgress;
                        return;
                    }
                    if (HasObservedRules(cached, actor, true))
                    {
                        sinking = cached.observed.sinking;
                        progress = cached.observed.sinkProgress;
                        return;
                    }
                }
                // A dry participant with dry base rules cannot acquire sinking from a role or equipment.
                var defaults = Rules;
                if (!defaults.sinking && defaults.sinkProgress == 0 && simulation?.Find(id)?.frame.sinking != true)
                {
                    sinking = false;
                    progress = 0;
                    return;
                }
            }
            TryReadActorRules(actor, out var effective);
            sinking = effective.sinking;
            progress = effective.sinkProgress;
        }

        bool UsesLobbyRules(GameObject actor) => session && session.VisitingLobby && actor &&
            actor.TryGetComponent<IModeActor>(out var lobbyActor) && lobbyActor.ActorId is string lobbyId &&
            (lobbyId == "lobby-visitor" || lobbyId.StartsWith("lobby-bot-", StringComparison.Ordinal));

        public ModeRules RulesFor(GameObject actor)
        {
            if (UsesLobbyRules(actor))
                return new ModeRules { teamCount = 1, island = IslandRule.Walkable, deathEnabled = false };

            string id = actor && actorIds.TryGetValue(actor, out var found) ? found : null;
            ActorRuleCache entry = default;
            if (id != null && ruleCache.TryGetValue(id, out entry) && entry.mutableRules != null)
                return entry.mutableRules;

            var rules = Rules.Copy();
            if (id != null && HasObservedRules(entry, actor, Authority))
            {
                // The observer may have been the first reader of this epoch, before the public object was needed.
                entry.observed.CopyValuesTo(rules);
                entry.observedBase.CopyValuesTo(rules);
                entry.mutableRules = rules;
                ruleCache[id] = entry;
            }
            else if (ApplyActorRuleOverrides(actor, id, rules) && id != null)
            {
                entry.mutableRules = rules;
                ruleCache[id] = entry;
            }
            return rules;
        }

        static bool HasObservedRules(ActorRuleCache entry, GameObject actor, bool authority)
            => entry.hasObserved && entry.authority == authority && ReferenceEquals(entry.actor, actor);

        public bool TryReadActorRules(GameObject actor, out ModeActorRuleView rules)
        {
            if (UsesLobbyRules(actor))
            {
                rules = lobbyObservedRules;
                return true;
            }

            string id = actor && actorIds.TryGetValue(actor, out var found) ? found : null;
            bool authority = Authority;
            ActorRuleCache entry = default;
            if (id != null && ruleCache.TryGetValue(id, out entry))
            {
                // A caller of the legacy API can edit its object. Observe the current legacy value when present.
                if (entry.mutableRules != null)
                {
                    rules = new ModeActorRuleView(entry.mutableRules);
                    return true;
                }
                if (HasObservedRules(entry, actor, authority))
                {
                    rules = entry.observed;
                    return true;
                }
            }

            var defaults = Rules;
            new ModeActorRuleView(defaults).CopyValuesTo(observedRulesScratch);
            var unobserved = id == null ? default : new UnobservedRuleValues(defaults);
            bool registered = ApplyActorRuleOverrides(actor, id, observedRulesScratch);
            rules = new ModeActorRuleView(observedRulesScratch);
            if (registered && id != null)
            {
                entry.actor = actor;
                entry.authority = authority;
                entry.hasObserved = true;
                entry.observed = rules;
                entry.observedBase = unobserved;
                ruleCache[id] = entry;
            }
            return true;
        }

        bool ApplyActorRuleOverrides(GameObject actor, string id, ModeRules rules)
        {
            if(AuthoredLayout() is { sinkingGround:true })rules.island=IslandRule.Sink;
            IEnemyActor enemy = null;
            if (actor) actor.TryGetComponent(out enemy);
            if(enemy?.IsEnemy==true){rules.island=IslandRule.Walkable;rules.healthEnabled=true;rules.deathEnabled=true;rules.punchEnabled=true;rules.punchDamage=enemy.HitDamage;rules.punchDistance=2;
                if(enemy.ArchetypeId=="longhand"){rules.moveScale*=.85f;rules.punchCooldown=1.6f;}
                if(enemy.ArchetypeId=="gum-brute"){rules.moveScale*=.6f;rules.punchCooldown=2;rules.punchDistance=12;}
            }
            if(actor&&actor.TryGetComponent<IEnemyMovement>(out var enemyMovement)&&!enemyMovement.CanClimb)rules.canClimb=rules.canVault=false;
            MatchPlayerFrame f=null;if(Authority)f=simulation.Find(id)?.frame;else foreach(var row in frame.players)if(row.id==id){f=row;break;}
            if(f==null)return false;
            if(!Authority)rules.fallDamage=false;
            bool carrying=Authority&&simulation.CarriesFlag(id);
            if(!Authority)foreach(var flag in frame.flags)if(flag.carrier==id){carrying=true;break;}
            rules.carryingFlag=carrying;
            if(carrying&&Rules.mode==GameModeKind.Ninja){rules.punchEnabled=false;rules.moveScale*=.85f;}
            else if(carrying){rules.punchEnabled=false;rules.canClimb=false;rules.moveScale=.65f;rules.vaultScale=.55f;}
            if(Rules.mode==GameModeKind.Ninja&&!carrying&&GongSurge&&f.role=="survivor"){rules.moveScale*=1.3f;rules.vaultScale*=1.15f;}
            if(MysteryActive&&(Authority?mystery?.Role(id)==MysteryRole.Murderer:id==LocalActorId&&Personal.role==MysteryRole.Murderer))rules.moveScale*=1.06f;
            if(f.role=="infected"){rules.island=IslandRule.Walkable;rules.punchEnabled=true;rules.punchDamage=enemy?.IsEnemy==true?enemy.HitDamage:100;if(enemy?.ArchetypeId!="gum-brute")rules.punchDistance=2;}
            if(Rules.mode==GameModeKind.MurderMystery&&(Authority?mystery?.IsDowned(id)==true:Array.IndexOf(frame.mystery.downed,id)>=0)){rules.downed=true;rules.punchEnabled=false;rules.canJump=rules.canClimb=rules.canVault=false;rules.moveScale=.18f;if(rules.island!=IslandRule.Walkable)rules.island=IslandRule.Lethal;}
            if(f.dying||f.role=="spectator"||transitionUntil.ContainsKey(id)){rules.punchEnabled=false;rules.canJump=rules.canClimb=rules.canVault=false;rules.moveScale=0;}
            if(enemy?.IsEnemy!=true&&f.role!="infected")
                DeadlyJenga.CastlePrototype.MatchSetup.ApplyIslandTerrainRules(rules,MatchChoices.MapId);
            if(f.sinking&&rules.island==IslandRule.Sink){rules.sinking=true;rules.sinkProgress=f.sinkProgress;rules.canJump=false;rules.moveScale=rules.sinkMoveScale;}
            var phase=Authority?simulation.Phase:frame.phase;
            if(phase!=RoundPhase.Playing){rules.punchEnabled=false;rules.canJump=rules.canClimb=rules.canVault=false;rules.moveScale=0;rules.deathEnabled=false;rules.fallDamage=false;rules.sinking=false;}
            return true;
        }
        public bool CanClimb(GameObject actor,IClimbable climbable)
        {
            if(!actor||climbable==null)return false;
            if (!TryReadActorRules(actor, out var rules) || !rules.canClimb) return false;
            if(!rules.enemyClimbBlocked||!climbable.Body||!blockIds.TryGetValue(climbable.Body,out int block))return true;
            string id=actorIds.TryGetValue(actor,out var found)?found:null;
            if(Authority)return simulation.MayClimb(id,block);
            var a=actor.GetComponent<IModeActor>();foreach(var claim in frame.claims)if(claim.block==block)return claim.owner<0||a==null||claim.owner==a.Team;
            return true;
        }
        static string ModeId(GameModeKind mode)
        {switch(mode){case GameModeKind.Survival:return "survival";case GameModeKind.KingOfHill:return "hill";case GameModeKind.BlockControl:return "blockcontrol";case GameModeKind.CaptureFlag:return "ctf";case GameModeKind.Infection:return "infection";case GameModeKind.TeamTickets:return "teamtickets";case GameModeKind.Vip:return "vip";case GameModeKind.MurderMystery:return "mystery";case GameModeKind.Ninja:return "ninja";default:return "demo";}}
        // Bots start on their avatar's first color (red). Give each new bot the least-used survivor color instead.
        Color NextBotColor()
        {
            var colors=ModeNames.Colors;var used=new int[colors.Length];
            foreach(var p in simulation.Participants)
                for(int i=0;i<colors.Length;i++)if(((Vector4)p.frame.survivorColor-(Vector4)colors[i]).sqrMagnitude<.001f){used[i]++;break;}
            int best=0;for(int i=1;i<colors.Length;i++)if(used[i]<used[best])best=i;
            return colors[best];
        }
    }
}
