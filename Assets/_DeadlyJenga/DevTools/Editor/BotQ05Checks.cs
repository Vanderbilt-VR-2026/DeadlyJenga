using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Bots and lethal sand on Tidal Circuit, in the priority modes (VIP, Last Team Standing, Survival).
    // Each mode is a real match: wait for the round to start, let the match give a bot its rules, then ask
    // the bot's own navigation whether it would land on or walk onto the lethal sand.
    [InitializeOnLoad]
    public static class BotQ05Checks
    {
        const string Key = "BotQ05Checks.Pending";
        const string FailKey = "BotQ05Checks.Failures";
        const string IndexKey = "BotQ05Checks.Index";
        const string Report = "Logs/Validation/BotQ05Checks.txt";
        const string MapId = "tidal-circuit";
        static readonly string[] Modes = { "vip", "teamtickets", "survival" };
        const float WatchSeconds = 20;

        static double wallStarted;
        static int lastFrame = -1, stage;
        static float stageTime;
        static CastleBotBrain probe;
        static readonly Dictionary<CastleBotBrain, int> sandFrames = new Dictionary<CastleBotBrain, int>();

        static BotQ05Checks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    wallStarted = EditorApplication.timeSinceStartup;
                    lastFrame = -1; stage = 0; probe = null; sandFrames.Clear();
                    EditorApplication.update += Tick;
                }
                else if (state == PlayModeStateChange.EnteredEditMode)
                {
                    EditorApplication.update -= Tick;
                    int next = SessionState.GetInt(IndexKey, 0) + 1;
                    if (next < Modes.Length)
                    {
                        SessionState.SetInt(IndexKey, next);
                        EditorApplication.delayCall += Open;
                        return;
                    }
                    SessionState.SetBool(Key, false);
                    int failures = SessionState.GetInt(FailKey, 0);
                    Log($"\nRESULT {(failures == 0 ? "PASS" : "FAIL")} failures={failures}");
                    EditorApplication.delayCall += () => Complete(failures == 0 ? 0 : 1);
                }
            };
        }

        public static void Run()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "BotQ05Checks " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + "\n");
            SessionState.SetInt(FailKey, 0);
            SessionState.SetInt(IndexKey, 0);
            try
            {
                if (Map() == null) throw new InvalidOperationException(MapId + " missing from the lobby catalog");
                SessionState.SetBool(Key, true);
                Open();
            }
            catch (Exception error)
            {
                Check(false, "setup: " + error.Message);
                SessionState.SetBool(Key, false);
                Log("\nRESULT FAIL");
                Complete(1);
            }
        }

        static IslandLobbyCatalog.Map Map()
        {
            var catalog = IslandLobbyCatalog.Runtime(Resources.Load<IslandLobbyCatalog>("IslandLobby/Catalog"));
            return catalog ? catalog.maps.FirstOrDefault(m => m != null && m.id == MapId) : null;
        }

        static string ModeId => Modes[SessionState.GetInt(IndexKey, 0)];

        static void Open()
        {
            var map = Map();
            Log($"\nMODE {ModeId} supported={map.SupportsMode(ModeId)}");
            EditorSceneManager.OpenScene(string.IsNullOrWhiteSpace(map.scenePath) ? ProjectPath.Find("Game.unity") : map.scenePath);
            EditorApplication.EnterPlaymode();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Choices()
        {
            if (!SessionState.GetBool(Key, false)) return;
            MatchSetup.FromLobby = false;
            MatchSetup.StartLocalSession = false;
            MatchChoices.ModeId = ModeId;
            MatchChoices.MapId = MapId;
            MatchChoices.BotTarget = 6;
            MatchChoices.HandCount = 0;
            UnityEngine.Random.InitState(505);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                if (EditorApplication.timeSinceStartup - wallStarted > 150) throw new TimeoutException("mode " + ModeId + " ran over 150 s");
                var session = Services.Session as CastlePlaySession;
                var runtime = MatchRuntime.Current as MatchModeRuntime;
                if (!session || !session.Bots() || !runtime || Services.World == null ||
                    EditorApplication.timeSinceStartup - wallStarted < 4) return;
                if (stage == 0)
                {
                    if (runtime.Frame?.phase != RoundPhase.Playing) return;
                    if (session.Social != null) session.Social.VoiceEnabled = false;
                    probe = session.Bots().SpawnBot();
                    if (!probe) throw new InvalidOperationException("could not spawn a survivor bot");
                    stage = 1; stageTime = Time.time;
                    return;
                }
                if (stage == 1)
                {
                    // The match hands rules to new actors on its next frames; give it a moment, as a real join would.
                    if (Time.time - stageTime < 1.5f) return;
                    Sand(runtime);
                    stage = 2; stageTime = Time.time;
                    return;
                }
                foreach (var bot in UnityEngine.Object.FindObjectsByType<CastleBotBrain>(FindObjectsSortMode.None))
                {
                    var floor = bot.Motor ? bot.Motor.StandingSurface : null;
                    if (bot.Motor && bot.Motor.Grounded && floor && floor.GetComponentInParent<ILethalGround>() != null)
                        sandFrames[bot] = sandFrames.TryGetValue(bot, out int n) ? n + 1 : 1;
                }
                if (Time.time - stageTime < WatchSeconds) return;
                int bots = UnityEngine.Object.FindObjectsByType<CastleBotBrain>(FindObjectsSortMode.None).Length;
                Log($"LIVE {ModeId} {WatchSeconds}s bots={bots} bots that stood on lethal sand={sandFrames.Count} " +
                    string.Join(" ", sandFrames.Select(p => (p.Key ? p.Key.name : "gone") + ":" + p.Value + "f")) +
                    " (informational: pushes and disasters can also put bots there)");
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
            }
            catch (Exception error)
            {
                Check(false, ModeId + " play: " + error);
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
            }
        }

        static void Sand(MatchModeRuntime runtime)
        {
            var motor = probe.Motor;
            var rules = runtime.RulesFor(probe.gameObject);
            var avoid = typeof(CastleSurvivor).GetProperty("AvoidIslandFooting", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            var motorRules = typeof(CastleSurvivor).GetField("modeRules", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(motor) as ModeRules;
            Log($"MATCH {ModeId} runtimeMode={runtime.Rules.mode} phase={runtime.Frame.phase} island={rules?.island} " +
                $"motorRules={(motorRules != null ? motorRules.island.ToString() : "none")} avoidIsland={avoid?.GetValue(motor)} sinking={motor.Sinking}");
            Check(rules != null && rules.island != IslandRule.Walkable, ModeId + ": island rule is not walkable");
            Check(motorRules != null, ModeId + ": the bot's motor has match rules");

            // The map's own sand (sinking island ground since 0d6fc56c, plus anything marked ILethalGround):
            // every open top point must be refused as a landing.
            int sampled = 0, refused = 0;
            var lethal = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).OfType<ILethalGround>()
                .Cast<MonoBehaviour>().SelectMany(m => m.GetComponentsInChildren<Collider>())
                .Concat(UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Where(c => c.name == "Sand lobes and submerged channels"))
                .Where(c => c && c.enabled).Distinct().ToArray();
            foreach (var shape in lethal)
            {
                var b = shape.bounds;
                for (int x = 1; x < 12; x++)
                for (int z = 1; z < 12; z++)
                {
                    var from = new Vector3(Mathf.Lerp(b.min.x, b.max.x, x / 12f), b.max.y + 2, Mathf.Lerp(b.min.z, b.max.z, z / 12f));
                    if (!Physics.Raycast(from, Vector3.down, out var hit, b.size.y + 4, CastleBotNavigation.QueryMask, QueryTriggerInteraction.Ignore) ||
                        hit.collider != shape || hit.normal.y < .5f) continue;
                    sampled++;
                    if (!CastleBotNavigation.Landing(motor, hit.point, out _)) refused++;
                }
            }
            Log($"  sand colliders={lethal.Length} sand points sampled={sampled} refused={refused}");
            Check(sampled > 0 && refused == sampled, ModeId + ": bot refuses every sampled open point of the map's sand");

            // A clean pair of pads far from the map: ordinary next to lethal.
            var origin = Services.World.Center + new Vector3(400, 30, 400);
            GameObject Pad(string name, Vector3 at, bool deadly)
            {
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.name = name;
                pad.layer = Layers.Surface;
                pad.transform.position = at;
                pad.transform.localScale = new Vector3(3, 1, 3);
                pad.AddComponent<Rigidbody>().isKinematic = true;
                if (deadly) pad.AddComponent<UnderneathTreeLethalFloor>();
                return pad;
            }
            var safe = Pad("Q05 safe pad", origin, false);
            var sand = Pad("Q05 lethal pad", origin + Vector3.right * 3, true);
            Physics.SyncTransforms();
            Vector3 safeTop = origin + Vector3.up * .5f, sandTop = safeTop + Vector3.right * 3;
            Check(CastleBotNavigation.Landing(motor, safeTop, out _), ModeId + " control: bot may land on an ordinary pad");
            Check(!CastleBotNavigation.Landing(motor, sandTop, out _), ModeId + ": bot refuses to land on a lethal pad");
            Check(CastleBotNavigation.Walkable(motor, safeTop + Vector3.left * .6f, safeTop + Vector3.right * .6f), ModeId + " control: bot may walk across the ordinary pad");
            Check(!CastleBotNavigation.Walkable(motor, safeTop, sandTop), ModeId + ": bot refuses to walk from a block onto lethal ground");
            UnityEngine.Object.Destroy(safe);
            UnityEngine.Object.Destroy(sand);
        }

        static void Check(bool pass, string label)
        {
            Log((pass ? "PASS " : "FAIL ") + label);
            if (!pass) SessionState.SetInt(FailKey, SessionState.GetInt(FailKey, 0) + 1);
        }

        static void Log(string text) => File.AppendAllText(Report, text + "\n");

        static void Complete(int result)
        {
            if (string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", ""))) EditorApplication.Exit(result);
            else File.WriteAllText("Logs/Warm/exit.txt", result.ToString(CultureInfo.InvariantCulture));
        }
    }
}
