using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q04: structural disasters should break non-Cargo maps up about as much as Cargo.
    // Each trial rebuilds the map, runs one disaster with its match settings for a fixed time,
    // lets the pieces settle, then counts how many map bodies moved more than a metre.
    public static partial class ApprovedMapMatchChecks
    {
        static readonly string[] CollapseMaps =
        {
            "castle", "block-spires", "tidal-circuit", "fossil-basin", "mode-tycoon",
            "mode-twin-caldera", "mode-gingerbread-kingdom", "mode-shrine-city", "mode-walled-castle",
        };
        static readonly string[] CollapseDisasters = { "Earthquake", "Tornado" };

        // Use one map per checked request under the shared warm editor time limit.
        public static void RunCollapseCargo() => StartCollapseMap("castle");
        public static void RunCollapsePileup() => StartCollapseMap("block-spires");
        public static void RunCollapseCircuit() => StartCollapseMap("tidal-circuit");
        public static void RunCollapseFossil() => StartCollapseMap("fossil-basin");
        public static void RunCollapseWaterpark() => StartCollapseMap("mode-tycoon");
        public static void RunCollapseRagnarok() => StartCollapseMap("mode-twin-caldera");
        public static void RunCollapseGingerbread() => StartCollapseMap("mode-gingerbread-kingdom");
        public static void RunCollapseBushido() => StartCollapseMap("mode-shrine-city");
        public static void RunCollapseWalledCastle() => StartCollapseMap("mode-walled-castle");

        static void StartCollapseMap(string mapId) =>
            StartWithReport($"ApprovedMapCollapse-{mapId}.report.txt", mapId + "::collapse");

        public static void RunPileupEarthquakeExposure() =>
            StartWithReport("PileupEarthquakeExposure.report.txt", "block-spires::pileup-quake-exposure");
        public static void RunPileupTornadoExposure() =>
            StartWithReport("PileupTornadoExposure.report.txt", "block-spires::pileup-tornado-exposure");

        public static void RunPileupQuakeRelease() =>
            StartWithReport("PileupQuakeRelease.report.txt", "block-spires::pileup-quake-release");
        public static void RunPileupQuakeReleaseDefault() =>
            StartWithReport("PileupQuakeReleaseDefault.report.txt", "block-spires::pileup-quake-release-default");

        const float CollapseSeconds = 12, SettleSeconds = 3, MovedMetres = 1;
        // A non-Cargo map passes when it loses at least this share of what Cargo loses.
        const float ComparableShare = .6f;
        static readonly Dictionary<string, float> cargoCollapse = new();

        static IEnumerator MeasureCollapse(CastlePlaySession session, string mapId, float[] multipliers, bool assert)
        {
            Note("Using production Demo hazard defaults and explicit force multipliers.");
            // Stability: the untouched map should stand still.
            var idle = Snapshot(Services.World);
            yield return Wait(3);
            float drift = MovedShare(idle, .25f);
            Note($"COLLAPSE {mapId} idle drift={drift:P1} bodies={idle.Count}");
            Check(drift < .03f, $"map stands still without a disaster ({drift:P1} moved)");
            if (mapId == "fossil-basin") ReportFossilRegions(idle, .25f, "untouched");

            foreach (var id in CollapseDisasters)
            {
                var prefab = DemoDisasters.Prefabs.FirstOrDefault(p => p && p.name == id);
                if (!prefab) { Note($"{id} is not offered on this map"); continue; }
                foreach (float multiplier in multipliers)
                {
                    session.ResetMap();
                    yield return Wait(2);
                    var world = Services.World;
                    var parameters = DemoDisasters.Parameters(prefab);
                    var values = new float[parameters.Count];
                    for (int i = 0; i < values.Length; i++)
                    {
                        values[i] = parameters[i].initial;
                        if (parameters[i].id == "warning") values[i] = parameters[i].min;
                        if (parameters[i].id == "duration") values[i] = parameters[i].Clamp(CollapseSeconds);
                    }
                    float force = 0;
                    for (int i = 0; i < values.Length; i++)
                        if (parameters[i].id == "force") force = values[i] = parameters[i].Clamp(values[i] * multiplier);

                    var start = Snapshot(world);
                    float wall = Time.realtimeSinceStartup;
                    if (!Check(DemoDisasters.ExecuteForMode(session, id, values), $"{id} x{multiplier} starts")) continue;
                    yield return Wait(CollapseSeconds);
                    DemoDisasters.StopAll(session);
                    yield return Wait(SettleSeconds);
                    float moved = MovedShare(start, MovedMetres);
                    wall = Time.realtimeSinceStartup - wall;
                    Note($"COLLAPSE {mapId} {id} x{multiplier} force={force:F1} bodies={start.Count} moved={moved:P1} " +
                         $"wall={wall:F1}s for {CollapseSeconds + SettleSeconds}s");
                    if (mapId == "fossil-basin") ReportFossilRegions(start, MovedMetres, $"{id} x{multiplier}");
                    if (mapId == "castle" && multiplier == 1) cargoCollapse[id] = moved;
                    if (assert && multiplier == 1 && mapId != "castle" && mapId != "mode-walled-castle" &&
                        cargoCollapse.TryGetValue(id, out float cargo))
                        Check(moved >= cargo * ComparableShare,
                            $"{id} breaks up this map comparably to Cargo ({moved:P1} vs Cargo {cargo:P1})");
                }
            }
        }

        sealed class PileupExposureBody
        {
            public Rigidbody body;
            public MagneticBlock support;
            public BoxCollider cube;
            public Vector3 start;
            public float health, scalarPush, maxSinglePush, tornadoSeconds;
            public int pushes;
            public bool east, foundation, released;
            public float travel => body && body.gameObject.activeInHierarchy ? Vector3.Distance(start, body.position) : float.PositiveInfinity;
            public float healthLost => support ? health - support.Health : health;
        }

        static IEnumerator MeasurePileupExposure(CastlePlaySession session, string hazard, float multiplier = 2, bool requireRelease = false)
        {
            bool tornado = hazard == "Tornado";
            const int seed = 429037;
            session.ResetMap();
            var world = Services.World;
            var idle = requireRelease ? Snapshot(world) : null;
            yield return Wait(2);
            if (requireRelease)
                Check(idle.Count == BlockSpiresTwinLayout.BlockCount && MovedShare(idle, .02f) == 0,
                    "full untouched candidate holds its authored poses before quake");
            float splitX = world.PlayableBounds.center.x;
            var seen = new Dictionary<GameObject, PileupExposureBody>();
            foreach (var block in Snapshot(world))
            {
                if (!block.body.TryGetComponent<MagneticBlock>(out var support)) continue;
                seen.Add(block.body.gameObject, new PileupExposureBody
                {
                    body = block.body, support = support, start = block.position,
                    cube = block.body.GetComponent<BoxCollider>(), health = support.Health,
                    east = block.position.x >= splitX, foundation = support.foundationAnchor
                });
            }
            if (!Check(seen.Count == BlockSpiresTwinLayout.BlockCount, $"actual Twin Island magnetic bodies {seen.Count}")) yield break;
            Check(seen.Values.All(block => block.body.isKinematic && block.support.Supported &&
                !block.support.Broken && Mathf.Approximately(block.health, block.foundation ? 9 : 5)),
                "full untouched Twin Island starts with supported 9 HP bases and 5 HP upper pieces");
            var prefab = DemoDisasters.Prefabs.FirstOrDefault(item => item && item.name == hazard);
            if (!Check(prefab, $"{hazard} is offered by the production launcher")) yield break;
            var parameters = DemoDisasters.Parameters(prefab);
            var values = parameters.Select(parameter => parameter.id switch
            {
                "warning" => parameter.min,
                "duration" => parameter.Clamp(CollapseSeconds),
                "force" => parameter.Clamp(parameter.initial * multiplier),
                _ => parameter.initial
            }).ToArray();
            float Value(string id) => values[Enumerable.Range(0, values.Length).First(index => parameters[index].id == id)];
            float reach = tornado ? Value("reach") : 0;
            float height = tornado ? Value("height") : 0;
            Note($"EXPOSURE {hazard} force={Value("force"):F2}, duration={Value("duration"):F2}, warning={Value("warning"):F2}, " +
                $"fixedStep={Time.fixedDeltaTime:F4}, reach={reach:F1}, height={height:F1}, xSplit={splitX:F1}, seed={seed}");

            int eventFrame = -1, eventFramePushes = 0, largestFrame = 0, kinematicFramePushes = 0, largestKinematicFrame = 0;
            int captured = 0, peakAwake = 0, peakPending = 0;
            float warmedThrough = 0, lastAge = 0, nextSample = 0;
            bool ended = false;
            void OnPush(GameObject actor, Vector3 impulse)
            {
                if (!seen.TryGetValue(actor, out var block)) return;
                if (eventFrame != Time.frameCount)
                {
                    eventFrame = Time.frameCount;
                    eventFramePushes = kinematicFramePushes = 0;
                }
                largestFrame = Mathf.Max(largestFrame, ++eventFramePushes);
                if (block.body.isKinematic) largestKinematicFrame = Mathf.Max(largestKinematicFrame, ++kinematicFramePushes);
                block.pushes++;
                float magnitude = impulse.magnitude;
                block.scalarPush += magnitude;
                block.maxSinglePush = Mathf.Max(block.maxSinglePush, magnitude);
            }
            var random = Random.state;
            GameEvents.Pushed += OnPush;
            try
            {
                Random.InitState(seed);
                if (!Check(DemoDisasters.ExecuteForMode(session, hazard, values), $"{hazard} x{multiplier} starts via production Demo")) yield break;
                float deadline = Time.realtimeSinceStartup + 95;
                while (Time.realtimeSinceStartup < deadline && ReferenceEquals(world, Services.World))
                {
                    var frame = DisasterStates.Active.Select(source => source.Capture()).FirstOrDefault(current => current?.kind == hazard);
                    if (frame == null)
                    {
                        if (captured > 0) { ended = true; break; }
                    }
                    else
                    {
                        warmedThrough = frame.age;
                        if (frame.age >= nextSample)
                        {
                            int eastOverlap = 0, westOverlap = 0, awake = 0, pending = 0;
                            float sinceLastSample = frame.age - lastAge;
                            foreach (var block in seen.Values)
                            {
                                if (!block.body || !block.body.gameObject.activeInHierarchy) continue;
                                if (!block.body.isKinematic)
                                {
                                    block.released = true;
                                    if (!block.body.IsSleeping()) awake++;
                                }
                                else if (block.support.Broken) pending++;
                                if (!tornado || !TornadoWithinReach(block, frame.center, reach, height)) continue;
                                block.tornadoSeconds += sinceLastSample;
                                if (block.east) eastOverlap++;
                                else westOverlap++;
                            }
                            if (tornado)
                                Note($"Tornado sample age={frame.age:F2} center={frame.center:F2}, live geometric overlap west={westOverlap} east={eastOverlap}");
                            nextSample = frame.age + .25f;
                            lastAge = frame.age;
                            captured++;
                            peakAwake = Mathf.Max(peakAwake, awake);
                            peakPending = Mathf.Max(peakPending, pending);
                        }
                    }
                    yield return null;
                }
            }
            finally
            {
                GameEvents.Pushed -= OnPush;
                DemoDisasters.StopAll(session);
                Random.state = random;
            }
            yield return Wait(SettleSeconds);
            Note($"EXPOSURE {hazard} active age through {warmedThrough:F2}, natural end={ended}, samples={captured}, " +
                $"peak observed awake={peakAwake}, detached still kinematic={peakPending}, pushes/rendered frame={largestFrame} " +
                $"all/{largestKinematicFrame} still kinematic at event");
            foreach (var group in seen.Values.GroupBy(block => (block.east, block.foundation)))
                NotePileupCohort(group.Key.east, group.Key.foundation, group.ToArray(), tornado);
            Check(captured > 0 && ended && warmedThrough >= CollapseSeconds - .35f,
                $"{hazard} naturally completed the requested active window with production state samples");
            Check(seen.Values.Any(block => block.pushes > 0), $"{hazard} delivered an actual structural push");
            if (requireRelease)
            {
                CheckPileupQuakeRelease((CastleGenerator)world, seen.Values.ToArray(), multiplier > 1,
                    peakAwake, largestKinematicFrame);
                session.ResetMap();
                var rebuild = Snapshot(Services.World);
                yield return Wait(2);
                Check(rebuild.Count == BlockSpiresTwinLayout.BlockCount && MovedShare(rebuild, .02f) == 0 &&
                    rebuild.All(block => block.body && block.body.isKinematic &&
                        block.body.GetComponent<MagneticBlock>() is MagneticBlock support &&
                        support.Supported && !support.Broken && Mathf.Approximately(support.Health, support.MaxHealth)),
                    "full rebuild restores all 1582 untouched supports and original health");
            }
            else Note("Displacement and support losses are measured diagnostics; a successful receipt is not a collapse acceptance.");
        }

        static void CheckPileupQuakeRelease(CastleGenerator world, PileupExposureBody[] bodies, bool strong,
            int peakAwake, int peakKinematicPushes)
        {
            const float columnTolerance = .05f;
            foreach (var name in new[] { "Needle 20", "East Needle 06", "Needle 22", "East Needle 07" })
            {
                var column = BlockSpiresTwinLayout.Columns.Single(item => item.Name == name);
                var lower = world.transform.TransformPoint(new Vector3(column.X, .5f, column.Z));
                var kneePose = world.transform.TransformPoint(new Vector3(column.X, 1.5f, column.Z));
                var stack = bodies.Where(block => Vector3.ProjectOnPlane(block.start - lower, Vector3.up).sqrMagnitude <
                    columnTolerance * columnTolerance).ToArray();
                var knee = stack.SingleOrDefault(block => Vector3.Distance(block.start, kneePose) < columnTolerance);
                int fallen = stack.Count(block => !block.foundation && block.travel > MovedMetres);
                bool expectedToRelease = strong || name == "Needle 20" || name == "East Needle 06";
                bool kneeBroke = knee != null && knee.support && knee.support.Broken && knee.pushes > 0;
                bool released = knee != null && (knee.released || knee.body && !knee.body.isKinematic);
                Note($"QUAKE {name} target={expectedToRelease}, knee at {kneePose:F2}, broken={kneeBroke}, " +
                    $"released={released}, displaced over 1m={fallen}, pieces={stack.Length}");
                if (expectedToRelease)
                    Check(kneeBroke && released && fallen >= 2, $"{name} breaks at its authored knee with useful local motion");
                else
                    Check(knee != null && knee.support && knee.support.Supported && !knee.support.Broken && fallen == 0,
                        $"{name} remains supported at ordinary quake force");
            }
            int displaced = bodies.Count(block => block.travel > MovedMetres);
            Check(displaced >= 10 && displaced <= 120, $"actual map displacement stays useful and bounded ({displaced} cubes >1m)");
            Check(bodies.Where(block => block.foundation).All(block => block.support && block.support.Supported &&
                    !block.support.Broken && block.body && block.body.isKinematic),
                "all 86 structural bases remain pinned");
            Check(peakKinematicPushes > 0 && peakKinematicPushes <= 18 && peakAwake <= 48,
                $"observed quake respects bounded wake and awake counts ({peakKinematicPushes} kinematic pushes/frame, {peakAwake} awake sampled)");
        }

        static bool TornadoWithinReach(PileupExposureBody block, Vector3 center, float reach, float height)
        {
            bool InFunnel(Vector3 point)
            {
                var offset = point - center;
                return offset.y >= -2 && offset.y <= height && offset.x * offset.x + offset.z * offset.z < reach * reach;
            }
            if (InFunnel(block.body.worldCenterOfMass)) return true;
            if (!block.cube || !block.cube.enabled) return false;
            var bounds = block.cube.bounds;
            if (bounds.max.y < center.y - 2 || bounds.min.y > center.y + height) return false;
            return InFunnel(block.cube.ClosestPoint(new Vector3(center.x,
                Mathf.Clamp(center.y + height * .5f, bounds.min.y, bounds.max.y), center.z)));
        }

        static void NotePileupCohort(bool east, bool foundation, PileupExposureBody[] bodies, bool tornado)
        {
            var stress = bodies.Select(body => body.scalarPush).OrderBy(value => value).ToArray();
            var mostPushed = bodies.OrderByDescending(block => block.scalarPush).First();
            Note($"COHORT {(east ? "east" : "west")} {(foundation ? "base" : "upper")} bodies={bodies.Length} " +
                $"pushed={bodies.Count(block => block.pushes > 0)} events={bodies.Sum(block => block.pushes)} per-body max={bodies.Max(block => block.pushes)} " +
                $"cumulative impulse median={stress[stress.Length / 2]:F2} max={stress[stress.Length - 1]:F2} m/s; " +
                $"max single push={bodies.Max(block => block.maxSinglePush):F2} m/s; " +
                $"health lost on {bodies.Count(block => block.healthLost > .001f)} max={bodies.Max(block => block.healthLost):F2} HP, " +
                $"broken={bodies.Count(block => block.support && block.support.Broken)} released={bodies.Count(block => block.released || block.body && !block.body.isKinematic)} " +
                $"moved >1m or removed={bodies.Count(block => block.travel > MovedMetres)}, most pushed at {mostPushed.start:F2} (lost {mostPushed.healthLost:F2} of {mostPushed.health:F2} HP)");
            if (tornado)
                Note($"COHORT geometric tornado exposure ever/max seconds {bodies.Count(block => block.tornadoSeconds > 0)}/{bodies.Max(block => block.tornadoSeconds):F2}, " +
                    $"in reach with no push {bodies.Count(block => block.tornadoSeconds > 0 && block.pushes == 0)}");
        }

        static List<(Rigidbody body, Vector3 position, string label, bool kinematic)> Snapshot(IWorldQuery world) =>
            world.Blocks.Where(body => body && body.gameObject.activeInHierarchy)
                .Select(body => (body, body.position, body.name, body.isKinematic)).ToList();

        static void ReportFossilRegions(List<(Rigidbody body, Vector3 position, string label, bool kinematic)> snapshot,
            float metres, string scenario)
        {
            var brontosaurus = snapshot.Where(item => item.label.StartsWith("Brontosaurus ", System.StringComparison.Ordinal)).ToList();
            var remainder = snapshot.Where(item => !item.label.StartsWith("Brontosaurus ", System.StringComparison.Ordinal)).ToList();
            // The approved imported skeleton has 18 individually named bone assemblies.
            Check(brontosaurus.Select(item => item.label).Distinct().Count() == 18,
                $"{scenario}: all 18 brontosaurus assemblies are represented by live rigidbodies");
            Note($"{scenario}: brontosaurus moved {MovedShare(brontosaurus, metres):P1}, rest of map {MovedShare(remainder, metres):P1}");
            Note($"{scenario}: brontosaurus bodies={brontosaurus.Count}, initially kinematic={brontosaurus.Count(item => item.kinematic)}");
            foreach (var item in brontosaurus)
            {
                string travel = !item.body || !item.body.gameObject.activeInHierarchy
                    ? "removed"
                    : $"{Vector3.Distance(item.body.position, item.position):F2} m";
                Note($"{scenario}: {item.label}: {travel}");
            }
        }

        static float MovedShare(List<(Rigidbody body, Vector3 position, string label, bool kinematic)> start, float metres)
        {
            if (start.Count == 0) return 0;
            int moved = start.Count(item => !item.body || !item.body.gameObject.activeInHierarchy ||
                Vector3.Distance(item.body.position, item.position) > metres);
            return moved / (float)start.Count;
        }
    }
}
