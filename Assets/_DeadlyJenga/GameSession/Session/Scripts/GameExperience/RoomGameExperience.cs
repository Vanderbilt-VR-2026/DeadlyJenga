using System;
using System.Linq;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    [Serializable]
    public sealed class GameExperienceCommand
    {
        public string verb="",value="";
        public bool ready;
        public int selectionVersion,rosterVersion,authorityTerm,round;
    }

    // Lives on the persistent room, never on its replaceable Fusion runner.
    [DefaultExecutionOrder(300)]
    public sealed partial class RoomGameExperience : MonoBehaviour, IGameExperienceControls
    {
        const double PlayResultsSeconds = 10;
        IslandRoomConnection room;
        RoomGameFlow flow;
        RoomGameFlow cachedFlow;
        GameFlowState cachedState;
        int cachedRevision=-1;
        double lastTick;
        string dispatched="";
        string sceneSelectionError="";
        bool attached;
        public static RoomGameExperience Ensure(IslandRoomConnection owner)
        {
            if(!owner)return null;
            var value=owner.GetComponent<RoomGameExperience>()??owner.gameObject.AddComponent<RoomGameExperience>();
            if(!value.attached)value.Initialize(owner);
            return value;
        }
        public static RoomGameExperience Current=>IslandRoomConnection.Instance?IslandRoomConnection.Instance.GetComponent<RoomGameExperience>():null;
        public bool IsLaunchedActor(string actorId)
        {
            var state=State;
            return state!=null&&state.launchIds.Any(id=>room.GameExperienceActorId(id)==actorId);
        }
        void Initialize(IslandRoomConnection owner)
        {
            room=owner;attached=true;
            flow=new RoomGameFlow(new GameFlowState{roomId=Guid.NewGuid().ToString("N"),authorityTerm=1,demo=true});
            lastTick=Time.realtimeSinceStartupAsDouble;
            TransportBind(owner);
            BindMatchEvents();
        }
        void OnDestroy(){UnbindMatchEvents();TransportDisconnected();}
        public static bool Manages(CastlePlaySession session)
        {
            var connection=IslandRoomConnection.Instance;
            var provider=connection?connection.GetComponent<RoomGameExperience>():null;
            return session&&provider&&provider.Experience==GameExperience.Game;
        }
        internal IslandRoomConnection Room=>room;
        internal bool IsAuthority=>room&&(!room.Connected||room.IsHost);
        bool WaitingForRoster=>IsAuthority&&room&&room.Connected&&room.Runner&&room.Runner.ActivePlayers.Any()&&room.GameExperienceRosterIds.Length==0;
        internal bool PlayerPlaylist=>State?.playerPlaylist==true;
        internal bool OpenDevelopment=>State?.openDevelopment==true&&DevelopmentAllowed;
        internal bool CanChooseFirstRound=>PlayerPlaylist&&!TransportRecovering&&State.round==0&&State.phase==GameFlowPhase.Idle;
        internal bool IsRotatingLobby=>PlayerPlaylist&&LobbyVisible;
        internal bool CanGo => PlayerPlaylist && LobbyVisible && room && !room.Busy && !room.Departing &&
            !TransportRecovering && !WaitingForRoster &&
            (State.phase==GameFlowPhase.Idle || State.round==0 && State.phase is GameFlowPhase.Selected or GameFlowPhase.WaitingReady) &&
            Array.IndexOf(State.humanIds,room.GameExperienceLocalId)>=0 &&
            (room.LocalIsLobbyHost&&State.phase==GameFlowPhase.Idle || !LocalReady);
        internal bool DevelopmentAllowed=>Experience==GameExperience.Demo&&!TransportRecovering;
        GameFlowState State
        {
            get
            {
                if(flow==null)return null;
                if(!ReferenceEquals(cachedFlow,flow)||cachedState==null||cachedRevision!=flow.Revision)
                {cachedFlow=flow;cachedRevision=flow.Revision;cachedState=flow.State;}
                return cachedState;
            }
        }
        internal CuratedGameProfile CurrentProfile=>FindProfile(State?.profileId);
        public GameExperience Experience=>State==null||State.demo?GameExperience.Demo:GameExperience.Game;
        public bool CanConfigureExperience=>!PlayerPlaylist&&!OpenDevelopment&&room&&room.LocalIsLobbyHost&&!room.Busy&&!TransportRecovering&&!WaitingForRoster&&
            State!=null&&(State.phase==GameFlowPhase.Playing||State.phase==GameFlowPhase.Results||LobbyVisible)&&(State.pending==GameFlowEffect.None||State.pending==GameFlowEffect.ChooseProfile);
        public bool AutomaticRounds=>State?.automatic??false;
        public RoomGamePhase GamePhase=>(RoomGamePhase)(int)(State?.phase??GameFlowPhase.Idle);
        public string ProfileId=>State?.profileId??"";
        public float CountdownSeconds=>(float)(State?.remaining??0);
        public int MinimumPopulation=>CurrentProfile?.minimumPopulation??0;
        public int MaximumPopulation=>CurrentProfile?.maximumPopulation??0;
        public bool LocalReady=>PlayerPlaylist?Array.IndexOf(State.playlistIds,room.GameExperienceLocalId)>=0:
            State!=null&&Array.IndexOf(State.automatic&&(State.phase==GameFlowPhase.Playing||State.phase==GameFlowPhase.Results)?State.playlistIds:State.readyIds,room.GameExperienceLocalId)>=0;
        public int ReadyCount=>PlayerPlaylist?State.playlistIds.Length:State?.readyIds.Length??0;
        public int RequiredReadyCount=>State?.humanIds.Length??0;
        public bool CanCancelGameStart=>CanConfigureExperience&&Experience==GameExperience.Game&&State.phase!=GameFlowPhase.Playing&&State.phase!=GameFlowPhase.Results;
        public bool CanRetryGameTransition=>room&&room.LocalIsLobbyHost&&!room.Busy&&!TransportRecovering&&State?.phase==GameFlowPhase.Failed&&State.pending!=GameFlowEffect.None&&State.attempts<3;
        public string GameStatus
        {
            get
            {
                var state=State;if(state==null)return "Preparing room";
                if(!string.IsNullOrEmpty(TransportStatus))return TransportStatus;
                if(TransportRecovering)return "Restoring room authority; waiting for verified checkpoints.";
                if(state.phase==GameFlowPhase.Failed)return sceneSelectionError.Length>0?sceneSelectionError:state.error;
                if(WaitingForRoster)return "Waiting for connected player identities before changing the room.";
                if(state.demo)return OpenDevelopment?"Developer lobby · all members have development controls.":"Demo · development controls available to permitted players.";
                if(state.playerPlaylist)
                {
                    if(state.phase==GameFlowPhase.Idle)return PlayMenuStatus;
                    if(state.phase==GameFlowPhase.WaitingReady&&state.round==0&&ReadyCount<RequiredReadyCount)return $"Waiting for GO · {ReadyCount}/{RequiredReadyCount} ready";
                    if(state.phase==GameFlowPhase.Choosing)return "AUTO PLAY · choosing the next game";
                    if(state.phase==GameFlowPhase.Results)return "Returning the group to the lobby in "+Mathf.CeilToInt(CountdownSeconds)+" s.";
                    if(state.phase==GameFlowPhase.Selected||state.phase==GameFlowPhase.WaitingReady)
                        return (state.playChoice==PlayMenuRules.Manual?"STARTING ":"AUTO PLAY NEXT ")+room.Catalog.modes[room.ModeIndex].title+" · "+room.Catalog.maps[room.MapIndex].title+
                            " | "+Mathf.CeilToInt(CountdownSeconds)+" s";
                    return state.phase==GameFlowPhase.Playing?"Round in progress.":"Loading the next scene…";
                }
                if((state.phase==GameFlowPhase.LoadingGame||state.phase==GameFlowPhase.Playing||state.phase==GameFlowPhase.Results)&&!string.IsNullOrEmpty(MatchStatus))return MatchStatus;
                return "PROTOTYPE · unvalidated · no disasters · "+state.phase+" · "+ReadyCount+"/"+RequiredReadyCount+" ready";
            }
        }
        public string GameActionHint=>PlayerPlaylist?"Everyone in the room travels together. Leave the room to stop joining its rotation.":Experience==GameExperience.Demo?"Host: switch to Game for the prototype playlist.":
            State?.phase==GameFlowPhase.Results?"Next Round keeps admitted players. New guests ready in the lobby; Return keeps the room.":
            AutomaticRounds?"Ready joins continuous rounds until you unready or leave. New guests must ready.":"Ready for this selection, then the host starts. Results: Next Round rematches; Return keeps the room.";
        void Submit(string verb,string value="",bool ready=false)
        {
            var s=State;if(s==null)return;
            TransportSubmit(new GameExperienceCommand{verb=verb,value=value,ready=ready,authorityTerm=s.authorityTerm,selectionVersion=s.selectionVersion,rosterVersion=s.rosterVersion,round=s.round});
        }
        public void SetExperience(GameExperience value){if(Enum.IsDefined(typeof(GameExperience),value))Submit("experience",value==GameExperience.Demo?"demo":"game");}
        public void SetAutomaticRounds(bool value)=>Submit("automatic",ready:value);
        public void SetReady(bool value)=>Submit("ready",ready:value);
        public void CancelGameStart()=>Submit("cancel");
        public void RetryGameTransition()=>Submit("retry");
        public void RequestStart()=>Submit("start");
        internal void Go()
        {
            if(!CanGo)return;
            if(CanQueuePlay){QueuePlay(PlayStartChoice);return;}
            if(room.Connected)SetReady(true);
        }

        // Play menu. GameSession owns these rules; the lobby terminals only show the values and call these.
        // START plays the map + mode the player picked, or Auto Play when nothing was picked.
        // A picked mode without a picked map means Auto Play within that mode's PvP or Survival family.
        bool playMapPicked,playModePicked;
        internal bool PlayQueued=>PlayerPlaylist&&State.automatic&&
            (State.pending==GameFlowEffect.None||State.pending==GameFlowEffect.ChooseProfile)&&
            (State.phase==GameFlowPhase.Choosing||State.phase==GameFlowPhase.Selected||State.phase==GameFlowPhase.WaitingReady);
        internal bool CanQueuePlay=>PlayerPlaylist&&LobbyVisible&&IsAuthority&&room.LocalIsLobbyHost&&!room.Busy&&!room.Departing&&
            !TransportRecovering&&!WaitingForRoster&&Array.IndexOf(State.humanIds,room.GameExperienceLocalId)>=0&&
            (State.phase==GameFlowPhase.Idle||State.phase==GameFlowPhase.Failed&&
                (State.pending==GameFlowEffect.None||State.pending==GameFlowEffect.ChooseProfile));
        internal bool CanCancelPlay=>PlayQueued&&LobbyVisible&&IsAuthority&&room.LocalIsLobbyHost&&!room.Busy&&!TransportRecovering;
        internal string PlayChoice=>State?.playChoice??"";
        internal string PlayStartChoice
        {
            get
            {
                if(playMapPicked||!playModePicked&&PlayChoice==PlayMenuRules.Manual)return PlayMenuRules.Manual;
                if(!playModePicked)return PlayMenuRules.Auto;
                return PlayMenuRules.Family(room.Catalog.modes[room.ModeIndex].id)==PlayMenuRules.Pvp?PlayMenuRules.AutoPvp:PlayMenuRules.AutoSurvival;
            }
        }
        internal void NotePlayPick(bool map){if(map)playMapPicked=true;else playModePicked=true;}
        internal void QueueAutoPlay(string family)=>QueuePlay(family==PlayMenuRules.Pvp?PlayMenuRules.AutoPvp:
            family==PlayMenuRules.Survival?PlayMenuRules.AutoSurvival:PlayMenuRules.Auto);
        internal void QueueManualPlay()=>QueuePlay(PlayMenuRules.Manual);
        internal void CancelPlay(){if(!CanCancelPlay)return;ClearPlayPicks();Submit("cancel");}
        void ClearPlayPicks(){playMapPicked=playModePicked=false;}
        void QueuePlay(string choice)
        {
            if(!CanQueuePlay||!PlayMenuRules.ValidChoice(choice))return;
            ClearPlayPicks();
            Submit("start",choice);
        }
        string PlayMenuStatus
        {
            get
            {
                var choice=PlayStartChoice;
                string pair=room.Catalog.modes[room.ModeIndex].title+" · "+room.Catalog.maps[room.MapIndex].title;
                if(choice==PlayMenuRules.Manual)
                    return (!playMapPicked&&!playModePicked?"PLAY AGAIN · ":"START · ")+pair;
                if(choice==PlayMenuRules.AutoPvp)return "PvP AUTO PLAY · random PvP game";
                if(choice==PlayMenuRules.AutoSurvival)return "SURVIVAL AUTO PLAY · random map";
                return "PLAY · Team Deathmatch on Obstacle Circuit";
            }
        }
        // The host's START: draw or take the pair now so every machine sees the same countdown.
        bool QueuePlayCommand(string sender,string choice)
        {
            var s=State;
            if (!PlayMenuRules.ValidChoice(choice) || !LobbyVisible ||
                s.phase is not (GameFlowPhase.Idle or GameFlowPhase.Failed)) return false;
            var profile = (choice == PlayMenuRules.Auto ? AvailableOpener(s) : null) ?? PickPlayProfile(choice, s);
            if(!IsPlayProfile(profile)||!room.ExperienceSelect(profile,ProfileRules(profile)))return false;
            flow.EnrollPlaylist(s.authorityTerm,sender,true);
            return flow.QueuePlay(s.authorityTerm,choice,profile.id,ProfileAvailable(profile.id,s.humanIds.Length),PlayMenuRules.ManualStartSeconds);
        }
        public void RequestRematch()=>Submit("rematch");
        public void RequestReturn()=>Submit("return");

        internal GameFlowState CaptureSnapshot()=>flow.State;
        internal bool ValidateAndApplySnapshot(GameFlowState snapshot)
        {
            try
            {
                RoomGameFlow.Validate(snapshot);
                // An over-capacity late roster must still receive state and be able to return/recover.
                if(snapshot.profileId.Length>0&&
                    (!ProfileAvailable(snapshot.profileId,1)||IsPlayProfile(FindProfile(snapshot.profileId))!=snapshot.playerPlaylist))return false;
                if(!snapshot.demo&&snapshot.profileId.Length>0)
                {
                    var profile=FindProfile(snapshot.profileId);
                    if(!room.ExperienceApplyVerifiedProfile(profile,ProfileRules(profile)))return false;
                }
                flow=new RoomGameFlow(snapshot);return true;
            }
            catch(ArgumentException){return false;}
        }
        internal void OnTransportRecoveryComplete()
        {
            if(IsAuthority){flow.AdoptAuthority(checked(State.authorityTerm+1));UpdateRoster();CommitFlow();}
            dispatched="";lastTick=Time.realtimeSinceStartupAsDouble;
        }
        internal void CommitFlow()=>TransportPublish();
        internal bool PrepareStandaloneDemo(bool openDevelopment=false)
        {
            if(!room||room.Connected||room.Busy||room.Migrating||room.RoomSceneBusy||room.Departing||room.SwitchingMap)return false;
            TransportDisconnected();
            returningBots.Clear();
            flow=new RoomGameFlow(new GameFlowState{roomId=Guid.NewGuid().ToString("N"),authorityTerm=1,demo=true,openDevelopment=openDevelopment});
            dispatched="";sceneSelectionError="";lastTick=Time.realtimeSinceStartupAsDouble;
            return true;
        }
        string preparedHomeRoom="";
        bool preparedHomeAutomatic;
        int preparedHomeSelection;
        internal bool PrepareHomeLobbyEntry(bool automatic)
        {
            if(!PrepareStandaloneDemo())return false;
            flow=new RoomGameFlow(new GameFlowState{roomId=Guid.NewGuid().ToString("N"),authorityTerm=1,playerPlaylist=true,
                timings=new GameFlowTimings{selection=30,results=PlayResultsSeconds,sceneTimeout=75}});
            if(automatic&&!flow.Configure(State.authorityTerm,false,true))return false;
            preparedHomeRoom=State.roomId;preparedHomeAutomatic=automatic;preparedHomeSelection=State.selectionVersion;
            return true;
        }
        internal bool ConsumeHomeLobbyEntry(IslandLobby lobby,bool automatic,Fusion.NetworkRunner expectedRunner)
        {
            if(preparedHomeRoom.Length==0||preparedHomeRoom!=State.roomId||preparedHomeAutomatic!=automatic||
                !ReferenceEquals(expectedRunner,room.Runner)||(ReferenceEquals(expectedRunner,null)?room.Connected:!room.Connected||!room.HostSelected)||
                State.demo||State.automatic!=automatic||State.selectionVersion!=preparedHomeSelection||
                State.phase!=(automatic?GameFlowPhase.Choosing:GameFlowPhase.Idle)||State.pending!=GameFlowEffect.None||
                !lobby||!ReferenceEquals(lobby,IslandLobby.Current)||!LobbyVisible||!IsAuthority||!room.LocalIsLobbyHost||
                room.Busy||room.Migrating||room.SwitchingMap||TransportRecovering||WaitingForRoster)return false;
            var roster=room.GameExperienceRosterIds;
            if(roster.Length==0)return false;
            if(flow.SetRoster(State.authorityTerm,roster))CommitFlow();
            preparedHomeRoom="";
            if (!automatic) EnsureFirstRoundSelection(preferOpener: true);
            CommitFlow();
            return true;
        }
        internal void ResetRoomFlow()
        {
            bool game=flow!=null&&!State.demo;
            bool open=State?.openDevelopment==true;
            bool loadedMatch=UnityEngine.Object.FindFirstObjectByType<CastlePlaySession>();
            flow=new RoomGameFlow(new GameFlowState{roomId=Guid.NewGuid().ToString("N"),authorityTerm=1,demo=!game,openDevelopment=open,
                playerPlaylist=PlayerPlaylist,timings=new GameFlowTimings{selection=PlayerPlaylist?30:8,
                    results=PlayerPlaylist?PlayResultsSeconds:12,sceneTimeout=PlayerPlaylist?75:25}});
            if(game&&loadedMatch)flow.ReturnToLobby(1);
            dispatched="";sceneSelectionError="";lastTick=Time.realtimeSinceStartupAsDouble;
        }
        void UpdateRoster()
        {
            if(IsAuthority&&room!=null&&flow!=null&&State!=null&&flow.SetRoster(State.authorityTerm,room.GameExperienceRosterIds))CommitFlow();
        }
        internal void HandleAuthoritativeCommand(string sender,GameExperienceCommand command)
        {
            var s=State;
            bool firstGo=s?.playerPlaylist==true&&s.round==0&&command?.verb=="ready";
            if(!IsAuthority||TransportRecovering||room.Busy||WaitingForRoster||command==null||s==null||command.authorityTerm!=s.authorityTerm||
                !firstGo&&command.selectionVersion!=s.selectionVersion||command.rosterVersion!=s.rosterVersion||command.round!=s.round||Array.IndexOf(s.humanIds,sender)<0)return;
            bool leader=room.GameExperienceIsLeader(sender),changed=false;
            if (s.playerPlaylist && command.verb=="ready")
            {
                if (!LobbyVisible || !command.ready || s.round!=0 ||
                    s.phase is not (GameFlowPhase.Idle or GameFlowPhase.Selected or GameFlowPhase.WaitingReady)) return;
                changed=flow.EnrollPlaylist(s.authorityTerm,sender,true);
                if (leader && s.phase==GameFlowPhase.Idle)
                {
                    flow.SetAutomatic(s.authorityTerm,true);
                    SelectNext();
                    changed=true;
                }
                if (changed) CommitFlow();
                return;
            }
            if(s.playerPlaylist&&command.verb=="cancel")
            {
                if(leader&&(command.value=="stop"?StopPlayCommand():flow.CancelPlay(s.authorityTerm)))CommitFlow();
                return;
            }
            if((s.playerPlaylist||s.openDevelopment)&&
                (command.verb=="experience"||command.verb=="automatic"||command.verb=="cancel"||command.verb=="ready"))return;
            if(s.playerPlaylist&&command.verb=="rematch")return;
            if(command.verb=="ready"&&!s.demo)
            {
                if(s.automatic&&!command.ready&&(s.phase==GameFlowPhase.Playing||s.phase==GameFlowPhase.Results))
                {if(flow.WithdrawAutomaticConsent(s.authorityTerm,sender))CommitFlow();return;}
                if(s.phase!=GameFlowPhase.Selected&&s.phase!=GameFlowPhase.WaitingReady)return;
                if(s.automatic)changed=flow.EnrollPlaylist(s.authorityTerm,sender,command.ready);
                changed=flow.SetReady(s.authorityTerm,sender,s.selectionVersion,s.rosterVersion,command.ready)||changed;
            }
            else if(leader&&command.verb=="experience"&&(LobbyVisible||command.value=="demo"&&ActiveMatchVisible))
            {
                changed=command.value=="demo"&&!LobbyVisible?flow.EnableDemo(s.authorityTerm):flow.Configure(s.authorityTerm,command.value=="demo",false);
                if(changed&&!s.demo&&State.demo&&Services.Session is CastlePlaySession active&&active.Modes)
                    active.Modes.ReleaseCuratedDeferralsForDemo();
                if(changed&&!State.demo)SelectNext();
            }
            else if(leader&&command.verb=="automatic"&&(LobbyVisible||s.phase==GameFlowPhase.Playing||s.phase==GameFlowPhase.Results))
            {
                changed=flow.SetAutomatic(s.authorityTerm,command.ready);
                if(changed&&command.ready&&State.phase!=GameFlowPhase.Playing&&State.phase!=GameFlowPhase.Results)flow.Configure(s.authorityTerm,false,true);
            }
            else if(leader&&command.verb=="start"&&s.playerPlaylist)
            {
                changed = command.value == PlayMenuRules.Restart
                    ? RestartPlayCommand() : QueuePlayCommand(sender, command.value);
                if (changed) CommitFlow();
                return;
            }
            else if(leader&&command.verb=="start")changed=flow.RequestStart(s.authorityTerm,s.selectionVersion,s.rosterVersion);
            else if(leader&&command.verb=="cancel")changed=flow.Cancel(s.authorityTerm);
            else if(leader&&command.verb=="retry")changed=flow.Retry(s.authorityTerm,s.operationId,s.attempts);
            else if(leader&&command.verb=="return"&&!room.RoomSceneBusy)changed=flow.ReturnToLobby(s.authorityTerm);
            else if(leader&&command.verb=="rematch"&&ProfileAvailable(s.profileId,s.humanIds.Length))changed=flow.RequestRematch(s.authorityTerm);
            if(changed)CommitFlow();
        }
        void Update()
        {
            if(!attached||!room)return;
            TransportTick();
            TickDeferredParticipants();
            TraceLoadingHeartbeat();
            if(!IsAuthority||TransportRecovering||room.Busy||WaitingForRoster){lastTick=Time.realtimeSinceStartupAsDouble;return;}
            EnsureProfiles();UpdateRoster();
            if(CanChooseFirstRound&&LobbyVisible)EnsureFirstRoundSelection();
            if(State.phase==GameFlowPhase.LoadingGame||State.phase==GameFlowPhase.Playing||State.phase==GameFlowPhase.Results||State.phase==GameFlowPhase.Failed&&State.pending==GameFlowEffect.LoadGame)TickMatch(Time.unscaledTime);
            FinishStopAfterLoad();
            var s=State;
            if(!s.demo&&!s.playerPlaylist&&s.automatic&&(s.phase==GameFlowPhase.Selected||s.phase==GameFlowPhase.WaitingReady))
                foreach(var id in s.playlistIds)if(Array.IndexOf(s.readyIds,id)<0&&flow.SetReady(s.authorityTerm,id,s.selectionVersion,s.rosterVersion,true))CommitFlow();
            double now=Time.realtimeSinceStartupAsDouble,elapsed=Math.Max(0,now-lastTick);lastTick=now;
            while(elapsed>0)
            {
                double step=Math.Min(5,elapsed);elapsed-=step;
                var before=State;
                if(flow.Tick(before.authorityTerm,step,ProfileAvailable(before.profileId,before.humanIds.Length),LobbyVisible))
                {
                    if(before.pending==GameFlowEffect.LoadGame && State.phase==GameFlowPhase.Failed)
                        Debug.LogWarning($"Managed scene deadline expired: dispatched={dispatched==OperationKey(before)}. Last stage: {MatchStatus}", this);
                    if(before.pending==GameFlowEffect.ReturnLobby && State.phase==GameFlowPhase.Failed)
                        TraceMarinaReturn(State,$"return timed out; operation dispatched={dispatched==OperationKey(State)}");
                    CommitFlow();
                }
            }
            ReconcileLobbyCompletion();DispatchOutbox();
        }
        string launchPulseOperation;
        int launchPulseAttempt, launchPulses;
        double nextLaunchPulse;

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        void TraceLoadingHeartbeat()
        {
            if (!IslandRoomConnection.TraceLaunchEnabled) return;
            var state = State;
            if (state?.phase != GameFlowPhase.LoadingGame) return;
            if (launchPulseOperation != state.operationId || launchPulseAttempt != state.attempts)
            {
                launchPulseOperation = state.operationId;
                launchPulseAttempt = state.attempts;
                launchPulses = 0;
                nextLaunchPulse = 0;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextLaunchPulse || launchPulses >= 180) return;
            launchPulses++;
            nextLaunchPulse = now + 1;
            bool dispatchedLaunch = dispatched == OperationKey(state);
            room.TraceLaunch($"loading round={state.round} attempt={state.attempts} remaining={state.remaining:F2} " +
                $"dispatched={dispatchedLaunch} authority={IsAuthority} busy={room.Busy} " +
                $"recovering={TransportRecovering} waitingForRoster={WaitingForRoster} " +
                $"humans={state.humanIds.Length} match={(bool)match}");
        }

        bool ActiveMatchVisible=>Services.Session is CastlePlaySession active&&!active.VisitingLobby&&
            NetworkActors.Alive(active.Player)&&NetworkActors.Alive(active.Hand)&&active.ActiveCamera&&
            !room.RoomSceneBusy&&!room.Departing&&!room.SwitchingMap&&!room.Migrating;
        bool LobbyVisible=>IslandLobby.Current&&!IslandLobby.Current.VisitingLobby&&ReferenceEquals(Services.Session,IslandLobby.Current)&&NetworkActors.Alive(IslandLobby.Current.Player)&&IslandLobby.Current.ActiveCamera&&!room.RoomSceneBusy&&!room.Departing;
        internal bool ApplySelectedProfile()
        {
            var profile=CurrentProfile;
            bool applied=Experience==GameExperience.Game&&profile!=null&&room.ExperienceApplyVerifiedProfile(profile,ProfileRules(profile));
            if(applied)sceneSelectionError="";
            return applied;
        }
        internal void ReportSceneSelectionFailure()
        {
            sceneSelectionError="The curated scene selection could not be applied. Retry or leave the room.";
            var s=State;
            if(IsAuthority&&s.pending==GameFlowEffect.LoadGame&&flow.SceneFailed(s.authorityTerm,s.operationId,s.attempts))CommitFlow();
        }
        void ReconcileLobbyCompletion()
        {
            var s=State;
            if(s.pending==GameFlowEffect.ReturnLobby&&LobbyVisible&&flow.SceneCompleted(s.authorityTerm,s.operationId,GameFlowEffect.ReturnLobby))
            {
                TraceMarinaReturn(s,"usable Marina is active; completing return");
                CommitFlow();
                if(!State.automatic&&!PlayerPlaylist)SelectNext();
            }
        }
        static string OperationKey(GameFlowState state)
            => state.roomId+"/"+state.authorityTerm+"/"+state.operationId+"/"+state.attempts;

        void DispatchOutbox()
        {
            var s=State;
            if(s.demo||s.pending==GameFlowEffect.None||s.phase==GameFlowPhase.Failed||TransportRecovering)return;
            if(!TransportCheckpointReady(s))return;
            string key=OperationKey(s);
            if(dispatched==key)return;
            if(s.pending==GameFlowEffect.ChooseProfile){dispatched=key;SelectNext();return;}
            if(room.Busy||room.RoomSceneBusy)return;
            dispatched=key;
            void Failed(){if(flow.SceneFailed(State.authorityTerm,s.operationId,s.attempts))CommitFlow();}
            if(s.pending==GameFlowEffect.LoadGame)
            {
                if (IslandRoomConnection.TraceLaunchEnabled)
                    room.TraceLaunch($"checkpoint barrier passed; dispatching Game round={s.round} attempt={s.attempts}");
                var profile=CurrentProfile;
                if(profile==null||!ProfileAvailable(profile.id,s.humanIds.Length)){Failed();return;}
                if(TryPrepareRematch(profile)){return;}
                if(!room.ExperienceSelect(profile,ProfileRules(profile))||!room.ExperienceLoadGame(profile,s.operationId,s.attempts,Failed))Failed();
            }
            else if(s.pending==GameFlowEffect.ReturnLobby)
            {
                TraceMarinaReturn(s,"checkpoint barrier passed; dispatching Lobby scene");
                if(s.playerPlaylist&&match)RememberReturningBots();
                if(!room.ExperienceReturnLobby(s.operationId,s.attempts,Failed))Failed();
            }
        }
        internal void MatchLoadCompleted()
        {
            var s=State;if(s.pending==GameFlowEffect.LoadGame&&flow.SceneCompleted(s.authorityTerm,s.operationId,GameFlowEffect.LoadGame))CommitFlow();
        }
        internal bool AuthorizeModeStart()
        {
            var s=State;
            if(flow.PrepareModeStart(s.authorityTerm,s.operationId))CommitFlow();
            s=State;return s.modeStartOperation==s.operationId&&s.modeStartRound==s.round&&TransportCheckpointReady(s);
        }
        internal void MatchResultsReached()
        {
            var s=State;if(flow.RoundEnded(s.authorityTerm,s.round))CommitFlow();
        }
    }
}
