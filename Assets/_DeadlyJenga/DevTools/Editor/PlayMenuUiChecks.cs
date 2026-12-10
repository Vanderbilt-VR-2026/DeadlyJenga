using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using DeadlyJenga.Presentation;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    // Q102: the Play lobby's real cinema terminal, driven through its own buttons in actual Play Mode.
    // Home > PLAY MODE > Marina lobby, then:
    //   RunScreens        start screen, CUSTOM > PvP > mode > map launch, CUSTOM > Survival > map launch,
    //                     plus the edit-mode PlayMenuChecks (draw order, STOP flow, Extinction schedule).
    //   RunAutoEverything main AUTO PLAY: 2 cycles, then STOP during the lobby interval.
    //   RunAutoPvp        PvP AUTO PLAY / RANDOM: 2 cycles, then STOP from the tablet during the match.
    //   RunAutoSurvival   Survival AUTO PLAY / RANDOM MAP: 2 cycles, then STOP on the terminal.
    //   RunXr             Start/Stop and the Survival pager, driven by simulated controller trigger input.
    // Short timings (3 s interval, 3 s results) keep the cycles fast. Reports and PNGs: Logs/Validation/PlayMenuUi.
    [InitializeOnLoad]
    public static class PlayMenuUiChecks
    {
        const string Key = "PlayMenuUiChecks";
        const string Seen = "DeadlyJenga.MovementTutorialSeen.VR", SeenDesktop = "DeadlyJenga.MovementTutorialSeen", Mode = "DeadlyJenga.PreferredControlMode";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type MenuAimType = typeof(MarinaScreen).Assembly.GetType("DeadlyJenga.Presentation.MenuAim");
        static readonly MethodInfo PhysicalPose = MenuAimType?.GetMethod("PhysicalPose", BindingFlags.Public | BindingFlags.Static);
        static readonly MethodInfo PickTarget = typeof(MarinaScreen).GetMethod("PickTarget", Any);
        static string Folder => Path.GetFullPath("Logs/Validation/PlayMenuUi");
        static string Stage => SessionState.GetString(Key + "Stage", "screens");
        static string Report => Path.Combine(Folder, "report-" + Stage + ".txt");
        static bool failed;
        static readonly List<CandySound> vipHudSounds = new List<CandySound>();
        static int errors;
        static Vector3 origin;

        static PlayMenuUiChecks() => EditorApplication.playModeStateChanged += State;

        public static void RunMatchCards() => Begin("match-cards", false);
        public static void RunVipHudAndResults() => Begin("vip-hud-results", false);
        public static void RunVipTrackingXr() => Begin("vip-tracking", false);
        public static void RunMatchReturn() => Begin("match-return", false);
        public static void RunDrownedResultsAndMarinaArrival() => Begin("drowned-results-and-arrival", false);
        public static void RunMapTravelPreview() => Begin("map-travel-preview", true);
        public static void RunScreens() => Begin("screens", false);
        public static void RunMainEntryReview() => Begin("main-entry-review", false);
        public static void RunTerminalClarity() => Begin("terminal-clarity", false);
        public static void RunPvpLoadout() => Begin("pvp-loadout", false);
        public static void RunPvpDisasters() => Begin("pvp-disasters", false);
        public static void RunTeamEliminationRoster() => Begin("team-elimination-roster", false);
        public static void RunSprintBalance() => Begin("sprint-balance", false);
        public static void RunPvpLoadoutNetwork() => Begin("pvp-loadout-network", false);
        static bool testingLoadoutTransport;
        public static void RunAutoEverything() => Begin("auto-all", false);
        public static void RunAutoplayResultHandoff() => Begin("auto-result-handoff", false);
        public static void RunAutoPvp() => Begin("auto-pvp", false);
        public static void RunAutoSurvival() => Begin("auto-survival", false);
        public static void RunCoastalGulls() => Begin("coastal-gulls", false);
        public static void RunTerminalAudio() => Begin("terminal-audio", false);
        public static void RunLobbySocial() => Begin("lobby-social", false);
        public static void RunReturningMapsPublicVip() => Begin("returning-maps-public-vip", false);
        public static void RunPublicBotMotion() => Begin("public-bot-motion", false);
        public static void RunPvpBotEngagement() => Begin("pvp-bot-engagement", false);
        public static void RunTravelAuditLobbyOnly() => Begin("travel-audit-lobby-only", false);
        public static void RunTravelAuditLobbyAndCargo() => Begin("travel-audit-lobby-cargo", false);
        public static void RunTravelAuditIslands() => Begin("travel-audit-islands", false);
        public static void RunTravelAuditCustom() => Begin("travel-audit-custom", false);
        public static void RunMarinaVisitIsolation() => Begin("marina-visit-isolation", false);
        public static void RunMarinaVisitIceIsolation() => Begin("marina-visit-ice-isolation", false);
        public static void RunMarinaVisitRecovery() => Begin("marina-visit-recovery", false);
        public static void RunLobbyTablet() => Begin("lobby-tablet", false);
        public static void RunXr() => Begin("xr", true);

        static void Begin(string stage, bool xr)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            Directory.CreateDirectory(Folder);
            SessionState.SetString(Key + "Stage", stage);
            SessionState.SetBool(Key + "Xr", xr);
            File.WriteAllText(Report, $"Q102 Play menu · stage {stage} · {(xr ? "PC-simulated XR headset" : "desktop")} · actual Unity Play Mode {DateTime.Now:s}\n" +
                "No physical Quest. Solo host (no guests).\n");
            bool editFailed = false;
            if (stage == "travel-audit-lobby-cargo")
            {
                BotObjectiveContractChecks.Run();
                editFailed = !BotObjectiveContractChecks.LastPassed;
                string contract = ProjectPath.Report("BotObjectiveContracts.txt");
                if (File.Exists(contract)) File.AppendAllText(Report, File.ReadAllText(contract));
            }
            if (stage is "screens" or "sprint-balance")
            {
                // The edit-mode rules check lives in GameSession.Editor; call it by name so this assembly needs no new reference.
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("DeadlyJenga.CastlePrototype.EditorTools.PlayMenuChecks", false))
                    .FirstOrDefault(t => t != null);
                int failures = type == null ? -1 : (int)type.GetMethod("RunChecks").Invoke(null, null);
                editFailed = failures != 0;
                string text = File.Exists(ProjectPath.Report("PlayMenuChecks.report.txt")) ? File.ReadAllText(ProjectPath.Report("PlayMenuChecks.report.txt")) : "";
                File.AppendAllText(Report, "---- edit-mode PlayMenuChecks (failures " + failures + ") ----\n" + text + "---- live terminal ----\n");
            }
            SessionState.SetBool(Key + "Failed", false);
            SessionState.SetBool(Key + "EditFailed", editFailed);
            SessionState.EraseBool(Key + "Failed");
            SessionState.SetBool(Key + "Legacy", SessionState.GetBool(IslandLobby.LegacyLobbyPreference, false));
            SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
            Preferences(true);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));
            EditorApplication.EnterPlaymode();
        }

        // Tutorials already seen, desktop or simulated-XR input; the user's own values come back afterwards.
        static void Preferences(bool prepare)
        {
            foreach (var key in new[] { Seen, SeenDesktop, Mode })
            {
                if (prepare) SessionState.SetInt(Key + key, PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : -1);
                int value = prepare ? (key == Mode ? XRSimulationManager.AutoDetect : 1) : SessionState.GetInt(Key + key, -1);
                if (value < 0) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetInt(key, value);
            }
            PlayerPrefs.Save();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failed = SessionState.GetBool(Key + "EditFailed", false); errors = 0;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("Play menu UI check");
                Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                Preferences(false);
                if (SessionState.GetBool(Key + "Legacy", false)) SessionState.SetBool(IslandLobby.LegacyLobbyPreference, true);
                failed |= SessionState.GetBool(Key + "Failed", false);
                int exitCode = failed ? 2 : 0;
                File.AppendAllText(Report, $"COMPLETE {(failed ? "FAIL" : "PASS")} runtimeErrors={errors}\n");
                if (SessionState.GetString("DJWarm.id", "") != "")
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
                }
                else if (Application.isBatchMode) EditorApplication.Exit(exitCode);
            }
        }

        static void OnLog(string message, string stack, LogType kind)
        {
            // The two bare Photon probes send gameplay packets without loading duplicate Game scenes.
            if (testingLoadoutTransport && kind == LogType.Error &&
                message.EndsWith("PeerModes.Multiple requires a scene to be set in StartGameArgs.Scene. Set a scene or disable Multiple Peer mode in the NetworkProjectConfig.", StringComparison.Ordinal))
            {
                File.AppendAllText(Report, "TRANSPORT FIXTURE NOTE " + message + "\n");
                return;
            }
            if (kind is LogType.Error or LogType.Exception or LogType.Assert)
            {
                errors++; failed = true; SessionState.SetBool(Key + "Failed", true);
                File.AppendAllText(Report, "ERROR " + message + "\n" + stack + "\n");
            }
        }

        static void Note(string line) { File.AppendAllText(Report, line + "\n"); Debug.Log("[PlayMenuUi] " + line); }
        static bool Check(bool pass, string what)
        {
            Note((pass ? "PASS " : "FAIL ") + what);
            if (!pass) { failed = true; SessionState.SetBool(Key + "Failed", true); }
            return pass;
        }
        static void Require(bool pass, string what) { if (!Check(pass, what)) throw new InvalidOperationException(what); }

        static IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(Run());
            while (stack.Count > 0)
            {
                bool next = false; object value = null;
                try { next = stack.Peek().MoveNext(); if (next) value = stack.Peek().Current; }
                catch (Exception e) { failed = true; SessionState.SetBool(Key + "Failed", true); Note("FAIL " + e); break; }
                if (!next) { stack.Pop(); continue; }
                if (value is IEnumerator child) { stack.Push(child); continue; }
                yield return value;
            }
            if (SessionState.GetBool(Key + "Xr", false)) SimRig.Stop();
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        // ---------------------------------------------------------------- shared steps

        static IslandLobby lobby;
        static MarinaScreen screen;
        static IPlayMenuControls Play => lobby as IPlayMenuControls;

        static IEnumerator Run()
        {
            Application.runInBackground = true;
            AudioListener.volume = 0;
            bool xr = SessionState.GetBool(Key + "Xr", false);
            if (xr) { SimRig.head = new Pose(new Vector3(0, 1.6f, 0), Quaternion.identity); SimRig.Start(); }
            if (Stage.StartsWith("travel-audit-", StringComparison.Ordinal))
            {
                yield return TravelAudit();
                yield break;
            }
            yield return EnterPlayLobby(xr);
            switch (Stage)
            {
                case "coastal-gulls": yield return CoastalGulls(); break;
                case "terminal-audio": yield return TerminalAudio(); break;
                case "lobby-tablet": yield return LobbyTablet(); break;
                case "lobby-social": yield return LobbySocial(); break;
                case "returning-maps-public-vip": yield return ReturningMapsPublicVip(); break;
                case "vip-tracking": yield return VipTracking(); break;
                case "pvp-bot-engagement": yield return PvpBotEngagement(); break;
                case "public-bot-motion": yield return LobbySocial(); yield return SurvivalBotMotion(); break;
                case "marina-visit-isolation": yield return MarinaVisitIsolation("mode-twin-caldera", "Lava ocean"); break;
                case "marina-visit-ice-isolation": yield return MarinaVisitIsolation("mode-needlefrost-keep", "Open sea"); break;
                case "marina-visit-recovery": yield return MarinaVisitRecovery(); break;
                case "screens": yield return Screens(); break;
                case "drowned-results-and-arrival": yield return DrownedResultsAndArrival(); break;
                case "main-entry-review": yield return MainEntryReview(); break;
                case "terminal-clarity": CheckTerminalClarity(); break;
                case "pvp-loadout": yield return PvpLoadout(); break;
                case "pvp-disasters": yield return PvpDisasters(); break;
                case "team-elimination-roster": yield return TeamEliminationRoster(); break;
                case "sprint-balance": yield return IceCastleSurvival(); yield return PvpLoadout(); break;
                case "pvp-loadout-network": yield return PvpLoadout(); break;
                case "match-cards": yield return MatchCards(); break;
                case "map-travel-preview": yield return MapTravelPreview(); break;
                case "vip-hud-results":
                case "match-return":
                    vipHudSounds.Clear();
                    CandyAudioEngine.SoundPlayed += ObserveVipSound;
                    try { yield return MatchCards(true, Stage == "match-return"); }
                    finally { CandyAudioEngine.SoundPlayed -= ObserveVipSound; }
                    break;
                case "auto-result-handoff": yield return AutoplayResultHandoff(); break;
                case "auto-all": yield return AutoCycle(PlayScope.Everything, "play-auto", null, StopKind.Interval); break;
                case "auto-pvp": yield return AutoCycle(PlayScope.Pvp, "play-auto-pvp", new[] { "play-custom", "play-pvp" }, StopKind.Tablet); break;
                case "auto-survival": yield return AutoCycle(PlayScope.Survival, "play-auto-survival", new[] { "play-custom", "play-survival" }, StopKind.Interval); break;
                case "xr": yield return XrStart(); break;
            }
        }

        sealed class TravelFrames : IDisposable
        {
            readonly List<double> intervals = new(12000);
            string phase;
            int frame;
            int rendered;
            double previous;
            double start;

            public TravelFrames()
            {
                EditorApplication.update += Sample;
                RenderPipelineManager.endCameraRendering += Rendered;
            }

            public void Phase(string next)
            {
                if (phase != null)
                {
                    double[] sorted = intervals.ToArray();
                    Array.Sort(sorted);
                    double Percentile(double quantile) => sorted.Length == 0 ? 0 :
                        sorted[Math.Clamp((int)Math.Ceiling(sorted.Length * quantile) - 1, 0, sorted.Length - 1)];
                    Note($"TIMING {phase}: elapsed={EditorApplication.timeSinceStartup - start:F2}s " +
                        $"frames={sorted.Length} gameplayCameraRenders={rendered} p50={Percentile(.50):F2}ms " +
                        $"p95={Percentile(.95):F2}ms p99={Percentile(.99):F2}ms max={Percentile(1):F2}ms " +
                        $">=50ms={sorted.Count(value => value >= 50)} >=100ms={sorted.Count(value => value >= 100)}");
                }
                phase = next;
                intervals.Clear();
                rendered = 0;
                frame = Time.frameCount;
                start = previous = EditorApplication.timeSinceStartup;
            }

            void Sample()
            {
                if (phase == null || frame == Time.frameCount) return;
                frame = Time.frameCount;
                double now = EditorApplication.timeSinceStartup;
                intervals.Add((now - previous) * 1000);
                previous = now;
            }

            void Rendered(ScriptableRenderContext context, Camera camera)
            {
                if (phase != null && camera == Services.Session?.ActiveCamera) rendered++;
            }

            public void Dispose()
            {
                Phase(null);
                EditorApplication.update -= Sample;
                RenderPipelineManager.endCameraRendering -= Rendered;
            }
        }

        sealed class BotIdleSample
        {
            public Vector3 origin;
            public float since;
            public float longest;
            public bool tracking;
        }

        static IEnumerator TravelAudit()
        {
            using var measure = new TravelFrames();
            measure.Phase("Home to Marina");
            yield return EnterPlayLobby(false);
            var approved = Play.PlayMaps("survival").Select(option => option.id).ToArray();
            Note("PUBLIC SURVIVAL MAPS " + string.Join(", ", approved));

            string[] ids = Stage switch
            {
                "travel-audit-lobby-only" => Array.Empty<string>(),
                "travel-audit-lobby-cargo" => new[] { "castle" },
                "travel-audit-islands" => new[] { "block-spires", "tidal-circuit", "mode-tycoon", "mode-walled-castle" },
                _ => new[] { "fossil-basin", "mode-twin-caldera", "mode-sphinx-junction",
                    "mode-needlefrost-keep", "mode-gingerbread-kingdom", "mode-shrine-city" },
            };

            measure.Phase("Marina steady");
            if (Stage is "travel-audit-lobby-only" or "travel-audit-lobby-cargo") yield return AuditGreetingAndMovement();
            else yield return Wait(6);

            foreach (var map in ids)
            {
                if (!approved.Contains(map)) continue;
                measure.Phase(map + " Marina to match");
                Play.StartPlay("survival", map);
                yield return PlayMatch("play:survival/" + map, "Public travel audit");

                var game = Object.FindFirstObjectByType<CastlePlaySession>();
                Require(game && game.Modes, map + " has the real match runtime");
                measure.Phase(map + " live Survival");
                yield return MeasureBotIdle(game.SurvivorBots, map, 20);

                measure.Phase(map + " match to Marina");
                yield return AuditMatchReturn(game, map, measure);
                measure.Phase(map + " Marina after return");
                yield return Wait(5);
            }
        }

        static IEnumerator AuditMatchReturn(CastlePlaySession game, string map, TravelFrames measure)
        {
            var clock = (ModeSimulation)typeof(MatchModeRuntime).GetField("simulation", Any).GetValue(game.Modes);
            var match = MatchRuntime.Current;
            if (match.Frame.phase == RoundPhase.Playing && clock.Rules.roundSeconds > 0)
                typeof(ModeSimulation).GetProperty(nameof(ModeSimulation.Elapsed))
                    .SetValue(clock, clock.Rules.roundSeconds - .10f);

            float deadline = Time.realtimeSinceStartup + 40;
            while (game && match.Frame.phase != RoundPhase.Results && Time.realtimeSinceStartup < deadline)
                yield return null;
            bool results = game && match.Frame.phase == RoundPhase.Results;
            Check(results, map + " reaches production Results");
            if (!results)
            {
                if (game) yield return EndMatchToLobby(map, false);
                yield break;
            }

            measure.Phase(map + " Results to Marina");
            deadline = Time.realtimeSinceStartup + 75;
            while ((!ReferenceEquals(Services.Session, lobby) || game) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Require(ReferenceEquals(Services.Session, lobby) && !game, map + " automatically returns to the retained lobby");
        }

        static IEnumerator AuditGreetingAndMovement()
        {
            var companions = lobby.SurvivorBots;
            var voices = new HashSet<int>();
            var waves = new HashSet<int>();
            var nearbyWaves = new HashSet<int>();
            void OnEmote(GameObject who, string cue)
            {
                if (!who || cue != "FriendlyWave" || !companions.Members.Contains(who)) return;
                waves.Add(who.GetInstanceID());
                var offset = lobby.Player.transform.position - who.transform.position;
                if (offset.sqrMagnitude < 16 && !Physics.Linecast(who.transform.position + Vector3.up * 1.1f,
                    lobby.Player.transform.position + Vector3.up * 1.1f, SocialBots.SightMask, QueryTriggerInteraction.Ignore))
                {
                    var audio = who.GetComponent<CandyPlayerAudio>();
                    if (audio) nearbyWaves.Add(audio.GetInstanceID());
                }
            }
            void OnSound(int id, CandySound cue, AudioClip clip)
            {
                if (cue == CandySound.FriendlyWave && clip && clip.samples > 0) voices.Add(id);
            }

            var position = lobby.Player.transform.position;
            var rotation = lobby.Player.transform.rotation;
            GameEvents.Emoted += OnEmote;
            CandyAudioEngine.OneShotPlayed += OnSound;
            try
            {
                float deadline = Time.realtimeSinceStartup + 25;
                while (companions.Count < 3 && Time.realtimeSinceStartup < deadline) yield return null;
                Require(companions.Count >= 3, "Marina fills with companion bots");
                var stop = lobby.transform.TransformPoint(new Vector3(4.5f, 1, -4.5f));
                lobby.Player.Place(stop, Quaternion.identity);
                yield return MeasureBotIdle(companions, "Marina lobby", 25);
                Check(waves.Count >= 2, $"Distinct companions emitted friendly gestures ({waves.Count})");
                Check(nearbyWaves.Count > 0, $"Companions greeted with the player nearby and unobstructed ({nearbyWaves.Count})");
                Check(voices.Overlaps(nearbyWaves),
                    $"The classic friendly cue reached the audio engine with a valid clip and matching bot owner ({voices.Count})");
            }
            finally
            {
                GameEvents.Emoted -= OnEmote;
                CandyAudioEngine.OneShotPlayed -= OnSound;
                lobby.Player.Place(position, rotation);
            }
        }

        static IEnumerator MeasureBotIdle(ISurvivorBotPopulation population, string label, float seconds)
        {
            var candidates = new Dictionary<CastleSurvivor, BotIdleSample>();
            float begun = Time.time;
            float deadline = Time.realtimeSinceStartup + seconds * 3 + 8;
            int hazards = 0;
            int climbs = 0;
            void OnHazard(HazardType type, Vector3 point) => hazards++;
            GameEvents.HazardStarted += OnHazard;
            try
            {
                while (Time.time - begun < seconds && Time.realtimeSinceStartup < deadline)
                {
                    float now = Time.time;
                    foreach (var member in population.Members)
                    {
                        var bot = member ? member.GetComponent<CastleSurvivor>() : null;
                        if (!bot) continue;
                        if (!candidates.TryGetValue(bot, out var sample))
                            candidates.Add(bot, sample = new BotIdleSample());
                        if (!bot.Alive || !member.activeInHierarchy)
                        {
                            sample.tracking = false;
                            continue;
                        }
                        var feet = bot.transform.position;
                        if (!sample.tracking)
                        {
                            sample.origin = feet;
                            sample.since = now;
                            sample.tracking = true;
                        }
                        sample.longest = Mathf.Max(sample.longest, now - sample.since);
                        if ((feet - sample.origin).sqrMagnitude >= .45f * .45f)
                        {
                            sample.origin = feet;
                            sample.since = now;
                        }
                        if (bot.Climbing || bot.Vaulting) climbs++;
                    }
                    yield return Wait(.2f);
                }
            }
            finally { GameEvents.HazardStarted -= OnHazard; }

            float gameSeconds = Time.time - begun;
            Check(gameSeconds >= seconds && candidates.Count >= 3,
                $"{label}: completed {gameSeconds:F1}s with {candidates.Count} bots, {hazards} hazard starts");
            var prolonged = candidates.Where(pair => pair.Value.longest > 5).ToArray();
            foreach (var pair in prolonged)
            {
                var brain = pair.Key ? pair.Key.GetComponent<DeadlyJenga.CastleBots.CastleBotBrain>() : null;
                Note($"IDLE {label}: {pair.Key?.name} {pair.Value.longest:F2}s " +
                    $"action={brain?.CurrentAction} goal={brain?.ObjectiveId} state={brain?.MovementState}");
            }
            Check(prolonged.Length == 0, $"{label}: no living bot stayed within 0.45 m over 5s ({prolonged.Length}/{candidates.Count})");
            if (label == "Marina lobby") Check(climbs == 0, $"Marina companions stayed grounded ({climbs} climb or vault samples)");
        }

        static IEnumerator LobbySocial()
        {
            float until = Time.realtimeSinceStartup + 20;
            while (lobby.SurvivorBots.Count < 3 && Time.realtimeSinceStartup < until) yield return null;
            var members = lobby.SurvivorBots.Members.Where(member => member).ToArray();
            Require(members.Length >= 3, "The actual Play lobby populates at least one companion group");
            var starts = members.Select(member => member.transform.position).ToArray();
            var waves = new HashSet<GameObject>();
            void OnEmote(GameObject who, string cue)
            {
                if (cue == "FriendlyWave" && members.Contains(who)) waves.Add(who);
            }

            var plaza = lobby.transform.TransformPoint(new Vector3(4.5f, .72f, -2.5f));
            var arrival = lobby.transform.TransformPoint(new Vector3(-10, .72f, -8));
            var climbed = new HashSet<GameObject>();
            bool gathered = false;
            GameEvents.Emoted += OnEmote;
            try
            {
                until = Time.realtimeSinceStartup + 32;
                while (Time.realtimeSinceStartup < until)
                {
                    int atPlaza = members.Count(member => member && (member.transform.position - plaza).sqrMagnitude < 16);
                    int atArrival = members.Count(member => member && (member.transform.position - arrival).sqrMagnitude < 16);
                    gathered |= atPlaza >= 2 || atArrival >= 2;
                    foreach (var member in members)
                    {
                        var motor = member ? member.GetComponent<CastleSurvivor>() : null;
                        if (motor && (motor.Climbing || motor.Vaulting)) climbed.Add(member);
                    }
                    if (gathered && waves.Count >= 2) break;
                    yield return Wait(.25f);
                }
                int traveled = members.Where((member, index) =>
                    member && (member.transform.position - starts[index]).sqrMagnitude > 4).Count();
                Check(gathered && traveled >= 2, $"Companions walk to a shared Marina stop ({traveled} moved over 2 m)");
                Check(waves.Count >= 2, $"Distinct lobby bots perform grounded friendly gestures ({waves.Count} seen)");
                Check(climbed.Count == 0, $"Lobby gatherings use ground movement without climbing terminals ({climbed.Count} climbed or vaulted)");
            }
            finally { GameEvents.Emoted -= OnEmote; }
        }

        static IEnumerator ReturningMapsPublicVip()
        {
            var maps = new[] { "mode-sphinx-junction", "mode-needlefrost-keep", "mode-tycoon" };
            foreach (var mode in new[] { "teamtickets", "vip", "survival" })
            {
                var offered = Play.PlayMaps(mode).Select(option => option.id).ToHashSet();
                foreach (var map in maps)
                    Check(offered.Contains(map), $"public terminal offers {map} in {mode}");
                Check(!offered.Contains("mode-walled-castle"), $"Castle stays paused in public {mode}");
            }

            foreach (string map in maps)
            {
                Play.StartPlay("vip", map);
                yield return PlayMatch("play:vip/" + map, map + " public VIP");
                var game = Object.FindFirstObjectByType<CastlePlaySession>();
                Require(game && game.Modes.Frame.rules.teamCount == 4 && game.Modes.Frame.rules.roundSeconds == 240,
                    map + " runs public VIP with four teams and four minutes");
                yield return ApprovedMapMatchChecks.CheckPublicBotRoaming(game, "vip", 30f,
                    (pass, message) => Check(pass, map + ": " + message),
                    message => Note(map + ": " + message));
                yield return EndMatchToLobby(map + " public VIP", false);
            }
        }

        static IEnumerator VipTracking()
        {
            string map = Play.PlayMaps("vip")[0].id;
            Play.StartPlay("vip", map);
            yield return PlayMatch("play:vip/" + map, "VIP tracking in public play");
            var game = Object.FindFirstObjectByType<CastlePlaySession>();
            var motor = game.Player.gameObject.GetComponent<CastleSurvivor>();
            var match = MatchRuntime.Current;
            PlayerPrefs.SetInt(Mode, XRSimulationManager.VRHeadset);
            motor.controlMode = FlyingHand.ControlMode.VR;
            motor.RefreshMode();
            game.SendMessage("OnApplicationFocus", true);
            game.SetMenu(false);
            float until = Time.realtimeSinceStartup + 15;
            Canvas hud = null;
            UnityEngine.UI.Text role = null;
            while (Time.realtimeSinceStartup < until)
            {
                hud = game.ActiveCamera.GetComponentsInChildren<Canvas>(true)
                    .FirstOrDefault(item => item.name == "Visual - match telemetry" && item.isActiveAndEnabled);
                role = hud ? hud.transform.Find("Your VIP role")?.GetComponentInChildren<UnityEngine.UI.Text>() : null;
                if (role && role.gameObject.activeInHierarchy &&
                    hud.GetComponentsInChildren<UnityEngine.UI.Text>().Any(item => item.name == "Rival VIP blip")) break;
                yield return null;
            }
            Require(game.IsVR && hud && hud.renderMode == RenderMode.WorldSpace && role,
                $"Real VIP match shows one world-space HUD and role card in simulated XR (canvas={hud}, role={role})");
            var own = match.Frame.players.First(row => row.id == match.LocalActorId);
            var friendly = match.Frame.players.FirstOrDefault(row => row.team == own.team && row.isVip && row.alive);
            Require(friendly != null && (friendly.id == own.id
                    ? role.text.Contains("YOU ARE THE VIP")
                    : role.text.Contains("PROTECT YOUR VIP") && role.text.Contains(friendly.name)),
                "Viewer is explicitly told that they are VIP or given their friendly VIP name");
            var rival = hud.GetComponentsInChildren<UnityEngine.UI.Text>().First(item => item.name == "Rival VIP blip");
            Check(rival.text == "KILL" && rival.transform.parent.GetComponentsInChildren<UnityEngine.UI.Image>()
                .Any(item => item.name == "Candy objective emblem" && item.rectTransform.rect.width >= 50),
                "Rival targets use a larger KILL diamond on the real HUD");
            var arrows = hud.GetComponentsInChildren<UnityEngine.UI.Text>().Where(item => item.name == "VIP bearing arrow").ToArray();
            Canvas.ForceUpdateCanvases();
            Check(arrows.Length > 0 && arrows.All(arrow => arrow.cachedTextGenerator.characterCountVisible > 0),
                "Offscreen VIP cues generate visible directional-arrow glyphs");
            Check(role.cachedTextGenerator.characterCountVisible >= 20 &&
                role.transform.parent.GetComponent<UnityEngine.UI.Image>().color.grayscale < .35f,
                "The dark role card renders readable text and the teammate name or personal instruction");
            FaceOpenSpace(game);
            until = Time.realtimeSinceStartup + 15;
            while (Time.realtimeSinceStartup < until && hud.transform.Find("Mode introduction").gameObject.activeInHierarchy)
                yield return null;
            EyeShot(game.ActiveCamera, "vip-role-and-bearing");
        }

        static IEnumerator PvpBotEngagement()
        {
            BotObjectiveContractChecks.Run();
            Require(BotObjectiveContractChecks.LastPassed, "Authored bot objective contracts pass");
            var approved = Play.PlayMaps("vip");
            Require(approved.Count > 0, "Public VIP offers a playable map");
            string map = approved[0].id;
            Play.StartPlay("vip", map);
            yield return PlayMatch("play:vip/" + map, "Public VIP bot engagement");
            var game = Object.FindFirstObjectByType<CastlePlaySession>();
            var match = MatchRuntime.Current;
            float until = Time.realtimeSinceStartup + 20;
            while (game.SurvivorBots.Count < 4 && Time.realtimeSinceStartup < until) yield return null;
            var bots = game.SurvivorBots.Members.Where(member => member)
                .Select(member => member.GetComponent<DeadlyJenga.CastleBots.CastleBotBrain>())
                .Where(brain => brain).ToArray();
            Require(bots.Length >= 4 && match.Frame.teams.Length == 4, "Four-team public VIP fills with real survivor bots");
            var starts = bots.Select(bot => bot.TravelDistance).ToArray();
            var ids = new HashSet<string>(match.Frame.players.Where(player => player.bot).Select(player => player.id));
            var actions = new Dictionary<int, EquipmentActionFrame>();
            float started = Time.time;
            until = Time.realtimeSinceStartup + 55;
            while (Time.time - started < 24 && Time.realtimeSinceStartup < until &&
                match.Frame.phase == RoundPhase.Playing)
            {
                foreach (var action in match.Frame.equipmentActions)
                    if (ids.Contains(action.actor)) actions[action.id] = action;
                yield return Wait(.18f);
            }

            int moved = 0;
            for (int i = 0; i < bots.Length; i++)
            {
                var bot = bots[i];
                if (!bot) continue;
                float travel = bot.TravelDistance - starts[i];
                if (travel > 1.5f) moved++;
                Note($"VIP BOT {bot.name} moved={travel:F2}m objective={bot.ObjectiveId} " +
                    $"action={bot.CurrentAction} shots={bot.WeaponShotsAccepted} equipment={bot.WeaponReason}");
            }
            var blasterUsers = actions.Values.Where(action => action.kind == EquipmentKind.Blaster &&
                action.action == EquipmentAction.Shot).Select(action => action.actor).Distinct().Count();
            var pickups = actions.Values.Count(action => action.action is EquipmentAction.Pickup or EquipmentAction.Swap &&
                action.kind is not (EquipmentKind.Blaster or EquipmentKind.BarbedBat));
            Check(moved >= (bots.Length + 1) / 2, $"Most public VIP bots moved beyond their spawn ({moved}/{bots.Length})");
            Check(blasterUsers > 0, $"Authoritative PvP blaster firing from {blasterUsers} separate bots");
            Note($"Observed {pickups} bot acquisitions/swaps of non-starter equipment");
            if (pickups == 0)
            {
                // Stage visible upgrades after the unmodified match observation. The real director,
                // traversal, reach checks and inventory receipt still handle the pickup.
                var registered = new HashSet<int>();
                foreach (var bot in bots)
                {
                    if (!bot || !bot.Motor.Alive || bot.Respawning || !bot.Motor.Grounded ||
                        !match.Frame.players.Any(row => row.id == bot.Motor.ActorId && row.alive && !row.isVip))
                        continue;
                    var forward = Vector3.ProjectOnPlane(bot.transform.forward, Vector3.up).normalized;
                    var point = bot.transform.position + forward * .8f + Vector3.up * .35f;
                    int id = game.Modes.RegisterPickup(new PvpCheckPickup(EquipmentKind.DualRifle, point));
                    if (id > 0) registered.Add(id);
                }
                Require(registered.Count > 0, "Placed reachable ranged upgrades next to eligible non-VIP bots");
                until = Time.realtimeSinceStartup + 13;
                while (Time.realtimeSinceStartup < until && !game.Modes.ObjectiveDirector.History.Any(item =>
                    item.outcome == BotAssignmentOutcome.Succeeded && ids.Contains(item.actor) &&
                    item.objective.StartsWith("collect-equipment/", StringComparison.Ordinal) &&
                    int.TryParse(item.objective.Substring("collect-equipment/".Length), out int id) && registered.Contains(id)))
                    yield return null;
                Check(game.Modes.ObjectiveDirector.History.Any(item =>
                    item.outcome == BotAssignmentOutcome.Succeeded && ids.Contains(item.actor) &&
                    item.objective.StartsWith("collect-equipment/", StringComparison.Ordinal) &&
                    int.TryParse(item.objective.Substring("collect-equipment/".Length), out int id) && registered.Contains(id)),
                    "A real non-VIP bot collected a staged ranged upgrade through its normal objective");
            }
        }

        static IEnumerator SurvivalBotMotion()
        {
            const string map = "castle";
            Play.StartPlay("survival", map);
            yield return PlayMatch("play:survival/" + map, "Public Cargo Disaster Survival for bot motion");
            var game = Object.FindFirstObjectByType<CastlePlaySession>();
            float until = Time.realtimeSinceStartup + 30;
            while (game.SurvivorBots.Count < 3 && Time.realtimeSinceStartup < until) yield return null;
            var bots = game.SurvivorBots.Members.Where(member => member)
                .Select(member => member.GetComponent<DeadlyJenga.CastleBots.CastleBotBrain>())
                .Where(brain => brain).ToArray();
            Require(bots.Length >= 3, "Public Disaster Survival fills with real survivor bots");
            var starts = bots.Select(bot => bot.transform.position).ToArray();
            var distances = bots.Select(bot => bot.TravelDistance).ToArray();
            var changedFacing = bots.Select(bot => bot.transform.forward).ToArray();
            var peakDistance = new float[bots.Length];
            var turned = new bool[bots.Length];
            int hazards = 0;
            void OnHazard(HazardType type, Vector3 point) { hazards++; }
            GameEvents.HazardStarted += OnHazard;
            try
            {
                float started = Time.time;
                until = Time.realtimeSinceStartup + 70;
                while (Time.time - started < 26 && Time.realtimeSinceStartup < until &&
                    game.Modes.Frame.phase == RoundPhase.Playing)
                {
                    for (int i = 0; i < bots.Length; i++)
                    {
                        var bot = bots[i];
                        if (!bot || bot.Respawning || !bot.Motor.Alive) continue;
                        peakDistance[i] = Mathf.Max(peakDistance[i],
                            Vector3.ProjectOnPlane(bot.transform.position - starts[i], Vector3.up).magnitude);
                        turned[i] |= Vector3.Dot(bot.transform.forward, changedFacing[i]) < .85f;
                    }
                    yield return Wait(.25f);
                }
            }
            finally { GameEvents.HazardStarted -= OnHazard; }
            int moved = 0, faced = 0;
            for (int i = 0; i < bots.Length; i++)
            {
                var bot = bots[i];
                if (!bot) continue;
                float traveled = bot.TravelDistance - distances[i];
                if (peakDistance[i] >= 1.2f && traveled >= 1.5f) moved++;
                if (turned[i]) faced++;
                Note($"BOT {bot.name} start={starts[i]} travel={traveled:F2}m displacement={peakDistance[i]:F2}m " +
                    $"turned={turned[i]} action={bot.CurrentAction} state={bot.MovementState} goal={bot.ObjectiveId}");
            }
            Check(hazards > 0, $"The normal public schedule started a disaster during observation ({hazards})");
            Check(moved >= (bots.Length + 1) / 2, $"Most public Disaster Survival bots walked away from their start ({moved}/{bots.Length})");
            Check(faced >= (bots.Length + 1) / 2, $"Most public Disaster Survival bots turned during play ({faced}/{bots.Length})");
        }

        static IEnumerator MarinaVisitIsolation(string map, string waterName)
        {
            var localWater = lobby.GetComponentsInChildren<Renderer>(true).Single(renderer => renderer.name == "Marina ocean");
            var localMaterial = localWater.sharedMaterial;
            Play.StartPlay("survival",map);
            yield return PlayMatch("play:survival/" + map, "Live match for retained Marina visit");
            var session = Object.FindFirstObjectByType<CastlePlaySession>();
            var world = Services.World as Component;
            var matchWater = world ? world.GetComponentsInChildren<Renderer>()
                .SingleOrDefault(renderer => renderer.name == waterName) : null;
            Require(matchWater && matchWater.enabled && !matchWater.forceRenderingOff,
                $"The authored {waterName} renderer is visible in {map}");
            var worldScene = world.gameObject.scene;
            var matchSun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                .FirstOrDefault(light => light.type == LightType.Directional && light.enabled && light.gameObject.scene == worldScene);
            var gradeObject = new GameObject("Visit test match grade");
            if (gradeObject.scene != worldScene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gradeObject, worldScene);
            var grade = gradeObject.AddComponent<UnityEngine.Rendering.Volume>();
            grade.isGlobal = true;
            const string oceanScroll = "_CandyOceanScroll";
            var originalScroll = Shader.GetGlobalVector(oceanScroll);
            var testScroll = new Vector4(9, 2, 0, 0);
            var originalReflection = RenderSettings.reflectionIntensity;
            var originalSky = RenderSettings.skybox;
            session.VisitLobby();
            Require(session.VisitingLobby && lobby.ActiveCamera && ReferenceEquals(Services.World, world),
                "Visiting the retained lobby preserves the live match world");

            var lobbyCamera = lobby.ActiveCamera;
            var canvases = lobby.GetComponentsInChildren<Canvas>(true);
            Require(canvases.Length > 0 && canvases.All(canvas => !canvas.enabled),
                "Lobby terminal canvases stay hidden behind the opaque visit cover");
            bool waterIsolated = false, waveIsolated = false, gradeIsolated = false;
            void CheckCamera(UnityEngine.Rendering.ScriptableRenderContext _, Camera camera)
            {
                if (camera != lobbyCamera) return;
                waterIsolated = matchWater.forceRenderingOff;
                waveIsolated = Mathf.Approximately(Shader.GetGlobalFloat("_DJWaveContactActive"),0) &&
                    Shader.GetGlobalVector(oceanScroll) == Vector4.zero;
                gradeIsolated = !grade.enabled && (!matchSun || !matchSun.enabled) &&
                    RenderSettings.skybox && RenderSettings.skybox != originalSky &&
                    Mathf.Approximately(RenderSettings.reflectionIntensity, 1);
            }

            const string waveContact = "_DJWaveContactActive";
            float originalWave = Shader.GetGlobalFloat(waveContact);
            Shader.SetGlobalFloat(waveContact, 1);
            Shader.SetGlobalVector(oceanScroll, testScroll);
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += CheckCamera;
            try
            {
                Render(lobbyCamera, Path.Combine(Folder, Stage + "-white.png"));
                Check(waterIsolated && waveIsolated && !matchWater.forceRenderingOff &&
                    Shader.GetGlobalVector(oceanScroll) == testScroll &&
                    Mathf.Approximately(Shader.GetGlobalFloat(waveContact), 1),
                    "The visitor camera isolates the authored match water, ocean scroll and wave mask, then restores them");
                Check(gradeIsolated && grade.enabled && (!matchSun || matchSun.enabled) &&
                    RenderSettings.skybox == originalSky && Mathf.Approximately(RenderSettings.reflectionIntensity, originalReflection),
                    "The visitor gets Marina sky and reflection settings without the match sun or global grade, then restores the match look");
            }
            finally
            {
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= CheckCamera;
                Shader.SetGlobalFloat(waveContact, originalWave);
                Shader.SetGlobalVector(oceanScroll, originalScroll);
                Object.Destroy(gradeObject);
            }

            var visitTarget = new RenderTexture(640, 360, 24);
            var previousTarget = lobbyCamera.targetTexture;
            try
            {
                // Batch mode needs a rendered camera frame; the normal Game view drives this in play.
                lobbyCamera.targetTexture = visitTarget;
                float until = Time.realtimeSinceStartup + 7;
                while (Time.realtimeSinceStartup < until && !canvases.Any(canvas => canvas && canvas.enabled))
                {
                    lobbyCamera.Render();
                    yield return Wait(.15f);
                }
            }
            finally
            {
                if (lobbyCamera) lobbyCamera.targetTexture = previousTarget;
                visitTarget.Release();
                Object.Destroy(visitTarget);
            }
            Check(canvases.Any(canvas=>canvas && canvas.enabled),
                "The lobby canvases return as the white cover clears");
            Check(localWater.gameObject.activeInHierarchy && localWater.sharedMaterial == localMaterial,
                "Marina retains its own authored ocean material through visit and reveal");
            Render(lobbyCamera, Path.Combine(Folder, Stage + "-restored.png"));
            session.ReturnToMatch();
            yield return null;
            Check(!session.VisitingLobby && !matchWater.forceRenderingOff && ReferenceEquals(Services.World,world),
                "Returning restores control and the original match water render");
        }

        static IEnumerator DrownedResultsAndArrival()
        {
            var marina = lobby;
            var mosaic = marina.transform.TransformPoint(MayhemMarina.PlazaCenter + Vector3.back * 3.85f);
            var podium = marina.transform.TransformPoint(new Vector3(0, .71f, -2.8f));
            bool AtMosaic() => Mathf.Abs(marina.Player.transform.position.y - mosaic.y) < .4f &&
                Vector3.ProjectOnPlane(marina.Player.transform.position - mosaic, Vector3.up).magnitude < 2.05f;
            bool FacesPodium() => Vector3.Dot(marina.Player.transform.forward,
                Vector3.ProjectOnPlane(podium - marina.Player.transform.position, Vector3.up).normalized) > .94f;
            float landingDeadline = Time.realtimeSinceStartup + 15;
            while (!AtMosaic() && Time.realtimeSinceStartup < landingDeadline) yield return null;
            yield return Wait(.5f);
            Check(AtMosaic() && FacesPodium(), $"Normal lobby entry stands on the candy mosaic facing the podiums ({marina.transform.InverseTransformPoint(marina.Player.transform.position)})");
            var validate = typeof(IslandLobby).GetMethod("TryMarinaSpawnPose", Any);
            var slots = new List<Vector3>();
            for (int slot = 0; slot < 10; slot++)
            {
                object[] arguments = { slot, default(CastleLanProtocol.Pose), "", marina.Player.gameObject, false };
                object result = validate.Invoke(marina, arguments);
                var pose = (CastleLanProtocol.Pose)arguments[1];
                if (result.ToString() == "Accepted") slots.Add(pose.position);
                else Note($"Slot {slot}: {arguments[2]}");
            }
            Check(slots.Count == 10 && slots.All(at => slots.Count(other => Vector3.Distance(at, other) < 1.2f) == 1),
                "All ten mosaic spawn slots have safe floors, clear fit and minimum separation");
            Render(marina.ActiveCamera, Path.Combine(Folder, Stage + "-01-mosaic.png"));

            Play.StartPlay("survival", "castle");
            yield return PlayMatch("play:survival/castle", "Normal Cargo Disaster Survival for late drowning");
            var game = Object.FindFirstObjectByType<CastlePlaySession>();
            var motor = game.Survivor();
            var match = MatchRuntime.Current;
            var clock = (ModeSimulation)typeof(MatchModeRuntime).GetField("simulation", Any).GetValue(game.Modes);
            Require(clock != null && motor && game.HasWorldAuthority, "The normal Disaster Survival round and local body are active");
            PlayerPrefs.SetInt(Mode, XRSimulationManager.VRHeadset);
            motor.controlMode = FlyingHand.ControlMode.VR;
            motor.RefreshMode();
            game.SendMessage("OnApplicationFocus", true);
            game.SetMenu(false);
            yield return Wait(.25f);
            var world = Services.World;
            var feet = world.Center + Vector3.right * (world.Radius + 60);
            feet.y = world.WaterHeight(feet) - 2;
            var point = feet - Vector3.up * 6;
            var water = game.GetComponent<CandyWaterSandEffects>();
            var immersion = typeof(CandyWaterSandEffects).GetField("underwater", Any);
            var updateImmersion = typeof(CandyWaterSandEffects).GetMethod("UpdateUnderwater", Any);
            Require(water && immersion != null && updateImmersion != null, "Production immersion component is attached");

            var playingEye = game.ActiveCamera;
            var playingPosition = playingEye.transform.position;
            try
            {
                playingEye.transform.position = point;
                updateImmersion.Invoke(water, new object[] { world });
                Require((float)immersion.GetValue(water) >= .9f, "A deeply submerged camera gets full ocean wash while the match is playing");
            }
            finally { playingEye.transform.position = playingPosition; }

            bool eliminated = false;
            bool drowningCue = false;
            void ObserveDeath(GameObject target, GameObject source) => eliminated |= target == motor.gameObject;
            void ObserveSound(MatchSoundCue cue, Vector3 position) => drowningCue |= cue == MatchSoundCue.DrowningDeath;
            GameEvents.Eliminated += ObserveDeath;
            GameEvents.MatchSound += ObserveSound;
            try
            {
                motor.Teleport(feet, Quaternion.identity);
                float deadline = Time.realtimeSinceStartup + 18;
                while (!eliminated && !drowningCue && Time.realtimeSinceStartup < deadline) yield return null;
                var row = match.Frame.players.FirstOrDefault(item => item.id == game.Modes.LocalActorId);
                Require(eliminated || drowningCue || row?.dying == true,
                    $"Production ocean contact eliminates the local player (feet={motor.FootPosition}, camera={game.ActiveCamera.transform.position}, water={world.WaterHeight(feet):F2}, cue={drowningCue}, alive={motor.Alive}, phase={match.Frame.phase})");

                typeof(ModeSimulation).GetProperty(nameof(ModeSimulation.Elapsed)).SetValue(clock, clock.Rules.roundSeconds - .10f);
                deadline = Time.realtimeSinceStartup + 16;
                Canvas board = null;
                while (Time.realtimeSinceStartup < deadline)
                {
                    board = game.GetComponentsInChildren<Canvas>(true)
                        .FirstOrDefault(item => item.name == "Visual - round results");
                    if (match.Frame.phase == RoundPhase.Results && board && board.isActiveAndEnabled) break;
                    yield return null;
                }
                Require(match.Frame.phase == RoundPhase.Results && board && board.isActiveAndEnabled &&
                    !game.VisitingLobby, "The actual timed round opens the scoreboard after the underwater death");
                yield return Wait(.45f);
                var eye = game.ActiveCamera;
                var reveal = board.GetComponentsInChildren<CanvasGroup>().FirstOrDefault();
                Require(game.IsVR && board.renderMode == RenderMode.WorldSpace && reveal && reveal.alpha > .95f &&
                    Vector3.Distance(board.transform.position, eye.transform.position) is > 1.2f and < 1.45f,
                    "The simulated XR scoreboard fully reveals within arm's reach of the active camera");
                EyeShot(eye, "03-scoreboard-as-played");
                var original = eye.transform.position;
                var previousBoard = board.transform.position;
                var data = eye.GetUniversalAdditionalCameraData();
                var previousStereo = eye.stereoTargetEye;
                bool allowXr = data.allowXRRendering;
                try
                {
                    eye.transform.position = point;
                    board.transform.position += point - original;
                    eye.stereoTargetEye = StereoTargetEyeMask.None;
                    data.allowXRRendering = false;
                    var resultsView = typeof(CandyWaterSandEffects).Assembly
                        .GetType("DeadlyJenga.CandyArt.CandyWaveImmersionPass").GetMethod("RoundEndOwnsView", Any);
                    Check((float)immersion.GetValue(water) == 0 &&
                        resultsView != null && (bool)resultsView.Invoke(null, new object[] { eye }),
                        "An underwater results camera cannot enqueue the ocean or tsunami wash");
                    Canvas.ForceUpdateCanvases();
                    Render(eye, Path.Combine(Folder, Stage + "-02-visible-results.png"));
                }
                finally
                {
                    if (board) board.transform.position = previousBoard;
                    if (eye)
                    {
                        eye.transform.position = original;
                        eye.stereoTargetEye = previousStereo;
                    }
                    if (data) data.allowXRRendering = allowXr;
                }
            }
            finally
            {
                GameEvents.Eliminated -= ObserveDeath;
                GameEvents.MatchSound -= ObserveSound;
            }

            PlayerPrefs.SetInt(Mode, XRSimulationManager.Desktop);
            float until = Time.realtimeSinceStartup + 60;
            while ((!ReferenceEquals(Services.Session, marina) || !marina.Player.gameObject.activeInHierarchy) &&
                Time.realtimeSinceStartup < until) yield return null;
            Require(ReferenceEquals(Services.Session, marina), "Results automatically return to the retained Marina");
            yield return Wait(.5f);
            Check(AtMosaic() && FacesPodium(), "Returning player lands on the central mosaic facing the podiums");
            Render(marina.ActiveCamera, Path.Combine(Folder, Stage + "-04-return-mosaic.png"));
        }

        static IEnumerator MainEntryReview()
        {
            Require(Shown("play-auto") && Shown("play-custom"), "The main terminal offers the default opener and Custom Play");
            var labels = Face("play-auto").parent.GetComponentsInChildren<UnityEngine.UI.Text>()
                .Select(text => text.text).ToArray();
            Check(labels.Contains("PLAY") && labels.Contains("Team Deathmatch · Obstacle Circuit"),
                "The actual lobby terminal has the new Play title and subtitle");
            Shot("main-terminal-play");

            Play.StartPlay("survival","castle");
            yield return PlayMatch("play:survival/castle","Freefall audio in normal Cargo");
            var player = Services.Session.Player;
            var motor = player as IMovementState;
            var body = player.gameObject.transform;
            var position = body.position;
            var rotation = body.rotation;
            var engine = CandyAudioEngine.Instance;
            Require(motor != null && engine && body.GetComponent<CandyPlayerAudio>(), "The live local survivor owns its movement audio");
            float maxSpeed = 0, maxGain = 0;
            try
            {
                player.Place(position + Vector3.up * 18, rotation);
                float deadline = Time.realtimeSinceStartup + 4;
                while (Time.realtimeSinceStartup < deadline && maxGain < .30f)
                {
                    maxSpeed = Mathf.Max(maxSpeed, -motor.VerticalSpeed);
                    foreach (var source in engine.GetComponentsInChildren<AudioSource>())
                    {
                        if (source.isPlaying && source.clip &&
                            source.clip.name.StartsWith("move_fall-wind-loop_", StringComparison.Ordinal) &&
                            source.spatialBlend < .01f)
                            maxGain = Mathf.Max(maxGain, source.volume);
                    }
                    yield return null;
                }
                Check(maxSpeed >= 8 && maxGain >= .30f,
                    $"Actual unassisted local fall reaches {maxSpeed:F1} m/s and plays the wind loop at gain {maxGain:F2}");
            }
            finally { player.Place(position, rotation); }
        }

        static void CheckTerminalClarity()
        {
            var button = Face("play-auto");
            Require(button && Shown("play-custom"), "The live terminal offers Play and Custom Play");
            var face = button.GetComponent<UnityEngine.UI.Image>();
            var arrow = button.GetComponentInChildren<LobbyTerminalGlyph>();
            var label = button.GetComponentsInChildren<UnityEngine.UI.Text>().Single(text => text.text == "PLAY");
            Canvas.ForceUpdateCanvases();
            Check(face.sprite.texture.width == 1000 && face.sprite.texture.height == 200 &&
                arrow && arrow.symbol == LobbyTerminalGlyph.Symbol.Play && arrow.canvasRenderer != null &&
                label.cachedTextGenerator.vertexCount >= 16,
                "The Play button has a proportioned high-resolution face, mesh arrow and four visible glyphs");
            var target = button.GetComponent<BoxCollider>();
            Check(target && target.isTrigger && target.size.x == button.rect.width && target.size.y == button.rect.height,
                "The Play hit target still exactly fits the displayed button");
            Shot("settled");
        }

        static IEnumerator EnterPlayLobby(bool xr)
        {
            float deadline = Time.realtimeSinceStartup + 40;
            HomeSession home = null;
            while (!(home = Object.FindFirstObjectByType<HomeSession>()) && Time.realtimeSinceStartup < deadline) yield return null;
            Require(home, "Home scene loaded");
            yield return Wait(1);
            // Home resets the preference when it attaches. Apply the fixture choice afterwards.
            // SimRig supplies the tracked devices, so do not create the keyboard-driven simulator.
            int controlMode = xr ? XRSimulationManager.VRHeadset : XRSimulationManager.Desktop;
            PlayerPrefs.SetInt(Mode, controlMode);
            XRSimulationManager.ApplyMode(controlMode);
            home.RandomLobby();
            deadline = Time.realtimeSinceStartup + 90;
            while (Time.realtimeSinceStartup < deadline)
            {
                lobby = IslandLobby.Current;
                screen = lobby ? lobby.GetComponent<MarinaScreen>() : null;
                if (lobby && screen && screen.Visible && Play != null && Play.PlayMenuActive && Play.CanChoosePlay) break;
                yield return null;
            }
            Require(lobby && screen && screen.Visible, "PLAY MODE opens the Marina lobby with its cinema terminal");
            Require(Play != null && Play.PlayMenuActive && Play.CanChoosePlay, "The Play menu is active and the solo host may choose");
            Require(lobby.Player != null && lobby.IsVR == xr && lobby.Player.IsVR == xr,
                (xr ? "Lobby and local player run in the simulated headset" : "Lobby and local player run on desktop") +
                $" (mode={PlayerPrefs.GetInt(Mode)}, lobby={lobby.IsVR}, player={lobby.Player?.IsVR})");
            origin = lobby.transform.position;

            if (Stage == "terminal-clarity")
            {
                var glass = lobby.GetComponentsInChildren<MeshRenderer>()
                    .FirstOrDefault(renderer => renderer.sharedMaterial && renderer.sharedMaterial.name == "Marina TerminalGlass");
                Require(glass, "Marina terminal window is present on the first available lobby render");
                var material = glass.sharedMaterial;
                Check(material.GetColor("_BaseColor").a < .1f &&
                    material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") &&
                    material.IsKeywordEnabled("_ENVIRONMENTREFLECTIONS_OFF") &&
                    glass.reflectionProbeUsage == UnityEngine.Rendering.ReflectionProbeUsage.Off &&
                    material.IsKeywordEnabled("_EMISSION") && material.GetColor("_EmissionColor").maxColorComponent > 0,
                    "The first terminal window stays translucent and lit while the reflection probe initializes");
                Shot("first-available");
            }

            // Short timings for the cycle checks: 3 s between matches and 3 s of results.
            var provider = RoomGameExperience.Current;
            var flowField = typeof(RoomGameExperience).GetField("flow", Any);
            var snapshot = ((RoomGameFlow)flowField.GetValue(provider)).State;
            if (Stage is "match-return" or "auto-result-handoff" or "drowned-results-and-arrival")
                Require(snapshot.timings.results == 10, "Curated Play retains the production ten-second Results interval");
            else
            {
                snapshot.timings.selection = 3;
                snapshot.timings.results = 3;
                flowField.SetValue(provider, new RoomGameFlow(snapshot));
                Note("INFO lobby interval and results shortened to 3 s for this test");
            }

            lobby.SetMenu(false);
            lobby.SurvivorBots?.Clear();
            if (!xr && Stage != "drowned-results-and-arrival") lobby.Player.Place(lobby.transform.TransformPoint(new Vector3(-3.8f, 1.87f, 5.4f)), Quaternion.identity);
            Focus();
            yield return Wait(2);
        }

        // The hidden batch editor has no OS focus; the screen ignores input until it is told it has focus.
        static void Focus()
        {
            lobby.SendMessage("OnApplicationFocus", true);
            screen.SendMessage("OnApplicationFocus", true);
        }

        static IEnumerator CoastalGulls()
        {
            var choices = new[] { "harbor", "pier-gull-real", "rooftop-reply" };
            var bank = Resources.Load<CandyAudioBank>("CreatureSounds/Harbor gull");
            var cue = bank.cues.Single(item => item.sound == CandyDirectAudio.Gulls);
            Check(cue.variants.Select(clip => clip.name).OrderBy(name => name).SequenceEqual(choices),
                "The published coasts use exactly the three approved gull recordings");

            AudioSource lobbyCall = null;
            yield return Hear("Marina", source => lobbyCall = source);
            Play.StartPlay("survival", "castle");
            yield return PlayMatch("play:survival/castle", "Cargo coastal audio");
            yield return Hear("Cargo", source =>
                Check(source != lobbyCall && (!lobbyCall || !lobbyCall.isPlaying),
                    "Cargo starts its own call after the retained Marina emitter has stopped"));
            yield return EndMatchToLobby("Cargo coastal audio", false);
            yield return Hear("returned Marina", source =>
                Check(source == lobbyCall, "Marina resumes the same emitter on return"));

            IEnumerator Hear(string where, Action<AudioSource> check)
            {
                float deadline = Time.realtimeSinceStartup + 45;
                bool focused = false;
                while (Time.realtimeSinceStartup < deadline)
                {
                    if (!focused)
                    {
                        var emitters = Object.FindObjectsByType<MarinaGullAmbience>(FindObjectsSortMode.None);
                        foreach (var emitter in emitters)
                            emitter.SendMessage("OnApplicationFocus", true, SendMessageOptions.RequireReceiver);
                        focused = emitters.Length > 0;
                    }
                    var sources = Object.FindObjectsByType<MarinaGullAmbience>(FindObjectsSortMode.None)
                        .Select(ambience => ambience.transform.Find("Coastal gull calls"))
                        .Where(emitter => emitter).Select(emitter => emitter.GetComponent<AudioSource>())
                        .Where(source => source && source.isPlaying).ToArray();
                    if (sources.Length > 1) Require(false, where + " overlaps coastal call emitters");
                    if (sources.Length == 1)
                    {
                        var source = sources[0];
                        Check(source.volume > 0 && source.spatialBlend == 1 && choices.Contains(source.clip.name),
                            where + " plays the spatial recording " + source.clip.name);
                        check(source);
                        yield break;
                    }
                    yield return null;
                }
                foreach (var ambience in Object.FindObjectsByType<MarinaGullAmbience>(FindObjectsSortMode.None))
                {
                    var source = ambience.GetComponentInChildren<AudioSource>();
                    Note($"INFO {where} object={ambience.name} enabled={ambience.enabled} clip={source?.clip?.name} gain={source?.volume} AudioListener.pause={AudioListener.pause}");
                }
                Require(false, where + " never started the production gull emitter");
            }
        }

        static IEnumerator TerminalAudio()
        {
            var sounds = new List<(CandySound cue, ISessionInfo session)>();
            void Heard(CandySound cue, AudioClip clip) => sounds.Add((cue, Services.Session));
            CandyAudioEngine.SoundPlayed += Heard;
            try
            {
                var engine = CandyAudioEngine.Instance;
                Require(engine && engine.TryGetCue(CandySound.MarinaDisasterSelect, out var preview) &&
                    engine.TryGetCue(CandySound.DisasterWarningTone, out var warning) &&
                    preview.variants[0] == warning.variants[0] && preview.volume < warning.volume * .25f,
                    "Disaster family reuses the real alert at less than one-quarter gain");

                Shot("01-main-terminal");
                yield return Press("play-custom", "Custom Play opens the family picker");
                var art = Face("play-survival").GetComponentsInChildren<UnityEngine.UI.RawImage>()
                    .FirstOrDefault(image => image.name == "Disaster Survival family art");
                Check(art && art.enabled && art.texture == Resources.Load<Texture2D>("LobbyModePictures/survival"),
                    "Disaster Survival family shows the approved disaster mode picture");
                Shot("02-illustrated-families");
                int before = sounds.Count;
                yield return Press("play-pvp", "PvP family opens");
                Check(sounds.Skip(before).Select(item => item.cue).Where(cue =>
                    cue is CandySound.MarinaNavigate or CandySound.MarinaSwordClash)
                    .SequenceEqual(new[] { CandySound.MarinaNavigate, CandySound.MarinaSwordClash }),
                    "Accepted PvP action plays one navigation click and one sword clash");
                Shot("03-pvp-page");
                before = sounds.Count;
                yield return Press("play-back-pvp", "Back returns to the family picker");
                Check(sounds.Skip(before).Count(item => item.cue == CandySound.MarinaBack) == 1, "Back has its own sound");
                before = sounds.Count;
                yield return Press("play-survival", "Disaster Survival family opens");
                Check(sounds.Skip(before).Count(item => item.cue == CandySound.MarinaDisasterSelect) == 1,
                    "Accepted Disaster Survival action plays the quiet alert once");
                Shot("04-survival-page");

                // Set the real selected-phase clock before the next PlayerLoop, keeping the same production audio observer.
                before = sounds.Count;
                Require(screen.Invoke("play-auto-survival"), "Auto Survival starts a selection countdown");
                var provider = RoomGameExperience.Current;
                var flowField = typeof(RoomGameExperience).GetField("flow", Any);
                var snapshot = ((RoomGameFlow)flowField.GetValue(provider)).State;
                Require(snapshot.phase == GameFlowPhase.Selected, "The automatic launch is in its selected phase");
                snapshot.remaining = 6.3;
                flowField.SetValue(provider, new RoomGameFlow(snapshot));
                yield return Wait(.6f);
                bool CountdownCue(CandySound cue) => cue is CandySound.MatchCountdownTick or CandySound.MatchCountdownStart;
                Check(!sounds.Skip(before).Any(item => CountdownCue(item.cue)), "The long countdown is silent above five");
                float untilFive = Time.realtimeSinceStartup + 3;
                while (!sounds.Skip(before).Any(item => item.cue == CandySound.MatchCountdownTick) &&
                    Time.realtimeSinceStartup < untilFive) yield return null;
                Check(sounds.Skip(before).Count(item => item.cue == CandySound.MatchCountdownTick) == 1 &&
                    Mathf.CeilToInt(Play.PlayCountdown) == 5, "The automatic countdown begins beeping at five");
                yield return Press("play-stop", "Cancel the long automatic countdown");
                before = sounds.Count;
                yield return Wait(1.1f);
                Check(!sounds.Skip(before).Any(item => CountdownCue(item.cue)), "Cancellation silences the countdown immediately");

                yield return Press("play-custom", "Reopen the family picker");
                yield return Press("play-survival", "Choose Disaster Survival again");
                var map = Play.PlayMaps(Play.PlaySurvivalMode)[0];
                const string travelNotice = "Host request received";
                typeof(IslandRoomConnection).GetField("lobbyNotice", Any).SetValue(lobby.Room, travelNotice);
                yield return null;
                var notice = lobby.GetComponentsInChildren<UnityEngine.UI.Text>(true)
                    .FirstOrDefault(text => text.name == "Host requests");
                Require(notice && notice.isActiveAndEnabled && notice.text == travelNotice,
                    "An active lobby notice uses the real desktop overlay");
                before = sounds.Count;
                yield return Press("play-survival-map-0", "Queue the short Disaster Survival start");
                float untilCovered = Time.realtimeSinceStartup + 35;
                CandySessionTravel travel = null;
                while (Time.realtimeSinceStartup < untilCovered)
                {
                    travel = Object.FindObjectsByType<CandySessionTravel>(FindObjectsSortMode.None)
                        .FirstOrDefault(cover => cover.FadeAmount >= .99f);
                    if (travel) break;
                    yield return null;
                }
                Require(travel && !notice.isActiveAndEnabled, "The lobby notice cannot overlay the white travel curtain");
                yield return PlayMatch("play:survival/" + map.id, "Disaster Survival");
                Check(!notice.isActiveAndEnabled, "The retained lobby notice stays hidden in the match");
                var lobbyTones = sounds.Skip(before).Where(item => ReferenceEquals(item.session, lobby) &&
                    (item.cue is CandySound.MatchCountdownTick or CandySound.MatchCountdownStart)).Select(item => item.cue).ToArray();
                Check(lobbyTones.SequenceEqual(new[] { CandySound.MatchCountdownTick, CandySound.MatchCountdownTick, CandySound.MatchCountdownStart }),
                    "Actual 3-second lobby launch plays two ticks and a distinct final buzzer");
                Check(sounds.Skip(before).Any(item => item.cue == CandySound.MarinaConfirm), "Map launch uses confirmation sound");

                var game = Object.FindFirstObjectByType<CastlePlaySession>();
                Require(game && game.Player.gameObject.GetComponent<IDamageable>() is IDamageable,
                    "Live local Survivor can be eliminated");
                var retained = IslandLobby.Persistent;
                var marina = retained.GetComponent<MayhemMarina>();
                var visual = marina ? marina.Anchor("Arrival")?.parent.gameObject : null;
                Require(visual, "Retained Marina art is identified independently from the match world");
                void HoldArt(GameObject who, string cue)
                {
                    if (who == retained.gameObject && cue == "LobbyVisitOpened") visual.SetActive(false);
                }
                GameEvents.Emoted += HoldArt;
                try
                {
                    game.Player.gameObject.GetComponent<IDamageable>().Eliminate(null);
                    float until = Time.realtimeSinceStartup + 18;
                    while (game && !game.VisitingLobby && Time.realtimeSinceStartup < until) yield return null;
                    Require(game && game.VisitingLobby, "Final elimination automatically sends the local survivor to the retained lobby");
                    var cover = Object.FindObjectsByType<CandySessionTravel>(FindObjectsSortMode.None)
                        .FirstOrDefault(item => item.name == "Visual - lobby visit cover");
                    Require(cover && cover.FadeAmount >= .99f, "First lobby frame is covered");
                    yield return Wait(.6f);
                    Check(cover && cover.FadeAmount >= .99f, "Curtain stays closed while Marina materials are deliberately held unready");
                    visual.SetActive(true);
                    var visitCamera = game.ActiveCamera;
                    Require(visitCamera && visitCamera == retained.ActiveCamera && visitCamera.isActiveAndEnabled,
                        "The active spectator camera is the retained lobby player's enabled camera");
                    // The checked editor can have no visible Game View. Render through the real visit camera.
                    Render(visitCamera, Path.Combine(Folder, Stage + "-05-visit-eye-first.png"));
                    yield return null;
                    Render(visitCamera, Path.Combine(Folder, Stage + "-06-visit-eye-ready.png"));
                    int rendered = (int)typeof(CandySessionTravel).GetField("readyFrames", Any).GetValue(cover);
                    Check(rendered >= 2, "The cover observed two distinct renders from the real lobby camera");
                    until = Time.realtimeSinceStartup + 7;
                    while (cover && Time.realtimeSinceStartup < until) yield return null;
                    Check(!cover && game && game.VisitingLobby, "Ready rendered Marina reveals and the spectator visit remains active");
                }
                finally
                {
                    GameEvents.Emoted -= HoldArt;
                    if (visual) visual.SetActive(true);
                }
                yield return EndMatchToLobby("Disaster Survival", false);
            }
            finally { CandyAudioEngine.SoundPlayed -= Heard; }
        }

        static IEnumerator MarinaVisitRecovery()
        {
            yield return Press("play-custom", "Open Custom Play");
            yield return Press("play-survival", "Open Disaster Survival");
            var map = Play.PlayMaps(Play.PlaySurvivalMode)[0];
            yield return Press("play-survival-map-0", "Choose the first approved map");
            yield return PlayMatch("play:survival/" + map.id, "Disaster Survival");
            var game = Object.FindFirstObjectByType<CastlePlaySession>();
            var roomExperience = RoomGameExperience.Current;
            var retained = IslandLobby.Persistent;
            var visual = retained.GetComponent<MayhemMarina>()?.Anchor("Arrival")?.parent.gameObject;
            Require(visual && game && game.Player.gameObject.GetComponent<IDamageable>() != null,
                "Real match survivor and retained Marina art are available");
            int visitCount = 0;
            bool holdArt = true;
            void VisitOpened(GameObject who, string cue)
            {
                if (who != retained.gameObject || cue != "LobbyVisitOpened") return;
                visitCount++;
                if (holdArt) visual.SetActive(false);
            }
            CandySessionTravel Cover() => Object.FindObjectsByType<CandySessionTravel>(FindObjectsSortMode.None)
                .FirstOrDefault(item => item.name == "Visual - lobby visit cover");
            GameEvents.Emoted += VisitOpened;
            try
            {
                game.Player.gameObject.GetComponent<IDamageable>().Eliminate(null);
                float deadline = Time.realtimeSinceStartup + 18;
                while (!game.VisitingLobby && Time.realtimeSinceStartup < deadline) yield return null;
                var cover = Cover();
                Require(game.VisitingLobby && cover && cover.FadeAmount >= .99f && visitCount == 1,
                    "Real final elimination opens one fully covered lobby visit");
                Render(retained.ActiveCamera, Path.Combine(Folder, Stage + "-01-unready-marina-covered.png"));
                yield return Wait(.6f);
                Check(cover && cover.FadeAmount >= .99f && !visual.activeInHierarchy,
                    "Marina stays hidden during ordinary delayed readiness");
                deadline = Time.realtimeSinceStartup + 12;
                while (game.VisitingLobby && Time.realtimeSinceStartup < deadline) yield return null;
                Require(!game.VisitingLobby && cover && cover.FadeAmount >= .99f &&
                    ReferenceEquals(Services.Session, game) && RoomGameExperience.Current == roomExperience,
                    "With Marina still unready, the deadline restores the original match while covered");
                yield return null;
                var matchCamera = game.ActiveCamera;
                Require(matchCamera && matchCamera != retained.ActiveCamera && matchCamera.isActiveAndEnabled,
                    "The original match has an enabled spectator camera");
                var self = game.Modes.Frame.players.First(player => player.id == game.Modes.LocalActorId);
                Check(self.role == "spectator" && !self.alive, "Recovery does not respawn the eliminated survivor");
                Render(matchCamera, Path.Combine(Folder, Stage + "-02-match-recovery-covered.png"));
                yield return null;
                Render(matchCamera, Path.Combine(Folder, Stage + "-03-match-recovery-rendered.png"));
                Check((int)typeof(CandySessionTravel).GetField("readyFrames", Any).GetValue(cover) >= 2,
                    "The recovery counts two distinct renders of the restored match");
                deadline = Time.realtimeSinceStartup + 9;
                while (cover && Time.realtimeSinceStartup < deadline) yield return null;
                Check(!cover && visitCount == 1 && !retained.Player.gameObject.activeInHierarchy,
                    "The match reveals once drawn, with no repeat visit or active lobby pawn");
                holdArt = false;
                visual.SetActive(true);
                game.VisitLobby();
                Require(game.VisitingLobby && visitCount == 2, "The player can intentionally retry visiting Marina");
                cover = Cover();
                var lobbyCamera = game.ActiveCamera;
                Require(cover && lobbyCamera && lobbyCamera == retained.ActiveCamera,
                    "Retry uses the covered retained Marina view");
                Render(lobbyCamera, Path.Combine(Folder, Stage + "-04-retry-first-render.png"));
                yield return null;
                Render(lobbyCamera, Path.Combine(Folder, Stage + "-05-retry-second-render.png"));
                deadline = Time.realtimeSinceStartup + 7;
                while (cover && Time.realtimeSinceStartup < deadline) yield return null;
                Check(!cover && game.VisitingLobby, "The ready retained Marina reveals after a manual retry");
            }
            finally
            {
                GameEvents.Emoted -= VisitOpened;
                if (visual) visual.SetActive(true);
            }
            yield return EndMatchToLobby("Disaster Survival", false);
        }

        static IEnumerator LobbyTablet()
        {
            var inputSettings = InputSystem.settings;
            var background = inputSettings.backgroundBehavior;
            var routing = inputSettings.editorInputBehaviorInPlayMode;
            inputSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            inputSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                lobby.GetComponent<SessionPresentation>().SendMessage("OnApplicationFocus", true);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                yield return null;
                keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(UnityEngine.InputSystem.Key.Escape));
                float deadline = Time.realtimeSinceStartup + 5;
                while (!keyboard.escapeKey.isPressed && Time.realtimeSinceStartup < deadline) yield return null;
                Require(keyboard.escapeKey.isPressed, "Editor forwards Escape to the game");
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return Wait(.2f);

                Check(lobby.MenuOpen, "Escape toggles the lobby menu state");
                var tablet = Object.FindFirstObjectByType<CastleWorldMenu>();
                Require(lobby.MenuOpen && tablet, "Escape opens the current desktop player tablet in the Play lobby");
                Require(lobby.Player.InputSuspended, "Tablet pauses local movement");
                Check(!TabletLabel(tablet, "DEVELOPER"), "Play lobby tablet does not expose the Demo Developer tab");
                Check(!screen.Invoke("play-custom"), "Cinema terminal ignores selection while tablet is open");

                yield return ClickTabletLabel(tablet, mouse, "CONTROLS");
                Require(TabletLabel(tablet, "Replay movement tutorial"), "Controls opens and offers the current movement tutorial");
                yield return ClickTabletLabel(tablet, mouse, "ROOM");
                Require(TabletLabel(tablet, "RESUME") &&
                    tablet.GetComponentsInChildren<RectTransform>().Any(node => node.name == "Room page"),
                    "Room tab becomes active");
                yield return ClickTabletLabel(tablet, mouse, "RESUME");
                Require(!lobby.MenuOpen && !tablet.gameObject.activeInHierarchy && !lobby.Player.InputSuspended,
                    "Resume closes the tablet and restores movement");
                Check(!Object.FindObjectsByType<CandyDemoHud>(FindObjectsSortMode.None).Any(hud => hud.GameplayHintsVisible),
                    "No legacy floating control prompts appear on resume");

                yield return Press("play-custom", "Cinema terminal accepts a selection after Resume");
                yield return ExpectPage("Custom", "Custom opens the mode-family page");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
                inputSettings.editorInputBehaviorInPlayMode = routing;
                inputSettings.backgroundBehavior = background;
            }
        }

        static UnityEngine.UI.Text TabletLabel(CastleWorldMenu tablet, string label) =>
            tablet.GetComponentsInChildren<UnityEngine.UI.Text>()
                .FirstOrDefault(text => text.text == label && text.isActiveAndEnabled);

        static IEnumerator ClickTabletLabel(CastleWorldMenu tablet, Mouse mouse, string label)
        {
            var text = TabletLabel(tablet, label);
            Require(text, "Visible tablet button " + label);
            var rect = (RectTransform)text.GetComponentInParent<UnityEngine.UI.Button>().transform;
            Vector2 position = lobby.ActiveCamera.WorldToScreenPoint(rect.TransformPoint(rect.rect.center));
            mouse.MakeCurrent();
            var state = new MouseState { position = position };
            InputSystem.QueueStateEvent(mouse, state);
            yield return Wait(.1f);
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            yield return Wait(.1f);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
            yield return Wait(.2f);
        }

        static RectTransform Face(string id) => screen.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == id);
        static bool Shown(string id) { var face = Face(id); return face && face.gameObject.activeInHierarchy; }

        // Press a terminal button the way a player does (same allowed + release rules), after the screen refreshed.
        static IEnumerator Press(string id, string why)
        {
            Focus();
            for (int i = 0; i < 4; i++) yield return null;
            bool pressed = false;
            for (int attempt = 0; attempt < 30 && !pressed; attempt++)
            {
                pressed = Shown(id) && screen.Invoke(id);
                if (!pressed) yield return null;
            }
            Require(pressed, why + " (" + id + ")");
            for (int i = 0; i < 3; i++) yield return null;
        }

        static IEnumerator ExpectPage(string page, string why)
        {
            float deadline = Time.realtimeSinceStartup + 3;
            while (screen.PlayPageName != page && Time.realtimeSinceStartup < deadline) yield return null;
            Require(screen.PlayPageName == page, why + " (page " + screen.PlayPageName + ")");
        }

        static void Shot(string name)
        {
            string file = Path.Combine(Folder, Stage + "-" + name + ".png");
            var go = new GameObject("Play menu capture camera");
            var camera = go.AddComponent<Camera>();
            camera.enabled = false; camera.clearFlags = CameraClearFlags.Skybox; camera.fieldOfView = 43;
            camera.nearClipPlane = .08f; camera.farClipPlane = 600; camera.stereoTargetEye = StereoTargetEyeMask.None;
            var root = lobby.transform;
            var eye = root.TransformPoint(new Vector3(0, 3.76f, 6.12f));
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(root.TransformPoint(new Vector3(0, 3.94f, 10.97f)) - eye));
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.allowXRRendering = false;
            Render(camera, file);
            Object.Destroy(go);
        }

        static void Render(Camera camera, string file)
        {
            var rt = new RenderTexture(1920, 1080, 24);
            var previous = RenderTexture.active;
            var oldTarget = camera.targetTexture;
            camera.targetTexture = rt;
            try
            {
                camera.Render();
                RenderTexture.active = rt;
                var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(file, image.EncodeToPNG());
                Object.Destroy(image);
                Note("CAPTURE FILE " + file);
            }
            finally { RenderTexture.active = previous; camera.targetTexture = oldTarget; rt.Release(); Object.Destroy(rt); }
        }

        static string ProfileId => lobby ? lobby.ProfileId : RoomGameExperience.Current ? RoomGameExperience.Current.ProfileId : "";
        static int Round => ((GameFlowState)typeof(RoomGameExperience).GetMethod("CaptureSnapshot", Any).Invoke(RoomGameExperience.Current, null)).round;
        static RoomGamePhase Phase => RoomGameExperience.Current ? RoomGameExperience.Current.GamePhase : RoomGamePhase.Idle;

        static void CheckApprovedPair(string profile, string why)
        {
            // profile = play:<mode>/<map>
            var parts = profile.StartsWith("play:", StringComparison.Ordinal) ? profile.Substring(5).Split('/') : new string[0];
            bool ok = parts.Length == 2 && PlayApprovedMaps.Contains(parts[1]) && parts[0] != "mystery" &&
                PlayMenuRules.Allows(parts[1], parts[0]);
            Check(ok, why + ": " + profile + " is an approved map with a Play mode (no Mystery)");
        }

        // Waits for a launched match to be playing, checks it, then ends it the way a round ends.
        static IEnumerator PlayMatch(string expectedProfile, string why)
        {
            float deadline = Time.realtimeSinceStartup + 150;
            CastlePlaySession game = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                game = Object.FindFirstObjectByType<CastlePlaySession>();
                if (game && game.Modes && game.Modes.Frame != null && game.Modes.Frame.phase == RoundPhase.Playing) break;
                yield return null;
            }
            Require(game && game.Modes && game.Modes.Frame.phase == RoundPhase.Playing, why + ": the match loads and plays");
            string live = "play:" + MatchChoices.ModeId + "/" + MatchChoices.MapId;
            Check(live == expectedProfile, why + ": the live match is " + live);
            yield return Wait(2);
        }

        static IEnumerator MapTravelPreview()
        {
            var sphere = typeof(CandySessionTravel).GetMethod("FullTravelSphere", Any).Invoke(null, null);
            var sphereType = sphere.GetType();
            Check((float)sphereType.GetProperty("CentralHorizontalAngleInDegrees").GetValue(sphere) >= 359.9f &&
                (float)sphereType.GetProperty("UpperVerticalAngleInDegrees").GetValue(sphere) >= 89.9f &&
                (float)sphereType.GetProperty("LowerVerticalAngleInDegrees").GetValue(sphere) <= -89.9f,
                "OpenXR spherical fallback covers every heading and both poles");
            const string mode = "survival", map = "mode-twin-caldera";
            var selection = Play.PlayMaps(mode).FirstOrDefault(option => option.id == map);
            Require(selection != null, "Ragnarok is an approved Disaster Survival selection");
            float departed = -1;
            void Depart(float _) => departed = Time.realtimeSinceStartup;
            GameEvents.DepartureStarted += Depart;
            if (PcSimulatedVR.Instance) PcSimulatedVR.Instance.enabled = false;
            var originalHead = SimRig.head;
            try
            {
                // The batch tracked-pose driver only sees the tracking state after it changes.
                // Reacquire the emulated headset before turning; let its real driver pose the camera.
                SimRig.headTracked = false;
                yield return Wait(.15f);
                SimRig.headTracked = true;
                yield return Wait(.15f);
                var previous = IslandRoomConnection.Instance.SceneTravel;
                int mapSlot = Array.FindIndex(Play.PlayMaps(mode).ToArray(), item => item.id == map);
                Require(mapSlot >= 0, "Find the selected map in the actual Custom Play terminal");
                yield return Press("play-custom", "Open Custom Play on the terminal");
                yield return Press("play-survival", "Open the Disaster Survival map cards");
                const int mapsPerPage = 6;
                for (int page = 0; page < mapSlot / mapsPerPage; page++)
                    yield return Press("play-survival-next", "Page forward to the selected Survival map");
                yield return Press("play-survival-map-" + mapSlot % mapsPerPage, "Select Ragnarok from Custom Play");
                float until = Time.realtimeSinceStartup + 35;
                while (departed < 0 && Time.realtimeSinceStartup < until) yield return null;
                Require(departed >= 0, "Normal lobby Play starts the Ragnarok departure");
                while (Time.realtimeSinceStartup < departed + 1.1f) yield return null;
                // This batch target does not draw Game View on every frame without an explicit render request.
                // Draw on two distinct frames before expecting deferred artwork.
                Render(lobby.ActiveCamera, Path.Combine(Folder, Stage + "-initial-white.png"));
                yield return null;
                lobby.ActiveCamera.Render();
                while (Time.realtimeSinceStartup < departed + 2.8f) yield return null;
                var card = GameObject.Find("Play map loading preview");
                Require(card && card.GetComponent<CanvasGroup>().alpha > .9f, "Map and mode artwork fades in before load");
                var art = card.GetComponentsInChildren<UnityEngine.UI.RawImage>();
                Check(art.Length == 2 && art.All(image => image.texture)
                    && art.Any(image => image.texture.name == map) && art.Any(image => image.texture.name == mode),
                    "Both authored Ragnarok and Disaster Survival images are bound");
                Check(card.GetComponentsInChildren<UnityEngine.UI.Text>().Any(label => label.text == "TOUCHING THE LAVA BELOW WILL KILL YOU"),
                    "This map warns about its actual lava surface");
                Check(card.GetComponentsInChildren<UnityEngine.UI.Text>().Any(label =>
                        label.name == "Mode description" && label.text.StartsWith("Outlast the disasters", StringComparison.Ordinal)),
                    "The real travel card includes the mode description");
                var eye = lobby.ActiveCamera;
                Vector3 before = eye.transform.forward;
                Vector3 anchor = card.transform.position;
                Quaternion anchorRotation = card.transform.rotation;
                Check(card.GetComponent<Canvas>().renderMode == RenderMode.WorldSpace &&
                    Vector3.Angle(card.transform.up, Vector3.up) < 1 &&
                    Mathf.Abs(Vector3.Distance(anchor, eye.transform.position) - 3) < .25f,
                    "The loading screen is upright and anchored at Home menu distance");
                foreach (var shaderPath in new[] { "CandyHomeBackdrop", "CandyScenery/CandyHeadsetOverlay" })
                {
                    var shader = Resources.Load<Shader>(shaderPath);
                    Check(shader && ShaderUtil.GetShaderMessages(shader).All(m =>
                        m.severity != UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error),
                        shaderPath + " compiles with the shared Home backdrop look");
                }
                Quaternion trackedBefore = SimRig.seenHead.rotation;
                SimRig.head.rotation = Quaternion.Euler(0, 90, 0);
                yield return Wait(.45f);
                Render(eye, Path.Combine(Folder, Stage + "-ragnarok-turned.png"));
                float inputAngle = Quaternion.Angle(trackedBefore, SimRig.seenHead.rotation);
                float cameraAngle = Vector3.Angle(before, eye.transform.forward);
                Check(inputAngle >= 60 && cameraAngle >= 60 &&
                    Vector3.Distance(anchor, card.transform.position) < .01f && Quaternion.Angle(anchorRotation, card.transform.rotation) < 1,
                    "The loading screen stays anchored in the world while the player turns");
                while (Time.realtimeSinceStartup < departed + 7.8f) yield return null;
                Check(IslandRoomConnection.Instance.SceneTravel == previous,
                    "Travel does not start loading before the eight-second preview");
                var cover = Object.FindObjectsByType<CandySessionTravel>(FindObjectsSortMode.None)
                    .FirstOrDefault(item => item.name == "Visual - player summoning beacon");
                Check(cover && cover.FadeAmount >= .99f && !GameObject.Find("Play map loading preview"),
                    "The 360 white cover returns before scene loading");
                Check(RenderWhiteCorners(eye, "white-before-load"), "The lobby camera renders white at the center and corners before loading");
                yield return PlayMatch("play:" + mode + "/" + map, "Ragnarok travel preview");
                var game = Object.FindFirstObjectByType<CastlePlaySession>();
                departed = -1;
                game.Modes.ReturnToLobby();
                until = Time.realtimeSinceStartup + 25;
                while (departed < 0 && Time.realtimeSinceStartup < until) yield return null;
                Require(departed >= 0, "The actual match starts the return-to-Marina transition");
                while (Time.realtimeSinceStartup < departed + .98f) yield return null;
                eye = game.ActiveCamera;
                Require(eye, "The outgoing match camera remains present under the white cover");
                Check(RenderWhiteCorners(eye, "return-white"), "The match-to-Marina cover renders white across the outgoing view");
                var rotation = eye.transform.rotation;
                try
                {
                    // No Unity frame can advance during the artificial hitch.
                    System.Threading.Thread.Sleep(350);
                    eye.transform.rotation = Quaternion.Euler(0, 180, 0) * rotation;
                    Check(RenderWhiteCorners(eye, "return-white-after-stall"),
                        "Returning cover stays white across the view after a staged 350 ms stall and 180° camera turn");
                }
                finally { if (eye) eye.transform.rotation = rotation; }
                until = Time.realtimeSinceStartup + 75;
                while (!ReferenceEquals(Services.Session, lobby) && Time.realtimeSinceStartup < until) yield return null;
                Check(ReferenceEquals(Services.Session, lobby), "The real return reaches the retained Marina");
            }
            finally
            {
                SimRig.head = originalHead;
                SimRig.headTracked = true;
                GameEvents.DepartureStarted -= Depart;
            }
        }

        static bool RenderWhiteCorners(Camera camera, string name)
        {
            string file = Path.Combine(Folder, Stage + "-" + name + ".png");
            Render(camera, file);
            var pixels = new Texture2D(2, 2);
            try
            {
                if (!pixels.LoadImage(File.ReadAllBytes(file))) return false;
                var witnesses = new[] { new Vector2(.05f,.05f), new Vector2(.95f,.05f),
                    new Vector2(.05f,.95f), new Vector2(.95f,.95f), new Vector2(.5f,.5f) };
                return witnesses.All(point =>
                {
                    var color = pixels.GetPixelBilinear(point.x, point.y);
                    return Mathf.Min(color.r, Mathf.Min(color.g, color.b)) > .94f;
                });
            }
            finally { Object.Destroy(pixels); }
        }

        static IEnumerator EndMatchToLobby(string why, bool expectRoundEnd)
        {
            var game = Object.FindFirstObjectByType<CastlePlaySession>();
            var review = MatchRuntime.Current as IMatchReviewControls;
            if (review != null && review.CanEndGame) { review.EndGame(); Note("INFO " + why + ": round ended (results, then the room returns)"); }
            else { game.Modes.ReturnToLobby(); Note("INFO " + why + ": host returned the room to the lobby (round-end review tool not available in Play)"); }
            float deadline = Time.realtimeSinceStartup + 90;
            while (Time.realtimeSinceStartup < deadline &&
                   !(ReferenceEquals(Services.Session, lobby) && lobby.Player.gameObject.activeInHierarchy && !Object.FindFirstObjectByType<CastlePlaySession>()))
                yield return null;
            Require(ReferenceEquals(Services.Session, lobby) && lobby.Player.gameObject.activeInHierarchy, why + ": the room is back in the lobby");
            Focus();
            lobby.SetMenu(false);
            yield return null;
        }

        // ---------------------------------------------------------------- screens + manual launches

        static IEnumerator Screens()
        {
            yield return ExpectPage("Start", "The Play lobby opens on the start screen");
            Check(Shown("play-auto") && Shown("play-custom"), "Start screen shows the default opener and Custom Play");
            var entry = Face("play-auto");
            var labels = entry.parent.GetComponentsInChildren<UnityEngine.UI.Text>().Select(text => text.text).ToArray();
            Check(labels.Contains("PLAY") && labels.Contains("Team Deathmatch · Obstacle Circuit"),
                "The large Play button shows its title and subtitle");
            Check(!Shown("marina-play") && !Shown("marina-modes") && !Shown("marina-maps"), "The old GO button, mode and map cards are hidden");
            CheckLargest("play-auto");
            CheckReachable(new[] { "play-auto", "play-custom" });
            Shot("01-start");

            yield return Press("play-custom", "CUSTOM PLAY opens the PvP / Survival choice");
            yield return ExpectPage("Custom", "CUSTOM PLAY shows the choice screen");
            Check(Shown("play-pvp") && Shown("play-survival") && Shown("play-back-custom"), "Custom shows PvP, DISASTER SURVIVAL and BACK");
            CheckReachable(new[] { "play-pvp", "play-survival", "play-back-custom" });
            Shot("02-custom");
            yield return Press("play-back-custom", "BACK returns to the start screen");
            yield return ExpectPage("Start", "BACK from Custom lands on the start screen");
            yield return Press("play-custom", "CUSTOM PLAY again");

            yield return Press("play-pvp", "PvP opens the PvP screen");
            yield return ExpectPage("Pvp", "PvP screen");
            var modes = Play.PlayPvpModes;
            Note("INFO PvP modes: " + string.Join(", ", modes.Select(m => m.id + " (" + m.title + ")")));
            Check(modes.Count > 0 && modes.All(m => m.id == "vip" || m.id == "teamtickets"), "PvP offers only the sheet's PvP modes (VIP, Last Team Standing), no Mystery");
            Check(modes.Any(m => m.id == "vip"), "VIP is offered");
            Check(Shown("play-auto-pvp"), "PvP screen has AUTO PLAY / RANDOM");
            for (int i = 0; i < modes.Count; i++) Check(Shown("play-pvp-mode-" + i), "PvP screen has a button for " + modes[i].title);
            CheckReachable(new[] { "play-auto-pvp", "play-pvp-mode-0" });
            Shot("03-pvp");

            int vip = Enumerable.Range(0, modes.Count).First(i => modes[i].id == "vip");
            yield return Press("play-pvp-mode-" + vip, "Picking VIP opens its map selector");
            yield return ExpectPage("PvpMaps", "VIP map selector");
            var vipMaps = Play.PlayMaps("vip");
            var expectedPvp = new HashSet<string> { "castle", "tidal-circuit" };
            Note("INFO VIP maps: " + string.Join(", ", vipMaps.Select(m => m.id)));
            Check(expectedPvp.SetEquals(vipMaps.Select(m => m.id)), "VIP lists every eligible Play Approved map");
            for (int i = 0; i < vipMaps.Count; i++) Check(Shown("play-pvp-map-" + i), "VIP map button " + vipMaps[i].title);
            Shot("04-pvp-vip-maps");
            yield return Press("play-back-pvp-maps", "BACK from the map selector");
            yield return ExpectPage("Pvp", "BACK returns to the PvP screen");
            if (modes.Any(m => m.id == "teamtickets"))
            {
                int team = Enumerable.Range(0, modes.Count).First(i => modes[i].id == "teamtickets");
                yield return Press("play-pvp-mode-" + team, "Picking Last Team Standing opens its map selector");
                yield return ExpectPage("PvpMaps", "Last Team Standing map selector");
                var teamMaps = Play.PlayMaps("teamtickets");
                Check(expectedPvp.SetEquals(teamMaps.Select(m => m.id)), "Last Team Standing lists every eligible Play Approved map");
                for (int i = 0; i < teamMaps.Count; i++)
                    Check(Shown("play-pvp-map-" + i), "Last Team Standing map button " + teamMaps[i].title);
                Shot("04b-pvp-team-maps");
                yield return Press("play-back-pvp-maps", "BACK from the team map selector");
            }
            yield return Press("play-back-pvp", "BACK from PvP");
            yield return ExpectPage("Custom", "BACK from PvP returns to Custom");

            yield return Press("play-survival", "DISASTER SURVIVAL opens its screen");
            yield return ExpectPage("Survival", "Survival screen");
            var survivalMaps = Play.PlayMaps(Play.PlaySurvivalMode);
            Note("INFO Survival maps: " + string.Join(", ", survivalMaps.Select(m => m.id)));
            Check(survivalMaps.Count > 0 && survivalMaps.All(m => PlayApprovedMaps.Contains(m.id) && PlayMenuRules.Allows(m.id, "survival")),
                "Survival lists only approved maps that support Survival");
            Check(!survivalMaps.Any(m => m.id == "mode-shrine-city" || m.id == "mode-walled-castle"),
                "Paused Bushido and Castle are absent from public Survival");
            Check(survivalMaps.Any(m => m.id == "castle" && m.title == "Cargo"), "Cargo stays in public Survival");
            Check(Shown("play-auto-survival"), "Survival screen has AUTO PLAY / RANDOM MAP");
            // Six tall map buttons per page, each with its map's square picture; PREV / NEXT reach the rest.
            const int perPage = 6;
            int survivePages = (survivalMaps.Count + perPage - 1) / perPage;
            for (int page = 0; page < survivePages; page++)
            {
                for (int slot = 0; slot < perPage; slot++)
                {
                    int index = page * perPage + slot;
                    if (index >= survivalMaps.Count) { Check(!Shown("play-survival-map-" + slot), $"Page {page + 1} hides empty slot {slot}"); continue; }
                    var face = Face("play-survival-map-" + slot);
                    var picture = face ? face.GetComponentInChildren<UnityEngine.UI.RawImage>(true) : null;
                    var label = face ? face.GetComponentInChildren<UnityEngine.UI.Text>(true) : null;
                    Check(Shown("play-survival-map-" + slot) && label && label.text == survivalMaps[index].title,
                        $"Survival page {page + 1} shows {survivalMaps[index].title}");
                    Check(picture && picture.enabled && picture.texture &&
                        Mathf.Abs(picture.uvRect.width * picture.texture.width - picture.uvRect.height * picture.texture.height) < 2 &&
                        Mathf.Abs(picture.rectTransform.rect.width - picture.rectTransform.rect.height) < .5f &&
                        face.rect.height >= 60 && picture.rectTransform.anchoredPosition.x > 0,
                        $"{survivalMaps[index].title} has a square map picture on the right of a tall button");
                }
                if (page == 0) CheckReachable(new[] { "play-auto-survival", "play-survival-map-0" });
                Shot(page == 0 ? "05-survival" : "05-survival-page" + (page + 1));
                if (page + 1 < survivePages) yield return Press("play-survival-next", $"NEXT shows Survival map page {page + 2}");
            }
            if (survivePages > 1)
            {
                for (int page = survivePages - 1; page > 0; page--) yield return Press("play-survival-prev", "PREV goes back a Survival map page");
                var first = Face("play-survival-map-0");
                Check(first && first.GetComponentInChildren<UnityEngine.UI.Text>(true).text == survivalMaps[0].title, "PREV returns to the first Survival map page");
            }

            // Custom > Survival > map launches that pair.
            string survivalPair = "play:survival/" + survivalMaps[0].id;
            yield return Press("play-survival-map-0", "Picking a Survival map starts it");
            yield return ExpectPage("Running", "A picked game shows the starting screen");
            Check(ProfileId == survivalPair && Play.AutoPlayScope == PlayScope.None, "The picked pair is queued: " + ProfileId);
            Check(Shown("play-stop"), "The starting screen has a stop/cancel control");
            Shot("06-starting-survival");
            yield return PlayMatch(survivalPair, "Custom Survival");
            yield return EndMatchToLobby("Custom Survival", true);
            yield return ExpectPage("Start", "After a picked game the lobby shows the start screen");
            int round = Round;
            yield return Wait(8);
            Check(Phase == RoomGamePhase.Idle && Round == round, "A picked game does not repeat by itself");

            // Custom > PvP > VIP > map launches that pair.
            yield return Press("play-custom", "CUSTOM PLAY");
            yield return Press("play-pvp", "PvP");
            modes = Play.PlayPvpModes;
            vip = Enumerable.Range(0, modes.Count).First(i => modes[i].id == "vip");
            yield return Press("play-pvp-mode-" + vip, "VIP");
            vipMaps = Play.PlayMaps("vip");
            string vipPair = "play:vip/" + vipMaps[0].id;
            yield return Press("play-pvp-map-0", "Picking a VIP map starts it");
            yield return ExpectPage("Running", "VIP starting screen");
            Check(ProfileId == vipPair, "The picked VIP pair is queued: " + ProfileId);
            yield return PlayMatch(vipPair, "Custom PvP (VIP)");
            yield return EndMatchToLobby("Custom PvP (VIP)", true);
            yield return ExpectPage("Start", "After the VIP game the lobby shows the start screen");
            Shot("07-start-after-match");
        }

        static IEnumerator TeamEliminationRoster()
        {
            const string mode = "teamtickets", map = "castle";
            yield return Press("play-custom", "Open Custom Play");
            yield return Press("play-pvp", "Open PvP");
            int modeIndex = Enumerable.Range(0, Play.PlayPvpModes.Count).Single(i => Play.PlayPvpModes[i].id == mode);
            yield return Press("play-pvp-mode-" + modeIndex, "Open Team Elimination");
            int mapIndex = Enumerable.Range(0, Play.PlayMaps(mode).Count).Single(i => Play.PlayMaps(mode)[i].id == map);
            yield return Press("play-pvp-map-" + mapIndex, "Start Cargo");
            yield return PlayMatch("play:" + mode + "/" + map, "Team Elimination roster");

            var runtime = MatchRuntime.Current as MatchModeRuntime;
            Require(runtime != null, "Team Elimination uses a real match runtime");
            var frame = runtime.Frame;
            var counts = frame.players.Where(player => player.role == "survivor").GroupBy(player => player.team)
                .Select(team => team.Count()).ToArray();
            Check(counts.Length == 2 && counts.All(count => count == 6),
                "Cargo starts with two teams of six players including bots: " + string.Join(", ", counts));
            Check(frame.rules.teamCount == 2 && frame.rules.tickets == 30 &&
                  frame.teams.Length == 2 && frame.teams.All(team => team.tickets == 30),
                "Both teams start with 30 lives");
            yield return EndMatchToLobby("Team Elimination roster", true);
        }

        static IEnumerator PvpDisasters()
        {
            foreach (string mode in new[] { "vip", "teamtickets" })
            {
                bool opener = mode == PlayMenuRules.OpenerMode;
                string mapId = opener ? PlayMenuRules.OpenerMap : "castle";
                yield return Press("play-custom", "Open Custom Play");
                yield return Press("play-pvp", "Open PvP");
                int modeIndex = Enumerable.Range(0, Play.PlayPvpModes.Count).Single(i => Play.PlayPvpModes[i].id == mode);
                yield return Press("play-pvp-mode-" + modeIndex, "Open " + mode);
                int mapIndex = Enumerable.Range(0, Play.PlayMaps(mode).Count).Single(i => Play.PlayMaps(mode)[i].id == mapId);
                yield return Press("play-pvp-map-" + mapIndex, "Start " + mapId);
                yield return PlayMatch("play:" + mode + "/" + mapId, mode);

                var runtime = MatchRuntime.Current as MatchModeRuntime;
                const float cadence = 60;
                float duration = opener ? 20 : 30;
                Require(runtime != null && runtime.Rules.automaticDisasters &&
                        runtime.Rules.disasterMinInterval == cadence && runtime.Rules.disasterMaxInterval == cadence &&
                        runtime.Rules.disasterLateInterval == cadence && runtime.Rules.maxConcurrentDisasters == 1,
                    $"{mode} has one automatic disaster slot and a {cadence}-second cadence");

                var starts = new List<(HazardType type, float at)>();
                var ends = new List<(HazardType type, float at)>();
                void Started(HazardType type, Vector3 _) => starts.Add((type, runtime.Frame.elapsed));
                void Ended(HazardType type, Vector3 _) => ends.Add((type, runtime.Frame.elapsed));
                GameEvents.HazardStarted += Started;
                GameEvents.HazardEnded += Ended;
                try
                {
                    float deadline = Time.realtimeSinceStartup + cadence * 2 + 60;
                    while (Time.realtimeSinceStartup < deadline && runtime.Frame.phase == RoundPhase.Playing &&
                           (starts.Count < 2 || !ends.Any(item => item.type == starts[0].type)))
                        yield return null;

                    Require(starts.Count >= 2, mode + " launches two real map disasters");
                    if (opener)
                    {
                        var schedule = typeof(MatchModeRuntime).GetMethod("CaptureAutomaticDisasterSchedule",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                        Check(!((string)schedule.Invoke(runtime, null)).Contains("Tornado") &&
                            starts.All(start => start.type.name != "Tornado"),
                            "The Obstacle Circuit Play rotation excludes Tornado");
                    }
                    Check(Mathf.Abs(starts[0].at - cadence) <= 1f && Mathf.Abs(starts[1].at - cadence * 2) <= 1f,
                        $"{mode} launches at {starts[0].at:F2}s and {starts[1].at:F2}s");
                    var firstEnd = ends.Find(item => item.type == starts[0].type);
                    Check(firstEnd.type && firstEnd.at >= starts[0].at &&
                        firstEnd.at - starts[0].at <= duration + 1f,
                        $"{mode} first disaster ends by its {duration}-second cap ({firstEnd.at:F2}s)");
                }
                finally
                {
                    GameEvents.HazardStarted -= Started;
                    GameEvents.HazardEnded -= Ended;
                }
                yield return EndMatchToLobby(mode, true);
                yield return ExpectPage("Start", "Public PvP returns to the Play menu");
            }
        }

        static IEnumerator IceCastleSurvival()
        {
            Require(!SessionState.GetBool(Key + "EditFailed", false),
                "Public playlist, 75/25 random draw and Low disaster policy checks pass");
            const string map = "mode-needlefrost-keep";
            Require(Play.PlayMaps("survival").Any(item => item.id == map) &&
                !Play.PlayMaps("vip").Any(item => item.id is map or "mode-sphinx-junction") &&
                !Play.PlayMaps("teamtickets").Any(item => item.id is map or "mode-sphinx-junction"),
                "Ice Castle appears in Disaster Survival and neither Ice Castle nor Egyptian Cowboy appears in PvP");
            int starts = 0;
            void HazardStarted(HazardType _, Vector3 point) => starts++;
            GameEvents.HazardStarted += HazardStarted;
            try
            {
                Play.StartPlay("survival", map);
                yield return PlayMatch("play:survival/" + map, "Ice Castle public Survival");
                var game = Object.FindFirstObjectByType<CastlePlaySession>();
                var survivor = game.Survivor();
                float deadline = Time.realtimeSinceStartup + 20;
                while (survivor && survivor.Alive && !survivor.Grounded && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Check(survivor && survivor.Alive && survivor.Grounded && survivor.StandingSurface,
                    "Public Ice Castle spawn reaches solid footing");
                deadline = Time.realtimeSinceStartup + 38;
                while (starts == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                Check(starts > 0, "Ice Castle launches an automatic hazard during public Disaster Survival");
                yield return EndMatchToLobby("Ice Castle public Survival", false);
            }
            finally { GameEvents.HazardStarted -= HazardStarted; }
        }

        static IEnumerator PvpLoadout()
        {
            foreach (var mode in new[] { "vip", "teamtickets" })
            {
                yield return Press("play-custom", "Open Custom Play");
                yield return Press("play-pvp", "Open PvP");
                int index = Enumerable.Range(0, Play.PlayPvpModes.Count).Single(i => Play.PlayPvpModes[i].id == mode);
                yield return Press("play-pvp-mode-" + index, "Open " + mode);
                var map = Play.PlayMaps(mode)[0];
                string pair = "play:" + mode + "/" + map.id;
                yield return Press("play-pvp-map-0", "Start " + pair);
                yield return PlayMatch(pair, mode);

                var game = Object.FindFirstObjectByType<CastlePlaySession>();
                var runtime = MatchRuntime.Current as MatchModeRuntime;
                Require(game && runtime != null, "The curated PvP round has a live match runtime");
                string actor = runtime.LocalActorId;
                float deadline = Time.realtimeSinceStartup + 4;
                while (runtime.EquipmentFor(actor).kind != EquipmentKind.Blaster &&
                    Time.realtimeSinceStartup < deadline) yield return null;
                Require(runtime.EquipmentFor(actor).kind == EquipmentKind.Blaster,
                    mode + " starts the local survivor with the Alien Blaster");
                Check(runtime.Frame.players.Where(p => p.alive && !p.dying && p.role == "survivor")
                    .All(p => runtime.EquipmentFor(p.id).kind == EquipmentKind.Blaster),
                    mode + " starts all living survivors with the Alien Blaster");

                var armedBots = runtime.Frame.players.Where(p => p.bot && p.alive && !p.dying && p.role == "survivor").ToArray();
                Check(armedBots.Length > 0 && armedBots.All(p => runtime.Frame.pvpStoredPrimaries.Any(item =>
                    item.actor == p.id && item.kind == EquipmentKind.BarbedBat && item.builtIn && !item.drawn)),
                    mode + " issues each live PvP bot the actual bat as its stored secondary");
                var bot = runtime.FindActor(armedBots[0].id);
                var botSlots = (IBotPvpEquipmentRuntime)runtime;
                Check(botSlots.SelectBotPvpWeapon(bot.gameObject, true) &&
                    runtime.EquipmentFor(bot.ActorId) is { kind: EquipmentKind.BarbedBat, builtIn: true, drawn: true },
                    mode + " a live grounded bot can select its issued melee");
                Check(botSlots.SelectBotPvpWeapon(bot.gameObject, false) &&
                    runtime.EquipmentFor(bot.ActorId).kind == EquipmentKind.Blaster,
                    mode + " the bot can return to its retained primary");

                const EquipmentKind pistol = EquipmentKind.Blaster;
                var reserved = new[] { pistol, EquipmentKind.BarbedBat, EquipmentKind.CompactSidearm, EquipmentKind.Dagger };
                float rifleDeadline = Time.realtimeSinceStartup + 5;
                while (!runtime.Frame.pickups.Any(item => item.kind == EquipmentKind.DualRifle && item.randomSpawn) &&
                    Time.realtimeSinceStartup < rifleDeadline) yield return null;
                Check(runtime.Frame.pickups.Any(item => item.kind == EquipmentKind.DualRifle && item.randomSpawn),
                    mode + " opens with a live Rifle/Shotgun spawn");
                foreach (var kind in reserved)
                    Check(runtime.RegisterPickup(new PvpCheckPickup(kind, game.Player.transform.position)) == 0,
                        mode + " rejects authored pickup " + kind);
                var avatar = game.Player.gameObject.GetComponent<DeadlyJenga.CandyPlayers.CandyPlayerAvatar>();
                var blasterModel = avatar.transform.Find("Visual - Blaster");
                var paint = new MaterialPropertyBlock();
                Check(blasterModel && blasterModel.GetComponentsInChildren<Renderer>(true).Any(renderer =>
                {
                    if (!renderer.sharedMaterial || !renderer.sharedMaterial.HasProperty("_BlasterBodyTint") ||
                        !renderer.sharedMaterial.shader.isSupported) return false;
                    renderer.GetPropertyBlock(paint);
                    var tint = paint.GetColor("_BlasterBodyTint");
                    var player = avatar.Rig.BaseAppearanceColor;
                    return tint.a > 0 && Mathf.Abs(tint.r - player.r) < .001f &&
                        Mathf.Abs(tint.g - player.g) < .001f && Mathf.Abs(tint.b - player.b) < .001f;
                }), mode + " binds the body coating shader to the live owner's color");
                var view = game.ActiveCamera.transform;
                var aim = new Pose(view.position, Quaternion.LookRotation(Vector3.up, Vector3.forward));
                Require(runtime.RequestEquipmentAttack(aim), mode + " fires one live primary shot");
                float heat = runtime.EquipmentFor(actor).charge;
                Check(Mathf.Abs(heat - .1f) < .001f, mode + " each Alien Blaster shot consumes one tenth of its charge");
                var loadout = (IPvpLoadoutRuntime)runtime;
                Check(!loadout.RequestPvpWeapon(true) &&
                    !runtime.Frame.pvpStoredPrimaries.Any(item => item.actor == actor),
                    mode + " starts human players with an empty melee slot");
                Check(!runtime.Frame.equipmentActions.Any(action => action.actor == actor &&
                    action.kind == pistol && action.action == EquipmentAction.Pickup),
                    mode + " gives the starter pistol without a pickup receipt");
                Check(!runtime.RequestDropEquipment() && runtime.EquipmentFor(actor).kind == pistol,
                    mode + " cannot drop its issued pistol");
                Check(runtime.Frame.pickups.All(item => !reserved.Contains(item.kind)),
                    mode + " has no starter pistol or dagger pickup");

                if (mode == "vip")
                {
                    Check(!runtime.RequestEquipmentAttack(aim), "Alien Blaster still rejects a shot during cooldown");
                    float burstStart = Time.time;
                    for (int shot = 2; shot <= 10; shot++)
                    {
                        yield return new WaitForSeconds(.225f);
                        aim.position = view.position;
                        Require(runtime.RequestEquipmentAttack(aim), $"Alien Blaster accepts shot {shot} at the new cadence");
                        if (shot < 10)
                            Check(runtime.EquipmentFor(actor).reloadRemaining == 0, $"Alien Blaster can continue firing after shot {shot}");
                    }
                    Check(runtime.EquipmentFor(actor).reloadRemaining > 0 && Time.time - burstStart < 4,
                        "Alien Blaster vents after ten shots at roughly twice the old cadence");
                }
                float heatBeforePickup = runtime.EquipmentFor(actor).charge;
                Take(EquipmentKind.SawStaff);
                Check(Active(EquipmentKind.SawStaff, pistol), mode + " fills the melee slot and retains the ray gun");
                var replicated = JsonUtility.FromJson<MatchFrame>(JsonUtility.ToJson(runtime.Frame));
                var stored = replicated.pvpStoredPrimaries.SingleOrDefault(item => item.actor == actor);
                Check(stored != null && stored.kind == pistol && Mathf.Approximately(stored.charge, heatBeforePickup) &&
                    !stored.drawn && ModeFrameValidation.Frame(replicated, Services.World.Blocks.Count),
                    mode + " preserves the inactive ray gun and its heat through the validated match snapshot");
                Take(EquipmentKind.DualRifle);
                Check(Active(EquipmentKind.DualRifle, EquipmentKind.SawStaff), mode + " replaces only the gun");
                Require(loadout.RequestPvpWeapon(true), mode + " draws the looted melee weapon");
                Check(Active(EquipmentKind.SawStaff, EquipmentKind.DualRifle),
                    mode + " keeps the looted gun while melee is active");
                var beforeGunSwap = PickupIds();
                Take(EquipmentKind.GrenadeLauncher);
                Check(Active(EquipmentKind.GrenadeLauncher, EquipmentKind.SawStaff) && Dropped(EquipmentKind.DualRifle, beforeGunSwap),
                    mode + " drops the replaced rifle and keeps the melee weapon");
                var beforeMeleeSwap = PickupIds();
                Take(EquipmentKind.FlamingMarshmallow);
                Check(Active(EquipmentKind.FlamingMarshmallow, EquipmentKind.GrenadeLauncher) && Dropped(EquipmentKind.SawStaff, beforeMeleeSwap),
                    mode + " drops the replaced melee weapon and keeps the launcher");
                Check(runtime.Frame.pickups.All(item => !reserved.Contains(item.kind)),
                    mode + " starter kit never leaves a ground pickup on replacement");
                yield return null;
                Check(runtime.Frame.blaster.shots.Any(shot => shot.kind == pistol &&
                    Mathf.Abs(shot.velocity.magnitude - 24f) < .01f),
                    mode + " publishes the live Alien Blaster projectile at 24 m/s");

                if ((Stage is "pvp-loadout-network" or "sprint-balance") && mode == "vip")
                {
                    var meleeSnapshot = JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson());
                    Require(loadout.RequestPvpWeapon(false), "VIP draws the retained looted gun");
                    var gunSnapshot = JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson());
                    testingLoadoutTransport = true;
                    try { yield return FirearmNetworkChecks.RunPvpSnapshot(gunSnapshot, meleeSnapshot, actor, Require); }
                    finally { testingLoadoutTransport = false; }
                }

                bool Active(EquipmentKind selected, EquipmentKind other) =>
                    runtime.EquipmentFor(actor).kind == selected &&
                    runtime.Frame.pvpStoredPrimaries.Any(item => item.actor == actor && item.kind == other && !item.drawn);
                HashSet<int> PickupIds() => new HashSet<int>(runtime.Frame.pickups.Select(item => item.id));
                bool Dropped(EquipmentKind kind, HashSet<int> before) =>
                    runtime.Frame.pickups.Count(item => item.kind == kind && !before.Contains(item.id) && item.availableIn > 0) == 1;
                void Take(EquipmentKind kind)
                {
                    int pickup = runtime.RegisterPickup(new PvpCheckPickup(kind, game.Player.transform.position + Vector3.up * .35f));
                    Require(pickup > 0 && runtime.RequestPickup(pickup, true), mode + " takes the real " + kind + " pickup");
                }

                if (mode == "teamtickets")
                {
                    var player = game.Player.gameObject.GetComponent<IDamageable>();
                    int deaths = runtime.Frame.players.Single(p => p.id == actor).deaths;
                    Require(loadout.RequestPvpWeapon(true), "Team Elimination selects the looted melee weapon before death");
                    var beforeDeath = PickupIds();
                    player.Eliminate(null);
                    float dropDeadline = Time.realtimeSinceStartup + 2;
                    while (Time.realtimeSinceStartup < dropDeadline &&
                        !(Dropped(EquipmentKind.GrenadeLauncher, beforeDeath) && Dropped(EquipmentKind.FlamingMarshmallow, beforeDeath)))
                        yield return null;
                    Check(Dropped(EquipmentKind.GrenadeLauncher, beforeDeath) && Dropped(EquipmentKind.FlamingMarshmallow, beforeDeath),
                        "Team Elimination drops both acquired weapons on death");
                    Check(!runtime.Frame.pickups.Any(item => !beforeDeath.Contains(item.id) &&
                        (item.kind == pistol || item.kind == EquipmentKind.BarbedBat)), "Death emits no starter pickups");
                    deadline = Time.realtimeSinceStartup + 18;
                    while (Time.realtimeSinceStartup < deadline &&
                        (!runtime.Frame.players.Any(p => p.id == actor && p.deaths > deaths && p.alive && !p.dying) ||
                         runtime.EquipmentFor(actor).kind != pistol)) yield return null;
                    var life = runtime.Frame.players.Single(p => p.id == actor);
                    Check(life.deaths > deaths && life.alive && !life.dying && runtime.EquipmentFor(actor).kind == pistol &&
                        !runtime.Frame.pvpStoredPrimaries.Any(item => item.actor == actor),
                        "Team Elimination respawns with just the ray gun");
                    Check(!loadout.RequestPvpWeapon(true), "Respawn leaves the melee slot empty");
                }

                yield return EndMatchToLobby(mode, true);
            }
        }

        sealed class PvpCheckPickup : IEquipmentPickupSource
        {
            public PvpCheckPickup(EquipmentKind kind, Vector3 position) { Kind = kind; Position = position; }
            public EquipmentKind Kind { get; }
            public Vector3 Position { get; }
            public float Duration => 20;
        }

        static IEnumerator MatchCards(bool resultsReview = false, bool autoReturnTest = false)
        {
            var hudAssembly = typeof(CandyMatchHud).Assembly;
            var modeArtwork = hudAssembly.GetType("DeadlyJenga.Presentation.CandyModeArtwork");
            var introArt = modeArtwork.GetMethod("Intro", Any);
            foreach (GameModeKind mode in Enum.GetValues(typeof(GameModeKind)))
                Check(introArt.Invoke(null, new object[] { mode }) is Texture2D picture && picture,
                    "Mode has a loadable intro image: " + mode);

            var modes = autoReturnTest ? new[] { "vip" } :
                resultsReview ? new[] { "vip", "teamtickets" } : new[] { "vip", "teamtickets", "survival" };
            foreach (var mode in modes)
            {
                yield return Press("play-custom", "CUSTOM PLAY for " + mode);
                string mapButton;
                if (mode == "survival")
                {
                    yield return Press("play-survival", "Open Disaster Survival picker");
                    mapButton = "play-survival-map-0";
                }
                else
                {
                    yield return Press("play-pvp", "Open PvP mode picker");
                    int slot = Enumerable.Range(0, Play.PlayPvpModes.Count).First(i => Play.PlayPvpModes[i].id == mode);
                    var card = Face("play-pvp-mode-" + slot);
                    var picture = card.GetComponentInChildren<UnityEngine.UI.RawImage>();
                    Check(picture && picture.enabled && picture.texture && picture.texture.name == mode,
                        "Curated mode button shows its own picture: " + mode);
                    if (mode == "vip") Shot("01-vip-mode-picker");
                    yield return Press("play-pvp-mode-" + slot, "Open " + mode + " maps");
                    mapButton = "play-pvp-map-0";
                }

                var maps = Play.PlayMaps(mode);
                int mapSlot = mode == "teamtickets"
                    ? Array.FindIndex(maps.ToArray(), map => map.id == "tycoon")
                    : 0;
                mapSlot = Mathf.Max(0, mapSlot);
                if (mode == "teamtickets") mapButton = "play-pvp-map-" + mapSlot;
                string pair = "play:" + mode + "/" + maps[mapSlot].id;
                yield return Press(mapButton, "Start " + pair);
                yield return PlayMatch(pair, mode);
                var game = Object.FindFirstObjectByType<CastlePlaySession>();
                var match = MatchRuntime.Current;
                Require(game && match?.Frame != null, "Has live match frame for " + mode);

                // In batch the desktop cursor cannot lock. Exercise the real world-space HUD before rendering it.
                var motor = game.Player.gameObject.GetComponent<CastleSurvivor>();
                Require(motor, "Found live local survivor for " + mode);
                if (Application.isBatchMode)
                {
                    PlayerPrefs.SetInt(Mode, XRSimulationManager.VRHeadset);
                    motor.controlMode = FlyingHand.ControlMode.VR;
                    motor.RefreshMode();
                }
                game.SetMenu(false);
                float deadline = Time.realtimeSinceStartup + 3;
                CanvasGroup intro = null;
                while (Time.realtimeSinceStartup < deadline)
                {
                    intro = game.ActiveCamera?.GetComponentsInChildren<CanvasGroup>()
                        .FirstOrDefault(group => group.name == "Mode introduction");
                    if (intro && intro.alpha > .7f) break;
                    yield return null;
                }
                Require(intro && intro.alpha > .7f && game.IsVR, $"Actual gameplay intro appears on the XR mirror for {mode} (XR={game.IsVR}, menu={game.MenuOpen}, intro={intro != null})");
                var art = intro.GetComponentInChildren<UnityEngine.UI.RawImage>();
                var copy = intro.GetComponentsInChildren<UnityEngine.UI.Text>();
                var title = mode == "survival" ? "DISASTER SURVIVAL" : mode == "vip" ? "VIP" : "LAST TEAM STANDING";
                Check(art && art.texture && copy.Any(label => label.text == title) &&
                    copy.Any(label => label.text.Length > 45), "Intro has an illustration, title and rules for " + mode);
                EyeShot(game.ActiveCamera, "02-intro-" + mode);
                yield return Wait(3.4f);
                Check(intro && intro.gameObject.activeInHierarchy, "Intro is still visible beyond the old 4.5-second window");
                yield return Wait(5.5f);
                Check(!intro || !intro.gameObject.activeInHierarchy, "Intro expires during the same live round");
                if (mode == "teamtickets")
                {
                    var strip = intro.transform.parent.Find("Team Slayer score strip");
                    Require(strip && strip.gameObject.activeInHierarchy, "Team Slayer strip appears in live play");
                    var rows = strip.GetComponentsInChildren<UnityEngine.UI.Text>();
                    bool ShowsTickets(MatchTeamFrame team)
                    {
                        var tile = rows.FirstOrDefault(row => row.text.EndsWith(team.name, StringComparison.OrdinalIgnoreCase));
                        return tile && tile.transform.parent.GetComponentsInChildren<UnityEngine.UI.Text>()
                            .Any(row => row.text.EndsWith(" " + team.tickets + " reserve", StringComparison.Ordinal));
                    }
                    float syncBy = Time.realtimeSinceStartup + 2;
                    while (!match.Frame.teams.All(ShowsTickets) && Time.realtimeSinceStartup < syncBy)
                        yield return null;
                    foreach (var team in match.Frame.teams)
                        Check(ShowsTickets(team), "Team tile catches up to the live reserve respawns for " + team.name);
                    Check(rows.Any(row => row.text.StartsWith("YOU · ", StringComparison.Ordinal)), "Own team is explicitly marked");
                    Canvas.ForceUpdateCanvases();
                    var totals = rows.Where(row => row.name == "Lives total").ToArray();
                    Check(totals.Length == match.Frame.teams.Length &&
                        totals.All(row => row.cachedTextGenerator.characterCountVisible >= row.text.Length),
                        "Team totals generate every visible glyph");
                    FaceOpenSpace(game);
                    yield return Wait(.25f);
                    EyeShot(game.ActiveCamera, "03-team-slayer");
                }
                string[] returningBotNames = null;
                if (resultsReview && mode == "teamtickets")
                    yield return CheckTeamLostLife(game, match, intro.transform.parent);
                if (resultsReview && mode == "vip")
                {
                    yield return CheckVipHudAndResults(game, match, intro.transform.parent, autoReturnTest);
                    returningBotNames = match.Frame.players.Where(row => row.bot).Select(row => row.name).ToArray();
                }
                PlayerPrefs.SetInt(Mode, XRSimulationManager.Desktop);
                if (autoReturnTest)
                {
                    var originalLobby = lobby;
                    var originalBody = lobby.Player.gameObject;
                    float returnDeadline = Time.realtimeSinceStartup + 45;
                    while (!ReferenceEquals(Services.Session, originalLobby) && Time.realtimeSinceStartup < returnDeadline)
                        yield return null;
                    Require(ReferenceEquals(Services.Session, originalLobby) && originalLobby.Player.gameObject == originalBody,
                        "The Results countdown automatically returns to the same retained Marina and lobby body");
                    var feet = originalLobby.transform.InverseTransformPoint(originalBody.transform.position);
                    Check(feet.x > 0 && feet.x < 9 && feet.z > -4.5f && feet.z < 1,
                        $"Automatic return places the player on the plaza in front of the mariachi band (local feet={feet})");
                }
                else yield return EndMatchToLobby(mode, false);
                if (returningBotNames != null)
                {
                    float arrivalDeadline = Time.realtimeSinceStartup + 22;
                    bool ArrivalVisible() => Object.FindObjectsByType<CanvasGroup>(FindObjectsSortMode.None)
                        .Any(group => group.name == "Lobby arrival" && group.alpha > .7f);
                    while (!ArrivalVisible() && Time.realtimeSinceStartup < arrivalDeadline) yield return null;
                    Check(ArrivalVisible(), $"The return card appears after the actual Marina arrival " +
                        $"(input suspended={lobby?.Player?.InputSuspended}, active camera={(bool)lobby?.ActiveCamera})");
                    float returnedBy = Time.realtimeSinceStartup + 28;
                    bool Restored() => IslandLobby.Current && IslandLobby.Current.SurvivorBots != null &&
                        returningBotNames.All(name => IslandLobby.Current.SurvivorBots.Members.Any(bot =>
                            bot && bot.GetComponent<IModeActor>()?.DisplayName == name));
                    while (!Restored() && Time.realtimeSinceStartup < returnedBy) yield return null;
                    Check(Restored(), "All " + returningBotNames.Length + " match bot names remain in Marina after the human returns");
                }
                yield return ExpectPage("Start", "Round returns to the normal Play picker");
            }
        }

        static IEnumerator CheckTeamLostLife(CastlePlaySession game, IMatchRuntime match, Transform hud)
        {
            var victim = match.Frame.players.First(row => row.bot && row.alive && row.team >= 0);
            var team = match.Frame.teams.First(row => row.id == victim.team);
            int priorTickets = team.tickets;
            var actor = match.FindActor(victim.id);
            var damage = actor?.gameObject.GetComponent<IDamageable>();
            Require(damage != null, "Team Slayer victim is a damageable live bot");
            damage.Eliminate(game.Player.gameObject);
            float cutoff = Time.realtimeSinceStartup + 12;
            UnityEngine.UI.Text arrow = null;
            while (Time.realtimeSinceStartup < cutoff)
            {
                arrow = hud.GetComponentsInChildren<UnityEngine.UI.Text>().FirstOrDefault(label =>
                    label.transform.parent.name == "Team life lost" &&
                    label.color == Color.Lerp(new Color(team.color.r, team.color.g, team.color.b, 1), Color.white, .24f));
                if (arrow && match.Frame.teams.Any(row => row.id == victim.team && row.tickets < priorTickets)) break;
                yield return null;
            }
            Require(arrow && match.Frame.teams.Any(row => row.id == victim.team && row.tickets < priorTickets),
                "Live team ticket loss shows a down arrow colored for the victim's team");
            var feed = arrow.transform.parent.parent;
            Canvas.ForceUpdateCanvases();
            Check(arrow.cachedTextGenerator.characterCountVisible > 0 &&
                feed.GetComponentsInChildren<UnityEngine.UI.RawImage>().Any(picture => picture.rectTransform.rect.width >= 56),
                "The feed renders the down arrow and uses the enlarged portrait slots");
            var victimName = feed.GetComponentsInChildren<UnityEngine.UI.Text>()
                .FirstOrDefault(label => label.name == "Elimination victim");
            Check(!victimName || victimName.cachedTextGenerator.characterCountVisible >= victimName.text.Length,
                "A paired elimination renders its victim name beneath the action");
            EyeShot(game.ActiveCamera, "05-team-ticket-feed");
        }

        static void ObserveVipSound(CandySound sound, AudioClip clip)
        {
            if (sound >= CandySound.VipDesignationChanged && sound <= CandySound.VipOwnEliminated && clip)
                vipHudSounds.Add(sound);
        }

        static void CheckVipCueVariants(IMatchRuntime match)
        {
            var engine = CandyAudioEngine.Instance;
            Require(engine, "VIP sound system exists in the live game");
            var allCues = new[]
            {
                CandySound.VipDesignationChanged, CandySound.VipRivalEliminated,
                CandySound.VipTeamEliminatedRival, CandySound.VipOwnEliminated
            };
            foreach (var sound in allCues)
                Check(engine.TryGetCue(sound, out var cue) && cue.bus == CandyBus.UI &&
                    cue.variants.Any(clip => clip && clip.name == sound.ToString()),
                    sound + " loads its own original UI recording");

            var type = typeof(CandyMatchHud).Assembly.GetType("DeadlyJenga.Presentation.CandyVipHudFeedback");
            var observer = Activator.CreateInstance(type, true);
            var observe = type.GetMethod("Observe", Any);
            var own = new MatchPlayerFrame { id = "local", team = 0, alive = true };
            var friend = new MatchPlayerFrame { id = "friend", team = 0, isVip = true, alive = true };
            var swap = new MatchPlayerFrame { id = "swap", team = 0, alive = true };
            var rival = new MatchPlayerFrame { id = "rival", team = 1, isVip = true, alive = true };
            var changed = new MatchFrame
            {
                phase = RoundPhase.Playing, rules = new ModeRules {mode = GameModeKind.Vip},
                players = new[] { own, friend, swap, rival }
            };
            int before = vipHudSounds.Count;
            observe.Invoke(observer, new object[] { match, changed, own });
            friend.isVip = false;
            swap.isVip = true;
            var next = new MatchFrame { phase = RoundPhase.Playing, rules = changed.rules, players = changed.players };
            observe.Invoke(observer, new object[] { match, next, own });
            observe.Invoke(observer, new object[] { match, next, own });
            Check(vipHudSounds.Skip(before).Count(sound => sound == CandySound.VipDesignationChanged) == 2,
                "A new designation and a replacement each play once; duplicate snapshot is silent");

            int outcomesAt = vipHudSounds.Count;
            var outcome = new MatchFrame
            {
                phase = RoundPhase.Victory, rules = changed.rules, players = changed.players,
                eliminations = new[]
                {
                    new EliminationFrame { sequence = 1, victim = "rival", killer = "" },
                    new EliminationFrame { sequence = 2, victim = "rival", killer = "local" },
                    new EliminationFrame { sequence = 3, victim = "swap", killer = "rival" }
                }
            };
            observe.Invoke(observer, new object[] { match, outcome, own });
            observe.Invoke(observer, new object[] { match, outcome, own });
            Check(vipHudSounds.Skip(outcomesAt).SequenceEqual(new[]
            {
                CandySound.VipRivalEliminated, CandySound.VipTeamEliminatedRival, CandySound.VipOwnEliminated
            }), "Scripted snapshots route uncredited rival, team kill and own VIP loss once to distinct sounds");
        }

        static IEnumerator CheckVipHudAndResults(CastlePlaySession game, IMatchRuntime match, Transform hud, bool checkReturn = false)
        {
            var own = match.Frame.players.First(row => row.id == match.LocalActorId);
            var rival = match.Frame.players.First(row => row.team != own.team && row.isVip);
            var deadline = Time.realtimeSinceStartup + 7;
            UnityEngine.UI.Text[] labels = Array.Empty<UnityEngine.UI.Text>();
            while (Time.realtimeSinceStartup < deadline)
            {
                own = match.Frame.players.First(row => row.id == match.LocalActorId);
                labels = hud.GetComponentsInChildren<UnityEngine.UI.Text>();
                if (labels.Any(label => label.name == "Rival VIP blip") &&
                    labels.Any(label => own.isVip ? label.text == "YOU ARE THE VIP" : label.name == "Friendly VIP blip")) break;
                yield return null;
            }
            var strip = hud.Find("VIP score strip");
            Require(strip, "Live VIP strip exists");
            var firstTeam = strip.GetChild(0);
            Check(labels.Count(label => label.name == "VIP points") == match.Frame.teams.Length &&
                firstTeam.GetComponentsInChildren<UnityEngine.UI.Text>().Any(label => label.text == "YOUR TEAM") &&
                firstTeam.GetComponentsInChildren<UnityEngine.UI.Text>().Any(label =>
                    label.text == "VIP · " + match.Frame.teams.First(team => team.id == own.team).name.ToUpperInvariant()),
                "Your team is the leftmost VIP block and has a hanging YOUR TEAM tab");
            Check(labels.Any(label => label.name == "Rival VIP blip" && label.text == "KILL" &&
                !label.transform.parent.Find("Friendly VIP underline").gameObject.activeSelf) &&
                (own.isVip ? labels.Any(label => label.text == "YOU ARE THE VIP") :
                    labels.Any(label => label.name == "Friendly VIP blip" && label.text == "PROTECT" &&
                        label.transform.parent.Find("Friendly VIP underline").gameObject.activeSelf)),
                "Only the friendly PROTECT diamond is underlined");
            Check(labels.Any(label => label.name == "Rival VIP blip" && label.fontSize >= 24 &&
                label.transform.parent.GetComponentsInChildren<UnityEngine.UI.Image>().Any(image =>
                    image.name == "Candy objective emblem" && image.rectTransform.rect.width >= 38)),
                "The rival VIP marker uses the larger diamond and action label");
            var roleCue = labels.FirstOrDefault(label => label.transform.parent.name == "Your VIP role");
            Check(roleCue && (own.isVip
                    ? roleCue.text.Contains("YOU ARE THE VIP")
                    : roleCue.text.Contains("PROTECT YOUR VIP") &&
                        match.Frame.players.Any(row => row.team == own.team && row.isVip && roleCue.text.Contains(row.name))),
                "The role cue explicitly identifies the viewer as VIP or names the teammate to protect");
            var arrows = labels.Where(label => label.name == "VIP bearing arrow").ToArray();
            Check(arrows.Length > 0 && arrows.All(arrow => arrow.fontSize >= 32 &&
                float.IsFinite(arrow.rectTransform.localRotation.z)), "Offscreen VIPs have a large, oriented bearing arrow");
            if (game.IsVR)
                Check(hud.GetComponent<Canvas>().renderMode == RenderMode.WorldSpace,
                    "Both simulated XR eyes render the same head-space VIP marker canvas");
            Check(vipHudSounds.Contains(CandySound.VipDesignationChanged), "Live round plays the VIP assignment chime");
            EyeShot(game.ActiveCamera, "04-vip-score-and-markers");

            var bots = match.Frame.players.Where(row => row.bot).Select(row => row.id).ToArray();
            var target = match.FindActor(rival.id)?.gameObject.GetComponent<IDamageable>();
            Require(target != null && bots.Length > 8, "Real rival VIP and a bot cohort larger than the former eight-bot limit");
            int before = vipHudSounds.Count;
            target.Eliminate(game.Player.gameObject);
            deadline = Time.realtimeSinceStartup + 12;
            bool FlashShown() => strip.GetComponentsInChildren<UnityEngine.UI.Text>().Any(label => label.text == "+1") &&
                strip.GetComponentsInChildren<UnityEngine.UI.Text>().Any(label => label.text == "-1");
            while (!FlashShown() && Time.realtimeSinceStartup < deadline) yield return null;
            Require(FlashShown() && vipHudSounds.Skip(before).Contains(CandySound.VipTeamEliminatedRival),
                "Actual rival VIP elimination flashes +1 and -1 and plays the team kill cue");
            EyeShot(game.ActiveCamera, "04b-vip-team-flash");
            Require(match.Frame.phase == RoundPhase.Playing && match.Frame.teams.Length == 4 &&
                match.Frame.teams.First(team => team.id == own.team).points == 1 &&
                match.Frame.teams.First(team => team.id == rival.team).points == -1,
                "Real VIP elimination changes points and keeps the four-team match running");
            var simulationField = typeof(MatchModeRuntime).GetField("simulation", BindingFlags.Instance | BindingFlags.NonPublic);
            var clock = simulationField?.GetValue(match) as ModeSimulation;
            Require(clock != null && match.Frame.rules.roundSeconds == 240, "Public VIP has a real four-minute clock");
            typeof(ModeSimulation).GetProperty(nameof(ModeSimulation.Elapsed)).SetValue(clock, 239.99f);
            deadline = Time.realtimeSinceStartup + 12;
            CanvasGroup finish = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                finish = Object.FindObjectsByType<CanvasGroup>(FindObjectsSortMode.None)
                    .FirstOrDefault(group => group.name == "Game over title" && group.alpha > .8f);
                if (finish) break;
                yield return null;
            }
            Check(finish, "Actual round end plays the new Game Over card");
            if (finish)
            {
                Canvas.ForceUpdateCanvases();
                var gameOverTitle = finish.GetComponentsInChildren<UnityEngine.UI.Text>()
                    .FirstOrDefault(label => label.text == "GAME OVER");
                Check(gameOverTitle && gameOverTitle.cachedTextGenerator.characterCountVisible >= gameOverTitle.text.Length,
                    "Game Over title generates each visible letter");
                EyeShot(game.ActiveCamera, "05-vip-game-over");
            }

            deadline = Time.realtimeSinceStartup + 35;
            Canvas results = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                results = game.GetComponentsInChildren<Canvas>(true)
                    .FirstOrDefault(item => item.name == "Visual - round results");
                if (match.Frame.phase == RoundPhase.Results && results && results.isActiveAndEnabled) break;
                yield return null;
            }
            Require(results && results.isActiveAndEnabled && match.Frame.phase == RoundPhase.Results,
                $"The timed VIP round opens the post-game scoreboard (phase={match.Frame.phase}, canvas={results != null}, visit={game.VisitingLobby})");
            yield return Wait(.4f);
            var art = results.GetComponentsInChildren<UnityEngine.UI.RawImage>()
                .FirstOrDefault(image => image.name == "Mode artwork");
            Check(art && art.texture && results.GetComponentsInChildren<UnityEngine.UI.Image>()
                .Any(image => image.name == "Rank badge"), "Results shows mode art and ranked portrait rows");
            if (checkReturn)
            {
                var flow = game as IGameExperienceControls;
                float distance = Vector3.Distance(game.ActiveCamera.transform.position, results.transform.position);
                var filter = results.GetComponent<CandyHudShakeFilter>();
                Check(game.IsVR && results.renderMode == RenderMode.WorldSpace && distance is > 1.2f and < 1.45f &&
                    (!filter || !filter.enabled), $"XR mirror Results stays in player space at {distance:F2} m through LateUpdate");
                var resultsLabels = results.GetComponentsInChildren<UnityEngine.UI.Text>();
                Check(flow?.GamePhase == RoomGamePhase.Results && flow.CountdownSeconds is > 8 and <= 10 &&
                    resultsLabels.Any(label => label.text.StartsWith("RETURN TO MARINA · ", StringComparison.Ordinal)) &&
                    !resultsLabels.Any(label => label.text.Contains("NEXT ROUND", StringComparison.Ordinal)),
                    $"Curated Results shows the return button with its live countdown ({flow?.CountdownSeconds:F2} s)");
            }
            EyeShot(game.ActiveCamera, "06-vip-post-game-scoreboard");

            deadline = Time.realtimeSinceStartup + 24;
            bool Returned() => IslandLobby.Persistent && IslandLobby.Persistent.SurvivorBots != null &&
                bots.All(id => IslandLobby.Persistent.SurvivorBots.Members.Any(bot =>
                    bot && bot.activeInHierarchy && bot.GetComponent<IModeActor>()?.ActorId == "lobby-bot-" + id &&
                    Vector3.Distance(bot.transform.position, IslandLobby.Persistent.Center) < 150));
            while (!Returned() && Time.realtimeSinceStartup < deadline) yield return null;
            int returned = IslandLobby.Persistent?.SurvivorBots?.Members.Count(bot => bot &&
                bots.Contains(bot.GetComponent<IModeActor>()?.ActorId?.Replace("lobby-bot-", ""))) ?? 0;
            Check(Returned() && ReferenceEquals(Services.Session, game) && match.Frame.phase == RoundPhase.Results,
                $"{returned}/{bots.Length} match bots are in retained Marina while the human is still at Results");
            CheckVipCueVariants(match);
        }

        // Keep the spawned player's position. Frame the HUD facing the clearest view from that spot.
        static void FaceOpenSpace(CastlePlaySession game)
        {
            var eye = game.ActiveCamera;
            var player = game.Player;
            float heading = eye.transform.eulerAngles.y;
            float bestDistance = 0;
            for (int turn = 0; turn < 8; turn++)
            {
                float angle = eye.transform.eulerAngles.y + turn * 45;
                var forward = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                float distance = Physics.Raycast(eye.transform.position, forward, out var hit, 25,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : 25;
                if (distance <= bestDistance) continue;
                bestDistance = distance;
                heading = angle;
            }
            player.Place(player.gameObject.transform.position, Quaternion.Euler(0, heading, 0));
        }

        // ---------------------------------------------------------------- Auto Play cycles

        enum StopKind { Interval, Tablet }

        static IEnumerator AutoplayResultHandoff()
        {
            yield return Press("play-custom", "Open Custom Play");
            yield return Press("play-survival", "Open Disaster Survival");
            yield return Press("play-auto-survival", "Start Survival Auto Play");
            float deadline = Time.realtimeSinceStartup + 45;
            while (Phase is not (RoomGamePhase.LoadingGame or RoomGamePhase.Playing) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return PlayMatch(ProfileId, "Autoplay first match");

            var runtime = MatchRuntime.Current as MatchModeRuntime;
            Require(runtime != null, "The actual game has an authoritative runtime");
            var simulation = typeof(MatchModeRuntime).GetField("simulation", Any).GetValue(runtime);
            typeof(ModeSimulation).GetMethod("Finish", Any).Invoke(simulation, new object[] { "Draw", -1 });
            Note("INFO Staged the first round's authoritative finish; production Results and return run normally");

            deadline = Time.realtimeSinceStartup + 70;
            while (Phase != RoomGamePhase.Selected && Time.realtimeSinceStartup < deadline)
                yield return null;
            Require(Phase == RoomGamePhase.Selected && Play.PlayCountdown > 5,
                "The next game is selected after the real Results interval");
            yield return null;
            var result = (CanvasGroup)typeof(MarinaScreen).GetField("runningResult", Any).GetValue(screen);
            var preview = (CanvasGroup)typeof(MarinaScreen).GetField("runningPreview", Any).GetValue(screen);
            var countdown = (UnityEngine.UI.Text)typeof(MarinaScreen).GetField("runningTime", Any).GetValue(screen);
            Check(result.isActiveAndEnabled && result.alpha > .9f && countdown.text.StartsWith("Starts in", StringComparison.Ordinal),
                "Last result and the next match countdown are visible together");
            yield return Wait(4.5f);
            var modePicture = (UnityEngine.UI.RawImage)typeof(MarinaScreen).GetField("runningModeArt", Any).GetValue(screen);
            var mapPicture = (UnityEngine.UI.RawImage)typeof(MarinaScreen).GetField("runningMapArt", Any).GetValue(screen);
            Check(result.alpha < .01f && preview.alpha > .99f && modePicture.enabled && modePicture.texture &&
                mapPicture.enabled && mapPicture.texture && countdown.text.StartsWith("Starts in", StringComparison.Ordinal),
                "The result fades to the actual next map and mode pictures while the same countdown continues");
            yield return Press("play-stop", "Stop after the in-lobby handoff");
        }

        static IEnumerator AutoCycle(PlayScope scope, string autoButton, string[] path, StopKind stop)
        {
            yield return ExpectPage("Start", "The Play lobby opens on the start screen");
            if (path != null) foreach (var id in path) yield return Press(id, "Open " + id);
            yield return Press(autoButton, scope + " AUTO PLAY starts");
            yield return ExpectPage("Running", "Auto Play shows its running screen");
            Check(Play.AutoPlayScope == scope, "The running cycle is " + scope);
            Check(Shown("play-stop"), "STOP AUTO PLAY is on the running screen");
            var launched = new List<string>();
            for (int cycle = 1; cycle <= 2; cycle++)
            {
                float deadline = Time.realtimeSinceStartup + 30;
                while (Phase is not (RoomGamePhase.LoadingGame or RoomGamePhase.Playing) && Time.realtimeSinceStartup < deadline) yield return null;
                string profile = ProfileId;
                Require(Phase is RoomGamePhase.LoadingGame or RoomGamePhase.Playing, $"Cycle {cycle}: Auto Play launches a game ({profile})");
                launched.Add(profile);
                if (scope == PlayScope.Everything)
                    Check((cycle == 1) == (profile == PlayMenuRules.OpenerProfile),
                        $"Cycle {cycle}: main Play opens on Obstacle Circuit, then rotates ({profile})");
                CheckApprovedPair(profile, $"Cycle {cycle}");
                string family = PlayMenuRules.Family(profile.Substring(5).Split('/')[0]);
                Check(scope == PlayScope.Everything || family == (scope == PlayScope.Pvp ? PlayMenuRules.Pvp : PlayMenuRules.Survival),
                    $"Cycle {cycle}: the pick stays within {scope} ({family})");
                yield return PlayMatch(profile, $"Cycle {cycle}");
                if (cycle == 2 && stop == StopKind.Tablet) { yield return StopFromTablet(); yield break; }
                yield return EndMatchToLobby($"Cycle {cycle}", true);

                // Back in the lobby: the interval, then the next draw.
                float back = Time.realtimeSinceStartup;
                deadline = back + 10;
                while (screen.PlayPageName != "Running" && Time.realtimeSinceStartup < deadline) yield return null;
                Check(screen.PlayPageName == "Running" && Play.AutoPlayScope == scope, $"Cycle {cycle}: the lobby shows Auto Play still running");
                deadline = Time.realtimeSinceStartup + 10;
                while (Phase != RoomGamePhase.Selected && Time.realtimeSinceStartup < deadline) yield return null;
                Check(Phase == RoomGamePhase.Selected && Play.PlayCountdown > 0, $"Cycle {cycle}: the next game waits the lobby interval ({Play.PlayCountdown:F1} s left, next {Play.PlayNextTitle})");
                Check(Shown("play-stop") && Play.CanStopPlay, $"Cycle {cycle}: STOP AUTO PLAY is available during the interval");
                Check(Shown("play-restart"), $"Cycle {cycle}: RESTART OPENER is on the main screen");
                if (cycle == 1) { yield return Wait(.3f); Shot("08-interval-" + scope.ToString().ToLowerInvariant()); }
                if (cycle == 2)
                {
                    Shot("09-interval-before-stop");
                    int round = Round;
                    yield return Press("play-stop", "STOP AUTO PLAY during the interval");
                    yield return ExpectPage("Start", "STOP returns to the start screen");
                    Check(Play.AutoPlayScope == PlayScope.None && !Play.PlayStarting, "Auto Play is off after STOP");
                    yield return Wait(10);
                    Check(Phase == RoomGamePhase.Idle && Round == round && !Object.FindFirstObjectByType<CastlePlaySession>(),
                        "No further game launches after STOP (waited 10 s, interval is 3 s)");
                    Shot("10-start-after-stop");
                }
                else
                {
                    // Interval wait: the launch must not happen before it is over.
                    while (Phase == RoomGamePhase.Selected && Time.realtimeSinceStartup < back + 30) yield return null;
                    Check(Time.realtimeSinceStartup - back >= 2.5f, $"Cycle {cycle}: the next launch came after the interval ({Time.realtimeSinceStartup - back:F1} s)");
                }
            }
            Note("INFO launched: " + string.Join(", ", launched));
        }

        // STOP from the player tablet while the match plays: back to the lobby start screen, no next game.
        static IEnumerator StopFromTablet()
        {
            var game = Object.FindFirstObjectByType<CastlePlaySession>();
            game.SetMenu(true);
            object control = null;
            float deadline = Time.realtimeSinceStartup + 4;
            while (control == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                var tablet = Object.FindObjectsByType<CastleWorldMenu>(FindObjectsSortMode.None).FirstOrDefault(m => m.isActiveAndEnabled);
                if (!tablet) continue;
                var tabs = (IList)typeof(CastleWorldMenu).GetField("tabletTabs", Any).GetValue(tablet);
                foreach (var entry in tabs)
                {
                    var title = (Func<string>)entry.GetType().GetField("Title").GetValue(entry);
                    if (title() == "STOP AUTO PLAY") control = entry;
                }
            }
            Require(control != null, "The match tablet has a STOP AUTO PLAY control");
            var allowed = (Func<bool>)control.GetType().GetField("Allowed").GetValue(control);
            var button = (UnityEngine.UI.Button)control.GetType().GetField("Button").GetValue(control);
            yield return null; yield return null;
            Check(allowed() && button.gameObject.activeInHierarchy, "STOP AUTO PLAY is shown and allowed on the tablet during the match");
            var camera = game.ActiveCamera;
            if (camera) Render(camera, Path.Combine(Folder, Stage + "-11-tablet-stop-in-match.png"));
            int round = Round;
            ((Action)control.GetType().GetField("Select").GetValue(control))();
            Check(Play.AutoPlayScope == PlayScope.None, "STOP from the tablet ends Auto Play");
            deadline = Time.realtimeSinceStartup + 90;
            while (Time.realtimeSinceStartup < deadline &&
                   !(ReferenceEquals(Services.Session, lobby) && lobby.Player.gameObject.activeInHierarchy && !Object.FindFirstObjectByType<CastlePlaySession>()))
                yield return null;
            Require(ReferenceEquals(Services.Session, lobby), "STOP during the match returns the room to the lobby");
            Focus();
            yield return ExpectPage("Start", "STOP during the match lands on the start screen");
            yield return Wait(10);
            Check(Phase == RoomGamePhase.Idle && Round == round && !Object.FindFirstObjectByType<CastlePlaySession>(),
                "No further game launches after STOP in the match (waited 10 s)");
            Shot("12-start-after-match-stop");
        }

        // ---------------------------------------------------------------- XR

        static IEnumerator XrStart()
        {
            var player = lobby.Player;
            var root = lobby.transform;
            player.Place(root.TransformPoint(new Vector3(0, MayhemMarina.CinemaFloor + .05f, 7.2f)), root.rotation);
            yield return Wait(2);
            yield return ExpectPage("Start", "XR: the Play lobby opens on the start screen");
            Check(Shown("play-auto") && Shown("play-custom"), "XR: AUTO PLAY and CUSTOM PLAY are shown");
            CheckLargest("play-auto");
            var eye = player.ViewCamera;
            Require(eye, "XR: the player's eye camera exists");
            Shot("xr-01-start-world");
            EyeShot(eye, "xr-02-start-eye");

            yield return XrActivate(eye, "play-auto", () => Play.AutoPlayScope == PlayScope.Everything);
            yield return ExpectPage("Running", "XR: Auto Play shows its running screen");
            yield return XrActivate(eye, "play-stop", () => Play.AutoPlayScope == PlayScope.None);
            yield return ExpectPage("Start", "XR: STOP returns to the start screen");
            Check(Phase == RoomGamePhase.Idle, "XR: STOP leaves no queued game");

            yield return XrActivate(eye, "play-custom", () => screen.PlayPageName == "Custom");
            yield return XrActivate(eye, "play-survival", () => screen.PlayPageName == "Survival");
            var maps = Play.PlayMaps(Play.PlaySurvivalMode);
            Require(maps.Count > 6, "XR: the Survival catalog has a second page");
            string FirstTitle() => Face("play-survival-map-0")?.GetComponentInChildren<UnityEngine.UI.Text>(true)?.text;
            Check(FirstTitle() == maps[0].title, "XR: Survival opens on page one");
            EyeShot(eye, "xr-03-survival-page1");
            yield return XrActivate(eye, "play-survival-next", () => FirstTitle() == maps[6].title);
            EyeShot(eye, "xr-04-survival-page2");
            yield return XrActivate(eye, "play-survival-prev", () => FirstTitle() == maps[0].title);
            yield return XrActivate(eye, "play-survival-next", () => FirstTitle() == maps[6].title);
            string pair = $"play:{Play.PlaySurvivalMode}/{maps[6].id}";
            yield return XrActivate(eye, "play-survival-map-0", () => ProfileId == pair && screen.PlayPageName == "Running");
            yield return XrActivate(eye, "play-stop", () => screen.PlayPageName == "Start");
        }

        static IEnumerator XrActivate(Camera eye, string id, Func<bool> acted)
        {
            Focus();
            var face = Face(id);
            var rig = eye.GetComponentInParent<XROrigin>();
            Require(face && Shown(id) && rig && rig.CameraFloorOffsetObject && PhysicalPose != null && PickTarget != null,
                $"XR: {id} has a visible world-space target and a tracked camera");
            var space = rig.CameraFloorOffsetObject.transform;
            var hand = eye.transform.TransformPoint(new Vector3(.18f, -.3f, .3f));
            var target = face.TransformPoint(face.rect.center);
            var rotation = Quaternion.LookRotation(target - hand);
            SimRig.rightTrigger = false;

            // Read the terminal's production pointer, including any offset from the controller pose.
            string aimed = null;
            Ray ray = default;
            for (int attempt = 0; attempt < 4 && aimed != id; attempt++)
            {
                SimRig.right = new Pose(space.InverseTransformPoint(hand), Quaternion.Inverse(space.rotation) * rotation);
                yield return Wait(.1f);
                var arguments = new object[] { eye, false, null, null, space };
                if (!(bool)PhysicalPose.Invoke(null, arguments) || arguments[3] != SimRig.ControllerDevice(false)) continue;
                var pointer = (Pose)arguments[2];
                ray = new Ray(pointer.position, pointer.rotation * Vector3.forward);
                const float reach = 11;
                float range = Physics.Raycast(ray, out var obstruction, reach, 1 << Layers.Surface, QueryTriggerInteraction.Ignore)
                    ? Mathf.Min(reach, obstruction.distance + .05f) : reach;
                var picked = PickTarget.Invoke(screen, new object[] { ray, range });
                aimed = (string)picked?.GetType().GetField("id").GetValue(picked);
                rotation = Quaternion.FromToRotation(ray.direction, (target - ray.origin).normalized) * rotation;
            }
            Require(aimed == id, $"XR: the production pointer reaches {id} (hit={aimed}, ray={ray.origin:F2}/{ray.direction:F2})");
            var select = (InputAction)typeof(MarinaScreen).GetField("select", Any).GetValue(screen);
            var release = typeof(MarinaScreen).GetField("requireRelease", Any);
            var blocked = typeof(MarinaScreen).GetProperty("ModalBlocked", Any);
            var consumed = MenuAimType.GetProperty("InputConsumed", BindingFlags.Public | BindingFlags.Static);
            var tracked = MenuAimType.GetMethod("TryActionPointer", BindingFlags.NonPublic | BindingFlags.Static);
            var controller = SimRig.ControllerDevice(false);
            var rawTrigger = controller.TryGetChildControl<UnityEngine.InputSystem.Controls.AxisControl>("trigger");
            string State()
            {
                var args = new object[] { eye, select, null, null, space };
                return $"raw={rawTrigger?.ReadValue():F2} action={select.phase}, " +
                    $"pressed={select.WasPressedThisFrame()}, device={select.activeControl?.device?.name}, " +
                    $"actionPointer={tracked?.Invoke(null, args)}, menu={lobby.MenuOpen}, " +
                    $"blocked={blocked?.GetValue(screen)}, consumed={consumed?.GetValue(null)}, release={release?.GetValue(screen)}";
            }
            int pressCount = 0;
            void OnSelect(InputAction.CallbackContext context)
            {
                pressCount++;
                if (pressCount <= 2)
                    Note($"INFO XR {id}: select performed by {context.control.device.name} ({context.control.path}); {State()}");
            }
            select.performed += OnSelect;
            try
            {
                Note($"INFO XR {id} before trigger: {State()}, bindings={select.controls.Count}");
                SimRig.rightTrigger = true;
                float holdEnd = Time.realtimeSinceStartup + .18f;
                string last = null;
                int traces = 0;
                do
                {
                    yield return null;
                    string state = State();
                    if (state != last && traces < 6) { Note($"INFO XR {id} while held: {state}"); traces++; }
                    last = state;
                } while (Time.realtimeSinceStartup < holdEnd);
            }
            finally
            {
                SimRig.rightTrigger = false;
                select.performed -= OnSelect;
            }
            float deadline = Time.realtimeSinceStartup + .6f;
            while (!acted() && Time.realtimeSinceStartup < deadline) yield return null;
            Require(acted(), $"XR: simulated controller trigger activates {id} (action edges={pressCount}, {State()})");
        }

        // A capture from the simulated headset's own eye pose and field of view.
        static void EyeShot(Camera eye, string name)
        {
            var go = new GameObject("XR eye capture");
            var camera = go.AddComponent<Camera>();
            camera.enabled = false; camera.clearFlags = CameraClearFlags.Skybox; camera.fieldOfView = Mathf.Clamp(eye.fieldOfView, 60, 100);
            camera.nearClipPlane = .05f; camera.farClipPlane = 600; camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.cullingMask = eye.cullingMask;
            camera.transform.SetPositionAndRotation(eye.transform.position, eye.transform.rotation);
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.allowXRRendering = false;
            Render(camera, Path.Combine(Folder, Stage + "-" + name + ".png"));
            Object.Destroy(go);
        }

        // ---------------------------------------------------------------- layout checks

        static void CheckLargest(string id)
        {
            float Area(RectTransform r) => r.rect.width * r.rect.height * r.lossyScale.x * r.lossyScale.y;
            var target = Face(id);
            var others = screen.GetComponentsInChildren<BoxCollider>(false).Select(c => c.GetComponent<RectTransform>())
                .Where(r => r && r != target && r.gameObject.activeInHierarchy && r.IsChildOf(target.parent.parent)).ToList();
            float area = Area(target), next = others.Count > 0 ? others.Max(Area) : 0;
            float tall = target.rect.height * target.lossyScale.y;
            Check(area > next * 2.5f, $"{id} is the dominant control ({area:F2} m² vs next largest {next:F2} m²)");
            Check(tall >= .5f, $"{id} is {tall:F2} m tall in the world");
        }

        // Same pointer pick the terminal uses, from where players stand in front of the cinema.
        static void CheckReachable(string[] ids)
        {
            var root = lobby.transform;
            var pick = typeof(MarinaScreen).GetMethod("PickTarget", Any);
            Vector3[] eyes = { new(0, MayhemMarina.CinemaFloor + 1.6f, 6.5f), new(-2, MayhemMarina.CinemaFloor + 1.6f, 6.5f),
                new(2, MayhemMarina.CinemaFloor + 1.6f, 6.5f), new(0, MayhemMarina.CinemaFloor + 1.2f, 8.5f) };
            int tried = 0, reached = 0;
            foreach (var id in ids)
            {
                var face = Face(id);
                if (!face || !face.gameObject.activeInHierarchy) { Check(false, id + " is shown"); continue; }
                foreach (var local in eyes)
                {
                    var from = root.TransformPoint(local);
                    var to = face.TransformPoint(face.rect.center);
                    var ray = new Ray(from, (to - from).normalized);
                    float range = 11;
                    if (Physics.Raycast(ray, out var wall, range, 1 << Layers.Surface, QueryTriggerInteraction.Ignore))
                        range = Mathf.Min(range, wall.distance + .05f);
                    var hit = pick.Invoke(screen, new object[] { ray, range });
                    tried++;
                    if ((string)hit?.GetType().GetField("id").GetValue(hit) == id) reached++;
                    else Note($"MISS {id} from {local}");
                }
            }
            Check(tried > 0 && reached == tried, $"Pointer reaches {string.Join(", ", ids)} from every standing spot ({reached}/{tried})");
        }
    }
}
