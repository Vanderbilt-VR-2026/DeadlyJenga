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
        const float MinimumSpread = 8f;
        static string Report => ProjectPath.Report("SpawnSpreadChecks.report.txt");
        static int failures;
        static string context;

        // map:mode:expectation. "structure" fails off-block feet and tight spawns; "info" only records.
        static readonly string[] Scenarios =
        {
            "mode-twin-caldera:survival:structure",
            "tidal-circuit:demo:structure",
            "tidal-circuit:hill:structure",
            "mode-walled-castle:survival:info",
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
                steps.Push(Match(parts[0], parts[1], parts[2] == "structure"));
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

        static IEnumerator Match(string mapId, string modeId, bool structure)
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

            // Bots can join over a few frames; take the snapshot once everyone is present.
            var modes = session.Modes;
            // Population may or may not count the local player, so accept either once settled.
            deadline = Time.realtimeSinceStartup + 6;
            while (Present(modes).Count < Population + 1 && Time.realtimeSinceStartup < deadline) yield return null;
            yield return null;
            Physics.SyncTransforms();

            var world = Services.World;
            var feet = Present(modes);
            Note($"mode={modes.Rules.mode}, spawn={modes.Rules.spawn}, island={modes.Rules.island}, participants={feet.Count}");
            Check(feet.Count >= Population, $"{feet.Count} participants present (want at least {Population})");
            int offBlock = 0;
            foreach (var (name, bot, point) in feet)
            {
                string surface = Footing(point, out bool block);
                if (!block) offBlock++;
                Note($"{(bot ? "bot" : "player")} {name} feet={point:F2} on {surface}");
            }
            float closest = float.PositiveInfinity;
            string pair = "";
            for (int a = 0; a < feet.Count; a++)
            for (int b = a + 1; b < feet.Count; b++)
            {
                float d = Vector3.Distance(feet[a].point, feet[b].point);
                if (d < closest) { closest = d; pair = feet[a].name + " / " + feet[b].name; }
            }
            int tight = 0;
            for (int a = 0; a < feet.Count; a++)
                if (feet.Where((other, b) => b != a).Any(other => Vector3.Distance(other.point, feet[a].point) < MinimumSpread)) tight++;
            string summary = $"closest pair {closest:F2} m ({pair}); {tight}/{feet.Count} have a neighbour under {MinimumSpread} m; " +
                $"{offBlock}/{feet.Count} off the structure";
            if (structure)
            {
                Check(offBlock == 0, $"every spawn stands on the structure ({offBlock} off it)");
                Check(closest >= MinimumSpread, "spawns are spread: " + summary);
            }
            else Note("information only (Walled Castle courtyard vs structure is Evan's decision): " + summary);

            modes.ReturnToLobby();
            deadline = Time.realtimeSinceStartup + 45;
            while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(IslandLobby.Current && Services.Session is IslandLobby, "match returns through the real lobby flow");
        }

        static List<(string name, bool bot, Vector3 point)> Present(MatchModeRuntime modes)
        {
            var list = new List<(string, bool, Vector3)>();
            foreach (var frame in modes.Frame.players)
            {
                if (frame == null || !frame.alive || frame.role == "hand" || frame.role == "spectator") continue;
                var actor = modes.FindActor(frame.id);
                if (actor == null) continue;
                list.Add((frame.name, actor.IsBot, actor.transform.position));
            }
            return list;
        }

        static string Footing(Vector3 feet, out bool block)
        {
            block = false;
            int mask = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            if (!Physics.Raycast(feet + Vector3.up * .3f, Vector3.down, out var hit, 1.3f, mask, QueryTriggerInteraction.Ignore))
                return "nothing within 1 m";
            var owner = hit.collider.attachedRigidbody;
            block = hit.collider.gameObject.layer == Layers.Block || owner && owner.gameObject.layer == Layers.Block;
            return $"{hit.collider.name} ({LayerMask.LayerToName(hit.collider.gameObject.layer)}, y={hit.point.y:F2})";
        }
    }
}
