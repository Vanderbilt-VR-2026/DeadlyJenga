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
    // Independent Ragnarok observation followed by one real bot route to a known climbable rock.
    [InitializeOnLoad]
    public static class BotQ05Checks
    {
        const string Key = "BotQ05Checks.Pending";
        const string FailKey = "BotQ05Checks.Failures";
        const string WitnessObjectiveId = "q05-ragnarok-measured-rock-top";
        static RouteWitness witness;
        static float nextTrace;
        const string DirectedOnlyKey = Key + ".DirectedOnly";
        static bool DirectedOnly => SessionState.GetBool(DirectedOnlyKey, false);
        static string Report => ProjectPath.Report(DirectedOnly ? "BotQ05DirectedClimb.txt" : "BotQ05Checks.txt");
        const string MapId = "mode-twin-caldera";
        const float WatchSeconds = 50, DirectedSetupSeconds = 7;

        static double wallStarted;
        static float started = -1;
        static int lastFrame = -1;
        static int spawnRevision;
        static bool footingChecked;
        static List<CastleBotBrain> bots = new List<CastleBotBrain>();
        static Dictionary<CastleBotBrain, Stat> stats = new Dictionary<CastleBotBrain, Stat>();
        sealed class Stat { public float climbSeconds, startY, maxY; public int climbs, vaults, jumps, failures; public string last; }

        sealed class RouteWitness : IBotObjectives
        {
            public CastleBotBrain bot;
            public IBotObjectives previous;
            public RaycastHit start, end;
            public float deadline, climbSeconds, stableSince = -1, nearest = float.PositiveInfinity, maxY;
            public bool released, selected;
            public int initialClimbs;
            public void Collect(GameObject actor, List<BotObjective> results)
            {
                if (!bot || actor != bot.gameObject)
                {
                    previous?.Collect(actor, results);
                    return;
                }
                results.Add(new BotObjective
                {
                    id = WitnessObjectiveId, kind = BotObjectiveKind.Travel, position = end.point,
                    subject = end.collider ? end.collider.gameObject : null, radius = .7f, priority = 1
                });
            }
        }

        static BotQ05Checks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    wallStarted = EditorApplication.timeSinceStartup;
                    started = -1; lastFrame = -1; footingChecked = false; bots.Clear(); stats.Clear();
                    witness = null; nextTrace = 0;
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

        public static void RunRagnarokRouteDiagnostic() => Run(false);
        public static void RunRagnarokDirectedClimb() => Run(true);

        static void Run(bool directedOnly)
        {
            SessionState.SetBool(DirectedOnlyKey, directedOnly);
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "BotQ05Checks " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + "\n");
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
                if (EditorApplication.timeSinceStartup - wallStarted > 240) throw new TimeoutException("check ran over 240 s");
                if (witness != null)
                {
                    TickWitness();
                    return;
                }
                if (started < 0)
                {
                    if (EditorApplication.timeSinceStartup - wallStarted < 4) return;
                    Begin();
                    return;
                }
                CheckLiveFooting();
                if (DirectedOnly)
                {
                    if (footingChecked && Time.time - started >= DirectedSetupSeconds) BeginRouteWitness();
                    return;
                }
                bool trace = Time.time >= nextTrace;
                if (trace) nextTrace = Time.time + 5;
                foreach (var bot in bots)
                {
                    if (!bot) continue;
                    if (trace) LogRoute("UNCONSTRAINED", bot);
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
                Exit();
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
            if (!DirectedOnly) ClimbProbe(bots[0].Motor);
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
                    Log("The synthetic lethal-marker check remains in the prior Q05 fixture. This route diagnostic uses actual Ragnarok lava.");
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

        static void Finish()
        {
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
            BeginRouteWitness();
        }

        static void LogRoute(string phase, CastleBotBrain bot)
        {
            var feet = bot.transform.position;
            Log(FormattableString.Invariant($"{phase} {bot.name} t={Time.time - started:F1} objective={bot.ObjectiveId} action={bot.CurrentAction} state={bot.MovementState} idle={bot.StationaryReason} feet={feet:F2} trip={bot.TripDestination:F2} goal={bot.Goal:F2} waypoints={bot.RemainingWaypoints} walked={bot.TravelDistance:F1} route={bot.LastRouteChange} plan={bot.LastRouteSearch}"));
        }

        static void BeginRouteWitness()
        {
            var runtime = MatchRuntime.Current as MatchModeRuntime;
            var bot = bots.FirstOrDefault(candidate => candidate && candidate.Motor.Alive &&
                candidate.Motor.Grounded && !candidate.Motor.Sinking && OriginalSurvivorReady(runtime, candidate.Motor));
            if (!bot)
            {
                Check(false, "Directed witness found no grounded survivor already live in the Survival roster");
                Exit();
                return;
            }
            if (!FindClimbApproach(bot.Motor, out var start, out var end))
            {
                Check(false, "Directed witness could not find an actual supported Ragnarok approach with a Climb link");
                Exit();
                return;
            }
            // Survival admits fresh actors after round start as spectators. Keep the original participant.
            bot.Motor.InputSuspended = true;
            bot.Motor.Teleport(start.point + Vector3.up * .06f, Quaternion.LookRotation(
                Vector3.ProjectOnPlane(end.point - start.point, Vector3.up)));
            witness = new RouteWitness
            {
                bot = bot, start = start, end = end, deadline = Time.time + 4,
                initialClimbs = bot.Climbs, previous = BotObjectives.Current
            };
            Log(FormattableString.Invariant($"DIRECTED witness original survivor={bot.Motor.ActorId} live supports from={start.collider.name} {start.point:F3} to={end.collider.name} {end.point:F3} initial edge=Climb; staged only at the starting stand"));
        }

        static bool OriginalSurvivorReady(MatchModeRuntime runtime, CastleSurvivor motor)
        {
            var frame = runtime?.Frame;
            return runtime != null && runtime.Authority && frame?.rules?.mode == GameModeKind.Survival &&
                frame.phase == RoundPhase.Playing && frame.players.Any(actor => actor.id == motor.ActorId &&
                    actor.alive && !actor.dying && actor.role == "survivor");
        }

        static bool SameSupport(Collider observed, Collider expected)
        {
            return observed && expected && (observed == expected ||
                observed.attachedRigidbody && observed.attachedRigidbody == expected.attachedRigidbody);
        }

        static bool FindClimbApproach(CastleSurvivor motor, out RaycastHit start, out RaycastHit end)
        {
            // Pip's adopted climb from the 4b7ec319 receipt, rechecked against today's real geometry.
            if (TryClimbApproach(motor, new Vector3(-118.05f, 3.10f, -14.71f),
                    new Vector3(-117.17f, 7.73f, -12.94f), out start, out end))
            {
                Log("DIRECTED approach reuses the previously observed Pip route");
                return true;
            }
            Log("DIRECTED previous Pip route did not revalidate; scanning the current map for a supported Climb link");
            var sides = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            foreach (var body in ((CastleGenerator)Services.World).Bodies)
            {
                if (!body || !body.TryGetComponent<Collider>(out var shape)) continue;
                var bounds = shape.bounds;
                var topRay = new Vector3(bounds.center.x, bounds.max.y + 1, bounds.center.z);
                if (!Physics.Raycast(topRay, Vector3.down, out var upper, bounds.size.y + 2,
                        CastleBotNavigation.QueryMask, QueryTriggerInteraction.Ignore) || upper.rigidbody != body)
                    continue;
                foreach (var side in sides)
                {
                    var outside = bounds.center + side * (Vector3.Scale(bounds.extents, side).magnitude + motor.Capsule.radius + .15f);
                    var floorRay = new Vector3(outside.x, upper.point.y - .3f, outside.z);
                    if (!Physics.Raycast(floorRay, Vector3.down, out var lower, 5,
                            CastleBotNavigation.QueryMask, QueryTriggerInteraction.Ignore)) continue;
                    if (TryClimbApproach(motor, lower.point, upper.point, out start, out end))
                        return true;
                }
            }
            return false;
        }

        static bool TryClimbApproach(CastleSurvivor motor, Vector3 lower, Vector3 upper, out RaycastHit start, out RaycastHit end)
        {
            start = end = default;
            return upper.y - lower.y >= 1.2f && lower.y > Services.World.WaterHeight(lower) + .35f &&
                CastleBotNavigation.ClimbLink(motor, lower, upper, out _) &&
                CastleBotNavigation.Landing(motor, lower, out start) &&
                CastleBotNavigation.Landing(motor, upper, out end) &&
                CastleBotNavigation.TryLink(motor, start.point, end.point, out var route, out _) &&
                route == CastleBotRoute.Climb;
        }

        static void TickWitness()
        {
            var bot = witness.bot;
            if (!bot || !bot.Motor.Alive || bot.Motor.Sinking || !witness.end.collider)
            {
                Check(false, "Directed witness lost its actor or intended support");
                Exit();
                return;
            }
            var motor = bot.Motor;
            var feet = bot.transform.position;
            if (!witness.released)
            {
                var live = MatchRuntime.Current as MatchModeRuntime;
                bool ready = OriginalSurvivorReady(live, motor);
                var effective = live?.RulesFor(motor.gameObject);
                bool permitted = effective?.canClimb == true && effective.canVault;
                bool atStart = motor.Grounded && SameSupport(motor.StandingSurface, witness.start.collider) &&
                    Vector3.Distance(feet, witness.start.point) < .55f;
                var link = CastleBotRoute.Walk;
                bool climbEdge = atStart && permitted &&
                    CastleBotNavigation.TryLink(motor, feet, witness.end.point, out link, out _) &&
                    link == CastleBotRoute.Climb;
                if (ready && climbEdge)
                {
                    BotObjectives.Current = witness;
                    witness.released = true;
                    witness.deadline = Time.time + 18;
                    witness.maxY = feet.y;
                    nextTrace = 0;
                    motor.InputSuspended = false;
                    Check(true, "Directed witness started from a grounded real bot with a revalidated Climb link");
                }
                else if (Time.time >= witness.deadline)
                {
                    LogRoute("DIRECTED SETUP", bot);
                    var frameActor = live?.Frame?.players.FirstOrDefault(actor => actor.id == motor.ActorId);
                    Log($"DIRECTED gates phase={live?.Frame?.phase} role={frameActor?.role} alive={frameActor?.alive} registeredLive={ready} grounded={motor.Grounded} support={motor.StandingSurface?.name} expected={witness.start.collider.name} atStart={atStart} canClimb={permitted} edge={link} climbEdge={climbEdge}");
                    Check(false, "Directed witness could not settle and revalidate its original approach");
                    Exit();
                }
                return;
            }
            if (Time.time >= nextTrace)
            {
                LogRoute("DIRECTED", bot);
                nextTrace = Time.time + 1;
            }
            witness.selected |= bot.ObjectiveId == WitnessObjectiveId;
            witness.maxY = Mathf.Max(witness.maxY, feet.y);
            witness.nearest = Mathf.Min(witness.nearest, Vector3.Distance(feet, witness.end.point));
            if (motor.Climbing) witness.climbSeconds += Time.deltaTime;
            var end = witness.end;
            bool groundedAtTop = motor.Grounded && SameSupport(motor.StandingSurface, end.collider) &&
                Vector3.Distance(feet, end.point) <= 1.1f;
            witness.stableSince = groundedAtTop ? witness.stableSince < 0 ? Time.time : witness.stableSince : -1;
            bool reached = witness.stableSince >= 0 && Time.time - witness.stableSince >= .35f;
            if (!reached && Time.time < witness.deadline) return;
            Log(FormattableString.Invariant($"DIRECTED result selected={witness.selected} newClimbs={bot.Climbs - witness.initialClimbs} motorClimbSeconds={witness.climbSeconds:F2} maxY={witness.maxY:F2} nearest={witness.nearest:F2} vaults={motor.VaultCount} jumps={bot.Jumps} routeFailures={bot.RouteFailures} landed={reached}"));
            Check(witness.selected && witness.climbSeconds >= .2f && reached,
                "Directed witness selected the real rock target, climbed with the live motor, and settled on the recorded top");
            Exit();
        }

        static void Exit()
        {
            if (witness != null && ReferenceEquals(BotObjectives.Current, witness))
                BotObjectives.Current = witness.previous;
            EditorApplication.update -= Tick;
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
