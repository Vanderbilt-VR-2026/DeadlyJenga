using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype.EditorTools
{
    // Edit-mode check for the Play menu (Q08): approved-only Play pairs, Auto Play draws,
    // the manual 3 s start, cancel, Play Again and the 30 s Auto Play repeat. Q102: the 25/75 family,
    // then mode, then map draw order, and STOP AUTO PLAY in a match and while loading.
    // The live terminal is checked in DevTools PlayMenuUiChecks.
    // Batch: -executeMethod DeadlyJenga.CastlePrototype.EditorTools.PlayMenuChecks.Run
    public static class PlayMenuChecks
    {
        static readonly StringBuilder report = new StringBuilder();
        static int failures;

        sealed class Pair { public string map, mode; public override string ToString() => mode + "/" + map; }

        [MenuItem("Tools/Deadly Jenga/Checks/Play Menu")]
        public static void Run()
        {
            int code = RunChecks() == 0 ? 0 : 2;
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
            }
            else if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // The same checks without leaving the editor, for runs that also test the live Play menu
        // (DevTools PlayMenuUiChecks). Writes PlayMenuChecks.report.txt and returns the failure count.
        public static int RunChecks()
        {
            report.Clear(); failures = 0;
            report.AppendLine("PlayMenuChecks " + DateTime.Now.ToString("s"));
            try
            {
                var pairs = CatalogPairs();
                CheckPairs(pairs);
                CheckRandomPickupDefaults();
                CheckExtinctionSchedule();
                CheckDisasterTiers();
                CheckAcidRainMapRoster();
                CheckAutoPlay(pairs);
                CheckFlow(pairs);
            }
            catch (Exception e) { Fail("exception " + e); }
            report.AppendLine(failures == 0 ? "RESULT PASS" : "RESULT FAIL " + failures);
            File.WriteAllText(ProjectPath.Report("PlayMenuChecks.report.txt"), report.ToString());
            return failures;
        }

        static void Check(bool ok, string what) { report.AppendLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }
        static void Fail(string what) => Check(false, what);

        static void CheckAcidRainMapRoster()
        {
            string previousMap = MatchChoices.MapId;
            try
            {
                foreach (var map in new[] { "castle", "tidal-circuit", "block-spires", "castle" })
                {
                    MatchChoices.MapId = map;
                    var options = DemoDisasters.Prefabs;
                    Check(options.Any(prefab => prefab.name == "AcidRain") == (map == "castle"),
                        $"{map} loads the expected Acid Rain eligibility");
                    Check(options.Any(prefab => prefab.name == "Earthquake"),
                        $"{map} keeps other general disasters");
                }
            }
            finally { MatchChoices.MapId = previousMap; }
        }

        static void CheckDisasterTiers()
        {
            Check(MapDisasterProfile.AutomaticTier == MapDisasterTier.Low,
                "All automatic match and map-scripted disasters use Low");
            var parameters = new[]
            {
                new DisasterParameter("force", "Force", 0, 40, 10),
                new DisasterParameter("damage", "Damage", 0, 40, 10),
                new DisasterParameter("duration", "Duration", 0, 100, 30),
                new DisasterParameter("warning", "Warning", 0, 10, 0)
            };
            string previousMap = MatchChoices.MapId;
            try
            {
                var low = new[] {10f, 10f, 30f, 0f};
                MatchChoices.MapId = "fossil-basin";
                MapDisasterProfile.ApplyMatchTier(null, MapDisasterTier.Low, parameters, low);
                Check(Mathf.Approximately(low[0], 2.625f) && Mathf.Approximately(low[1], 7.5f) && low[2] == 30 && low[3] == 0,
                    "Extinction Low combines its authored 0.35 structural tuning with tier pressure and preserves timing");
                var high = new[] {10f, 10f, 30f, 0f};
                MatchChoices.MapId = "tidal-circuit";
                MapDisasterProfile.ApplyMatchTier(null, MapDisasterTier.High, parameters, high);
                Check(Mathf.Approximately(high[0], 23f) && Mathf.Approximately(high[1], 11.5f) && high[2] == 30 && high[3] == 0,
                    "Circuit High combines its authored 2x structural tuning with tier pressure and preserves timing");

                CheckLowerAutomaticHazard("castle", "Tsunami");
                CheckLowerAutomaticHazard("castle", "Tornado");
                CheckLowerAutomaticHazard("tidal-circuit", "Tsunami");
                CheckLowerAutomaticHazard("tidal-circuit", "Tornado");
            }
            finally { MatchChoices.MapId = previousMap; }
        }

        static void CheckLowerAutomaticHazard(string map, string hazard)
        {
            MatchChoices.MapId = map;
            var prefab = DemoDisasters.Prefabs.FirstOrDefault(candidate => candidate.name == hazard);
            if (!prefab)
            {
                Fail($"{map} has no {hazard} prefab for automatic tuning");
                return;
            }

            var parameters = DemoDisasters.Parameters(prefab);
            var original = parameters.Select(parameter => parameter.initial).ToArray();
            var lowered = (float[])original.Clone();
            MapDisasterProfile.ApplyMatchTier(null, MapDisasterProfile.AutomaticTier, parameters, original);
            MapDisasterProfile.ApplyMatchTier(prefab, MapDisasterProfile.AutomaticTier, parameters, lowered);

            for (int index = 0; index < parameters.Count; index++)
            {
                var parameter = parameters[index];
                float expected = parameter.id switch
                {
                    "force" => original[index] * .8f,
                    "height" => original[index] * .9f,
                    "reach" => original[index] * .85f,
                    _ => original[index]
                };
                Check(Mathf.Approximately(lowered[index], parameter.Clamp(expected)),
                    $"{map} automatic {hazard} {parameter.id} changes from {original[index]:F2} to {lowered[index]:F2}");
            }
        }

        static List<Pair> CatalogPairs()
        {
            var source = Resources.Load<IslandLobbyCatalog>("IslandLobby/Catalog");
            Check(source, "lobby catalog loads");
            var catalog = IslandLobbyCatalog.Runtime(source);
            var pairs = (from mode in catalog.modes from map in catalog.maps
                         where PlayMenuRules.Offers(map, mode) select new Pair { map = map.id, mode = mode.id }).ToList();
            report.AppendLine("INFO Play pairs (" + pairs.Count + "): " + string.Join(", ", pairs));

            // Egyptian Cowboy: present in the catalog and In Development; Play adds it once Core approves it.
            var castle = Array.Find(catalog.maps, m => m.id == "mode-walled-castle");
            Check(castle != null && castle.title == "Castle" && castle.mapPrefab,
                "Paused Castle keeps its catalog entry and developer map prefab");
            var cowboy = Array.Find(catalog.maps, m => m.id == "mode-sphinx-junction");
            Check(cowboy != null && cowboy.title == "Egyptian Cowboy" && cowboy.mapPrefab,
                "Egyptian Cowboy is in the catalog with its map prefab (developer map browser, In Development)");
            Check(PlayApprovedMaps.Contains("mode-sphinx-junction") == pairs.Any(p => p.map == "mode-sphinx-junction"),
                "Egyptian Cowboy is in Play exactly when it is Play Approved (approved now: " + PlayApprovedMaps.Contains("mode-sphinx-junction") + ")");
            Check(PlayMenuRules.Allows("mode-sphinx-junction", "survival") == PlayApprovedMaps.Contains("mode-sphinx-junction"),
                "Egyptian Cowboy has its sheet modes ready for approval");
            return pairs;
        }

        static void CheckPairs(List<Pair> pairs)
        {
            Check(pairs.Count > 0, "Play has pairs");
            Check(pairs.All(p => PlayApprovedMaps.Contains(p.map)), "every Play pair uses a Play Approved map");
            Check(!pairs.Any(p => p.map == "mode-shrine-city"), "Bushido is not in Play");
            foreach (var map in new[] { "mode-sphinx-junction", "mode-needlefrost-keep", "mode-tycoon" })
                foreach (var mode in new[] { "survival", "teamtickets", "vip" })
                    Check(pairs.Any(p => p.map == map && p.mode == mode), $"public Play offers {map} / {mode}");
            Check(!PlayApprovedMaps.Contains("mode-gingerbread-kingdom") &&
                !pairs.Any(p => p.map == "mode-gingerbread-kingdom"), "Gingerbread Kingdom is out of Play Approved and public Play");
            Check(!pairs.Any(p => p.map == "workshop-under-the-tree" || p.map == "mode-tickets"),
                "the old non-approved Play maps (Underneath the Tree, Last Stand Citadel) are gone");
            Check(pairs.All(p => p.mode == "survival" || p.mode == "teamtickets" || p.mode == "vip"),
                "Play modes are Survival, Team Elimination and VIP");
            Check(PlayApprovedMaps.Contains("mode-walled-castle") && PlayMenuRules.IsPaused("mode-walled-castle") &&
                  !pairs.Any(p => p.map == "mode-walled-castle"),
                "Castle keeps its developer approval while paused in every public Play mode");
            Check(PlayApprovedMaps.Contains("castle") && pairs.Any(p => p.map == "castle" && p.mode == "vip"),
                "Cargo stays Play Approved and available for VIP");
            var expectedPvp = PlayApprovedMaps.Ids.Where(id => id != "block-spires" &&
                id != "fossil-basin" && id != "mode-twin-caldera" && !PlayMenuRules.IsPaused(id)).ToHashSet();
            foreach (var mode in new[] { "vip", "teamtickets" })
            {
                var actual = pairs.Where(pair => pair.mode == mode).Select(pair => pair.map).ToHashSet();
                Check(actual.SetEquals(expectedPvp), mode + " offers every eligible map: " + string.Join(", ", actual));
            }
            Check(PlayApprovedMaps.Contains("block-spires") && PlayMenuRules.IsPaused("block-spires") &&
                  !pairs.Any(p => p.map == "block-spires"),
                "Pileup stays in the developer browser while paused in public Play");
            foreach (var map in new[] { "castle", "tidal-circuit", "fossil-basin", "mode-tycoon",
                         "mode-twin-caldera", "mode-sphinx-junction", "mode-needlefrost-keep" })
                Check(pairs.Any(p => p.map == map && p.mode == "survival"), "Survival is offered on " + map);
            Check(pairs.Any(p => p.mode == "teamtickets"), "Team Elimination is offered");
        }

        static void CheckRandomPickupDefaults()
        {
            var excluded = new[] { EquipmentKind.LaserAxe, EquipmentKind.StockPistol, EquipmentKind.Chainsaw, EquipmentKind.FlyingHand };
            foreach (GameModeKind mode in Enum.GetValues(typeof(GameModeKind)))
            {
                var settings = MatchModeRuntime.DefaultPowerupSpawns(mode);
                Check(excluded.All(kind => settings.types.Single(item => item.kind == kind).weight == 0),
                    mode + " omits Titan Axe, Stock Pistol, Saw Wheel Shooter and Flying Hand from default random weights");
                Check(settings.types.Any(item => item.kind == EquipmentKind.Speed && item.weight > 0) &&
                      settings.types.Any(item => item.kind == EquipmentKind.Jump && item.weight > 0),
                    mode + " keeps random speed and jump pickups");
            }
            var demo = MatchModeRuntime.DefaultPowerupSpawns(GameModeKind.Demo);
            Check(demo.types.Any(item => item.kind == EquipmentKind.SawStaff && item.weight > 0),
                "The separate Saw Wheel Staff remains available for random Demo loot");
        }

        static void CheckExtinctionSchedule()
        {
            var schedule = MapDisasterProfile.SurvivalScheduleFor("fossil-basin");
            Check(schedule.Length == 3 && schedule.All(item => item.prefab && item.prefab.GetComponent<IHazard>() is IMapHazard),
                "Extinction Event has exactly three valid scheduled hazard prefabs");
            var meteors = Array.Find(schedule, item => item.prefab && item.prefab.name == "MeteorShower");
            var planet = Array.Find(schedule, item => item.prefab && item.prefab.name == "PlanetKillerMeteor");
            var fire = Array.Find(schedule, item => item.prefab && item.prefab.name == "Fire");
            Check(meteors != null && meteors.continuous && meteors.firstSeconds == 20,
                "Extinction Event starts continuous meteors at 20 seconds");
            Check(planet != null && !planet.continuous && planet.NextAfter(0) == 60 && planet.NextAfter(60) == 120 &&
                  planet.NextAfter(125) == 180, "Extinction Event fires Planet Killer at each minute without replaying past events");
            Check(fire != null && !fire.continuous && fire.NextAfter(0) == 60 && float.IsPositiveInfinity(fire.NextAfter(60)),
                "Extinction Event starts fire once at 60 seconds");
            Check(MapDisasterProfile.SurvivalScheduleFor("castle").Length == 0,
                "Cargo keeps the normal Survival rotation");
            CheckStructuralForceTuning();
        }

        static void CheckStructuralForceTuning()
        {
            string previousMap = MatchChoices.MapId;
            var previousWorld = Services.World;
            try
            {
                Services.World = null;
                MatchChoices.MapId = "fossil-basin";
                var force = new DisasterParameter("force", "Force", 0, 100, 20);
                var duration = new DisasterParameter("duration", "Duration", 0, 100, 60);
                var values = new[] { force.initial, duration.initial };
                MapDisasterProfile.ApplyForceScale(new[] { force, duration }, values);
                Check(Mathf.Approximately(values[0], 7) && values[1] == duration.initial,
                    "Extinction Event resolves its 0.35 structural force alongside its separate Survival schedule");

                MatchChoices.MapId = "tidal-circuit";
                Check(Mathf.Approximately(MapDisasterProfile.ForceScale(), 2),
                    "Obstacle Circuit keeps its authored structural force");
                MatchChoices.MapId = "castle";
                Check(Mathf.Approximately(MapDisasterProfile.ForceScale(), 1),
                    "Cargo keeps default structural force");
            }
            finally
            {
                MatchChoices.MapId = previousMap;
                Services.World = previousWorld;
            }
        }

        static void CheckAutoPlay(List<Pair> pairs)
        {
            // Q102 draw order: main Auto Play picks PvP or Survival 25/75, PvP then a mode, then a map.
            var family = new Dictionary<string, int>(); var pvpModes = new Dictionary<string, int>();
            var survivalMaps = new Dictionary<string, int>(); var pvpMaps = new Dictionary<string, Dictionary<string, int>>();
            const int draws = 4000;
            for (int i = 0; i < draws; i++)
            {
                var pick = PlayMenuRules.Pick(pairs, p => p.map, p => p.mode, PlayMenuRules.Auto, "room/" + i);
                if (pick == null || !pairs.Any(p => p.map == pick.map && p.mode == pick.mode)) { Fail("Auto Play drew a pair Play does not offer: " + pick); return; }
                string f = PlayMenuRules.Family(pick.mode);
                family[f] = family.TryGetValue(f, out var c) ? c + 1 : 1;
                if (f == PlayMenuRules.Survival) survivalMaps[pick.map] = survivalMaps.TryGetValue(pick.map, out var n) ? n + 1 : 1;
                else
                {
                    pvpModes[pick.mode] = pvpModes.TryGetValue(pick.mode, out var m) ? m + 1 : 1;
                    if (!pvpMaps.TryGetValue(pick.mode, out var onMode)) pvpMaps[pick.mode] = onMode = new Dictionary<string, int>();
                    onMode[pick.map] = onMode.TryGetValue(pick.map, out var k) ? k + 1 : 1;
                }
            }
            int pvp = family.TryGetValue(PlayMenuRules.Pvp, out var a) ? a : 0, survival = family.TryGetValue(PlayMenuRules.Survival, out var b) ? b : 0;
            float share = pvp / (float)Mathf.Max(1, pvp + survival);
            Check(share > .21f && share < .29f, $"main Auto Play picks PvP vs Disaster Survival about 25/75 (PvP {pvp}, Survival {survival})");
            var offeredPvpModes = pairs.Where(p => PlayMenuRules.Family(p.mode) == PlayMenuRules.Pvp).Select(p => p.mode).Distinct().ToList();
            float perMode = pvp / (float)Mathf.Max(1, offeredPvpModes.Count);
            Check(offeredPvpModes.All(m => pvpModes.TryGetValue(m, out var n) && Mathf.Abs(n - perMode) < perMode * .2f),
                "PvP Auto Play picks each PvP mode about equally: " + string.Join(", ", pvpModes.Select(kv => kv.Key + "=" + kv.Value)));
            bool mapsEven = true;
            foreach (var mode in offeredPvpModes)
            {
                var onMode = pairs.Where(p => p.mode == mode).Select(p => p.map).ToList();
                float perMap = pvpModes.TryGetValue(mode, out var total) ? total / (float)onMode.Count : 0;
                mapsEven &= onMode.All(m => pvpMaps.TryGetValue(mode, out var d) && d.TryGetValue(m, out var n) && Mathf.Abs(n - perMap) < perMap * .35f);
            }
            Check(mapsEven, "after the PvP mode, every map that supports it comes up about equally");
            var offeredSurvival = pairs.Where(p => p.mode == "survival").Select(p => p.map).ToList();
            float perSurvival = survival / (float)Mathf.Max(1, offeredSurvival.Count);
            Check(offeredSurvival.All(m => survivalMaps.TryGetValue(m, out var n) && Mathf.Abs(n - perSurvival) < perSurvival * .3f),
                "Disaster Survival Auto Play picks every approved Survival map about equally: " + string.Join(", ", survivalMaps.Select(kv => kv.Key + "=" + kv.Value)));
            Check(!pairs.Any(p => p.mode == "mystery"), "Murder Mystery is not offered in Play");
            bool familyOnly = true;
            for (int i = 0; i < 500; i++)
            {
                familyOnly &= PlayMenuRules.Family(
                    PlayMenuRules.Pick(pairs, p => p.map, p => p.mode, PlayMenuRules.AutoPvp, "pvp/" + i)?.mode) == PlayMenuRules.Pvp;
                familyOnly &= PlayMenuRules.Pick(pairs, p => p.map, p => p.mode, PlayMenuRules.AutoSurvival, "surv/" + i)?.mode == "survival";
            }
            Check(familyOnly, "PvP Auto Play only draws PvP pairs and Survival Auto Play only Survival pairs");
            Check(PlayMenuRules.Pick(pairs, p => p.map, p => p.mode, PlayMenuRules.Auto, "same")?.ToString() ==
                  PlayMenuRules.Pick(pairs, p => p.map, p => p.mode, PlayMenuRules.Auto, "same")?.ToString(),
                "the same seed draws the same pair on every machine");
        }

        static void CheckFlow(List<Pair> pairs)
        {
            var survival = "play:" + pairs.First(p => p.mode == "survival");
            var state = new GameFlowState { roomId = "room", authorityTerm = 1, playerPlaylist = true,
                humanIds = new[] { "a", "b" }, playlistIds = new[] { "a" }, timings = new GameFlowTimings { selection = 30, sceneTimeout = 75 } };
            var flow = new RoomGameFlow(state);
            GameFlowState S() => flow.State;
            void Tick(double seconds) { while (seconds > 0) { double step = Math.Min(1, seconds); seconds -= step; flow.Tick(1, step, true, true); } }

            Check(flow.QueuePlay(1, PlayMenuRules.Manual, survival, true, PlayMenuRules.ManualStartSeconds) &&
                  S().phase == GameFlowPhase.Selected && S().remaining == 3 && S().playChoice == PlayMenuRules.Manual,
                "manual START queues the picked pair behind a 3 s countdown");
            Tick(2);
            Check(S().phase == GameFlowPhase.Selected && S().pending == GameFlowEffect.None, "nothing loads before the 3 s are up");
            Check(flow.CancelPlay(1) && S().phase == GameFlowPhase.Idle && !S().automatic && S().playChoice == "" && S().round == 0,
                "CANCEL during the countdown returns to the menu without loading");

            flow.QueuePlay(1, PlayMenuRules.Manual, survival, true, PlayMenuRules.ManualStartSeconds);
            Tick(4);
            Check(S().phase == GameFlowPhase.LoadingGame && S().round == 1 && S().profileId == survival &&
                  S().launchIds.SequenceEqual(new[] { "a", "b" }),
                "manual first round loads both room members after the countdown, including the guest without a separate GO");
            RunRound(flow);
            Check(S().phase == GameFlowPhase.Idle && !S().automatic && S().playChoice == PlayMenuRules.Manual,
                "after a manual round the lobby waits for Play Again or another choice");
            Tick(60);
            Check(S().phase == GameFlowPhase.Idle && S().round == 1, "a manual round does not repeat by itself");

            Check(flow.QueuePlay(1, PlayMenuRules.Manual, survival, true, 3), "Play Again queues the same pair");
            Tick(4); RunRound(flow);
            Check(S().round == 2 && S().phase == GameFlowPhase.Idle, "Play Again plays one more round");

            Check(flow.QueuePlay(1, PlayMenuRules.Auto, survival, true, 3) && S().playChoice == PlayMenuRules.Auto, "Auto Play queues a drawn pair");
            Tick(4); RunRound(flow);
            Check(S().phase == GameFlowPhase.Choosing && S().automatic, "after an Auto Play round the next draw is queued");
            Tick(1);
            Check(S().pending == GameFlowEffect.ChooseProfile, "the room asks for the next Auto Play draw");
            Check(flow.ChooseCompleted(1, S().operationId, S().attempts, survival, true) && S().phase == GameFlowPhase.Selected &&
                  Math.Abs(S().remaining - PlayMenuRules.AutoRepeatSeconds) < .01, "the next Auto Play game starts 30 s after the match");
            Tick(10);
            Check(flow.CancelPlay(1) && S().phase == GameFlowPhase.Idle && !S().automatic, "CANCEL stops Auto Play and returns to the menu");
            Tick(40);
            Check(S().phase == GameFlowPhase.Idle && S().round == 3, "nothing restarts after Auto Play is cancelled");

            // Q102 STOP AUTO PLAY during a match: back to the lobby now, then the start menu, no next draw.
            Check(flow.QueuePlay(1, PlayMenuRules.AutoPvp, survival, true, 3), "PvP Auto Play queues");
            Tick(4); flow.SceneCompleted(1, S().operationId, GameFlowEffect.LoadGame);
            Check(S().phase == GameFlowPhase.Playing && S().automatic, "PvP Auto Play is in a match");
            Check(flow.StopPlay(1) && !S().automatic && S().playChoice == "" && S().phase == GameFlowPhase.LoadingLobby,
                "STOP during a match ends Auto Play and returns the room to the lobby");
            flow.SceneCompleted(1, S().operationId, GameFlowEffect.ReturnLobby);
            Check(S().phase == GameFlowPhase.Idle && S().playChoice == "", "after STOP the lobby shows the start menu");
            Tick(60);
            Check(S().phase == GameFlowPhase.Idle && S().round == 4, "nothing launches after STOP");
            Check(!flow.StopPlay(1), "STOP does nothing when nothing is running");

            // STOP while the match is still loading: the room lands in the lobby once that load is done.
            Check(flow.QueuePlay(1, PlayMenuRules.AutoSurvival, survival, true, 3), "Survival Auto Play queues");
            Tick(4);
            Check(S().phase == GameFlowPhase.LoadingGame && flow.StopPlay(1) && !S().automatic && S().phase == GameFlowPhase.LoadingGame,
                "STOP while loading keeps the load but ends the cycle");
            flow.SceneCompleted(1, S().operationId, GameFlowEffect.LoadGame);
            Check(flow.ReturnToLobby(1), "the stopped match returns to the lobby once loaded");
            flow.SceneCompleted(1, S().operationId, GameFlowEffect.ReturnLobby);
            Tick(60);
            Check(S().phase == GameFlowPhase.Idle && S().round == 5, "a STOP during loading still leaves the start menu with no next game");

            Check(pairs.Any(p => PlayMenuRules.IsOpener(p.map, p.mode)), "The demo opener is an approved Play pair");
            flow.QueuePlay(1, PlayMenuRules.AutoSurvival, survival, true, 3);
            Check(!flow.RestartPlay(2, true) && !flow.RestartPlay(1, false),
                "Restart requires room authority and a compatible opener");
            Check(flow.RestartPlay(1, true) && S().profileId == PlayMenuRules.OpenerProfile &&
                  S().remaining == 3 && S().playChoice == PlayMenuRules.Auto,
                "Restart replaces the queued pair with the demo opener");
            Tick(4);
            flow.SceneCompleted(1, S().operationId, GameFlowEffect.LoadGame);
            int previousRound = S().round;
            Check(flow.RestartPlay(1, true) && S().phase == GameFlowPhase.LoadingLobby && S().round == previousRound &&
                  S().launchIds.SequenceEqual(new[] { "a", "b" }),
                "Restart returns the same room from an active match without resetting the round counter");
            flow = new RoomGameFlow(S());
            flow.SceneCompleted(1, S().operationId, GameFlowEffect.ReturnLobby);
            Tick(1);
            Check(flow.ChooseCompleted(1, S().operationId, S().attempts, PlayMenuRules.OpenerProfile, true) &&
                  S().playChoice == PlayMenuRules.Auto && S().remaining == 3,
                "A restored restart keeps the short countdown and continues the ordinary rotation afterward");
            Tick(4);
            Check(S().round == previousRound + 1 && S().launchIds.SequenceEqual(new[] { "a", "b" }),
                "The restarted match includes the same room roster");
            RunRound(flow);
            flow.CancelPlay(1);

            Check(!flow.QueuePlay(1, "vip-everywhere", survival, true, 3), "unknown Play choices are refused");
            bool rejected = false;
            try { new RoomGameFlow(new GameFlowState { roomId = "x", authorityTerm = 1, demo = true, playChoice = PlayMenuRules.Auto }); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "a Play choice outside the Play playlist is an invalid snapshot");
        }

        static void RunRound(RoomGameFlow flow)
        {
            var s = flow.State;
            flow.SceneCompleted(1, s.operationId, GameFlowEffect.LoadGame);
            flow.RoundEnded(1, flow.State.round);
            for (int i = 0; i < 20 && flow.State.phase == GameFlowPhase.Results; i++) flow.Tick(1, 1, true, true);
            s = flow.State;
            Check(s.phase == GameFlowPhase.LoadingLobby, "round " + s.round + " returns to the lobby after results");
            flow.SceneCompleted(1, s.operationId, GameFlowEffect.ReturnLobby);
        }
    }
}
