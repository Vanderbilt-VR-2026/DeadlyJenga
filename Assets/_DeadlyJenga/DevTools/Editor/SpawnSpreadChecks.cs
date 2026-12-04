using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Launches real lobby matches with a full population and records where every
    // participant's feet are once the round is Playing. Fails when a spawn misses the
    // structure on a map whose structure is the footing, or when spawns stack up.
    [InitializeOnLoad]
    public static class SpawnSpreadChecks
    {
        const string Key = "SpawnSpreadChecks";
        const int Population = 8;
        // Tidal Circuit's closest separate spawn decks are 7.6 m apart, so "about 8 m" is checked as 7.5 m.
        const float MinimumSpread = 7.5f;
        static string Report => ProjectPath.Report("SpawnSpreadChecks.report.txt");
        static int failures;
        static string context;

        // map:mode:expectation[:sand]. "structure" fails off-block spawns and tight spawns; "sand" also checks lethal sand.
        static readonly string[] Scenarios =
        {
            "mode-twin-caldera:survival:structure",
            "tidal-circuit:demo:structure:sand",
            "tidal-circuit:hill:structure",
            "mode-walled-castle:survival:structure",
        };

        static SpawnSpreadChecks() => EditorApplication.playModeStateChanged += OnState;

        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !ValidationRunGate.TryAcquire(Key))
                throw new InvalidOperationException("The Play Mode validation editor is busy.");
            File.WriteAllText(Report, $"Desktop Play Mode. Normal lobby launch, population {Population}, spawn footing and spread.\n");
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
                var driver = new GameObject("Spawn spread checks");
                Object.DontDestroyOnLoad(driver);
                driver.AddComponent<ApprovedMapMatchDriver>().StartCoroutine(RunAll());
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

        static IEnumerator RunAll()
        {
            Application.runInBackground = true;
            foreach (var scenario in Scenarios)
            {
                context = scenario;
                var parts = scenario.Split(':');
                var steps = new Stack<IEnumerator>();
                steps.Push(Match(parts[0], parts[1], parts[2] == "structure", parts.Length > 3 && parts[3] == "sand"));
                while (steps.Count > 0)
                {
                    object step;
                    try
                    {
                        var sequence = steps.Peek();
                        if (!sequence.MoveNext()) { steps.Pop(); continue; }
                        step = sequence.Current;
                    }
                    catch (Exception e)
                    {
                        Check(false, e.ToString());
                        steps.Clear();
                        break;
                    }
                    if (step is IEnumerator child) steps.Push(child);
                    else yield return step;
                }
            }
            Note($"COMPLETE failures={failures}");
            Debug.Log($"Spawn spread checks finished with {failures} failures. Detailed report: {Report}");
            SessionState.SetInt(Key + "Exit", failures == 0 ? 0 : 2);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Match(string mapId, string modeId, bool structure, bool lethalSand)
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
            var selected = catalog.modes.FirstOrDefault(mode => mode.available && map.SupportsMode(mode.id) && mode.id == modeId);
            if (!Check(selected != null, $"{mapId} supports {modeId}")) yield break;
            int modeIndex = Array.IndexOf(catalog.modes, selected);

            room.SelectMode(modeIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while (room.ModeIndex != modeIndex && Time.realtimeSinceStartup < deadline) yield return null;
            room.SelectMap(mapIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while ((room.MapIndex != mapIndex || room.ModeIndex != modeIndex || !room.CanLaunch) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            if (!Check(room.MapIndex == mapIndex && room.ModeIndex == modeIndex && room.CanLaunch,
                "selected map and mode can launch from lobby")) yield break;

            var setup = room.Setup;
            setup.population = Population;
            setup.hands = 0;
            setup.rules.countdownSeconds = 0;
            setup.rules.automaticDisasters = false;
            setup.rules.roundSeconds = 60;
            room.ConfigureSetup(setup);
            yield return null;
            spawns.Clear();
            MatchModeRuntime.SpawnChosen -= Record;
            MatchModeRuntime.SpawnChosen += Record;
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
                       "active Game session has the selected world and a playing round")) yield break;
            session.SetMenu(false);
            if (session.Social != null) session.Social.VoiceEnabled = false;

            // Spawn points were recorded as the mode chose them (including bots that joined late).
            // Wait until everyone is present and has one, then let the local arrival settle.
            var modes = session.Modes;
            deadline = Time.realtimeSinceStartup + 8;
            while ((Present(modes).Count < Population + 1 || Present(modes).Any(p => !spawns.ContainsKey(p.id))) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            var arrival = session.GetComponent<PlayerSpawnArrival>();
            var player = session.Survivor();
            deadline = Time.realtimeSinceStartup + 20;
            while (player && player.Alive && ((arrival && arrival.Active) || !player.Grounded) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Physics.SyncTransforms();

            var present = Present(modes);
            Note($"mode={modes.Rules.mode}, spawn={modes.Rules.spawn}, island={modes.Rules.island}, participants={present.Count}");
            Check(present.Count >= Population, $"{present.Count} participants present (want at least {Population})");
            var points = new List<(string name, Vector3 point)>();
            int offBlock = 0, unrecorded = 0;
            foreach (var p in present)
            {
                string settled = Footing(p.point, out _);
                if (!spawns.TryGetValue(p.id, out var spawn))
                {
                    unrecorded++;
                    Note($"{(p.bot ? "bot" : "player")} {p.name} NO MODE SPAWN (placed only by bot fill); settled={p.point:F2} on {settled}");
                    continue;
                }
                if (!spawn.block) offBlock++;
                points.Add((p.name, spawn.point));
                Note($"{(p.bot ? "bot" : "player")} {p.name} spawn={spawn.point:F2} on {spawn.surface} (spawns={spawn.count}); settled={p.point:F2} on {settled}");
            }
            float closest = float.PositiveInfinity;
            string pair = "";
            for (int a = 0; a < points.Count; a++)
            for (int b = a + 1; b < points.Count; b++)
            {
                float d = Vector3.Distance(points[a].point, points[b].point);
                if (d < closest) { closest = d; pair = points[a].name + " / " + points[b].name; }
            }
            int tight = 0;
            for (int a = 0; a < points.Count; a++)
                if (points.Where((other, b) => b != a).Any(other => Vector3.Distance(other.point, points[a].point) < MinimumSpread)) tight++;
            string summary = $"spawn-time closest pair {closest:F2} m ({pair}); {tight}/{points.Count} have a neighbour under {MinimumSpread} m; " +
                $"{offBlock}/{points.Count} spawns off Block; {unrecorded} without a mode spawn";
            if (structure)
            {
                Check(unrecorded == 0, $"every participant got a mode spawn ({unrecorded} placed only by bot fill)");
                Check(offBlock == 0, $"every spawn-time point stands on a Block collider ({offBlock} off it)");
                Check(closest >= MinimumSpread, "spawns are spread: " + summary);
            }
            else Note("information only: " + summary);
            if (lethalSand) yield return CheckLethalSand(modes, session.Survivor(), Services.World);
            MatchModeRuntime.SpawnChosen -= Record;
            modes.ReturnToLobby();
            deadline = Time.realtimeSinceStartup + 45;
            while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(IslandLobby.Current && Services.Session is IslandLobby, "match returns through the real lobby flow");
        }

        // Latest mode spawn per actor id, with its footing judged at the moment it was chosen.
        static readonly Dictionary<string, (Vector3 point, string surface, bool block, int count)> spawns = new();
        static void Record(string id, Vector3 point)
        {
            Physics.SyncTransforms();
            string surface = Footing(point, out bool block);
            int count = spawns.TryGetValue(id, out var old) ? old.count + 1 : 1;
            spawns[id] = (point, surface, block, count);
        }

        // Tidal Circuit's sand is deadly ground: a survivor standing on it is eliminated, as by water.
        static IEnumerator CheckLethalSand(MatchModeRuntime modes, CastleSurvivor player, IWorldQuery world)
        {
            Check(modes.Rules.island != IslandRule.Walkable, $"demo island rule is {modes.Rules.island}, not Walkable");
            int mask = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            var bounds = world.PlayableBounds;
            Vector3 sand = default;
            bool found = false;
            for (float x = bounds.min.x + 2; x < bounds.max.x - 2 && !found; x += 1.5f)
            for (float z = bounds.min.z + 2; z < bounds.max.z - 2 && !found; z += 1.5f)
            {
                if (!Physics.Raycast(new Vector3(x, bounds.max.y + 20, z), Vector3.down, out var hit, bounds.size.y + 60, mask, QueryTriggerInteraction.Ignore))
                    continue;
                if (!hit.collider.TryGetComponent<ILethalGround>(out _) || hit.normal.y < .85f || hit.point.y < world.WaterHeight(hit.point) + .15f)
                    continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * .45f, hit.point + Vector3.up * 1.7f, .35f, mask, QueryTriggerInteraction.Ignore))
                    continue;
                sand = hit.point; found = true;
            }
            if (!Check(found, "found dry sand marked as lethal ground")) yield break;
            bool eliminated = false;
            void OnEliminated(GameObject target, GameObject source) => eliminated |= target == player.gameObject;
            GameEvents.Eliminated += OnEliminated;
            float started = Time.realtimeSinceStartup;
            try
            {
                player.Teleport(sand + Vector3.up * .1f, Quaternion.identity);
                while (!eliminated && Time.realtimeSinceStartup < started + 8) yield return null;
            }
            finally { GameEvents.Eliminated -= OnEliminated; }
            Check(eliminated, $"survivor placed on sand at {sand:F2} is eliminated ({Time.realtimeSinceStartup - started:F2}s wall)");
        }

        static List<(string id, string name, bool bot, Vector3 point)> Present(MatchModeRuntime modes)
        {
            var list = new List<(string, string, bool, Vector3)>();
            foreach (var frame in modes.Frame.players)
            {
                if (frame == null || !frame.alive || frame.role == "hand" || frame.role == "spectator") continue;
                var actor = modes.FindActor(frame.id);
                if (actor == null) continue;
                list.Add((frame.id, frame.name, actor.IsBot, actor.transform.position));
            }
            return list;
        }

        static string Footing(Vector3 feet, out bool block)
        {
            block = false;
            // Surface-layer survivor contact proxies are skipped so the ray reaches what is really underneath.
            int mask = (1 << Layers.Block) | 1;
            if (!Physics.Raycast(feet + Vector3.up * .3f, Vector3.down, out var hit, 1.3f, mask, QueryTriggerInteraction.Ignore))
                return "nothing within 1 m";
            var owner = hit.collider.attachedRigidbody;
            block = hit.collider.gameObject.layer == Layers.Block || owner && owner.gameObject.layer == Layers.Block;
            return $"{hit.collider.name} ({LayerMask.LayerToName(hit.collider.gameObject.layer)}, y={hit.point.y:F2})";
        }
    }
}
