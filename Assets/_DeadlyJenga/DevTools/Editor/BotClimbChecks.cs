using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Playtest Q05: survival bots on Ragnarok vaulted but never climbed.
    // One real Survival match on Ragnarok. After the round starts: ask the bots' climb test about every rock face
    // (old rule vs current), then watch the bots for 60 s and count real climbs.
    [InitializeOnLoad]
    public static class BotClimbChecks
    {
        const string Key = "BotClimbChecks.Pending";
        const string FailKey = "BotClimbChecks.Failures";
        const string Report = "Logs/Validation/BotClimbChecks.txt";
        const string MapId = "mode-twin-caldera";
        const float WatchSeconds = 60;

        static double wallStarted;
        static int lastFrame = -1;
        static float started = -1;
        static readonly Dictionary<CastleBotBrain, Stat> stats = new Dictionary<CastleBotBrain, Stat>();
        sealed class Stat { public float climbSeconds, startY, maxY; public int climbs, vaults, jumps; }

        static BotClimbChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    wallStarted = EditorApplication.timeSinceStartup;
                    lastFrame = -1; started = -1; stats.Clear();
                    EditorApplication.update += Tick;
                }
                else if (state == PlayModeStateChange.EnteredEditMode)
                {
                    EditorApplication.update -= Tick;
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
            File.WriteAllText(Report, "BotClimbChecks " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + "\n");
            SessionState.SetInt(FailKey, 0);
            try
            {
                var catalog = IslandLobbyCatalog.Runtime(Resources.Load<IslandLobbyCatalog>("IslandLobby/Catalog"));
                var map = catalog ? catalog.maps.FirstOrDefault(m => m != null && m.id == MapId) : null;
                if (map == null) throw new InvalidOperationException("Ragnarok missing from the lobby catalog");
                SessionState.SetBool(Key, true);
                EditorSceneManager.OpenScene(string.IsNullOrWhiteSpace(map.scenePath) ? ProjectPath.Find("Game.unity") : map.scenePath);
                EditorApplication.EnterPlaymode();
            }
            catch (Exception error)
            {
                Check(false, "setup: " + error.Message);
                SessionState.SetBool(Key, false);
                Log("\nRESULT FAIL");
                Complete(1);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Choices()
        {
            if (!SessionState.GetBool(Key, false)) return;
            MatchSetup.FromLobby = false;
            MatchSetup.StartLocalSession = false;
            MatchChoices.ModeId = "survival";
            MatchChoices.MapId = MapId;
            MatchChoices.BotTarget = 0;
            MatchChoices.HandCount = 0;
            UnityEngine.Random.InitState(505);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                if (EditorApplication.timeSinceStartup - wallStarted > 300) throw new TimeoutException("check ran over 300 s");
                var session = Services.Session as CastlePlaySession;
                var runtime = MatchRuntime.Current as MatchModeRuntime;
                if (!session || !session.Bots() || !runtime || !(Services.World is CastleGenerator) ||
                    EditorApplication.timeSinceStartup - wallStarted < 4 || runtime.Frame?.phase != RoundPhase.Playing) return;
                if (started < 0)
                {
                    Begin(session, runtime);
                    return;
                }
                if (Time.time - started < 1.5f) return;
                if (Time.time - started < 1.6f && !probed) { probed = true; ClimbProbe(stats.Keys.First(b => b).Motor); }
                foreach (var pair in stats)
                {
                    var bot = pair.Key; if (!bot || !bot.Motor) continue;
                    var s = pair.Value;
                    if (bot.Motor.Climbing) s.climbSeconds += Time.deltaTime;
                    s.maxY = Mathf.Max(s.maxY, bot.transform.position.y);
                    s.climbs = Mathf.Max(s.climbs, bot.Climbs);
                    s.vaults = Mathf.Max(s.vaults, bot.Motor.VaultCount);
                    s.jumps = Mathf.Max(s.jumps, bot.Jumps);
                }
                if (Time.time - started < WatchSeconds + 1.5f) return;
                Finish();
            }
            catch (Exception error)
            {
                Check(false, "play: " + error);
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
            }
        }

        static bool probed;
        static IBotObjectives previousObjectives;
        static readonly List<(Vector3 start, Vector3 end, bool wide)> links = new List<(Vector3, Vector3, bool)>();
        static void Begin(CastlePlaySession session, MatchModeRuntime runtime)
        {
            probed = false;
            links.Clear();
            var rules = runtime.Rules;
            Log($"MATCH map={MatchChoices.MapId} mode={rules.mode} phase={runtime.Frame.phase} island={rules.island} canClimb={rules.canClimb}");
            Check(rules.mode == GameModeKind.Survival, "running an actual Survival match");
            session.SurvivorBots.AutoFill = false;
            session.SurvivorBots.Clear();
            session.HandBots.Clear();
            if (session.Social != null) session.Social.VoiceEnabled = false;
            for (int i = 0; i < 8; i++)
            {
                var bot = session.Bots().SpawnBot();
                if (!bot) continue;
                bot.diagnostics = true;
                stats[bot] = new Stat { startY = bot.transform.position.y, maxY = bot.transform.position.y };
            }
            Check(stats.Count == 8, "spawned survival bots " + stats.Count);
            started = Time.time;
        }

        // Every rock face a bot could stand beside: does the old rule link it, and does the current ClimbLink?
        static void ClimbProbe(CastleSurvivor motor)
        {
            var map = (CastleGenerator)Services.World;
            int tried = 0, oldLinked = 0, nowLinked = 0, wide = 0, wideNow = 0;
            var examples = new List<string>();
            Vector3[] sides = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            foreach (var body in map.Bodies)
            {
                if (!body) continue;
                var shape = body.GetComponent<Collider>();
                if (!shape) continue;
                var b = shape.bounds;
                if (!Physics.Raycast(new Vector3(b.center.x, b.max.y + 1, b.center.z), Vector3.down, out var top, b.size.y + 2,
                        CastleBotNavigation.QueryMask, QueryTriggerInteraction.Ignore) || top.rigidbody != body) continue;
                foreach (var side in sides)
                {
                    Vector3 outside = b.center + side * (Vector3.Scale(b.extents, side).magnitude + motor.Capsule.radius + .15f);
                    if (!Physics.Raycast(new Vector3(outside.x, top.point.y - .3f, outside.z), Vector3.down, out var floor, 12,
                            CastleBotNavigation.QueryMask, QueryTriggerInteraction.Ignore)) continue;
                    float rise = top.point.y - floor.point.y;
                    if (rise < 1.2f || rise > 12) continue;
                    tried++;
                    Vector3 start = floor.point, end = top.point;
                    float reach = motor.Capsule.radius + .48f * motor.playerScale;
                    bool isWide = Vector3.ProjectOnPlane(end - start, Vector3.up).magnitude > Mathf.Max(2, reach + 1);
                    bool now = CastleBotNavigation.ClimbLink(motor, start, end, out _, out var landing);
                    if (now) nowLinked++;
                    if (isWide) { wide++; if (now) wideNow++; }
                    else if (now) oldLinked++;
                    if (now && start.y > Services.World.WaterHeight(start) + .5f) links.Add((start, end, isWide));
                    if (isWide && now && examples.Count < 6) examples.Add($"  {body.name} rise={rise:F2} from={start:F2} lands {landing:F2}, then walks to {end:F2}");
                }
            }
            Log($"CLIMB PROBE faces tried={tried} linked now={nowLinked} (old 2 m rule would allow {oldLinked})");
            Log($"  wide tops (refused by the old 2 m rule)={wide} now linked={wideNow}");
            foreach (var line in examples) Log(line);
            Check(tried > 0, "climb probe found rock faces to test");
            Check(wideNow > 0, "some wide-top climbs refused by the old rule now link");

            // Spawned bots start on top of the structures and have nothing to climb. Stand each at the foot of a
            // linked face (half wide tops, half narrow) and send it to the top; the bot's own planner picks the route.
            // As in NpcRouteChecks, mode objectives step aside so the journey target is the bot's only goal.
            previousObjectives = BotObjectives.Current;
            BotObjectives.Current = null;
            var wides = links.Where(l => l.wide).ToList();
            var narrows = links.Where(l => !l.wide).ToList();
            int i = 0;
            foreach (var bot in stats.Keys.Where(b => b).ToArray())
            {
                var pool = (i % 2 == 0 && wides.Count > 0) || narrows.Count == 0 ? wides : narrows;
                if (pool.Count == 0) break;
                var link = pool[(i * 37) % pool.Count];
                bot.Motor.Teleport(link.start + Vector3.up * .035f, Quaternion.LookRotation(Vector3.ProjectOnPlane(link.end - link.start, Vector3.up)));
                bot.SetJourneyDestination(link.end, WatchSeconds);
                var s = stats[bot]; s.startY = s.maxY = link.start.y;
                Log($"  {bot.name} sent from {link.start:F2} to {link.end:F2} ({(link.wide ? "wide top" : "narrow top")})");
                i++;
            }
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            if (BotObjectives.Current == null) BotObjectives.Current = previousObjectives;
            int climbers = 0, climbs = 0, vaults = 0;
            foreach (var pair in stats)
            {
                var s = pair.Value;
                if (s.climbSeconds > .5f && s.maxY > s.startY + 1) climbers++;
                climbs += s.climbs; vaults += s.vaults;
                Log(FormattableString.Invariant($"BOT {(pair.Key ? pair.Key.name : "gone")} climbs={s.climbs} climbSeconds={s.climbSeconds:F1} vaults={s.vaults} jumps={s.jumps} startY={s.startY:F1} maxY={s.maxY:F1} last={(pair.Key ? pair.Key.LastRouteChange : "")}"));
            }
            Log($"SURVIVAL {WatchSeconds}s bots={stats.Count} bots that climbed={climbers} climbs={climbs} vaults={vaults}");
            Check(climbs > 0 || climbers > 0, "Q05 survival bots actually climbed on Ragnarok");
            EditorApplication.ExitPlaymode();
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
