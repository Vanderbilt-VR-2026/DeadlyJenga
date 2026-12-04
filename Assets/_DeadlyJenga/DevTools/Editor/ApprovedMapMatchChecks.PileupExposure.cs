using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Pileup (Twin Island) earthquake/tornado exposure and the peripheral-support quake release
    // (Codex Q04 lane, codex/pileup-quake-supports). Separate from the Q04 collapse comparison.
    public static partial class ApprovedMapMatchChecks
    {
        public static void RunPileupEarthquakeExposure() =>
            StartWithReport("PileupEarthquakeExposure.report.txt", "block-spires::pileup-quake-exposure");
        public static void RunPileupTornadoExposure() =>
            StartWithReport("PileupTornadoExposure.report.txt", "block-spires::pileup-tornado-exposure");

        public static void RunPileupQuakeRelease() =>
            StartWithReport("PileupQuakeRelease.report.txt", "block-spires::pileup-quake-release");
        public static void RunPileupQuakeReleaseDefault() =>
            StartWithReport("PileupQuakeReleaseDefault.report.txt", "block-spires::pileup-quake-release-default");

        // The Codex receipts used the 12 s production quake and a 3 s settle.
        const float PileupQuakeSeconds = 12, PileupSettleSeconds = 3;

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
            var idle = requireRelease ? PileupSnapshot(world) : null;
            yield return Wait(2);
            if (requireRelease)
                Check(idle.Count == BlockSpiresTwinLayout.BlockCount && PileupMovedShare(idle, .02f) == 0,
                    "full untouched candidate holds its authored poses before quake");
            float splitX = world.PlayableBounds.center.x;
            var seen = new Dictionary<GameObject, PileupExposureBody>();
            foreach (var block in PileupSnapshot(world))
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
                "duration" => parameter.Clamp(PileupQuakeSeconds),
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
            yield return Wait(PileupSettleSeconds);
            Note($"EXPOSURE {hazard} active age through {warmedThrough:F2}, natural end={ended}, samples={captured}, " +
                $"peak observed awake={peakAwake}, detached still kinematic={peakPending}, pushes/rendered frame={largestFrame} " +
                $"all/{largestKinematicFrame} still kinematic at event");
            foreach (var group in seen.Values.GroupBy(block => (block.east, block.foundation)))
                NotePileupCohort(group.Key.east, group.Key.foundation, group.ToArray(), tornado);
            Check(captured > 0 && ended && warmedThrough >= PileupQuakeSeconds - .35f,
                $"{hazard} naturally completed the requested active window with production state samples");
            Check(seen.Values.Any(block => block.pushes > 0), $"{hazard} delivered an actual structural push");
            if (requireRelease)
            {
                CheckPileupQuakeRelease((CastleGenerator)world, seen.Values.ToArray(), multiplier > 1,
                    peakAwake, largestKinematicFrame);
                session.ResetMap();
                var rebuild = PileupSnapshot(Services.World);
                yield return Wait(2);
                Check(rebuild.Count == BlockSpiresTwinLayout.BlockCount && PileupMovedShare(rebuild, .02f) == 0 &&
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


        static List<(Rigidbody body, Vector3 position)> PileupSnapshot(IWorldQuery world) =>
            world.Blocks.Where(body => body && body.gameObject.activeInHierarchy)
                .Select(body => (body, body.position)).ToList();

        static float PileupMovedShare(List<(Rigidbody body, Vector3 position)> start, float metres)
        {
            if (start.Count == 0) return 0;
            int moved = start.Count(item => !item.body || !item.body.gameObject.activeInHierarchy ||
                Vector3.Distance(item.body.position, item.position) > metres);
            return moved / (float)start.Count;
        }
    }
}
