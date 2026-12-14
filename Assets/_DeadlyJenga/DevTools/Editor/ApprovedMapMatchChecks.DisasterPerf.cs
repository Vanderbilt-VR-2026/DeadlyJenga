using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.World.Hazards;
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

        const string SingleHazardPerf = "quake-only-perf";
        const string PacedQuakePerf = "quake-paced-perf";
        const string SolverQuakePerf = "quake-solver-perf";

        public static void RunCastleSingleEarthquakePerformance() =>
            Start("mode-walled-castle:demo:" + SingleHazardPerf);

        public static void RunCastlePacedEarthquakePerformance() =>
            Start("mode-walled-castle:demo:" + PacedQuakePerf);

        public static void RunCastleSolverEarthquakePerformance() =>
            Start("mode-walled-castle:demo:" + SolverQuakePerf);

        static IEnumerator CheckSingleHazardPerf(CastlePlaySession session, string mapId, string scope)
        {
            var world = Services.World;
            if (!Check(session.HasWorldAuthority && session.Multiplayer == null && world?.Blocks?.Count == 4183,
                "Live Castle demo has the authored 4,183-block structure and offline authority")) yield break;
            if (session.SurvivorBots is { } bots)
            {
                bots.AutoFill = false;
                bots.TargetPopulation = 0;
                bots.Clear();
            }
            session.HandBots?.Clear();
            var observed = new HashSet<HazardType>();
            var quakePrefab = DemoDisasters.Prefabs.FirstOrDefault(item => item && item.name == "Earthquake");
            if (!Check(quakePrefab, "Castle offers the actual Earthquake hazard")) yield break;
            var parameters = DemoDisasters.Parameters(quakePrefab);
            var values = parameters.Select(parameter => parameter.initial).ToArray();
            MapDisasterProfile.ApplyMatchTier(quakePrefab, MapDisasterTier.Low, parameters, values);
            for (int i = 0; i < parameters.Count; i++)
                if (parameters[i].id == "warning")
                    values[i] = parameters[i].min;

            var profile = new MixedBodyProfile(world);
            var original = Snapshot(world);
            var rotations = original.Select(item => item.body.rotation).ToArray();
            var quiet = new MixedPhase();
            yield return SampleMixedPhase(mapId, "single-quake-before", world, 5, 50, quiet, profile);
            Check(quiet.Completed && MovedShare(original, .25f) < .03f, "Complete map stands untouched before the quake");

            bool paced = scope == PacedQuakePerf;
            int[] previousSolver = null;
            if (scope == SolverQuakePerf)
            {
                previousSolver = original.Select(item => item.body.solverIterations).ToArray();
                for (int i = 0; i < original.Count; i++)
                    original[i].body.solverIterations = Mathf.Min(previousSolver[i], Mathf.Max(2, previousSolver[i] / 2));
                Check(previousSolver.Any(value => value > 2), $"quake trial halves native position iterations on {previousSolver.Count(value => value > 2)} bodies, floor 2");
            }
            try
            {
                void Started(HazardType type, Vector3 position) => observed.Add(type);
                GameEvents.HazardStarted += Started;
                var quake = new MixedPhase();
                int oldLimit = BasicDisaster.EarthquakeWakeLimitForTrial;
                try
                {
                    BasicDisaster.EarthquakeWakeLimitForTrial = paced ? 4 : oldLimit;
                    Note($"quake direct wakes per rendered frame: {(paced ? 4 : 18)}");
                    if (!Check(DemoDisasters.ExecuteForMode(session, quakePrefab.name, values),
                        "Normal session route starts the authored Low Earthquake")) yield break;
                    yield return SampleMixedPhase(mapId, "single-quake-impact", world, 8, 130, quake, profile);
                }
                finally
                {
                    BasicDisaster.EarthquakeWakeLimitForTrial = oldLimit;
                    GameEvents.HazardStarted -= Started;
                    DemoDisasters.StopAll(session);
                }
                var impact = MeasureQuakeBodies(original, rotations);
                float displaced = MovedShare(original, 1);
                Check(quake.Completed && displaced > 0 && observed.SetEquals(new[] { quakePrefab.GetComponent<IHazard>().Type }),
                    $"Only Earthquake ran, completing its window and moving {displaced:P1} of the original blocks over 1 m");
                var recovery = new MixedPhase();
                yield return SampleMixedPhase(mapId, "single-quake-recovery", world, 5, 70, recovery, profile);
                Check(recovery.Completed, "Real Castle completes the separate Earthquake recovery window");
                var end = MeasureQuakeBodies(original, rotations);
                using var evidence = new StreamWriter(ProjectPath.Report("SingleQuakeBlocks.csv"));
                evidence.WriteLine("index,start_x,start_y,start_z,impact_m,impact_degrees,impact_retired,recovery_m,recovery_degrees,recovery_retired");
                for (int i = 0; i < original.Count; i++)
                {
                    var pos = original[i].position;
                    evidence.WriteLine(FormattableString.Invariant(
                        $"{i},{pos.x:F4},{pos.y:F4},{pos.z:F4},{impact[i].metres:F4},{impact[i].degrees:F3},{impact[i].retired},{end[i].metres:F4},{end[i].degrees:F3},{end[i].retired}"));
                }
                Note($"original bodies tracked={original.Count}, displaced over 25 cm after recovery={end.Count(item => item.retired || item.metres > .25f)}, retired={end.Count(item => item.retired)}");
            }
            finally
            {
                if (previousSolver != null)
                    for (int i = 0; i < original.Count; i++)
                        if (original[i].body) original[i].body.solverIterations = previousSolver[i];
            }
        }

        static (float metres, float degrees, bool retired)[] MeasureQuakeBodies(
            List<(Rigidbody body, Vector3 position)> original, Quaternion[] rotations)
        {
            var result = new (float, float, bool)[original.Count];
            for (int i = 0; i < original.Count; i++)
            {
                var (body, pos) = original[i];
                result[i] = body
                    ? (Vector3.Distance(pos, body.position), Quaternion.Angle(rotations[i], body.rotation), !body.gameObject.activeInHierarchy)
                    : (0, 0, true);
            }
            return result;

        }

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
        public static void RunMixedDisastersCoreAndWaterpark() =>
            StartMixed(MapDisasterTier.Low, MixedMapGroups[0].Concat(new[] { "mode-tycoon" }).ToArray());
        public static void RunMixedDisastersIslands() => StartMixed(MapDisasterTier.Low, MixedMapGroups[1]);
        public static void RunMixedDisastersCustom() => StartMixed(MapDisasterTier.Low, MixedMapGroups[2]);
        public static void RunMixedDisastersCoreHigh() => StartMixed(MapDisasterTier.High, MixedMapGroups[0]);
        public static void RunMixedDisastersIslandsHigh() => StartMixed(MapDisasterTier.High, MixedMapGroups[1]);
        public static void RunMixedDisastersCustomHigh() => StartMixed(MapDisasterTier.High, MixedMapGroups[2]);
        public static void RunMixedDisastersCargo() => StartMixed(MapDisasterTier.Low, new[] { "castle" });
        public static void RunMixedDisastersWalled() => StartMixed(MapDisasterTier.Low, new[] { "mode-walled-castle" });
        public static void RunMixedDisastersEgyptian() => StartMixed(MapDisasterTier.Low, new[] { "mode-sphinx-junction" });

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

            var bodyProfile = new MixedBodyProfile(world);
            bodyProfile.ReportInventory(mapId);
            var untouched = Snapshot(world);
            if (mapId == "mode-walled-castle")
            {
                var impactListener = typeof(CastleBlock).Assembly.GetType("DeadlyJenga.CastlePrototype.CastleBlockCollision");
                Check(impactListener != null && untouched.Count == 4183 &&
                    untouched.All(entry => entry.body.GetComponent<BoxCollider>() is { enabled: true, isTrigger: false } &&
                        !entry.body.GetComponent(impactListener)),
                    "all 4183 native Walled Castle boxes are solid and need no managed impact listeners");
            }
            int jointsAtRest = CountJoints(world);
            var idle = new MixedPhase();
            yield return SampleMixedPhase(mapId, "untouched", world, 3, 35, idle, bodyProfile);
            Check(idle.Completed && untouched.Count > 0 && MovedShare(untouched, .25f) < .03f,
                $"untouched structures stand ({MovedShare(untouched, .25f):P1} displaced >25 cm, joints {jointsAtRest}->{CountJoints(world)})");

            using var circuitLoads = world is TidalCircuitMap circuit ? new CircuitLoadWitness(circuit) : null;
            var hazards = new MixedHazards(prefabs, bounds);
            try
            {
                if (prefabs[0])
                {
                    circuitLoads?.Begin("wave-approach");
                    if (!Check(hazards.Start(session, 0, tier), "launch authored tsunami through the live hazard runtime")) yield break;
                    // Give the tornado nearshore time to spiral into the map before the crest arrives.
                    var approach = new MixedPhase();
                    yield return SampleMixedPhase(mapId, "wave-approach", world, 70, 135, approach, bodyProfile, hazards.WaveNearMap);
                    circuitLoads?.End();
                    if (!Check(hazards.WaveNearMap(), "wave approaches the playable footprint before the wall-clock cap")) yield break;
                }

                circuitLoads?.Begin("overlap");
                for (int i = 1; i < prefabs.Length; i++)
                    if (prefabs[i])
                        Check(hazards.Start(session, i, tier), $"launch authored {MixedHazardIds[i]} through the live hazard runtime");

                var overlap = new MixedPhase();
                yield return SampleMixedPhase(mapId, "overlap", world, 12, 135, overlap, bodyProfile, hazards: hazards);
                circuitLoads?.End();
                if (circuitLoads != null)
                    Check(circuitLoads.ReleasedBearings > 0, "the live hazards release a named Circuit bearing");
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
                circuitLoads?.End();
                DemoDisasters.StopAll(session);
            }

            var aftermath = Snapshot(world);
            NoteRecoveryMotion(mapId, "stop", world, untouched, aftermath);
            var settle = new MixedPhase();
            yield return SampleMixedPhase(mapId, "after-stop", world, 6, 55, settle, bodyProfile);
            Check(settle.Completed && hazards.AllEnded, "post-hazard measurement completes and the hazard instances stop");
            Note($"MIXED {mapId} recovery awake={settle.EndAwake} of {world.Blocks.Count} " +
                 $"movedOver1m={MovedShare(untouched, 1):P1}{SandNote(world)}{RelaxNote(world)}");
            NoteRecoveryMotion(mapId, "settled", world, untouched, aftermath);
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

        sealed class MixedBodyProfile
        {
            const int ShapeThreshold = 16;
            const int MaxTrackedBodies = 12;
            readonly (Rigidbody body, string name, int shapeCount, int index)[] tracked;
            readonly int bodyCount;
            readonly int colliderCount;
            readonly int peakShapes;

            public MixedBodyProfile(IWorldQuery world)
            {
                var candidates = new List<(Rigidbody body, string name, int shapeCount, int index)>();
                var colliders = new List<Collider>();
                for (int index = 0; index < world.Blocks.Count; index++)
                {
                    var body = world.Blocks[index];
                    if (!body) continue;
                    bodyCount++;
                    colliders.Clear();
                    body.GetComponentsInChildren(false, colliders);
                    int count = 0;
                    foreach (var shape in colliders)
                        if (shape.enabled && !shape.isTrigger && shape.attachedRigidbody == body) count++;
                    colliderCount += count;
                    peakShapes = Mathf.Max(peakShapes, count);
                    if (count >= ShapeThreshold) candidates.Add((body, body.name, count, index));
                }

                tracked = candidates.OrderByDescending(item => item.shapeCount).ThenBy(item => item.index)
                    .Take(MaxTrackedBodies).ToArray();
            }

            public void ReportInventory(string mapId)
            {
                Note($"HEAVY BODIES {mapId} inventory bodies={bodyCount} startEnabledOwnedShapes={colliderCount} " +
                     $"maxShapesPerBody={peakShapes} threshold={ShapeThreshold} tracked={tracked.Length}");
                for (int i = 0; i < tracked.Length; i++)
                {
                    var entry = tracked[i];
                    Note($"HEAVY BODIES {mapId} rank={i + 1} index={entry.index} name=[{entry.name}] initialShapes={entry.shapeCount}");
                }
            }

            public Phase NewPhase() => new(this);

            public sealed class Phase
            {
                readonly MixedBodyProfile profile;
                readonly int[] awake;
                readonly int[] kinematic;
                readonly int[] active;
                int count, peakAwakeOwners, peakAwakeShapes, peakKinematicShapes;

                public Phase(MixedBodyProfile profile)
                {
                    this.profile = profile;
                    awake = new int[profile.tracked.Length];
                    kinematic = new int[awake.Length];
                    active = new int[awake.Length];
                }

                public void Observe()
                {
                    if (awake.Length == 0) return;
                    count++;
                    int awakeOwners = 0, awakeShapes = 0, kinematicShapes = 0;
                    for (int i = 0; i < awake.Length; i++)
                    {
                        var (body, _, shapeCount, _) = profile.tracked[i];
                        if (!body || !body.gameObject.activeInHierarchy) continue;
                        active[i]++;
                        if (body.isKinematic)
                        {
                            kinematic[i]++;
                            kinematicShapes += shapeCount;
                        }
                        else if (!body.IsSleeping())
                        {
                            awake[i]++;
                            awakeOwners++;
                            awakeShapes += shapeCount;
                        }
                    }
                    peakAwakeOwners = Mathf.Max(peakAwakeOwners, awakeOwners);
                    peakAwakeShapes = Mathf.Max(peakAwakeShapes, awakeShapes);
                    peakKinematicShapes = Mathf.Max(peakKinematicShapes, kinematicShapes);
                }

                public void Report(string mapId, string id)
                {
                    if (awake.Length == 0) return;
                    Note($"HEAVY BODIES {mapId} {id} samples={count} peakAwakeOwners={peakAwakeOwners} " +
                         $"peakInitialShapesOnAwakeOwners={peakAwakeShapes} peakInitialShapesOnKinematicOwners={peakKinematicShapes}");
                    for (int i = 0; i < awake.Length; i++)
                        Note($"HEAVY BODIES {mapId} {id} rank={i + 1} active={active[i]} awake={awake[i]} kinematic={kinematic[i]}");
                }
            }
        }

        static IEnumerator SampleMixedPhase(string mapId, string phase, IWorldQuery world, float simulationLimit,
            float wallLimit, MixedPhase result, MixedBodyProfile bodyProfile, Func<bool> stop = null, MixedHazards hazards = null)
        {
            var frames = new List<double>(8192);
            var probe = new GameObject("Mixed disaster perf probe");
            var early = probe.AddComponent<DisasterPerfStepStart>();
            var late = probe.AddComponent<DisasterPerfStepEnd>();
            late.start = early;
            var bodyExposure = bodyProfile.NewPhase();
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
                    bodyExposure.Observe();
                    hazards?.Observe();
                }
            }
            finally
            {
                probe.SetActive(false);
                Object.Destroy(probe);
                StopPerfRecorders(mapId, phase, recorders, includeNativeDetails: true);
                bodyExposure.Report(mapId, phase);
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

        const string ActiveConstraints = "Active Constraints";
        const string ActiveConstraintsRaw = "Active Constraints (raw)";

        static readonly string[] NativePhysicsSeries =
        {
            "Physics.Processing", "Physics.Simulate", "Physics.SyncTransforms",
            "Physics.ProcessReports", "Physics.FetchResults", "ScScene", "Pxs"
        };

        static bool IsNativePhysicsSeries(string name) => NativePhysicsSeries.Contains(name) ||
            name.StartsWith("ScScene", StringComparison.Ordinal) || name.StartsWith("Pxs", StringComparison.Ordinal);

        static List<(string name, ProfilerMarkerDataUnit unit, ProfilerRecorder recorder)> StartPerfRecorders(bool includeFrameDetails = false)
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var list = new List<(string, ProfilerMarkerDataUnit, ProfilerRecorder)>();
            foreach (var handle in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(handle);
                bool timing = d.Name == "Physics.Simulate" || d.Name == "FixedBehaviourUpdate" ||
                    d.Name.StartsWith("DJ.", StringComparison.Ordinal) ||
                    d.Name is "Physics.ProcessReports" or "Physics.SendContactEvents" or "Physics.FetchResults";
                bool counter = d.Category == ProfilerCategory.Physics && d.UnitType == ProfilerMarkerDataUnit.Count;
                bool frameDetails = includeFrameDetails && (d.Name is "Main Thread" or "Render Thread" or
                    "GC.Collect" or "Draw Calls Count" or "SetPass Calls Count" or "Triangles Count");
                bool nativeDetails = includeFrameDetails && d.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds &&
                    IsNativePhysicsSeries(d.Name);
                if (includeFrameDetails && counter && d.Name == ActiveConstraints)
                {
                    const ProfilerRecorderOptions rawOptions = ProfilerRecorderOptions.StartImmediately |
                        ProfilerRecorderOptions.WrapAroundWhenCapacityReached;
                    list.Add((d.Name, d.UnitType, new ProfilerRecorder(handle, 8192,
                        rawOptions | ProfilerRecorderOptions.SumAllSamplesInFrame)));
                    list.Add((ActiveConstraintsRaw, d.UnitType, new ProfilerRecorder(handle, 8192, rawOptions)));
                }
                else if (timing || counter || frameDetails || nativeDetails || d.Name == "GC Allocated In Frame")
                    list.Add((d.Name, d.UnitType, ProfilerRecorder.StartNew(d.Category, d.Name, 8192)));
            }
            return list;
        }

        static void StopPerfRecorders(string mapId, string id,
            List<(string name, ProfilerMarkerDataUnit unit, ProfilerRecorder recorder)> list, bool includeNativeDetails = false)
        {
            if (includeNativeDetails)
                foreach (string name in NativePhysicsSeries)
                    if (!list.Any(entry => entry.name == name && entry.unit == ProfilerMarkerDataUnit.TimeNanoseconds))
                        Note($"NATIVE PHYSICS {mapId} {id} [{name}] state=unregistered");

            if (includeNativeDetails && !list.Any(entry => entry.name == ActiveConstraintsRaw))
                Note($"PHYSICS COUNTER {mapId} {id} [{ActiveConstraints}] state=unregistered");

            var samples = new List<ProfilerRecorderSample>();
            foreach (var (name, unit, recorder) in list)
            {
                bool nativeSeries = includeNativeDetails && unit == ProfilerMarkerDataUnit.TimeNanoseconds &&
                    IsNativePhysicsSeries(name);
                if (recorder.Valid)
                {
                    samples.Clear();
                    recorder.CopyTo(samples);
                    if (nativeSeries) ReportNativePhysicsSeries(mapId, id, name, samples);
                    if (includeNativeDetails && name is ActiveConstraints or ActiveConstraintsRaw)
                        ReportConstraintCounter(mapId, id, name, samples, recorder.WrappedAround);
                    if (name != ActiveConstraintsRaw && samples.Count > 0 && samples.Any(s => s.Value != 0))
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
                else if (nativeSeries)
                    Note($"NATIVE PHYSICS {mapId} {id} [{name}] state=recorder-invalid");
                if (!recorder.Valid && includeNativeDetails && name is ActiveConstraints or ActiveConstraintsRaw)
                    Note($"PHYSICS COUNTER {mapId} {id} [{name}] state=recorder-invalid");
                recorder.Dispose();
            }
        }

        static void ReportConstraintCounter(string mapId, string phase, string name,
            List<ProfilerRecorderSample> samples, bool wrapped)
        {
            string label = $"PHYSICS COUNTER {mapId} {phase} [{name}]";
            if (samples.Count == 0)
            {
                Note($"{label} state=no-samples");
                return;
            }
            long max = samples.Max(sample => sample.Value);
            long emissions = samples.Sum(sample => sample.Count);
            string state = max > 0 ? "observed" : "observed-zero";
            Note($"{label} state={state} samples={samples.Count} emissions={emissions} " +
                 $"maxEmissionsPerSample={samples.Max(sample => sample.Count)} " +
                 $"sampleMean/Max={samples.Average(sample => sample.Value):F0}/{max} wrapped={wrapped}");
        }

        static void ReportNativePhysicsSeries(string mapId, string phase, string name, List<ProfilerRecorderSample> samples)
        {
            if (samples.Count == 0)
            {
                Note($"NATIVE PHYSICS {mapId} {phase} [{name}] state=no-samples");
                return;
            }
            var values = samples.Select(sample => sample.Value).OrderBy(value => value).ToArray();
            long calls = samples.Sum(sample => sample.Count);
            string state = values[^1] > 0 ? "observed" : "observed-zero";
            double p95 = values[(int)Math.Ceiling(values.Length * .95) - 1] * 1e-6;
            Note($"NATIVE PHYSICS {mapId} {phase} [{name}] state={state} frames={values.Length} calls={calls} " +
                 $"frameMean/P95/MaxMs={values.Average() * 1e-6:F3}/{p95:F3}/{values[^1] * 1e-6:F3}");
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
