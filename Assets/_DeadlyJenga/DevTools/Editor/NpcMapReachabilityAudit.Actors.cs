using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcMapReachabilityAudit
    {
        const double ActorMapLimitSeconds = 90;
        const double ActorWallLimitSeconds = 28;
        const float ActorSimLimitSeconds = 24;
        const double LongActorMapLimitSeconds = 450;
        const double LongActorWallLimitSeconds = 140;
        const float LongActorSimLimitSeconds = 140;
        const double SingleLongActorWallLimitSeconds = 240;
        const float SingleLongActorSimLimitSeconds = 150;
        const float StableArrivalSeconds = .2f;
        static bool LongActorReplay => !string.IsNullOrEmpty(extendedActorOrigin);
        static bool SingleLongActorReplay => !string.IsNullOrEmpty(extendedActorStratum);
        static double SelectedActorMapLimitSeconds => LongActorReplay ? LongActorMapLimitSeconds
            : geometryLimitSeconds == StandardGeometrySeconds ? ActorMapLimitSeconds : geometryLimitSeconds + ActorMapLimitSeconds;
        static float SelectedActorSimLimitSeconds => SingleLongActorReplay ? SingleLongActorSimLimitSeconds
            : LongActorReplay ? LongActorSimLimitSeconds : ActorSimLimitSeconds;
        static double SelectedActorWallLimitSeconds => SingleLongActorReplay ? SingleLongActorWallLimitSeconds
            : LongActorReplay ? LongActorWallLimitSeconds : ActorWallLimitSeconds;
        static string ActorOutput => NpcFixtureEvidence.Output(Evidence, "NpcMapActorRoutes.csv");
        static string ActorTrace => NpcFixtureEvidence.Output(Evidence, "NpcMapActorTrace.txt");
        static readonly List<ActorTrial> Trials = new List<ActorTrial>(6);
        static readonly List<Vector3> PlannedOrigins = new List<Vector3>(2);
        static readonly HashSet<int> ObservedTargets = new HashSet<int>();
        static CastlePlaySession actorSession;
        static CastleBotBrain runner;
        static int trialIndex, lastActorFrame, initialRespawns, passedTrials, failedTrials, unresolvedTrials;
        static double actorStarted;
        static float routeStarted, stableAt, closestDistance, nextActorTrace, maximumExactDwell;
        static Vector3 closestFeet;
        static string closestSupport;
        static bool routeStartedMoving, closestGrounded;
        static bool leftDirectedCorridor;
        static Vector3 lastMotionPoint;
        static float lastMotionAt, lastApproachAt, approachDistance, longestStill, longestWithoutApproach;
        static readonly (string name, float fraction)[] RouteStrata = {
            ("near", .15f), ("middle", .50f), ("far", .90f)
        };
        const string PinnedCitySource = "630a3dae8bf7af1d51ba6d1c0662da36eb436617";
        const string CollapseReplayMap = "sparse-prototype-collapse-created-route";
        const string CollapseReplaySource = "e29bdeb4c0cb0041ef6d8c9b06b8899b30432768";
        const int CollapseReplaySeed = 20261207;
        const float CollapseReplayMinSeconds = 40;
        static readonly Vector3 CollapseReplayOrigin = new(-12, .4f, 7);
        static readonly Vector3 CollapseReplayGoal = new(9.375f, .4f, -6.875f);
        static bool IsCollapseReplay => LongActorReplay && selected.id == CollapseReplayMap;
        // These points and seeds come from catalog parts 08 and 10.
        static readonly Dictionary<string, (Vector3 origin, Vector3[] destinations)> PinnedCityRoutes = new()
        {
            { "epic-tideway", (new Vector3(-56.5f, .33f, -56.5f), new[] {
                new Vector3(23.0541f, .33f, -23.1440f), new Vector3(69.0830f, .33f, -145.6256f),
                new Vector3(176.4838f, .33f, 38.0969f) }) },
            { "epic-lantern-ravine", (new Vector3(-102, .33f, -133), new[] {
                new Vector3(-38.3179f, .33f, -130.3154f), new Vector3(38.3970f, .33f, -145.6256f),
                new Vector3(23.0541f, .33f, 7.4764f) }) },
            { "epic-canopy-borough", (new Vector3(22.320f, .33f, 67.678f), new[] {
                new Vector3(39.0219f, .33f, 163.2028f), new Vector3(-148.0932f, .33f, 85.4020f),
                new Vector3(-54.5356f, .33f, -132.4404f) }) }
        };

        static bool TryPinnedCityRoute(out (Vector3 origin, Vector3[] destinations) route) =>
            PinnedCityRoutes.TryGetValue(selected.id, out route);

        static bool TryPinnedOrigin(string kind, out Vector3 origin)
        {
            origin = default;
            if (!LongActorReplay || kind != extendedActorOrigin) return false;
            if (IsCollapseReplay)
            {
                origin = CollapseReplayOrigin;
                return true;
            }
            if (!TryPinnedCityRoute(out var city)) return false;
            origin = city.origin;
            return true;
        }

        sealed class ActorTrial
        {
            public string originKind, stratum;
            public int destination, hops, seed;
            public Collider originSupport;
            public Vector3 origin;
            public SupportPose originPose;
            public float seconds;
            public string sampledPath;
            public string exhaustiveKey;
            public bool checkDirectedEdge;
        }

        static void StartActorOutput()
        {
            File.WriteAllText(ActorOutput, "map,scene,mode,seed,spawnKind,stratum,destinationNode,graphHops,graphPath,destinationSupport,deadlineSeconds,status,reason,elapsedSimSeconds,closestDistance,finalX,finalY,finalZ,closestX,closestY,closestZ,closestGrounded,closestStandingSupport,maximumExactDwellSeconds\n");
            File.WriteAllText(ActorTrace, "One initial placement per case. Paths in the CSV describe independent directed probes; each real bot is given a destination and uses its own controller and navigation.\n");
        }

        static void ResetActorTrials(CastlePlaySession session)
        {
            actorSession = session;
            Trials.Clear();
            PlannedOrigins.Clear();
            ObservedTargets.Clear();
            observedMotionTrial = -1;
            runner = null;
            routeStartedMoving = false;
            trialIndex = passedTrials = failedTrials = unresolvedTrials = 0;
            lastActorFrame = -1;
        }

        static void PlanActorTrials(string originKind, RaycastHit origin, int anchor)
        {
            if (PlannedOrigins.Any(point => (point - origin.point).sqrMagnitude < .0025f))
            {
                Append($"ACTOR ALIAS {selected.id} {originKind} shares an already planned physical spawn.");
                return;
            }
            PlannedOrigins.Add(origin.point);
            var parent = new Dictionary<int, int> { [anchor] = -1 };
            var hops = new Dictionary<int, int> { [anchor] = 0 };
            var queue = new Queue<int>();
            queue.Enqueue(anchor);
            while (queue.Count > 0)
            {
                int previous = queue.Dequeue();
                foreach (int next in Supports[previous].walkTo)
                {
                    if (parent.ContainsKey(next) || !InExhaustiveScope(Supports[next].feet)) continue;
                    parent.Add(next, previous);
                    hops.Add(next, hops[previous] + 1);
                    queue.Enqueue(next);
                }
            }
            if (exhaustiveSelection != null)
            {
                PlanExhaustiveTrials(originKind, origin, anchor, parent, hops);
                return;
            }
            int[] candidates = hops.Keys.Where(node => node != anchor &&
                Vector3.Distance(origin.point, Supports[node].feet) > ArrivalRadius * 2)
                .OrderBy(node => hops[node]).ThenBy(node => node).ToArray();
            if (candidates.Length == 0)
            {
                Append($"ACTOR UNRESOLVED {selected.id} {originKind}: no disjoint sampled destination from this spawn.");
                return;
            }
            var selectedDestinations = new HashSet<int>();
            bool usePinned = TryPinnedCityRoute(out var pinned) && LongActorReplay && originKind == extendedActorOrigin;
            bool useCollapse = IsCollapseReplay && originKind == extendedActorOrigin;
            for (int stratum = 0; stratum < RouteStrata.Length; stratum++)
            {
                var choice = RouteStrata[stratum];
                if (useCollapse && choice.name != extendedActorStratum) continue;
                int destination = candidates[Mathf.RoundToInt((candidates.Length - 1) * choice.fraction)];
                if (usePinned)
                    destination = LocatePinnedTarget(candidates, pinned.destinations[stratum], choice.name,
                        $"Mode_{selected.id}(Clone)/Shore matched continuous city terrain", PinnedCitySource);
                else if (useCollapse)
                    destination = LocatePinnedTarget(candidates, CollapseReplayGoal, choice.name,
                        "Concept_collapse-created-route(Clone)/Concept island geometry/Continuous island and outer bypass", CollapseReplaySource);
                if (destination < 0) continue;
                if (!selectedDestinations.Add(destination)) continue;
                var path = new List<int>();
                for (int stepNode = destination; stepNode >= 0; stepNode = parent[stepNode]) path.Add(stepNode);
                path.Reverse();
                float distance = Vector3.Distance(origin.point, Supports[anchor].feet);
                for (int i = 1; i < path.Count; i++) distance += Vector3.Distance(Supports[path[i - 1]].feet, Supports[path[i]].feet);
                float walkSpeed = Mathf.Max(.5f, avatar.EffectiveWalkSpeed);
                Trials.Add(new ActorTrial
                {
                    originKind = originKind, originSupport = origin.collider, origin = origin.point,
                    originPose = movingActorCases ? new SupportPose(origin.collider, origin.point) : default,
                    stratum = choice.name, destination = destination, hops = hops[destination],
                    seed = useCollapse ? CollapseReplaySeed : Seed + (usePinned ? stratum : Trials.Count),
                    seconds = Mathf.Max(useCollapse ? CollapseReplayMinSeconds : 9, 5 + distance * 1.7f / walkSpeed),
                    sampledPath = string.Join(">", path)
                });
            }
            Append($"ACTOR PLAN {selected.id} {originKind} sampledDestinations={selectedDestinations.Count}/{candidates.Length} waterHeight={world.WaterHeight(origin.point):F3}.");
        }

        static int LocatePinnedTarget(int[] reachable, Vector3 position, string stratum, string support, string source)
        {
            int target = reachable.Where(node => (Supports[node].feet - position).sqrMagnitude < .01f * .01f &&
                Supports[node].collider && PathOf(Supports[node].collider.transform) == support).DefaultIfEmpty(-1).First();
            if (target < 0)
                Append(FormattableString.Invariant($"LONG ACTOR UNRESOLVED {selected.id}/{stratum} pinnedTarget={position:F4} support={support}: exact endpoint missing from the current directed reachable sample."));
            else
                Append(FormattableString.Invariant($"LONG ACTOR PIN {selected.id}/{stratum} source={source} target={position:F4} node={target}"));
            return target;
        }

        static float ArrivalRadius => Mathf.Clamp(radius * 1.8f, .16f, .30f);
        static float VerticalTolerance => Mathf.Clamp(step + skin * 2, .075f, .13f);

        static bool BeginActorTrials()
        {
            if (exhaustiveSelection != null) PrepareExhaustiveWindow();
            if (LongActorReplay)
            {
                bool pinned = IsCollapseReplay || TryPinnedCityRoute(out _);
                Trials.RemoveAll(trial => trial.originKind != extendedActorOrigin || (!pinned && trial.seconds <= ActorSimLimitSeconds) ||
                    (SingleLongActorReplay && trial.stratum != extendedActorStratum));
                Append($"LONG ACTOR PLAN {selected.id} origin={extendedActorOrigin} replayCases={Trials.Count}");
                int expected = SingleLongActorReplay ? 1 : RouteStrata.Length;
                if (pinned && Trials.Count != expected)
                {
                    Append($"LONG ACTOR UNRESOLVED {selected.id}: missing {expected - Trials.Count}/{expected} requested pinned routes.");
                    SessionState.SetBool(Failed, true);
                }
            }
            if (Trials.Count > 0) return true;
            Append($"ACTOR SUMMARY {selected.id} planned=0 pass=0 fail=0 unresolved=0 supportsWithArrival=0/{Supports.Count}; no qualified spawn-to-destination sample.");
            return false;
        }

        static void TickActorTrials(double mapAge)
        {
            if (mapAge >= SelectedActorMapLimitSeconds)
                while (trialIndex < Trials.Count) RecordActorTrial("unresolved", "Map actor phase exceeded its wall-time budget.");
            if (trialIndex >= Trials.Count)
            {
                Append($"ACTOR SUMMARY {selected.id} planned={Trials.Count} pass={passedTrials} fail={failedTrials} unresolved={unresolvedTrials} supportsWithArrival={ObservedTargets.Count}/{Supports.Count}");
                FinishMap();
                return;
            }
            if (lastActorFrame == Time.frameCount) return;
            lastActorFrame = Time.frameCount;
            var trial = Trials[trialIndex];
            var goal = Supports[trial.destination];
            if (movingActorCases && !UpdateMovingSupports(trial, goal, out string motionFailure))
            {
                RecordActorTrial("unresolved", motionFailure);
                return;
            }
            Vector3 originFeet = movingActorCases ? liveStart : trial.origin;
            Vector3 goalFeet = movingActorCases ? liveGoal : goal.feet;
            if (!runner)
            {
                if (routeStartedMoving)
                {
                    RecordActorTrial("fail", "Bot despawned after route start.");
                    return;
                }
                if (trial.seconds > SelectedActorSimLimitSeconds)
                {
                    RecordActorTrial("unresolved", "Route needs more simulated walking time than the requested case budget permits.");
                    return;
                }
                if (!SupportStillAt(trial.originSupport, originFeet) || !SupportStillAt(goal.collider, goalFeet))
                {
                    RecordActorTrial("unresolved", movingActorCases
                        ? "Live origin or destination support was obstructed at actor release."
                        : "Observed spawn or destination support moved or was obstructed after sampling.");
                    return;
                }
                UnityEngine.Random.InitState(trial.seed);
                runner = actorSession.Bots().SpawnBot();
                if (!runner)
                {
                    RecordActorTrial("unresolved", "Real survivor population could not spawn a bot.");
                    return;
                }
                runner.Motor.InputSuspended = true;
                runner.Motor.Teleport(originFeet + Vector3.up * Mathf.Max(.035f, skin), Quaternion.identity);
                initialRespawns = runner.Respawns;
                actorStarted = EditorApplication.timeSinceStartup;
                routeStarted = Time.time;
                closestDistance = float.PositiveInfinity;
                closestFeet = default;
                closestSupport = null;
                closestGrounded = false;
                maximumExactDwell = 0;
                leftDirectedCorridor = false;
                stableAt = -1;
                return;
            }

            double wallElapsed = EditorApplication.timeSinceStartup - actorStarted;
            if (!runner.Motor.Alive || runner.Respawning || runner.Respawns != initialRespawns)
            {
                RecordActorTrial(routeStartedMoving ? "fail" : "unresolved", "Bot was eliminated or respawned.");
                return;
            }
            if (!routeStartedMoving)
            {
                if (StandingAt(trial.originSupport, originFeet))
                {
                    runner.Motor.InputSuspended = false;
                    if (movingActorCases) BeginMovingObjective(goal.pose, trial.seconds + 1);
                    else runner.SetJourneyDestination(goalFeet, trial.seconds + 1);
                    routeStartedMoving = true;
                    actorStarted = EditorApplication.timeSinceStartup;
                    routeStarted = nextActorTrace = Time.time;
                    if (LongActorReplay)
                    {
                        lastMotionPoint = runner.transform.position;
                        approachDistance = Vector3.Distance(lastMotionPoint, goalFeet);
                        lastMotionAt = lastApproachAt = routeStarted;
                        longestStill = longestWithoutApproach = 0;
                    }
                }
                else if (wallElapsed >= 4 || Time.time - routeStarted >= 2)
                    RecordActorTrial("unresolved", "Bot did not settle on the independently sampled starting support.");
                return;
            }
            float distance = Vector3.Distance(runner.transform.position, goalFeet);
            if (LongActorReplay) ObserveLongRoute(distance);
            if (trial.checkDirectedEdge && !InDirectedCorridor(trial.origin, goal.feet, runner.transform.position))
                leftDirectedCorridor = true;
            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestFeet = runner.transform.position;
                closestGrounded = runner.Motor.Grounded;
                closestSupport = runner.Motor.StandingSurface ? PathOf(runner.Motor.StandingSurface.transform) : "none";
            }
            if (StandingAt(goal.collider, goalFeet))
            {
                if (stableAt < 0) stableAt = Time.time;
                maximumExactDwell = Mathf.Max(maximumExactDwell, Time.time - stableAt);
                if (maximumExactDwell >= StableArrivalSeconds)
                {
                    if (leftDirectedCorridor)
                        RecordActorTrial("fail", "Arrived by leaving the independently probed directed corridor.");
                    else RecordActorTrial("pass", "Stable grounded arrival on the sampled destination support.");
                    return;
                }
            }
            else stableAt = -1;
            if (Time.time >= nextActorTrace)
            {
                nextActorTrace = Time.time + .5f;
                string traceKey = trial.exhaustiveKey ?? $"{selected.id}/{trial.originKind}/{trial.stratum}";
                string support = runner.Motor.StandingSurface ? PathOf(runner.Motor.StandingSurface.transform) : "none";
                File.AppendAllText(ActorTrace, FormattableString.Invariant($"{traceKey} time={Time.time - routeStarted:F3} feet={runner.transform.position:F3} destination={goalFeet:F3} trip={runner.TripDestination:F3} objective={runner.ObjectiveId} closest={closestDistance:F3} grounded={runner.Motor.Grounded} support={support} intent={runner.Intent} routeChange={runner.LastRouteChange} routeFailures={runner.RouteFailures} recoveries={runner.Recoveries}\n"));
            }
            if (Time.time - routeStarted >= trial.seconds)
            {
                if (!SupportStillAt(goal.collider, goalFeet))
                    RecordActorTrial("unresolved", "The sampled destination support changed before the deadline.");
                else RecordActorTrial("fail", "No stable arrival within the declared simulation deadline.");
            }
            else if (wallElapsed >= SelectedActorWallLimitSeconds)
                RecordActorTrial("unresolved", "Editor left insufficient simulation time before the case wall limit.");
        }

        static void ObserveLongRoute(float distance)
        {
            float now = Time.time;
            longestStill = Mathf.Max(longestStill, now - lastMotionAt);
            longestWithoutApproach = Mathf.Max(longestWithoutApproach, now - lastApproachAt);
            Vector3 feet = runner.transform.position;
            if ((feet - lastMotionPoint).sqrMagnitude >= .15f * .15f)
            {
                lastMotionAt = now;
                lastMotionPoint = feet;
            }
            if (distance <= approachDistance - .25f)
            {
                lastApproachAt = now;
                approachDistance = distance;
            }
        }

        static bool SupportStillAt(Collider expected, Vector3 point) =>
            expected && Physics.Raycast(point + Vector3.up * VerticalTolerance, Vector3.down,
                out var hit, VerticalTolerance * 2, mask, QueryTriggerInteraction.Ignore) &&
            hit.collider == expected && hit.normal.y >= slope && Clearance(hit.point);

        static bool StandingAt(Collider expected, Vector3 point)
        {
            if (!runner.Motor.Grounded || runner.Motor.StandingSurface != expected) return false;
            Vector3 offset = runner.transform.position - point;
            return Mathf.Abs(offset.y) <= VerticalTolerance && offset.x * offset.x + offset.z * offset.z <= ArrivalRadius * ArrivalRadius;
        }

        static void RecordActorTrial(string status, string reason)
        {
            var trial = Trials[trialIndex++];
            var goal = Supports[trial.destination];
            if (status == "pass")
            {
                passedTrials++;
                ObservedTargets.Add(trial.destination);
            }
            else if (status == "fail")
            {
                failedTrials++;
                SessionState.SetBool(Failed, true);
            }
            else unresolvedTrials++;
            string support = goal.collider ? Quote(PathOf(goal.collider.transform)) : Quote("despawned");
            bool observedArrival = float.IsFinite(closestDistance) && routeStartedMoving;
            string closest = observedArrival ?
                FormattableString.Invariant($"{closestDistance:F6}") : "";
            string feet = runner ? FormattableString.Invariant($"{runner.transform.position.x:F6},{runner.transform.position.y:F6},{runner.transform.position.z:F6}") : ",,";
            string approach = observedArrival ?
                FormattableString.Invariant($"{closestFeet.x:F6},{closestFeet.y:F6},{closestFeet.z:F6},{closestGrounded},{Quote(closestSupport)},{maximumExactDwell:F6}") : ",,,,,";
            float elapsed = routeStartedMoving ? Time.time - routeStarted : 0;
            File.AppendAllText(ActorOutput, FormattableString.Invariant($"{selected.id},{avatar.gameObject.scene.name},{MatchChoices.ModeId},{trial.seed},{trial.originKind},{trial.stratum},{trial.destination},{trial.hops},{trial.sampledPath},{support},{trial.seconds:F3},{status},{Quote(reason)},{elapsed:F3},{closest},{feet},{approach}\n"));
            if (LongActorReplay && observedArrival)
                Append(FormattableString.Invariant($"LONG ACTOR RESULT {selected.id}/{trial.originKind}/{trial.stratum} status={status} elapsed={elapsed:F3}s longestStill15cm={longestStill:F3}s longestWithout25cmCloser={longestWithoutApproach:F3}s closest={closestDistance:F3}m"));
            if (exhaustiveSelection != null) RecordExhaustiveResult(trial, status, reason);
            if (movingActorCases) RecordMovingResult(trial, status, reason);
            actorSession.SurvivorBots.Clear();
            runner = null;
            routeStartedMoving = false;
        }
    }
}
