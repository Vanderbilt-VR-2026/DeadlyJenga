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
        // The perf trials, then exactly the RunEgyptianCowboy scenarios, in one editor session.
        public static void RunDisasterPerfAndEgyptianCowboy() => Start("castle::perf", "block-spires::perf", "mode-sphinx-junction::perf",
            "mode-sphinx-junction", "mode-sphinx-junction:survival");

        static readonly string[] PerfDisasters = { "Earthquake", "Tornado", "MeteorShower", "Tsunami" };
        const float PerfSeconds = 10;

        static IEnumerator MeasureDisasterPerf(CastlePlaySession session, string mapId)
        {
            // No bots: Q89 lagged the same with zero bots.
            var bots = Services.Session?.SurvivorBots;
            if (bots != null) { bots.AutoFill = false; bots.TargetPopulation = 0; bots.Clear(); }
            Services.Session?.HandBots?.Clear();
            yield return null;
            Note($"PERF {mapId} bots={bots?.Count ?? 0}");
            // The solver settings must still let the untouched map stand: same rule as the collapse trials.
            session.ResetMap();
            yield return Wait(1.5f);
            var idle = Snapshot(Services.World);
            int idleJoints = CountJoints(Services.World);
            yield return Wait(4);
            float drift = MovedShare(idle, .25f);
            Note($"PERF {mapId} idle drift={drift:P1} joints={idleJoints}->{CountJoints(Services.World)} bodies={idle.Count}");
            Check(drift < .03f, $"map stands still without a disaster ({drift:P1} moved more than 25 cm)");
            foreach (var id in PerfDisasters)
            {
                var prefab = DemoDisasters.Prefabs.FirstOrDefault(p => p && p.name == id);
                if (!prefab) { Note($"PERF {mapId} {id} not offered"); continue; }
                session.ResetMap();
                yield return Wait(1.5f);
                var world = Services.World;
                var parameters = DemoDisasters.Parameters(prefab);
                var values = new float[parameters.Count];
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = parameters[i].initial;
                    if (parameters[i].id == "warning") values[i] = parameters[i].min;
                    if (parameters[i].id == "duration") values[i] = parameters[i].Clamp(PerfSeconds);
                }
                MapDisasterProfile.ApplyForceScale(parameters, values);
                int jointsBefore = CountJoints(world);
                if (!Check(DemoDisasters.ExecuteForMode(session, id, values), $"{id} starts for the perf trial")) continue;
                var probe = new GameObject("Disaster perf probe");
                var early = probe.AddComponent<DisasterPerfStepStart>();
                var late = probe.AddComponent<DisasterPerfStepEnd>();
                late.start = early;
                var recorders = StartPerfRecorders();
                int peakAwake = 0, peakActive = 0, frames = 0;
                float until = Time.time + PerfSeconds, deadline = Time.realtimeSinceStartup + 150;
                try
                {
                    while (Time.time < until && Time.realtimeSinceStartup < deadline)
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
                DemoDisasters.StopAll(session);
                var steps = late.steps;
                if (!Check(steps.Count > 0, $"{id} perf trial recorded physics steps")) continue;
                Note($"PERF {mapId} {id} steps={steps.Count} frames={frames} fixedDt={Time.fixedDeltaTime * 1000:F1}ms " +
                     $"bodies={world.Blocks.Count} peakActive={peakActive} peakAwake={peakAwake} " +
                     $"joints={jointsBefore}->{CountJoints(world)}{SandNote(world)}{RelaxNote(world)}");
                Note($"PERF {mapId} {id} step scripts={Spread(steps, s => s.scriptMs)} physx={Spread(steps, s => s.physicsMs)} " +
                     $"total={Spread(steps, s => s.scriptMs + s.physicsMs)}");
                Note($"PERF {mapId} {id} alloc scriptsBytesPerStep={steps.Average(s => (double)s.scriptBytes):F0} " +
                     $"stepsWithScriptAlloc={steps.Count(s => s.scriptBytes > 0)}/{steps.Count} " +
                     $"physxBytesPerStep={steps.Average(s => (double)s.physicsBytes):F0}");
                StopPerfRecorders(mapId, id, recorders);
                yield return Wait(2);
            }
        }


        static readonly string[] MixedHazardIds = { "Tsunami", "Tornado", "Earthquake" };
        static readonly string[][] MixedMapGroups =
        {
            new[] { "castle", "block-spires", "mode-sphinx-junction" },
            new[] { "tidal-circuit", "mode-tycoon", "mode-walled-castle" },
            new[] { "fossil-basin", "mode-twin-caldera", "mode-needlefrost-keep" },
        };

        // Keep the groups short enough to compare isolated HP editor runs before using Quest.
        public static void RunMixedDisastersCore() => StartMixed(MapDisasterTier.Low, MixedMapGroups[0]);
        public static void RunMixedDisastersIslands() => StartMixed(MapDisasterTier.Low, MixedMapGroups[1]);
        public static void RunMixedDisastersCustom() => StartMixed(MapDisasterTier.Low, MixedMapGroups[2]);
        public static void RunMixedDisastersCoreHigh() => StartMixed(MapDisasterTier.High, MixedMapGroups[0]);
        public static void RunMixedDisastersIslandsHigh() => StartMixed(MapDisasterTier.High, MixedMapGroups[1]);
        public static void RunMixedDisastersCustomHigh() => StartMixed(MapDisasterTier.High, MixedMapGroups[2]);
        public static void RunMixedDisastersCargo() => StartMixed(MapDisasterTier.Low, new[] { "castle" });
        public static void RunMixedDisastersEgyptian() => StartMixed(MapDisasterTier.Low, new[] { "mode-sphinx-junction" });

        public static void RunWalledWaterShieldControl() => Start("mode-walled-castle::mixed-low");
        public static void RunWalledWaterShieldBatch() => Start("mode-walled-castle::mixed-low-water-batch");
        public static void RunWalledWaterShieldCompare() => Start("mode-walled-castle::mixed-low-water-compare");

        static void StartMixed(MapDisasterTier tier, string[] maps)
        {
            if (!new HashSet<string>(MixedMapGroups.SelectMany(group => group)).SetEquals(PlayApprovedMaps.Ids))
                throw new InvalidOperationException("The mixed-disaster map groups must match the Play Approved catalog.");
            Start(maps.Select(id => id + (tier == MapDisasterTier.High ? "::mixed-high" : "::mixed-low")).ToArray());
        }

        static IEnumerator MeasureMixedDisasterPerf(CastlePlaySession session, string mapId, MapDisasterTier tier)
        {
            var world = Services.World;
            var bounds = world.PlayableBounds;
            var bots = Services.Session.SurvivorBots;
            if (bots != null) { bots.AutoFill = false; bots.TargetPopulation = 0; bots.Clear(); }
            Services.Session.HandBots?.Clear();
            yield return null;

            var catalog = DemoDisasters.Prefabs;
            var prefabs = MixedHazardIds.Select(id => catalog.FirstOrDefault(p => p && p.name == id)).ToArray();
            var allowed = prefabs.Where(prefab => prefab).Select(prefab => prefab.name).ToArray();
            var excluded = MixedHazardIds.Except(allowed).ToArray();
            Note($"MIXED {mapId} tier={tier} bots={bots?.Count ?? 0} target={Application.platform} graphics={SystemInfo.graphicsDeviceType} " +
                 $"fixture_mvid={typeof(ApprovedMapMatchChecks).Assembly.ManifestModule.ModuleVersionId} " +
                 $"offered=[{string.Join(",", allowed)}] catalog_excluded=[{string.Join(",", excluded)}]");
            if (!Check(allowed.Length > 0, "at least one requested hazard is offered by the map catalog")) yield break;
            if (mapId == "castle") Check(allowed.Length == MixedHazardIds.Length, "Cargo control offers all three hazards");

            var untouched = Snapshot(world);
            int jointsAtRest = CountJoints(world);
            var idle = new MixedPhase();
            yield return SampleMixedPhase(mapId, "untouched", world, 3, 35, idle);
            Check(idle.Completed && untouched.Count > 0 && MovedShare(untouched, .25f) < .03f,
                $"untouched structures stand ({MovedShare(untouched, .25f):P1} displaced >25 cm, joints {jointsAtRest}->{CountJoints(world)})");

            var hazards = new MixedHazards(prefabs, bounds);
            try
            {
                if (prefabs[0])
                {
                    if (!Check(hazards.Start(session, 0, tier), "launch authored tsunami through the live hazard runtime")) yield break;
                    // Give the tornado nearshore time to spiral into the map before the crest arrives.
                    var approach = new MixedPhase();
                    yield return SampleMixedPhase(mapId, "wave-approach", world, 70, 135, approach, hazards.WaveNearMap);
                    if (!Check(hazards.WaveNearMap(), "wave approaches the playable footprint before the wall-clock cap")) yield break;
                }

                for (int i = 1; i < prefabs.Length; i++)
                    if (prefabs[i])
                        Check(hazards.Start(session, i, tier), $"launch authored {MixedHazardIds[i]} through the live hazard runtime");

                var overlap = new MixedPhase();
                yield return SampleMixedPhase(mapId, "overlap", world, 12, 135, overlap, hazards: hazards);
                Check(overlap.Completed, "completed the mixed-hazard timing window");
                Check(hazards.EffectiveSamples >= 2,
                    $"all offered hazards executed together in {hazards.EffectiveSamples} samples");
                if (prefabs[0])
                    Check(hazards.ContactedOverlapSamples > 0,
                        $"tsunami reaches live targets during the overlap (peak={hazards.PeakWaveTargets})");
                Note($"MIXED {mapId} coverage={(excluded.Length == 0 ? "triple" : "catalog-subset")} " +
                     $"effectiveSamples={hazards.EffectiveSamples} contactedOverlapSamples={hazards.ContactedOverlapSamples} " +
                     $"peakWaveTargets={hazards.PeakWaveTargets} joints={jointsAtRest}->{CountJoints(world)} " +
                     $"movedOver1m={MovedShare(untouched, 1):P1}{SandNote(world)}{RelaxNote(world)}");
                Check(MovedShare(untouched, 1) > 0, "the authored structure reacts and at least one piece moves by over a metre");
            }
            finally
            {
                DemoDisasters.StopAll(session);
            }

            var aftermath = Snapshot(world);
            NoteRecoveryMotion(mapId, "stop", world, untouched, aftermath);
            var settle = new MixedPhase();
            yield return SampleMixedPhase(mapId, "after-stop", world, 6, 55, settle);
            Check(settle.Completed && hazards.AllEnded, "post-hazard measurement completes and the hazard instances stop");
            Note($"MIXED {mapId} recovery awake={settle.EndAwake} of {world.Blocks.Count} " +
                 $"movedOver1m={MovedShare(untouched, 1):P1}{SandNote(world)}{RelaxNote(world)}");
            NoteRecoveryMotion(mapId, "settled", world, untouched, aftermath);
            if (CastleGenerator.ProbeWalledWaterBatch && world is CastleGenerator castle)
            {
                Check(castle.WaterShieldBatchRaycasts > 0,
                    $"water shields used {castle.WaterShieldBatchRaycasts} same-step batched rays");
                if (CastleGenerator.VerifyWalledWaterBatch)
                    Check(castle.WaterShieldProbeComparisons >= 32 && castle.WaterShieldProbeMismatches == 0,
                        $"serial and batch agreed on shield ownership for {castle.WaterShieldProbeComparisons} rays, " +
                        $"{castle.WaterShieldProbeMismatches} mismatches");
            }
        }

        static void NoteRecoveryMotion(string mapId, string phase, IWorldQuery world,
            List<(Rigidbody body, Vector3 position)> authored, List<(Rigidbody body, Vector3 position)> aftermath)
        {
            var debris = (world as CastleGenerator)?.Debris;
            var positionsAtStop = aftermath.ToDictionary(entry => entry.body, entry => entry.position);
            int asleep = 0, nearAuthored = 0, displaced = 0, inactive = 0, kinematic = 0;
            int quiet = 0, quietNearAuthored = 0, quietStill = 0, rapid = 0, sinking = 0;
            foreach (var (body, original) in authored)
            {
                if (!body || !body.gameObject.activeInHierarchy) { inactive++; continue; }
                if (debris && debris.IsSinking(body)) sinking++;
                if (body.isKinematic) { kinematic++; continue; }
                if (body.IsSleeping()) { asleep++; continue; }

                var position = body.position;
                bool close = (position - original).sqrMagnitude <= .0625f;
                if (close) nearAuthored++;
                if ((position - original).sqrMagnitude > 1f) displaced++;
                float linear = body.linearVelocity.sqrMagnitude;
                float angular = body.angularVelocity.sqrMagnitude;
                // Observed motion bands are independent of the configured sleep threshold.
                if (linear <= .01f && angular <= .04f)
                {
                    quiet++;
                    if (close) quietNearAuthored++;
                    if (positionsAtStop.TryGetValue(body, out var atStop) && (position - atStop).sqrMagnitude <= .0025f)
                        quietStill++;
                }
                if (linear >= 1f || angular >= 1f) rapid++;
            }
            Note($"RECOVERY MOTION {mapId} {phase} dynamicAsleep={asleep} inactive={inactive} kinematic={kinematic} " +
                 $"awakeWithin25cm={nearAuthored} awakeDisplacedOver1m={displaced} awakeQuiet={quiet} " +
                 $"awakeQuietWithin25cm={quietNearAuthored} awakeQuietWithin5cmOfStop={quietStill} " +
                 $"awakeRapid={rapid} sinking={sinking} sunk={debris?.SunkCount ?? -1}");
        }

        sealed class MixedHazards
        {
            readonly GameObject[] prefabs;
            readonly IHazard[] instances = new IHazard[MixedHazardIds.Length];
            readonly Bounds bounds;
            DeadlyJenga.World.Hazards.TsunamiHazard wave;
            float tornadoReach;

            public int EffectiveSamples { get; private set; }
            public int ContactedOverlapSamples { get; private set; }
            public int PeakWaveTargets { get; private set; }
            public bool AllEnded => instances.All(hazard => hazard is not Component component || !component || !hazard.Active);

            public MixedHazards(GameObject[] prefabs, Bounds bounds)
            {
                this.prefabs = prefabs;
                this.bounds = bounds;
            }

            public bool Start(CastlePlaySession session, int index, MapDisasterTier tier)
            {
                var prefab = prefabs[index];
                var parameters = DemoDisasters.Parameters(prefab);
                var values = parameters.Select(parameter => parameter.initial).ToArray();
                MapDisasterProfile.ApplyMatchTier(prefab, tier, parameters, values);
                for (int p = 0; p < parameters.Count; p++)
                {
                    // Scheduling is controlled by the trial so that the real force windows overlap.
                    if (parameters[p].id == "warning") values[p] = parameters[p].min;
                    if (index == 1 && parameters[p].id == "reach") tornadoReach = values[p];
                }
                Note($"MIXED configuring {prefab.name} {tier} " +
                    string.Join(" ", parameters.Select((parameter, p) => $"{parameter.id}={values[p]:F2}")));
                var random = UnityEngine.Random.state;
                try
                {
                    UnityEngine.Random.InitState(61429 + index);
                    if (!DemoDisasters.ExecuteForMode(session, prefab.name, values)) return false;
                }
                finally { UnityEngine.Random.state = random; }

                var type = prefab.GetComponent<IHazard>().Type;
                instances[index] = session.GetComponentsInChildren<MonoBehaviour>().OfType<IHazard>()
                    .FirstOrDefault(hazard => hazard.Active && hazard.Type == type);
                if (index == 0) wave = instances[index] as DeadlyJenga.World.Hazards.TsunamiHazard;
                return instances[index] != null && (index != 0 || wave);
            }

            public bool WaveNearMap() => WaveReachesMap(4f);

            bool WaveReachesMap(float leadSeconds)
            {
                if (!wave || !wave.Active || wave.Wave.warningRemaining > 0 || wave.Wave.height <= 0) return false;
                var state = wave.Wave;
                var direction = state.direction;
                var offset = Vector3.Dot(state.center - bounds.center, direction);
                float extent = Mathf.Abs(direction.x) * bounds.extents.x + Mathf.Abs(direction.z) * bounds.extents.z;
                return offset + state.depth * .5f + state.speed * leadSeconds >= -extent &&
                    offset - state.depth * .5f <= extent;
            }

            public void Observe()
            {
                if (wave) PeakWaveTargets = Mathf.Max(PeakWaveTargets, wave.LastTargetCount);
                if (prefabs[0] && !WaveReachesMap(0)) return;
                for (int i = 1; i < instances.Length; i++)
                {
                    if (!prefabs[i]) continue;
                    if (instances[i] is not Component component || !component || !instances[i].Active ||
                        instances[i] is not IDisasterState source ||
                        source.Capture() is not { warning: <= 0, residualOnly: false } state) return;
                    if (i == 1)
                    {
                        var center = new Vector3(state.center.x, bounds.center.y, state.center.z);
                        if (bounds.SqrDistance(center) > tornadoReach * tornadoReach) return;
                    }
                }
                EffectiveSamples++;
                if (wave && wave.LastTargetCount > 0) ContactedOverlapSamples++;
            }
        }

        sealed class MixedPhase
        {
            public bool Completed;
            public int EndAwake;
        }

        static IEnumerator SampleMixedPhase(string mapId, string phase, IWorldQuery world, float simulationLimit,
            float wallLimit, MixedPhase result, Func<bool> stop = null, MixedHazards hazards = null)
        {
            var frames = new List<double>(8192);
            var probe = new GameObject("Mixed disaster perf probe");
            var early = probe.AddComponent<DisasterPerfStepStart>();
            var late = probe.AddComponent<DisasterPerfStepEnd>();
            late.start = early;
            var recorders = StartPerfRecorders(includeFrameDetails: true);
            double start = Time.fixedTimeAsDouble, wall = Time.realtimeSinceStartupAsDouble, previous = wall, nextBodySample = start;
            int peakAwake = 0;
            try
            {
                while (Time.realtimeSinceStartupAsDouble - wall < wallLimit &&
                    Time.fixedTimeAsDouble - start < simulationLimit && !(stop?.Invoke() ?? false))
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (frames.Count < frames.Capacity) frames.Add((now - previous) * 1000);
                    previous = now;
                    if (Time.fixedTimeAsDouble < nextBodySample) continue;
                    nextBodySample = Time.fixedTimeAsDouble + .15;
                    peakAwake = Mathf.Max(peakAwake, CountAwakeBodies(world));
                    hazards?.Observe();
                }
            }
            finally
            {
                probe.SetActive(false);
                Object.Destroy(probe);
                StopPerfRecorders(mapId, phase, recorders);
            }

            double elapsed = Time.fixedTimeAsDouble - start;
            result.Completed = elapsed >= simulationLimit || (stop?.Invoke() ?? false);
            result.EndAwake = CountAwakeBodies(world);
            frames.Sort();
            double Percentile(double rank) => frames.Count == 0 ? 0 : frames[(int)Math.Ceiling(frames.Count * rank) - 1];
            Note($"MIXED {mapId} {phase} fixed={elapsed:F2}s wall={previous - wall:F2}s completed={result.Completed} " +
                 $"samples={frames.Count} frame_p50/p95/p99/max={Percentile(.5):F2}/{Percentile(.95):F2}/" +
                 $"{Percentile(.99):F2}/{Percentile(1):F2}ms steps={late.steps.Count} peakAwake={peakAwake} " +
                 $"endAwake={result.EndAwake} scripts={Spread(late.steps, sample => sample.scriptMs)} " +
                 $"physx={Spread(late.steps, sample => sample.physicsMs)}");
        }

        static int CountAwakeBodies(IWorldQuery world)
        {
            int count = 0;
            foreach (var body in world.Blocks)
                if (body && body.gameObject.activeInHierarchy && !body.isKinematic && !body.IsSleeping())
                    count++;
            return count;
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

        static List<(string name, ProfilerMarkerDataUnit unit, ProfilerRecorder recorder)> StartPerfRecorders(bool includeFrameDetails = false)
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var list = new List<(string, ProfilerMarkerDataUnit, ProfilerRecorder)>();
            foreach (var handle in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(handle);
                bool timing = d.Name == "Physics.Simulate" || d.Name == "FixedBehaviourUpdate" || d.Name.StartsWith("DJ.", StringComparison.Ordinal) || d.Name == "Physics.ProcessReports" || d.Name == "Physics.FetchResults";
                bool counter = d.Category == ProfilerCategory.Physics && d.UnitType == ProfilerMarkerDataUnit.Count;
                bool frameDetails = includeFrameDetails && (d.Name is "Main Thread" or "Render Thread" or
                    "GC.Collect" or "Draw Calls Count" or "SetPass Calls Count" or "Triangles Count");
                if (timing || counter || frameDetails || d.Name == "GC Allocated In Frame")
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
                        if (name == "Physics.Simulate" && id == "after-stop")
                        {
                            var active = samples.Where(sample => sample.Value > 0)
                                .Select(sample => sample.Value).OrderBy(nanoseconds => nanoseconds).ToArray();
                            if (active.Length != 0)
                                Note($"PERF {mapId} {id} native Physics.Simulate " +
                                     $"activeFrameP95={active[(int)Math.Ceiling(active.Length * .95) - 1] * 1e-6:F3}ms " +
                                     $"activeFrameMax={active[^1] * 1e-6:F3}ms frames={active.Length} calls={calls}");
                        }
                    }
                }
                recorder.Dispose();
            }
        }

    }

    internal struct PerfStep { public double scriptMs, physicsMs; public long scriptBytes, physicsBytes; }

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
                        scriptBytes = Math.Max(0, scriptEnd - start.bytes), physicsBytes = Math.Max(0, now - scriptEnd) });
            }
        }
    }
}
