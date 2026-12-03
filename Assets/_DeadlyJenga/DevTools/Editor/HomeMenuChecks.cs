using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Presentation;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
using LogType=UnityEngine.LogType;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad] public static class HomeMenuChecks
    {
        const string Key="HomeMenu.Checks";
        static IEnumerator run;
        static readonly Stack<IEnumerator> steps=new Stack<IEnumerator>();
        static int errors;
        static NetworkRunner probe;
        static NetworkProjectConfig.PeerModes oldPeer;
        static bool peerChanged;
        static string Report=>ProjectPath.Report("HomeMenuChecks.txt");
        [Serializable] sealed class Saved { public SceneSetup[] scenes;public string map,mode;public int population; }
        static HomeMenuChecks(){EditorApplication.update+=Tick;EditorApplication.playModeStateChanged+=State;}
        static void Tick()
        {
            if(run==null)
            {
                if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
                string request=ProjectPath.Report("HomeMenuChecks.request");
                if(!File.Exists(request)||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
                if(File.ReadAllText(request).Trim()!=System.Diagnostics.Process.GetCurrentProcess().Id.ToString())return;
                File.Delete(request);
                try { Start(); }catch(Exception error){File.AppendAllText(Report,error+"\n");}
                return;
            }
            try
            {
                if(steps.Count==0)steps.Push(run);
                while(steps.Count>0)
                {
                    var step=steps.Peek();
                    if(!step.MoveNext()){(step as IDisposable)?.Dispose();steps.Pop();continue;}
                    if(step.Current is IEnumerator nested){steps.Push(nested);continue;}
                    return;
                }
            }
            catch(Exception error){errors++;File.AppendAllText(Report,"FAIL "+error+"\n");}
            while(steps.Count>0)(steps.Pop() as IDisposable)?.Dispose();run=null;
            if(peerChanged){NetworkProjectConfig.Global.PeerMode=oldPeer;peerChanged=false;}
            Application.logMessageReceived-=Log;
            File.AppendAllText(Report,"COMPLETE; logged errors="+errors+". Desktop Editor; headset and separate-device networking not tested.\n");
            EditorApplication.ExitPlaymode();
        }
        public static void RunPlayEntryBatch()
        {
            SessionState.SetBool(Key+"PlayEntryOnly",true);
            if(string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));
            Start();
        }
        public static void RunHostedPlayBatch()
        {
            SessionState.SetBool(Key+"HostedPlayOnly",true);
            if(string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));
            Start();
        }
        public static void RunVipQuickPlayBatch() => StartQuickPlayCheck(false);
        public static void RunLanternQuickPlayBatch() => StartQuickPlayCheck(true);

        public static void RunLanternRimApproachBatch()
        {
            SessionState.SetBool(Key+"LanternRimApproach",true);
            RunLanternQuickPlayBatch();
        }

        public static void RunLanternPerchRulesBatch()
        {
            SessionState.SetBool(Key+"LanternPerchRules",true);
            RunLanternQuickPlayBatch();
        }

        public static void RunLanternElevatedApproachBatch()
        {
            SessionState.SetBool(Key+"LanternElevatedApproach",true);
            RunLanternQuickPlayBatch();
        }

        static readonly List<MatchModeRuntime.LanternPerchWork> LanternPerchSamples =
            new List<MatchModeRuntime.LanternPerchWork>(16);

        public static void RunLanternShrinePerchProfileBatch()
        {
            SessionState.SetBool(Key+"LanternElevatedApproach",true);
            StartLanternPerchProfile("mode-ninja-temple");
        }
        public static void RunLanternOriginalPerchProfileBatch() => StartLanternPerchProfile("mode-ninja-temple-original");

        static void StartLanternPerchProfile(string map)
        {
            SessionState.SetString(Key+"LanternProfileMap",map);
            RunLanternQuickPlayBatch();
        }

        static void RecordLanternPerch(MatchModeRuntime.LanternPerchWork sample) => LanternPerchSamples.Add(sample);

        static void StartQuickPlayCheck(bool lantern)
        {
            SessionState.SetBool(Key+"LanternQuickPlay", lantern);
            SessionState.SetBool(Key+"VipQuickPlayOnly",true);
            if(string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));
            Start();
        }
        public static void RunVipQuickPlayPressureBatch()
        {
            BotObjectiveContractChecks.Run();
            if (!BotObjectiveContractChecks.LastPassed) throw new InvalidOperationException("VIP scouting objective contracts failed.");
            SessionState.SetBool(Key+"VipPressure",true);
            RunVipQuickPlayBatch();
        }
        public static void RunNaturalWeaponSwapBatch()
        {
            SessionState.SetBool(Key+"NaturalWeaponSwapOnly",true);
            if(string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));
            Start();
        }
        public static void RunControlledLootWeaponSwapBatch()
        {
            SessionState.SetBool(Key+"ControlledSwapLoot",true);
            RunNaturalWeaponSwapBatch();
        }
        public static void RunControlledStationWeaponSwapBatch()
        {
            SessionState.SetBool(Key+"ControlledSwapStation",true);
            RunControlledLootWeaponSwapBatch();
        }
        public static void RunWardrobeExitBatch()
        {
            SessionState.SetBool(Key+"WardrobeExitOnly",true);
            if(string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));
            Start();
        }
        public static void RunQuestFlowBatch()
        {
            SessionState.SetBool(Key+"QuestOffline",true);
            if(string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));
            Start();
        }
        public static void Start()
        {
            var scenes=EditorSceneManager.GetSceneManagerSetup();
            if(scenes.Any(s=>s.isLoaded&&(string.IsNullOrEmpty(s.path)||SceneManager.GetSceneByPath(s.path).isDirty)))throw new InvalidOperationException("Unsaved scenes left untouched.");
            if(!ValidationRunGate.TryAcquire(Key))throw new InvalidOperationException("Another validation is running.");
            SessionState.SetString(Key+"Saved",JsonUtility.ToJson(new Saved{scenes=scenes,map=MatchSetup.MapId,mode=MatchSetup.ModeId,population=MatchSetup.BotTarget}));
            File.WriteAllText(Report,"Home integration checks started "+DateTime.Now.ToString("O")+"\n");
            SessionState.SetBool(Key,true);EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));EditorApplication.EnterPlaymode();
        }
        static void State(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Key,false))
            {
                SessionState.SetBool(Key,false);SessionState.SetBool(Key+"Running",true);errors=0;
                EditorApplication.LockReloadAssemblies();AssetDatabase.DisallowAutoRefresh();Application.logMessageReceived+=Log;run=Validate();
            }
            if(state==PlayModeStateChange.EnteredEditMode&&SessionState.GetBool(Key+"Running",false))
            {
                SessionState.SetBool(Key+"Running",false);Application.logMessageReceived-=Log;run=null;
                AssetDatabase.AllowAutoRefresh();EditorApplication.UnlockReloadAssemblies();
                var saved=JsonUtility.FromJson<Saved>(SessionState.GetString(Key+"Saved",""));
                MatchSetup.MapId=saved.map;MatchSetup.ModeId=saved.mode;MatchSetup.BotTarget=saved.population;
                bool observedQuickPlay=SessionState.GetBool(Key+"VipQuickPlayOnly",false) ||
                    SessionState.GetBool(Key+"NaturalWeaponSwapOnly",false);
                try
                {
                    EditorSceneManager.RestoreSceneManagerSetup(saved.scenes);
                }
                catch (Exception error) when (observedQuickPlay)
                {
                    errors++;
                    File.AppendAllText(Report,"FAIL restoring Quick Play fixture setup: "+error+"\n");
                }
                finally { ValidationRunGate.Release(Key); }
                if(SessionState.GetBool(Key+"QuestOffline",false)||SessionState.GetBool(Key+"PlayEntryOnly",false)||
                    SessionState.GetBool(Key+"HostedPlayOnly",false)||SessionState.GetBool(Key+"WardrobeExitOnly",false)||
                    observedQuickPlay)
                {
                    SessionState.SetBool(Key+"PlayEntryOnly",false);
                    SessionState.SetBool(Key+"HostedPlayOnly",false);
                    SessionState.SetBool(Key+"QuestOffline",false);
                    SessionState.SetBool(Key+"WardrobeExitOnly",false);
                    SessionState.SetBool(Key+"LanternQuickPlay",false);
                    SessionState.SetBool(Key+"LanternRimApproach",false);
                    SessionState.SetBool(Key+"LanternPerchRules",false);
                    SessionState.SetBool(Key+"LanternElevatedApproach",false);
                    string profileMap = SessionState.GetString(Key+"LanternProfileMap","");
                    SessionState.EraseString(Key+"LanternProfileMap");
                    MatchModeRuntime.LanternPerchMeasured -= RecordLanternPerch;
                    if (profileMap.Length > 0) WriteLanternPerchProfile(profileMap);
                    SessionState.SetBool(Key+"VipQuickPlayOnly",false);
                    SessionState.SetBool(Key+"VipPressure",false);
                    SessionState.SetBool(Key+"NaturalWeaponSwapOnly",false);
                    SessionState.SetBool(Key+"ControlledSwapLoot",false);
                    SessionState.SetBool(Key+"ControlledSwapStation",false);
                    int result=errors==0?0:2;
                    if (observedQuickPlay && !string.IsNullOrEmpty(SessionState.GetString("DJWarm.id","")))
                    {
                        foreach (string line in File.ReadLines(Report))
                            if (line.StartsWith("PASS ",StringComparison.Ordinal) ||
                                line.StartsWith("FAIL ",StringComparison.Ordinal) ||
                                line.StartsWith("COMPLETE",StringComparison.Ordinal))
                                Debug.Log(line);
                        Directory.CreateDirectory("Logs/Warm");
                        File.WriteAllText("Logs/Warm/exit.txt",result.ToString());
                    }
                    else EditorApplication.Exit(result);
                }
            }
        }
        static void Log(string message,string trace,LogType type)
        {
            if(message.Contains("PeerModes.Multiple requires a scene")){File.AppendAllText(Report,"Transport fixture diagnostic: "+message+"\n");return;}
            if(type==LogType.Error||type==LogType.Assert||type==LogType.Exception){errors++;File.AppendAllText(Report,"ERROR "+message+"\n"+trace+"\n");}
        }
        static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);File.AppendAllText(Report,"PASS "+message+"\n");}
        static IEnumerator Until(Func<bool> condition,string message,float seconds=45)
        {
            float deadline=Time.realtimeSinceStartup+seconds;
            while(!condition()&&Time.realtimeSinceStartup<deadline)yield return null;
            Require(condition(),message);
        }
        static IEnumerator Task(System.Threading.Tasks.Task task,string message)
        {yield return Until(()=>task.IsCompleted,message);if(task.IsFaulted)throw task.Exception;}
        static IEnumerator VerifyWardrobeEscape(IslandLobbyView wardrobe)
        {
            Require(wardrobe.WardrobeOpen,"Wardrobe is ready to receive Escape");
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var routing = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return null;
                yield return null;
                keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(UnityEngine.InputSystem.Key.Escape));
                yield return Until(() => keyboard.escapeKey.isPressed,"The editor forwards the synthetic Escape to the game",5);
                yield return Until(() => !wardrobe.WardrobeOpen,"Escape closes the wardrobe",5);
                yield return null;
                var lobby = IslandLobby.Current;
                Require(!lobby.MenuOpen&&!lobby.Player.InputSuspended,
                    "Escape does not also open the lobby menu or suspend movement");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = background;
            }
        }
        static IEnumerator VerifyQuickPlay(HomeSession home)
        {
            if (SessionState.GetBool(Key+"LanternQuickPlay", false))
            {
                home.Demo();
                yield return Until(() => IslandLobby.Current && IslandLobby.Current.CanStart, "Developer lobby opens for Shadow Lantern", 60);
                var lobby = IslandLobby.Current;
                Require(lobby.SelectMode("ninja"), "Lobby offers Shadow Lantern");
                var profileMap = SessionState.GetString(Key+"LanternProfileMap","");
                string selectedMap = string.IsNullOrEmpty(profileMap) ? "mode-ninja-temple" : profileMap;
                Require(lobby.SelectMap(selectedMap), "Lobby offers the selected Ninja Temple for Shadow Lantern");
                if (profileMap.Length > 0)
                {
                    LanternPerchSamples.Clear();
                    MatchModeRuntime.LanternPerchMeasured += RecordLanternPerch;
                }
                lobby.StartOrCancel();
                CastlePlaySession lanternMatch = null;
                yield return Until(() =>
                {
                    lanternMatch = Object.FindFirstObjectByType<CastlePlaySession>();
                    var current = lanternMatch?.Modes?.Frame;
                    return current?.rules?.mode == GameModeKind.Ninja && current.phase == RoundPhase.Playing;
                }, "Lobby starts a live Shadow Lantern round", 75);
                Require(MatchSetup.MapId == selectedMap, "Shadow Lantern started on the selected map");
                if (SessionState.GetBool(Key+"LanternRimApproach",false))
                    yield return ObserveLanternRimApproach(lanternMatch);
                else if (SessionState.GetBool(Key+"LanternElevatedApproach",false))
                    yield return ObserveElevatedLantern(lanternMatch);
                else if (profileMap.Length > 0)
                    yield return ObserveLanternPerchCost(lanternMatch);
                else
                    yield return ObserveLanternScore(lanternMatch);
                yield break;
            }
            const string modeName = "VIP";
            const string mapId = "mode-tickets";
            int mode = Array.IndexOf(home.QuickPlayModes, modeName);
            Require(mode >= 0, "Quick Play exposes " + modeName + " in its normal mode list");
            home.SelectQuickPlayMode(mode);
            string mapTitle = IslandRoomConnection.Instance.Catalog.maps.First(m => m.id == mapId).title;
            int map = Array.IndexOf(home.QuickPlayMaps, mapTitle);
            Require(map >= 0, modeName + " exposes " + mapTitle);
            home.StartQuickPlay(map);
            CastlePlaySession match = null;
            float deadline = Time.realtimeSinceStartup + 75;
            while (Time.realtimeSinceStartup < deadline)
            {
                match = Object.FindFirstObjectByType<CastlePlaySession>();
                var phase = RoomGameExperience.Current?.GamePhase;
                if (phase == RoomGamePhase.Failed || phase == RoomGamePhase.Playing &&
                    match?.Modes?.Frame?.phase == RoundPhase.Playing) break;
                yield return null;
            }
            var room = RoomGameExperience.Current;
            var frame = match?.Modes?.Frame;
            string details = $"room={room?.GamePhase}/{room?.GameStatus} profile={room?.ProfileId} " +
                $"map={MatchSetup.MapId} mode={frame?.rules?.mode}/{frame?.phase} " +
                $"bots={match?.SurvivorBots?.Count}/{match?.SurvivorBots?.TargetPopulation} status={match?.SurvivorBots?.Status}";
            Require(room?.GamePhase == RoomGamePhase.Playing && room.ProfileId == "play:vip/mode-tickets" &&
                frame?.rules?.mode == GameModeKind.Vip && frame.phase == RoundPhase.Playing, "Ordinary Play starts the actual VIP round. " + details);
            int[] teams = frame.players.Where(p => p.isVip && p.alive).Select(p => p.team).OrderBy(team => team).ToArray();
            Require(frame.players.Count(p => p.alive && p.bot) == 11 && frame.players.Count(p => p.alive && !p.bot) == 1,
                "Solo VIP Quick Play fills eleven real bots. " + details);
            Require(teams.SequenceEqual(new[] { 0, 1 }), "Ordinary startup designates a living VIP for each team");
            if (SessionState.GetBool(Key+"VipPressure",false))
                yield return ObserveVipPressure(match);
        }
        sealed class RoundObservation
        {
            readonly float lastSimulatedSecond;
            float progressAt, progressDeadline;

            public RoundObservation(MatchFrame initial, float grace)
            {
                lastSimulatedSecond = Mathf.Max(initial.elapsed, initial.rules.roundSeconds) + grace;
                progressAt = initial.elapsed;
                progressDeadline = Time.realtimeSinceStartup + grace;
            }

            public bool Advancing(float elapsed)
            {
                if (elapsed >= progressAt + 1)
                {
                    progressAt = elapsed;
                    progressDeadline = Time.realtimeSinceStartup + 75;
                }
                return elapsed <= lastSimulatedSecond && Time.realtimeSinceStartup <= progressDeadline;
            }
        }

        static void WriteLanternPerchProfile(string map)
        {
            using var report = new StreamWriter(ProjectPath.Report("LanternPerchCost.csv"));
            report.WriteLine("map,opening,sim,bodies,ringRays,lowRays,raisedRays,validationRays,rayCount,clearanceQueries,selectedY,milliseconds,maxSliceMilliseconds,slices,maxSliceQueries");
            foreach (var entry in LanternPerchSamples)
            {
                int rays = entry.ringRays + entry.lowRays + entry.raisedRays + entry.validationRays;
                report.WriteLine(FormattableString.Invariant(
                    $"{map},{entry.opening},{entry.elapsed:F3},{entry.bodies},{entry.ringRays},{entry.lowRays},{entry.raisedRays},{entry.validationRays},{rays},{entry.clearanceQueries},{entry.height:F3},{entry.milliseconds:F5},{entry.maxSliceMilliseconds:F5},{entry.slices},{entry.maxSliceQueries}"));
            }
        }

        static IEnumerator ObserveLanternPerchCost(CastlePlaySession match)
        {
            var observation = new RoundObservation(match.Modes.Frame, 40);
            while (match && match.Modes.Frame is { phase: RoundPhase.Playing } frame &&
                frame.elapsed < 150 && observation.Advancing(frame.elapsed) &&
                LanternPerchSamples.Count(sample => !sample.opening) < 3)
                yield return null;
            int active = LanternPerchSamples.Count(sample => !sample.opening);
            Require(LanternPerchSamples.Exists(sample => sample.opening), "Recorded the actual opening perch search");
            Require(active >= 1, $"Recorded {active} actual later perch searches");
        }

        static IEnumerator ObserveLanternRimApproach(CastlePlaySession match)
        {
            Require(match.Player is CastleSurvivor player && !player.externallyDriven && !player.IsVR,
                "A real desktop player starts at the ordinary Ninja Temple rim");
            var motor = (CastleSurvivor)match.Player;
            yield return Until(() => motor && motor.Grounded, "Ordinary player lands on their actual spawn support", 12);
            var spawn = motor.FootPosition;
            var opening = match.Modes.Frame.lantern.position;
            Require(opening.y - spawn.y > 18, FormattableString.Invariant(
                $"Unmodified round starts with its high perch. Spawn={spawn:F3} lantern={opening:F3}"));
            using var trace = new StreamWriter(ProjectPath.Report("LanternRimApproach.csv"));
            using var links = new StreamWriter(ProjectPath.Report("LanternRimLinks.csv"));
            trace.WriteLine("sim,actor,x,y,z,grounded,support,sinking,climbing,goal,traverse");
            links.WriteLine("sim,actor,index,x,y,z,floor,water,support,normalY,island,hasRoom,safeLanding,link,route");
            const string modeKey = "DeadlyJenga.PreferredControlMode";
            bool hadControlMode = PlayerPrefs.HasKey(modeKey);
            int savedControlMode = PlayerPrefs.GetInt(modeKey);
            var savedSettings = InputSystem.settings;
            var savedFlags = savedSettings.hideFlags;
            var testSettings = Object.Instantiate(savedSettings);
            testSettings.hideFlags = HideFlags.HideAndDontSave;
            testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            savedSettings.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            InputSystem.settings = testSettings;
            PlayerPrefs.SetInt(modeKey, 4);
            var pad = InputSystem.AddDevice<Gamepad>();
            match.SendMessage("OnApplicationFocus", true);
            match.SetMenu(false);
            float nextPlayerSample = 0, nextNpcProbe = 0, closest = float.PositiveInfinity, walk = 0;
            float nextJump = 1.8f, holdJumpUntil = 0;
            bool triedRoof = false, sawFloorAttempt = false, witnessedRoof = false, sentInput = false;
            var observation = new RoundObservation(match.Modes.Frame, 60);
            try
            {
                while (match && match.Modes.Frame is { phase: RoundPhase.Playing } frame && observation.Advancing(frame.elapsed))
                {
                    var feet = motor.FootPosition;
                    bool towardRoof = frame.elapsed < 70 && motor.Alive && !witnessedRoof;
                    var objective = Vector3.ProjectOnPlane(opening - feet, Vector3.up);
                    if (towardRoof)
                    {
                        var forward = Vector3.ProjectOnPlane(motor.transform.forward, Vector3.up);
                        var local = motor.transform.InverseTransformDirection(objective.normalized);
                        float yaw = Vector3.SignedAngle(forward, objective, Vector3.up);
                        if (motor.Grounded && frame.elapsed >= nextJump)
                        {
                            nextJump = frame.elapsed + .40f;
                            var lead = feet + objective.normalized * .85f;
                            if (!CastleBotNavigation.Walkable(motor, feet, lead))
                            {
                                holdJumpUntil = frame.elapsed + .8f;
                                nextJump = frame.elapsed + 1.3f;
                            }
                        }
                        bool jump = motor.Climbing || frame.elapsed < holdJumpUntil;
                        var state = new GamepadState
                        {
                            leftStick = Vector2.ClampMagnitude(new Vector2(local.x, local.z), 1),
                            rightStick = new Vector2(Mathf.Clamp(yaw / 40, -1, 1), 0)
                        };
                        InputSystem.QueueStateEvent(pad, state.WithButton(GamepadButton.South, jump));
                        pad.MakeCurrent();
                        sentInput = true;
                        triedRoof |= jump;
                        walk = Mathf.Max(walk, Vector3.ProjectOnPlane(feet - spawn, Vector3.up).magnitude);
                        closest = Mathf.Min(closest, objective.magnitude);
                        witnessedRoof |= motor.Grounded && Vector3.Distance(feet + Vector3.up * .75f, opening) < 1.8f;
                        if (frame.elapsed >= nextPlayerSample)
                        {
                            nextPlayerSample = frame.elapsed + .25f;
                            string activity = FormattableString.Invariant(
                                $"{motor.ActionStatus} menu={match.MenuOpen} paused={motor.InputSuspended} focus={motor.HasInputFocus} pad={pad.leftStick.ReadValue():F2}");
                            WriteLanternApproach(trace, frame.elapsed, motor, "opening-roof", activity);
                            if ((frame.elapsed < .8f || !motor.Grounded) && Services.World is { } world)
                                WriteLanternLinks(links, frame.elapsed, motor, feet, feet + objective.normalized * 6, world);
                        }
                    }
                    else if (sentInput)
                    {
                        InputSystem.QueueStateEvent(pad, new GamepadState());
                        sentInput = false;
                    }
                    if (frame.elapsed >= nextNpcProbe && frame.lantern is { } light &&
                        Services.World is { } map && light.position.y < 3 && light.position.z > 24)
                    {
                        nextNpcProbe = frame.elapsed + 1f;
                        foreach (var member in match.SurvivorBots.Members)
                        {
                            if (!member || !member.TryGetComponent<CastleBotBrain>(out var bot) ||
                                bot.ObjectiveId != "grab/lantern" ||
                                Vector3.Distance(bot.Motor.FootPosition, light.position) > 14) continue;
                            sawFloorAttempt = true;
                            WriteLanternApproach(trace, frame.elapsed, bot.Motor, bot.ObjectiveId,
                                bot.MovementState + " " + bot.StationaryReason);
                            WriteLanternLinks(links, frame.elapsed, bot.Motor,
                                bot.Motor.FootPosition, light.position - Vector3.up * .75f, map);
                        }
                    }
                    yield return null;
                }
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
                InputSystem.settings = savedSettings;
                savedSettings.hideFlags = savedFlags;
                Object.Destroy(testSettings);
                if (hadControlMode) PlayerPrefs.SetInt(modeKey, savedControlMode);
                else PlayerPrefs.DeleteKey(modeKey);
            }
            Require(triedRoof && walk > 1, FormattableString.Invariant(
                $"Actual pad input moved the normal player {walk:F2}m from spawn. Minimum rooftop horizontal gap {closest:F2}m; reached roof={witnessedRoof}"));
            Require(sawFloorAttempt, "The ordinary cycle presented a low perch and a real NPC attempted to approach it");
            Require(witnessedRoof, "Normal player motor reaches the original elevated perch from ordinary spawn");
        }

        static void WriteLanternApproach(StreamWriter trace, float elapsed, CastleSurvivor motor, string goal, string activity)
        {
            var p = motor.FootPosition;
            var contact = motor.StandingSurface;
            trace.WriteLine(FormattableString.Invariant(
                $"{elapsed:F3},{motor.ActorId},{p.x:F3},{p.y:F3},{p.z:F3},{motor.Grounded},{Csv(contact ? contact.name : "")},{motor.Sinking},{motor.Climbing},{Csv(goal)},{Csv(activity)}"));
        }

        static void WriteLanternLinks(StreamWriter report, float elapsed, CastleSurvivor motor, Vector3 from, Vector3 target, IWorldQuery world)
        {
            int solids = CastleBotNavigation.QueryMask;
            var rules = ModeActorRuleView.Read(MatchRuntime.Current, motor.gameObject);
            Vector3 previous = from;
            int slices = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(from, target) / .65f), 1, 24);
            for (int i = 0; i <= slices; i++)
            {
                var at = Vector3.Lerp(from, target, i / (float)slices);
                bool hit = Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out var ground, 3, solids, QueryTriggerInteraction.Ignore);
                if (hit) at = ground.point;
                var route = CastleBotRoute.Walk;
                bool room = hit && CastleBotNavigation.Room(motor, at + Vector3.up * .035f);
                bool landing = hit && CastleBotNavigation.Landing(motor, at, out _);
                bool link = i > 0 && landing && CastleBotNavigation.TryLink(motor, previous, at, out route, out _);
                report.WriteLine(FormattableString.Invariant(
                    $"{elapsed:F3},{motor.ActorId},{i},{at.x:F3},{at.y:F3},{at.z:F3},{hit},{world.WaterHeight(at):F3},{Csv(hit ? ground.collider.name : "")},{ground.normal.y:F3},{rules?.island},{room},{landing},{link},{route}"));
                if (landing) previous = at;
            }
        }

        sealed class RaisedApproach
        {
            public Vector3 lastPosition;
            public float lastTime, initialDistance, closestDistance, initialY, highestGroundedY, score;
            public int deaths;
        }

        static IEnumerator ObserveElevatedLantern(CastlePlaySession match)
        {
            using var log = new StreamWriter(ProjectPath.Report("LanternElevatedApproach.csv"));
            using var links = new StreamWriter(ProjectPath.Report("LanternElevatedLinks.csv"));
            using var relays = new StreamWriter(ProjectPath.Report("LanternElevatedRelays.csv"));
            relays.WriteLine("sim,actor,launchX,launchY,launchZ,landingX,landingY,landingZ,approach,link,route,hit");
            log.WriteLine("sim,actor,deaths,phase,assigned,feetX,feetY,feetZ,grounded,perchX,perchY,perchZ,distance,continuousAdvance,groundedRise,movement,stationary,intent,score");
            links.WriteLine("sim,actor,index,x,y,z,floor,water,support,normalY,island,hasRoom,safeLanding,link,route");
            var approaches = new Dictionary<string, RaisedApproach>(StringComparer.Ordinal);
            var observation = new RoundObservation(match.Modes.Frame, 45);
            Vector3 perch = default;
            float nextSample = 0, nextLinks = 0, deepestAdvance = 0, largestRise = 0;
            int perched = 0, reached = 0, lastRelayProbe = 0;
            while (match && match.Modes.Frame is { phase: RoundPhase.Playing } frame &&
                frame.elapsed < 125 && observation.Advancing(frame.elapsed))
            {
                if (frame.elapsed < nextSample || frame.lantern is not { } light || Services.World is not { } world)
                {
                    yield return null;
                    continue;
                }
                nextSample = frame.elapsed + .40f;
                bool raised = string.IsNullOrEmpty(light.carrier) && light.position.y > world.PlayableBounds.min.y + 3;
                if (raised && (perched == 0 || (light.position - perch).sqrMagnitude > 1))
                {
                    perch = light.position;
                    perched++;
                    approaches.Clear();
                }
                if (!raised && string.IsNullOrEmpty(light.carrier)) approaches.Clear();
                CastleBotBrain closestBot = null;
                float nearest = 18;
                foreach (var member in match.SurvivorBots.Members)
                {
                    if (!member || !member.TryGetComponent<CastleBotBrain>(out var bot)) continue;
                    var actor = frame.players.FirstOrDefault(row => row.id == bot.Motor.ActorId);
                    if (actor is not { alive: true }) continue;
                    var feet = bot.Motor.FootPosition;
                    float distance = Vector3.Distance(feet + Vector3.up * .75f, perch);
                    bool assigned = raised && bot.ObjectiveId == "grab/lantern";
                    if (!assigned && light.carrier != actor.id)
                    {
                        approaches.Remove(actor.id);
                        continue;
                    }
                    if (!approaches.TryGetValue(actor.id, out var leg))
                    {
                        if (!assigned) continue;
                        approaches[actor.id] = leg = new RaisedApproach
                        {
                            initialDistance = distance, closestDistance = distance,
                            initialY = feet.y, highestGroundedY = feet.y, score = actor.lanternPoints,
                            deaths = actor.deaths, lastPosition = feet, lastTime = frame.elapsed
                        };
                    }
                    float seconds = frame.elapsed - leg.lastTime;
                    float plausible = Mathf.Max(3, bot.Motor.EffectiveWalkSpeed * seconds * 2 + 1);
                    if (actor.deaths != leg.deaths || seconds > 1.5f ||
                        (feet - leg.lastPosition).sqrMagnitude > plausible * plausible)
                    {
                        approaches.Remove(actor.id);
                        continue;
                    }
                    leg.lastPosition = feet;
                    leg.lastTime = frame.elapsed;
                    leg.closestDistance = Mathf.Min(distance, leg.closestDistance);
                    if (bot.Motor.Grounded) leg.highestGroundedY = Mathf.Max(feet.y, leg.highestGroundedY);
                    float advance = leg.initialDistance - leg.closestDistance;
                    float rise = leg.highestGroundedY - leg.initialY;
                    deepestAdvance = Mathf.Max(deepestAdvance, advance);
                    largestRise = Mathf.Max(largestRise, rise);
                    log.WriteLine(FormattableString.Invariant(
                        $"{frame.elapsed:F3},{actor.id},{actor.deaths},{frame.phase},{assigned},{feet.x:F3},{feet.y:F3},{feet.z:F3},{bot.Motor.Grounded},{perch.x:F3},{perch.y:F3},{perch.z:F3},{distance:F3},{advance:F3},{rise:F3},{bot.MovementState},{Csv(bot.StationaryReason)},{Csv(bot.Intent)},{actor.lanternPoints:F3}"));
                    if (distance < nearest)
                    {
                        nearest = distance;
                        closestBot = bot;
                    }
                    bool atHeight = Mathf.Abs(feet.y + .75f - perch.y) < .9f;
                    if (bot.Motor.Grounded && advance > 1 && atHeight && distance <= ModeSimulation.LanternReach)
                    {
                        reached++;
                        if (light.carrier == actor.id && actor.lanternPoints > leg.score)
                        {
                            Require(true, FormattableString.Invariant(
                                $"Bot {actor.id} climbed to the actual raised lantern and added {actor.lanternPoints-leg.score:F3} authoritative points at {frame.elapsed:F3}s."));
                            yield break;
                        }
                    }
                }
                if (raised && closestBot && frame.elapsed >= nextLinks)
                {
                    nextLinks = frame.elapsed + 2;
                    WriteLanternLinks(links, frame.elapsed, closestBot.Motor, closestBot.Motor.FootPosition,
                        perch - Vector3.up * .75f, world);
                    if (perched != lastRelayProbe && closestBot.Motor.Grounded && nearest < 16)
                    {
                        lastRelayProbe = perched;
                        ProbeLanternClimbRelays(relays, frame.elapsed, closestBot.Motor, perch);
                    }
                }
                yield return null;
            }
            Require(perched > 0, "The ordinary round selected an elevated perch");
            Require(reached > 0, FormattableString.Invariant(
                $"Ordinary NPC reached the raised lantern under its own motor. Best continuous advance {deepestAdvance:F3}m, maximum grounded rise {largestRise:F3}m."));
        }

        static void ProbeLanternClimbRelays(StreamWriter report, float elapsed, CastleSurvivor motor, Vector3 perch)
        {
            var feet = motor.FootPosition;
            var forward = Vector3.ProjectOnPlane(perch - feet, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, forward);
            var hits = new RaycastHit[8];
            for (int launch = 0; launch < 12; launch++)
            {
                var probe = feet + forward * (launch % 3) * .55f + side * (launch / 3 - 1.5f) * 1.1f;
                if (!CastleBotNavigation.Ground(probe + Vector3.up * .6f, 1.1f, out var start) ||
                    !CastleBotNavigation.Landing(motor, start.point, out _) ||
                    !CastleBotNavigation.Walkable(motor, feet, start.point)) continue;
                for (int leg = 0; leg < 10; leg++)
                {
                    float angle = ((leg % 5) - 2) * 45;
                    var heading = Quaternion.Euler(0, angle, 0) * forward;
                    var above = start.point + heading * (leg < 5 ? .9f : 1.8f) + Vector3.up * 6.2f;
                    int count = Physics.RaycastNonAlloc(above, Vector3.down, hits, 4.1f,
                        CastleBotNavigation.QueryMask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < count; i++)
                    {
                        var hit = hits[i];
                        if (!CastleBotNavigation.Landing(motor, hit.point, out _)) continue;
                        bool linked = CastleBotNavigation.TryLink(motor, start.point, hit.point, out var route, out _);
                        report.WriteLine(FormattableString.Invariant(
                            $"{elapsed:F3},{motor.ActorId},{start.point.x:F3},{start.point.y:F3},{start.point.z:F3},{hit.point.x:F3},{hit.point.y:F3},{hit.point.z:F3},Walk,{linked},{route},{Csv(hit.collider.name)}"));
                    }
                }
            }
        }

        static IEnumerator ObserveLanternScore(CastlePlaySession match)
        {
            using var log = new StreamWriter(ProjectPath.Report("LanternQuickPlay.csv"));
            log.WriteLine("sim,actor,alive,feetX,feetY,feetZ,lanternX,lanternY,lanternZ,distance,goal,assignment,routeFailures,carrier,points");
            var frame = match.Modes.Frame;
            float nextSample = frame.elapsed;
            bool examinePerches = SessionState.GetBool(Key+"LanternPerchRules",false);
            bool scored = false, supportedLow = false, elevated = false;
            var openingFeet = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            var observation = new RoundObservation(frame, 90);
            while (match)
            {
                frame = match.Modes.Frame;
                if (frame.phase != RoundPhase.Playing || !observation.Advancing(frame.elapsed)) break;
                if (frame.elapsed < nextSample || frame.lantern == null) { yield return null; continue; }
                nextSample = frame.elapsed + .5f;
                var light = frame.lantern;
                if (examinePerches && string.IsNullOrEmpty(light.carrier) && Services.World is { } world &&
                    Physics.Raycast(light.position + Vector3.up * .15f, Vector3.down, out var ground,
                        1.35f, CastleBotNavigation.QueryMask, QueryTriggerInteraction.Ignore))
                {
                    bool support = Climbables.TryGet(ground.collider, out var climbable)
                        ? climbable.Body != null
                        : ground.rigidbody != null;
                    if (!supportedLow && support && frame.elapsed < 20 && ground.point.y <= world.PlayableBounds.min.y + 1.5f)
                    {
                        supportedLow = true;
                        Require(true, FormattableString.Invariant(
                            $"Opening lantern has real standing support {ground.collider.name} at {ground.point:F3}"));
                    }
                    if (!elevated && support && frame.elapsed > 15 && ground.point.y > world.PlayableBounds.min.y + 3)
                    {
                        elevated = true;
                        Require(true, FormattableString.Invariant(
                            $"Ordinary later lantern perched on elevated {ground.collider.name} at {ground.point:F3}"));
                    }
                }
                foreach (var member in match.SurvivorBots.Members)
                {
                    if (!member || !member.TryGetComponent<CastleBotBrain>(out var bot)) continue;
                    var actor = frame.players.FirstOrDefault(row => row.id == bot.Motor.ActorId);
                    if (actor == null) continue;
                    var feet = actor.position;
                    if (examinePerches && frame.elapsed < 1 && actor.alive)
                        openingFeet.TryAdd(actor.id, feet);
                    var target = light.position;
                    float distance = Vector3.Distance(feet, target);
                    log.WriteLine(FormattableString.Invariant($"{frame.elapsed:F3},{actor.id},{actor.alive},{feet.x:F3},{feet.y:F3},{feet.z:F3},{target.x:F3},{target.y:F3},{target.z:F3},{distance:F3},{Csv(bot.ObjectiveId)},{bot.ObjectiveAssignment},{bot.RouteFailures},{light.carrier},{actor.lanternPoints:F3}"));
                    if (!scored && actor.alive && actor.id == light.carrier && actor.lanternPoints > 0)
                    {
                        float traveled = openingFeet.TryGetValue(actor.id, out var opening)
                            ? Vector3.ProjectOnPlane(feet - opening, Vector3.up).magnitude
                            : 0;
                        if (examinePerches && traveled < .45f) continue;
                        Require(true, FormattableString.Invariant($"Ordinary bot {actor.id} holds the lantern with {actor.lanternPoints:F3} authoritative points at {frame.elapsed:F3}s after moving {traveled:F3}m from its measured opening position"));
                        scored = true;
                        if (!examinePerches) yield break;
                    }
                }
                if (scored && supportedLow && elevated) yield break;
                yield return null;
            }
            if (examinePerches)
            {
                Require(supportedLow && elevated, $"Ordinary round showed both supported low and raised perches. low={supportedLow} elevated={elevated}");
                Require(scored, $"Ordinary bot carried and scored the lantern. Phase={frame.phase}, sim={frame.elapsed:F2}");
                yield break;
            }
            Require(false, $"No live bot observed carrying and scoring the lantern before the observation ended. Phase={frame.phase}, sim={frame.elapsed:F2}");
        }

        sealed class NativeWeaponUse
        {
            public EquipmentActionFrame lastShot,lastDrop,swap,oldShot;
        }

        static bool IsRangedWeapon(EquipmentKind kind)
        {
            var spec=EquipmentSpecifications.Get(kind);
            return spec.range>0 && spec.damage>0 && !spec.power && !spec.melee;
        }

        sealed class ReplacementObservation
        {
            readonly Func<MatchModeRuntime,GameObject,int,bool> canTake;
            readonly Func<Vector3,Vector3,bool> clearPath;
            readonly HashSet<(string actor,int pickup)> near=new(), actionable=new();
            float nextSample;
            public int NearCount=>near.Count;
            public int ActionableCount=>actionable.Count;
            public bool ClearPath(Vector3 from,Vector3 to)=>clearPath(from,to);
            public bool CanTake(MatchModeRuntime runtime,GameObject actor,int pickup)=>canTake(runtime,actor,pickup);

            public ReplacementObservation()
            {
                // Query the same read-only predicates used by the authority, without requesting a pickup.
                const BindingFlags instance=BindingFlags.Instance|BindingFlags.NonPublic;
                const BindingFlags statics=BindingFlags.Static|BindingFlags.NonPublic;
                canTake=(Func<MatchModeRuntime,GameObject,int,bool>)typeof(MatchModeRuntime)
                    .GetMethod("CanBotTake",instance).CreateDelegate(typeof(Func<MatchModeRuntime,GameObject,int,bool>));
                clearPath=(Func<Vector3,Vector3,bool>)typeof(MatchModeRuntime)
                    .GetMethod("PickupPathClear",statics).CreateDelegate(typeof(Func<Vector3,Vector3,bool>));
            }

            public void Sample(MatchModeRuntime runtime,MatchFrame frame,Dictionary<string,NativeWeaponUse> users,StreamWriter trace)
            {
                if(frame.elapsed<nextSample)return;
                nextSample=frame.elapsed+.15f;
                foreach(var state in frame.equipment)
                {
                    if(state.builtIn || !users.TryGetValue(state.actor,out var use) || use.lastShot?.kind!=state.kind)continue;
                    var actor=runtime.FindActor(state.actor);
                    if(actor==null || !actor.Alive)continue;
                    var brain=actor.gameObject.GetComponent<CastleBotBrain>();
                    var feet=actor.transform.position;
                    foreach(var pickup in frame.pickups)
                    {
                        if(pickup.kind==state.kind || !IsRangedWeapon(pickup.kind))continue;
                        float distance=Vector3.Distance(feet,pickup.position);
                        if(distance>4)continue;
                        var pair=(state.actor,pickup.id);
                        near.Add(pair);
                        bool eligible=canTake(runtime,actor.gameObject,pickup.id);
                        bool lane=distance<1.65f && clearPath(actor.ViewPose.position,pickup.position);
                        bool roomToDrop=frame.pickups.Length<128;
                        if(eligible && lane && roomToDrop)actionable.Add(pair);
                        var point=pickup.position;
                        trace.WriteLine(FormattableString.Invariant(
                            $"{frame.elapsed:F3},{state.actor},{use.lastShot.id},{state.kind},{state.rounds},{state.magazineInitialized},{EquipmentSpecifications.Get(state.kind).magazine},{state.reloadRemaining:F3},{pickup.id},{pickup.kind},{pickup.station},{pickup.availableIn:F3},{distance:F3},{feet.x:F3},{feet.y:F3},{feet.z:F3},{point.x:F3},{point.y:F3},{point.z:F3},{eligible},{lane},{roomToDrop},{BotEquipmentValue.NoticeRoll(state.actor,pickup.id):F3},{brain?.CurrentAction},{brain?.ObjectiveId.Replace(',', '|')}"));
                    }
                }
            }
        }

        static IEnumerator VerifyNaturalWeaponSwap(HomeSession home)
        {
            int mode=Array.IndexOf(home.QuickPlayModes,"Last Team Standing");
            Require(mode>=0,"Quick Play exposes Last Team Standing");
            home.SelectQuickPlayMode(mode);
            var maps=home.QuickPlayMaps;
            int map=Array.IndexOf(maps,"Candy Castle · Catwalks");
            string mapId="mode-castle-catwalks";
            if(map<0)
            {
                map=Array.IndexOf(maps,"Underneath the Tree");
                mapId="workshop-under-the-tree";
            }
            Require(map>=0,"Last Team Standing exposes a supported public map. Available: "+string.Join(", ",maps));
            home.StartQuickPlay(map);

            CastlePlaySession match=null;
            float deadline=Time.realtimeSinceStartup+75;
            while(Time.realtimeSinceStartup<deadline)
            {
                match=Object.FindFirstObjectByType<CastlePlaySession>();
                if(RoomGameExperience.Current?.GamePhase==RoomGamePhase.Failed ||
                    RoomGameExperience.Current?.GamePhase==RoomGamePhase.Playing &&
                    match?.Modes?.Frame?.phase==RoundPhase.Playing)break;
                yield return null;
            }
            var runtime=match?.Modes;
            var frame=runtime?.Frame;
            Require(RoomGameExperience.Current?.ProfileId=="play:teamtickets/"+mapId &&
                runtime?.Authority==true && frame?.rules?.mode==GameModeKind.TeamTickets && frame.phase==RoundPhase.Playing,
                $"Ordinary Home Quick Play started authoritative Last Team Standing. room={RoomGameExperience.Current?.GamePhase} profile={RoomGameExperience.Current?.ProfileId} mode={frame?.rules?.mode}/{frame?.phase}");
            Require(frame.players.Count(row=>row.bot && row.alive)>=8,"Ordinary Last Team Standing starts with real live bots");
            yield return ObserveWeaponSwap(match,runtime,false);
        }

        static IEnumerator VerifyControlledWeaponSwap(HomeSession home)
        {
            var dry=new EquipmentState{kind=EquipmentKind.RocketLauncher,magazineInitialized=true,rounds=0};
            Require(BotEquipmentValue.NearbyRangedReplacement(dry,EquipmentKind.DualRifle,-1,.6f,2.1f,.3f) &&
                !BotEquipmentValue.NearbyRangedReplacement(dry,EquipmentKind.DualRifle,0,.6f,2.1f,.3f) &&
                !BotEquipmentValue.NearbyRangedReplacement(dry,EquipmentKind.DualRifle,-1,.6f,3.1f,.3f) &&
                !BotEquipmentValue.NearbyRangedReplacement(dry,EquipmentKind.DualRifle,-1,.6f,2.1f,1.2f),
                "Nearby replacement policy recognizes an empty magazine and respects useful stock, distance and height");
            dry.reloadRemaining=2.6f;
            Require(BotEquipmentValue.ReadyReplacementBeatsReload(dry,EquipmentKind.DualRifle,-1,10,3) &&
                !BotEquipmentValue.ReadyReplacementBeatsReload(dry,EquipmentKind.DualRifle,-1,3.5f,3) &&
                !BotEquipmentValue.ReadyReplacementBeatsReload(dry,EquipmentKind.Blaster,-1,35,3),
                "Combat replacement respects the current threat range and the mode's melee fallback");
            dry.reloadRemaining=.5f;
            bool winsNearReloadEnd=BotEquipmentValue.ReadyReplacementBeatsReload(dry,EquipmentKind.DualRifle,-1,10,3);
            dry.reloadRemaining=2.6f;
            dry.rounds=1;
            Require(!winsNearReloadEnd &&
                !BotEquipmentValue.ReadyReplacementBeatsReload(dry,EquipmentKind.DualRifle,-1,10,3),
                "Combat replacement preserves a nearly completed reload or a usable round");
            home.Demo();
            yield return Until(()=>IslandLobby.Current&&IslandLobby.Current.CanStart,"Developer lobby opened for the controlled loot scenario",60);
            Require(IslandLobby.Current.SelectMap("castle"),"Developer lobby selects the supported Castle map");
            IslandLobby.Current.StartOrCancel();
            yield return Until(()=>Services.Session?.Demo!=null,"Developer lobby starts the real match",60);
            var match=Object.FindFirstObjectByType<CastlePlaySession>();
            Require(match && match.Modes?.Authority==true && SessionDevelopmentPolicy.CanExecuteLocal(match),
                "Controlled loot runs under actual development authority");
            var runtime=match.Modes;
            MatchSetup.BotTarget=20;
            var rules=MatchSetup.DefaultModeRules(GameModeKind.TeamTickets,MatchSetup.SelectedMap);
            rules.automaticDisasters=false;
            runtime.Configure(rules);
            runtime.StartRound();
            yield return Until(()=>runtime.Frame.phase==RoundPhase.Playing &&
                runtime.Frame.players.Count(row=>row.bot && row.alive)>=8,
                "Controlled Castle round starts Last Team Standing with real live bots",45);
            Require(runtime.Frame.rules.mode==GameModeKind.TeamTickets,"Controlled Castle keeps real Team Tickets rules");
            yield return ObserveWeaponSwap(match,runtime,true);
        }

        static IEnumerator ObserveWeaponSwap(CastlePlaySession match,MatchModeRuntime runtime,bool controlledLoot)
        {
            bool controlledStation=controlledLoot && SessionState.GetBool(Key+"ControlledSwapStation",false);
            bool upgradeLootStarted=false;
            if(controlledLoot) ConfigureSwapLoot(runtime,controlledStation?EquipmentKind.RocketLauncher:EquipmentKind.Blaster);
            var stationActors=new Dictionary<string,(int pickup,Vector3 point)>();
            var users=new Dictionary<string,NativeWeaponUse>();
            var frame=runtime.Frame;
            string epoch=frame.equipmentEpoch;
            int lastAction=0, shots=0, swaps=0, armedSwaps=0, distinctGuns=0;
            var guns=new HashSet<EquipmentKind>();
            float started=frame.elapsed;
            float nextStationCheck=started;
            float deadline=Time.realtimeSinceStartup+200;
            using var trace=new StreamWriter(ProjectPath.Report("NaturalWeaponSwap.csv"),false);
            trace.WriteLine("sim,event,actor,team,action,weapon,authoritativeKills,x,y,z");
            using var opportunities=new StreamWriter(ProjectPath.Report("NaturalWeaponOpportunities.csv"),false);
            opportunities.WriteLine("sim,actor,priorShot,held,rounds,magazineInitialized,magazine,reloadRemaining,pickupId,replacement,station,availableIn,distance,feetX,feetY,feetZ,pickupX,pickupY,pickupZ,authorityCanTake,clearLaneInReach,roomToDrop,noticeRoll,action,objective");
            var observation=new ReplacementObservation();
            while(Time.realtimeSinceStartup<deadline && match)
            {
                frame=runtime.Frame;
                if(frame.phase!=RoundPhase.Playing || frame.elapsed-started>110)break;
                if(frame.equipmentEpoch!=epoch)
                {
                    epoch=frame.equipmentEpoch;
                    lastAction=0;
                    users.Clear();
                }
                foreach(var item in frame.equipmentActions)
                {
                    if(item.id<=lastAction)continue;
                    lastAction=item.id;
                    if(item.action is not (EquipmentAction.Shot or EquipmentAction.Pickup or EquipmentAction.Swap or EquipmentAction.Drop))continue;
                    var actor=Array.Find(frame.players,row=>row.id==item.actor && row.bot);
                    if(actor==null)continue;
                    trace.WriteLine(FormattableString.Invariant($"{frame.elapsed:F3},{item.id},{item.actor},{actor.team},{item.action},{item.kind},{actor.kills},{item.position.x:F3},{item.position.y:F3},{item.position.z:F3}"));
                    if(!users.TryGetValue(item.actor,out var use))users[item.actor]=use=new NativeWeaponUse();
                    switch(item.action)
                    {
                        case EquipmentAction.Drop:
                            use.lastDrop=item;
                            use.swap=null;
                            break;
                        case EquipmentAction.Pickup:
                            use.lastShot=use.lastDrop=use.swap=null;
                            break;
                        case EquipmentAction.Swap:
                            swaps++;
                            bool sameGun=use.lastShot!=null && use.lastDrop?.kind==use.lastShot.kind &&
                                use.lastDrop.id+1==item.id;
                            use.swap=sameGun && item.kind!=use.lastShot.kind && IsRangedWeapon(item.kind) ? item : null;
                            use.oldShot=use.swap!=null ? use.lastShot : null;
                            if(use.swap!=null)armedSwaps++;
                            use.lastShot=use.lastDrop=null;
                            break;
                        case EquipmentAction.Shot:
                            if(!IsRangedWeapon(item.kind))break;
                            shots++;
                            if(guns.Add(item.kind))distinctGuns++;
                            bool registeredStationUsed=!controlledStation ||
                                stationActors.TryGetValue(item.actor,out var station) &&
                                use.swap!=null && (use.swap.position-station.point).sqrMagnitude<.09f &&
                                !frame.pickups.Any(pickup=>pickup.id==station.pickup);
                            if(use.swap?.kind==item.kind && registeredStationUsed)
                            {
                                Require(true,FormattableString.Invariant($"Bot {item.actor} team={actor.team} fired {use.oldShot.kind} event={use.oldShot.id}, physically swapped to {item.kind} event={use.swap.id}, and fired it event={item.id} at sim={frame.elapsed:F3}; authoritative kills={actor.kills}."));
                                File.AppendAllText(Report,$"Stock replacement actor/pickup pairs: near={observation.NearCount} actionable={observation.ActionableCount}.\n");
                                yield break;
                            }
                            use.lastShot=item;
                            break;
                    }
                }
                observation.Sample(runtime,frame,users,opportunities);
                if(controlledStation && stationActors.Count<2 && frame.elapsed>=nextStationCheck)
                {
                    nextStationCheck=frame.elapsed+.15f;
                    OfferStationUpgrade(runtime,frame,users,stationActors,observation);
                }
                if(controlledLoot && !controlledStation && !upgradeLootStarted &&
                    frame.equipment.Count(state=>state.kind==EquipmentKind.Blaster &&
                        users.TryGetValue(state.actor,out var use) && use.lastShot?.kind==state.kind)>=2)
                {
                    upgradeLootStarted=true;
                    ConfigureSwapLoot(runtime,EquipmentKind.DualRifle);
                }
                yield return null;
            }
            Require(false,FormattableString.Invariant($"No same-bot ranged shot/swap/shot chain. elapsed={frame.elapsed:F3} phase={frame.phase} guns={distinctGuns} shots={shots} swaps={swaps} armedSwaps={armedSwaps} bots={users.Count} nearPairs={observation.NearCount} actionablePairs={observation.ActionableCount} controlledLoot={controlledLoot} upgradeLoot={upgradeLootStarted} stationOffers={stationActors.Count}."));
        }

        sealed class SwapStation : IEquipmentPickupSource
        {
            public EquipmentKind Kind=>EquipmentKind.DualRifle;
            public Vector3 Position { get; set; }
            public float Duration=>20;
        }

        static void OfferStationUpgrade(MatchModeRuntime runtime,MatchFrame frame,Dictionary<string,NativeWeaponUse> users,
            Dictionary<string,(int pickup,Vector3 point)> stationActors,ReplacementObservation observation)
        {
            foreach(var held in frame.equipment)
            {
                if(held.kind!=EquipmentKind.RocketLauncher || held.rounds!=0 || !held.magazineInitialized ||
                    held.reloadRemaining<1.7f ||
                    stationActors.ContainsKey(held.actor) || !users.TryGetValue(held.actor,out var use) ||
                    use.lastShot?.kind!=held.kind)continue;
                var actor=runtime.FindActor(held.actor);
                if(actor==null || !actor.Alive || !actor.Grounded ||
                    !actor.gameObject.TryGetComponent<CastleBotBrain>(out var brain) ||
                    brain.CurrentAction==BotActionKind.Evade)continue;
                var feet=actor.transform.position;
                if(frame.players.Any(other=>other.alive && other.team>=0 && other.team!=actor.Team &&
                    (other.position-feet).sqrMagnitude<4.5f*4.5f))continue;
                var ahead=Vector3.ProjectOnPlane(actor.ViewPose.rotation*Vector3.forward,Vector3.up).normalized;
                for(int turn=0;turn<8;turn++)
                {
                    int bearing=turn==0?0:(turn+1)/2*(turn%2==0?-45:45);
                    var direction=Quaternion.Euler(0,bearing,0)*ahead;
                    if(!CastleBotNavigation.Landing(brain.Motor,feet+direction*1.08f,out var floor) ||
                        Mathf.Abs(floor.point.y-feet.y)>.4f ||
                        !CastleBotNavigation.Walkable(brain.Motor,feet,floor.point))continue;
                    var point=floor.point+Vector3.up*.30f;
                    float distance=Vector3.Distance(feet,point);
                    if(distance<.9f || distance>1.4f || !observation.ClearPath(actor.ViewPose.position,point))continue;
                    int id=runtime.RegisterPickup(new SwapStation{Position=point});
                    Require(id>0,"Authority registered the authored test pickup");
                    stationActors.Add(held.actor,(id,point));
                    File.AppendAllText(Report,FormattableString.Invariant(
                        $"STATION sim={frame.elapsed:F3} actor={held.actor} previousShot={use.lastShot.id} pickup={id} distance={distance:F3} reload={held.reloadRemaining:F3} eligible={observation.CanTake(runtime,actor.gameObject,id)} feet={feet:F3} pickupPoint={point:F3} goal={brain.ObjectiveId}.\n"));
                    return;
                }
            }
        }

        static void ConfigureSwapLoot(MatchModeRuntime runtime,EquipmentKind kind)
        {
            var loot=runtime.SpawnSettings;
            loot.enabled=true;
            loot.interval=1;
            loot.maximum=32;
            loot.lifetime=25;
            loot.jitter=0;
            loot.types=new[]{new PowerupSpawnWeight{kind=kind,weight=1}};
            Require(runtime.ConfigurePowerupSpawns(loot),
                $"Controlled loot policy applied at sim={runtime.Frame.elapsed:F3}. The real spawner places {kind}.");
        }

        sealed class VipPressure
        {
            public int samples, executingSamples, enemyVipInRangeSamples, enemyVipInSightSamples, recognizedVipSamples, escortSamples, interceptSamples, attackSamples, blockedSamples, nearbyThreatSamples;
            public int punchAttempts, shotAttempts, acceptedAttacks, investigationSamples, scoutArrivals, scoutCompletions;
            public float lowestVipHealth=1, closestEscort=float.PositiveInfinity, closestAttack=float.PositiveInfinity;
            public float largestApproach;
        }
        sealed class VipDamageWitness : IDisposable
        {
            readonly MatchModeRuntime runtime;
            readonly List<string> hits = new();
            public int Count => hits.Count;

            public VipDamageWitness(MatchModeRuntime runtime)
            {
                this.runtime = runtime;
                runtime.ConfirmedCombatDamage += OnDamage;
            }

            void OnDamage(IModeActor source, IModeActor target)
            {
                if (!source.IsBot || source.Team < 0 || target.Team < 0 || source.Team == target.Team) return;
                var frame = runtime.Frame;
                if (!frame.players.Any(player => player.isVip && player.id == target.ActorId)) return;
                var director = runtime.ObjectiveDirector;
                string lease = director != null && director.TryGet(source.ActorId, out var goal, out _)
                    ? goal.id : "none";
                hits.Add(FormattableString.Invariant($"VIP HIT frame={Time.frameCount} sim={frame.elapsed:F2} attacker={source.ActorId} victim={target.ActorId} objective={lease}"));
            }

            public void Dispose()
            {
                runtime.ConfirmedCombatDamage -= OnDamage;
                File.AppendAllLines(Report, hits);
            }
        }

        static IEnumerator ObserveVipPressure(CastlePlaySession match)
        {
            var runtime=match.Modes;
            using var damageWitness = new VipDamageWitness(runtime);
            var rows=new[] { new VipPressure(), new VipPressure() };
            var previous=new Dictionary<string,(string objective, Vector3 feet, float distance, int failures)>();
            var last=new Dictionary<string,(int punches, int shots, int accepted)>();
            var scoutEvents=new HashSet<(long assignment,BotAssignmentOutcome outcome)>();
            const string header="seconds,team,bot,lease,executing,x,y,z,subject,subjectTeam,subjectVip,goalDistance,botTravel,routeFailures,lastRouteSearch,combatState,combatReason,weaponReason,enemyVipDistance,enemyVipGeometryOpen,enemyVipInView,punchAttempts,shotAttempts,accepted,vipHealth,teamPoints,recentlyRecognizedVip,executedObjective,directorAssignment,executedAssignment,grounded,climbing,vaulting,punchEnabled,enemyVipHeightDelta,activity";
            string detail=ProjectPath.Report("VipQuickPlayPressure.csv");
            using var trace=new StreamWriter(detail,false);
            trace.WriteLine(header);
            var initial=runtime.Frame;
            var observation = new RoundObservation(initial, 75);
            float nextSample=initial.elapsed;
            MatchFrame frame=initial;
            string winner="";
            while (match)
            {
                frame=runtime.Frame;
                if (frame.phase is RoundPhase.Victory or RoundPhase.Results)
                {
                    winner=$"winnerTeam={frame.winnerTeam} winner={frame.winner}";
                    break;
                }
                if (!observation.Advancing(frame.elapsed)) break;
                if (frame.phase!=RoundPhase.Playing || frame.elapsed<nextSample)
                {
                    yield return null;
                    continue;
                }
                nextSample=frame.elapsed+.5f;
                var players=frame.players.ToDictionary(player=>player.id);
                var director=runtime.ObjectiveDirector;
                if (director!=null)
                    foreach (var entry in director.History)
                    {
                        if (entry.outcome is not (BotAssignmentOutcome.Arrived or BotAssignmentOutcome.Succeeded) ||
                            !entry.objective.StartsWith("scout-vip/",StringComparison.Ordinal) ||
                            !players.TryGetValue(entry.actor,out var scout) || scout.team is <0 or >1 ||
                            !scoutEvents.Add((entry.assignment,entry.outcome))) continue;
                        if (entry.outcome==BotAssignmentOutcome.Arrived) rows[scout.team].scoutArrivals++;
                        else rows[scout.team].scoutCompletions++;
                    }
                var teamVips=new MatchPlayerFrame[2];
                foreach (var vip in frame.players.Where(player=>player.isVip&&player.team is 0 or 1))
                {
                    teamVips[vip.team]=vip;
                    rows[vip.team].lowestVipHealth=Mathf.Min(rows[vip.team].lowestVipHealth,vip.health);
                }
                foreach (var member in match.SurvivorBots.Members)
                {
                    if (!member || !member.TryGetComponent<CastleBotBrain>(out var bot)) continue;
                    string id=bot.Motor.ActorId;
                    if (!players.TryGetValue(id,out var self) || !self.alive || self.team is <0 or >1) continue;
                    VipPressure row=rows[self.team];
                    row.samples++;
                    BotObjective goal=default;
                    BotExecutionPolicy policy=default;
                    bool assigned=director!=null && director.TryGet(id,out goal,out policy);
                    string lease=assigned ? goal.id ?? "" : "";
                    bool executing=assigned && bot.ObjectiveId==lease;
                    if (executing) row.executingSamples++;
                    MatchPlayerFrame target=null;
                    if (goal.subject && goal.subject.GetComponent<IModeActor>() is { } actor)
                        players.TryGetValue(actor.ActorId,out target);
                    Vector3 point=target==null ? goal.position : target.position;
                    float distance=assigned ? Vector3.Distance(self.position,point) : -1f;
                    bool guarding=executing && lease.StartsWith("escort-vip/",StringComparison.Ordinal) && target?.team==self.team;
                    bool intercept=executing && lease.StartsWith("protect-vip/",StringComparison.Ordinal) && target?.team==1-self.team;
                    bool attackingVip=executing && goal.kind==BotObjectiveKind.Attack && target?.team==1-self.team && target.isVip;
                    previous.TryGetValue(id,out var prior);
                    if (guarding) {row.escortSamples++;row.closestEscort=Mathf.Min(row.closestEscort,distance);}
                    if (intercept) row.interceptSamples++;
                    if (executing && lease.StartsWith("investigate-vip/",StringComparison.Ordinal))
                    {
                        if (goal.kind!=BotObjectiveKind.Travel || goal.subject) throw new InvalidOperationException("Remembered VIP contact exposed a live subject or an attack command");
                        row.investigationSamples++;
                    }
                    if (attackingVip)
                    {
                        row.attackSamples++;
                        row.closestAttack=Mathf.Min(row.closestAttack,distance);
                        if (distance<2.5f) row.nearbyThreatSamples++;
                    }
                    if ((guarding || intercept || attackingVip) && prior.objective==lease)
                    {
                        if (bot.RouteFailures>prior.failures) row.blockedSamples++;
                        if (attackingVip && (point-self.position).sqrMagnitude<(point-prior.feet).sqrMagnitude)
                            row.largestApproach=Mathf.Max(row.largestApproach,prior.distance-distance);
                    }
                    previous[id]=(lease,self.position,distance,bot.RouteFailures);
                    var counters=(punches:bot.PunchAttempts,shots:bot.WeaponShotsAttempted,
                        accepted:bot.PunchesAccepted+bot.WeaponShotsAccepted);
                    if (last.TryGetValue(id,out var old))
                    {
                        if ((intercept || attackingVip) && prior.objective==lease)
                        {
                            row.punchAttempts+=Mathf.Max(0,counters.punches-old.punches);
                            row.shotAttempts+=Mathf.Max(0,counters.shots-old.shots);
                            row.acceptedAttacks+=Mathf.Max(0,counters.accepted-old.accepted);
                        }
                    }
                    last[id]=counters;
                    float health=teamVips[self.team]?.health??-1;
                    float enemyDistance=-1;
                    bool openSight=false, inView=false;
                    var opposingVip=teamVips[1-self.team];
                    if (opposingVip!=null && opposingVip.alive)
                    {
                        Vector3 offset=opposingVip.position-self.position;
                        enemyDistance=offset.magnitude;
                        if (enemyDistance<30)
                        {
                            row.enemyVipInRangeSamples++;
                            // Same ground-level sight probe as the production director. This observes only; it never reports a sighting to the bot.
                            openSight=!Physics.Raycast(self.position+Vector3.up*.6f,offset.normalized,enemyDistance,
                                1|(1<<Layers.Block)|(1<<Layers.Surface),QueryTriggerInteraction.Ignore);
                            inView=openSight && (enemyDistance<4 || Vector3.Dot(self.viewRotation*Vector3.forward,offset.normalized)>-.15f);
                            if (inView) row.enemyVipInSightSamples++;
                        }
                    }
                    bool recognizedVip = opposingVip != null && opposingVip.alive && runtime.RecentlyRecognized(id, opposingVip.id);
                    if (recognizedVip) row.recognizedVipSamples++;
                    float points=frame.teams.FirstOrDefault(team=>team.id==self.team)?.points??-1;
                    trace.WriteLine(FormattableString.Invariant(
                        $"{frame.elapsed:F2},{self.team},{id},{lease},{executing},{self.position.x:F2},{self.position.y:F2},{self.position.z:F2},{target?.id},{target?.team??-1},{target?.isVip??false},{distance:F2},{bot.TravelDistance:F2},{bot.RouteFailures},{Csv(bot.LastRouteSearch)},{bot.CombatState},{Csv(bot.CombatReason)},{Csv(bot.WeaponReason)},{enemyDistance:F2},{openSight},{inView},{counters.punches},{counters.shots},{counters.accepted},{health:F3},{points:F3},{recognizedVip},{Csv(bot.ObjectiveId)},{policy.assignment},{bot.ObjectiveAssignment},{bot.Motor.Grounded},{bot.Motor.Climbing},{bot.Motor.Vaulting},{bot.Motor.PunchEnabled},{(opposingVip==null ? float.NaN : opposingVip.position.y-self.position.y):F2},{Csv(bot.Activity)}"));
                }
                yield return null;
            }
            trace.Flush();
            for (int team=0;team<rows.Length;team++)
            {
                var row=rows[team];
                File.AppendAllText(Report,FormattableString.Invariant(
                    $"VIP PRESSURE team={team} samples={row.samples} executingSamples={row.executingSamples} enemyVipInRangeSamples={row.enemyVipInRangeSamples} enemyVipInSightSamples={row.enemyVipInSightSamples} recognizedVipSamples={row.recognizedVipSamples} escortSamples={row.escortSamples} nearestEscort={row.closestEscort:F2} interceptSamples={row.interceptSamples} attackingVipSamples={row.attackSamples} nearestAttack={row.closestAttack:F2} closeAttackSamples={row.nearbyThreatSamples} largestClosingStep={row.largestApproach:F2} routeFailureSamples={row.blockedSamples} punchAttempts={row.punchAttempts} shotAttempts={row.shotAttempts} accepted={row.acceptedAttacks} investigationSamples={row.investigationSamples} scoutArrivals={row.scoutArrivals} scoutCompletions={row.scoutCompletions} lowestVipHealth={row.lowestVipHealth:F3} finalPoints={frame.teams.FirstOrDefault(t=>t.id==team)?.points??-1:F3}\n"));
            }
            Require(rows.All(row=>row.executingSamples>0),"Observed live, executing bot choices on both teams from ordinary VIP entry");
            Require(rows.Any(row=>row.scoutCompletions>0),"Ordinary scouting finished a leased approach instead of dropping it near the destination");
            Require(rows.Any(row=>row.enemyVipInSightSamples>0),"At least one side gained ordinary visual contact with the opposing VIP during the round");
            Require(rows.Any(row=>row.recognizedVipSamples>0),"The ordinary perception system registered a recent opposing VIP sighting after its reaction delay");
            Require(rows.Any(row=>row.acceptedAttacks>0),"A bot executed a motor-accepted attack while intercepting a threat or targeting the opposing VIP");
            Require(rows.Any(row=>row.lowestVipHealth<1), "At least one designated VIP took damage during the ordinary match");
            Require(damageWitness.Count > 0, "An opposing bot dealt confirmed combat damage to a designated VIP");
            Require(winner.Length>0,FormattableString.Invariant($"Natural VIP round resolved at sim={frame.elapsed:F2} phase={frame.phase} {winner}"));
        }
        static string Csv(string value) => "\"" + (value ?? "").Replace("\"","\"\"") + "\"";
        static IEnumerator Validate()
        {
            Application.runInBackground=true;
            yield return Until(()=>Object.FindFirstObjectByType<HomeMenuView>(),"Home menu attaches through Core");
            var home=Object.FindFirstObjectByType<HomeSession>();var view=Object.FindFirstObjectByType<HomeMenuView>();
            Require(EditorBuildSettings.scenes.First(s=>s.enabled).path.EndsWith("/Home.unity"),"Home is first enabled build scene");
            Require(Services.Session==null&&Tracked.Movers.Count==0,"Home creates no game simulation or bots");
            Require(Resources.LoadAll<Texture2D>("HomeSlides").Length==4,"All four supplied slides load");
            if (SessionState.GetBool(Key+"NaturalWeaponSwapOnly",false))
            {
                if(SessionState.GetBool(Key+"ControlledSwapLoot",false))yield return VerifyControlledWeaponSwap(home);
                else yield return VerifyNaturalWeaponSwap(home);
                yield break;
            }
            if (SessionState.GetBool(Key+"VipQuickPlayOnly",false))
            {
                yield return VerifyQuickPlay(home);
                yield break;
            }
            if (SessionState.GetBool(Key+"WardrobeExitOnly",false))
            {
                home.Demo();
                yield return Until(() => IslandLobby.Current && Object.FindFirstObjectByType<IslandLobbyView>(),
                    "Developer lobby and wardrobe view load",60);
                var wardrobeLobby = IslandLobby.Current;
                var wardrobe = Object.FindFirstObjectByType<IslandLobbyView>();
                var survivor = wardrobeLobby.Player.gameObject.GetComponent<CastleSurvivor>();
                survivor.Place(wardrobe.WardrobePosition+Vector3.up*.04f,Quaternion.identity);
                wardrobeLobby.SetMenu(false);
                wardrobe.SetWardrobeOpen(true);
                yield return VerifyWardrobeEscape(wardrobe);
                yield break;
            }
            if(SessionState.GetBool(Key+"HostedPlayOnly",false))
            {
                oldPeer=NetworkProjectConfig.Global.PeerMode;
                peerChanged=true;
                NetworkProjectConfig.Global.PeerMode=NetworkProjectConfig.PeerModes.Multiple;
                home.Host();
                yield return Until(()=>IslandLobby.Current&&IslandRoomConnection.Instance.Connected&&
                    !IslandRoomConnection.Instance.Busy&&IslandLobby.Current.CanStart,
                    "Home Host opens a Play lobby that can choose its first game",65);
                yield return ModeSelectionNetworkChecks.Run(Require,alreadyHostedPlay:true);
                yield break;
            }
            home.Code="invalid";Require(!home.CodeValid,"Invalid join code rejected");home.JoinCode();Require(!home.Busy,"Invalid join does not connect");
            home.Code="US-ABC234";Require(home.CodeValid,"Existing region-prefixed code format supported");
            yield return new WaitForSecondsRealtime(1.2f);
            ScreenCapture.CaptureScreenshot(ProjectPath.Report("HomeMenu.png"));yield return new WaitForSecondsRealtime(.3f);
            view.ShowJoin(true);yield return null;ScreenCapture.CaptureScreenshot(ProjectPath.Report("HomeMenu-Join.png"));yield return new WaitForSecondsRealtime(.3f);view.ShowJoin(false);
            var animate=typeof(HomeMenuView).GetMethod("AnimateSlideshow",BindingFlags.Instance|BindingFlags.NonPublic);
            int first=view.SlideIndex;bool fullWhite=false;
            for(int i=0;i<180&&view.SlideIndex==first;i++){animate.Invoke(view,new object[]{.1f});fullWhite|=view.WhiteFade>=.99f;}
            Require(fullWhite&&view.WhiteFade>=.99f,"Actual slideshow changes images only at full white, including stalled frames");
            Require(view.SlideIndex==(first+1)%4,"Slideshow advances through supplied images in order");
            int hill=Array.IndexOf(home.QuickPlayModes,"King of the Hill");
            Require(hill>=0,"Quick Play includes King of the Hill");
            home.SelectQuickPlayMode(hill);
            int crown=Array.FindIndex(home.QuickPlayMaps,title=>title.Contains("Crown"));
            Require(crown>=0,"Quick Play offers the compatible Crown Summit arena");
            home.StartQuickPlay(crown);
            yield return Until(()=>RoomGameExperience.Current?.GamePhase==RoomGamePhase.Playing,"Quick Play starts the selected game directly",75);
            var experience=RoomGameExperience.Current;
            Require(MatchSetup.ModeId=="hill"&&MatchSetup.MapId=="mode-koth","Selected map and mode were loaded");
            experience.SetExperience(GameExperience.Demo);
            Require(experience.Experience==GameExperience.Game&&!experience.CanConfigureExperience,"Play room rejects the Developer toggle");
            experience.RequestReturn();
            yield return Until(()=>IslandLobby.Current&&experience.GamePhase==RoomGamePhase.Selected&&
                experience.GameStatus.StartsWith("NEXT",StringComparison.Ordinal),
                "The lobby reveals a mode/map pair while counting down",60);
            Require(experience.CountdownSeconds>0&&experience.CountdownSeconds<=30,
                "The live lobby countdown is within the 30-second window ("+experience.CountdownSeconds+" seconds)");
            yield return Until(()=>IslandLobby.Current&&IslandLobby.Current.SurvivorBots?.Count==9,"Returning Play lobby fills to ten including player",45);
            Require(!IslandLobby.Current.Room.Connected,"Quick Play is available offline");
            yield return Until(()=>experience.GamePhase==RoomGamePhase.Playing&&!IslandLobby.Current,
                "The selected rotation launches automatically",70);
            SceneManager.LoadScene("Home");yield return Until(()=>Object.FindFirstObjectByType<HomeSession>(),"Home can reopen");
            home=Object.FindFirstObjectByType<HomeSession>();home.Demo();
            yield return Until(()=>IslandLobby.Current&&IslandLobby.Current.CanStart,"Developer opens the lobby directly",60);
            Require(IslandLobby.Current.Room.SharedDemoControls&&RoomGameExperience.Current.Experience==GameExperience.Demo,
                "The Developer lobby grants shared development controls");
            if(SessionState.GetBool(Key+"PlayEntryOnly",false))yield break;
            if(SessionState.GetBool(Key+"QuestOffline",false))
            {
                var lobbyView=Object.FindFirstObjectByType<IslandLobbyView>();
                var marina=lobbyView?lobbyView.GetComponent<DeadlyJenga.CandyArt.Marina.MarinaScreen>():null;
                Require(marina?marina.Invoke("marina-modes"):lobbyView&&lobbyView.InvokeChoice("mode-current"),
                    "Lobby world terminal opens the current mode picker");
                var survivor=IslandLobby.Current.Player.gameObject.GetComponent<CastleSurvivor>();
                survivor.controlMode=FlyingHand.ControlMode.VR;survivor.RefreshMode();
                survivor.Place(lobbyView.WardrobePosition+Vector3.up*.04f,Quaternion.Euler(0,80,0));
                bool oldInput=survivor.InputSuspended;
                var eye=survivor.ViewCamera;
                lobbyView.SetWardrobeOpen(true);yield return null;
                Require(lobbyView.WardrobeOpen&&survivor.InputSuspended&&survivor.ViewCamera==eye,"Wardrobe pauses movement without swapping the tracked eye");
                var panel=(Transform)typeof(IslandLobbyView).GetField("wardrobePanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(lobbyView);
                var forward=Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
                Require(Vector3.Dot((panel.position-eye.transform.position).normalized,forward)>.92f,"Wardrobe aligns to the eye line when opened sideways");
                Require(lobbyView.InvokeChoice("wardrobe-open")&&!lobbyView.WardrobeOpen&&survivor.InputSuspended==oldInput,"Wardrobe Done restores input");
                IslandLobby.Current.SetMenu(false);
                lobbyView.SetWardrobeOpen(true);
                Require(lobbyView.WardrobeOpen,"Wardrobe can re-enter");
                yield return VerifyWardrobeEscape(lobbyView);
            }

            IslandLobby.Current.SelectMap("castle");
            IslandLobby.Current.StartOrCancel();
            yield return Until(()=>Services.Session?.Demo!=null,"Developer lobby starts the actual Game session",60);
            Require(MatchSetup.MapId=="castle"&&MatchSetup.ModeId=="demo","Demo selects original castle and sandbox mode");
            Require(Services.World!=null&&Services.Session.Player!=null,"Castle world and local player initialize");

            if(SessionState.GetBool(Key+"QuestOffline",false))
            {
                var session=Services.Session;
                Require(MatchRuntime.Current is IDemoEquipmentControls grant&&grant.GiveEquipment(EquipmentKind.DualRifle),"Demo grants the real duplex rifle");
                var player=session.Player.gameObject.GetComponent<CastleSurvivor>();
                var equipment=player.GetComponent<IEquipmentControls>();
                equipment.SetEquipped(true);yield return new WaitForSecondsRealtime(.35f);
                Require(equipment.Equipment.drawn&&!equipment.BlocksTraversal,"Drawn duplex preserves traversal");
                player.controlMode=FlyingHand.ControlMode.VR;player.RefreshMode();session.SetMenu(false);
                yield return new WaitForSecondsRealtime(.35f);
                var rifle=player.GetComponentsInChildren<Transform>().FirstOrDefault(t=>t.name=="Rifle optic");
                var shotgun=player.GetComponentsInChildren<Transform>().FirstOrDefault(t=>t.name=="Shotgun optic");
                Require(rifle&&shotgun,"Both production optic sockets exist on the equipped weapon");
                var sight=Object.FindFirstObjectByType<CandyGunSights>();
                Require(sight,"Live sight renderer is active");
                var flags=BindingFlags.NonPublic|BindingFlags.Instance;
                var tick=typeof(CandyGunSights).GetMethod("LateUpdate",flags);
                var lensField=typeof(CandyGunSights).GetField("lens",flags);
                var camera=player.ViewCamera.transform;var savedCamera=new Pose(camera.position,camera.rotation);
                bool suspended=player.InputSuspended;
                try
                {
                    player.InputSuspended=false; // The no-headset editor pauses its XR input.
                    float scopeScale=Mathf.Abs(rifle.lossyScale.z);
                    camera.SetPositionAndRotation(rifle.position-rifle.forward*(.10f*scopeScale),rifle.rotation);
                    tick.Invoke(sight,null);
                    var lens=(GameObject)lensField.GetValue(sight);
                    string diagnostic=$"VR={session.IsVR} sameCamera={session.ActiveCamera==player.ViewCamera} suspended={player.InputSuspended} menu={session.MenuOpen} mode={equipment.Equipment.shotgun} stereo={player.ViewCamera.stereoEnabled} scale={scopeScale} optic={typeof(CandyGunSights).GetField("optic",flags).GetValue(sight)}";
                    Require(lens&&lens.activeSelf&&lens.transform.parent==rifle.Find("Optic lens"),"Raising the production rifle to the synthetic eye enables the magnifying lens without grip ("+diagnostic+")");
                    camera.position+=rifle.right*(.10f*scopeScale);tick.Invoke(sight,null);
                    Require(!lens.activeSelf,"Lateral eye offset hides the magnifying lens");
                }
                finally{player.InputSuspended=suspended;camera.SetPositionAndRotation(savedCamera.position,savedCamera.rotation);}
                equipment.ToggleRifleMode();yield return new WaitForSecondsRealtime(.45f);
                Require(equipment.Equipment.shotgun&&Mathf.Approximately(sight.Magnification,1),"Shotgun mode uses an unmagnified sight");
                var carriage=shotgun.parent;var root=carriage.parent;
                Require(root.InverseTransformPoint(shotgun.position).y>root.InverseTransformPoint(rifle.position).y,"Shotgun red dot rotates into the upper active position");
                equipment.SetEquipped(false);yield return null;
                Require(!equipment.Equipment.drawn&&!equipment.BlocksTraversal,"Holstering the duplex leaves traversal available");
                player.controlMode=FlyingHand.ControlMode.Desktop;player.RefreshMode();
                session.SetRole(true);yield return null;
                Require(session.PlayingHand&&session.Hand?.ViewCamera,"Flying hand takes camera ownership");
                var actor=session.Hand.gameObject.GetComponent<CastleHandActor>();
                var follow=actor.follow;
                actor.motor.ControlModeOverride=FlyingHand.ControlMode.VR;actor.motor.RefreshControlMode();
                var trackedEyeRotation=follow.viewCamera.transform.localRotation;
                follow.SnapToTarget();var heading=follow.transform.rotation;
                var target=follow.target;target.rotation=Quaternion.Euler(0,60,0)*target.rotation;
                follow.StepFollow(.5f);
                Require(Quaternion.Angle(heading,follow.transform.rotation)>20&&Quaternion.Angle(trackedEyeRotation,follow.viewCamera.transform.localRotation)<.01f,"Flying camera follows vehicle yaw without overwriting tracked head rotation");
                session.SetRole(false);yield return null;
                Require(!session.PlayingHand&&session.ActiveCamera==session.Player.ViewCamera,"Returning to survivor restores its active camera");
                MatchRuntime.Current.ReturnToLobby();
                yield return Until(()=>IslandLobby.Current&&Object.FindFirstObjectByType<IslandLobbyView>(),"Match returns to the real lobby");
            }
            SceneManager.LoadScene("Home");yield return Until(()=>Object.FindFirstObjectByType<HomeMenuView>(),"Home reopens after Game");
            if(SessionState.GetBool(Key+"QuestOffline",false))yield break;
            oldPeer=NetworkProjectConfig.Global.PeerMode;peerChanged=true;NetworkProjectConfig.Global.PeerMode=NetworkProjectConfig.PeerModes.Multiple;
            home=Object.FindFirstObjectByType<HomeSession>();home.Host();
            yield return Until(()=>IslandLobby.Current&&IslandRoomConnection.Instance.Connected,"Home Host creates real Photon room and opens lobby",60);
            var room=IslandRoomConnection.Instance;var lobby=IslandLobby.Current;
            yield return new WaitForSecondsRealtime(1.5f);
            Require(room.IsHost&&lobby.SurvivorBots.Count==0&&!HomeSession.AutofillLobby,"Host lobby has zero bots");
            var app=Fusion.Photon.Realtime.PhotonAppSettings.Global.AppSettings.GetCopy();app.FixedRegion=room.Region;app.AppVersion=(app.AppVersion??"")+"/"+room.Catalog.NetworkVersion;
            var go=new GameObject("Home join transport fixture");Object.DontDestroyOnLoad(go);probe=go.AddComponent<NetworkRunner>();
            var connect=probe.StartGame(new StartGameArgs{GameMode=GameMode.Client,SessionName=room.Code,EnableClientSessionCreation=false,CustomPhotonAppSettings=app,Config=IslandRoomConnection.MigrationConfig(),Scene=new NetworkSceneInfo(),SceneManager=go.AddComponent<NetworkSceneManagerDefault>()});
            yield return Task(connect,"Second Fusion runner joins Home-created room");Require(connect.Result.Ok&&room.HumanCount==2,"Home host accepts another real network player");
            yield return Task(probe.Shutdown(),"Fixture client shuts down");Object.Destroy(go);probe=null;
            yield return Task(room.Leave(),"Home-created room closes cleanly");
            yield return new WaitForSecondsRealtime(1.5f);Require(lobby.SurvivorBots.Count==0,"Host entry remains bot-free after disconnect");
            SceneManager.LoadScene("Home");yield return Until(()=>Object.FindFirstObjectByType<HomeMenuView>(),"Home is ready for independent Join test");
            home=Object.FindFirstObjectByType<HomeSession>();room=IslandRoomConnection.Instance;
            string address=IslandRoomAddress.Create(room.Region);
            go=new GameObject("Independent Home join host");Object.DontDestroyOnLoad(go);probe=go.AddComponent<NetworkRunner>();
            var host=probe.StartGame(new StartGameArgs{GameMode=GameMode.Host,SessionName=address,PlayerCount=10,IsVisible=false,CustomPhotonAppSettings=app,Config=IslandRoomConnection.MigrationConfig(),Scene=new NetworkSceneInfo(),SceneManager=go.AddComponent<NetworkSceneManagerDefault>()});
            yield return Task(host,"Independent Photon host starts for Home Join test");Require(host.Result.Ok,"Independent host creates a real room");
            home.Code=address;home.JoinCode();
            yield return Until(()=>IslandLobby.Current&&room.Connected&&!room.Busy,"Home join code connects and opens actual guest lobby",60);
            Require(!room.IsHost&&room.HumanCount==2,"Home Join enters as guest rather than creating a new room");
            yield return new WaitForSecondsRealtime(1.2f);Require(IslandLobby.Current.SurvivorBots.Count==0,"Joined lobby contains no autofill bots");
            yield return Task(room.Leave(),"Home guest connection closes cleanly");
            yield return Task(probe.Shutdown(),"Independent fixture host shuts down");Object.Destroy(go);probe=null;
            Require(errors==0,"Home, lobby, castle and two-runner transport complete without errors");
        }
    }
}
