using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q89: Egyptian Cowboy lagged during disasters even with no bots.
    // Each trial runs one disaster on a freshly reset map and times every physics step:
    // all FixedUpdate scripts, then the PhysX step (simulate and contact callbacks), plus
    // the bytes allocated in each part, awake bodies, joints and PhysX's own counters.
    public static partial class ApprovedMapMatchChecks
    {
        public static void RunDisasterPerf() => Start("castle::perf", "block-spires::perf", "mode-sphinx-junction::perf");
        public static void RunEgyptianCowboyTornadoPerf() => Start("mode-sphinx-junction:demo:tornado-perf");
        // The perf trials, then exactly the RunEgyptianCowboy scenarios, in one editor session.
        public static void RunDisasterPerfAndEgyptianCowboy() => Start("castle::perf", "block-spires::perf", "mode-sphinx-junction::perf",
            "mode-sphinx-junction", "mode-sphinx-junction:survival");

        static readonly string[] PerfDisasters = { "Earthquake", "Tornado", "MeteorShower", "Tsunami" };
        static readonly string[] TornadoOnly = { "Tornado" };
        const float PerfSeconds = 10;
        const int TornadoRouteSeed = 89;

        static IEnumerator MeasureDisasterPerf(CastlePlaySession session, string mapId, bool selectedTornado = false)
        {
            // No bots: Q89 lagged the same with zero bots.
            var bots = Services.Session?.SurvivorBots;
            if (bots != null) { bots.AutoFill = false; bots.TargetPopulation = 0; bots.Clear(); }
            Services.Session?.HandBots?.Clear();
            yield return null;
            Note($"PERF {mapId} bots={bots?.Count ?? 0}");
            if (selectedTornado && !Check(Services.World is SphinxJunctionMap && session.HasWorldAuthority &&
                !session.GetComponent<CastleFusionSession>() && (bots?.Count ?? 0) == 0 &&
                (Services.Session?.HandBots?.Count ?? 0) == 0,
                "Egyptian Cowboy authored map has local authority and no bot or Fusion workload")) yield break;
            // The solver settings must still let the untouched map stand: same rule as the collapse trials.
            session.ResetMap();
            yield return Wait(1.5f);
            var idle = Snapshot(Services.World);
            int idleJoints = CountJoints(Services.World);
            yield return Wait(4);
            float drift = MovedShare(idle, .25f);
            Note($"PERF {mapId} idle drift={drift:P1} joints={idleJoints}->{CountJoints(Services.World)} bodies={idle.Count}");
            Check(drift < .03f, $"map stands still without a disaster ({drift:P1} moved more than 25 cm)");
            foreach (var id in selectedTornado ? TornadoOnly : PerfDisasters)
            {
                var prefab = DemoDisasters.Prefabs.FirstOrDefault(p => p && p.name == id);
                if (!prefab)
                {
                    if (selectedTornado) Check(false, $"selected {id} is present in the live disaster catalog");
                    else Note($"PERF {mapId} {id} not offered");
                    continue;
                }
                session.ResetMap();
                yield return Wait(1.5f);
                var world = Services.World;
                var parameters = DemoDisasters.Parameters(prefab);
                int jointsBefore = CountJoints(world);
                List<(Rigidbody body, Vector3 position)> start = null;
                IHazard liveTornado = null;
                if (selectedTornado)
                {
                    var values = DemoDisasters.Values(session, prefab);
                    start = Snapshot(world);
                    Note($"PERF {mapId} {id} selected Demo values: " +
                         string.Join(", ", parameters.Select((parameter, i) => $"{parameter.id}={values[i]:G}")) +
                         $" seed={TornadoRouteSeed} batch={Application.isBatchMode} graphics={SystemInfo.graphicsDeviceType}");
                    string request;
                    var priorRandom = UnityEngine.Random.state;
                    try
                    {
                        UnityEngine.Random.InitState(TornadoRouteSeed);
                        request = DemoDisasters.Request(session, prefab);
                    }
                    finally { UnityEngine.Random.state = priorRandom; }
                    var type = prefab.GetComponent<IHazard>()?.Type;
                    liveTornado = session.GetComponentsInChildren<MonoBehaviour>().OfType<IHazard>()
                        .FirstOrDefault(hazard => hazard.Type == type && hazard.Active);
                    if (!Check(liveTornado is IDisasterState, $"{id} starts through the Demo request ({request})"))
                        continue;
                    var state = (IDisasterState)liveTornado;
                    var warningDeadline = Time.realtimeSinceStartup + 45;
                    var frame = state.Capture();
                    while (liveTornado.Active && frame != null && frame.warning > 0 &&
                           Time.realtimeSinceStartup < warningDeadline)
                    {
                        yield return null;
                        frame = state.Capture();
                    }
                    if (!Check(liveTornado.Active && frame != null && frame.warning <= 0,
                        $"{id} reaches its active phase after the selected warning"))
                    {
                        DemoDisasters.StopAll(session);
                        continue;
                    }
                    Note($"PERF {mapId} {id} active starts center={frame.center} remaining={frame.remaining:F2}s");
                }
                else
                {
                    var values = new float[parameters.Count];
                    for (int i = 0; i < values.Length; i++)
                    {
                        var parameter = parameters[i];
                        values[i] = parameter.initial;
                        if (parameter.id == "warning") values[i] = parameter.min;
                        if (parameter.id == "duration") values[i] = parameter.Clamp(PerfSeconds);
                    }
                    MapDisasterProfile.ApplyForceScale(parameters, values);
                    if (!Check(DemoDisasters.ExecuteForMode(session, id, values), $"{id} starts for the perf trial")) continue;
                }
                var probe = new GameObject("Disaster perf probe");
                var early = probe.AddComponent<DisasterPerfStepStart>();
                var late = probe.AddComponent<DisasterPerfStepEnd>();
                late.start = early;
                late.recordFrames = selectedTornado;
                var recorders = StartPerfRecorders();
                int peakAwake = 0, peakActive = 0, frames = 0;
                float gameStart = Time.time;
                float until = gameStart + PerfSeconds;
                float deadline = Time.realtimeSinceStartup + (selectedTornado ? 210 : 150);
                using var process = selectedTornado ? Process.GetCurrentProcess() : null;
                double cpuStart = process?.TotalProcessorTime.TotalSeconds ?? 0;
                var elapsed = selectedTornado ? Stopwatch.StartNew() : null;
                try
                {
                    while ((selectedTornado ? liveTornado.Active : Time.time < until) && Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                        if (++frames % 10 != 0) continue;
                        int awake = 0, active = 0;
                        foreach (var body in world.Blocks)
                        {
                            if (!body || !body.gameObject.activeInHierarchy) continue;
                            active++;
                            if (!body.isKinematic && !body.IsSleeping()) awake++;
                        }
                        peakAwake = Mathf.Max(peakAwake, awake);
                        peakActive = Mathf.Max(peakActive, active);
                    }
                }
                finally { Object.Destroy(probe); }
                elapsed?.Stop();
                double cpuSeconds = (process?.TotalProcessorTime.TotalSeconds ?? 0) - cpuStart;
                if (selectedTornado)
                {
                    Check(!liveTornado.Active && Time.realtimeSinceStartup < deadline,
                        $"{id} completes its selected active duration ({Time.time - gameStart:F2}s simulated)");
                    Note($"PERF {mapId} {id} active wall={elapsed.Elapsed.TotalSeconds:F2}s " +
                         $"editorCpu={cpuSeconds:F2}s logicalCpus={Environment.ProcessorCount} " +
                         $"maximumDeltaTime={Time.maximumDeltaTime * 1000:F1}ms; editor PlayerLoop samples");
                }
                DemoDisasters.StopAll(session);
                var steps = late.steps;
                if (!Check(steps.Count > 0, $"{id} perf trial recorded physics steps"))
                {
                    foreach (var recorder in recorders) recorder.recorder.Dispose();
                    continue;
                }
                Note($"PERF {mapId} {id} steps={steps.Count} frames={frames} fixedDt={Time.fixedDeltaTime * 1000:F1}ms " +
                     $"bodies={world.Blocks.Count} peakActive={peakActive} peakAwake={peakAwake} " +
                     $"joints={jointsBefore}->{CountJoints(world)}{SandNote(world)}{RelaxNote(world)}");
                if (selectedTornado)
                {
                    var stepsPerLoop = steps.GroupBy(step => step.loopFrame).Select(group => group.Count()).ToArray();
                    Note($"PERF {mapId} {id} fixed steps per sampled PlayerLoop " +
                         $"mean={stepsPerLoop.Average():F2} max={stepsPerLoop.Max()} loopsWithSteps={stepsPerLoop.Length}");
                }
                Note($"PERF {mapId} {id} step scripts={Spread(steps, s => s.scriptMs)} physx={Spread(steps, s => s.physicsMs)} " +
                     $"total={Spread(steps, s => s.scriptMs + s.physicsMs)}");
                Note($"PERF {mapId} {id} alloc scriptsBytesPerStep={steps.Average(s => (double)s.scriptBytes):F0} " +
                     $"stepsWithScriptAlloc={steps.Count(s => s.scriptBytes > 0)}/{steps.Count} " +
                     $"physxBytesPerStep={steps.Average(s => (double)s.physicsBytes):F0}");
                StopPerfRecorders(mapId, id, recorders);
                yield return Wait(2);
                if (selectedTornado)
                {
                    float moved = MovedShare(start, .25f);
                    int jointsAfter = CountJoints(world);
                    Check(moved > drift && jointsAfter < jointsBefore,
                        $"{id} moved more than idle and broke joints ({moved:P1} moved, joints={jointsBefore}->{jointsAfter})");
                    session.ResetMap();
                    yield return Wait(1.5f);
                    var rebuilt = Snapshot(Services.World);
                    int rebuiltJoints = CountJoints(Services.World);
                    yield return Wait(4);
                    float rebuiltDrift = MovedShare(rebuilt, .25f);
                    Check(rebuilt.Count == idle.Count && rebuiltJoints == idleJoints && rebuiltDrift < .03f,
                        $"map reset restored the standing layout ({rebuilt.Count}/{idle.Count} bodies, " +
                        $"{rebuiltJoints}/{idleJoints} settled joints, {rebuiltDrift:P1} drift)");
                }
            }
        }

        static string Spread(List<PerfStep> steps, Func<PerfStep, double> pick)
        {
            if (steps.Count == 0) return "n/a";
            var values = steps.Select(pick).OrderBy(v => v).ToArray();
            return $"{values.Average():F2}/{values[(int)Math.Ceiling(.95 * values.Length) - 1]:F2}/{values[^1]:F1}ms(mean/p95/max)";
        }

        static int CountJoints(IWorldQuery world) =>
            world is Component map && map ? map.GetComponentsInChildren<Joint>().Length : -1;

        static string RelaxNote(IWorldQuery world) =>
            world is SphinxJunctionMap sphinx ? $" relaxedDebris={sphinx.RelaxedDebris}" : "";

        static string SandNote(IWorldQuery world) =>
            world is SphinxJunctionMap sphinx ? $" sinking={sphinx.SinkingInSand} sunk={sphinx.SunkInSand}" : "";

        static List<(string name, ProfilerMarkerDataUnit unit, ProfilerRecorder recorder)> StartPerfRecorders()
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var list = new List<(string, ProfilerMarkerDataUnit, ProfilerRecorder)>();
            foreach (var handle in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(handle);
                bool timing = d.Name == "Physics.Simulate" || d.Name == "FixedBehaviourUpdate" || d.Name.StartsWith("DJ.", StringComparison.Ordinal) || d.Name == "Physics.ProcessReports" || d.Name == "Physics.FetchResults";
                bool counter = d.Category == ProfilerCategory.Physics && d.UnitType == ProfilerMarkerDataUnit.Count;
                if (timing || counter || d.Name == "GC Allocated In Frame")
                    list.Add((d.Name, d.UnitType, ProfilerRecorder.StartNew(d.Category, d.Name, 8192)));
            }
            return list;
        }

        static void StopPerfRecorders(string mapId, string id, List<(string name, ProfilerMarkerDataUnit unit, ProfilerRecorder recorder)> list)
        {
            var samples = new List<ProfilerRecorderSample>();
            foreach (var (name, unit, recorder) in list)
            {
                if (recorder.Valid)
                {
                    samples.Clear();
                    recorder.CopyTo(samples);
                    if (samples.Count > 0 && samples.Any(s => s.Value != 0))
                    {
                        long calls = samples.Sum(s => (long)s.Count);
                        double total = samples.Sum(s => (double)s.Value);
                        string value = unit == ProfilerMarkerDataUnit.TimeNanoseconds
                            ? $"perCall={total / Math.Max(1, calls) * 1e-6:F3}ms perFrame={total / samples.Count * 1e-6:F3}ms calls={calls}"
                            : $"mean={total / samples.Count:F0} max={samples.Max(s => s.Value)}";
                        Note($"PERF {mapId} {id} counter {name} {value}");
                    }
                }
                recorder.Dispose();
            }
        }
    }

    internal struct PerfStep { public double scriptMs, physicsMs; public long scriptBytes, physicsBytes; public int loopFrame; }

    static class PerfHeap
    {
        // Mono in the editor reports 0 for per-thread allocation counts, so read the managed heap instead.
        // A collection makes the difference negative; those steps count as 0.
        internal static long Bytes() => GC.GetTotalMemory(false);
    }

    [DefaultExecutionOrder(-32000)]
    public sealed class DisasterPerfStepStart : MonoBehaviour
    {
        internal readonly Stopwatch watch = new();
        internal long bytes;
        internal bool begun;
        void FixedUpdate()
        {
            bytes = PerfHeap.Bytes();
            watch.Restart();
            begun = true;
        }
    }

    [DefaultExecutionOrder(32000)]
    public sealed class DisasterPerfStepEnd : MonoBehaviour
    {
        internal DisasterPerfStepStart start;
        internal bool recordFrames;
        internal readonly List<PerfStep> steps = new(4096);
        static readonly WaitForFixedUpdate AfterPhysics = new();
        double scriptMs;
        long scriptEnd;
        void OnEnable() => StartCoroutine(AfterEachStep());
        void FixedUpdate()
        {
            if (!start || !start.begun) return;
            scriptMs = start.watch.Elapsed.TotalMilliseconds;
            scriptEnd = PerfHeap.Bytes();
        }
        IEnumerator AfterEachStep()
        {
            while (true)
            {
                yield return AfterPhysics;
                if (!start || !start.begun) continue;
                start.begun = false;
                double total = start.watch.Elapsed.TotalMilliseconds;
                long now = PerfHeap.Bytes();
                if (steps.Count < steps.Capacity)
                    steps.Add(new PerfStep { scriptMs = scriptMs, physicsMs = total - scriptMs,
                        scriptBytes = Math.Max(0, scriptEnd - start.bytes), physicsBytes = Math.Max(0, now - scriptEnd),
                        loopFrame = recordFrames ? Time.frameCount : 0 });
            }
        }
    }
}
