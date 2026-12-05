using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype.EditorTools
{
    // Edit-mode check for the Play menu (Q08): approved-only Play pairs, Auto Play draws,
    // the manual 3 s start, cancel, Play Again and the 30 s Auto Play repeat.
    // Batch: -executeMethod DeadlyJenga.CastlePrototype.EditorTools.PlayMenuChecks.Run
    public static class PlayMenuChecks
    {
        static readonly StringBuilder report = new StringBuilder();
        static int failures;

        sealed class Pair { public string map, mode; public override string ToString() => mode + "/" + map; }

        [MenuItem("Tools/Deadly Jenga/Checks/Play Menu")]
        public static void Run()
        {
            report.Clear(); failures = 0;
            report.AppendLine("PlayMenuChecks " + DateTime.Now.ToString("s"));
            try
            {
                var pairs = CatalogPairs();
                CheckPairs(pairs);
                CheckExtinctionSchedule();
                CheckAutoPlay(pairs);
                CheckFlow(pairs);
            }
            catch (Exception e) { Fail("exception " + e); }
            report.AppendLine(failures == 0 ? "RESULT PASS" : "RESULT FAIL " + failures);
            File.WriteAllText(ProjectPath.Report("PlayMenuChecks.report.txt"), report.ToString());
            int code = failures == 0 ? 0 : 2;
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
            }
            else if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Check(bool ok, string what) { report.AppendLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }
        static void Fail(string what) => Check(false, what);

        static List<Pair> CatalogPairs()
        {
            var source = Resources.Load<IslandLobbyCatalog>("IslandLobby/Catalog");
            Check(source, "lobby catalog loads");
            var catalog = IslandLobbyCatalog.Runtime(source);
            var pairs = (from mode in catalog.modes from map in catalog.maps
                         where PlayMenuRules.Offers(map, mode) select new Pair { map = map.id, mode = mode.id }).ToList();
            report.AppendLine("INFO Play pairs (" + pairs.Count + "): " + string.Join(", ", pairs));

            // Egyptian Cowboy: present in the catalog and In Development; Play adds it once Core approves it.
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
            Check(!pairs.Any(p => p.map == "workshop-under-the-tree" || p.map == "mode-tickets"),
                "the old non-approved Play maps (Underneath the Tree, Last Stand Citadel) are gone");
            Check(pairs.All(p => p.mode == "survival" || p.mode == "teamtickets" || p.mode == "vip"),
                "Play modes are Survival, Team Elimination and VIP");
            Check(pairs.Any(p => p.map == "mode-walled-castle" && p.mode == "vip"),
                "VIP is offered on the approved Castle map");
            Check(pairs.Where(p => p.map == "fossil-basin").All(p => p.mode == "survival"), "Extinction Event is Survival only");
            foreach (var map in new[] { "castle", "block-spires", "tidal-circuit", "fossil-basin", "mode-tycoon",
                         "mode-walled-castle", "mode-twin-caldera", "mode-gingerbread-kingdom", "mode-needlefrost-keep" })
                Check(pairs.Any(p => p.map == map && p.mode == "survival"), "Survival is offered on " + map);
            Check(pairs.Any(p => p.mode == "teamtickets"), "Team Elimination is offered");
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
        }

        static void CheckAutoPlay(List<Pair> pairs)
        {
            var maps = pairs.Select(p => p.map).Distinct().ToList();
            var mapCount = new Dictionary<string, int>(); var familyOnMixed = new Dictionary<string, int>();
            const int draws = 4000;
            for (int i = 0; i < draws; i++)
            {
                var pick = PlayMenuRules.Pick(pairs, p => p.map, p => p.mode, PlayMenuRules.Auto, "room/" + i);
                if (pick == null) { Fail("Auto Play drew nothing"); return; }
                mapCount[pick.map] = mapCount.TryGetValue(pick.map, out var c) ? c + 1 : 1;
                if (pairs.Count(p => p.map == pick.map) > 1)
                {
                    string family = PlayMenuRules.Family(pick.mode);
                    familyOnMixed[family] = familyOnMixed.TryGetValue(family, out var f) ? f + 1 : 1;
                }
            }
            float expected = draws / (float)maps.Count;
            Check(maps.All(m => mapCount.TryGetValue(m, out var n) && Mathf.Abs(n - expected) < expected * .25f),
                "Auto Play draws each map about equally: " + string.Join(", ", maps.Select(m => m + "=" + (mapCount.TryGetValue(m, out var n) ? n : 0))));
            int pvp = familyOnMixed.TryGetValue(PlayMenuRules.Pvp, out var a) ? a : 0, survival = familyOnMixed.TryGetValue(PlayMenuRules.Survival, out var b) ? b : 0;
            float share = pvp / (float)Mathf.Max(1, pvp + survival);
            Check(share > .44f && share < .56f, $"on maps with both, PvP vs Survival is about 50/50 (PvP {pvp}, Survival {survival})");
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
                humanIds = new[] { "a" }, playlistIds = new[] { "a" }, timings = new GameFlowTimings { selection = 30, sceneTimeout = 75 } };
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
            Check(S().phase == GameFlowPhase.LoadingGame && S().round == 1 && S().profileId == survival, "manual pair loads after 3 s");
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
