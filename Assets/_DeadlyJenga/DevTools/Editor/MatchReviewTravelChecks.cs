using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CandyArt;
using DeadlyJenga.Presentation;
using DeadlyJenga.World.Hazards;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;
using Fusion.Photon.Realtime;
using DeadlyJenga.CandyAudio;
using P=DeadlyJenga.CastlePrototype.CastleLanProtocol;
using Object=UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad] public static class MatchReviewTravelChecks
    {
        const string Key="MatchReviewTravelChecks";
        static string Report=>ProjectPath.Report("MatchReviewTravel.txt");
        static int failures,errors;
        static MatchReviewTravelChecks()
        {
            EditorApplication.update+=()=>
            {
                if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
                var request=ProjectPath.Report("MatchReviewTravel.request");
                if(!File.Exists(request)||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
                File.Delete(request);Run();
            };
            EditorApplication.playModeStateChanged+=state=>
            {
                if(!SessionState.GetBool(Key,false))return;
                if(state==PlayModeStateChange.EnteredPlayMode)
                {
                    SessionState.SetBool(Key+"Entered",true);
                    failures=errors=0;Application.logMessageReceived+=Log;
                    EditorApplication.delayCall+=()=>{var go=new GameObject("Health and lobby checks");Object.DontDestroyOnLoad(go);go.AddComponent<MatchReviewTravelCheckDriver>().StartCoroutine(Guard());};
                }
                if(state==PlayModeStateChange.EnteredEditMode)
                {
                    bool warm = SessionState.GetBool(Key+"Warm",false);
                    // The collaboration package can cancel and retry the request while it finishes importing.
                    if (warm && !SessionState.GetBool(Key+"Entered",false)) return;
                    Time.timeScale=1;Application.logMessageReceived-=Log;SessionState.SetBool(Key,false);
                    if (!warm) { AssetDatabase.AllowAutoRefresh(); EditorApplication.UnlockReloadAssemblies(); }
                    var original=SessionState.GetString(Key+"Scene","");if(File.Exists(original))EditorSceneManager.OpenScene(original);
                    SessionState.SetBool(Key+"Board",false);
                    SessionState.SetBool(Key+"TimeSlip",false);
                    bool completed = SessionState.GetBool(Key+"Completed",false);
                    int exit = completed && failures == 0 && errors == 0 ? 0 : 2;
                    if (!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", "")))
                    {
                        Directory.CreateDirectory("Logs/Warm");
                        File.WriteAllText("Logs/Warm/exit.txt", exit.ToString());
                    }
                    else if (Application.isBatchMode) EditorApplication.Exit(exit);
                }
            };
        }
        [MenuItem("Tools/Deadly Jenga/Validation/Check Development Review and Lobby Travel")]
        public static void Run() => Start(false, false);

        public static void RunLocalResults() => Start(true, false);

        public static void RunPhotonProbe() => Start(false, true);

        static void Start(bool localResults, bool photonProbe)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode before this check.");
            string scope = localResults ? "Local results and lobby return" : photonProbe ?
                "Same-editor Photon probe" : "Development review, footprints and lobby travel integration";
            File.WriteAllText(Report, scope + "\n");
            SessionState.SetBool(Key + "LocalResults", localResults);
            SessionState.SetBool(Key + "PhotonProbe", photonProbe);
            SessionState.SetString(Key+"Scene",SceneManager.GetActiveScene().path);SessionState.SetBool(Key,true);
            bool warm = !string.IsNullOrEmpty(SessionState.GetString("DJWarm.id",""));
            SessionState.SetBool(Key+"Warm",warm);
            SessionState.SetBool(Key+"Entered",false);
            SessionState.SetBool(Key+"Completed",false);
            if (!warm) { EditorApplication.LockReloadAssemblies(); AssetDatabase.DisallowAutoRefresh(); }
            MatchSetup.FromLobby=false;MatchSetup.StartLocalSession=false;MatchSetup.ModeId="demo";MatchSetup.MapId="castle";
            EditorSceneManager.OpenScene(ProjectPath.Find(photonProbe ? "Lobby.unity" : "Game.unity"));
            EditorApplication.EnterPlaymode();
        }
        static void Log(string message,string trace,UnityEngine.LogType type)
        {
            if(type!=UnityEngine.LogType.Error&&type!=UnityEngine.LogType.Exception&&type!=UnityEngine.LogType.Assert)return;
            if(NetworkProjectConfig.Global.PeerMode==NetworkProjectConfig.PeerModes.Multiple&&message.EndsWith("PeerModes.Multiple requires a scene to be set in StartGameArgs.Scene. Set a scene or disable Multiple Peer mode in the NetworkProjectConfig.",StringComparison.Ordinal))
            {File.AppendAllText(Report,"EDITOR NOTE Headless extra Fusion peer has no scene; lobby poses and reliable transport are tested explicitly.\n");return;}
            if(message.StartsWith("[Package Manager Window]",StringComparison.Ordinal)){File.AppendAllText(Report,"EDITOR NOTE "+message+"\n");return;}
            errors++;File.AppendAllText(Report,"ERROR "+message+"\n"+trace+"\n");
        }
        static void Check(bool value,string label){File.AppendAllText(Report,(value?"PASS ":"FAIL ")+label+"\n");if(!value)throw new Exception(label);}
        static object Field(object target,string name)=>target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);
        static void Set(object target,string name,object value)=>target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(target,value);
        static object Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,args);
        public static void RunLobbyBoard()
        {
            if(!EditorApplication.ExecuteMenuItem("Tools/Deadly Jenga/Test Tsunami Forces"))
                throw new InvalidOperationException("Tsunami force fixture is unavailable.");
            SessionState.SetBool(Key+"Board",true);
            Run();
        }
        public static void RunTimeSlipBatch()
        {
            SessionState.SetBool(Key+"TimeSlip",true);
            Run();
        }
        static IEnumerator Guard()
        {
            var steps = new Stack<IEnumerator>();
            steps.Push(SessionState.GetBool(Key+"TimeSlip",false) ? CheckTimeSlip() :
                SessionState.GetBool(Key+"Board",false) ? CheckLobbyBoard() : CheckScene());
            while (steps.Count > 0)
            {
                bool next = false;
                object value = null;
                Exception caught = null;
                try
                {
                    var step = steps.Peek();
                    next = step.MoveNext();
                    if (next) value = step.Current;
                }
                catch (Exception error) { caught = error; }
                if (caught != null)
                {
                    failures++;
                    File.AppendAllText(Report, "FAIL " + caught + "\n");
                    // Unwind owning iterators so their room and subscriptions are cleaned up.
                    while (steps.Count > 0) (steps.Pop() as IDisposable)?.Dispose();
                    break;
                }
                if (!next) { steps.Pop(); continue; }
                if (value is IEnumerator nested) { steps.Push(nested); continue; }
                yield return value;
            }
            File.AppendAllText(Report,$"COMPLETE failures={failures}; errors={errors}. Headset visibility and comfort remain unverified.\n");
            SessionState.SetBool(Key+"Completed",true);
            EditorApplication.ExitPlaymode();
        }
        static IEnumerator Until(Func<bool> predicate,string label,float timeout=40)
        {float end=Time.realtimeSinceStartup+timeout;while(!predicate()&&Time.realtimeSinceStartup<end)yield return null;Check(predicate(),label);}
        static IEnumerator CheckTimeSlip()
        {
            var deadline=Time.realtimeSinceStartup+25;
            var session=Object.FindFirstObjectByType<CastlePlaySession>();
            while((!session||Services.World?.Blocks.Count<1||Services.Rewind?.Recorded<.4f||Services.Rewind==null)
                &&Time.realtimeSinceStartup<deadline)yield return null;
            var rewind=Services.Rewind;
            Check(session&&Services.World?.Blocks.Count>0&&rewind?.Recorded>=.4f,"Real solo Game has blocks and usable rewind history");
            session.ResetMap();
            Check(rewind.Recorded==0&&!rewind.Rewind(4),"Rebuild immediately invalidates the old blocks' history");
            Check(DemoDisasters.Prefabs.All(prefab=>prefab.name!="TimeSlip") && !Resources.Load<GameObject>("TimeSlip"),
                "Time Slip is absent from the disaster catalog and runtime resources");

            var block=Services.World.Blocks[0];
            block.isKinematic=true;
            var original=block.position;
            yield return new WaitForSeconds(.6f);
            block.position=original+Vector3.up*12;
            yield return new WaitForSeconds(.25f);
            Check(!DemoDisasters.ExecuteForMode(session,"TimeSlip"),"Mode launch rejects retired Time Slip even with recorded history");
            Check(block.position.y>original.y+10&&rewind.Rewind(4)&&rewind.Rewinding,
                "The underlying block timeline can still rewind after new history exists");
            deadline=Time.realtimeSinceStartup+15;
            while(rewind.Rewinding&&Time.realtimeSinceStartup<deadline)yield return null;
            Check(!rewind.Rewinding&&Vector3.Distance(block.position,original)<.3f,"Block rewind restores the recorded pose");

            yield return new WaitForSeconds(.5f);
            Check(rewind.Rewind(4)&&rewind.Rewinding,"The block timeline can rewind again after finishing");
            session.ResetMap();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Check(!rewind.Rewinding&&Services.World.Blocks[0]!=block,"Rebuilding during playback releases the rewind without touching the replacement castle");
        }
        static IEnumerator CheckLobbyBoard()
        {
            yield return new WaitForSecondsRealtime(1);
            var session=Object.FindFirstObjectByType<CastlePlaySession>();
            Check(session&&session.Modes,"Actual Game starts");
            Check(!Object.FindFirstObjectByType<BlockStressEngine>()&&!Object.FindFirstObjectByType<DeadlyJenga.Destruction.DestructionPresentation>()
                &&Services.World.Blocks.All(body=>!body||body.GetComponent<IBreakable>()==null),
                "Game has no active stress engine, crack art, or breakable castle block ability");
            Check(Services.Rewind!=null,"The block timeline is still available");
            var wavePrefab=Resources.Load<GameObject>("DemoDisasters/Tsunami");
            Check(wavePrefab,"Real tsunami prefab resolves");
            var wave=Object.Instantiate(wavePrefab).GetComponent<TsunamiHazard>();
            wave.randomDirection=false;wave.approachHeading=0;wave.warningTime=0;wave.affectPlayers=false;
            wave.offshoreDistance=0;wave.riseTime=.4f;
            var pushed=new HashSet<GameObject>();
            void Record(GameObject body,Vector3 force)
            {
                if(body&&body.layer==Layers.Block&&Vector3.Dot(force,Vector3.back)>0)pushed.Add(body);
            }
            GameEvents.Pushed+=Record;
            try
            {
                wave.Begin();
                float waveDeadline=Time.realtimeSinceStartup+15;
                while(pushed.Count==0&&wave.Active&&Time.realtimeSinceStartup<waveDeadline)yield return null;
                Check(pushed.Count>0,"Actual wave pushes physical blocks in Game");
                File.AppendAllText(Report,$"WAVE {pushed.Count} block receivers at first contact on {Services.World.GetType().Name}\n");
            }
            finally {GameEvents.Pushed-=Record;wave.End();Object.Destroy(wave.gameObject);}
            yield return new WaitForSeconds(.4f);
            var pools=Object.FindFirstObjectByType<CandySoakingPuddle>();
            Check(pools,"Ending the actual wave creates residual pools");
            var ocean=pools.GetComponentInParent<CandyEnvironment>().waterRenderer;
            var patches=pools.GetComponentsInChildren<MeshRenderer>();
            Check(patches.Length==9&&patches.All(patch=>patch.sharedMaterial==ocean.sharedMaterial),
                "Residual pools use the live ocean material");
            var waterProperties=new MaterialPropertyBlock();
            int poolMode=Shader.PropertyToID("_SoakingPool");
            ocean.GetPropertyBlock(waterProperties);
            Check(waterProperties.GetVector(poolMode).x==0,"The ocean remains in ocean mode");
            patches[0].GetPropertyBlock(waterProperties);
            Check(waterProperties.GetVector(poolMode).x==1&&waterProperties.GetVector(poolMode).z>0,
                "The pool applies its shallow edge and fade mode through per-renderer properties");
            session.ResetMap();
            session.SurvivorBots.AutoFill=false;
            session.SurvivorBots.Clear();
            for(int i=0;i<3;i++)Check(session.SurvivorBots.SpawnOne(),"Spawn actual participant "+i);
            var runtime=session.Modes;
            var rules=ModeSimulation.Defaults(GameModeKind.Survival);
            rules.automaticDisasters=false;rules.countdownSeconds=0;rules.victorySeconds=.2f;
            runtime.Configure(rules);runtime.StartRound();
            float deadline=Time.realtimeSinceStartup+15;
            while(runtime.Frame.phase!=RoundPhase.Playing&&Time.realtimeSinceStartup<deadline)yield return null;
            Check(runtime.Frame.phase==RoundPhase.Playing,"Real match enters Playing");
            session.developmentReviewTools=true;
            ((IMatchReviewControls)runtime).EndGame();
            deadline=Time.realtimeSinceStartup+15;
            while(runtime.Frame.phase!=RoundPhase.Results&&Time.realtimeSinceStartup<deadline)yield return null;
            Check(runtime.Frame.phase==RoundPhase.Results,"Real round reaches its results");
            yield return null;
            var frame=runtime.Frame;
            var expected=frame.players.Where(player=>player!=null&&!string.IsNullOrEmpty(player.name))
                .OrderByDescending(player=>player.metric).ThenBy(player=>player.id,StringComparer.Ordinal).First().name;
            runtime.ReturnToLobby();
            deadline=Time.realtimeSinceStartup+45;
            while((!IslandLobby.Current||!IslandLobby.Current.GetComponent<LobbyLastRoundBoard>())&&Time.realtimeSinceStartup<deadline)yield return null;
            Check(IslandLobby.Current,"Returned to the actual lobby");
            var board=IslandLobby.Current.GetComponent<LobbyLastRoundBoard>();
            Check(board,"Mayhem Marina built the last-match billboard");
            var first=board.GetComponentsInChildren<Text>().FirstOrDefault(text=>text.name=="Standing 1");
            Check(first&&first.text.StartsWith("1.  "+expected+"   ·",StringComparison.Ordinal),"Billboard retains the actual first-place results row after travel");
            File.AppendAllText(Report,"BOARD "+first.text+"\n");
            var screen=board.transform.Find("Last match billboard");
            var capture=new GameObject("Billboard capture camera").AddComponent<Camera>();
            var texture=new RenderTexture(1200,800,24);
            var pixels=new Texture2D(texture.width,texture.height,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;
            try
            {
                capture.enabled=false;
                capture.transform.position=screen.position-screen.forward*5-Vector3.up*.6f;
                capture.transform.LookAt(screen);
                capture.fieldOfView=42;
                capture.targetTexture=texture;
                capture.Render();
                RenderTexture.active=texture;
                pixels.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);
                pixels.Apply();
                File.WriteAllBytes(ProjectPath.Report("Marina-Last-Match-Billboard.png"),pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous;
                Object.Destroy(pixels);
                Object.Destroy(texture);
                Object.Destroy(capture.gameObject);
            }
        }
        static IEnumerator CheckScene()
        {
            if (SessionState.GetBool(Key + "PhotonProbe", false))
            {
                yield return CheckLobbyTransport();
                yield break;
            }
            yield return CheckLocalResults();
            if (SessionState.GetBool(Key + "LocalResults", false)) yield break;
            yield return CheckLobbyTransport();
            yield return CheckSoloDeparture();
        }

        static IEnumerator CheckLocalResults()
        {
            yield return new WaitForSeconds(1);
            var session=Object.FindFirstObjectByType<CastlePlaySession>();Check(session&&session.Modes,"Actual Game scene starts");
            session.SurvivorBots.AutoFill=false;session.SurvivorBots.Clear();
            for(int i=0;i<4;i++)Check(session.SurvivorBots.SpawnOne(),"Survivor bot spawns "+i);
            yield return new WaitForSeconds(.4f);
            var runtime=session.Modes;var rules=ModeSimulation.Defaults(GameModeKind.MurderMystery);
            rules.automaticDisasters=false;rules.countdownSeconds=0;rules.victorySeconds=.2f;
            runtime.Configure(rules);runtime.StartRound();
            yield return new WaitForSeconds(.25f);Time.timeScale=0;
            var review=(IMatchReviewControls)runtime;
            string murderer=review.PlayerInRole(MysteryRole.Murderer),sheriff=review.PlayerInRole(MysteryRole.Sheriff);
            Check(review.DevelopmentReviewEnabled&&review.CanEndGame&&murderer.Length>0&&sheriff.Length>0&&murderer!=sheriff,"Development review resolves both actual secret roles");
            var simulation=(ModeSimulation)Field(runtime,"simulation");
            session.developmentReviewTools=false;review.EndGame();review.WatchPlayer(murderer);
            Check(!review.DevelopmentReviewEnabled&&!review.CanEndGame&&review.PlayerInRole(MysteryRole.Murderer)==""&&simulation.Phase==RoundPhase.Playing&&!runtime.DemoSpectating,"Release switch denies role spoilers, watching and End Game even to the host");
            session.developmentReviewTools=true;
            foreach(string id in new[]{murderer,sheriff})
            {
                review.WatchPlayer(id);
                Check(id==runtime.LocalActorId?!runtime.DemoSpectating:runtime.DemoSpectating&&runtime.SpectatorRoot(runtime.OverrideCamera)==runtime.FindParticipantRoot(id),"Watch role selects that player's real first-person view: "+id);
            }
            runtime.SetDemoSpectating(false);
            Check(!runtime.CaptureFrameJson().Contains("developmentReview")&&!runtime.CaptureFrameJson().Contains("rolePreferences"),"Development review is absent from public match snapshots");
            var trailType=typeof(CandyMysteryTrails);var batchType=trailType.GetNestedType("Batch",BindingFlags.NonPublic);
            var oval=trailType.GetMethod("Oval",BindingFlags.Static|BindingFlags.NonPublic);
            foreach(var scale in new[]{Vector3.one,new Vector3(4,2,8)})
            {
                var root=new GameObject("Footprint size fixture");root.transform.localScale=scale;root.transform.position=new Vector3(10,20,30);root.transform.rotation=Quaternion.Euler(0,35,0);
                var batch=Activator.CreateInstance(batchType,true);batchType.GetField("root").SetValue(batch,root.transform);
                var rotation=Quaternion.identity;var point=root.transform.position;
                oval.Invoke(null,new[]{batch,(object)(point+Vector3.forward*.075f),rotation,Vector3.up,.092f,.12f});
                oval.Invoke(null,new[]{batch,(object)(point-Vector3.forward*.075f),rotation,Vector3.up,.07f,.045f});
                var vertices=(List<Vector3>)batchType.GetField("vertices").GetValue(batch);var bounds=new Bounds(root.transform.TransformPoint(vertices[0]),Vector3.zero);
                foreach(var vertex in vertices)bounds.Encapsulate(root.transform.TransformPoint(vertex));
                Check(Mathf.Abs(bounds.size.x-.184f)<.001f&&Mathf.Abs(bounds.size.z-.315f)<.001f,"Footprint stays actual foot size on block scale "+scale);
                var old=root.transform.TransformPoint(vertices[0]);root.transform.position+=Vector3.up*5;
                Check(Vector3.Distance(root.transform.TransformPoint(vertices[0]),old+Vector3.up*5)<.001f,"Footprint follows its moving block");Object.Destroy(root);
            }
            int roundEnded=0;Action ended=()=>roundEnded++;GameEvents.RoundEnded+=ended;
            review.EndGame();GameEvents.RoundEnded-=ended;
            Check(runtime.Frame.phase==RoundPhase.Victory&&roundEnded==1&&runtime.LatestReport!=null,"End Game uses real victory event and captures the normal post-game report");
            var results = session.GetComponent<CandyResultsHud>();
            Check(results, "The live match has its normal results HUD");
            yield return Until(() => CandyDeathOverlay.GameOverActive, "GAME OVER appears during Victory", 5);
            Check(!(bool)Field(results,"visible"), "Results stay hidden during GAME OVER");
            simulation.Tick(.3f);Set(runtime,"nextSample",0f);Call(runtime,"Update");
            yield return Until(() => runtime.Frame.phase == RoundPhase.Results, "Victory advances to Results", 5);
            yield return Until(() => !CandyDeathOverlay.GameOverActive, "The unscaled GAME OVER cue finishes", 5);
            yield return Until(() => (bool)Field(results,"visible") && session.MenuOpen,
                "Normal results screen opens after victory", 5);
            Call(results,"Act",0);Check(simulation.Phase==RoundPhase.Countdown&&!session.MenuOpen,"Stay / Next Round starts the normal new-round path");
            Time.timeScale=1;runtime.ReturnToLobby();yield return Until(()=>IslandLobby.Current,"Return to Lobby uses actual scene flow");
            yield return Until(() => Services.Session == IslandLobby.Current && IslandLobby.Current.Player?.ViewCamera?.isActiveAndEnabled == true,
                "The returned local lobby has a live player camera");
            Check(IslandLobby.Current.Room && !IslandLobby.Current.Room.Connected,
                "The local results and lobby return used no Photon room");
        }

        static IEnumerator CheckLobbyTransport()
        {
            yield return Until(() => IslandLobby.Current && IslandLobby.Current.Room,
                "The actual lobby scene and room control are ready");
            var lobby = IslandLobby.Current;
            var room = lobby.Room;
            Check(!room.Connected, "Photon probe starts from a local lobby");
            lobby.SelectMap("castle");lobby.SelectMode("demo");
            var config=NetworkProjectConfig.Global;var previous=config.PeerMode;NetworkRunner probe=null;
            try
            {
                config.PeerMode=NetworkProjectConfig.PeerModes.Multiple;
                var host=room.Host();yield return Until(()=>host.IsCompleted,"Photon host completes startup",50);if(host.IsFaulted)throw host.Exception;
                Check(room.IsHost,"Actual production Photon room hosts successfully: "+room.Status);
                var probeObject=new GameObject("Development travel client probe");Object.DontDestroyOnLoad(probeObject);probe=probeObject.AddComponent<NetworkRunner>();
                bool departure=false;int states=0;
                var callbacks=new NetworkDelegates();
                callbacks.OnReliableDataReceived=(runner,source,key,data)=>
                {
                    key.GetInts(out int channel,out int kind,out int serial,out _);
                    if(channel==0x44455054&&kind==1&&data.Length==4)departure=BitConverter.ToSingle(data.ToArray(),0)>0;
                    if(channel==0x49534C44&&kind==3){states++;runner.SendReliableDataToServer(ReliableKey.FromInts(channel,4,serial,0),Array.Empty<byte>());}
                };
                probe.AddCallbacks(callbacks);
                var app = PhotonAppSettings.Global.AppSettings.GetCopy();
                app.FixedRegion = room.Region;
                app.AppVersion = (string)Call(room, "RoomProtocol", app.AppVersion);
                long userKey = BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0) | 1L;
                string userId = userKey.ToString("X16", System.Globalization.CultureInfo.InvariantCulture);
                var join = probe.StartGame(new StartGameArgs
                {
                    GameMode = GameMode.Client,
                    SessionName = room.Code,
                    EnableClientSessionCreation = false,
                    CustomPhotonAppSettings = app,
                    Config = IslandRoomConnection.MigrationConfig(),
                    PlayerUniqueId = userKey,
                    AuthValues = new Photon.Realtime.AuthenticationValues(userId),
                    Scene = new NetworkSceneInfo(),
                    SceneManager = probeObject.AddComponent<NetworkSceneManagerDefault>()
                });
                yield return Until(() => join.IsCompleted, "Second Photon runner finishes connection attempt", 50);
                if (join.IsFaulted) throw join.Exception;
                Check(join.Result.Ok, "Same-editor second Photon runner joins the real room: " + join.Result.ShutdownReason);
                yield return Until(() => room.HumanCount == 2 && !probe.LocalPlayer.IsNone &&
                    room.Runner.GetPlayerUserId(probe.LocalPlayer) == userId, "Host sees the distinct authenticated guest", 15);
                float readyDeadline = Time.realtimeSinceStartup + 30;
                while (states < 2 && Time.realtimeSinceStartup < readyDeadline)
                {
                    if (states == 0)
                        probe.SendReliableDataToServer(ReliableKey.FromInts(0x49534C44,1,0,0),Array.Empty<byte>());
                    yield return new WaitForSecondsRealtime(.5f);
                }
                Check(states >= 2, "Same-editor guest acknowledges lobby setup and receives a subsequent state");
                room.Launch();yield return Until(()=>room.Departing,"Host starts synchronized departure");
                yield return Until(()=>departure,"Departure packet reaches the second actual Fusion peer",1);
                Call(room,"CancelDeparture");yield return null;
                Check(!room.Departing&&!room.LaunchPending&&lobby.Player.transform.position.y<5,"Cancelled departure restores the lobby and its character");
                var stop=probe.Shutdown();yield return Until(()=>stop.IsCompleted,"Probe shuts down");Object.Destroy(probeObject);probe=null;
                var leave=room.Leave();yield return Until(()=>leave.IsCompleted&&!room.Connected,"Host room closes cleanly");
            }
            finally
            {
                if(probe){_=probe.Shutdown();Object.Destroy(probe.gameObject);}
                if (room && room.Connected) _ = room.Leave();
                config.PeerMode = previous;
            }
        }

        static IEnumerator CheckSoloDeparture()
        {
            yield return new WaitForSecondsRealtime(1);
            var lobby=IslandLobby.Current;var room=lobby.Room;lobby.SelectMap("castle");lobby.SelectMode("demo");
            float baseY=lobby.Player.transform.position.y;int departures=0;Action<float> flight=seconds=>departures++;GameEvents.DepartureStarted+=flight;
            room.Launch();yield return Until(()=>room.Departing,"Solo start counts down, then departs",6);
            Check(lobby.Player.InputSuspended,"Solo start pauses controls and begins flight rather than loading abruptly");
            yield return new WaitForSecondsRealtime(.5f);
            Check(IslandLobby.Current&&lobby.Player.transform.position.y>baseY+10&&lobby.Player.InputSuspended,"Lobby survivor actually launches upward");
            var curtain=Object.FindFirstObjectByType<CandySessionTravel>();Check(curtain,"Persistent white liquid transition exists");
            // The old "liquid" material is gone: the beam columns rise, then the curtain's white fade covers the load.
            Check(Object.FindObjectsByType<CandySummoningColumn>(FindObjectsSortMode.None).Length>0&&!curtain.Arriving,"Beam columns rise before map load");
            yield return Until(()=>curtain&&curtain.FadeAmount>.95f,"White curtain covers view before map load",3);
            yield return Until(()=>Object.FindFirstObjectByType<CastlePlaySession>(),"Departure loads the selected real Game scene");
            yield return Until(()=>CandyAudioEngine.Instance&&CandyAudioEngine.Instance.GetComponentsInChildren<AudioSource>().Any(a=>a.clip&&a.clip.name.Contains("SpawnSlam")&&a.isPlaying),"Arrival plays the original candy slam through the pooled audio engine",2);
            yield return Until(()=>!room.Departing&&!Object.FindFirstObjectByType<CandySessionTravel>(),"Arrival reveal finishes",15);GameEvents.DepartureStarted-=flight;
            var session=Object.FindFirstObjectByType<CastlePlaySession>();
            Check(departures==1&&!room.Departing&&!Object.FindFirstObjectByType<CandySessionTravel>(),"Arrival clears departure state and removes the white curtain");
            Check(!(bool)Field(session,"travelInputHeld"),"Arrival restores input after the reveal");
            Check(errors==0,"No gameplay errors during integration");
        }
    }
    public sealed class MatchReviewTravelCheckDriver:MonoBehaviour {}
}

