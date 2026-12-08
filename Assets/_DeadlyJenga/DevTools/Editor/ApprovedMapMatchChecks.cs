using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using DeadlyJenga.World.Hazards;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static partial class ApprovedMapMatchChecks
    {
        const string Key = "ApprovedMapMatchChecks";
        static string Report => ProjectPath.Report("ApprovedMapMatchChecks.report.txt");
        static readonly string[] CompetitiveModes =
            { "survival", "hill", "blockcontrol", "ctf", "infection", "teamtickets", "mystery", "ninja" };
        static int failures;
        static string context;

        static ApprovedMapMatchChecks() => EditorApplication.playModeStateChanged += OnState;

        public static void RunMarinaLiveViews() => Start(
            "castle::marina", "block-spires::marina", "tidal-circuit::marina", "fossil-basin::marina",
            "mode-tycoon::marina", "mode-walled-castle::marina", "mode-twin-caldera::marina",
            "mode-gingerbread-kingdom::marina", "mode-shrine-city::marina");

        public static void RunMixedDisastersRagnarok() => Start("mode-twin-caldera::mixed-low");
        public static void RunMixedDisastersIceCastle() => Start("mode-needlefrost-keep::mixed-low");
        public static void RunDeathDeformationParity() => Start("castle:demo:death-deformation");
        public static void RunDeathDeformationAndIceCastle() =>
            Start("castle:demo:death-deformation", "mode-needlefrost-keep::mixed-low");
        public static void RunMixedDisastersCircuitLow() => Start("tidal-circuit::mixed-low");
        public static void RunMixedDisastersCircuitHigh() => Start("tidal-circuit::mixed-high");
        public static void RunMixedDisastersCircuitTiers() =>
            Start("tidal-circuit::mixed-low", "tidal-circuit::mixed-high");
        public static void RunMixedDisastersWalledReference() => Start("mode-walled-castle::mixed-low");
        public static void RunMixedDisastersWalledRubbleSolver() => Start("mode-walled-castle::mixed-walled-rubble");
        public static void RunBlockCharSurfaces() =>
            Start(PlayApprovedMaps.Ids.Select(id => id + "::char-surfaces").ToArray());

        public static void RunStructures() => Start("castle", "block-spires", "tidal-circuit");
        public static void RunPileupTraversal() => Start("block-spires::move");
        public static void RunTraversalFollowups() => Start("tidal-circuit::move", "mode-twin-caldera::move", "mode-gingerbread-kingdom::move");
        public static void RunIslands() => Start("fossil-basin", "mode-tycoon", "mode-walled-castle");
        public static void RunExtinctionSurvivalSchedule() => Start(
            "fossil-basin:survival:extinction-schedule", "fossil-basin:survival:extinction-restart");
        const int ExtinctionLongRoundSeconds = 146, ExtinctionRestartRoundSeconds = 24;
        public static void RunApprovedMapScores() => Start("block-spires::score", "tidal-circuit::score", "castle::score", "mode-walled-castle::score");
        public static void RunCastleCargoScores() => Start("mode-walled-castle::score", "castle::score");
        public static void RunWalledCastle() => Start("mode-walled-castle");
        public static void RunWalledCastleHazards() => Start("mode-walled-castle::hazards");
        public static void RunCastleArrivalAndRespawn() => Start("mode-walled-castle::arrival");
        public static void RunCastleCrateRendering() => Start("mode-walled-castle::crate-rendering");
        public static void RunCastleSettlingProfile() => Start("mode-walled-castle::settling-profile");
        public static void RunCastleCcdContrast() => Start("mode-walled-castle::arrival", "mode-walled-castle::discrete");
        public static void RunNewMaps() => Start("mode-twin-caldera", "mode-gingerbread-kingdom", "mode-shrine-city");
        public static void RunModeExamples() => Start("mode-twin-caldera:survival", "mode-shrine-city:survival", "mode-shrine-city:hill");
        public static void RunDenseMapProfiles() => Start("mode-shrine-city:survival:profile", "mode-walled-castle::arrival");
        public static void RunBushidoProxyGroupingContrast() => Start("mode-shrine-city::proxy-grouping");
        public static void RunBushidoRemainingProxyGroupingContrast() => Start("mode-shrine-city::remaining-proxy-grouping");
        public static void RunBushidoTraversal() => Start("mode-shrine-city::move");
        public static void RunBushidoManagedProfile() => Start("mode-shrine-city::managed-profile");
        public static void RunBushidoPoseProfile() => Start("mode-shrine-city::pose-profile");
        public static void RunBushidoSolverContrast() => Start("mode-shrine-city::solver-contrast");
        public static void RunBushidoTraversalProfile() =>
            Start("mode-shrine-city:survival:profile", "mode-shrine-city:hill", "mode-shrine-city::move");
        public static void RunFinalGaps() => Start("mode-gingerbread-kingdom::move", "mode-walled-castle::hazards");
        public static void RunPileupMaterialHazards() => Start("block-spires::material-hazards");
        public static void RunPowerOutageLifecycle() =>
            Start("castle::power-outage-look", "mode-sphinx-junction::power-outage-look");
        public static void RunWaterparkWaveContacts() => Start("mode-tycoon::wave-1", "mode-tycoon::wave-2");
        // Ice Castle Play Approved review: developer demo and public Disaster Survival.
        public static void RunNeedlefrost() => Start("mode-needlefrost-keep", "mode-needlefrost-keep:survival");
        // Q04: how much of each approved map the structural disasters break up (Cargo is the reference).
        public static void RunDisasterCollapse() => Start(CollapseMaps.Select(id => id + "::collapse").ToArray());
        public static void RunDisasterCollapseA() => Start(CollapseMaps.Skip(1).Take(4).Select(id => id + "::collapse").ToArray());
        public static void RunDisasterCollapseB() => Start(new[] { "fossil-basin" }.Concat(CollapseMaps.Skip(5)).Select(id => id + "::collapse").ToArray());
        public static void RunDisasterCollapseCheck() => Start(TunedCollapseMaps.Select(id => id + "::collapse-check").ToArray());
        // Q04 crumble: held-block maps (Block Spires, Waterpark) against Cargo, one disaster each at force x1.
        public static void RunCrumbleCheck() => Start("castle::collapse-check", "block-spires::collapse-check", "mode-tycoon::collapse-check",
            "mode-twin-caldera::collapse-check");
        // Ragnarok held stones (Q96), with Cargo as the reference.
        public static void RunRagnarokCrumbleCheck() => Start("castle::collapse-check", "mode-twin-caldera::collapse-check");
        // One editor run for both Q96 and Q90.
        public static void RunRagnarokAndIceCastle() => Start("castle::collapse-check", "mode-twin-caldera::collapse-check",
            "mode-needlefrost-keep", "mode-needlefrost-keep:survival");
        public static void RunLiveBossPreparationGuard() => Start("mode-sphinx-junction:survival:boss-preparation");
        public static void RunEgyptianCowboyBotRoaming() => RunPublicBotRoaming("mode-sphinx-junction");
        public static void RunIceCastleSurvivalBotRoaming() => Start("mode-needlefrost-keep:survival:bot-roaming");
        public static void RunIceCastleBotRoaming() => RunPublicBotRoaming("mode-needlefrost-keep");
        public static void RunWaterparkSurvivalBotRoaming()
        {
            BotObjectiveContractChecks.Run();
            if (!BotObjectiveContractChecks.LastPassed)
                throw new InvalidOperationException("Bot objective contracts failed.");
            Start("mode-tycoon:survival:bot-roaming");
        }
        public static void RunWaterparkBotRoaming() => RunPublicBotRoaming("mode-tycoon");

        static void RunPublicBotRoaming(string map) =>
            Start($"{map}:teamtickets:bot-roaming", $"{map}:vip:bot-roaming", $"{map}:survival:bot-roaming");

        public static void RunEgyptianCowboy() => Start("mode-sphinx-junction", "mode-sphinx-junction:survival");

        public static void RunCompetitiveCargo1() => StartCompetitive("castle", 0);
        public static void RunCompetitiveCargo2() => StartCompetitive("castle", 4);
        public static void RunCargoHillFooting() => Start("castle:hill:hill-footing");
        public static void RunWalledCastleHillFooting() => Start("mode-walled-castle:hill:hill-footing");
        public static void RunPileupAndCircuitHillFooting() =>
            Start("block-spires:hill:hill-footing", "tidal-circuit:hill:hill-footing");
        public static void RunCompetitivePileup1() => StartCompetitive("block-spires", 0);
        public static void RunCompetitivePileup2() => StartCompetitive("block-spires", 4);
        public static void RunCompetitiveCircuit1() => StartCompetitive("tidal-circuit", 0);
        public static void RunCompetitiveCircuit2() => StartCompetitive("tidal-circuit", 4);
        public static void RunCircuitFlagCapture() => Start("tidal-circuit:ctf:flag-capture");
        public static void RunCircuitShadowLantern() => Start("tidal-circuit:ninja:lantern-score");
        public static void RunCompetitiveWaterpark1() => StartCompetitive("mode-tycoon", 0);
        public static void RunCompetitiveWaterpark2() => StartCompetitive("mode-tycoon", 4);
        public static void RunCompetitiveCastle1() => StartCompetitive("mode-walled-castle", 0);
        public static void RunCompetitiveCastle2() => StartCompetitive("mode-walled-castle", 4);
        public static void RunWalledCastleSurvivalFinish() => Start("mode-walled-castle:survival:survival-finish");
        public static void RunCompetitiveGingerbread1() => StartCompetitive("mode-gingerbread-kingdom", 0);
        public static void RunCompetitiveGingerbread2() => StartCompetitive("mode-gingerbread-kingdom", 4);

        static void StartCompetitive(string mapId, int offset) =>
            Start(CompetitiveModes.Skip(offset).Take(4).Select(mode => mapId + ":" + mode).ToArray());

        static void Start(params string[] maps)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !ValidationRunGate.TryAcquire(Key))
                throw new InvalidOperationException("The Play Mode validation editor is busy.");
            File.WriteAllText(Report, "Desktop Play Mode. Normal local lobby launch and return. Scripted desktop traversal.\n");
            SessionState.SetString(Key + "Maps", string.Join(",", maps));
            SessionState.SetInt(Key + "Exit", 1);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failures = 0;
                context = "startup";
                Application.logMessageReceived += CaptureError;
                var driver = new GameObject("Approved map match checks");
                Object.DontDestroyOnLoad(driver);
                driver.AddComponent<ApprovedMapMatchDriver>().StartCoroutine(RunMaps());
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            Application.logMessageReceived -= CaptureError;
            SessionState.SetBool(Key, false);
            ValidationRunGate.Release(Key);
            int code = SessionState.GetInt(Key + "Exit", 1);
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
            }
            else if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void CaptureError(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                Check(false, message + "\n" + stack);
        }

        static bool Check(bool pass, string detail)
        {
            if (!pass) failures++;
            File.AppendAllText(Report, $"{(pass ? "PASS" : "FAIL")} [{context}] {detail}\n");
            return pass;
        }

        static void Note(string detail) => File.AppendAllText(Report, $"INFO [{context}] {detail}\n");

        static IEnumerator RunMaps()
        {
            Application.runInBackground = true;
            foreach (var scenario in SessionState.GetString(Key + "Maps", "").Split(','))
            {
                context = scenario;
                var parts = scenario.Split(':');
                var coroutines = new Stack<IEnumerator>();
                var mode = parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null;
                var scope = parts.Length > 2 ? parts[2] : null;
                coroutines.Push(Match(parts[0], mode, scope));
                while (coroutines.Count > 0)
                {
                    object step;
                    try
                    {
                        var sequence = coroutines.Peek();
                        if (!sequence.MoveNext()) { coroutines.Pop(); continue; }
                        step = sequence.Current;
                    }
                    catch (Exception e)
                    {
                        Check(false, e.ToString());
                        while (coroutines.Count > 0)
                            (coroutines.Pop() as IDisposable)?.Dispose();
                        break;
                    }
                    if (step is IEnumerator child) coroutines.Push(child);
                    else yield return step;
                }
            }
            Note($"COMPLETE failures={failures}");
            Debug.Log($"Approved-map desktop checks finished with {failures} failures. Detailed report: {Report}");
            SessionState.SetInt(Key + "Exit", failures == 0 ? 0 : 2);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Match(string mapId, string mode, string scope)
        {
            float deadline = Time.realtimeSinceStartup + 40;
            IslandLobby lobby = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                lobby = IslandLobby.Current;
                if (lobby && lobby.Player != null && lobby.Room && lobby.Room.Catalog) break;
                yield return null;
            }
            if (!Check(lobby && lobby.Room && lobby.Room.Catalog, "Lobby match setup available")) yield break;

            var room = lobby.Room;
            var catalog = room.Catalog;
            int mapIndex = Array.FindIndex(catalog.maps, map => map.id == mapId);
            if (!Check(mapIndex >= 0, "map present in lobby catalog")) yield break;
            var map = catalog.maps[mapIndex];
            var supported = catalog.modes.Where(mode => mode.available && map.SupportsMode(mode.id)).ToArray();
            Note("supported modes: " + string.Join(", ", supported.Select(mode => mode.id)));
            bool mixedPerf = scope is "mixed-low" or "mixed-high" or "mixed-walled-rubble" or "mixed-render"
                or ExtinctionSolverBaseline or ExtinctionSolverDetached;
            var selected = mixedPerf
                ? supported.FirstOrDefault(item => item.id == "demo")
                : mode == null
                    ? supported.FirstOrDefault(item => item.id == map.recommendedMode) ?? supported.FirstOrDefault()
                    : supported.FirstOrDefault(item => item.id == mode);
            if (!Check(selected != null, "catalog has a playable mode")) yield break;
            bool botRoaming = scope == "bot-roaming";
            if (botRoaming && !Check(PlayMenuRules.Offers(map, selected), "map/mode is offered in public Play"))
                yield break;
            int modeIndex = Array.IndexOf(catalog.modes, selected);
            context = mapId + "/" + selected.id;

            room.SelectMode(modeIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while (room.ModeIndex != modeIndex && Time.realtimeSinceStartup < deadline) yield return null;
            room.SelectMap(mapIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while ((room.MapIndex != mapIndex || room.ModeIndex != modeIndex || !room.CanLaunch) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            if (!Check(room.MapIndex == mapIndex && room.ModeIndex == modeIndex && room.CanLaunch,
                "selected map and mode can launch from lobby")) yield break;

            bool extinctionSchedule = scope == "extinction-schedule" || scope == "extinction-restart";
            bool scheduledSurvival = scope is ScheduledSurvival or CustomCadenceSurvival;
            var setup = room.Setup;
            setup.population = selected.id == "demo" || scope == "lantern-score" || scope == "perf" ||
                scheduledSurvival || extinctionSchedule ? 1 : 3;
            setup.hands = 0;
            setup.rules.healthEnabled = true;
            setup.rules.countdownSeconds = 0;
            setup.rules.automaticDisasters = false;
            if (mode != null)
            {
                setup.rules.roundSeconds = mode == "survival" ? 30 : 12;
                setup.rules.victorySeconds = 2;
                setup.rules.automaticDisasters = mode == "survival";
                if (scheduledSurvival)
                {
                    setup.rules.roundSeconds = ScheduledRoundSeconds;
                    // Prevent a solo loss from ending the two-slot timing observation early.
                    setup.rules.deathEnabled = false;
                }
                if (extinctionSchedule)
                    setup.rules.roundSeconds = scope == "extinction-restart" ? ExtinctionRestartRoundSeconds : ExtinctionLongRoundSeconds;
                if (scope == "flag-capture")
                {
                    setup.rules.roundSeconds = 45;
                    setup.rules.flagTarget = 1;
                    setup.rules.flagWinByTwo = false;
                }
                if (scope == "lantern-score")
                {
                    setup.rules.roundSeconds = 35;
                    setup.rules.lanternTarget = 3;
                }
            }
            if (scope == "boss-preparation")
            {
                setup.population = 1;
                setup.rules.roundSeconds = 120;
                setup.rules.deathEnabled = false;
            }
            if (botRoaming)
            {
                setup.population = 9;
                setup.rules.roundSeconds = 100;
                setup.rules.automaticDisasters = true;
            }
            using var cadenceTrial = scope == CustomCadenceSurvival ? new CadenceTrial(mapId) : null;
            room.ConfigureSetup(setup);
            yield return null;
            room.Launch();

            CastlePlaySession session = null;
            deadline = Time.realtimeSinceStartup + 80;
            while (Time.realtimeSinceStartup < deadline)
            {
                session = Services.Session as CastlePlaySession;
                if (session && session.Modes && session.Survivor() && Services.World?.Blocks?.Count > 0 &&
                    session.Modes.Frame?.phase == RoundPhase.Playing) break;
                yield return null;
            }
            if (!Check(session && session.Modes && session.Survivor() && Services.World?.Blocks?.Count > 0 &&
                       session.Modes.Frame?.phase == RoundPhase.Playing && MatchSetup.MapId == mapId,
                       "active Game session has the selected world, blocks, survivor, and playing round")) yield break;

            session.SetMenu(false);
            if (session.Social != null) session.Social.VoiceEnabled = false;
            if (scope == "boss-preparation")
            {
                yield return CheckLiveBossPreparationGuard(session);
                yield return ReturnFromMatch(session);
                yield break;
            }
            if (botRoaming)
            {
                yield return CheckPublicBotRoaming(session, mode, 72f, Check, Note);
                yield return ReturnFromMatch(session);
                yield break;
            }
            if (extinctionSchedule)
            {
                yield return CheckExtinctionSurvival(session, scope == "extinction-restart");
                yield return ReturnFromMatch(session);
                yield break;
            }
            if (scope is SingleHazardPerf or PacedQuakePerf or SolverQuakePerf)
            {
                yield return CheckSingleHazardPerf(session, mapId, scope);
                yield return ReturnFromMatch(session);
                yield break;
            }
            if (scheduledSurvival)
            {
                yield return CheckScheduledSurvival(session, mapId, scope == CustomCadenceSurvival);
                yield return ReturnFromMatch(session);
                yield break;
            }
            var world = Services.World;
            var player = session.Survivor();
            var bounds = world.PlayableBounds;
            Check(bounds.size.x > 0 && bounds.size.y > 0 && bounds.size.z > 0 &&
                float.IsFinite(bounds.size.sqrMagnitude) && float.IsFinite(bounds.center.sqrMagnitude),
                $"disaster bounds {bounds}");
            var initialSpawn = player.FootPosition;
            var arrival = session.GetComponent<PlayerSpawnArrival>();
            float arrivalWallStart = Time.realtimeSinceStartup, arrivalGameStart = Time.time;
            int arrivalFrame = Time.frameCount;
            deadline = arrivalWallStart + 90;
            yield return null;
            while (player.Alive && ((arrival && arrival.Active) || !player.Grounded || !player.StandingSurface) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Check(player.Alive && player.Grounded && player.StandingSurface && (!arrival || !arrival.Active),
                $"initial survivor spawn found footing: {initialSpawn} to {player.FootPosition}, " +
                $"surface={player.StandingSurface}, frames={Time.frameCount - arrivalFrame}, " +
                $"game={Time.time - arrivalGameStart:F2}s wall={Time.realtimeSinceStartup - arrivalWallStart:F2}s");

            if (scope == "death-deformation")
            {
                Check(session.Modes.Rules.mode == MatchModeRuntime.ParseMode("demo"), "demo rules reached the live match");
                yield return MeltControlChecks.Play(session, (pass, message) => Check(pass, message));
                yield return ReturnFromMatch(session);
                yield break;
            }

            if (mode != null)
            {
                Check(session.Modes.Rules.mode == MatchModeRuntime.ParseMode(mode), "mode rules reached the live match");
                if (scope == "profile")
                {
                    yield return DenseWavePerformance.SampleTimings(Report, "bushido-survival-editor", 12, world.Blocks);
                    Note($"Profile complete at elapsed={session.Modes.Frame.elapsed:F2}s, bodies={world.Blocks.Count}");
                    var proxyGroups = Object.FindObjectsByType<CastleSurfaceGroup>(FindObjectsSortMode.None);
                    float widest = 0;
                    foreach (var group in proxyGroups)
                    {
                        var root = group.transform;
                        if (root.childCount == 0) continue;
                        var spread = new Bounds(root.GetChild(0).position, Vector3.zero);
                        for (int child = 1; child < root.childCount; child++)
                            spread.Encapsulate(root.GetChild(child).position);
                        widest = Mathf.Max(widest, spread.size.magnitude);
                    }
                    Note($"Traversal proxy groups={proxyGroups.Length}, widest member-position span={widest:F2}m");
                    if (world is ITraversalCollisionWorld traversal && traversal.UsesOriginalColliders)
                    {
                        var shapes = world.Blocks.Where(body => body && !body.isKinematic)
                            .Select(body => body.GetComponentsInChildren<BoxCollider>())
                            .FirstOrDefault(colliders => colliders.Length > 1);
                        Check(proxyGroups.Length == 0, "Bushido no longer keeps separate moving traversal proxies");
                        Check(shapes != null && shapes.All(shape =>
                            Climbables.TryGet(shape, out var owner) && owner.Body == shape.attachedRigidbody &&
                            HitAbilities.Get<IPushable>(shape) != null),
                            "Original root and compound child shapes resolve the same dynamic climb and impact owner");
                    }
                }
                if (scope == "hill-footing")
                    yield return CheckHillFooting(session.Modes, player, bounds);
                else if (scope == "flag-capture")
                    yield return CheckFlagCapture(session.Modes, player, world);
                else if (scope == "lantern-score")
                    yield return CheckShadowLanternScore(session.Modes, player, world);
                else if (mode == "hill")
                    CheckHillSupport(session.Modes.Frame.hill, session.Modes.Rules.hillRadius, bounds, out _);
                bool warned = false, triggered = false;
                float modeStarted = Time.realtimeSinceStartup;
                float victoryStarted = -1;
                deadline = modeStarted + 90;
                while (session.Modes.Frame.phase != RoundPhase.Results && Time.realtimeSinceStartup < deadline)
                {
                    if (scope == "survival-finish" && victoryStarted < 0 &&
                        session.Modes.Frame.phase == RoundPhase.Victory)
                    {
                        victoryStarted = Time.realtimeSinceStartup;
                        Note($"Victory reached after {victoryStarted - modeStarted:F1}s wall time");
                        // Keep the bound for reaching Victory, then time Results separately.
                        deadline = victoryStarted + 25;
                    }
                    warned |= !string.IsNullOrEmpty(session.Modes.Frame.disasterWarning);
                    if (!triggered && warned)
                        triggered = DisasterStates.Active.Count > 0 || Tracked.Waves.Count > 0 ||
                            session.GetComponentsInChildren<MonoBehaviour>().OfType<IHazard>().Any(hazard => hazard.Active);
                    yield return null;
                }
                var result = session.Modes.Frame;
                if (scope == "survival-finish" && victoryStarted >= 0)
                    Note($"Victory to {result.phase} took {Time.realtimeSinceStartup - victoryStarted:F1}s wall time");
                if (mode == "survival")
                    Check(warned && triggered, "a scheduled Survival disaster displayed its warning and activated");
                Check(result.phase == RoundPhase.Results,
                    $"live round reached {result.phase}, elapsed={result.elapsed:F1}s and winner={result.winner}");
                var report = session.Modes.LatestReport;
                Check(!string.IsNullOrWhiteSpace(result.winner) && report != null &&
                    !string.IsNullOrWhiteSpace(report.Title) && report.Rows.Count > 0,
                    "live results have a winner or draw and a populated match report");
            }
            else if (scope == "solver-contrast")
                yield return CompareBushidoSolver(world as CastleGenerator, player);
            else if (scope == "crate-rendering")
                yield return CheckCrateRendering(session, world);
            else if (scope == "proxy-grouping" || scope == "remaining-proxy-grouping")
                yield return CompareBushidoProxyGrouping(world, player, scope == "remaining-proxy-grouping");
            else if (scope == "pose-profile")
                yield return SampleBushidoTraversalPoses(world);
            else if (scope == "managed-profile")
            {
                yield return DenseWavePerformance.SampleTimings(Report, "bushido-grounded-match", 12, world.Blocks);
                yield return DenseWavePerformance.ProfileTop(20, Note);
            }
            else if (scope == "settling-profile")
            {
                float groundedAt = Time.time;
                yield return DenseWavePerformance.SampleTimings(Report, "castle-after-arrival", 8, world.Blocks);
                float deadlineAfterArrival = Time.realtimeSinceStartup + 180;
                while (Time.time - groundedAt < 22 && Time.realtimeSinceStartup < deadlineAfterArrival) yield return null;
                float settledSeconds = Time.time - groundedAt;
                if (Check(settledSeconds >= 22, $"Castle simulated {settledSeconds:F1}s after grounded arrival before the late sample"))
                {
                    yield return DenseWavePerformance.SampleTimings(Report, "castle-after-settling", 8, world.Blocks);
                    yield return DenseWavePerformance.ProfileTop(20, Note);
                }
                yield return CheckWaterRespawn(world, player);
            }
            else if (scope == "arrival" || scope == "discrete")
            {
                Note($"intact bodies={world.Blocks.Count}, maximumDeltaTime={Time.maximumDeltaTime:F3}, " +
                    $"fixedDeltaTime={Time.fixedDeltaTime:F3}, timeScale={Time.timeScale:F2}");
                if (scope == "discrete")
                    yield return SampleCastleWithoutCcd(world);
                else
                    yield return DenseWavePerformance.SampleTimings(Report, "castle-intact-editor", 12, world.Blocks);
                yield return CheckWaterRespawn(world, player);
            }
            else if (scope == "wave-1" || scope == "wave-2")
                yield return CheckWaterparkWave(session, world, player);
            else if (scope == "score")
            {
                string clipName = mapId switch
                {
                    "block-spires" => "PressureLock",
                    "tidal-circuit" => "Breakwater",
                    "castle" => "DocksideMachinery",
                    "mode-walled-castle" => "MinstrelOnTheWall",
                    _ => throw new ArgumentException($"No expected score for {mapId}")
                };
                var engine = DeadlyJenga.CandyAudio.CandyAudioEngine.Instance;
                AudioSource source = null;
                deadline = Time.realtimeSinceStartup + 12;
                while (engine && Time.realtimeSinceStartup < deadline)
                {
                    source = engine.GetComponentsInChildren<AudioSource>().FirstOrDefault(s =>
                        s.clip && s.clip.name == clipName && s.isPlaying && s.volume > 0);
                    if (source) break;
                    yield return null;
                }
                if (Check(source && source.loop && source.spatialBlend == 0, $"playing local score {clipName} on a looping source"))
                {
                    int firstSample = source.timeSamples;
                    yield return new WaitForSecondsRealtime(.35f);
                    Check(source.isPlaying && source.timeSamples > firstSample, "score playback cursor advances");
                }
            }
            else if (scope == "quest-perf")
                yield return MeasureQuestPerf(session, mapId, player.ViewCamera, player.FootPosition);
            else if (scope == "marina")
                yield return CheckMarinaViews(session);
            else if (scope == "marina-table")
                yield return CheckMarinaTable(session, mapId);
            else if (scope == "marina-audio")
            {
                yield return CheckMarinaLiveAudio(session);
                yield break;
            }
            else if (scope == "perf")
                yield return MeasureDisasterPerf(session, mapId);
            else if (scope == "mixed-walled-rubble")
                yield return MeasureWalledRubbleSolver(session, mapId, world, player.ViewCamera);
            else if (scope == "mixed-render")
                yield return MeasureRenderedMixedDisasterPerf(session, mapId);
            else if (scope is ExtinctionSolverBaseline or ExtinctionSolverDetached)
                yield return MeasureExtinctionSolverContrast(session, mapId, scope == ExtinctionSolverDetached);
            else if (mixedPerf)
                yield return MeasureMixedDisasterPerf(session, mapId,
                    scope == "mixed-high" ? MapDisasterTier.High : MapDisasterTier.Low);
            else if (scope == "ragnarok-districts")
                yield return MeasureRagnarokDistricts(session);
            else if (scope == "collapse" || scope == "collapse-check")
                yield return MeasureCollapse(session, mapId, scope == "collapse" ? new[] { 1f, 2f } : new[] { 1f }, scope == "collapse-check");
            else if (scope == "power-outage-look")
                yield return CheckPowerOutageLifecycle(session);
            else if (scope == "char-surfaces")
                yield return CheckBlockCharSurfaces(session, mapId, world);
            else if (scope == "hazards" || scope == "material-hazards")
            {
                var pending = scope == "material-hazards"
                    ? new[] { "Fire", "PowerOutage" }
                    : new[] { "AcidRain", "Fire", "AntiGravity", "Kraken", "PowerOutage", "Vampire" };
                var hazards = DemoDisasters.Prefabs.Where(prefab => pending.Contains(prefab.name)).ToArray();
                Check(hazards.Length == pending.Length, "requested hazard entries are available");
                foreach (var prefab in hazards)
                    yield return ExerciseHazard(session, world, player, prefab);
            }
            else
                yield return GameplayChecks(session, selected.id, world, player, scope == "move");

            yield return ReturnFromMatch(session);
        }

        static IEnumerator ReturnFromMatch(CastlePlaySession session)
        {
            session.Modes.ReturnToLobby();
            float deadline = Time.realtimeSinceStartup + 45;
            while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(IslandLobby.Current && Services.Session is IslandLobby, "match returns through the real lobby flow");
        }

        static IEnumerator CheckLiveBossPreparationGuard(CastlePlaySession session)
        {
            const string bossId = "Khetri Skyfall";
            var bossPrefab = DemoDisasters.Prefabs.FirstOrDefault(prefab => prefab && prefab.name == bossId);
            if (!Check(bossPrefab && bossPrefab.GetComponent<MapCreatureBoss>() &&
                       bossPrefab.GetComponent<IScheduledHazardPreparation>() == null,
                       "Egyptian Cowboy uses the live Khetri encounter")) yield break;

            const System.Reflection.BindingFlags fields =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var schedule = (AutomaticDisasterSchedule)typeof(MatchModeRuntime)
                .GetField("automaticSchedule", fields)?.GetValue(session.Modes);
            var preloadedField = typeof(MatchModeRuntime).GetField("preloadedHazard", fields);
            if (!Check(schedule != null && preloadedField != null, "inspect the running automatic schedule")) yield break;
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!schedule.Started && Time.realtimeSinceStartup < deadline) yield return null;
            if (!Check(schedule.Started, "host started the automatic schedule")) yield break;

            // Fix the order for this regression while leaving preparation and the encounter live.
            const int seed = 14331;
            var entry = new AutomaticDisasterSchedule.Entry
            {
                id = "MeteorShower", seed = seed, earliest = 0f, authored = true
            };
            schedule.Reset(seed, new[] { entry }, 95f);
            deadline = Time.realtimeSinceStartup + 30f;
            while (entry.payload == null && Time.realtimeSinceStartup < deadline) yield return null;
            var before = preloadedField.GetValue(session.Modes) as GameObject;
            if (!Check(entry.payload != null && before && !before.activeSelf,
                       "real meteor payload and inactive instance staged before the boss")) yield break;

            var values = DemoDisasters.Parameters(bossPrefab).Select(item => item.initial).ToArray();
            if (!Check(DemoDisasters.ExecuteForMode(session, bossId, values), "the normal Khetri encounter starts"))
                yield break;
            var boss = session.GetComponentsInChildren<MapCreatureBoss>().FirstOrDefault(item => item.Active);
            if (!Check(boss && entry.payload == null && preloadedField.GetValue(session.Modes) == null,
                       "Khetri invalidates the staged meteor immediately")) yield break;

            var origin = boss.Capture().center;
            bool held = true;
            float liveUntil = Time.time + 5f;
            deadline = Time.realtimeSinceStartup + 25f;
            while (boss && boss.Active && Time.time < liveUntil && Time.realtimeSinceStartup < deadline)
            {
                held &= entry.payload == null && preloadedField.GetValue(session.Modes) == null;
                yield return null;
            }
            Check(held && boss && boss.Active && Vector3.Distance(origin, boss.Capture().center) > 1f,
                "live Khetri moves without any new meteor preparation");
            if (!boss || !boss.Active) yield break;
            boss.End();

            bool quiet = true;
            float quietUntil = Time.time + 2.8f;
            deadline = Time.realtimeSinceStartup + 15f;
            while (Time.time < quietUntil && Time.realtimeSinceStartup < deadline)
            {
                quiet &= entry.payload == null && preloadedField.GetValue(session.Modes) == null;
                yield return null;
            }
            Check(quiet && Time.time >= quietUntil, "preparation stays blocked while the structure settles");
            deadline = Time.realtimeSinceStartup + 60f;
            while (entry.payload == null && Time.realtimeSinceStartup < deadline) yield return null;
            var after = preloadedField.GetValue(session.Modes) as GameObject;
            Check(entry.payload != null && after && !after.activeSelf && after != before &&
                  ReferenceEquals(entry, schedule.Head) && entry.seed == seed,
                "same seeded entry prepares a fresh inactive instance after settlement");
        }

        sealed class BotTravelSample
        {
            public Vector2 last;
            public float distance;
            public float idle;
            public float longestIdle;
            public bool present;
            public readonly HashSet<Vector2Int> areas = new();
        }

        internal static IEnumerator CheckPublicBotRoaming(CastlePlaySession session, string mode, float duration,
            Func<bool, string, bool> check, Action<string> note)
        {
            check(session.Modes.Rules.mode == MatchModeRuntime.ParseMode(mode), "live match uses requested rules");
            var bounds = Services.World.PlayableBounds;
            float cellWidth = Mathf.Max(8f, Mathf.Max(bounds.size.x, bounds.size.z) / 6f);
            var samples = new Dictionary<int, BotTravelSample>();
            var hazards = new HashSet<string>();
            var frameTimes = new List<float>();
            float start = Time.time;
            float untilWall = Time.realtimeSinceStartup + 175f;
            float sampleAfter = start + 4f;
            int peakAlive = 0;

            while (session && session.Modes.Frame.phase == RoundPhase.Playing &&
                   Time.time - start < duration && Time.realtimeSinceStartup < untilWall)
            {
                frameTimes.Add(Time.unscaledDeltaTime * 1000f);
                if (Time.time >= sampleAfter)
                {
                    sampleAfter = Time.time + 1f;
                    foreach (var hazard in session.GetComponentsInChildren<MonoBehaviour>())
                        if (hazard is IHazard active && active.Active && active.Type)
                            hazards.Add(active.Type.name);
                    int alive = 0;
                    var seen = new HashSet<int>();
                    foreach (var bot in session.SurvivorBots.Members)
                    {
                        if (!bot) continue;
                        alive++;
                        int id = bot.GetInstanceID();
                        seen.Add(id);
                        if (!samples.TryGetValue(id, out var sample))
                            samples.Add(id, sample = new BotTravelSample());
                        Vector3 position = bot.transform.position;
                        var planar = new Vector2(position.x, position.z);
                        if (sample.present)
                        {
                            float step = Vector2.Distance(sample.last, planar);
                            if (step <= 16f) sample.distance += step;
                            sample.idle = step < .35f ? sample.idle + 1f : 0;
                            sample.longestIdle = Mathf.Max(sample.longestIdle, sample.idle);
                        }
                        sample.last = planar;
                        sample.present = true;
                        if (position.x >= bounds.min.x && position.x <= bounds.max.x &&
                            position.z >= bounds.min.z && position.z <= bounds.max.z)
                            sample.areas.Add(new Vector2Int(Mathf.FloorToInt((position.x - bounds.min.x) / cellWidth),
                                Mathf.FloorToInt((position.z - bounds.min.z) / cellWidth)));
                    }
                    foreach (var item in samples)
                    {
                        if (seen.Contains(item.Key)) continue;
                        item.Value.present = false;
                        item.Value.idle = 0;
                    }
                    peakAlive = Mathf.Max(peakAlive, alive);
                }
                yield return null;
            }

            int moving = samples.Values.Count(sample => sample.distance >= 8f);
            int crossing = samples.Values.Count(sample => sample.distance >= 8f && sample.areas.Count >= 2);
            int areas = samples.Values.SelectMany(sample => sample.areas).Distinct().Count();
            check(peakAlive >= 6 && Time.time - start >= 28f,
                $"representative live roster and duration: peak={peakAlive}, game seconds={Time.time - start:F1}");
            check(moving >= Mathf.CeilToInt(peakAlive * .75f) && crossing >= Mathf.CeilToInt(peakAlive * .5f) && areas >= 3,
                $"bot coverage: moving={moving}, crossing={crossing}, visited grid cells={areas} at {cellWidth:F1} m");
            foreach (var sample in samples.Values.OrderBy(sample => sample.distance))
                note($"bot path={sample.distance:F1} m, cells={sample.areas.Count}, longest stationary sample={sample.longestIdle:F1} s");
            if (mode == "survival")
                check(hazards.Count > 0, $"automatic Disaster Survival hazard starts: {string.Join(", ", hazards)}");
            else
                note($"automatic hazards seen during PvP: {string.Join(", ", hazards)}");
            frameTimes.Sort();
            if (frameTimes.Count > 0)
                note($"editor frames={frameTimes.Count}, p95={frameTimes[(int)((frameTimes.Count - 1) * .95f)]:F1} ms, " +
                    $"p99={frameTimes[(int)((frameTimes.Count - 1) * .99f)]:F1} ms, peak={frameTimes[^1]:F1} ms");
        }

        static IEnumerator CheckExtinctionSurvival(CastlePlaySession session, bool restart)
        {
            var runtime = session.Modes;
            if (!Check(session.HasWorldAuthority && runtime.Rules.mode == GameModeKind.Survival &&
                       runtime.Rules.automaticDisasters && runtime.Frame.elapsed < 5,
                       "normal local-authority Survival starts with real match clock and automatic disasters")) yield break;

            var starts = new List<(string hazard, float elapsed)>();
            int activeMeteors = 0, activeHazards = 0;
            IHazard meteor = null;
            bool continuous = true, roundEnded = false, activeAtRoundEnd = false, activeBeyondNaturalExpiry = false;
            bool MeteorActive() => activeMeteors == 1 && meteor is Component instance && instance && meteor.Active;
            void OnStart(HazardType hazard, Vector3 _)
            {
                string name = hazard.name;
                starts.Add((name, runtime.Frame.elapsed));
                if (name == "Meteor Shower")
                {
                    activeMeteors++;
                    meteor = session.GetComponentsInChildren<MonoBehaviour>().OfType<IHazard>()
                        .FirstOrDefault(candidate => candidate.Type == hazard && candidate.Active);
                    continuous &= MeteorActive();
                }
                activeHazards++;
            }
            void OnEnd(HazardType hazard, Vector3 _)
            {
                if (hazard.name == "Meteor Shower") activeMeteors--;
                activeHazards--;
            }
            // This event precedes hazard cleanup in OnPhase(Victory). The sampled presentation frame can
            // still say Playing when StopAll raises HazardEnded.
            void OnRoundEnd()
            {
                roundEnded = true;
                activeAtRoundEnd = MeteorActive();
            }
            Check(!session.GetComponentsInChildren<MonoBehaviour>().OfType<IHazard>().Any(h => h.Active),
                "round begins without carried-over hazards");
            GameEvents.HazardStarted += OnStart;
            GameEvents.HazardEnded += OnEnd;
            GameEvents.RoundEnded += OnRoundEnd;
            try
            {
                float deadline = Time.realtimeSinceStartup + (restart ? 110 : 455);
                while (runtime.Frame.phase != RoundPhase.Results && Time.realtimeSinceStartup < deadline)
                {
                    var frame = runtime.Frame;
                    if (!roundEnded && frame.phase == RoundPhase.Playing && frame.elapsed >= 21 &&
                        continuous && !MeteorActive())
                    {
                        Note($"Meteor Shower inactive during gameplay at {frame.elapsed:F2}s (event count {activeMeteors})");
                        continuous = false;
                    }
                    if (!roundEnded && frame.phase == RoundPhase.Playing && frame.elapsed >= 143 && MeteorActive())
                        activeBeyondNaturalExpiry = true;
                    yield return null;
                }
            }
            finally
            {
                GameEvents.HazardStarted -= OnStart;
                GameEvents.HazardEnded -= OnEnd;
                GameEvents.RoundEnded -= OnRoundEnd;
            }

            float[] Times(string hazard) => starts.Where(start => start.hazard == hazard).Select(start => start.elapsed).ToArray();
            bool OnSchedule(float[] actual, params float[] expected) => actual.Length == expected.Length &&
                actual.Zip(expected, (observed, target) => Mathf.Abs(observed - target) <= .5f).All(inRange => inRange);
            Note("Authority hazard starts: " + string.Join(", ", starts.Select(start => $"{start.hazard}@{start.elapsed:F2}s")));
            Check(OnSchedule(Times("Meteor Shower"), 20) && continuous && activeAtRoundEnd,
                "one continuous meteor shower starts at 20 seconds and stays active through the round");
            if (!restart)
                Check(activeBeyondNaturalExpiry, "the original meteor shower is still active past its normal 140-second expiry");
            Check(restart ? Times("Meteor (Planet Killer)").Length == 0 : OnSchedule(Times("Meteor (Planet Killer)"), 60, 120),
                restart ? "new round has no stale Planet Killer launch" : "Planet Killer runs exactly once at 60 and 120 seconds");
            Check(restart ? Times("Fire").Length == 0 : OnSchedule(Times("Fire"), 60),
                restart ? "new round has no stale Fire launch" : "Fire starts only once at 60 seconds");
            Check(starts.Count == (restart ? 1 : 4), "only the authored map hazards were launched");
            int expectedSeconds = restart ? ExtinctionRestartRoundSeconds : ExtinctionLongRoundSeconds;
            Check(roundEnded && runtime.Frame.phase == RoundPhase.Results && runtime.Frame.elapsed >= expectedSeconds - .5f &&
                  activeMeteors == 0 && activeHazards == 0 && !session.GetComponentsInChildren<MonoBehaviour>().OfType<IHazard>().Any(h => h.Active),
                $"round reaches Results at {runtime.Frame.elapsed:F2}s and cleans up all active hazards");
        }

        sealed class TraversalPoseSample
        {
            internal Rigidbody body;
            internal Transform proxy;
            internal int shapes;
            internal bool dedicated;
            internal Pose native, rendered, copied;
        }

        static Pose ReadTransformPose(Transform transform) => new Pose(transform.position, transform.rotation);

        static bool SamePose(Pose a, Pose b) => a.position.Equals(b.position) && a.rotation.Equals(b.rotation);

        static IEnumerator SampleBushidoTraversalPoses(IWorldQuery world)
        {
            var mapBodies = new HashSet<Rigidbody>(world.Blocks);
            var samples = new List<TraversalPoseSample>();
            foreach (var group in Object.FindObjectsByType<CastleSurfaceGroup>(FindObjectsSortMode.None))
            {
                foreach (Transform proxy in group.transform)
                {
                    var shapes = proxy.GetComponentsInChildren<Collider>().Where(shape => shape.enabled).ToArray();
                    if (shapes.Length == 0 || !Climbables.TryGet(shapes[0], out var owner) ||
                        !owner.Body || owner.Body.isKinematic || !mapBodies.Contains(owner.Body))
                        continue;
                    var body = owner.Body;
                    samples.Add(new TraversalPoseSample
                    {
                        body = body,
                        proxy = proxy,
                        shapes = shapes.Length,
                        dedicated = proxy.TryGetComponent<Rigidbody>(out _),
                        native = new Pose(body.position, body.rotation),
                        rendered = ReadTransformPose(body.transform),
                        copied = ReadTransformPose(proxy),
                    });
                }
            }
            if (!Check(samples.Any(sample => sample.dedicated) && samples.Any(sample => !sample.dedicated),
                $"Found {samples.Count} dynamic traversal copies in the live map")) yield break;

            var nativeAndCopied = new long[2];
            var renderOnly = new long[2];
            var copyOnly = new long[2];
            var nativeOnly = new long[2];
            int frames = 0;
            void Sample()
            {
                frames++;
                foreach (var sample in samples)
                {
                    if (!sample.body.gameObject.activeInHierarchy || !sample.proxy.gameObject.activeInHierarchy)
                        continue;
                    var native = new Pose(sample.body.position, sample.body.rotation);
                    var rendered = ReadTransformPose(sample.body.transform);
                    var copied = ReadTransformPose(sample.proxy);
                    bool nativeChanged = !SamePose(native, sample.native);
                    bool renderedChanged = !SamePose(rendered, sample.rendered);
                    bool copyChanged = !SamePose(copied, sample.copied);
                    int group = sample.dedicated ? 1 : 0;
                    if (copyChanged && nativeChanged) nativeAndCopied[group] += sample.shapes;
                    else if (copyChanged && renderedChanged) renderOnly[group] += sample.shapes;
                    else if (copyChanged) copyOnly[group] += sample.shapes;
                    else if (nativeChanged) nativeOnly[group] += sample.shapes;
                    sample.native = native;
                    sample.rendered = rendered;
                    sample.copied = copied;
                }
            }

            yield return DenseWavePerformance.SampleTimings(Report, "bushido-traversal-pose-observer", 8, world.Blocks, Sample);
            Check(frames > 1, $"Observed {frames} live frames without modifying the map or solver");
            for (int group = 0; group < 2; group++)
            {
                bool dedicated = group == 1;
                var cohort = samples.Where(sample => sample.dedicated == dedicated).ToArray();
                Note($"{(dedicated ? "Dedicated" : "Shared")} traversal: {cohort.Length} copies and " +
                    $"{cohort.Sum(sample => sample.shapes)} shapes; shape-weighted pose changes in same sampled interval " +
                    $"native+proxy={nativeAndCopied[group]}, rendered+proxy only={renderOnly[group]}, " +
                    $"proxy only={copyOnly[group]}, native only={nativeOnly[group]}");
            }
        }

        static IEnumerator CompareBushidoProxyGrouping(IWorldQuery world, CastleSurvivor player, bool remaining)
        {
            int minimum = remaining ? 16 : 64;
            var selected = new List<(Transform proxy, Transform original, Collider[] shapes, IClimbable owner)>();
            foreach (var group in Object.FindObjectsByType<CastleSurfaceGroup>(FindObjectsSortMode.None))
            {
                var original = group.transform;
                for (int index = 0; index < original.childCount; index++)
                {
                    var proxy = original.GetChild(index);
                    var shapes = proxy.GetComponentsInChildren<Collider>();
                    if (shapes.Length >= minimum && Climbables.TryGet(shapes[0], out var owner) &&
                        owner.Body && world.Blocks.Contains(owner.Body) &&
                        (!remaining || (shapes.Length < 64 && !owner.Body.isKinematic &&
                            !proxy.TryGetComponent<Rigidbody>(out _))))
                        selected.Add((proxy, original, shapes, owner));
                }
            }
            if (!Check(selected.Count > 0, $"Found {selected.Count} large compound traversal copies")) yield break;
            Note($"Isolated copies would retain {selected.Sum(entry => entry.shapes.Length)} authored collision shapes");

            yield return DenseWavePerformance.SampleTimings(Report, "bushido-grouped-before", 8, world.Blocks);
            var isolated = new List<Rigidbody>();
            try
            {
                foreach (var (proxy, _, shapes, owner) in selected)
                {
                    if (!Check(!proxy.TryGetComponent<Rigidbody>(out _),
                            $"{owner.Body.name} participates in the original shared traversal body"))
                        continue;
                    var enabled = shapes.Select(shape => shape.enabled).ToArray();
                    var body = proxy.gameObject.AddComponent<Rigidbody>();
                    isolated.Add(body);
                    body.isKinematic = true;
                    body.useGravity = false;
                    Check(shapes.Where((shape, index) => shape && shape.enabled == enabled[index] &&
                        shape.attachedRigidbody == body && Climbables.TryGet(shape, out var currentOwner) &&
                        currentOwner == owner).Count() == shapes.Length,
                        $"{owner.Body.name} preserves all {shapes.Length} original traversal shapes and their gameplay owner");
                }
                Physics.SyncTransforms();
                yield return null;
                yield return DenseWavePerformance.SampleTimings(Report, "bushido-dedicated-large-proxies", 8, world.Blocks);
                Check(player.Alive && player.Grounded, "Live survivor keeps footing during the grouping contrast");
            }
            finally
            {
                foreach (var body in isolated)
                    if (body) Object.Destroy(body);
            }

            yield return null;
            Physics.SyncTransforms();
            foreach (var (_, original, shapes, owner) in selected)
            {
                var sharedBody = original.GetComponent<Rigidbody>();
                Check(sharedBody && shapes.All(shape => shape && shape.attachedRigidbody == sharedBody),
                    $"{owner.Body.name} restores every traversal shape to the original shared body");
            }
            yield return DenseWavePerformance.SampleTimings(Report, "bushido-grouped-restored", 8, world.Blocks);
        }

        static IEnumerator CompareBushidoSolver(CastleGenerator map, CastleSurvivor player)
        {
            if (!Check(map, "The local match has the authored Bushido castle")) yield break;
            var seams = map.GetComponentInChildren<ShrineCityJoints>();
            float deadline = Time.realtimeSinceStartup + 45;
            while (seams && !seams.Calibrated && Time.realtimeSinceStartup < deadline) yield return null;
            if (!Check(seams && seams.Calibrated, "The original Bushido solver calibrated its authored joints"))
                yield break;

            var bodies = map.Bodies.Where(body => body && !body.isKinematic)
                .Select(body => (body, body.solverIterations, body.solverVelocityIterations)).ToArray();
            if (!Check(bodies.Length > 0 && bodies.All(state => state.solverIterations == 20 && state.solverVelocityIterations == 8),
                    $"Measured {bodies.Length} dynamic bodies with the original 20/8 solver settings"))
                yield break;
            int initialBreaks = seams.BreakLog.Count;
            yield return DenseWavePerformance.SampleTimings(Report, "bushido-solver-original", 8, map.Bodies);

            var startPose = bodies.Select(state => state.body.position).ToArray();
            int beforeAltered = seams.BreakLog.Count;
            try
            {
                foreach (var (body, _, _) in bodies)
                {
                    body.solverIterations = 12;
                    body.solverVelocityIterations = 4;
                }
                yield return DenseWavePerformance.SampleTimings(Report, "bushido-solver-12-4", 8, map.Bodies);
                float maxDrift = bodies.Select((state, index) => Vector3.Distance(state.body.position, startPose[index])).Max();
                Note($"Solver contrast original seam breaks={beforeAltered - initialBreaks}, " +
                    $"altered seam breaks={seams.BreakLog.Count - beforeAltered}, altered max body drift={maxDrift:F3}m");
                Check(player.Alive && player.Grounded, "The local survivor stays grounded during the solver comparison");
            }
            finally
            {
                foreach (var (body, iterations, velocityIterations) in bodies)
                {
                    body.solverIterations = iterations;
                    body.solverVelocityIterations = velocityIterations;
                }
            }

            Check(bodies.All(state => state.body.solverIterations == state.solverIterations &&
                    state.body.solverVelocityIterations == state.solverVelocityIterations),
                "All original per-body solver settings were restored");
            yield return DenseWavePerformance.SampleTimings(Report, "bushido-solver-restored", 8, map.Bodies);
        }

        static IEnumerator CheckCrateRendering(CastlePlaySession session, IWorldQuery world)
        {
            var camera = session.ActiveCamera;
            if (!Check(camera && camera == Camera.main && SystemInfo.supportsInstancing,
                    "The live local game camera and instancing are available")) yield break;

            var art = world.Blocks.Where(body => body && body.gameObject.activeInHierarchy)
                .Select(body => body.GetComponentInChildren<DeadlyJenga.CandyArt.CandyCrateVisual>())
                .FirstOrDefault(visual => visual && visual.isActiveAndEnabled &&
                    visual.TryGetComponent<MeshRenderer>(out var meshRenderer) &&
                    meshRenderer.sharedMaterial && meshRenderer.sharedMaterial.enableInstancing &&
                    !meshRenderer.HasPropertyBlock());
            if (!Check(art, "An actual map block has batch-eligible crate artwork")) yield break;
            var renderer = art.GetComponent<MeshRenderer>();
            var filter = art.GetComponent<MeshFilter>();
            var pose = new Pose(camera.transform.position, camera.transform.rotation);

            try
            {
                camera.transform.position = art.transform.position + Vector3.up * 4;
                art.Refresh();
                yield return new WaitForSecondsRealtime(.65f);
                var nearby = filter.sharedMesh;
                Check(nearby && !renderer.forceRenderingOff, "Nearby artwork uses its original individual renderer");

                camera.transform.position = art.transform.position + Vector3.up * 250;
                art.Refresh();
                yield return new WaitForSecondsRealtime(.65f);
                var distant = filter.sharedMesh;
                Check(distant && distant != nearby && renderer.forceRenderingOff,
                    "Distant artwork switches to reduced geometry and hides its individual renderer for batching");

                var tint = new MaterialPropertyBlock();
                tint.SetColor("_BaseColor", new Color(.36f, .72f, .9f));
                renderer.SetPropertyBlock(tint);
                yield return new WaitForSecondsRealtime(.65f);
                Check(renderer.HasPropertyBlock() && !renderer.forceRenderingOff && filter.sharedMesh == distant,
                    "A live material override uses the individual renderer without changing distant geometry");

                renderer.SetPropertyBlock(null);
                yield return new WaitForSecondsRealtime(.65f);
                Check(!renderer.HasPropertyBlock() && renderer.forceRenderingOff,
                    "Clearing the override restores distant batching");
            }
            finally
            {
                if (renderer) renderer.SetPropertyBlock(null);
                if (camera) camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
            }
        }

        static bool CheckHillSupport(Vector3 hill, float radius, Bounds bounds, out RaycastHit footing)
        {
            Note($"Hill center={hill:F3}, arena={bounds.min:F3} to {bounds.max:F3}, radius={radius:F2}");
            var nearest = bounds.ClosestPoint(hill);
            Check(Mathf.Abs(hill.x - nearest.x) < .01f && Mathf.Abs(hill.z - nearest.z) < .01f,
                "Hill is within the arena footprint");
            int supports = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            bool supported = Physics.Raycast(hill + Vector3.up * .20f, Vector3.down, out footing, .70f,
                supports, QueryTriggerInteraction.Ignore) && footing.normal.y >= .65f;
            if (Check(supported, "Hill has a walkable physical support under its marker"))
                Note($"Hill support={footing.collider.name}, supportY={footing.point.y:F3}, marker clearance={hill.y - footing.point.y:F3}m");
            return supported;
        }

        static IEnumerator CheckHillFooting(MatchModeRuntime modes, CastleSurvivor player, Bounds bounds)
        {
            var hill = modes.Frame.hill;
            if (!CheckHillSupport(hill, modes.Rules.hillRadius, bounds, out var footing)) yield break;
            string actor = modes.LocalActorId;
            float HillSeconds() => modes.Frame.players.FirstOrDefault(frame => frame.id == actor)?.hillSeconds ?? 0f;
            float before = HillSeconds();
            player.Teleport(footing.point + Vector3.up * .15f, Quaternion.identity);
            float stop = Time.realtimeSinceStartup + 15;
            while (modes.Frame.phase == RoundPhase.Playing && Time.realtimeSinceStartup < stop &&
                   (!player.Grounded || HillSeconds() - before < .5f)) yield return null;
            Check(player.Grounded && player.Alive && Vector3.Distance(player.FootPosition, hill) <= modes.Rules.hillRadius,
                $"Real survivor grounds inside the Hill at {player.FootPosition:F3}");
            Check(HillSeconds() - before >= .5f, $"Live Hill score increments after grounded arrival ({before:F2}s to {HillSeconds():F2}s)");
        }

        static IEnumerator CheckShadowLanternScore(MatchModeRuntime modes, CastleSurvivor player, IWorldQuery world)
        {
            const int supports = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            var actorId = modes.LocalActorId;
            MatchPlayerFrame Actor() => modes.Frame.players.FirstOrDefault(actor => actor.id == actorId);
            float Score() => Actor()?.lanternPoints ?? 0;

            var opening = modes.Frame.lantern;
            if (!Check(modes.Rules.lanternTarget == 3 && opening != null && opening.active &&
                       string.IsNullOrEmpty(opening.carrier) && Actor() != null, "Real Shadow Lantern round has an unclaimed lantern"))
                yield break;
            if (!Check(Physics.Raycast(opening.position + Vector3.up * .2f, Vector3.down, out var floor, 2,
                           supports, QueryTriggerInteraction.Ignore) && floor.normal.y >= .65f &&
                       floor.point.y >= world.WaterHeight(floor.point), "Opening lantern is over dry walkable support"))
                yield break;

            var scoreBefore = Score();
            player.Teleport(floor.point + Vector3.up * .15f, Quaternion.identity);
            float stop = Time.realtimeSinceStartup + 15;
            while (modes.Frame.phase == RoundPhase.Playing && Time.realtimeSinceStartup < stop &&
                   (!player.Grounded || modes.Frame.lantern.carrier != actorId || Score() - scoreBefore < .4f))
                yield return null;
            if (!Check(player.Grounded && modes.Frame.lantern.carrier == actorId && Score() - scoreBefore >= .4f,
                       "Grounded survivor collects the actual lantern and starts scoring"))
                yield break;

            float health = player.Health;
            int beforeHit = modes.Frame.lantern.eventSequence;
            player.Damage(4, null);
            stop = Time.realtimeSinceStartup + 10;
            while (modes.Frame.phase == RoundPhase.Playing && Time.realtimeSinceStartup < stop &&
                   modes.Frame.lantern.eventSequence == beforeHit)
                yield return null;
            var dropped = modes.Frame.lantern;
            if (!Check(player.Alive && player.Health < health && dropped.eventKind == "knock" &&
                       dropped.eventVictim == actorId && string.IsNullOrEmpty(dropped.carrier),
                       "Nonlethal damage knocks the lantern free from the real survivor"))
                yield break;

            float kept = Score();
            stop = Time.realtimeSinceStartup + 20;
            while (modes.Frame.phase == RoundPhase.Playing && Time.realtimeSinceStartup < stop)
                yield return null;
            var winner = Actor();
            Check(winner != null && kept < 3 && winner.lanternPoints >= 3 && modes.Frame.winner == winner.name &&
                  modes.Frame.elapsed < modes.Rules.roundSeconds &&
                  (modes.Frame.phase == RoundPhase.Victory || modes.Frame.phase == RoundPhase.Results),
                  "Survivor recollects the lantern and wins by reaching the score target before timeout");
        }

        static IEnumerator CheckFlagCapture(MatchModeRuntime modes, CastleSurvivor player, IWorldQuery world)
        {
            if (!Check(modes.Rules.flagTarget == 1 && !modes.Rules.flagWinByTwo,
                    "The live round applies the fixture's one-capture finish rule")) yield break;

            string actorId = modes.LocalActorId;
            MatchPlayerFrame LocalActor() => modes.Frame.players.FirstOrDefault(actor => actor.id == actorId);
            var actor = LocalActor();
            if (!Check(actor != null && actor.team >= 0, "Local survivor has a real Capture the Flag team"))
                yield break;

            FlagFrame FindFlag(int team) => modes.Frame.flags.FirstOrDefault(flag => flag.team == team);
            var home = FindFlag(actor.team);
            var enemy = modes.Frame.flags.FirstOrDefault(flag => flag.team != actor.team);
            if (!Check(home != null && enemy != null && home.atHome && enemy.atHome, "Both live flags start at their bases"))
                yield break;

            int supportLayers = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            bool FindFooting(Vector3 flag, out RaycastHit hit) =>
                Physics.Raycast(flag + Vector3.up * .25f, Vector3.down, out hit, .85f, supportLayers,
                    QueryTriggerInteraction.Ignore) && hit.normal.y >= .65f &&
                hit.point.y >= world.WaterHeight(hit.point);

            bool homeSupported = FindFooting(home.home, out var homeFooting);
            bool enemySupported = FindFooting(enemy.home, out var enemyFooting);
            Note($"Home flag={home.home:F3}, footing={homeFooting.collider}, normalY={homeFooting.normal.y:F2}; enemy flag={enemy.home:F3}, footing={enemyFooting.collider}, normalY={enemyFooting.normal.y:F2}");
            if (!Check(homeSupported && enemySupported, "Both live flag bases have dry walkable footing"))
                yield break;

            int enemyTeam = enemy.team;
            int homeTeam = actor.team;
            int capturesBefore = actor.captures;
            int teamCapturesBefore = modes.Frame.teams.First(team => team.id == homeTeam).captures;
            player.Teleport(enemyFooting.point + Vector3.up * .15f, Quaternion.identity);
            float stop = Time.realtimeSinceStartup + 15;
            while (modes.Frame.phase == RoundPhase.Playing && player.Alive && Time.realtimeSinceStartup < stop &&
                   (!player.Grounded || FindFlag(enemyTeam)?.carrier != actorId)) yield return null;
            if (!Check(player.Alive && player.Grounded && FindFlag(enemyTeam)?.carrier == actorId,
                    "The staged survivor reaches ground while carrying the live enemy flag"))
                yield break;

            player.Teleport(homeFooting.point + Vector3.up * .15f, Quaternion.identity);
            stop = Time.realtimeSinceStartup + 15;
            while (modes.Frame.phase == RoundPhase.Playing && player.Alive && Time.realtimeSinceStartup < stop &&
                   (LocalActor()?.captures ?? 0) <= capturesBefore) yield return null;
            var scoredTeam = modes.Frame.teams.First(team => team.id == homeTeam);
            Check((LocalActor()?.captures ?? 0) == capturesBefore + 1 && scoredTeam.captures == teamCapturesBefore + 1,
                "Returning the enemy flag credits the actual survivor and their team");
            Check(FindFlag(enemyTeam)?.atHome == true, "Scored enemy flag returns to its base");
            Check((modes.Frame.phase == RoundPhase.Victory || modes.Frame.phase == RoundPhase.Results) &&
                    modes.Frame.winnerTeam == homeTeam && modes.Frame.elapsed < modes.Rules.roundSeconds,
                "The scoring team wins immediately at the configured capture limit");
        }

        static IEnumerator SampleCastleWithoutCcd(IWorldQuery world)
        {
            var changed = world.Blocks.Where(body => body && !body.isKinematic &&
                    body.collisionDetectionMode != CollisionDetectionMode.Discrete)
                .Select(body => (body, mode: body.collisionDetectionMode)).ToArray();
            try
            {
                foreach (var (body, _) in changed) body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                Note($"Diagnostic sampled {changed.Length} dynamic bodies with continuous collision temporarily disabled");
                yield return DenseWavePerformance.SampleTimings(Report, "castle-discrete-diagnostic", 12, world.Blocks);
            }
            finally
            {
                foreach (var (body, mode) in changed)
                    if (body && !body.isKinematic) body.collisionDetectionMode = mode;
            }
        }

        static IEnumerator CheckWaterRespawn(IWorldQuery world, CastleSurvivor player)
        {
            var feet = world.Center + Vector3.right * (world.Radius + 60);
            feet.y = world.WaterHeight(feet) - 2;
            float started = Time.realtimeSinceStartup, gameStarted = Time.time;
            int startFrame = Time.frameCount;
            bool eliminated = false;
            void OnEliminated(GameObject target, GameObject source) => eliminated |= target == player.gameObject;
            bool OnDryGround() => player.Alive && player.Grounded && player.StandingSurface &&
                player.FootPosition.y > world.WaterHeight(player.FootPosition) &&
                Vector3.Distance(feet, player.FootPosition) > 4;

            GameEvents.Eliminated += OnEliminated;
            try
            {
                player.Teleport(feet, Quaternion.identity);
                while ((!eliminated || !OnDryGround()) && Time.realtimeSinceStartup < started + 190)
                    yield return null;
            }
            finally
            {
                GameEvents.Eliminated -= OnEliminated;
            }
            Check(eliminated, "production ocean fall registers survivor elimination");
            Check(OnDryGround(),
                $"survivor respawns on dry ground at {player.FootPosition}, surface={player.StandingSurface}, " +
                $"frames={Time.frameCount - startFrame}, game={Time.time - gameStarted:F2}s " +
                $"wall={Time.realtimeSinceStartup - started:F2}s");
        }

        static IEnumerator CheckMarinaViews(CastlePlaySession session)
        {
            session.VisitLobby();
            yield return null;
            var annex = Object.FindObjectsByType<IslandLobby>(FindObjectsSortMode.None).FirstOrDefault(lobby => lobby.VisitingLobby);
            if (!Check(annex, "Live lobby visit created")) yield break;
            try
            {
                var viewer = annex.Player;
                var view = annex.GetComponentInChildren<IslandLobbyView>(true);
                var mini = annex.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Visual-only miniature");
                if (!Check(view && mini, "Marina wardrobe and tabletop built")) yield break;
                viewer.Place(annex.transform.TransformPoint(new Vector3(0,1.92f,5.2f)), annex.transform.rotation);
                float until = Time.realtimeSinceStartup + 20;
                LobbySpectatorTVWall wall = null;
                while (Time.realtimeSinceStartup < until)
                {
                    wall = annex.GetComponentInChildren<LobbySpectatorTVWall>();
                    if (wall && wall.ReadyChannels > 0 && mini.gameObject.activeInHierarchy && mini.childCount > 0 &&
                        wall.GetComponentsInChildren<UnityEngine.UI.RawImage>().Count(i => i.texture is RenderTexture) == 2) break;
                    yield return null;
                }
                Check(wall && wall.ReadyChannels == 1 && wall.GetComponentsInChildren<UnityEngine.UI.RawImage>().Count(i=>i.texture is RenderTexture)==2,
                    "Both live terminal screens received camera frames");
                Check(mini.gameObject.activeInHierarchy && mini.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled),
                    "Visible tabletop contains live playable map geometry");
                viewer.Place(view.WardrobePosition, annex.transform.rotation);
                view.SetWardrobeOpen(true);
                yield return null;
                var fitting = view.GetComponentsInChildren<Camera>().FirstOrDefault(c=>c.name=="Wardrobe third-person scene camera");
                Check(view.WardrobeOpen && fitting && fitting.enabled && !fitting.targetTexture &&
                    Vector3.Dot(fitting.transform.forward, annex.transform.right)>.9f, "Third-person camera faces the shop");
                view.SetWardrobeOpen(false);
                yield return null;
                Check(viewer.ViewCamera && viewer.ViewCamera.enabled && !view.WardrobeOpen,"Wardrobe returns control of the camera");
            }
            finally { session.ReturnToMatch(); }
        }

        static IEnumerator GameplayChecks(CastlePlaySession session, string mode, IWorldQuery world, CastleSurvivor player, bool movementOnly)
        {
            if (mode == "demo")
            {
                var feet = world.Center + Vector3.right * (world.Radius + 60);
                feet.y = world.WaterHeight(feet) - 2;
                player.Teleport(feet, Quaternion.identity);
                yield return Wait(7);
                Check(player.Alive && player.Grounded && Vector3.Distance(feet, player.transform.position) > 4,
                    $"survivor returned to footing after falling into water at {player.transform.position}");
            }
            else Note("fall/respawn deferred to the map's mode-specific checks");

            int traversal = TryTraversal(player, world);
            Check((traversal & 1) != 0, "real survivor motor held a grip and climbed an existing map block");
            Check((traversal & 2) != 0, "real survivor motor vaulted an existing ledge onto the map");
            if (movementOnly) yield break;
            var hazards = DemoDisasters.Prefabs;
            Check(hazards.Length > 0, "map exposes a nonempty disaster profile");
            foreach (var prefab in hazards)
                yield return ExerciseHazard(session, world, player, prefab);
        }

        static IEnumerator Wait(float seconds)
        {
            float started = Time.realtimeSinceStartup;
            float gameStart = Time.time;
            float until = gameStart + seconds;
            float wallBudget = context.StartsWith("mode-walled-castle", StringComparison.Ordinal)
                ? Mathf.Max(55, seconds * 16) : Mathf.Max(20, seconds * 16);
            float deadline = started + wallBudget;
            while (Time.time < until && Time.realtimeSinceStartup < deadline) yield return null;
            float gameElapsed = Time.time - gameStart;
            float wallElapsed = Time.realtimeSinceStartup - started;
            if (Time.time < until) throw new InvalidOperationException(
                $"Only {gameElapsed:F2}s of {seconds:F2}s game time elapsed in {wallElapsed:F1}s wall time.");
            if (wallElapsed > 7 && wallElapsed > 10 * gameElapsed)
                Note($"Slow simulation window: {gameElapsed:F2}s game time in {wallElapsed:F1}s wall time.");
        }

        static bool TryPlaceOnWaterparkPlankBay(CastleGenerator map, CastleSurvivor player)
        {
            int mask = (1 << Layers.Block) | (1 << Layers.Surface);
            foreach (float x in new[] { 13f, -13f, 26f, -26f })
            {
                Vector3 top = map.transform.TransformPoint(x, 7, -37);
                if (!Physics.Raycast(top + Vector3.up * 4, Vector3.down, out var hit, 5,
                    mask, QueryTriggerInteraction.Ignore) || hit.normal.y < .85f ||
                    Mathf.Abs(hit.point.y - top.y) > .5f || hit.point.y < map.WaterHeight(hit.point) + .5f)
                    continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * .45f, hit.point + Vector3.up * 1.55f,
                    .3f, mask, QueryTriggerInteraction.Ignore)) continue;
                player.Teleport(hit.point + Vector3.up * .08f, player.transform.rotation);
                return true;
            }
            return false;
        }

        static IEnumerator CheckWaterparkWave(CastlePlaySession session, IWorldQuery world, CastleSurvivor player)
        {
            var prefab = DemoDisasters.Prefabs.FirstOrDefault(item => item && item.name == "Tsunami");
            if (!Check(world is CastleGenerator && prefab && prefab.GetComponent<TsunamiHazard>(),
                "Waterpark uses the authored world and exposes the production Tsunami")) yield break;
            if (!Check(TryPlaceOnWaterparkPlankBay((CastleGenerator)world, player),
                "found an unobstructed dry Waterpark Plank Bay below the wave crest")) yield break;
            yield return Wait(1);
            if (!Check(player.Alive && player.Grounded && player.StandingSurface,
                $"live survivor is grounded on {player.StandingSurface} at {player.FootPosition}")) yield break;

            var structure = world.Blocks.Where(body => body).ToDictionary(body => body.gameObject, body => body.position);
            yield return Wait(1);
            if (!Check(structure.Count > 0 && world.Blocks.Count(body => body &&
                structure.TryGetValue(body.gameObject, out var start) && (body.position - start).sqrMagnitude > 1) < 12,
                "original Waterpark layout is present without comparable pre-wave movement")) yield break;

            var settings = DemoDisasters.Parameters(prefab).Select(parameter => parameter.initial).ToArray();
            settings[0] = 23;
            settings[2] = 27;
            settings[4] = 1;
            var randomState = UnityEngine.Random.state;
            bool started;
            try
            {
                UnityEngine.Random.InitState(71293);
                started = DemoDisasters.ExecuteForMode(session, prefab.name, settings);
            }
            finally { UnityEngine.Random.state = randomState; }
            if (!Check(started, "Tsunami activated through normal mode routing")) yield break;

            var wave = session.GetComponentsInChildren<TsunamiHazard>().FirstOrDefault(item => item.Active);
            if (!Check(wave && Tracked.Waves.Contains(wave), "the live wave registered with the game"))
            {
                DemoDisasters.StopAll(session);
                yield break;
            }
            var direction = wave.Wave.direction;
            var pushDirection = (direction * wave.pushAcceleration + Vector3.up * wave.liftAcceleration).normalized;
            var pushed = new HashSet<GameObject>();
            int playerContacts = 0, ended = 0;
            float carry = 0, peakDownstreamSpeed = 0, firstPushTime = 0;
            Vector3 contact = default;
            void OnPush(GameObject actor, Vector3 force)
            {
                if (!wave || !wave.Active || Vector3.Dot(force.normalized, pushDirection) < .99f) return;
                if (actor == player.gameObject && player.Alive &&
                    TsunamiHazard.SurfaceHeight(wave.Wave, player.FootPosition) > player.FootPosition.y)
                {
                    if (playerContacts == 0)
                    {
                        contact = player.FootPosition;
                        firstPushTime = Time.time;
                    }
                    playerContacts++;
                }
                else if (structure.ContainsKey(actor)) pushed.Add(actor);
            }
            var type = wave.Type;
            void OnEnd(HazardType hazard, Vector3 point) { if (hazard == type) ended++; }
            GameEvents.Pushed += OnPush;
            GameEvents.HazardEnded += OnEnd;
            try
            {
                int shifted = 0;
                float deadline = Time.realtimeSinceStartup + 60;
                while ((carry < .25f || shifted < 12) && Time.realtimeSinceStartup < deadline && wave && wave.Active)
                {
                    if (player.Alive && playerContacts > 0)
                    {
                        carry = Mathf.Max(carry, Vector3.Dot(player.FootPosition - contact, direction));
                        peakDownstreamSpeed = Mathf.Max(peakDownstreamSpeed, Vector3.Dot(player.HazardVelocity, direction));
                    }
                    shifted = world.Blocks.Count(body => body && pushed.Contains(body.gameObject) &&
                        (body.position - structure[body.gameObject]).sqrMagnitude > 1);
                    yield return null;
                }
                Check(playerContacts > 0 && carry >= .25f,
                    $"live survivor received {playerContacts} wet wave pushes and moved {carry:F2}m downstream, " +
                    $"peak downstream hazard velocity {peakDownstreamSpeed:F2}m/s, first push at t={firstPushTime:F2}s");
                Check(shifted >= 12, $"wave pushed {pushed.Count} original Waterpark bodies and moved {shifted} over 1m");
            }
            finally
            {
                GameEvents.Pushed -= OnPush;
                DemoDisasters.StopAll(session);
                GameEvents.HazardEnded -= OnEnd;
            }
            yield return null;
            yield return null;
            Check(!wave && !Tracked.Waves.Contains(wave) && ended == 1,
                $"wave instance and live registration cleared with {ended} end event");
        }

        static IEnumerator CheckPowerOutageLifecycle(CastlePlaySession session)
        {
            const string id = "PowerOutage";
            var prefab = DemoDisasters.Prefabs.FirstOrDefault(candidate => candidate.name == id);
            if (!Check(prefab, "Power Outage is available in the active gameplay catalog")) yield break;
            var settings = DemoDisasters.Values(session, prefab);
            var options = prefab.GetComponent<IDemoHazard>();
            for (int index = 0; index < options.Parameters.Count; index++)
                if (options.Parameters[index].id == "warning") settings[index] = options.Parameters[index].Clamp(0);

            var camera = session.ActiveCamera;
            if (!Check(camera, "the active match camera is present for rendered blackout checks")) yield break;
            var target = new RenderTexture(160, 90, 24);
            var probeObject = new GameObject("Outage rendering observation");
            var probe = probeObject.AddComponent<ApprovedMapMatchRenderProbe>();
            var observed = default(OutageLighting);
            bool sampled = false;

            IEnumerator ObserveCamera(string label)
            {
                sampled = false;
                // The coroutine resumes before LateUpdate, while the map still holds its ordinary settings.
                // The explicit camera frame runs after the map and hazard LateUpdates on both checked hosts.
                Note(OutageLighting.Read().Describe(label + " before LateUpdate"));
                void OnCamera(ScriptableRenderContext _, Camera rendering)
                {
                    if (rendering != camera) return;
                    observed = OutageLighting.Read();
                    sampled = true;
                }

                probe.Pending = () =>
                {
                    var priorTarget = camera.targetTexture;
                    RenderPipelineManager.beginCameraRendering += OnCamera;
                    try
                    {
                        camera.targetTexture = target;
                        camera.Render();
                    }
                    finally
                    {
                        camera.targetTexture = priorTarget;
                        RenderPipelineManager.beginCameraRendering -= OnCamera;
                    }
                };

                float deadline = Time.realtimeSinceStartup + 12;
                while (!sampled && probe.Pending != null && Time.realtimeSinceStartup < deadline) yield return null;
                if (Check(sampled, $"{label} reached the rendered match camera"))
                    Note(observed.Describe(label + " at render"));
            }

            try
            {
                yield return Wait(.75f);
                yield return ObserveCamera("Before outage");
                if (!sampled) yield break;
                var baseline = observed;
                for (int attempt = 1; attempt <= 2; attempt++)
                {
                    if (!Check(DemoDisasters.ExecuteForMode(session, id, settings),
                        $"real map starts Power Outage ({attempt}/2)")) yield break;
                    yield return Wait(1.2f);
                    var frame = DisasterStates.Active.Select(state => state.Capture())
                        .FirstOrDefault(state => state?.kind == id);
                    Note($"Active outage ({attempt}/2) live age={frame?.age:F3}, remaining={frame?.remaining:F3}, " +
                         $"warning={frame?.warning:F3}, selected blocks={frame?.blocks?.Length ?? 0}; " +
                         $"session={Services.Session?.GetType().Name}, phase={session.Modes.Frame.phase}");
                    yield return ObserveCamera($"Active outage ({attempt}/2)");
                    if (!sampled) yield break;
                    Check(Mathf.Approximately(observed.Global, 1), "rendered camera sees the active outage shader flag");
                    Check(observed.Sky && observed.Sky != baseline.Sky, "rendered camera sees the dark sky instead of the map sky");
                    Check(observed.Fog && observed.Mode == FogMode.Linear && observed.FogEnd <= 5,
                        "rendered camera sees the near blackout fog");
                    Check(Mathf.Max(observed.Ambient.r, observed.Ambient.g, observed.Ambient.b) < .1f,
                        "rendered camera sees dark ambient RGB");

                    DemoDisasters.StopAll(session);
                    yield return Wait(.35f);
                    yield return ObserveCamera($"After outage ({attempt}/2)");
                    if (!sampled) yield break;
                    Check(Mathf.Approximately(observed.Global, 0) &&
                          observed.Sky == baseline.Sky && observed.Fog == baseline.Fog &&
                          observed.Ambient == baseline.Ambient,
                        $"ending Power Outage restores the same rendered map lighting ({attempt}/2)");
                }
            }
            finally
            {
                DemoDisasters.StopAll(session);
                probe.Pending = null;
                Object.Destroy(probeObject);
                target.Release();
                Object.Destroy(target);
            }
        }

        struct OutageLighting
        {
            public float Global, FogEnd;
            public Material Sky;
            public bool Fog;
            public FogMode Mode;
            public Color Ambient, FogColor;

            public static OutageLighting Read() => new OutageLighting
            {
                Global = Shader.GetGlobalFloat("_CandyOutage"),
                Sky = RenderSettings.skybox,
                Fog = RenderSettings.fog,
                Mode = RenderSettings.fogMode,
                FogEnd = RenderSettings.fogEndDistance,
                FogColor = RenderSettings.fogColor,
                Ambient = RenderSettings.ambientSkyColor
            };

            public string Describe(string phase) =>
                $"{phase}: shaderFlag={Global:F3}, sky={(Sky ? Sky.name + "/" + Sky.shader.name : "<none>")}, " +
                $"fog={Fog}/{Mode}/{FogEnd:F3}m, fogRGB=({FogColor.r:F3},{FogColor.g:F3},{FogColor.b:F3}), " +
                $"ambientRGB=({Ambient.r:F3},{Ambient.g:F3},{Ambient.b:F3})";
        }

        static IEnumerator ExerciseHazard(CastlePlaySession session, IWorldQuery world, CastleSurvivor player, GameObject prefab)
        {
            if (!prefab || prefab.GetComponent<IMapHazard>() is not { } definition) yield break;
            if (!definition.TryValidate(world, out var error))
            {
                Check(false, $"{prefab.name} rejects map: {error}");
                yield break;
            }
            var settings = DemoDisasters.Values(session, prefab);
            var options = prefab.GetComponent<IDemoHazard>();
            for (int i = 0; options != null && i < options.Parameters.Count; i++)
                if (options.Parameters[i].id == "warning") settings[i] = options.Parameters[i].Clamp(0);

            for (int trigger = 1; trigger <= 2; trigger++)
            {
                if (!Check(DemoDisasters.ExecuteForMode(session, prefab.name, settings),
                    $"{prefab.name} activates through mode routing (trigger {trigger})")) break;
                var live = session.GetComponentsInChildren<MonoBehaviour>()
                    .OfType<IHazard>().FirstOrDefault(hazard => hazard.Active && hazard.Type == definition.Type);
                bool rainProbe = prefab.name == "AcidRain" && trigger == 1 && player.Alive;
                var home = player.transform.position;
                var rotation = player.transform.rotation;
                int damageEvents = 0;
                void OnDamage(GameObject actor, float amount) { if (actor == player.gameObject && amount > 0) damageEvents++; }
                if (rainProbe) GameEvents.Damaged += OnDamage;
                try
                {
                    if (rainProbe && world.IsSheltered(home + Vector3.up * .7f))
                    {
                        var exposed = world.PlayableBounds.center;
                        exposed.y = world.PlayableBounds.max.y + .5f;
                        player.Teleport(exposed, rotation);
                    }
                    yield return Wait(rainProbe ? 1.3f : trigger == 1 ? 0.75f : 0.15f);
                    if (rainProbe)
                        Check(damageEvents > 0, $"Acid Rain registered contact and damaged the local survivor ({damageEvents} events)");
                }
                finally
                {
                    if (rainProbe)
                    {
                        GameEvents.Damaged -= OnDamage;
                        if (player.Alive) player.Teleport(home, rotation);
                    }
                }
                if (live is IDisasterState state)
                {
                    var frame = state.Capture();
                    Check(frame != null && frame.age > 0 && DisasterStates.Active.Contains(state),
                        $"{prefab.name} publishes advancing live state (trigger {trigger})");
                }
                else if (live is IWaveState wave)
                    Check(Tracked.Waves.Contains(wave), $"{prefab.name} registers an active wave (trigger {trigger})");
                else
                    Check(live != null && live.Active, $"{prefab.name} active component");
                DemoDisasters.StopAll(session);
                yield return null;
                Check(live != null && !live.Active &&
                      (live is not IDisasterState ended || !DisasterStates.Active.Contains(ended)) &&
                      (live is not IWaveState endedWave || !Tracked.Waves.Contains(endedWave)),
                      $"{prefab.name} clears its active registration (trigger {trigger})");
            }
        }

        static int TryTraversal(CastleSurvivor player, IWorldQuery world)
        {
            var home = player.FootPosition;
            var rotation = player.transform.rotation;
            var viewRotation = player.viewCamera.transform.localRotation;
            bool externallyDriven = player.externallyDriven;
            bool inputSuspended = player.InputSuspended;
            const float dt = 1f / 60f;
            int result = 0, attempts = 0;
            try
            {
                player.externallyDriven = true;
                player.RefreshMode();
                player.InputSuspended = false;
                player.viewCamera.transform.localRotation = Quaternion.identity;
                if (world is GingerbreadKingdom town)
                {
                    // The market counter is player-height static collision on the default layout.
                    foreach (var counter in town.GetComponentsInChildren<BoxCollider>().Where(collider => collider.name == "Market counter"))
                    {
                        var center = counter.bounds.center;
                        center.z = counter.bounds.min.z;
                        if (TryVault(player, counter, center, Vector3.forward, dt))
                        {
                            result |= 2;
                            break;
                        }
                    }
                }
                bool twinSpire = world is CastleGenerator generator && generator.settings.layoutPreset == BlockSpiresTwinLayout.Preset;
                var bushidoProxies = world is CastleGenerator castle &&
                    (twinSpire || castle.settings.layoutPreset == ShrineCityLayout.Preset)
                    ? Object.FindObjectsByType<CastleSurfaceGroup>(FindObjectsSortMode.None)
                        .SelectMany(group => group.GetComponentsInChildren<Collider>())
                        .Select(shape => (shape, body: Climbables.TryGet(shape, out var owner) ? owner.Body : null))
                        .Where(entry => entry.body)
                        .ToLookup(entry => entry.body, entry => entry.shape)
                    : null;
                foreach (var body in world.Blocks.Where(body => body).OrderBy(body => (body.position - home).sqrMagnitude))
                {
                    var shapes = bushidoProxies?.Contains(body) == true
                        ? bushidoProxies[body]
                        : body.GetComponentsInChildren<Collider>();
                    foreach (var collider in shapes)
                    {
                        if (!collider.enabled || collider.isTrigger ||
                            !Climbables.TryGet(collider, out var grip) || !grip.CanClimb) continue;
                        var bounds = collider.bounds;
                        if (bounds.size.y < .55f) continue;
                        if (!twinSpire && (result & 2) != 0 && bounds.size.y < 1.25f) continue;
                        foreach (var heading in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left })
                        {
                            var face = bounds.center - heading * (Vector3.Dot(bounds.extents,
                                new Vector3(Mathf.Abs(heading.x), 0, Mathf.Abs(heading.z))) + .6f);
                            face.y = bounds.max.y - Mathf.Min(.48f, bounds.extents.y);
                            if (!collider.Raycast(new Ray(face, heading), out var hit, 1.2f)) continue;
                            if (++attempts > 36) return result;
                            if ((result & 2) == 0 && TryVault(player, collider, hit.point, heading, dt))
                                result |= 2;
                            if (result == 3) return result;
                            var feet = hit.point - heading * .32f - Vector3.up * (player.StandingHeight * .7f);
                            if (!twinSpire && (result & 2) != 0)
                                feet.y = Mathf.Max(bounds.min.y + .06f, feet.y - .45f);
                            player.Teleport(feet, Quaternion.LookRotation(heading));
                            int vaults = player.VaultCount;
                            for (int frame = 0; frame < 25 && !player.Climbing; frame++) player.Simulate(Vector2.up, false, dt, true);
                            if (!player.Climbing) continue;
                            float initialY = player.transform.position.y;
                            for (int frame = 0; frame < 70; frame++)
                            {
                                player.Simulate(Vector2.up, false, dt, true);
                                if (player.Climbing && player.transform.position.y > initialY + .15f) result |= 1;
                                if (player.VaultCount > vaults) result |= 2;
                                if (result == 3)
                                {
                                    Note("Traversal anchor: " + collider.name + " at " + hit.point);
                                    return result;
                                }
                            }
                        }
                    }
                }
                return result;
            }
            finally
            {
                player.externallyDriven = externallyDriven;
                player.RefreshMode();
                player.InputSuspended = inputSuspended;
                player.viewCamera.transform.localRotation = viewRotation;
                player.Teleport(home, rotation);
            }
        }

        static bool TryVault(CastleSurvivor player, Collider collider, Vector3 face, Vector3 heading, float dt)
        {
            var takeoff = face - heading * .34f;
            takeoff.y = collider.bounds.max.y - .64f;
            player.Teleport(takeoff, Quaternion.LookRotation(heading));
            if (!player.TryStartVault()) return false;
            for (int frame = 0; frame < 85 && player.Vaulting; frame++)
                player.Simulate(Vector2.zero, false, dt);
            if (player.Vaulting || player.FootPosition.y <= takeoff.y + .24f) return false;
            Note("Completed vault on " + collider.name + " near " + face);
            return true;
        }
    }

    public sealed class ApprovedMapMatchDriver : MonoBehaviour { }

    [DefaultExecutionOrder(2000)]
    sealed class ApprovedMapMatchRenderProbe : MonoBehaviour
    {
        internal Action Pending;

        void LateUpdate()
        {
            var sample = Pending;
            Pending = null;
            sample?.Invoke();
        }
    }
}
