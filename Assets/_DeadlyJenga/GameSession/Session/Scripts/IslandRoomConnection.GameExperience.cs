using System;
using System.Security.Cryptography;
using System.Text;
using System.Linq;
using DeadlyJenga.Core;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandRoomConnection : IDevelopmentExperienceSource
    {
        bool IDevelopmentExperienceSource.DevelopmentExperience => RoomGameExperience.Ensure(this).DevelopmentAllowed;
        void OnEnable(){RoomGameExperience.Ensure(this);}
        public enum FusionRateOption { TickRate, HostSend, GuestSend, StatePackets, ReliablePackets }
        readonly int[] nextFusionRates = new int[5];
        static readonly int[] testTickRates = { 0, 30, 60, 90, 120, 144, 180, 240, 256 };
        static readonly int[] testPacketCounts = { 0, 2, 3, 4 };

        public bool CanStageFusionRates => IslandLobby.Current && !Busy && !Migrating &&
            (!Connected || IsHost) && RoomGameExperience.Ensure(this).DevelopmentAllowed;

        const int MaxSendInterval = 8;

        static TickRate.Selection HostTickSelection(NetworkProjectConfig config)
        {
            var rates = config.Simulation.TickRateSelection;
            if (rates.Validate() == TickRate.ValidateResult.Ok) return rates;
            // All-zero selection uses the installed Fusion Host/Server defaults.
            return new TickRate.Selection
            {
                Client = 64, ServerTickInterval = 1, ServerSendInterval = 2, ClientSendInterval = 2
            };
        }

        static TickRate.Selection SelectTestRates(NetworkProjectConfig config, int tickRate, int hostSend, int guestSend)
        {
            var rates = HostTickSelection(config);
            if (tickRate != 0)
            {
                rates.Client = tickRate;
                rates.ServerTickInterval = 1;
                rates.ServerSendInterval = 2;
                rates.ClientSendInterval = 2;
            }
            if (hostSend != 0) rates.ServerSendInterval = hostSend;
            if (guestSend != 0) rates.ClientSendInterval = guestSend;
            return rates.Validate() == TickRate.ValidateResult.Ok ? rates : HostTickSelection(config);
        }

        public string StagedFusionRate(FusionRateOption option)
        {
            var config = NetworkProjectConfig.Global;
            var rates = TickRate.Resolve(SelectTestRates(config, nextFusionRates[0], nextFusionRates[1], nextFusionRates[2]));
            int value = nextFusionRates[(int)option];
            int displayed = option switch
            {
                FusionRateOption.TickRate => rates.Client,
                FusionRateOption.HostSend => rates.ServerSend,
                FusionRateOption.GuestSend => rates.ClientSend,
                FusionRateOption.StatePackets => value == 0 ? config.Network.GameChannelSendCount : value,
                _ => value == 0 ? config.Network.GameReliableChannelSendCount : value
            };
            return (value == 0 ? "Default (" + displayed + ")" : displayed.ToString()) +
                ((int)option < (int)FusionRateOption.StatePackets ? " Hz" : "");
        }

        public void CycleFusionRate(FusionRateOption option)
        {
            if (!CanStageFusionRates) return;
            int index = (int)option;
            if (option == FusionRateOption.TickRate)
            {
                nextFusionRates[index] = NextTestValue(testTickRates, nextFusionRates[index]);
                nextFusionRates[1] = nextFusionRates[2] = 0;
                return;
            }
            if (option == FusionRateOption.StatePackets || option == FusionRateOption.ReliablePackets)
            {
                nextFusionRates[index] = NextTestValue(testPacketCounts, nextFusionRates[index]);
                return;
            }
            var rates = SelectTestRates(NetworkProjectConfig.Global, nextFusionRates[0], 0, 0);
            for (int interval = nextFusionRates[index] + 1; interval <= MaxSendInterval; interval++)
            {
                var candidate = rates;
                if (option == FusionRateOption.HostSend) candidate.ServerSendInterval = interval;
                else candidate.ClientSendInterval = interval;
                if (candidate.Validate() != TickRate.ValidateResult.Ok) continue;
                nextFusionRates[index] = interval;
                return;
            }
            nextFusionRates[index] = 0;
        }

        static int NextTestValue(int[] values, int current) => values[(Array.IndexOf(values, current) + 1) % values.Length];

        public void ResetFusionRates()
        {
            if (CanStageFusionRates) Array.Clear(nextFusionRates, 0, nextFusionRates.Length);
        }

        void ApplyStagedFusionRates(NetworkProjectConfig config)
        {
            if (!RoomGameExperience.Ensure(this).DevelopmentAllowed) return;
            if (nextFusionRates[0] != 0 || nextFusionRates[1] != 0 || nextFusionRates[2] != 0)
                config.Simulation.TickRateSelection = SelectTestRates(config, nextFusionRates[0], nextFusionRates[1], nextFusionRates[2]);
            if (nextFusionRates[3] != 0)
                config.Network.GameChannelSendCount = Math.Max(config.Network.GameChannelSendCount, nextFusionRates[3]);
            if (nextFusionRates[4] != 0)
                config.Network.GameReliableChannelSendCount = Math.Max(config.Network.GameReliableChannelSendCount, nextFusionRates[4]);
        }

        public string ActiveFusionRates
        {
            get
            {
                if (!IsHost) return "";
                var config = Runner.Config;
                var rates = TickRate.Resolve(HostTickSelection(config));
                return $"Live: {rates.Server} Hz tick · host {rates.ServerSend} / guest {rates.ClientSend} Hz send" +
                    $" · packets {config.Network.GameChannelSendCount} state / {config.Network.GameReliableChannelSendCount} reliable";
            }
        }

        string experienceDispatchedOperation="";
        int experienceDispatchedAttempt;
        NetworkRunner experienceDispatchRunner;

        internal static bool TraceLaunchEnabled =>
            Debug.isDebugBuild && Array.IndexOf(Environment.GetCommandLineArgs(), "--dj-room-launch-trace") >= 0;

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        internal void TraceLaunch(string detail)
        {
            if (!TraceLaunchEnabled) return;
            try
            {
                var runner = Runner;
                bool running = runner && runner.IsRunning;
                int target = -1;
                if (running)
                {
                    var scenes = runner.SceneInfo;
                    if (scenes.SceneCount > 0 && scenes.Scenes[scenes.SceneCount-1].IsIndex)
                        target = scenes.Scenes[scenes.SceneCount-1].AsIndex;
                }
                Debug.Log($"[RoomLaunch] utc={DateTime.UtcNow:O} real={Time.realtimeSinceStartupAsDouble:F3} " +
                    $"frame={Time.frameCount} generation={generation} tick={(running ? runner.Tick.Raw : -1)} " +
                    $"scene={SceneManager.GetActiveScene().buildIndex} sceneTarget={target} " +
                    $"sceneBusy={running && runner.SceneManager?.IsBusy == true} departing={Departing} " +
                    $"transitioning={transitioning} host={IsHost} {detail}", this);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[RoomLaunch] observation unavailable errorType={error.GetType().Name}", this);
            }
        }

        internal bool GameExperienceMemberId(NetworkRunner expected,PlayerRef player,out string id)
        {
            id=null;
            if(!Connected||!ReferenceEquals(Runner,expected)||!expected.ActivePlayers.Contains(player))return false;
            if(!expected.IsServer&&player!=expected.LocalPlayer)return false;
            try
            {
                string user=expected.IsServer?expected.GetPlayerUserId(player):expected.GetPlayerUserId();
                if(string.IsNullOrEmpty(user)||user.Length>256)return false;
                if(expected.IsServer)
                    foreach(var other in expected.ActivePlayers)
                        if(other!=player&&expected.GetPlayerUserId(other)==user)return false;
                using(var sha=SHA256.Create())
                    id="p:"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(user))).Replace("-","").ToLowerInvariant();
                return true;
            }
            catch(InvalidOperationException){return false;}
            catch(ArgumentException){return false;}
            catch(CryptographicException){return false;}
        }

        internal string GameExperienceLocalId
        {
            get
            {
                if(!Connected)return Busy||Migrating?null:"local";
                return GameExperienceMemberId(Runner,Runner.LocalPlayer,out var id)?id:null;
            }
        }
        internal string[] GameExperienceRosterIds
        {
            get
            {
                if(!Connected)return Busy||Migrating?Array.Empty<string>():new[]{"local"};
                var result=new System.Collections.Generic.List<string>();
                foreach(var player in Runner.ActivePlayers)
                    if(GameExperienceMemberId(Runner,player,out var id))result.Add(id);
                    else return Array.Empty<string>();
                result.Sort(StringComparer.Ordinal);return result.ToArray();
            }
        }
        internal string GameExperienceActorId(string stableId)
        {
            if(!Connected)return !Busy&&!Migrating&&stableId=="local"?"local":null;
            foreach(var player in Runner.ActivePlayers)
                if(GameExperienceMemberId(Runner,player,out var id)&&id==stableId)return player.ToString();
            return null;
        }
        internal bool GameExperienceIsLeader(string stableId)
        {
            if(!Connected)return !Busy&&!Migrating&&stableId=="local";
            return GameExperienceActorId(stableId)==LeaderId;
        }

        internal bool ExperienceSelect(CuratedGameProfile profile,ModeRules rules)
        {
            if(Connected&&!IsHost||Busy||Migrating||RoomSceneBusy||Departing||SwitchingMap||!Catalog||profile==null||rules==null)return false;
            if(!ExperienceApplyVerifiedProfile(profile,rules))return false;
            PublishSelection();return true;
        }

        internal bool ExperienceApplyVerifiedProfile(CuratedGameProfile profile,ModeRules rules)
        {
            if(!Catalog||profile==null||rules==null)return false;
            int map=Array.FindIndex(Catalog.maps,value=>value!=null&&value.id==profile.mapId);
            int mode=Array.FindIndex(Catalog.modes,value=>value!=null&&value.id==profile.modeId&&value.available);
            if(map<0||mode<0||!Catalog.maps[map].SupportsMode(profile.modeId)||profile.targetPopulation<profile.minimumPopulation||
                profile.targetPopulation>profile.maximumPopulation||profile.maximumPopulation>100||profile.minimumPopulation<1)return false;
            var copy=JsonUtility.FromJson<ModeRules>(JsonUtility.ToJson(rules));
            copy.mode=DeadlyJenga.Modes.MatchModeRuntime.ParseMode(profile.modeId);
            var next=new LobbySetup{rules=copy,movement=MatchChoices.Rules,population=profile.targetPopulation,hands=0,
                sameHumanTeam=copy.sameHumanTeam,survivorPreset=MatchSetup.SurvivorPreset,handPreset=MatchSetup.HandPreset,
                disasters=Array.Empty<LobbyHazardSetup>()};
            if(!ValidSetup(next))return false;
            MapIndex=map;ModeIndex=mode;SharedDemoControls=false;ApplySetup(next);MatchSetup.MapId=profile.mapId;MatchSetup.ModeId=profile.modeId;return true;
        }

        bool ExperienceOperation(string operation,int attempt,GameFlowEffect effect,bool allowDeparture=false)
        {
            if(Connected&&!IsHost||Busy||Migrating||(Departing&&!allowDeparture)||SwitchingMap||string.IsNullOrEmpty(operation)||attempt<1||attempt>3)return false;
            var state=RoomGameExperience.Ensure(this).CaptureSnapshot();
            return state.operationId==operation&&state.attempts==attempt&&state.pending==effect&&
                state.phase==(effect==GameFlowEffect.LoadGame?GameFlowPhase.LoadingGame:GameFlowPhase.LoadingLobby);
        }
        bool ExperienceAlreadyDispatched(string operation,int attempt)
            => experienceDispatchedOperation==operation&&experienceDispatchedAttempt==attempt&&ReferenceEquals(experienceDispatchRunner,Runner);
        void ExperienceRememberDispatch(string operation,int attempt)
        {experienceDispatchedOperation=operation;experienceDispatchedAttempt=attempt;experienceDispatchRunner=Runner;}

        internal bool ExperienceLoadGame(CuratedGameProfile profile,string operation,int attempt,Action failed)
        {
            if(profile==null||!ExperienceOperation(operation,attempt,GameFlowEffect.LoadGame,true)||!Catalog)return false;
            if(ExperienceAlreadyDispatched(operation,attempt))return true;
            if(Departing||RoomSceneBusy)return false;
            int map=Array.FindIndex(Catalog.maps,value=>value!=null&&value.id==profile.mapId);
            int mode=Array.FindIndex(Catalog.modes,value=>value!=null&&value.id==profile.modeId&&value.available);
            if(map<0||mode<0||!Catalog.maps[map].SupportsMode(profile.modeId))return false;
            var state=RoomGameExperience.Ensure(this).CaptureSnapshot();if(state.profileId!=profile.id)return false;
            int index=SceneUtility.GetBuildIndexByScenePath(Catalog.maps[map].scenePath);if(index<0)return false;
            MatchSetup.FromLobby=true;MatchSetup.StartLocalSession=false;MatchSetup.MapId=profile.mapId;MatchSetup.ModeId=profile.modeId;
            var owner=Runner;
            if(!BeginSceneDeparture(index,Connected,"map",failed,()=>ReferenceEquals(Runner,owner)&&
                ExperienceOperation(operation,attempt,GameFlowEffect.LoadGame,true),
                preview:RoomGameFlow.UsesPlayMapPreview(state.profileId)))return false;
            ExperienceRememberDispatch(operation,attempt);return true;
        }

        internal bool ExperienceReturnLobby(string operation,int attempt,Action failed)
        {
            if(!ExperienceOperation(operation,attempt,GameFlowEffect.ReturnLobby,true))return false;
            if(ExperienceAlreadyDispatched(operation,attempt))return true;
            for(int index=0;index<SceneManager.sceneCountInBuildSettings;index++)
            {
                if(System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(index))!="Lobby")continue;
                bool alreadySelected;
                if(Connected)
                {
                    var scenes=Runner.SceneInfo;
                    alreadySelected=scenes.SceneCount>0&&scenes.Scenes[scenes.SceneCount-1]==SceneRef.FromIndex(index);
                }
                else alreadySelected=SceneManager.GetActiveScene().buildIndex==index;
                if(alreadySelected){ExperienceRememberDispatch(operation,attempt);return true;}
                if(Departing||RoomSceneBusy)return false;
                var owner=Runner;
                if(!BeginSceneDeparture(index,Connected,"lobby",failed,()=>ReferenceEquals(Runner,owner)&&
                    ExperienceOperation(operation,attempt,GameFlowEffect.ReturnLobby,true)))return false;
                ExperienceRememberDispatch(operation,attempt);return true;
            }
            failed?.Invoke();return false;
        }
    }
}
