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
    // Playtest Q05/Q06 plus lethal sand: one batch check.
    // 1. PvP switch (pure logic).  2. Ragnarok survival match with real bots: climbs, vaults and why climb links fail.
    // 3. Bots refuse lethal ground.  4. Demo with PvP off: a real hit between two bots deals no damage.
    [InitializeOnLoad]
    public static class BotQ05Checks
    {
        const string Key = "BotQ05Checks.Pending";
        const string FailKey = "BotQ05Checks.Failures";
        const string RagnarokOnly = "BotQ05Checks.RagnarokOnly";
        const string Report = "Logs/Validation/BotQ05Checks.txt";
        const string MapId = "mode-twin-caldera";
        const float WatchSeconds = 50;

        static double wallStarted;
        static float started = -1;
        static int lastFrame = -1;
        static int spawnRevision;
        static bool footingChecked;
        static List<CastleBotBrain> bots = new List<CastleBotBrain>();
        static Dictionary<CastleBotBrain, Stat> stats = new Dictionary<CastleBotBrain, Stat>();
        sealed class Stat { public float climbSeconds, startY, maxY; public int climbs, vaults, jumps, failures; public string last; }

        static BotQ05Checks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    wallStarted = EditorApplication.timeSinceStartup;
                    started = -1; lastFrame = -1; footingChecked = false; bots.Clear(); stats.Clear();
                    EditorApplication.update += Tick;
                }
                else if (state == PlayModeStateChange.EnteredEditMode)
                {
                    EditorApplication.update -= Tick;
                    SessionState.SetBool(Key, false);
                    SessionState.EraseBool(RagnarokOnly);
                    int failures = SessionState.GetInt(FailKey, 0);
                    Log($"\nRESULT {(failures == 0 ? "PASS" : "FAIL")} failures={failures}");
                    EditorApplication.delayCall += () => Complete(failures == 0 ? 0 : 1);
                }
            };
        }

        public static void Run() => Start(false);
        public static void RunRagnarok() => Start(true);

        static void Start(bool ragnarokOnly)
        {
            SessionState.SetBool(RagnarokOnly, ragnarokOnly);
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "BotQ05Checks " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + "\n");
            SessionState.SetInt(FailKey, 0);
            try
            {
                if (!ragnarokOnly) PvpLogic();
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
                SessionState.EraseBool(RagnarokOnly);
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

        static void PvpLogic()
        {
            ModeRules Rules(GameModeKind mode, bool ff, int teams) => new ModeRules { mode = mode, friendlyFire = ff, teamCount = teams, punchEnabled = true };
            Check(!ModeBotTactics.PlayersMayHarmEachOther(Rules(GameModeKind.Demo, false, 1)), "Q06 Demo, PvP off: players and bots may not harm each other");
            Check(ModeBotTactics.PlayersMayHarmEachOther(Rules(GameModeKind.Demo, true, 1)), "Q06 Demo, PvP on: harm allowed");
            Check(ModeBotTactics.PlayersMayHarmEachOther(Rules(GameModeKind.Demo, false, 2)), "Q06 team Demo keeps the team friendly-fire rule");
            Check(ModeBotTactics.PlayersMayHarmEachOther(Rules(GameModeKind.Survival, false, 1)), "Q06 Survival unchanged");
            Check(ModeBotTactics.PublicRelationship(GameModeKind.Demo, false, false, -1, -1, false, false) == BotRelationship.Neutral,
                "Q06 Demo bots see each other as Neutral when punches are not permitted");
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                if (EditorApplication.timeSinceStartup - wallStarted > 240) throw new TimeoutException("check ran over 240 s");
                if (started < 0)
                {
                    if (EditorApplication.timeSinceStartup - wallStarted < 4) return;
                    Begin();
                    return;
                }
                CheckLiveFooting();
                foreach (var bot in bots)
                {
                    if (!bot) continue;
                    var s = stats[bot];
                    if (bot.Motor.Climbing) s.climbSeconds += Time.deltaTime;
                    s.maxY = Mathf.Max(s.maxY, bot.transform.position.y);
                    s.climbs = Mathf.Max(s.climbs, bot.Climbs);
                    s.vaults = Mathf.Max(s.vaults, bot.Motor.VaultCount);
                    s.jumps = Mathf.Max(s.jumps, bot.Jumps);
                    s.failures = Mathf.Max(s.failures, bot.RouteFailures);
                    if (!string.IsNullOrEmpty(bot.LastRouteChange)) s.last = bot.LastRouteChange;
                }
                if (Time.time - started < WatchSeconds) return;
                Finish();
            }
            catch (Exception error)
            {
                Check(false, "play: " + error);
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
            }
        }

        static void Begin()
        {
            var session = Services.Session as CastlePlaySession;
            if (!session || !session.Bots() || MatchRuntime.Current == null || !(Services.World is CastleGenerator))
                throw new InvalidOperationException("Ragnarok survival session did not start");
            var rules = MatchRuntime.Current.Rules;
            Log($"MATCH map={MatchChoices.MapId} mode={rules.mode} island={rules.island} canClimb={rules.canClimb} canVault={rules.canVault} unifiedColliders={TraversalCollision.Unified} climbMask={TraversalCollision.ClimbMask}");
            Check(rules.mode == GameModeKind.Survival, "running an actual Survival match (not Demo)");
            Time.timeScale = 1;
            session.SurvivorBots.AutoFill = false;
            session.SurvivorBots.Clear();
            session.HandBots.Clear();
            if (session.Social != null) session.Social.VoiceEnabled = false;
            for (int i = 0; i < 8; i++)
            {
                var bot = session.Bots().SpawnBot();
                if (!bot) continue;
                bot.diagnostics = true;
                bots.Add(bot);
                stats[bot] = new Stat { startY = bot.transform.position.y, maxY = bot.transform.position.y };
            }
            Check(bots.Count == 8, "spawned survival bots " + bots.Count);
            if (bots.Count == 0) throw new InvalidOperationException("No bots available for Ragnarok probes");
            ClimbProbe(bots[0].Motor);
            spawnRevision = MatchRuntime.Current.Frame.revision;
            started = Time.time;
        }

        // Ask the bots' own climb test about every rock a bot could stand beside, and record the first reason it says no.
        static void ClimbProbe(CastleSurvivor motor)
        {
            var map = (CastleGenerator)Services.World;
            var reasons = new Dictionary<string, int>();
            var examples = new List<string>();
            int tried = 0, linked = 0;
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
                    string reason = Why(motor, start, end);
                    if (reason == null) linked++;
                    reasons[reason ?? "linked"] = reasons.TryGetValue(reason ?? "linked", out int n) ? n + 1 : 1;
                    if (reason != null && examples.Count < 12) examples.Add($"  {body.name} rise={rise:F2} from={start:F2}: {reason}");
                }
            }
            Log($"CLIMB PROBE rock faces tried={tried} linked={linked}");
            foreach (var pair in reasons.OrderByDescending(p => p.Value)) Log($"  {pair.Value,4}  {pair.Key}");
            foreach (var line in examples) Log(line);
            Check(tried > 0, "climb probe found rock faces to test");
        }

        // Same steps as CastleBotNavigation.ClimbLink, but returns the first failed step.
        static string Why(CastleSurvivor motor, Vector3 start, Vector3 end)
        {
            if (!motor.climbingEnabled) return "climbing disabled";
            float rise = end.y - start.y;
            if (!CastleBotNavigation.Ground(end + Vector3.up * .18f, .4f, out var top) || top.normal.y < .85f) return "top not flat ground";
            float reach = motor.Capsule.radius + .48f * motor.playerScale;
            float budget = motor.climbSpeed * Mathf.Max(.2f, motor.climbGripSeconds) * Mathf.Max(.15f, motor.GripRemaining) * .65f;
            if (rise > budget) return "rise over grip budget";
            var flat = Vector3.ProjectOnPlane(end - start, Vector3.up);
            if (flat.magnitude > Mathf.Max(2, reach + 1)) return "top center over 2 m away (wide rock)";
            if (!Physics.Raycast(start + Vector3.up * motor.StandingHeight * .85f, flat.normalized, out var face, flat.magnitude + reach,
                    TraversalCollision.ClimbMask, QueryTriggerInteraction.Ignore)) return "no face hit by climb mask";
            string faceReason = FaceReason(motor, face);
            if (faceReason != null) return "first face: " + faceReason;
            if (!CastleBotNavigation.ClimbLink(motor, start, end, out _)) return "face higher up not grippable";
            return null;
        }

        static string FaceReason(CastleSurvivor motor, RaycastHit hit)
        {
            if (Mathf.Abs(hit.normal.y) >= .55f) return $"slanted (normal.y {hit.normal.y:F2}) on {hit.collider.name} layer {hit.collider.gameObject.layer}";
            if (!Climbables.TryGet(hit.collider, out var owner)) return "no IClimbable on " + hit.collider.name;
            if (!owner.CanClimb || owner.Grip <= 0) return "climbable says no";
            if (motor.ClimbPermission != null && !motor.ClimbPermission(owner)) return "bot permission";
            if (MatchRuntime.Current != null && !MatchRuntime.Current.CanClimb(motor.gameObject, owner)) return "match rules";
            return null;
        }

        static void CheckLiveFooting()
        {
            if (footingChecked) return;
            var runtime = MatchRuntime.Current as MatchModeRuntime;
            var frame = runtime?.Frame;
            if (frame != null && frame.revision > spawnRevision)
            {
                foreach (var bot in bots)
                {
                    if (!bot || !bot.Motor.Alive || bot.Motor.Sinking || !bot.Motor.Grounded ||
                        !frame.players.Any(x => x.id == bot.Motor.ActorId && x.alive && !x.dying)) continue;
                    var effective = runtime.RulesFor(bot.Motor.gameObject);
                    if (effective.island == IslandRule.Walkable) continue;
                    footingChecked = true;
                    Log($"Q05 footing: bot {bot.Motor.ActorId}, host frame {frame.revision}, applied island {effective.island}, sinking {bot.Motor.Sinking}");
                    LethalGround(bot.Motor);
                    RagnarokLava(bot.Motor);
                    return;
                }
            }
            if (Time.time - started > 6)
            {
                footingChecked = true;
                Check(false, "a live grounded dry bot received the Ragnarok rules before footing probes");
            }
        }

        static void RagnarokLava(CastleSurvivor motor)
        {
            var world = Services.World;
            var bounds = world.PlayableBounds;
            for (int x = -4; x <= 4; x++)
            for (int z = -4; z <= 4; z++)
            {
                var point = bounds.center + new Vector3(x * bounds.extents.x * .2f, 0, z * bounds.extents.z * .2f);
                point.y = world.WaterHeight(point);
                var origin = new Vector3(point.x, Mathf.Max(bounds.max.y, point.y) + 4, point.z);
                if (Physics.Raycast(origin, Vector3.down, origin.y - point.y + .35f,
                    CastleBotNavigation.QueryMask, QueryTriggerInteraction.Ignore)) continue;
                Log($"Q05 actual Ragnarok lava surface {point:F2}: no terrain or structure above the selected column");
                Check(!CastleBotNavigation.Landing(motor, point, out _),
                    "Ragnarok open lava does not offer a bot landing");
                Check(!CastleBotNavigation.Walkable(motor, point - Vector3.right * .4f, point),
                    "Ragnarok open lava does not offer a supported walking step");
                return;
            }
            Check(false, "an unobstructed column to Ragnarok's actual lava height was found");
        }

        // Supplemental marker control: these pads are test geometry. Ragnarok lava uses the map height instead.
        static void LethalGround(CastleSurvivor motor)
        {
            var origin = Services.World.Center + new Vector3(400, 30, 400);
            GameObject Pad(string name, Vector3 at, bool lethal)
            {
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.name = name;
                pad.layer = Layers.Surface;
                pad.transform.position = at;
                pad.transform.localScale = new Vector3(3, 1, 3);
                pad.AddComponent<Rigidbody>().isKinematic = true;
                if (lethal) pad.AddComponent<UnderneathTreeLethalFloor>();
                return pad;
            }
            var safe = Pad("Q05 safe pad", origin, false);
            var sand = Pad("Q05 lethal pad", origin + Vector3.right * 3, true);
            Physics.SyncTransforms();
            Vector3 safeTop = origin + Vector3.up * .5f, sandTop = safeTop + Vector3.right * 3;
            Check(CastleBotNavigation.Ground(safeTop + Vector3.up * .18f, .38f, out var safeHit) &&
                safeHit.collider.gameObject == safe, "control ray samples the ordinary test pad");
            Check(CastleBotNavigation.Ground(sandTop + Vector3.up * .18f, .38f, out var lethalHit) &&
                lethalHit.collider.gameObject == sand && lethalHit.collider.GetComponent<ILethalGround>() != null,
                "control ray samples the explicitly marked lethal test pad");
            bool avoid = ((MatchModeRuntime)MatchRuntime.Current).RulesFor(motor.gameObject).island != IslandRule.Walkable;
            Check(avoid, "survival island rule is not walkable (" + MatchRuntime.Current.Rules.island + ")");
            Check(CastleBotNavigation.Landing(motor, safeTop, out _), "control: bot may land on an ordinary pad");
            Check(!CastleBotNavigation.Landing(motor, sandTop, out _), "bot refuses to land on lethal ground");
            Check(CastleBotNavigation.Walkable(motor, safeTop + Vector3.left * .6f, safeTop + Vector3.right * .6f), "control: bot may walk across the ordinary pad");
            Check(!CastleBotNavigation.Walkable(motor, safeTop, sandTop), "bot refuses to walk from a block onto lethal ground");
            UnityEngine.Object.Destroy(safe);
            UnityEngine.Object.Destroy(sand);
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            int climbers = 0, totalClimbs = 0, totalVaults = 0;
            foreach (var pair in stats)
            {
                var s = pair.Value;
                if (s.climbSeconds > .5f) climbers++;
                totalClimbs += s.climbs; totalVaults += s.vaults;
                Log(FormattableString.Invariant($"BOT {(pair.Key ? pair.Key.name : "gone")} climbs={s.climbs} climbSeconds={s.climbSeconds:F1} vaults={s.vaults} jumps={s.jumps} routeFailures={s.failures} startY={s.startY:F1} maxY={s.maxY:F1} last={s.last}"));
            }
            Log($"SURVIVAL {WatchSeconds}s bots={stats.Count} climbing bots={climbers} climbs={totalClimbs} vaults={totalVaults}");
            Check(climbers > 0, "Q05 at least one survival bot actually climbed on Ragnarok");
            if (!SessionState.GetBool(RagnarokOnly, false)) DemoPvpOff();
            EditorApplication.ExitPlaymode();
        }

        // Switch the live rules to Demo with PvP off and land one real hit between two bots.
        static void DemoPvpOff()
        {
            var runtime = MatchRuntime.Current;
            var rules = runtime.Rules;
            var live = bots.Where(b => b && b.Motor.Alive).Take(2).ToArray();
            var method = runtime.GetType().GetMethod("ApplyCombatImpact", BindingFlags.Instance | BindingFlags.NonPublic);
            if (live.Length < 2 || method == null) { Check(false, "Q06 needs two live bots and ApplyCombatImpact"); return; }
            var a = live[0].Motor.GetComponent<IModeActor>();
            var b = live[1].Motor.GetComponent<IModeActor>();
            var mode = rules.mode; bool ff = rules.friendlyFire, punch = rules.punchEnabled, health = rules.healthEnabled; int teams = rules.teamCount;
            try
            {
                rules.mode = GameModeKind.Demo; rules.teamCount = 1; rules.punchEnabled = true; rules.healthEnabled = true;
                float Hit()
                {
                    float before = b.Health;
                    method.Invoke(runtime, new object[] { a, b, 10f, Vector3.zero, b.transform.position, false });
                    return before - b.Health;
                }
                rules.friendlyFire = false;
                float off = Hit();
                rules.friendlyFire = true;
                float on = Hit();
                Log($"Q06 damage with PvP off={off:F1} on={on:F1}");
                Check(off <= 0, "Q06 Demo PvP off: a bot's hit deals no damage");
                Check(on > 0, "Q06 control: Demo PvP on still deals damage");
            }
            finally { rules.mode = mode; rules.friendlyFire = ff; rules.punchEnabled = punch; rules.healthEnabled = health; rules.teamCount = teams; }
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
