using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q01 desktop proxy for the Quest frame-rate collapse. Launches each map from the real lobby, then
    // records idle, tsunami and two settled phases. Editor numbers are a desktop proxy, not Quest numbers.
    [InitializeOnLoad]
    public static class QuestMapPerfSweep
    {
        const string Key = "QuestMapPerfSweep";
        // Phases are counted in physics steps (50 per simulated second) so a slow host still simulates the same span.
        const int WarmupSteps = 250, IdleSteps = 500, WaveCapSteps = 1250, MinWaveSteps = 500, PokeSteps = 1000, AfterSteps = 500;
        const float PhaseWallCap = 75;
        const int AttributionWarmupSteps = 150, AttributionIdleSteps = 250, AttributionWaveSteps = 650, AttributionAfterSteps = 300;
        const float AttributionShortWallCap = 45;
        const string AttributionLabel = "walled-attribution";
        static string Report => ProjectPath.Report("QuestMapPerfSweep-" + SessionState.GetString(Key + "Label", "run") + ".txt");
        static string Json => ProjectPath.Report("QuestMapPerfSweep-" + SessionState.GetString(Key + "Label", "run") + ".json");
        static int failures;
        static string context;

        // Scenario = mapId[:token+token]. Tokens: iters, spec, group, all, thresh, sleep (CastleGenerator only),
        // poke (wake the tower with a push instead of a tsunami), profile (top script methods).
        // Each run must fit the pool's 10 minute test limit, so the sweep is split into several entry points.
        public static void RunAll() => Start("all",
            "castle", "mode-walled-castle", "mode-gingerbread-kingdom", "mode-twin-caldera",
            "mode-walled-castle:iters", "mode-walled-castle:spec", "mode-walled-castle:group", "mode-walled-castle:all");

        public static void RunWalledCastle() => Start("walled", "mode-walled-castle");
        public static void RunWalledAttribution() => Start(AttributionLabel, "mode-walled-castle:attribution");

        public static void RunWalledSleep() => Start("walled-sleep", "castle:warm", "mode-walled-castle:poke",
            "mode-walled-castle:sleep+poke", "mode-walled-castle:sleep+thresh+poke");

        public static void RunSettleOthers() => Start("settle-others", "castle:warm", "mode-gingerbread-kingdom",
            "mode-gingerbread-kingdom:thresh", "mode-twin-caldera:profile");

        public static void RunAfterFixWalled() => Start("after-fix-walled", "castle:warm", "mode-walled-castle:poke",
            "mode-walled-castle");

        // Gingerbread rubble sleep threshold: old (0 = project default) and new in one run, plus Twin Caldera water profile.
        public static void RunGingerbreadAndCaldera() => Start("gingerbread-caldera", "castle:warm",
            "mode-gingerbread-kingdom:oldsleep", "mode-gingerbread-kingdom", "mode-twin-caldera:profile");

        public static void RunAfterFixOthers() => Start("after-fix-others", "castle:warm", "mode-gingerbread-kingdom",
            "mode-twin-caldera");

        [Serializable] public sealed class Metric { public string name; public double mean, p95, max, perCallMean; public long calls; }
        [Serializable] public sealed class Phase
        {
            public string scenario, phase;
            public float seconds;
            public int frames, fixedSteps, dynamicBodies, colliders;
            public double frameMean, frameP95, frameMax;
            public double awakeMean; public int awakeMax, awakeEnd, displacedEnd;
            public List<Metric> metrics = new List<Metric>();
        }
        [Serializable] sealed class Results { public string note; public List<Phase> phases = new List<Phase>(); }
        static Results results;

        static QuestMapPerfSweep() => EditorApplication.playModeStateChanged += OnState;

        static void Start(string label, params string[] scenarios)
        {
            SessionState.SetString(Key + "Label", label);
            if (EditorApplication.isPlayingOrWillChangePlaymode || !ValidationRunGate.TryAcquire(Key))
                throw new InvalidOperationException("The Play Mode validation editor is busy.");
            string phases = label == AttributionLabel
                ? "Warmup 150 steps, idle 250, tsunami 500–650 using the usual warning 0/20 m/s setup, after windows 300 each. " +
                  "Wall caps are 75 s for wave and 45 s for other phases. Clock and camera observations do not force a render. "
                : "Phases in physics steps (50/s): warmup 250, idle 500, tsunami (warning 0, 20 m/s) until it ends (500-1250) " +
                  "or poke 1000, after-1 500, after-2 500; each capped at 75 s wall. ";
            File.WriteAllText(Report, "Desktop Editor proxy, not Quest. Real lobby launch, 1 survivor, no bots, no hands, " +
                "health/death off, automatic disasters off. " + phases + "ms per frame; (call x) per call.\n");
            if (File.Exists(Json)) File.Delete(Json);
            SessionState.SetString(Key + "Maps", string.Join(",", scenarios));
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
                results = new Results { note = "Desktop Editor proxy; times in ms per frame unless named perCall; counters raw." };
                var driver = new GameObject("Quest map perf sweep");
                Object.DontDestroyOnLoad(driver);
                driver.AddComponent<ApprovedMapMatchDriver>().StartCoroutine(RunAllScenarios());
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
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

        static bool Check(bool pass, string detail)
        {
            if (!pass) failures++;
            File.AppendAllText(Report, $"{(pass ? "PASS" : "FAIL")} [{context}] {detail}\n");
            return pass;
        }

        static void Note(string detail) => File.AppendAllText(Report, $"INFO [{context}] {detail}\n");

        static IEnumerator RunAllScenarios()
        {
            Application.runInBackground = true;
            int vSync = QualitySettings.vSyncCount, rate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            foreach (var scenario in SessionState.GetString(Key + "Maps", "").Split(','))
            {
                context = scenario;
                var parts = scenario.Split(':');
                var steps = new Stack<IEnumerator>();
                steps.Push(Scenario(parts[0], parts.Length > 1 ? parts[1] : "baseline"));
                while (steps.Count > 0)
                {
                    object step;
                    try
                    {
                        var top = steps.Peek();
                        if (!top.MoveNext()) { steps.Pop(); continue; }
                        step = top.Current;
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
                File.WriteAllText(Json, JsonUtility.ToJson(results, true));
            }
            QualitySettings.vSyncCount = vSync;
            Application.targetFrameRate = rate;
            Note($"COMPLETE failures={failures}");
            SessionState.SetInt(Key + "Exit", failures == 0 ? 0 : 2);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Scenario(string mapId, string variant)
        {
            float deadline = Time.realtimeSinceStartup + 40;
            IslandLobby lobby = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                lobby = IslandLobby.Current;
                if (lobby && lobby.Player != null && lobby.Room && lobby.Room.Catalog) break;
                yield return null;
            }
            if (!Check(lobby && lobby.Room && lobby.Room.Catalog, "lobby ready")) yield break;
            var room = lobby.Room;
            var catalog = room.Catalog;
            int mapIndex = Array.FindIndex(catalog.maps, map => map.id == mapId);
            if (!Check(mapIndex >= 0, "map in catalog")) yield break;
            var entry = catalog.maps[mapIndex];
            var supported = catalog.modes.Where(mode => mode.available && entry.SupportsMode(mode.id)).ToArray();
            var selected = supported.FirstOrDefault(mode => mode.id == entry.recommendedMode) ?? supported.FirstOrDefault();
            if (!Check(selected != null, "playable mode")) yield break;
            int modeIndex = Array.IndexOf(catalog.modes, selected);
            room.SelectMode(modeIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while (room.ModeIndex != modeIndex && Time.realtimeSinceStartup < deadline) yield return null;
            room.SelectMap(mapIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while ((room.MapIndex != mapIndex || room.ModeIndex != modeIndex || !room.CanLaunch) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            if (!Check(room.MapIndex == mapIndex && room.CanLaunch, $"{mapId}/{selected.id} can launch")) yield break;

            bool oldSleep = variant.Split('+').Contains("oldsleep");
            GingerbreadKingdom.RubbleSleepThreshold = oldSleep ? 0 : .02f;
            var setup = room.Setup;
            setup.population = 1;
            setup.hands = 0;
            setup.rules.healthEnabled = false;
            setup.rules.deathEnabled = false;
            setup.rules.countdownSeconds = 0;
            setup.rules.automaticDisasters = false;
            setup.rules.roundSeconds = 600;
            room.ConfigureSetup(setup);
            yield return null;
            room.Launch();

            CastlePlaySession session = null;
            deadline = Time.realtimeSinceStartup + 240;
            while (Time.realtimeSinceStartup < deadline)
            {
                session = Services.Session as CastlePlaySession;
                if (session && session.Modes && session.Survivor() && Services.World?.Blocks?.Count > 0 &&
                    session.Modes.Frame?.phase == RoundPhase.Playing) break;
                yield return null;
            }
            if (!Check(session && session.Survivor() && Services.World?.Blocks?.Count > 0 && MatchSetup.MapId == mapId,
                    $"match playing with the selected map (session={(bool)session} survivor={(session ? (bool)session.Survivor() : false)} " +
                    $"blocks={Services.World?.Blocks?.Count ?? -1} phase={(session && session.Modes ? session.Modes.Frame?.phase.ToString() : "none")} " +
                    $"mapId={MatchSetup.MapId})"))
            {
                if (session && session.Modes) session.Modes.ReturnToLobby();
                deadline = Time.realtimeSinceStartup + 60;
                while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                yield break;
            }
            session.SetMenu(false);
            if (session.Social != null) session.Social.VoiceEnabled = false;
            var player = session.Survivor();
            var arrival = session.GetComponent<PlayerSpawnArrival>();
            deadline = Time.realtimeSinceStartup + 60;
            while (((arrival && arrival.Active) || !player.Grounded) && Time.realtimeSinceStartup < deadline) yield return null;
            Note($"arrived grounded={player.Grounded} blocks={Services.World.Blocks.Count} map={Services.World.GetType().Name}");

            var tokens = variant.Split('+');
            if (tokens.Contains("warm"))
            {
                // A first short launch so the measured scenarios do not pay the fresh editor's first match.
                yield return new WaitForSecondsRealtime(5);
                session.Modes.ReturnToLobby();
                deadline = Time.realtimeSinceStartup + 60;
                while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                yield break;
            }
            bool poke = tokens.Contains("poke"), profile = tokens.Contains("profile"), attribution = tokens.Contains("attribution");
            var changes = tokens.Where(token => token != "poke" && token != "profile" && token != "baseline" && token != "warm" &&
                token != "oldsleep" && token != "attribution").ToArray();
            if (changes.Length > 0) yield return ApplyVariant(Services.World, changes);

            var label = mapId + (variant == "baseline" ? "" : ":" + variant);
            yield return Measure(label, "warmup", attribution ? AttributionWarmupSteps : WarmupSteps, null, attribution);
            yield return Measure(label, "idle", attribution ? AttributionIdleSteps : IdleSteps, null, attribution);
            if (profile) yield return DenseWavePerformance.ProfileTop(30, line => Note("idle " + line));
            if (profile) NoteGenerators();

            if (poke)
            {
                // Wake the tower the way a disaster would: shove the highest blocks sideways.
                var top = Services.World.Blocks.Where(body => body && !body.isKinematic && body.gameObject.activeInHierarchy)
                    .OrderByDescending(body => body.position.y).Take(30).ToArray();
                foreach (var body in top) body.AddForce(Vector3.right * 3 + Vector3.up, ForceMode.VelocityChange);
                Note($"poked {top.Length} top blocks");
                yield return Measure(label, "poke", PokeSteps, null);
            }
            else
            {
                var prefab = DemoDisasters.Prefabs.FirstOrDefault(item => item && item.name == "Tsunami");
                IHazard wave = null;
                if (Check(prefab, "tsunami prefab"))
                {
                    var values = DemoDisasters.Parameters(prefab).Select(parameter => parameter.initial).ToArray();
                    if (values.Length == 5) { values[0] = 20; values[4] = 0; }
                    UnityEngine.Random.InitState(4183);
                    Check(DemoDisasters.ExecuteForMode(session, "Tsunami", values), "catalog tsunami started");
                    wave = session.GetComponentsInChildren<MonoBehaviour>().OfType<IHazard>().FirstOrDefault(h => h.Active);
                }
                yield return Measure(label, "tsunami", attribution ? AttributionWaveSteps : WaveCapSteps,
                    () => wave != null && wave.Active, attribution);
                var hit = results.phases[results.phases.Count - 1];
                if (mapId == "mode-gingerbread-kingdom")
                    Check(hit.displacedEnd >= 50, $"tsunami still wrecks the town: {hit.displacedEnd} pieces moved over 0.5 m");
                DemoDisasters.StopAll(session);
            }
            yield return Measure(label, "after-1", attribution ? AttributionAfterSteps : AfterSteps, null, attribution);
            if (profile) yield return DenseWavePerformance.ProfileTop(30, line => Note("after-1 " + line));
            yield return Measure(label, "after-2", attribution ? AttributionAfterSteps : AfterSteps, null, attribution);
            var settled = results.phases[results.phases.Count - 1];
            Note($"settle summary awake-end={settled.awakeEnd} awake-mean={settled.awakeMean:F0} " +
                $"Simulate call={settled.metrics.FirstOrDefault(m => m.name == "Physics.Simulate")?.perCallMean ?? 0:F2}ms " +
                $"rubbleSleep={GingerbreadKingdom.RubbleSleepThreshold}");
            GingerbreadKingdom.RubbleSleepThreshold = .02f;

            session.Modes.ReturnToLobby();
            deadline = Time.realtimeSinceStartup + 45;
            while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(IslandLobby.Current && Services.Session is IslandLobby, "returned to lobby");
        }

        // Which block worlds are alive, and how many of their bodies the water code treats as wet.
        static void NoteGenerators(string phase = null)
        {
            var wetField = typeof(CastleGenerator).GetField("dryDamping",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            foreach (var map in Object.FindObjectsByType<CastleGenerator>(FindObjectsSortMode.None))
            {
                int wet = wetField?.GetValue(map) is System.Collections.ICollection items ? items.Count : -1;
                int awake = map.Bodies.Count(body => body && !body.isKinematic && !body.IsSleeping());
                Note($"generator {(phase == null ? "" : phase + " ")}{map.name} active={map.isActiveAndEnabled} preset={map.settings.layoutPreset} " +
                    $"bodies={map.Bodies.Count} awake={awake} wet={wet} world={(ReferenceEquals(Services.World, map))}");
            }
        }

        static IEnumerator ApplyVariant(IWorldQuery world, string[] tokens)
        {
            string variant = string.Join("+", tokens);
            bool thresh = tokens.Contains("thresh"), sleep = tokens.Contains("sleep");
            var map = world as CastleGenerator;
            if (!map)
            {
                // Sleep handling applies to any block world (Gingerbread is not a CastleGenerator).
                int touched = 0;
                foreach (var body in world.Blocks)
                {
                    if (!body) continue;
                    if (thresh) body.sleepThreshold = .02f;
                    if (sleep && !body.isKinematic) body.Sleep();
                    touched++;
                }
                Check(thresh || sleep, $"variant {variant} on {world.GetType().Name}: {touched} bodies");
                yield break;
            }
            bool all = tokens.Contains("all");
            bool group = all || tokens.Contains("group");
            bool iters = all || tokens.Contains("iters");
            bool spec = all || tokens.Contains("spec");
            if (group)
            {
                map.groupRestingBlocks = true;
                map.Rebuild();
                yield return null;
                Note($"rebuilt with groupRestingBlocks, groups={(map.PhysicsGroups ? "on" : "off")}");
            }
            int changed = 0;
            foreach (var body in map.GetComponentsInChildren<Rigidbody>(true))
            {
                if (iters) { body.solverIterations = 6; body.solverVelocityIterations = 1; }
                if (spec && !body.isKinematic && body.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic)
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                if (thresh) body.sleepThreshold = .02f;
                if (sleep && !body.isKinematic) body.Sleep();
                changed++;
            }
            Note($"variant {variant} applied to {changed} bodies");
        }

        static readonly HashSet<string> Watched = new HashSet<string>
        {
            "Physics.Simulate", "FixedUpdate.PhysicsFixedUpdate", "Physics.Processing", "Physics.FetchResults",
            "Physics.ProcessReports", "Physics.SyncTransforms", "Physics.UpdateBodies", "Physics.ProcessingCCD",
            "FixedBehaviourUpdate", "BehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
            "DJ.TraversalSurfaceSync", "DJ.Tsunami", "DJ.CastleWaterContact", "DJ.CastleOceanElimination",
            "DJ.WaveContacts", "DJ.SurvivorMotorSync", "DJ.UnifiedRecovery", "Main Thread", "Render Thread",
            "GC Allocated In Frame", "Batches Count", "SetPass Calls Count", "Triangles Count"
        };
        static readonly HashSet<string> AttributionMarkers = new HashSet<string>
        {
            "PlayerLoop", "EditorLoop", "RenderPipelineManager.DoRenderLoop_Internal", "UniversalRenderPipeline.RenderSingleCamera",
            "DrawRenderers", "Gfx.ProcessCommands", "Gfx.WaitForGfxCommandsFromMainThread", "Gfx.WaitForPresentOnGfxThread",
            "Gfx.PresentFrame", "WaitForTargetFPS", "GPU Frame Time", "CPU Main Thread Frame Time", "CPU Render Thread Frame Time",
            "GC.Collect", "DJ.CrateBatches"
        };
        static bool listedPhysics;

        static IEnumerator Measure(string scenario, string phaseName, int steps, Func<bool> keepGoing, bool attribution = false)
        {
            var world = Services.World;
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var descriptions = handles.Select(ProfilerRecorderHandle.GetDescription).ToList();
            if (!listedPhysics)
            {
                listedPhysics = true;
                Note("physics recorders: " + string.Join(", ", descriptions
                    .Where(d => d.Category == ProfilerCategory.Physics).Select(d => d.Name).Distinct().OrderBy(n => n)));
            }
            var recorders = descriptions
                .Where(d => Watched.Contains(d.Name) || attribution && AttributionMarkers.Contains(d.Name) ||
                    d.Category == ProfilerCategory.Physics && d.Flags.HasFlag(MarkerFlags.Counter))
                .GroupBy(d => d.Name).Select(g => g.First())
                .Select(d => (name: d.Name, time: d.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds,
                    recorder: ProfilerRecorder.StartNew(d.Category, d.Name, 1, ProfilerRecorderOptions.Default)))
                .ToArray();
            var values = recorders.Select(_ => new List<double>()).ToArray();
            var calls = new long[recorders.Length];
            var bodies = Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None);
            var blocks = world?.Blocks?.Where(body => body).ToArray() ?? Array.Empty<Rigidbody>();
            var origins = blocks.Select(body => body.position).ToArray();
            var phase = new Phase { scenario = scenario, phase = phaseName, colliders = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length };
            var frames = new List<double>();
            var awake = new List<int>();
            double started = Time.realtimeSinceStartupAsDouble, last = started, nextBodies = started;
            double fixedStart = Time.fixedTimeAsDouble;
            float wallCap = attribution && keepGoing == null ? AttributionShortWallCap : PhaseWallCap;
            bool wallCapped = false;
            using var process = attribution ? System.Diagnostics.Process.GetCurrentProcess() : null;
            TimeSpan cpuStarted = process?.TotalProcessorTime ?? TimeSpan.Zero;
            DateTimeOffset utcStarted = DateTimeOffset.UtcNow;
            var camera = attribution ? Services.Session?.ActiveCamera : null;
            int cameraFrames = 0, lastCameraFrame = -1;
            void CameraRendered(ScriptableRenderContext _, Camera rendered)
            {
                if (camera && rendered == camera && lastCameraFrame != Time.frameCount)
                {
                    lastCameraFrame = Time.frameCount;
                    cameraFrames++;
                }
            }
            if (attribution) RenderPipelineManager.endCameraRendering += CameraRendered;
            var timing = attribution && FrameTimingManager.IsFeatureEnabled() ? new FrameTiming[1] : null;
            var cpuTiming = new List<double>();
            var gpuTiming = new List<double>();
            ulong lastTiming = 0;
            try
            {
                yield return null;
                while (true)
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    frames.Add((now - last) * 1000);
                    last = now;
                    for (int i = 0; i < recorders.Length; i++)
                    {
                        var r = recorders[i].recorder;
                        if (!r.Valid || r.Count == 0) continue;
                        var sample = r.GetSample(0);
                        values[i].Add(recorders[i].time ? sample.Value / 1e6 : sample.Value);
                        calls[i] += sample.Count;
                    }
                    if (timing != null)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].frameStartTimestamp > lastTiming)
                        {
                            lastTiming = timing[0].frameStartTimestamp;
                            if (timing[0].cpuFrameTime > 0) cpuTiming.Add(timing[0].cpuFrameTime);
                            if (timing[0].gpuFrameTime > 0) gpuTiming.Add(timing[0].gpuFrameTime);
                        }
                    }
                    if (now >= nextBodies)
                    {
                        nextBodies = now + .5;
                        int count = 0, dynamic = 0;
                        foreach (var body in bodies)
                        {
                            if (!body || body.isKinematic || !body.gameObject.activeInHierarchy) continue;
                            dynamic++;
                            if (!body.IsSleeping()) count++;
                        }
                        awake.Add(count);
                        phase.dynamicBodies = Mathf.Max(phase.dynamicBodies, dynamic);
                    }
                    int done = Mathf.RoundToInt((float)((Time.fixedTimeAsDouble - fixedStart) / Time.fixedDeltaTime));
                    bool minimumDone = done >= (keepGoing != null ? MinWaveSteps : steps);
                    bool finished = keepGoing == null ? minimumDone : minimumDone && !keepGoing() || done >= steps;
                    wallCapped = !finished && now - started >= wallCap;
                    if (finished || wallCapped) break;
                }
            }
            finally
            {
                if (attribution) RenderPipelineManager.endCameraRendering -= CameraRendered;
                foreach (var r in recorders) r.recorder.Dispose();
            }
            DateTimeOffset utcEnded = DateTimeOffset.UtcNow;
            double cpuSeconds = process == null ? 0 : (process.TotalProcessorTime - cpuStarted).TotalSeconds;
            phase.seconds = (float)(last - started);
            phase.fixedSteps = Mathf.RoundToInt((float)((Time.fixedTimeAsDouble - fixedStart) / Time.fixedDeltaTime));
            phase.frames = frames.Count;
            (phase.frameMean, phase.frameP95, phase.frameMax) = Stats(frames);
            phase.awakeMean = awake.Count > 0 ? awake.Average() : 0;
            phase.awakeMax = awake.Count > 0 ? awake.Max() : 0;
            phase.awakeEnd = awake.Count > 0 ? awake[awake.Count - 1] : 0;
            phase.displacedEnd = blocks.Where((body, i) => body && (body.position - origins[i]).sqrMagnitude > .25f).Count();
            for (int i = 0; i < recorders.Length; i++)
            {
                if (values[i].Count == 0) continue;
                var (mean, p95, max) = Stats(values[i]);
                double total = values[i].Sum();
                phase.metrics.Add(new Metric { name = recorders[i].name, mean = mean, p95 = p95, max = max, calls = calls[i],
                    perCallMean = recorders[i].time && calls[i] > 0 ? total / calls[i] : 0 });
            }
            void AddTiming(string name, List<double> samples)
            {
                if (samples.Count == 0) return;
                var (mean, p95, max) = Stats(samples);
                phase.metrics.Add(new Metric { name = name, mean = mean, p95 = p95, max = max, calls = samples.Count });
            }
            AddTiming("FrameTiming CPU Frame", cpuTiming);
            AddTiming("FrameTiming GPU Frame", gpuTiming);
            results.phases.Add(phase);
            string M(string name)
            {
                var m = phase.metrics.FirstOrDefault(x => x.name == name);
                return m == null ? "n/a" : $"{m.mean:F2}/{m.p95:F2}" + (m.perCallMean > 0 ? $"(call {m.perCallMean:F2})" : "");
            }
            File.AppendAllText(Report, $"PHASE {scenario} {phaseName} t={phase.seconds:F1}s frames={phase.frames} steps={phase.fixedSteps} " +
                $"frame mean/p95/max={phase.frameMean:F1}/{phase.frameP95:F1}/{phase.frameMax:F1}ms " +
                $"Physics.Simulate={M("Physics.Simulate")} PhysicsFixedUpdate={M("FixedUpdate.PhysicsFixedUpdate")} " +
                $"FixedBehaviour={M("FixedBehaviourUpdate")} TraversalSync={M("DJ.TraversalSurfaceSync")} Tsunami={M("DJ.Tsunami")} " +
                $"awake mean/max/end={phase.awakeMean:F0}/{phase.awakeMax}/{phase.awakeEnd} of {phase.dynamicBodies} " +
                $"displaced>0.5m={phase.displacedEnd}/{blocks.Length} colliders={phase.colliders}\n");
            if (attribution)
            {
                Note($"ATTRIBUTION {phaseName} utc={utcStarted:O}..{utcEnded:O} pid={process.Id} " +
                    $"processCpuSeconds={cpuSeconds:F2} avgCoreEquivalents={cpuSeconds / Math.Max(.001, phase.seconds):F2} " +
                    $"graphics={SystemInfo.graphicsDeviceType} batch={Application.isBatchMode} cameraFrames={cameraFrames} " +
                    $"timingEnabled={timing != null} cpuTimingSamples={cpuTiming.Count} gpuTimingSamples={gpuTiming.Count} " +
                    $"wallCapped={wallCapped} goalSteps={steps}");
                Note($"ATTRIBUTION {phaseName} main={M("Main Thread")} editor={M("EditorLoop")} render={M("Render Thread")} " +
                    $"renderPipeline={M("RenderPipelineManager.DoRenderLoop_Internal")} crateBatches={M("DJ.CrateBatches")} " +
                    $"presentWait={M("Gfx.WaitForPresentOnGfxThread")} gpuMarker={M("GPU Frame Time")} gpuTiming={M("FrameTiming GPU Frame")} " +
                    $"water={M("DJ.CastleWaterContact")} elimination={M("DJ.CastleOceanElimination")} queries={M("Physics Queries")}");
                NoteGenerators(phaseName);
            }
            var counters = phase.metrics.Where(m => m.name.IndexOf("Contact", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.name.IndexOf("Bod", StringComparison.OrdinalIgnoreCase) >= 0 || m.name.IndexOf("Pair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.name.IndexOf("Overlap", StringComparison.OrdinalIgnoreCase) >= 0 || m.name.IndexOf("Island", StringComparison.OrdinalIgnoreCase) >= 0);
            File.AppendAllText(Report, $"COUNTERS {scenario} {phaseName} " +
                string.Join(" ", counters.Select(m => $"{m.name.Replace(' ', '_')}={m.mean:F0}/{m.max:F0}")) + "\n");
        }

        static (double mean, double p95, double max) Stats(List<double> values)
        {
            if (values.Count == 0) return (0, 0, 0);
            var sorted = values.OrderBy(v => v).ToList();
            return (sorted.Average(), sorted[Mathf.Clamp((int)Math.Ceiling(.95 * sorted.Count) - 1, 0, sorted.Count - 1)], sorted[sorted.Count - 1]);
        }
    }
}
