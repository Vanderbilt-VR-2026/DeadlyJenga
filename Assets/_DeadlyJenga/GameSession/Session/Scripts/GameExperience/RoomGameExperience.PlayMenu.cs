using System;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    // The Play menu's commands (Q102). IslandLobby and CastlePlaySession pass these on as IPlayMenuControls,
    // so the lobby terminal and the in-match tablet use the same rules.
    public sealed partial class RoomGameExperience
    {
        bool stopAfterLoad;

        internal bool PlayMenuActive=>PlayerPlaylist;
        internal bool CanChoosePlay=>CanQueuePlay;
        internal string PlaySurvivalMode=>"survival";

        // Pairs this room can start right now (approved maps, sheet modes, loadable in this build).
        IEnumerable<CuratedGameProfile> StartablePairs=>
            PlayPairs().Where(p=>ProfileAvailable(p.id,Math.Max(1,State?.humanIds.Length??1)));

        internal IReadOnlyList<LobbyOption> PlayPvpModes
        {
            get
            {
                if(!room||!room.Catalog)return Array.Empty<LobbyOption>();
                var ids=new HashSet<string>(StartablePairs.Where(p=>PlayMenuRules.Family(p.modeId)==PlayMenuRules.Pvp).Select(p=>p.modeId));
                return room.Catalog.modes.Where(m=>m!=null&&ids.Contains(m.id))
                    .Select(m=>new LobbyOption{id=m.id,title=m.title,description=m.description}).ToArray();
            }
        }

        internal IReadOnlyList<LobbyOption> PlayMaps(string modeId)
        {
            if(!room||!room.Catalog||string.IsNullOrEmpty(modeId))return Array.Empty<LobbyOption>();
            var ids=new HashSet<string>(StartablePairs.Where(p=>p.modeId==modeId).Select(p=>p.mapId));
            return room.Catalog.maps.Where(m=>m!=null&&ids.Contains(m.id))
                .Select(m=>new LobbyOption{id=m.id,title=m.title}).ToArray();
        }

        internal void StartAutoPlay(PlayScope scope)
        {
            if(scope==PlayScope.None)return;
            if (scope == PlayScope.Everything && CanRestartPlay)
            {
                ClearPlayPicks();
                Submit("start", PlayMenuRules.Restart);
                return;
            }
            QueueAutoPlay(scope==PlayScope.Pvp?PlayMenuRules.Pvp:scope==PlayScope.Survival?PlayMenuRules.Survival:"");
        }

        bool CanRestartPlay => PlayMenuActive && IsAuthority && room.LocalIsLobbyHost &&
            !room.Busy && !room.RoomSceneBusy && !room.Departing && !WaitingForRoster &&
            !TransportRecovering && RoomGameFlow.CanRestartPlay(State.phase);

        bool RestartPlayCommand()
        {
            var state = State;
            if (!CanRestartPlay || AvailableOpener(state) is not { } opener) return false;
            if (state.phase is not (GameFlowPhase.Playing or GameFlowPhase.Results) &&
                (!LobbyVisible || !room.ExperienceSelect(opener, ProfileRules(opener)))) return false;
            return flow.RestartPlay(state.authorityTerm, true);
        }

        // One game on the picked pair: the room shows it, then START queues it behind the short countdown.
        internal void StartPlay(string modeId,string mapId)
        {
            if(!CanQueuePlay)return;
            var profile=FindProfile("play:"+modeId+"/"+mapId);
            if(!IsPlayProfile(profile)||!ProfileAvailable(profile.id,Math.Max(1,State.humanIds.Length))||
                !room.ExperienceSelect(profile,ProfileRules(profile)))return;
            QueuePlay(PlayMenuRules.Manual);
        }

        internal PlayScope AutoPlayScope
        {
            get
            {
                var s=State;
                if(s==null||!s.playerPlaylist||!s.automatic)return PlayScope.None;
                return s.playChoice==PlayMenuRules.AutoPvp?PlayScope.Pvp:s.playChoice==PlayMenuRules.AutoSurvival?PlayScope.Survival:
                    s.playChoice is PlayMenuRules.Auto or PlayMenuRules.Restart ? PlayScope.Everything : PlayScope.None;
            }
        }

        internal bool PlayStarting=>PlayerPlaylist&&State.phase is GameFlowPhase.Choosing or GameFlowPhase.Selected or
            GameFlowPhase.WaitingReady or GameFlowPhase.LoadingGame;

        internal string PlayNextTitle
        {
            get
            {
                var profile=CurrentProfile;
                if(!PlayerPlaylist||profile==null||!room||!room.Catalog)return "";
                var mode=Array.Find(room.Catalog.modes,m=>m!=null&&m.id==profile.modeId);
                var map=MapFor(profile.mapId);
                return mode==null||map==null?"":mode.title+" · "+map.title;
            }
        }

        internal float PlayCountdown=>PlayerPlaylist&&State.phase==GameFlowPhase.Selected?(float)State.remaining:0;

        // The host stops the room's cycle; guests leave the room instead.
        internal bool CanStopPlay
        {
            get
            {
                var s=State;
                if(s==null||!s.playerPlaylist||!room||!room.LocalIsLobbyHost||!IsAuthority||TransportRecovering||stopAfterLoad)return false;
                if(s.phase is GameFlowPhase.Choosing or GameFlowPhase.Selected or GameFlowPhase.WaitingReady)return true;
                return PlayMenuRules.IsAuto(s.playChoice)&&s.automatic;
            }
        }

        internal void StopPlay()
        {
            if(!CanStopPlay)return;
            ClearPlayPicks();
            Submit("cancel","stop");
        }

        // Host side of STOP. Returns true when the room flow changed.
        bool StopPlayCommand()
        {
            var s=State;
            bool loading=s.phase==GameFlowPhase.LoadingGame;
            if(!flow.StopPlay(s.authorityTerm))return false;
            if(loading)stopAfterLoad=true;
            return true;
        }

        // A STOP pressed while the match was loading takes effect once it has loaded.
        void FinishStopAfterLoad()
        {
            if(!stopAfterLoad)return;
            var s=State;
            if(!s.playerPlaylist||s.phase==GameFlowPhase.Idle||s.phase==GameFlowPhase.LoadingLobby){stopAfterLoad=false;return;}
            if(s.phase==GameFlowPhase.Playing&&!room.RoomSceneBusy&&flow.ReturnToLobby(s.authorityTerm)){stopAfterLoad=false;CommitFlow();}
        }
    }
}
