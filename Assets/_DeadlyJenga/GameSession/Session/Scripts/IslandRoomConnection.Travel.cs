using System;
using System.Collections;
using DeadlyJenga.Core;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandRoomConnection
    {
        const int DepartureChannel=0x44455054;
        const float DepartureSeconds=1.05f;
        int departureSequence;
        int remoteDepartureConnection=int.MinValue,remoteDepartureGeneration,remoteDepartureSequence;
        bool remoteDepartureKnown,remoteDepartureActive;
        public bool Departing {get;private set;}
        internal bool ReturningToLobby => loadingRoomScene != SceneRef.None && IsLobbyScene(loadingRoomScene) && transitioning ||
            RoomGameExperience.Current?.GamePhase == RoomGamePhase.LoadingLobby;
        void BeginDeparture(int scene,bool networked)
        {
            if(!IslandLobby.Current)return;
            BeginSceneDeparture(scene,networked,"map",()=>
            {
                var lobby=IslandLobby.Persistent;
                if(lobby&&lobby.MatchResident&&!FindFirstObjectByType<CastlePlaySession>())lobby.ResumeAfterMatch();
            },preview:IsPlayMapDeparture);
        }
        bool BeginSceneDeparture(int scene,bool networked,string destination,Action failed=null,Func<bool> stillCurrent=null,bool preview=false)
        {
            if(Departing||networked&&!IsHost)return false;
            try
            {
                if (TraceLaunchEnabled) TraceLaunch($"departure begin destination={destination} index={scene} networked={networked} preview={preview}");
                ReceiveDeparture(DepartureSeconds,returningToMarina:destination=="lobby",preview:preview);
                if(networked)foreach(var player in Runner.ActivePlayers)
                    if(player!=Runner.LocalPlayer)Runner.SendReliableDataToPlayer(player,ReliableKey.FromInts(DepartureChannel,1,departureSequence,generation),BitConverter.GetBytes(DepartureSeconds));
                TraceLaunch("departure animation and reliable notices requested");
                StartCoroutine(LoadAfterDeparture(scene,networked,destination,generation,departureSequence,failed,stillCurrent,preview));
                return true;
            }
            catch(Exception error)
            {
                Status="Could not leave for "+destination+": "+error.Message;
                CancelDeparture();failed?.Invoke();return false;
            }
        }
        static bool IsPlayMapDeparture => RoomGameExperience.Current is { } experience &&
            experience.GamePhase==RoomGamePhase.LoadingGame &&
            RoomGameFlow.UsesPlayMapPreview(experience.ProfileId);

        void ReceiveDeparture(float seconds,bool returningToMarina=false,bool preview=false)
        {
            if(Departing)return;
            departureSequence++;Departing=true;LaunchPending=true;
            returningToMarina |= RoomGameExperience.Current?.GamePhase == RoomGamePhase.LoadingLobby;
            if(returningToMarina && IslandLobby.Persistent && IslandLobby.Persistent.PlayerAlreadyInMarina)return;
            IslandLobby.Current?.PrepareMarinaArrivalCue();
            IslandLobby.Current?.BeginDeparture(seconds);
            GameEvents.RaiseDepartureStarted(seconds);
            if(preview&&IslandLobby.Current is { } lobby)
                GameEvents.RaiseEmoted(lobby.gameObject,"PlayMapTravelPreview");
        }
        void ReceiveDeparturePacket(int kind,int sequence,int hostGeneration,ReadOnlySpan<byte> data)
        {
            if(remoteDepartureConnection!=generation)
            {
                remoteDepartureConnection=generation;remoteDepartureKnown=remoteDepartureActive=false;
            }
            if(kind==2)
            {
                if(data.Length!=0||sequence<=0||!remoteDepartureActive||sequence!=remoteDepartureSequence||hostGeneration!=remoteDepartureGeneration)return;
                CancelDeparture();return;
            }
            if(kind==3)
            {
                float duration=data.Length==4?BitConverter.ToSingle(data.ToArray(),0):3.0f;
                LaunchPending=true;
                if(launchCountdownRoutine!=null)StopCoroutine(launchCountdownRoutine);
                launchCountdownRoutine=StartCoroutine(GuestCountdownSequence(duration));
                return;
            }
            if(kind==4)
            {
                if(launchCountdownRoutine!=null){StopCoroutine(launchCountdownRoutine);launchCountdownRoutine=null;}
                LaunchCountdownRemaining=0;
                LaunchPending=false;
                return;
            }
            if(kind!=1||data.Length!=4||sequence<0||hostGeneration<0||Departing)return;
            float seconds=BitConverter.ToSingle(data.ToArray(),0);
            if(float.IsNaN(seconds)||float.IsInfinity(seconds)||seconds<.3f||seconds>3)return;
            if(sequence==0)
            {
                if(hostGeneration!=0||remoteDepartureKnown&&remoteDepartureSequence!=0)return;
            }
            else if(remoteDepartureKnown&&(hostGeneration<remoteDepartureGeneration||
                hostGeneration==remoteDepartureGeneration&&sequence<=remoteDepartureSequence))return;
            ReceiveDeparture(seconds,preview:IsPlayMapDeparture);
            remoteDepartureKnown=remoteDepartureActive=true;
            remoteDepartureSequence=sequence;remoteDepartureGeneration=hostGeneration;
        }
        IEnumerator LoadAfterDeparture(int scene,bool networked,string destination,int connectionGeneration,int sequence,Action failed,Func<bool> stillCurrent,bool preview)
        {
            yield return new WaitForSecondsRealtime(preview?RoomGameFlow.PlayMapPreviewSeconds:DepartureSeconds);
            // Give the stereo curtain and compositor two distinct frames before scene work begins.
            bool staysInMarina = destination=="lobby" && IslandLobby.Persistent && IslandLobby.Persistent.PlayerAlreadyInMarina;
            var departureCamera = Services.Session?.ActiveCamera;
            if (!departureCamera) departureCamera = Camera.main;
            if(!staysInMarina && departureCamera)
            {
                int rendered=0, lastFrame=-1;
                void AfterCamera(ScriptableRenderContext _,Camera camera)
                {
                    if(camera!=departureCamera || lastFrame==Time.frameCount)return;
                    lastFrame=Time.frameCount;
                    rendered++;
                }
                RenderPipelineManager.endCameraRendering+=AfterCamera;
                try
                {
                    double limit=Time.realtimeSinceStartupAsDouble+.75;
                    while(rendered<2&&departureCamera&&sequence==departureSequence&&
                        Time.realtimeSinceStartupAsDouble<limit)yield return null;
                }
                finally{RenderPipelineManager.endCameraRendering-=AfterCamera;}
            }
            if (TraceLaunchEnabled) TraceLaunch($"departure coroutine resumed destination={destination} index={scene}");
            if(sequence!=departureSequence)
            {
                TraceLaunch("departure superseded before scene request");
                if(destination=="lobby")TraceRoomAdmission("Lobby departure superseded before scene request");
                yield break;
            }
            if(connectionGeneration!=generation||!Departing||networked&&!IsHost||stillCurrent!=null&&!stillCurrent())
            {
                TraceLaunch("departure canceled before scene request");
                if(destination=="lobby")TraceRoomAdmission("Lobby departure canceled before scene request");
                CancelDeparture();yield break;
            }
            bool failureReported=false;
            void Fail()
            {
                if(failureReported)return;failureReported=true;
                CancelDeparture();
                var lobby=IslandLobby.Persistent;
                if(lobby&&lobby.MatchResident&&!FindFirstObjectByType<CastlePlaySession>())lobby.ResumeAfterMatch();
                failed?.Invoke();
            }
            AsyncOperation load=null;
            try
            {
                if(networked)
                {
                    if(!LoadRoomScene(scene,destination,Fail))Fail();
                }
                else
                {
                    transitioning=true;
                    if (TraceLaunchEnabled) TraceLaunch($"local LoadSceneAsync enter index={scene}");
                    // Load in the background so the headset keeps drawing the white travel curtain.
                    load=SceneManager.LoadSceneAsync(scene);
                    if(load==null)throw new InvalidOperationException("scene "+scene+" is not in the build");
                    load.allowSceneActivation=false;
                    SceneTravel=load;
                }
            }
            catch(Exception error){Status="Could not load "+destination+": "+error.Message;Fail();}
            if(load==null)yield break;
            while(load.progress<.9f)yield return null;
            try
            {
                // The lobby hides its survivor only once the map is ready to take over.
                if(destination=="map")IslandLobby.Persistent?.ParkForMatch();
            }
            catch(Exception error){Status="Could not park the lobby: "+error.Message;}
            load.allowSceneActivation=true;
            TraceLaunch("local LoadSceneAsync activated");
        }
        // The latest local scene load started by a travel (read by checks).
        public AsyncOperation SceneTravel {get;private set;}
        internal bool TravelLocal(string sceneName,string destination,Func<bool> stillCurrent=null,Action failed=null)
        {
            for(int index=0;index<SceneManager.sceneCountInBuildSettings;index++)
                if(System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(index))==sceneName)
                    return BeginSceneDeparture(index,false,destination,failed,stillCurrent);
            Debug.LogError(sceneName+" must be enabled in the build.",this);return false;
        }
        internal bool TravelLocal(int index,string destination)=>index>=0&&BeginSceneDeparture(index,false,destination);
        public void CompleteDeparture(){departureSequence++;Departing=false;LaunchPending=false;transitioning=false;remoteDepartureActive=false;}
        void CancelDeparture()
        {
            if(!Departing)return;
            int sequence=departureSequence;
            departureSequence++;Departing=false;LaunchPending=false;transitioning=false;remoteDepartureActive=false;
            if(Connected&&IsHost)foreach(var player in Runner.ActivePlayers)
            {
                if(player==Runner.LocalPlayer)continue;
                try{Runner.SendReliableDataToPlayer(player,ReliableKey.FromInts(DepartureChannel,2,sequence,generation),Array.Empty<byte>());}
                catch(Exception error){Status="Could not cancel departure for a player: "+error.Message;}
            }
            IslandLobby.Current?.CancelMarinaArrivalCue();
            IslandLobby.Current?.CancelDeparture();
            GameEvents.RaiseEmoted(gameObject,"DepartureCancelled");
        }
    }
}
