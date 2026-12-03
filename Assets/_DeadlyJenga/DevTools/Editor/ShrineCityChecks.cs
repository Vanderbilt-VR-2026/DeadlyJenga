using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.Collections;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.LowLevel;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Play Mode checks for the Shrine City physics preview (mode-shrine-city).
    // Entry: DeadlyJenga.DevTools.Editor.ShrineCityChecks.Run. Every PASS/FAIL line goes to unity.log and to
    // Logs/Validation/ShrineCity.txt; pictures go next to the report.
    [InitializeOnLoad]
    public static class ShrineCityChecks
    {
        const string Key = "ShrineCityChecks";
        static readonly string[] Targets = { "Worship Hall", "West Pagoda", "East Bell Tower", "Small Pagoda", "Small Bell Tower",
                                             "Twin Towers", "Market Square", "Training Grounds" };
        static int errors; static bool failed;
        static string Report => ProjectPath.Report("ShrineCity.txt");

        static ShrineCityChecks() { EditorApplication.playModeStateChanged += State; }

        // Diagnostic: for several joint strengths, stand 8 s then a full-strength earthquake; logs results, never fails.
        public static void Sweep()
        {
            SessionState.SetBool(Key + "Sweep", true);
            Run();
        }

        // Physics only: stand, earthquake, collapse on a freshly built town.
        public static void RunPhysics() { SessionState.SetString(Key + "Part", "physics"); Start("Shrine City physics (stand, quake, collapse) in Game.unity"); }
        // Spawn, lake, respawn, then the layout transfer and a 10 s stand of the transferred town.
        public static void RunSpawn() { SessionState.SetString(Key + "Part", "spawn"); Start("Shrine City spawn, respawn and transfer in Game.unity"); }
        // Rebuild stability: the transferred town alone twice, then a survivor spawned onto a settled copy.
        public static void RunTransfer() { SessionState.SetString(Key + "Part", "transfer"); Start("Shrine City repeated transfers in Game.unity"); }
        // Diagnostic: two quick rebuilds, then the 3rd (where copies have lost joints by themselves), sampled from the rebuild on.
        public static void RunTransferB() { SessionState.SetString(Key + "Part", "transferB"); Start("Shrine City 3rd-rebuild diagnosis in Game.unity"); }

        // Diagnostic: the 20 s stand, then why bodies stay awake (wake probe) and the physics step cost; no quake or collapse.
        public static void RunWake() { SessionState.SetString(Key + "Part", "wake"); Start("Shrine City wake diagnosis (stand, wake probe) in Game.unity"); }
        public static void RunWakeParkedBeforeMap() { SessionState.SetString(Key + "Part", "wake-parked"); Start("Shrine City stand with survivor parked before map load in Game.unity"); }
        public static void RunRestLifecycle() { SessionState.SetString(Key + "Part", "rest-lifecycle"); Start("Shrine City natural sleep on first load and rebuild in Game.unity"); }
        public static void RunGroundRestComparison() { SessionState.SetString(Key + "Part", "wake-ground"); Start("Shrine City terrain contact comparison in Game.unity"); }
        public static void RunMeasuredHallSeatComparison() { SessionState.SetString(Key + "Part", "hall-measured"); Start("Shrine City measured Hall bearing comparison in Game.unity"); }
        public static void RunHallClearanceComparison() { SessionState.SetString(Key + "Part", "hall-clearance"); Start("Shrine City Hall collider clearance comparison in Game.unity"); }
        public static void RunReplicaFixedSupports()
        {
            SessionState.SetString(Key + "Part", "replica-fixed-supports");
            Start("Shrine City authored fixed supports through replica authority restoration");
        }

        public static void RunHallNativeWakePairs()
        {
            SessionState.SetString(Key + "Part", "hall-native-wake");
            Start("Shrine City fixed-step native Hall wake diagnostic in Game.unity");
        }

        public static void Run() { SessionState.SetString(Key + "Part", ""); Start("Shrine City physics preview in Game.unity"); }

        static void Start(string title)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, title + "\n");
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }

        // Normal match flow: start in Lobby.unity, choose Shrine City and the demo mode in the lobby's match settings,
        // launch, and check the real round in Game.unity (spawn, lake, respawn, the menu's Earthquake).
        // Demo is used because it respawns; survival turns an eliminated solo player into a spectator.
        public static void RunMatchFlow() => StartFlow("");
        // Split for the 10-minute test cap: art, captures, spawn and respawn on the intact town ...
        public static void RunMatchArt() => StartFlow("art");

        public static void RunMatchEye() => StartFlow("eye");

        public static void RunSurfaceReview() => StartFlow("surface");
        // ... and the menu Earthquake with the post-quake checks and captures.
        public static void RunMatchQuake() => StartFlow("quake");

        static void StartFlow(string part)
        {
            SessionState.SetString(Key + "FlowPart", part);
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "Shrine City normal match flow: Lobby.unity -> match settings -> Game.unity round\n");
            SessionState.SetBool(Key + "Flow", true);
            SessionState.SetBool(Key + "FromLobby", MatchSetup.FromLobby);
            SessionState.SetBool(Key + "Local", MatchSetup.StartLocalSession);
            SessionState.SetBool(Key, true);
            MatchSetup.StartLocalSession = false;
            // The quake part starts in Game.unity: the lobby path is covered by the art part, and the slow quake needs the time.
            EditorSceneManager.OpenScene(ProjectPath.Find(part == "quake" ? "Game.unity" : "Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                errors = 0; failed = false; Application.logMessageReceived += Log;
                var go = new GameObject("Shrine City check driver"); Object.DontDestroyOnLoad(go);
                go.AddComponent<ShrineCityChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(Key, false); Application.logMessageReceived -= Log;
                if (SessionState.GetBool(Key + "Flow", false))
                {
                    SessionState.SetBool(Key + "Flow", false);
                    MatchSetup.FromLobby = SessionState.GetBool(Key + "FromLobby", false);
                    MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
                }
                int exitCode = errors == 0 && !failed ? 0 : 2;
                if (SessionState.GetString("DJWarm.id", "") != "")
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
                }
                else EditorApplication.Exit(exitCode);
            }
        }

        static void Log(string value, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (value.StartsWith("FAIL ")) return;
            errors++; File.AppendAllText(Report, "ERROR " + value + "\n" + stack + "\n");
        }

        static IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>();
            bool sweep = SessionState.GetBool(Key + "Sweep", false); SessionState.SetBool(Key + "Sweep", false);
            bool flow = SessionState.GetBool(Key + "Flow", false);
            string part = SessionState.GetString(Key + "Part", ""); SessionState.SetString(Key + "Part", "");
            string flowPart = SessionState.GetString(Key + "FlowPart", ""); SessionState.SetString(Key + "FlowPart", "");
            stack.Push(flow ? MatchFlow(flowPart) : sweep ? SweepRuns() : Checks(part));
            while (stack.Count > 0)
            {
                bool next = false; object value = null;
                try { next = stack.Peek().MoveNext(); if (next) value = stack.Peek().Current; }
                catch (Exception e) { failed = true; Line("FAIL " + e.Message); File.AppendAllText(Report, e + "\n"); break; }
                if (!next) { stack.Pop(); continue; }
                if (value is IEnumerator child) { stack.Push(child); continue; }
                yield return value;
            }
            Line($"COMPLETE failed={failed} runtimeErrors={errors}");
            EditorApplication.ExitPlaymode();
        }

        static void Line(string text)
        {
            File.AppendAllText(Report, text + "\n");
            if (text.StartsWith("FAIL")) Debug.LogError(text); else Debug.Log(text);
        }
        static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            Line("PASS " + message);
        }
        // Waits in game time, so a slow editor still simulates the whole window (heavy physics can run far below real time).
        // Safety cap in real time: 20x the window, at least 60 s; hitting it fails the check.
        // Per-phase cost: frames and the main-thread time of the player-loop stages, summed over every sample in a frame
        // (several physics steps run per frame when the simulation is slow), so a slowdown can be traced.
        sealed class PhaseCost
        {
            static readonly string[] Markers = { "PlayerLoop", "FixedUpdate.PhysicsFixedUpdate", "Physics.Simulate", "FixedUpdate.ScriptRunBehaviourFixedUpdate",
                "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate", "PostLateUpdate.FinishFrameRendering", "Camera.Render" };
            static readonly string[] Short = { "loop", "physicsStage", "simulate", "fixedScripts", "update", "lateUpdate", "rendering", "camera" };
            static Dictionary<string, ProfilerRecorderHandle> handles;
            readonly ProfilerRecorder[] recorders = new ProfilerRecorder[Markers.Length];
            readonly double[] totals = new double[Markers.Length];
            int frames; float real = Time.realtimeSinceStartup, game = Time.time;
            public PhaseCost()
            {
                if (handles == null)
                {
                    handles = new Dictionary<string, ProfilerRecorderHandle>();
                    var all = new List<ProfilerRecorderHandle>(); ProfilerRecorderHandle.GetAvailable(all);
                    foreach (var h in all) { var name = ProfilerRecorderHandle.GetDescription(h).Name; if (Array.IndexOf(Markers, name) >= 0 && !handles.ContainsKey(name)) handles.Add(name, h); }
                }
                for (int i = 0; i < Markers.Length; i++)
                    if (handles.TryGetValue(Markers[i], out var h))
                    {
                        recorders[i] = new ProfilerRecorder(h, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame);
                        recorders[i].Start();   // the handle constructor does not start recording
                    }
            }
            public void Sample()
            {
                frames++;
                for (int i = 0; i < recorders.Length; i++) if (recorders[i].Valid) totals[i] += recorders[i].LastValue / 1e6;
            }
            public string End(string label)
            {
                float r = Time.realtimeSinceStartup - real, g = Time.time - game; int n = Mathf.Max(1, frames);
                var parts = new List<string>();
                for (int i = 0; i < recorders.Length; i++)
                {
                    parts.Add(recorders[i].Valid ? $"{Short[i]}={totals[i] / n:F1}" : $"{Short[i]}=n/a");
                    recorders[i].Dispose();
                }
                return $"COST {label} frames={frames} frameMs={1000 * r / n:F1} msPerFrame[{string.Join(" ", parts)}] fixedStepsPerFrame={g / Time.fixedDeltaTime / n:F1} game={g:F1}s real={r:F1}s";
            }
        }
        static PhaseCost cost;

        // Why bodies stay awake: put every body to sleep, then count who wakes after 1, 5 and 20 steps and how fast
        // they really move. Bodies at the water line are counted separately (the map's water contact runs on them).
        static IEnumerator WakeProbe(CastleGenerator map, bool isolateFixedWriters)
        {
            var dynamic = map.Bodies.Where(b => b && !b.isKinematic).ToList();
            float water = Services.World != null ? Services.World.WaterHeight(map.transform.position) : 0;
            bool Wet(Rigidbody b) { var c = b.GetComponent<Collider>(); return c && c.bounds.min.y < water + .05f; }
            Line($"WAKE dynamic={dynamic.Count} atWaterLine={dynamic.Count(Wet)} joints={map.GetComponentsInChildren<FixedJoint>().Length}");
            // What stands on the town: the survivor (a player on a body keeps it awake), and any kinematic body that moves.
            var who = Services.Session?.Player;
            if (who != null)
            {
                var at = who.transform.position; string under = "nothing";
                if (Physics.Raycast(at + Vector3.up * .5f, Vector3.down, out var hit, 4, ~0, QueryTriggerInteraction.Ignore))
                { var rb = hit.collider.attachedRigidbody; int k = rb ? map.Bodies.IndexOf(rb) : -1; under = k >= 0 ? $"{ShrineCityLayout.Building(k)}/{ShrineCityLayout.BodyId(k)}" : hit.collider.name; }
                Line($"WAKE survivor at {at} standing on {under}");
            }
            var movingKinematic = Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Where(b => b.isKinematic && (b.linearVelocity.sqrMagnitude > 1e-6f || b.angularVelocity.sqrMagnitude > 1e-6f)).Select(b => b.name).Take(8).ToList();
            Line($"WAKE kinematic bodies with velocity: {movingKinematic.Count} {string.Join(", ", movingKinematic)}");
            var before = dynamic.ToDictionary(b => b, b => b.position);
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var checkpoints = new List<string>();
            var contacts = new List<string>();
            var watchBody = map.Bodies.Count > 718 ? map.Bodies[718] : null;
            var firstFixedTick = 0;
            void Checkpoint(string stage)
            {
                if (stage == "before fixed scripts") firstFixedTick++;
                if (firstFixedTick < 1 || firstFixedTick > 5) return;
                var awake = dynamic.Where(body => body && body.gameObject.activeSelf && !body.isKinematic && !body.IsSleeping()).ToArray();
                checkpoints.Add($"WAKE fixed tick {firstFixedTick} {stage}: awake={awake.Length}, " +
                    $"water-line={awake.Count(Wet)}, first={string.Join(", ", awake.Take(3).Select(body => body.name))}, " +
                    (watchBody ? $"body 718 awake={!watchBody.IsSleeping()} speed={watchBody.linearVelocity.magnitude:F4}m/s" : "body 718 unavailable"));
            }
            void WatchContacts(PhysicsScene scene, NativeArray<ContactPairHeader>.ReadOnly headers)
            {
                if (!watchBody || firstFixedTick < 1 || firstFixedTick > 3) return;
                for (int i = 0; i < headers.Length && contacts.Count < 30; i++)
                {
                    var header = headers[i];
                    bool first = header.body == watchBody;
                    if (!first && header.otherBody != watchBody) continue;
                    for (int p = 0; p < header.pairCount && contacts.Count < 30; p++)
                    {
                        var pair = header.GetContactPair(p);
                        if (pair.isCollisionExit || pair.contactCount == 0) continue;
                        var other = first ? pair.otherCollider : pair.collider;
                        var own = first ? pair.collider : pair.otherCollider;
                        var at = pair.GetContactPoint(0);
                        contacts.Add($"WAKE contact tick {firstFixedTick}: {own?.name} against {other?.name} " +
                            $"host={other?.transform.parent?.name} count={pair.contactCount} " +
                            $"impulse={pair.impulseSum.magnitude:F3}N·s at={at.position} enter={pair.isCollisionEnter}");
                    }
                }
            }
            bool installed = isolateFixedWriters && InstallWakeCheckpoints(loop, Checkpoint);
            if (isolateFixedWriters && !installed) Line("WAKE fixed-loop checkpoints unavailable in this editor");
            if (installed) Physics.ContactEvent += WatchContacts;
            try
            {
                foreach (var b in dynamic) b.Sleep();
                int steps = 0;
                foreach (int target in new[] { 1, 5, 20 })
                {
                    while (steps < target) { yield return new WaitForFixedUpdate(); steps++; }
                    var awake = dynamic.Where(b => !b.IsSleeping()).ToList();
                    var fastest = awake.OrderByDescending(b => b.linearVelocity.sqrMagnitude).FirstOrDefault();
                    Line($"WAKE after {target} steps: awake={awake.Count} (atWaterLine={awake.Count(Wet)}) " +
                         $"meanSpeed={(awake.Count > 0 ? awake.Average(b => b.linearVelocity.magnitude) : 0):F4} m/s meanSpin={(awake.Count > 0 ? awake.Average(b => b.angularVelocity.magnitude) : 0):F4} rad/s" +
                         (fastest ? $" fastest={fastest.name} v={fastest.linearVelocity.magnitude:F4} w={fastest.angularVelocity.magnitude:F4} energy/mass={0.5f * fastest.linearVelocity.sqrMagnitude:F5}" : ""));
                }
            }
            finally
            {
                if (installed)
                {
                    Physics.ContactEvent -= WatchContacts;
                    PlayerLoop.SetPlayerLoop(loop);
                }
            }
            foreach (string checkpoint in checkpoints) Line(checkpoint);
            if (installed)
            {
                Line($"WAKE storey contact pairs through tick 3 (up to 30): {contacts.Count}");
                foreach (string contact in contacts) Line(contact);
            }
            // Real drift or jitter: net movement over the 20 steps against speed x time.
            var moving = dynamic.Where(b => !b.IsSleeping()).ToList();
            if (moving.Count > 0)
            {
                double net = moving.Average(b => (b.position - before[b]).magnitude), travel = moving.Average(b => b.linearVelocity.magnitude) * 20 * Time.fixedDeltaTime;
                Line($"WAKE drift over 20 steps: mean net move {net * 1000:F1} mm vs speed x time {travel * 1000:F1} mm ({(travel > 0 ? net / travel : 0):P0}: near 0% = jitter in place)");
            }
            // Bodies whose colliders overlap a neighbour fight the depenetration push forever and keep their island awake.
            var index = new Dictionary<Rigidbody, int>(); for (int i = 0; i < map.Bodies.Count; i++) if (map.Bodies[i]) index[map.Bodies[i]] = i;
            var pairs = new Dictionary<(int, int), float>(); var near = new Collider[64];
            var joined = new HashSet<(Rigidbody, Rigidbody)>();   // joined bodies do not collide with each other
            foreach (var jt in map.GetComponentsInChildren<FixedJoint>()) if (jt.connectedBody && !jt.enableCollision) { var x = jt.GetComponent<Rigidbody>(); joined.Add((x, jt.connectedBody)); joined.Add((jt.connectedBody, x)); }
            foreach (var body in map.Bodies)
            {
                if (!body) continue;
                foreach (var a in body.GetComponentsInChildren<BoxCollider>())
                {
                    if (!a.enabled || a.isTrigger || a.attachedRigidbody != body) continue;
                    int n = Physics.OverlapBoxNonAlloc(a.bounds.center, a.bounds.extents, near, Quaternion.identity, 1 << a.gameObject.layer, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < n; k++)
                    {
                        var b = near[k]; var other = b.attachedRigidbody;
                        if (!other || other == body || !index.TryGetValue(other, out int j) || (body.isKinematic && other.isKinematic) || joined.Contains((body, other))) continue;
                        int i = index[body]; var key = i < j ? (i, j) : (j, i);
                        if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position, b.transform.rotation, out _, out float depth) && depth > .01f)
                            pairs[key] = Mathf.Max(pairs.TryGetValue(key, out var d) ? d : 0, depth);
                    }
                }
            }
            Line($"OVERLAP body pairs penetrating more than 1 cm: {pairs.Count}");
            foreach (var p in pairs.OrderByDescending(p => p.Value).Take(25))
                Line($"  {p.Value * 100,5:F1} cm  {ShrineCityLayout.Building(p.Key.Item1)}/{ShrineCityLayout.BodyId(p.Key.Item1)}  <>  {ShrineCityLayout.Building(p.Key.Item2)}/{ShrineCityLayout.BodyId(p.Key.Item2)}");
            var first = dynamic.Where(b => !b.IsSleeping()).OrderByDescending(b => b.linearVelocity.sqrMagnitude).Take(8).Select(b => { int i = map.Bodies.IndexOf(b); return $"{ShrineCityLayout.Building(i)}/{ShrineCityLayout.BodyId(i)} v={b.linearVelocity.magnitude:F3}"; });
            Line("WAKE fastest awake bodies: " + string.Join("; ", first));
            // Scripts or PhysX: sleep everything again and step physics by hand (no FixedUpdate scripts run). If bodies still
            // wake, the waker is inside the simulation (joints, contacts), not a script.
            foreach (var b in dynamic) b.Sleep();
            var mode = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script;
            var pure = new List<string>();
            try
            {
                foreach (int target in new[] { 1, 5, 20 })
                {
                    for (int k = target == 1 ? 0 : target == 5 ? 1 : 5; k < target; k++) Physics.Simulate(Time.fixedDeltaTime);
                    var up = dynamic.Where(b => !b.IsSleeping()).ToList();
                    var top = up.OrderByDescending(b => b.linearVelocity.sqrMagnitude).FirstOrDefault();
                    pure.Add($"{target}:{up.Count}" + (top ? $" ({ShrineCityLayout.BodyId(map.Bodies.IndexOf(top))} v={top.linearVelocity.magnitude:F3})" : ""));
                }
            }
            finally { Physics.simulationMode = mode; }
            Line("WAKE physics only (no scripts), awake after steps: " + string.Join("; ", pure));
            // Which per-frame operation wakes the sleeping town: each test sleeps everything, does one thing, then steps
            // physics by hand (no scripts) and counts who is awake after 5 steps.
            (bool active, bool kinematic, bool sleeping, float linearDamping, float angularDamping,
                Vector3 position, Vector3 velocity) BodyState(Rigidbody body) => body
                ? (body.gameObject.activeSelf, body.isKinematic, body.IsSleeping(), body.linearDamping,
                    body.angularDamping, body.position, body.linearVelocity)
                : default;
            int Trial(string label, System.Action action, bool reportBeforeSolve = false)
            {
                foreach (var b in dynamic) b.Sleep();
                var keep = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script;
                try
                {
                    var before = reportBeforeSolve ? dynamic.Select(BodyState).ToArray() : null;
                    action?.Invoke();
                    if (before != null)
                    {
                        var changedBodies = dynamic.Where((body, index) => BodyState(body) != before[index]).ToArray();
                        Line($"WAKE trial {label} before native solve: changed={changedBodies.Length} " +
                            string.Join(", ", changedBodies.Take(5).Select(body => body ? body.name : "destroyed")));
                    }
                    for (int k = 0; k < 5; k++) Physics.Simulate(Time.fixedDeltaTime);
                }
                finally { Physics.simulationMode = keep; }
                var up = dynamic.Where(b => !b.IsSleeping()).ToList();
                var first2 = string.Join(", ", up.Take(3).Select(b => ShrineCityLayout.BodyId(map.Bodies.IndexOf(b))));
                Line($"WAKE trial {label}: awake={up.Count} {first2}");
                return up.Count;
            }
            Trial("nothing", null);
            Trial("Physics.SyncTransforms", Physics.SyncTransforms);
            Trial("SyncSurface on every block + SyncTransforms", () => { foreach (var b in dynamic) b.GetComponent<CastleBlock>()?.SyncSurface(); Physics.SyncTransforms(); });
            Trial("touch every Transform (hasChanged) + SyncTransforms", () => { foreach (var b in dynamic) b.transform.hasChanged = true; Physics.SyncTransforms(); });
            if (isolateFixedWriters)
            {
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic;
                var waterContactStep = typeof(CastleGenerator).GetMethod("UpdateBlockWaterContact", flags);
                var debris = map.Debris;
                var debrisStep = typeof(CastleDebris).GetMethod("FixedUpdate", flags);
                if (waterContactStep != null) Trial("Castle block water contact alone", () => waterContactStep.Invoke(map, null), true);
                if (debris && debrisStep != null)
                {
                    Trial("Castle debris update alone", () => debrisStep.Invoke(debris, null), true);
                    if (waterContactStep != null)
                        Trial("Castle debris then water contact", () =>
                        {
                            debrisStep.Invoke(debris, null);
                            waterContactStep.Invoke(map, null);
                        }, true);
                }
                else Line("WAKE no fixed-step Castle debris component on this map");
            }
            // One real frame with all scripts after a sleep: which sleeping bodies get their Transform changed?
            foreach (var b in dynamic) { b.Sleep(); b.transform.hasChanged = false; }
            yield return null;
            var changed = dynamic.Where(b => b.transform.hasChanged).ToList();
            Line($"WAKE one frame after sleep: transforms changed={changed.Count} awake={dynamic.Count(b => !b.IsSleeping())} " +
                 string.Join(", ", changed.Take(5).Select(b => ShrineCityLayout.BodyId(map.Bodies.IndexOf(b)))));
            Line("WAKE interpolation: " + string.Join(", ", dynamic.GroupBy(b => b.interpolation).Select(g => $"{g.Key}={g.Count()}")) +
                 (map.Bodies.Count > 718 ? $"; storey 003 = {map.Bodies[718].interpolation}" : ""));
            if (map.Bodies.Count > 762) Line($"WAKE body 762 = {ShrineCityLayout.Building(762)}/{ShrineCityLayout.BodyId(762)}; body 718 = {ShrineCityLayout.BodyId(718)}");
        }

        sealed class WakeCheckpointMarker { }

        static bool InstallWakeCheckpoints(PlayerLoopSystem original, Action<string> snapshot)
        {
            if (original.subSystemList == null) return false;
            var phases = original.subSystemList.ToArray();
            int fixedIndex = Array.FindIndex(phases, phase => phase.type == typeof(UnityEngine.PlayerLoop.FixedUpdate));
            if (fixedIndex < 0 || phases[fixedIndex].subSystemList == null) return false;
            var callbacks = phases[fixedIndex].subSystemList;
            var scriptType = typeof(UnityEngine.PlayerLoop.FixedUpdate.ScriptRunBehaviourFixedUpdate);
            var physicsType = typeof(UnityEngine.PlayerLoop.FixedUpdate.PhysicsFixedUpdate);
            if (!callbacks.Any(callback => callback.type == scriptType) ||
                !callbacks.Any(callback => callback.type == physicsType)) return false;
            PlayerLoopSystem Marker(string stage) => new PlayerLoopSystem
            {
                type = typeof(WakeCheckpointMarker), updateDelegate = () => snapshot(stage)
            };
            var instrumented = new List<PlayerLoopSystem>(callbacks.Length + 4);
            foreach (var callback in callbacks)
            {
                if (callback.type == scriptType) instrumented.Add(Marker("before fixed scripts"));
                if (callback.type == physicsType) instrumented.Add(Marker("before native physics"));
                instrumented.Add(callback);
                if (callback.type == scriptType) instrumented.Add(Marker("after fixed scripts"));
                if (callback.type == physicsType) instrumented.Add(Marker("after native physics"));
            }
            phases[fixedIndex].subSystemList = instrumented.ToArray();
            var modified = original;
            modified.subSystemList = phases;
            PlayerLoop.SetPlayerLoop(modified);
            return true;
        }

        static int Awake(CastleGenerator map) => map.Bodies.Count(b => b && !b.isKinematic && !b.IsSleeping());

        static void RaiseHallBoxLowerFaces(CastleGenerator map, bool measured)
        {
            var storey = map.Bodies[718];
            var boxes = storey.transform.Find("Body boxes");
            var faces = measured
                ? new[] { (265, new Vector3(6.124f, .292f, 13.220f)), (282, new Vector3(2.074f, .288f, 16.100f)) }
                : new[] { (264, new Vector3(4.099f, .290f, 13.220f)), (265, new Vector3(6.124f, .292f, 13.220f)) };
            float raise = measured ? .055f : .025f;
            Check(boxes && boxes.childCount == 357, "Hall storey 003 retains its authored compound colliders");
            foreach (var (index, expected) in faces)
            {
                var shape = boxes.GetChild(index).GetComponent<BoxCollider>();
                var relative = storey.transform.parent.InverseTransformPoint(shape.transform.TransformPoint(shape.center));
                Check(Vector3.Distance(relative, expected) < .01f && Vector3.Dot(shape.transform.forward, Vector3.up) > .99f,
                    $"Hall clearance box {index} matches authored position and local upward axis");
                float clearance = raise / shape.transform.TransformVector(Vector3.forward).magnitude;
                Check(shape.size.z > clearance, $"Hall box {index} retains a positive collider thickness");
                shape.size -= Vector3.forward * clearance;
                shape.center += Vector3.forward * (clearance * .5f);
            }
        }

        static IEnumerator ObserveRestLifecycle(CastleGenerator map, string arm)
        {
            var joints = map.GetComponentInChildren<ShrineCityJoints>();
            Check(joints, $"{arm} has its authored joint tracker");
            var bodies = map.Bodies.Where(body => body && !body.isKinematic).ToArray();
            var initial = bodies.Select(body => body.position).ToArray();
            var phases = new List<string>();
            var contacts = new List<string>();
            var trainingFloor = map.Bodies[296];
            var worshipHall = map.Bodies[718];
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            int tick = 0;
            int sleepTick = -1;

            void Checkpoint(string stage)
            {
                if (stage == "before fixed scripts") tick++;
                if (sleepTick < 0 && joints.SleptAt >= 0) sleepTick = tick;
                if (sleepTick < 0 || tick - sleepTick > 5) return;
                var awake = bodies.Where(body => body && !body.IsSleeping()).ToArray();
                phases.Add($"REST {arm} sleep tick +{tick - sleepTick}, {stage}: awake={awake.Length}, " +
                    $"first={string.Join(", ", awake.Take(3).Select(body => body.name))}");
            }

            void WatchContacts(PhysicsScene scene, NativeArray<ContactPairHeader>.ReadOnly headers)
            {
                int step = tick - sleepTick;
                if (sleepTick < 0 || step > 1) return;
                foreach (var header in headers)
                {
                    bool first = header.body == trainingFloor || header.body == worshipHall;
                    if (!first && header.otherBody != trainingFloor && header.otherBody != worshipHall) continue;
                    for (int index = 0; index < header.pairCount && contacts.Count < 120; index++)
                    {
                        var pair = header.GetContactPair(index);
                        if (pair.isCollisionExit || pair.contactCount == 0) continue;
                        var own = first ? pair.collider : pair.otherCollider;
                        var other = first ? pair.otherCollider : pair.collider;
                        var owner = first ? header.body : header.otherBody;
                        if (!own || !other || !owner) continue;
                        var deepest = pair.GetContactPoint(0);
                        for (int point = 1; point < pair.contactCount; point++)
                        {
                            var contact = pair.GetContactPoint(point);
                            if (contact.separation < deepest.separation) deepest = contact;
                        }
                        string shape = own.transform == owner.transform ? "root" : own.transform.GetSiblingIndex().ToString();
                        var otherBody = other.attachedRigidbody;
                        contacts.Add($"CONTACT {arm} sleep tick +{step}: {owner.name} box={shape} " +
                            $"against {other.name} body={(otherBody ? otherBody.name : "static")} " +
                            $"separation={deepest.separation:F5}m impulse={pair.impulseSum.magnitude:F2}Ns " +
                            $"position={deepest.position:F4} normal={deepest.normal:F3}");
                    }
                }
            }
            bool watching = InstallWakeCheckpoints(loop, Checkpoint);
            Check(watching, $"{arm} observes fixed scripts and native physics");
            Physics.ContactEvent += WatchContacts;
            try
            {
                yield return Timed(arm, 25);
            }
            finally
            {
                Physics.ContactEvent -= WatchContacts;
                if (watching) PlayerLoop.SetPlayerLoop(loop);
                foreach (string phase in phases) Line(phase);
                Line($"CONTACT {arm}: {contacts.Count} pairs captured from the two known early wakes");
                foreach (string contact in contacts) Line(contact);
                float maxDrift = bodies.Select((body, index) => body ? Vector3.Distance(initial[index], body.position) : 0f).Max();
                Line($"REST {arm}: awake={Awake(map)}/{bodies.Length}, jointsBroken={joints.BreakLog.Count}, " +
                    $"calibrated={joints.CalibratedAt:F2}s, sleepIssued={joints.SleptAt:F2}s, maxDrift={maxDrift:F3}m");
                foreach (string broken in joints.BreakLog) Line($"REST {arm} broken seam: {broken}");
            }
        }

        static IEnumerator CompareHallClearance(CastleGenerator map, bool measured)
        {
            var player = Services.Session?.Player?.transform.gameObject;
            bool active = player && player.activeSelf;
            if (active) player.SetActive(false);
            try
            {
                foreach (bool trim in new[] { false, true })
                {
                    string arm = trim ? (measured ? "measured Hall 55 mm clearance" : "Hall 25 mm clearance") : "authored Hall";
                    map.Rebuild();
                    if (trim) RaiseHallBoxLowerFaces(map, measured);
                    Physics.SyncTransforms();
                    if (measured)
                    {
                        yield return Wait(1);
                        yield return ObserveRestLifecycle(map, arm);
                        continue;
                    }
                    var calibration = map.GetComponentInChildren<ShrineCityJoints>();
                    for (float elapsed = 0; elapsed < 20 && !calibration.Calibrated; elapsed += .5f) yield return Wait(.5f);
                    Check(calibration.Calibrated, $"{arm} finished native seam calibration");
                    int joints = map.GetComponentsInChildren<FixedJoint>().Length;
                    var posed = map.Bodies.Select(body => body.position).ToArray();
                    yield return Timed(arm, 20);
                    var drift = map.Bodies.Select((body, index) => Vector3.Distance(body.position, posed[index])).ToArray();
                    Line($"CLEARANCE {arm}: awake={Awake(map)} jointsLost={joints - map.GetComponentsInChildren<FixedJoint>().Length} " +
                        $"movedOver20mm={drift.Count(distance => distance > .02f)} maxDrift={drift.Max():F4}m " +
                        $"storeyHeightDelta={map.Bodies[718].position.y - posed[718].y:F4}m");
                }
            }
            finally
            {
                if (active && player) player.SetActive(true);
            }
        }

        static void CheckReplicaFixedSupports(CastleGenerator map)
        {
            var states = map.Bodies.Select(body => (body, body.isKinematic, body.collisionDetectionMode, body.interpolation)).ToArray();
            int fixedCount = states.Count(state => state.isKinematic);
            int joints = map.GetComponentsInChildren<FixedJoint>().Length;
            Check(fixedCount == 212 && states.Length - fixedCount == 551,
                $"Untouched Bushido contains {fixedCount} authored fixed and {states.Length - fixedCount} dynamic bodies");

            try
            {
                for (int cycle = 1; cycle <= 2; cycle++)
                {
                    map.SetReplica(true);
                    Check(states.All(state => state.body.isKinematic), $"Replica cycle {cycle} suspends local structural simulation");
                    map.SetReplica(false);

                    var unpinned = states.Where(state => state.isKinematic && !state.body.isKinematic).ToArray();
                    var stuck = states.Count(state => !state.isKinematic && state.body.isKinematic);
                    Line($"REPLICA cycle={cycle} releasedFixed={unpinned.Length} heldDynamic={stuck}; " +
                        $"first released: {string.Join(", ", unpinned.Take(4).Select(state => state.body.name))}");
                    Check(unpinned.Length == 0 && stuck == 0,
                        $"Replica cycle {cycle} restores every body's original fixed or dynamic role");
                    Check(map.GetComponentsInChildren<FixedJoint>().Length == joints,
                        $"Replica cycle {cycle} preserves the map's existing seams");
                }
            }
            finally
            {
                foreach (var state in states)
                {
                    if (state.isKinematic) state.body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    state.body.isKinematic = state.isKinematic;
                    state.body.collisionDetectionMode = state.collisionDetectionMode;
                    state.body.interpolation = state.interpolation;
                }
            }
        }

        static IEnumerator CompareHallNativeWakePairs(CastleGenerator map)
        {
            var player = Services.Session?.Player?.transform.gameObject;
            bool playerWasActive = player && player.activeSelf;
            if (playerWasActive) player.SetActive(false);

            var originalLoop = PlayerLoop.GetCurrentPlayerLoop();
            var observed = new HashSet<(Collider shape, Collider ground)>();
            bool installed = false;
            try
            {
                map.Rebuild();
                yield return null;
                var joints = map.GetComponentInChildren<ShrineCityJoints>();
                for (float waited = 0; waited < 14 && joints && !joints.Calibrated; waited += .5f)
                    yield return Wait(.5f);
                bool calibrated = joints && joints.Calibrated;
                Check(calibrated, "Unchanged rebuild completes native seam calibration");
                if (!calibrated) yield break;

                var hall = map.Bodies[718];
                var bodies = map.Bodies.Where(body => body && !body.isKinematic).ToArray();
                var before = new int[5];
                var after = new int[5];
                int tick = 0;
                int sample = -1;
                bool hallWokeFirst = false;

                void Checkpoint(string stage)
                {
                    if (sample < 0) return;
                    if (stage == "before fixed scripts") tick++;
                    if (tick < 1 || tick > 5) return;
                    if (stage == "before native physics")
                        before[tick - 1] = bodies.Count(body => body && !body.IsSleeping());
                    if (stage == "after native physics")
                    {
                        after[tick - 1] = bodies.Count(body => body && !body.IsSleeping());
                        if (tick == 1) hallWokeFirst = !hall.IsSleeping();
                    }
                }

                void Observe(PhysicsScene scene, NativeArray<ContactPairHeader>.ReadOnly contacts)
                {
                    if (sample != 0 || tick != 1) return;
                    foreach (var header in contacts)
                    {
                        bool own = header.body == hall;
                        if (!own && header.otherBody != hall) continue;
                        for (int index = 0; index < header.pairCount; index++)
                        {
                            var pair = header.GetContactPair(index);
                            if (pair.isCollisionExit || pair.contactCount == 0 || pair.impulseSum.sqrMagnitude <= 0) continue;
                            var shape = own ? pair.collider : pair.otherCollider;
                            var ground = own ? pair.otherCollider : pair.collider;
                            if (!shape || !ground || ground.name != "Hall mud island") continue;
                            int shapeIndex = shape.transform.GetSiblingIndex();
                            if ((shapeIndex != 265 && shapeIndex != 282) || Physics.GetIgnoreCollision(shape, ground)) continue;
                            if (observed.Add((shape, ground)))
                                Line($"NATIVE Hall pair box={shapeIndex} center={shape.bounds.center:F4} impulse={pair.impulseSum.magnitude:F2}Ns");
                        }
                    }
                }

                installed = InstallWakeCheckpoints(originalLoop, Checkpoint);
                Check(installed, "Fixed-loop checkpoints bracket the native solver");
                if (!installed) yield break;
                Physics.ContactEvent += Observe;
                try
                {
                    for (int arm = 0; arm < 3; arm++)
                    {
                        foreach (var (shape, ground) in observed)
                            Physics.IgnoreCollision(shape, ground, arm == 1);
                        if (arm > 0)
                            Check(observed.All(pair => Physics.GetIgnoreCollision(pair.shape, pair.ground) == (arm == 1)),
                                $"Native wake arm {arm} applies the intended Hall pair collision state");
                        foreach (var body in bodies) body.Sleep();

                        var origin = hall.position;
                        int beforeBreaks = joints.BreakLog.Count;
                        hallWokeFirst = false;
                        tick = 0;
                        sample = arm;
                        float stop = Time.realtimeSinceStartup + 20;
                        while (tick < 5 && Time.realtimeSinceStartup < stop) yield return null;
                        sample = -1;
                        Check(tick >= 5, $"Native wake arm {arm} sampled five fixed ticks");
                        if (tick < 5) yield break;
                        Line($"NATIVE Hall arm={arm} pre=[{string.Join(",", before)}] post=[{string.Join(",", after)}] " +
                            $"hallWokeFirst={hallWokeFirst} hallDrift={Vector3.Distance(origin, hall.position):F4}m " +
                            $"newSeams={joints.BreakLog.Count - beforeBreaks}");
                        if (arm == 0 && (before[0] != 0 || !hallWokeFirst || after[4] < bodies.Length / 2 || observed.Count != 2))
                        {
                            Line("INCONCLUSIVE: unchanged control did not reproduce both Hall contacts and the native wake cascade.");
                            yield break;
                        }
                    }
                }
                finally
                {
                    Physics.ContactEvent -= Observe;
                }
            }
            finally
            {
                if (installed) PlayerLoop.SetPlayerLoop(originalLoop);
                foreach (var (shape, ground) in observed)
                    if (shape && ground && Physics.GetIgnoreCollision(shape, ground)) Physics.IgnoreCollision(shape, ground, false);
                if (playerWasActive && player) player.SetActive(true);
            }
        }

        static IEnumerator CompareHallGroundContact(CastleGenerator map)
        {
            var body = map.Bodies[718];
            var hall = map.GetComponentsInChildren<MeshCollider>().Single(collider => collider.name == "Hall mud island");
            var seat = map.GetComponentsInChildren<MeshCollider>().Single(collider => collider.name == "Shrine foundation mud seat");
            var shapes = body.GetComponentsInChildren<BoxCollider>()
                .Where(collider => collider.enabled && !collider.isTrigger && collider.attachedRigidbody == body).ToArray();
            var hallOverlaps = new List<BoxCollider>();
            foreach (var ground in new[] { hall, seat })
            {
                for (int i = 0; i < shapes.Length; i++)
                {
                    var shape = shapes[i];
                    if (Physics.GetIgnoreCollision(shape, ground)) continue;
                    if (!Physics.ComputePenetration(shape, shape.transform.position, shape.transform.rotation,
                            ground, ground.transform.position, ground.transform.rotation, out var axis, out float depth) || depth < .001f) continue;
                    Line($"GROUND {ground.name}: storey box {i} center={shape.bounds.center:F3} separationAxis={axis:F3} depth={depth:F4}m");
                    if (ground == hall) hallOverlaps.Add(shape);
                }
            }
            Line($"GROUND unignored Hall mud penetrations >=1 mm: {hallOverlaps.Count}");
            if (hallOverlaps.Count == 0) yield break;

            var origin = body.position;
            int joints = map.GetComponentsInChildren<FixedJoint>().Length;
            try
            {
                foreach (var shape in hallOverlaps) Physics.IgnoreCollision(shape, hall, true);
                yield return Timed("isolated Hall mud contacts", 3);
                Line($"GROUND contrast: awake={Awake(map)} storey displacement={Vector3.Distance(origin, body.position):F4}m " +
                    $"height delta={body.position.y - origin.y:F4}m joints lost={joints - map.GetComponentsInChildren<FixedJoint>().Length}");
            }
            finally
            {
                foreach (var shape in hallOverlaps)
                    if (shape && hall) Physics.IgnoreCollision(shape, hall, false);
            }
        }

        static IEnumerator LogNaturalRestMotion(CastleGenerator map)
        {
            var originals = map.Bodies.Select((body, index) => (body, index))
                .Where(member => member.body && !member.body.isKinematic).ToArray();
            var before = originals.Select(member => member.body.position).ToArray();
            float water = Services.World.WaterHeight(map.transform.position);
            for (int sample = 1; sample <= 3; sample++)
            {
                yield return Wait(1);
                var motion = new List<(int index, float distance, float speed, bool nearWater)>();
                for (int i = 0; i < originals.Length; i++)
                {
                    var (body, index) = originals[i];
                    if (!body || !body.gameObject.activeInHierarchy || body.isKinematic) continue;
                    var collider = body.GetComponent<Collider>();
                    motion.Add((index, Vector3.Distance(before[i], body.position), body.linearVelocity.magnitude,
                        collider && collider.bounds.min.y <= water + .05f));
                    before[i] = body.position;
                }
                var moving = motion.Where(member => member.distance >= .005f).ToArray();
                Line($"REST natural sample {sample}: eligible={motion.Count} awake={Awake(map)} " +
                    $"moved >=5 mm={moving.Length}, near water={moving.Count(member => member.nearWater)} " +
                    $"moved >=20 mm={moving.Count(member => member.distance >= .02f)}");
                foreach (var member in moving.OrderByDescending(member => member.distance).Take(8))
                    Line($"  {ShrineCityLayout.BodyId(member.index)} delta={member.distance:F4}m " +
                        $"speed={member.speed:F4}m/s nearWater={member.nearWater}");
            }
        }

        // Direct timing without profiler markers: run physics steps by hand and time each one with a stopwatch.
        static void PhysicsStepProbe(int steps)
        {
            var mode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            var watch = new System.Diagnostics.Stopwatch(); var each = new List<double>();
            try
            {
                for (int i = 0; i < steps; i++)
                {
                    watch.Restart(); Physics.Simulate(Time.fixedDeltaTime); watch.Stop();
                    each.Add(watch.Elapsed.TotalMilliseconds);
                }
            }
            finally { Physics.simulationMode = mode; }
            each.Sort();
            double mean = each.Average(), median = each[each.Count / 2], worst = each[each.Count - 1];
            Line($"COST physics step probe steps={steps} msPerStep mean={mean:F1} median={median:F1} worst={worst:F1} " +
                 $"=> at 4 steps per frame {4 * mean:F0} ms of physics per frame; awake={Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Count(b => !b.IsSleeping() && !b.isKinematic)}");
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds, cap = Time.realtimeSinceStartup + Mathf.Max(60, seconds * 20);
            while (Time.time < end && Time.realtimeSinceStartup < cap) { yield return null; cost?.Sample(); }
            if (Time.time < end) throw new InvalidOperationException($"{seconds} s of game time did not pass within {Mathf.Max(60, seconds * 20):F0} s of real time");
        }
        // Waits a game-time window and logs how long it took in real time (the simulation speed).
        static IEnumerator Timed(string label, float seconds)
        {
            float game = Time.time, real = Time.realtimeSinceStartup;
            cost = new PhaseCost();
            yield return Wait(seconds);
            Line(cost.End(label)); cost = null;
            float g = Time.time - game, r = Time.realtimeSinceStartup - real;
            Line($"TIME {label} game={g:F1}s real={r:F1}s speed={(r > 0 ? g / r : 0):F2}x");
        }

        static IEnumerator LoadMap()
        {
            MatchSetup.MapId = "mode-shrine-city";
            MatchSetup.ModeId = "demo";
            MatchSetup.ApplyMap();
            yield return Wait(1);
        }
        static CastleGenerator Map() => Object.FindObjectsByType<CastleGenerator>(FindObjectsSortMode.None)
            .FirstOrDefault(g => g.settings.layoutPreset == ShrineCityLayout.Preset && g.Bodies.Count > 0);

        static IEnumerator Checks(string part)
        {
            bool parkBeforeMap = part == "wake-parked" || part == "rest-lifecycle";
            bool wake = parkBeforeMap || part == "wake" || part == "wake-ground" || part == "hall-clearance" || part == "hall-measured";
            bool physics = part != "spawn" && part != "transfer" && part != "transferB", spawning = part != "physics" && !wake;
            bool lakeAndSpawn = part != "transfer" && part != "transferB";
            Application.runInBackground = true; AudioListener.volume = 0;
            float until = Time.realtimeSinceStartup + 45; CastlePlaySession session;
            while (!(session = Object.FindFirstObjectByType<CastlePlaySession>()) && Time.realtimeSinceStartup < until) yield return null;
            Check(session, "Game.unity solo session exists");
            yield return Wait(4);
            if (Services.Session?.SurvivorBots != null) { Services.Session.SurvivorBots.AutoFill = false; Services.Session.SurvivorBots.Clear(); }
            var parkedBeforeLoad = parkBeforeMap ? session.Player?.transform.gameObject : null;
            if (parkBeforeMap)
            {
                Check(parkedBeforeLoad && parkedBeforeLoad.activeSelf, "The real survivor is active before parking");
                parkedBeforeLoad.SetActive(false);
            }

            // 1. Build
            yield return LoadMap();
            var map = Map();
            Check(map, "Shrine City map loads from the lobby catalog (mode-shrine-city)");
            Check(map.Bodies.Count == ShrineCityLayout.BodyCount, $"All {ShrineCityLayout.BodyCount} authored bodies spawned");
            int joints = map.GetComponentsInChildren<FixedJoint>().Length;
            Check(joints > 1000, $"Timber joints built ({joints})");
            if (part == "rest-lifecycle")
            {
                Check(parkedBeforeLoad && !parkedBeforeLoad.activeSelf, "The survivor stays parked before the first load");
                try
                {
                    yield return ObserveRestLifecycle(map, "first load");
                    map.Rebuild();
                    yield return Wait(1);
                    yield return ObserveRestLifecycle(map, "unmodified rebuild");
                }
                finally
                {
                    if (parkedBeforeLoad) parkedBeforeLoad.SetActive(true);
                }
                yield break;
            }

            if (part == "replica-fixed-supports")
            {
                CheckReplicaFixedSupports(map);
                yield break;
            }

            if (part == "hall-native-wake")
            {
                yield return CompareHallNativeWakePairs(map);
                yield break;
            }

            if (part == "hall-clearance" || part == "hall-measured")
            {
                yield return CompareHallClearance(map, part == "hall-measured");
                yield break;
            }

            if (spawning)
            {
            // 2. Spawn, drown and respawn, then the layout transfer (cheap checks first: the physics phases are slow in real time)
            var player = session.Player;
            float water = Services.World.WaterHeight(map.transform.position);
            if (lakeAndSpawn)
            {
            var spawn = session.Modes.SpawnPoint(-1, 0, "survivor", session.Modes.LocalActorId);
            player.Place(spawn, Quaternion.identity);
            yield return Wait(2);
            Check(NetworkActors.Alive(player) && player.transform.position.y > water + .2f,
                $"Survivor spawns alive and dry at the match spawn ({spawn})");
            yield return LakeAndRespawn(session, map, water);
            }

            // Transfer (what a joining player's machine does: SaveLayout/LoadLayout rebuilds the town), in three arms that tell
            // apart the town itself, a player spawning onto it, and a rebuild under a player already standing on it.
            string Under()
            {
                var who = Services.Session?.Player; if (who == null) return "no survivor";
                var at = who.transform.position; string on = "nothing";
                if (Physics.Raycast(at + Vector3.up * .5f, Vector3.down, out var hit, 4, ~0, QueryTriggerInteraction.Ignore))
                { var rb = hit.collider.attachedRigidbody; int k = rb ? map.Bodies.IndexOf(rb) : -1; on = k >= 0 ? $"{ShrineCityLayout.Building(k)}/{ShrineCityLayout.BodyId(k)}" : hit.collider.name; }
                return $"survivor at {at} on {on}";
            }
            var westSpawn = map.transform.position + new Vector3(-19.73f, 10.82f - map.transform.position.y, 7.10f - map.transform.position.z);
            var survivorObject = player.transform.gameObject;
            // A real spawn: the round's own spawn point for this survivor, computed against the town as it stands now.
            Vector3 GameSpawn() => session.Modes.SpawnPoint(-1, 0, "survivor", session.Modes.LocalActorId);
            int armAFell = -1, armABroken = -1;
            // RunSpawn: the town alone once. RunTransfer: the town alone twice (A, A2: the pass criteria).
            // RunTransferB: two quick rebuilds (P: calibration only, no stand), then B, the 3rd rebuild where copies have lost
            // joints by themselves, followed by a spawn onto it if it stayed intact.
            string[] arms = part == "transferB" ? new[] { "P", "P2", "B" } : lakeAndSpawn ? new[] { "A" } : new[] { "A", "A2" };
            const float standSeconds = 8;
            foreach (var arm in arms)
            {
                survivorObject.SetActive(false);
                string saved = map.SaveLayout();
                bool loaded = map.LoadLayout(saved, map.Bodies.Count, new Pose(map.transform.position, map.transform.rotation), map.transform.lossyScale);
                yield return Wait(1);
                map = Map();
                Line($"TRANSFER {arm} scene after rebuild: generators={Object.FindObjectsByType<CastleGenerator>(FindObjectsSortMode.None).Length} " +
                     $"trackers={Object.FindObjectsByType<ShrineCityJoints>(FindObjectsSortMode.None).Length} joints={Object.FindObjectsByType<FixedJoint>(FindObjectsSortMode.None).Length} " +
                     $"blockBodies={Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Count(b => b.GetComponent<CastleBlock>())} mapBodies={map.Bodies.Count(b => b)}");
                if (arm == "A" || arm == "P") Check(loaded && map.Bodies.Count == ShrineCityLayout.BodyCount, "Layout transfer: SaveLayout/LoadLayout rebuilds the same bodies");
                var armTracker = map.GetComponentInChildren<ShrineCityJoints>();
                var origin = map.Bodies.Select(b => b ? b.position : Vector3.zero).ToArray();
                // One sampler from the rebuild on: each joint's force, torque and limits every step, and for every joint that
                // disappears, why (destroyed, or its body switched off) and when.
                var watched = map.GetComponentsInChildren<FixedJoint>(true).ToList();
                int startJoints = watched.Count;
                var names = watched.ToDictionary(j => j, j => $"{j.name}+{(j.connectedBody ? j.connectedBody.name : "?")}");
                var lastForce = new Dictionary<FixedJoint, float>(); var lastLimit = new Dictionary<FixedJoint, float>();
                var lastTorque = new Dictionary<FixedJoint, float>(); var torqueLimit = new Dictionary<FixedJoint, float>();
                var gone = new List<string>(); float rebuiltAt = Time.time - 1;
                IEnumerator Sample(float seconds, System.Func<bool> stop)
                {
                    float until = Time.time + seconds;
                    while (Time.time < until && (stop == null || !stop()))
                    {
                        yield return new WaitForFixedUpdate();
                        foreach (var j in watched)
                        {
                            if (!names.ContainsKey(j)) continue;
                            bool off = j && !j.gameObject.activeInHierarchy;
                            if (j && !off)
                            {
                                lastForce[j] = j.currentForce.magnitude; lastLimit[j] = j.breakForce;
                                lastTorque[j] = j.currentTorque.magnitude; torqueLimit[j] = j.breakTorque;
                                continue;
                            }
                            if (gone.Count < 300)
                                gone.Add($"{names[j]} {(off ? "body switched off" : "destroyed")} at t={Time.time - rebuiltAt:F2}s " +
                                         $"force={(lastForce.TryGetValue(j, out var f) ? f : -1):F0}/{(lastLimit.TryGetValue(j, out var l) ? l : -1):F0}N " +
                                         $"torque={(lastTorque.TryGetValue(j, out var t) ? t : -1):F0}/{(torqueLimit.TryGetValue(j, out var tl) ? tl : -1):F0}Nm");
                            names.Remove(j);
                        }
                    }
                }
                int Missing() => startJoints - names.Count;
                int Fell() => map.Bodies.Select((b, k) => b && Vector3.Distance(b.position, origin[k]) > 1 ? 1 : 0).Sum();
                string State() => $"calibrated at t={(armTracker ? armTracker.CalibratedAt : -1):F1}s (still loading {(armTracker ? armTracker.StillLoading : -1)}), " +
                                   $"slept at t={(armTracker ? armTracker.SleptAt : -1):F1}s (still moving {(armTracker ? armTracker.StillMoving : -1)}), " +
                                   $"inactive bodies {map.Bodies.Count(b => b && !b.gameObject.activeInHierarchy)}";

                // Calibration (and for B, the empty wait until the copy sleeps).
                if (arm == "B") yield return Sample(20, () => armTracker && armTracker.Calibrated && armTracker.SleptAt >= 0);
                else yield return Sample(20, () => !armTracker || armTracker.Calibrated);
                Line($"TRANSFER {arm} before the stand: joints lost {Missing()} of {startJoints}, fell {Fell()}; {State()}");
                foreach (var g in gone.Take(15)) Line($"  {arm} gone {g}");
                if (arm == "P" || arm == "P2") continue;

                int lostBefore = gone.Count;
                if (arm == "B")
                {
                    if (Missing() <= 5)
                    {
                        survivorObject.SetActive(true);
                        var bSpawn = GameSpawn();
                        player.Place(bSpawn, Quaternion.identity);
                        Line($"TRANSFER B spawned at {bSpawn}: {Under()}");
                    }
                    else Line("TRANSFER B skipped the spawn: the empty copy had already lost joints");
                }
                float height = player.transform.position.y;
                origin = map.Bodies.Select(b => b ? b.position : Vector3.zero).ToArray();
                int standStart = Missing();
                yield return Sample(standSeconds, null);
                int armFell = Fell(), armBroken = Missing() - standStart;
                Line($"TRANSFER {arm} stand ({standSeconds} s): fell>1m={armFell} jointsBroken={armBroken} awake={Awake(map)}; {State()}" +
                     (survivorObject.activeSelf ? $"; survivor height change {player.transform.position.y - height:F2} m, {Under()}" : ""));
                foreach (var g in gone.Skip(lostBefore).Take(15)) Line($"  {arm} gone {g}");
                if (arm == "A" || arm == "A2") { armAFell = Mathf.Max(armAFell, armFell); armABroken = Mathf.Max(armABroken, armBroken); }
            }
            if (part == "transferB") { survivorObject.SetActive(true); armAFell = 0; armABroken = 0; }   // B is diagnostic only
            survivorObject.SetActive(true);
            // The town alone (arm A) must stand and keep its joints; B and C are logged for the spawn and reset cases.
            Check(armAFell == 0, "The transferred town stands 10 s, twice (no body falls more than 1 m)");
            Check(armABroken <= 5, $"The transferred town keeps its joints while standing, twice (worst {armABroken} broke; fresh stands break 0-2)");
            }
            if (!physics) yield break;

            // Fresh town for the stand
            if (spawning) { yield return LoadMap(); map = Map(); }

            // 3. Stand untouched (20 s at the tuned joint strength), from the moment the joint limits are set
            { var calib = map.GetComponentInChildren<ShrineCityJoints>(); for (float waited = 0; waited < 20 && calib && !calib.Calibrated; waited += .5f) yield return Wait(.5f);
              Line($"STAND begins after calibration at t={(calib ? calib.CalibratedAt : -1):F1}s (joints still loading: {(calib ? calib.StillLoading : -1)})"); }
            Line($"JOINT SCALE {ShrineCityLayout.JointScale}");
            var start = map.Bodies.Select(b => b.position).ToArray();
            int standJoints = map.GetComponentsInChildren<FixedJoint>().Length;
            Capture(map, "ShrineCity-Stand-Start.png");
            // The wake diagnosis measures the town alone: a survivor standing on a body keeps its island awake.
            var parked = wake ? Services.Session?.Player?.transform.gameObject : null;
            if (parkBeforeMap)
                Check(parked && parked == parkedBeforeLoad && !parked.activeSelf, "The same parked survivor stayed inactive through map creation and seam calibration");
            if (parked) { parked.SetActive(false); Line("WAKE survivor parked (inactive) for the stand and the wake probe"); }
            yield return Timed("stand", 20);
            Line($"SLEEP after the 20 s stand: awake={Awake(map)} of {map.Bodies.Count(b => b && !b.isKinematic)} dynamic");
            var restTracker = map.GetComponentInChildren<ShrineCityJoints>();
            if (restTracker) { Line($"REST joints broken during the stand: {restTracker.BreakLog.Count}; calibrated at t={restTracker.CalibratedAt:F1}s; town slept at t={restTracker.SleptAt:F1}s (-1 = never; still moving at the last check: {restTracker.StillMoving})"); foreach (var b in restTracker.BreakLog) Line("  rest broke " + b); }
            if (parkBeforeMap)
            {
                yield return LogNaturalRestMotion(map);
                parked.SetActive(true);
                yield break;
            }
            if (part == "wake-ground")
            {
                yield return CompareHallGroundContact(map);
                if (parked) parked.SetActive(true);
                yield break;
            }
            if (part == "wake") yield return LogNaturalRestMotion(map);
            yield return WakeProbe(map, part == "wake");
            PhysicsStepProbe(25);
            if (parked) parked.SetActive(true);
            if (part == "wake") yield break;
            var moved = map.Bodies.Select((b, i) => b ? Vector3.Distance(b.position, start[i]) : 999f).ToArray();
            int fell = moved.Count(m => m > 1), shifted = moved.Count(m => m > .1f);
            int worst = Array.IndexOf(moved, moved.Max());
            Line($"STAND bodies={moved.Length} moved>0.1m={shifted} fell>1m={fell} worst={moved[worst]:F2}m ({ShrineCityLayout.Building(worst)} / {ShrineCityLayout.BodyId(worst)})");
            Line($"STAND joints snapped while standing: {standJoints - map.GetComponentsInChildren<FixedJoint>().Length}");
            var tracker = map.GetComponentInChildren<ShrineCityJoints>();
            if (tracker) foreach (var b in tracker.BreakLog.Take(20)) Line("  broke " + b);
            foreach (int i in Enumerable.Range(0, moved.Length).OrderByDescending(i => moved[i]).Take(10))
                Line($"  moved {moved[i]:F2} m  {ShrineCityLayout.Building(i)} / {ShrineCityLayout.BodyId(i)}  y={start[i].y - map.transform.position.y:F1}");
            Capture(map, "ShrineCity-Stand-20s.png");
            Check(fell == 0, "The town stands untouched for 20 s (no body falls more than 1 m)");

            // 4. Gameplay force: the game's own earthquake disaster at its in-match settings (25 s, the menu default)
            var quakeStart = map.Bodies.Select(b => b.position).ToArray();
            int quakeJoints = map.GetComponentsInChildren<FixedJoint>().Length;
            var quake = BreakwaterVillageChecks.MakeHazard("Earthquake", new Dictionary<string, float>
                { { "force", 8 }, { "frequency", 2 }, { "vertical", .25f }, { "warning", 0 }, { "duration", 25 } });
            quake.Begin();
            Check(quake.Active, "The earthquake disaster begins on Shrine City through normal map validation");
            yield return Timed("earthquake", 25.5f);
            quake.End(); Object.Destroy(quake.gameObject);
            yield return Wait(3);
            int quakeFell = map.Bodies.Select((b, i) => b && Vector3.Distance(b.position, quakeStart[i]) > 1 ? 1 : 0).Sum();
            int quakeBroken = quakeJoints - map.GetComponentsInChildren<FixedJoint>().Length;
            Line($"EARTHQUAKE match settings (8 m/s2, 2 Hz, vertical .25) 25 s fell>1m={quakeFell} jointsBroken={quakeBroken}");
            Capture(map, "ShrineCity-Earthquake.png");
            Check(quakeFell >= 5 && quakeBroken >= 10, "The in-match earthquake breaks the town (5+ bodies fall, 10+ joints snap)");

            // Fresh town for the scripted collapse
            yield return LoadMap();
            yield return Wait(4);
            map = Map();

            // 5. Collapse: knock out each target building's ground floor (upright bodies taller than 1 m near its base)
            var bounds = map.Bodies.Select(b => BodyBounds(b)).ToArray();
            var baseOf = new Dictionary<string, float>();
            for (int i = 0; i < bounds.Length; i++)
            {
                string b = ShrineCityLayout.Building(i);
                if (!baseOf.TryGetValue(b, out var low) || bounds[i].min.y < low) baseOf[b] = bounds[i].min.y;
            }
            var removed = new HashSet<int>();
            for (int i = 0; i < bounds.Length; i++)
            {
                string b = ShrineCityLayout.Building(i);
                if (Targets.Contains(b) && bounds[i].min.y < baseOf[b] + 2.5f && bounds[i].size.y > 1) removed.Add(i);
            }
            var before = map.Bodies.Select(b => b.position).ToArray();
            int jointsBefore = map.GetComponentsInChildren<FixedJoint>().Length;
            foreach (int i in removed) map.Bodies[i].gameObject.SetActive(false);
            foreach (var b in map.Bodies) if (b && b.gameObject.activeInHierarchy) b.WakeUp();
            yield return Timed("collapse", 6);
            int collapsed = 0;
            for (int i = 0; i < map.Bodies.Count; i++)
                if (!removed.Contains(i) && map.Bodies[i] && Vector3.Distance(map.Bodies[i].position, before[i]) > 1) collapsed++;
            int broken = jointsBefore - map.GetComponentsInChildren<FixedJoint>().Length;
            Line($"COLLAPSE removed={removed.Count} fell>1m={collapsed} jointsBroken={broken}");
            Capture(map, "ShrineCity-Collapse-6s.png");
            Check(collapsed >= 50 && broken >= 30, "Knocking out the ground floors collapses the buildings (50+ bodies fall, 30+ joints snap)");

        }

        // Drop the survivor in the open lake: it must be eliminated, then respawn alive above the water and stay alive 3 s.
        static IEnumerator LakeAndRespawn(CastlePlaySession session, CastleGenerator map, float water)
        {
            var player = session.Player;
            bool died = false;
            void OnDeath(GameObject who, GameObject source) { if (who == player.gameObject) died = true; }
            GameEvents.Eliminated += OnDeath;
            try
            {
                var lake = map.transform.TransformPoint(new Vector3(0, -1.2f, -150));
                player.Place(lake, Quaternion.identity);
                for (float end = Time.time + 6; Time.time < end && !died;) yield return null;
                Check(died, "Falling into the open lake eliminates the survivor");
                // The respawn follows the death transition: wait until the survivor is moved away from the lake.
                float waited = 0;
                for (float end = Time.time + 20; Time.time < end; waited += Time.deltaTime)
                {
                    var p = session.Player;
                    // Respawned = teleported: above the water and moved sideways off the lake point (sinking does not count).
                    if (p != null && NetworkActors.Alive(p) && p.transform.position.y > water &&
                        Vector3.ProjectOnPlane(p.transform.position - lake, Vector3.up).magnitude > 5) break;
                    yield return null;
                }
                yield return Wait(.5f);
                var back = session.Player;
                Line($"RESPAWN moved off the lake after {waited:F1} s");
                Vector3 landed = back.transform.position;
                died = false;
                yield return Wait(3);                       // the respawn spot must keep the survivor alive (no sinking, no drowning)
                bool alive = NetworkActors.Alive(back);
                Line($"RESPAWN alive={alive} at={landed} now={back.transform.position} water={water:F2} eliminatedAgain={died}");
                Check(alive && !died && landed.y > water + .05f, "Survivor respawns alive above the water and stays alive for 3 s");
            }
            finally { GameEvents.Eliminated -= OnDeath; }
        }

        static IEnumerator MatchFlow(string part)
        {
            bool intact = part != "quake", quaking = part != "art";
            Application.runInBackground = true; AudioListener.volume = 0;
            float until;
            if (!intact)
            {
                // Game.unity directly, then Shrine City in the demo mode (as the lobby would choose it)
                for (until = Time.realtimeSinceStartup + 45; !Object.FindFirstObjectByType<CastlePlaySession>() && Time.realtimeSinceStartup < until;) yield return null;
                yield return Wait(4);
                if (Services.Session?.SurvivorBots != null) { Services.Session.SurvivorBots.AutoFill = false; Services.Session.SurvivorBots.Clear(); }
                yield return LoadMap();
            }
            else
            {
            // 1. Lobby: choose the demo mode, then Shrine City, through the room's match settings
            IslandLobby lobby = null;
            until = Time.realtimeSinceStartup + 60;
            while (!((lobby = IslandLobby.Current) && lobby.Player != null && lobby.Room && lobby.Room.Catalog) && Time.realtimeSinceStartup < until) yield return null;
            Check(lobby && lobby.Room && lobby.Room.Catalog, "Lobby.unity loads with its match room");
            var room = lobby.Room;
            int mode = Array.FindIndex(room.Catalog.modes, m => m.id == "demo");
            int mapIndex = Array.FindIndex(room.Catalog.maps, m => m.id == "mode-shrine-city");
            Check(mode >= 0 && mapIndex >= 0, "Shrine City and the demo mode are in the lobby's match settings");
            room.SelectMode(mode);
            for (until = Time.realtimeSinceStartup + 5; room.ModeIndex != mode && Time.realtimeSinceStartup < until;) yield return null;
            room.SelectMap(mapIndex);
            for (until = Time.realtimeSinceStartup + 5; room.MapIndex != mapIndex && Time.realtimeSinceStartup < until;) yield return null;
            var setup = room.Setup; setup.population = 1; setup.hands = 0;
            setup.rules.countdownSeconds = 0; setup.rules.automaticDisasters = false;   // the Earthquake is started from the menu below
            room.ConfigureSetup(setup);
            yield return Wait(1);
            Check(room.MapIndex == mapIndex && room.ModeIndex == mode && room.CanLaunch, "Lobby match settings select Shrine City (demo) and can launch");
            room.Launch();
            }

            // 2. Game.unity: the real round on Shrine City
            CastlePlaySession session = null;
            for (until = Time.realtimeSinceStartup + 90; Time.realtimeSinceStartup < until; )
            {
                session = Services.Session as CastlePlaySession;
                if (session && session.Modes && session.Player != null) break;
                yield return null;
            }
            Check(session && session.Modes && session.Player != null, intact ? "Launching from the lobby loads Game.unity with a match session" : "Game.unity has a match session");
            CastleGenerator map = null;
            for (until = Time.realtimeSinceStartup + 60; !(map = Map()) && Time.realtimeSinceStartup < until;) yield return null;
            Check(map && map.Bodies.Count == ShrineCityLayout.BodyCount, $"Game.unity builds Shrine City from the lobby choice ({ShrineCityLayout.BodyCount} bodies)");
            for (until = Time.realtimeSinceStartup + 30; session.Modes.Frame.phase != RoundPhase.Playing && Time.realtimeSinceStartup < until;) yield return null;
            Check(session.Modes.Frame.phase == RoundPhase.Playing, $"A real {session.Modes.Rules.mode} round is playing");
            session.SetMenu(false); if (session.Social != null) session.Social.VoiceEnabled = false;
            int joints = map.GetComponentsInChildren<FixedJoint>().Length;
            Line($"MATCH map={MatchSetup.MapId} mode={session.Modes.Rules.mode} bodies={map.Bodies.Count} joints={joints} bots={session.SurvivorBots?.Members?.Count() ?? 0}");
            PhysicsFingerprint(map);
            if (part == "eye" || part == "surface")
            {
                yield return Wait(2);
                if (part == "surface")
                {
                    ArtChecks(map, "surface review");
                    ReportSurfaceFinish(map);
                    CheckLit(CaptureStreet(map, "ShrineCity-Match-Street-Intact.png"), "torii surface review");
                    CheckLit(Capture(map, "ShrineCity-Match-Overview-Intact.png"), "overview lighting review");
                    CheckLit(CaptureShore(map, "ShrineCity-Match-Shoreline-Intact.png"), "shoreline lighting review");
                }
                float eyeWater = CaptureDrySpawn(session, map);
                yield return LakeAndRespawn(session, map, eyeWater);
                yield break;
            }
            yield return Timed("round start", intact ? 5 : 4.5f);   // joints calibrate after 4 s
            Line($"SLEEP at round start: awake={Awake(map)} of {map.Bodies.Count(b => b && !b.isKinematic)} dynamic");
            // The quake part trusts RunMatchArt for the intact checks and spends its time on the quake.
            int artBefore = intact ? ArtChecks(map, "intact") : ShrineCityArt.BodyCount;
            if (intact)
            {
            // Render cost: the same 3 game seconds with the art shown, then hidden.
            var artLooks = map.Bodies.Where(b => b).SelectMany(b => b.GetComponentsInChildren<MeshRenderer>(true)).Where(r => r.name == ShrineCityArt.ChildName).ToList();
            ReportSurfaceFinish(map);
            yield return Timed("art shown", 3);
            foreach (var r in artLooks) r.enabled = false;
            yield return Timed("art hidden", 3);
            foreach (var r in artLooks) r.enabled = true;
            PhysicsStepProbe(25);
            yield return DenseWavePerformance.ProfileTop(20, Line);
            CheckLit(CaptureStreet(map, "ShrineCity-Match-Street-Intact.png"), "street, intact");
            CheckLit(Capture(map, "ShrineCity-Match-Overview-Intact.png"), "overview, intact");
            CheckLit(CaptureShore(map, "ShrineCity-Match-Shoreline-Intact.png"), "shoreline, intact");

            // 3. Spawn where the round put the survivor, then the lake and the respawn.
            float water = CaptureDrySpawn(session, map);
            yield return LakeAndRespawn(session, map, water);
            }
            if (!quaking) yield break;

            // 4. The match's own Earthquake, started from the in-game disasters menu at its default settings
            var demo = Services.Session.Demo;
            Check(demo != null && demo.DemoMode && demo.CanCommand, "The round's disaster controls are available");
            int quake = -1;
            for (int i = 0; i < demo.DisasterCount; i++) if (demo.DisasterLabel(i).IndexOf("quake", StringComparison.OrdinalIgnoreCase) >= 0) { quake = i; break; }
            Check(quake >= 0, "The disasters menu lists the Earthquake");
            var names = demo.DisasterParameters(quake); var values = demo.DisasterValues(quake);
            Line("EARTHQUAKE settings " + string.Join(", ", names.Select((n, i) => $"{n.id}={(values != null && i < values.Length ? values[i] : n.initial)}{n.unit}")));
            var before = map.Bodies.Select(b => b.position).ToArray();
            int jointsBefore = map.GetComponentsInChildren<FixedJoint>().Length;
            // Time the hazard itself with the game's own HazardStarted/HazardEnded events (the menu status can list other things).
            float started = -1, ended = -1;
            void OnStart(HazardType type, Vector3 at) { if (started < 0 && type && type.name.IndexOf("quake", StringComparison.OrdinalIgnoreCase) >= 0) started = Time.time; }
            void OnEnd(HazardType type, Vector3 at) { if (ended < 0 && type && type.name.IndexOf("quake", StringComparison.OrdinalIgnoreCase) >= 0) ended = Time.time; }
            GameEvents.HazardStarted += OnStart; GameEvents.HazardEnded += OnEnd;
            float launched = Time.time, launchedReal = Time.realtimeSinceStartup;
            try
            {
                Line("EARTHQUAKE launch: " + demo.LaunchDisaster(quake));
                for (until = launchedReal + 60; started < 0 && Time.realtimeSinceStartup < until;) yield return null;
                Check(started >= 0, "The Earthquake starts in the round (" + demo.Status + ")");
                var quakeCost = new PhaseCost();
                for (until = launchedReal + 600; ended < 0 && Time.realtimeSinceStartup < until;) { yield return null; quakeCost.Sample(); }
                Line(quakeCost.End("match earthquake"));
                Line($"EARTHQUAKE status when the hazard ended: \"{demo.Status}\"");
            }
            finally { GameEvents.HazardStarted -= OnStart; GameEvents.HazardEnded -= OnEnd; }
            bool endedItself = ended >= 0;
            float ran = (endedItself ? ended : Time.time) - launched, ranReal = Time.realtimeSinceStartup - launchedReal;
            Line($"TIME match earthquake game={ran:F1}s real={ranReal:F1}s speed={(ranReal > 0 ? ran / ranReal : 0):F2}x");
            if (!endedItself) demo.Run(DemoCommand.StopDisasters);
            yield return Wait(1);
            int fell = map.Bodies.Select((b, i) => b && Vector3.Distance(b.position, before[i]) > 1 ? 1 : 0).Sum();
            int broken = jointsBefore - map.GetComponentsInChildren<FixedJoint>().Length;
            Line($"EARTHQUAKE in round: hazard {(endedItself ? "ended itself" : "still running at the 600 s real-time cap, stopped")} {ran:F1} game s after launch; fell>1m={fell} jointsBroken={broken}");
            Check(endedItself, "The Earthquake ends on its own (HazardEnded raised at warning + duration in game time)");
            // Checks first, captures last: the PASS/FAIL lines land even if a capture is slow.
            Check(fell >= 5 && broken >= 10, "The match Earthquake breaks the town (5+ bodies fall, 10+ joints snap)");
            Check(session.Modes.Frame.phase == RoundPhase.Playing || session.Modes.Frame.phase == RoundPhase.Victory || session.Modes.Frame.phase == RoundPhase.Results,
                $"The round is still running normally after the Earthquake ({session.Modes.Frame.phase})");
            Check(ArtChecks(map, "after the earthquake") == artBefore, "Every body keeps its art through the earthquake");
            CheckLit(CaptureStreet(map, "ShrineCity-Match-Street-AfterQuake.png"), "street, after the earthquake");
            CheckLit(Capture(map, "ShrineCity-Match-Overview-AfterQuake.png"), "overview, after the earthquake");
        }

        static IEnumerator SweepRuns()
        {
            Application.runInBackground = true; AudioListener.volume = 0;
            float until = Time.realtimeSinceStartup + 45; CastlePlaySession session;
            while (!(session = Object.FindFirstObjectByType<CastlePlaySession>()) && Time.realtimeSinceStartup < until) yield return null;
            Check(session, "Game.unity solo session exists");
            yield return Wait(4);
            if (Services.Session?.SurvivorBots != null) { Services.Session.SurvivorBots.AutoFill = false; Services.Session.SurvivorBots.Clear(); }
            foreach (float scale in new[] { 1f, .7f, .7f, .5f, .5f, .3f, .3f, .2f, .2f })
            {
                ShrineCityLayout.JointScale = scale;
                yield return LoadMap(); yield return Wait(1);
                var map = Map();
                var start = map.Bodies.Select(b => b.position).ToArray();
                int joints = map.GetComponentsInChildren<FixedJoint>().Length;
                yield return Wait(8);
                int standFell = map.Bodies.Select((b, i) => b && Vector3.Distance(b.position, start[i]) > 1 ? 1 : 0).Sum();
                int standBroken = joints - map.GetComponentsInChildren<FixedJoint>().Length;
                var settled = map.Bodies.Select(b => b.position).ToArray();
                int before = map.GetComponentsInChildren<FixedJoint>().Length;
                float peak = 0;
                var quake = BreakwaterVillageChecks.MakeHazard("Earthquake", new Dictionary<string, float>
                    { { "force", 8 }, { "frequency", 2 }, { "vertical", .25f }, { "warning", 0 }, { "duration", 30 } });   // in-match defaults
                quake.Begin();
                for (float end = Time.time + 30.5f, cap = Time.realtimeSinceStartup + 600; Time.time < end && Time.realtimeSinceStartup < cap;)
                {
                    foreach (var b in map.Bodies) if (b && b.gameObject.activeInHierarchy) peak = Mathf.Max(peak, b.linearVelocity.magnitude);
                    yield return Wait(.25f);
                }
                quake.End(); Object.Destroy(quake.gameObject);
                yield return Wait(3);
                int quakeFell = map.Bodies.Select((b, i) => b && Vector3.Distance(b.position, settled[i]) > 1 ? 1 : 0).Sum();
                int quakeBroken = before - map.GetComponentsInChildren<FixedJoint>().Length;
                Line($"SWEEP scale={scale} stand fell={standFell} snapped={standBroken} | match quake (8 m/s2, 2 Hz, 30 s) fell={quakeFell} snapped={quakeBroken} peakSpeed={peak:F2} m/s");
                Capture(map, $"ShrineCity-Sweep-{scale}-{Time.frameCount}.png");
            }
            ShrineCityLayout.JointScale = ShrineCityLayout.DefaultJointScale;
        }

        static float CaptureDrySpawn(CastlePlaySession session, CastleGenerator map)
        {
            var player = session.Player;
            float water = Services.World.WaterHeight(map.transform.position);
            Vector3 spawned = player.transform.position;
            Check(NetworkActors.Alive(player) && spawned.y > water + .2f, $"Survivor spawns alive and dry at the round's spawn ({spawned})");
            var eye = spawned + Vector3.up * .82f;
            var focus = Vector3.MoveTowards(eye, map.transform.position + Vector3.up * 12, 20);
            // The tablet has a rendered shell in addition to its canvas. Hide the complete
            // tablet and the local avatar's visual meshes only while the review camera draws.
            var menus = Object.FindObjectsByType<CastleWorldMenu>(FindObjectsSortMode.None)
                .Where(menu => menu.gameObject.activeSelf).ToArray();
            var bodyVisuals = player.transform.GetComponentsInChildren<Renderer>()
                .Where(renderer => !renderer.forceRenderingOff).ToArray();
            try
            {
                foreach (var menu in menus) menu.gameObject.SetActive(false);
                foreach (var renderer in bodyVisuals) renderer.forceRenderingOff = true;
                Check(Object.FindFirstObjectByType<CastleWorldMenu>() == null, "The player-eye camera has no world tablet in its path");
                CheckLit(Capture(map, "ShrineCity-Match-PlayerEye-Intact.png", eye, focus, 65), "walkable player eye");
                // These are spans of the front roof route. Resolve the live footing rather than
                // inferring a floor from an authored paver, wall, or the body root transform.
                var bridgePoints = new[] { new Vector2(-18.5f,-47.2f), new Vector2(-30,-41.3f),
                    new Vector2(0,-33.6f), new Vector2(10,-47.2f) };
                var bodies = new HashSet<Rigidbody>(map.Bodies.Where(body => body));
                RaycastHit footing = default;
                foreach (var bridge in bridgePoints)
                {
                    var origin = map.transform.TransformPoint(new Vector3(bridge.x, 0, bridge.y));
                    origin.y = water + 18;
                    footing = Physics.RaycastAll(origin, Vector3.down, 17.9f, ~0, QueryTriggerInteraction.Ignore)
                        .Where(hit => hit.point.y > water + .2f && hit.normal.y > .85f &&
                            hit.collider.attachedRigidbody && bodies.Contains(hit.collider.attachedRigidbody))
                        .OrderBy(hit => hit.distance).FirstOrDefault();
                    if (footing.collider) break;
                }
                Check(footing.collider, "The shrine approach camera rests over an existing dry roof route");
                int routeBody = map.Bodies.IndexOf(footing.collider.attachedRigidbody);
                Line($"APPROACH floor={footing.point} water={water:F2} body={ShrineCityLayout.BodyId(routeBody)}");
                var forecourtEye = footing.point + Vector3.up * .82f;
                var shrineFront = map.transform.TransformPoint(new Vector3(0, 13, -21));
                CheckLit(Capture(map, "ShrineCity-Match-Forecourt-Intact.png", forecourtEye, shrineFront, 65),
                    "dry approach, player eye");
            }
            finally
            {
                foreach (var menu in menus) if (menu) menu.gameObject.SetActive(true);
                foreach (var renderer in bodyVisuals) if (renderer) renderer.forceRenderingOff = false;
            }
            return water;
        }

        static void ReportSurfaceFinish(CastleGenerator map)
        {
            const string shaderName = "DeadlyJenga/Shrine City/Layered Surfaces";
            var gate = map.GetComponentsInChildren<MeshRenderer>()
                .FirstOrDefault(r => r.name.StartsWith("Torii upright",StringComparison.Ordinal));
            Check(gate && gate.sharedMaterial && gate.sharedMaterial.shader.name == shaderName &&
                Mathf.Approximately(gate.sharedMaterial.GetFloat("_Surface"),1), "Torii uses the red lacquer surface");
            foreach (string name in new[] { "Ceramic", "Timber", "Mineral", "Fuji Night", "Marsh Banks", "Shoji" })
            {
                var texture = Resources.Load<Texture2D>("ShrineCity/"+name);
                Check(texture,"Shrine City has the "+name+" texture");
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
                var android = importer.GetPlatformTextureSettings("Android");
                Line($"TEXTURE {name} active={EditorUserBuildSettings.activeBuildTarget} imported={texture.width}x{texture.height} format={texture.format} AndroidMax={android.maxTextureSize} AndroidOverride={android.overridden}");
            }
        }

        static Bounds BodyBounds(Rigidbody body)
        {
            var cs = body.GetComponentsInChildren<Collider>().Where(c => c.enabled && c.gameObject.layer == body.gameObject.layer).ToArray();
            if (cs.Length == 0) return new Bounds(body.position, Vector3.zero);
            var b = cs[0].bounds; foreach (var c in cs) b.Encapsulate(c.bounds); return b;
        }

        // Physics identity of the built town: art must not change any of these numbers.
        static void PhysicsFingerprint(CastleGenerator map)
        {
            var bodies = map.Bodies.Where(b => b).ToList();
            int colliders = bodies.Sum(b => b.GetComponentsInChildren<Collider>(true).Count(c => c.enabled && !c.isTrigger));
            int triggers = bodies.Sum(b => b.GetComponentsInChildren<Collider>(true).Count(c => c.enabled && c.isTrigger));
            int artColliders = bodies.Sum(b => b.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name == ShrineCityArt.ChildName).Sum(f => f.GetComponentsInChildren<Collider>(true).Length));
            var sleeps = string.Join("/", bodies.Where(b => !b.isKinematic).Select(b => b.sleepThreshold.ToString("0.###")).Distinct());
            Line($"PHYSICS bodies={bodies.Count} mass={bodies.Sum(b => (double)b.mass):F1} kinematic={bodies.Count(b => b.isKinematic)} solidColliders={colliders} triggers={triggers} joints={map.GetComponentsInChildren<FixedJoint>().Length} artColliders={artColliders} sleepThreshold={sleeps}");
            Check(artColliders == 0, "The art adds no colliders");
        }

        // Rendered art: every body's Visual carries baked art with a working material and a non-empty, non-black mesh.
        static int ArtChecks(CastleGenerator map, string when)
        {
            int withArt = 0, proxies = 0, missing = 0, broken = 0, empty = 0, black = 0, vertices = 0, astray = 0;
            foreach (var body in map.Bodies)
            {
                var art = body ? body.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == ShrineCityArt.ChildName) : null;
                if (!art) { proxies++; continue; }
                withArt++;
                var look = art.GetComponent<MeshRenderer>(); var mesh = art.sharedMesh;
                if (!look || !look.enabled || !look.sharedMaterial) { missing++; continue; }
                var shader = look.sharedMaterial.shader;
                if (!shader || !shader.isSupported || shader.name.Contains("InternalErrorShader") || shader.name.Contains("Hidden/")) broken++;
                if (!mesh || mesh.vertexCount == 0 || mesh.GetIndexCount(0) == 0) { empty++; continue; }
                vertices += mesh.vertexCount;
                // The art must still sit on its body: its bounds overlap the body's colliders (grown by 1 m).
                var shape = new Bounds(body.position, Vector3.zero); bool any = false;
                foreach (var c in body.GetComponentsInChildren<Collider>()) { if (!c.enabled) continue; if (!any) { shape = c.bounds; any = true; } else shape.Encapsulate(c.bounds); }
                shape.Expand(2); if (any && !shape.Intersects(look.bounds)) astray++;
                if (look.sharedMaterial.HasProperty("_BaseColor") && look.sharedMaterial.GetColor("_BaseColor").maxColorComponent < .05f) black++;
            }
            Line($"ART {when}: bodies={map.Bodies.Count} withArt={withArt} grayBoxProxies={proxies} missingMaterial={missing} badShader={broken} emptyMesh={empty} blackMaterial={black} artAwayFromBody={astray} vertices={vertices}");
            Check(withArt == ShrineCityArt.BodyCount && proxies == 0, $"Every body carries its authored art ({when}: {withArt} of {map.Bodies.Count})");
            Check(missing == 0 && broken == 0 && black == 0, $"Art materials: 0 missing, 0 magenta/unsupported, 0 black ({when})");
            Check(empty == 0, $"Art meshes: 0 empty ({when})");
            Check(astray == 0, $"Every body's art stays on its body ({when}: {astray} away)");
            return withArt;
        }

        // Eye height in front of the town gate, looking up at the hall.
        // A capture is lit when it is not mostly black: less than 10% of pixels darker than 1% luminance.
        static void CheckLit(Vector2 stats, string view) =>
            Check(stats.y < .10f && stats.x > .03f, $"The {view} view is lit, not black (mean luminance {stats.x:F3}, black pixels {stats.y:P0})");

        // From the open lake west of the town, looking at the shore and the training grounds.
        static Vector2 CaptureShore(CastleGenerator map, string file)
        {
            float water = Services.World != null ? Services.World.WaterHeight(map.transform.position) : map.transform.position.y;
            var o = map.transform.position;
            return Capture(map, file, new Vector3(o.x - 95, water + 3, o.z - 60), o + new Vector3(-35, 5, -10), 60);
        }

        static Vector2 CaptureStreet(CastleGenerator map, string file)
        {
            float water = Services.World != null ? Services.World.WaterHeight(map.transform.position) : map.transform.position.y;
            var eye = new Vector3(map.transform.position.x + 6, water + 1.8f, map.transform.position.z - 98);
            return Capture(map, file, eye, map.transform.position + Vector3.up * 12, 70);
        }

        static Vector2 Capture(CastleGenerator map, string file)
        {
            var centre = map.transform.position + Vector3.up * 10;
            return Capture(map, file, centre + new Vector3(110, 120, -190), centre, 50);
        }

        // Returns (mean luminance, share of near-black pixels).
        static Vector2 Capture(CastleGenerator map, string file, Vector3 eye, Vector3 target, float fov)
        {
            var go = new GameObject("Shrine City capture"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.farClipPlane = 3000; cam.nearClipPlane = .1f;
            go.transform.position = eye;
            go.transform.LookAt(target);
            var rt = new RenderTexture(1600, 900, 24); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
            var pixels = tex.GetPixels32(); double sum = 0; int black = 0;
            foreach (var c in pixels) { float l = (.2126f * c.r + .7152f * c.g + .0722f * c.b) / 255f; sum += l; if (l < .01f) black++; }
            var stats = new Vector2((float)(sum / pixels.Length), black / (float)pixels.Length);
            File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Report), file), tex.EncodeToPNG());
            cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(go);
            Line($"CAPTURE {file} meanLuminance={stats.x:F3} blackPixels={stats.y:P1}");
            return stats;
        }
    }

    public sealed class ShrineCityChecksDriver : MonoBehaviour { }

    // Test-only: records the force Unity reports when a joint on this body breaks.
    public sealed class ShrineCityJointBreakLog : MonoBehaviour
    {
        public static readonly List<string> Entries = new List<string>();
        void OnJointBreak(float breakForce) { if (Entries.Count < 400) Entries.Add($"{name} broke at {breakForce:F0}N t={Time.time:F2}"); }
    }
}
