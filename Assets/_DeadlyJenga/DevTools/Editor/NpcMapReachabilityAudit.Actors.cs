using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcMapReachabilityAudit
    {
        enum ModeReplay { None, RouteOnly, Observe, IslandSink, ActiveRound, DryEscape }
        static ModeReplay modeReplay;
        static RouteObjectiveFilter modeFilter;
        static bool observedModePreemption;

        public static void RunInterruptedRoutesOnlyBatch() => RunModeRouteReplay(ModeReplay.RouteOnly);
        public static void RunInterruptedRoutesInModesBatch() => RunModeRouteReplay(ModeReplay.Observe);

        static void RunModeRouteReplay(ModeReplay policy) => Begin(
            new[] {"mode-territory","mode-koth","mode-tickets"}, true,
            extendedOrigin:"registered-safe-spawn", modePolicy:policy);

        sealed class RouteObjectiveFilter : IBotObjectives, IBotObjectiveExecution
        {
            public IBotObjectives previous;
            public GameObject actor;
            public void Collect(GameObject owner,List<BotObjective> objectives)
            {
                if(owner!=actor)previous?.Collect(owner,objectives);
            }
            public bool TryGetPolicy(GameObject owner,string objectiveId,out BotExecutionPolicy policy)
            {
                policy=default;
                return owner!=actor && previous is IBotObjectiveExecution execution &&
                    execution.TryGetPolicy(owner,objectiveId,out policy);
            }
            public void Report(GameObject owner,BotExecutionFeedback feedback)
            {
                if(owner!=actor && previous is IBotObjectiveExecution execution)
                    execution.Report(owner,feedback);
            }
        }

        static string ModeReplayOutput => NpcFixtureEvidence.Output(Evidence,"NpcMapModeRouteDecisions.csv");

        static void StartModeReplayOutput(ModeReplay policy)
        {
            Append($"MODE ROUTE REPLAY policy={policy}. Mode setup, physics and production bot motor remain active.");
            if(policy is ModeReplay.IslandSink or ModeReplay.DryEscape)
            {
                StartSinkReplayOutput();
                return;
            }
            File.WriteAllText(ModeReplayOutput,
                "map,mode,seed,stratum,policy,verdict,phase,objective,assignment,simSeconds,tripX,tripY,tripZ,routeStatus\n");
        }

        static void BeginModeReplayActor()
        {
            observedModePreemption=false;
            if(modeReplay is ModeReplay.IslandSink or ModeReplay.DryEscape)BeginSinkReplayActor();
            if(modeReplay!=ModeReplay.RouteOnly)return;
            modeFilter=new RouteObjectiveFilter {previous=BotObjectives.Current,actor=runner.gameObject};
            BotObjectives.Current=modeFilter;
        }

        static void RestoreRouteObjectiveFilter()
        {
            RestoreSinkReplay();
            if(modeFilter!=null && ReferenceEquals(BotObjectives.Current,modeFilter))
                BotObjectives.Current=modeFilter.previous;
            modeFilter=null;
        }

        static void ObserveModeReplay(ActorTrial trial,Vector3 requestedGoal)
        {
            if(modeReplay!=ModeReplay.Observe || observedModePreemption ||
                actorSession.Modes.Frame.phase!=RoundPhase.Playing ||
                Vector3.Distance(runner.TripDestination,requestedGoal)<=ArrivalRadius)return;
            string expected=selected.id switch {"mode-territory"=>"claim/","mode-koth"=>"hill/","mode-tickets"=>"search/",_=>""};
            string objective=runner.ObjectiveId;
            if(expected.Length==0 || !objective.StartsWith(expected,StringComparison.Ordinal) ||
                !ReferenceEquals(BotObjectives.Current,actorSession.Modes) ||
                !actorSession.Modes.TryGetPolicy(runner.gameObject,objective,out var policy) || policy.assignment<=0)return;
            observedModePreemption=true;
            WriteModeDecision(trial,"authorized-mode-preemption",objective,policy.assignment,"");
        }

        static void FinishModeReplayActor(ActorTrial trial,string routeStatus)
        {
            if(modeReplay==ModeReplay.None)return;
            if(modeReplay is ModeReplay.IslandSink or ModeReplay.DryEscape)
            {
                FinishSinkReplayActor(trial,routeStatus);
                return;
            }
            string verdict=modeReplay==ModeReplay.ActiveRound?"active-round-result":modeReplay==ModeReplay.RouteOnly?"route-only-result":
                observedModePreemption?"mode-preemption-confirmed":"mode-preemption-unresolved";
            string objective = runner ? runner.ObjectiveId : "";
            long assignment = runner && !string.IsNullOrEmpty(objective) &&
                actorSession.Modes.TryGetPolicy(runner.gameObject, objective, out var policy) ? policy.assignment : 0;
            WriteModeDecision(trial,verdict,objective,assignment,routeStatus);
            if(modeReplay==ModeReplay.Observe && !observedModePreemption)
                SessionState.SetBool(Failed,true);
            RestoreRouteObjectiveFilter();
            observedModePreemption=false;
        }

        static void WriteModeDecision(ActorTrial trial,string verdict,string objective,long assignment,string routeStatus)
        {
            var trip=runner?runner.TripDestination:default;
            float elapsed=routeStartedMoving?Time.time-routeStarted:0;
            File.AppendAllText(ModeReplayOutput,FormattableString.Invariant(
                $"{selected.id},{MatchChoices.ModeId},{trial.seed},{trial.stratum},{modeReplay},{verdict},{actorSession.Modes.Frame.phase},{Quote(objective)},{assignment},{elapsed:F3},{trip.x:F4},{trip.y:F4},{trip.z:F4},{routeStatus}\n"));
        }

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
        static double SelectedActorMapLimitSeconds => exhaustiveSelection?.FullWindow == true ? BatchLimitSeconds
            : LongActorReplay ? LongActorMapLimitSeconds
            : geometryLimitSeconds == StandardGeometrySeconds ? ActorMapLimitSeconds : geometryLimitSeconds + ActorMapLimitSeconds;
        static float SelectedActorSimLimitSeconds => SingleLongActorReplay ? SingleLongActorSimLimitSeconds
            : LongActorReplay ? LongActorSimLimitSeconds : ActorSimLimitSeconds;
        static double SelectedActorWallLimitSeconds => SingleLongActorReplay ? SingleLongActorWallLimitSeconds
            : LongActorReplay ? LongActorWallLimitSeconds : ActorWallLimitSeconds;
        static string ActorOutput => NpcFixtureEvidence.Output(Evidence, "NpcMapActorRoutes.csv");
        static string ActorTrace => NpcFixtureEvidence.Output(Evidence, "NpcMapActorTrace.txt");
        static string PinnedOutput => NpcFixtureEvidence.Output(Evidence, "NpcMapPinnedRouteResults.csv");
        static readonly List<ActorTrial> Trials = new List<ActorTrial>(6);
        static readonly List<Vector3> PlannedOrigins = new List<Vector3>(2);
        static readonly HashSet<int> ObservedTargets = new HashSet<int>();
        static readonly HashSet<string> PinnedOutcomes = new HashSet<string>();
        static CastlePlaySession actorSession;
        static CastleBotBrain runner;
        const string OrdinaryBotOrigin = "ordinary-bot-spawn";
        static CastleBotBrain ordinarySpawnWitness;
        static double ordinarySpawnProbeAt;
        static int trialIndex, lastActorFrame, initialRespawns, passedTrials, failedTrials, unresolvedTrials;
        static double actorStarted;
        static float routeStarted, stableAt, closestDistance, nextActorTrace, maximumExactDwell;
        static Vector3 closestFeet;
        static string closestSupport;
        static bool routeStartedMoving, closestGrounded;
        static bool leftDirectedCorridor;
        static Vector3 lastMotionPoint;
        static float lastMotionAt, lastApproachAt, approachDistance, longestStill, longestWithoutApproach;
        static readonly FieldInfo PopulationSerial = typeof(CastleBotPopulation).GetField("serial",
            BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly (string name, float fraction)[] RouteStrata = {
            ("near", .15f), ("middle", .50f), ("far", .90f)
        };
        const string PinnedCitySource = "630a3dae8bf7af1d51ba6d1c0662da36eb436617";
        const string OriginalCatalogSource = "53f88594909db0da648787e39287b7a9cb261655";
        const string ModeCatalogSource = "eba59137c699ff7934bffc4708c8c6d6a812a8f2";
        const string SharedCastleBlock = "Shared survivor collision body/CastleBlock(Clone) [survivor surface]";
        const string CollapseReplayMap = "sparse-prototype-collapse-created-route";

        sealed class PinnedRoutes
        {
            public readonly string source, support;
            public readonly Vector3 origin;
            public readonly (string name, Vector3 feet, int seed, int serial, float minimumSeconds)[] targets;

            public PinnedRoutes(string source, string support, Vector3 origin,
                params (string name, Vector3 feet, int seed, int serial, float minimumSeconds)[] targets)
            {
                this.source = source;
                this.support = support;
                this.origin = origin;
                this.targets = targets;
            }
        }

        // Origins, destinations, support paths and seeds come from the original catalog reports.
        static readonly Dictionary<(string map, string origin), PinnedRoutes> PinnedReplays = new()
        {
            { ("mode-twin-caldera", "registered-safe-spawn"), new PinnedRoutes("4c675b73c9a7865b8021cbfcda5e3b27bd5183e3",
                "Mode_twin-caldera(Clone)/Generated Castle Blocks/Spire west landing 5/Survivor contact",
                new Vector3(18.8002f, 17.5997f, 14.0004f),
                ("near", new Vector3(18.8002f, 17.5996f, 14.6504f), 20261202, 0, 9f),
                ("middle", new Vector3(20.1002f, 17.5996f, 14.0004f), 20261203, 0, 9.420f),
                ("far", new Vector3(18.8002f, 17.5997f, 12.7004f), 20261204, 0, 9.420f)) },
            { ("mode-prismatic-citadel", FoundationOrigin), new PinnedRoutes("ea7bdd5fd888b02b3b2e785fa5c5bc8d96d31f50",
                "Mode_prismatic-citadel(Clone)/Fixed Foundation", new Vector3(-13.5417f, 0, -21.875f),
                ("west", new Vector3(-35.2083f, 0, 15.625f), 20261241, 0, 9),
                ("southeast", new Vector3(40.625f, 0, -40.625f), 20261242, 0, 9),
                ("east", new Vector3(29.7917f, 0, -9.375f), 20261243, 0, 9)) },
            { ("mode-ninja-temple", "actual-local-foot-position"), new PinnedRoutes("4c675b73c9a7865b8021cbfcda5e3b27bd5183e3", SharedCastleBlock,
                new Vector3(-11.5f,1.9f,-33.95f),
                ("near",new Vector3(-7.25f,1.9f,-34),20261205,4,23.424f)) },
            { ("mode-infection", "actual-local-foot-position"), new PinnedRoutes("ec1ed58b52164699f835eb0cecf704fbbcc55488", SharedCastleBlock,
                new Vector3(-2.016f,95.810f,-.028f),
                ("near",new Vector3(-1.5560f,95.8119f,.4320f),20261205,4,9),
                ("far",new Vector3(-2.9349f,95.8053f,-.9469f),20261207,6,9)) },
            { ("mode-infection", "registered-safe-spawn"), new PinnedRoutes("ec1ed58b52164699f835eb0cecf704fbbcc55488", SharedCastleBlock,
                new Vector3(1.893f,95.822f,-.073f), ("far",new Vector3(1.8934f,95.8194f,-1.3729f),20261204,3,9)) },
            { ("mode-survival", "actual-local-foot-position"), new PinnedRoutes("ec1ed58b52164699f835eb0cecf704fbbcc55488", SharedCastleBlock,
                new Vector3(-17,39.965f,5),
                ("near",new Vector3(-17.5f,39.9662f,4.1667f),20261205,4,13.971f)) },
            { ("mode-survival", "registered-safe-spawn"), new PinnedRoutes("ec1ed58b52164699f835eb0cecf704fbbcc55488", SharedCastleBlock,
                new Vector3(6.992f,39.969f,-15.045f),
                ("near",new Vector3(7.5000f,39.9657f,-17.5000f),20261202,1,13.856f),
                ("middle",new Vector3(7.5000f,39.9665f,-14.1667f),20261203,2,13.856f),
                ("far",new Vector3(7.5000f,39.9605f,-12.5000f),20261204,3,19.523f)) },
            { ("mode-christmas-town", "registered-safe-spawn"), new PinnedRoutes(ModeCatalogSource,
                "Mode_christmas-town(Clone)/Collision/Fixed snowy foundation", new Vector3(0,0,12),
                ("near",new Vector3(-18,0,17.4167f),20261202,1,88.414f)) },
            { ("mode-territory", "registered-safe-spawn"), new PinnedRoutes(ModeCatalogSource, SharedCastleBlock,
                new Vector3(-1.995f,31.980f,-.004f), ("near",new Vector3(-1.0417f,31.9798f,1.0417f),20261202,1,16.874f)) },
            { ("mode-koth", "registered-safe-spawn"), new PinnedRoutes(ModeCatalogSource, SharedCastleBlock,
                new Vector3(1.986f,63.926f,-.056f), ("near",new Vector3(1.986f,63.9269f,.5944f),20261202,1,9)) },
            { ("mode-tickets", "registered-safe-spawn"), new PinnedRoutes(ModeCatalogSource, SharedCastleBlock,
                new Vector3(38.005f,23.989f,9.999f), ("far",new Vector3(38.0047f,23.989f,8.6992f),20261204,3,9.420f)) },
            { ("mode-powerup-test", "registered-safe-spawn"), new PinnedRoutes(ModeCatalogSource,
                "Mode_powerup-test(Clone)/Collision/Fixed island ground", new Vector3(0,0,-12),
                ("near",new Vector3(12.75f,0,-18.4167f),20261202,1,11.875f),
                ("middle",new Vector3(-21.25f,0,-4.25f),20261203,2,17.111f)) },
            { ("mode-walled-castle", "actual-local-foot-position"), new PinnedRoutes("ec1ed58b52164699f835eb0cecf704fbbcc55488",
                "Mode_walled-castle(Clone)/Fixed Foundation", new Vector3(-11, 0, -21),
                ("near", new Vector3(-19.375f, 0, -11.375f), 20261202, 0, 9)) },
            { ("epic-tideway", "registered-safe-spawn"), PinCity("epic-tideway", new Vector3(-56.5f, .33f, -56.5f),
                new Vector3(23.0541f, .33f, -23.1440f), new Vector3(69.0830f, .33f, -145.6256f),
                new Vector3(176.4838f, .33f, 38.0969f)) },
            { ("epic-lantern-ravine", "registered-safe-spawn"), PinCity("epic-lantern-ravine", new Vector3(-102, .33f, -133),
                new Vector3(-38.3179f, .33f, -130.3154f), new Vector3(38.3970f, .33f, -145.6256f),
                new Vector3(23.0541f, .33f, 7.4764f)) },
            { ("epic-canopy-borough", "registered-safe-spawn"), PinCity("epic-canopy-borough", new Vector3(22.320f, .33f, 67.678f),
                new Vector3(39.0219f, .33f, 163.2028f), new Vector3(-148.0932f, .33f, 85.4020f),
                new Vector3(-54.5356f, .33f, -132.4404f)) },
            { ("castle", "actual-local-foot-position"), new PinnedRoutes(OriginalCatalogSource,
                "Shared survivor collision body/Candy Physics Block(Clone) [survivor surface]", new Vector3(4.449f, 59.899f, 4.468f),
                ("far", new Vector3(6.4350f, 59.9030f, 2.1450f), 20261207, 5, 25)) },
            { ("MapDrafterEvan2", "registered-safe-spawn"), new PinnedRoutes(OriginalCatalogSource,
                "Shared survivor collision body/MagneticCubePlaceholder(Clone) [survivor surface]", new Vector3(-13, 28, -13),
                ("middle", new Vector3(-12.7500f, 28, -6.7500f), 20261203, 2, 30),
                ("far", new Vector3(-8.2500f, 28, -6.7500f), 20261204, 3, 30)) },
            { ("sparse-crown-study", "registered-safe-spawn"), new PinnedRoutes(OriginalCatalogSource,
                "Shared survivor collision body/CastleBlock(Clone) [survivor surface]", new Vector3(.006f, 18.995f, -13.997f),
                ("near", new Vector3(3.7750f, 18.9957f, -14.3375f), 20261202, 1, 30),
                ("middle", new Vector3(6.2917f, 18.9963f, -14.3375f), 20261203, 2, 30),
                ("far", new Vector3(8.8083f, 18.9969f, -14.3375f), 20261204, 3, 30)) },
            { (CollapseReplayMap, "actual-local-foot-position"), new PinnedRoutes("e29bdeb4c0cb0041ef6d8c9b06b8899b30432768",
                "Concept_collapse-created-route(Clone)/Concept island geometry/Continuous island and outer bypass", new Vector3(-12, .4f, 7),
                ("far", new Vector3(9.375f, .4f, -6.875f), 20261207, 6, 40)) }
        };

        static PinnedRoutes PinCity(string map, Vector3 origin, Vector3 near, Vector3 middle, Vector3 far) =>
            new PinnedRoutes(PinnedCitySource, $"Mode_{map}(Clone)/Shore matched continuous city terrain", origin,
                ("near", near, Seed, 0, 9), ("middle", middle, Seed + 1, 0, 9), ("far", far, Seed + 2, 0, 9));

        static bool TryPinnedOrigin(string kind, out Vector3 origin)
        {
            origin = default;
            if (!LongActorReplay || kind != extendedActorOrigin || !TryCurrentPin(selected.id, out var pinned))
                return false;
            origin = pinned.origin;
            return true;
        }

        sealed class ActorTrial
        {
            public string originKind, stratum;
            public int destination, hops, seed, serial;
            public Collider originSupport;
            public Vector3 origin;
            public SupportPose originPose;
            public float seconds;
            public string sampledPath;
            public string exhaustiveKey;
            public bool checkDirectedEdge;
            public float witnessJumpRise;
        }

        static void StartActorOutput()
        {
            File.WriteAllText(ActorOutput, "map,scene,mode,seed,spawnKind,stratum,destinationNode,graphHops,graphPath,destinationSupport,deadlineSeconds,status,reason,elapsedSimSeconds,closestDistance,finalX,finalY,finalZ,closestX,closestY,closestZ,closestGrounded,closestStandingSupport,maximumExactDwellSeconds\n");
            File.WriteAllText(ActorTrace, "One initial placement per case. Paths in the CSV describe independent directed probes; each real bot is given a destination and uses its own controller and navigation.\n");
        }

        static void StartPinnedOutput()
        {
            File.WriteAllText(PinnedOutput, "map,originKind,stratum,priorSource,actorSeed,reconstructedSerial,originX,originY,originZ,targetX,targetY,targetZ,expectedSupport,status,reason\n");
        }

        // Reproduce the three foundation routes together, in their original spawn order.
        static readonly PinnedRoutes WalledCatalogRoutes = new PinnedRoutes(
            "1687493230a2f1a77f997f22b39e1606a22270a8", "Mode_walled-castle(Clone)/Fixed Foundation",
            new Vector3(-11, 0, -21),
            ("near", new Vector3(-19.375f, 0, -11.375f), 20261202, 0, 11.703f),
            ("middle", new Vector3(-19.375f, 0, 14.625f), 20261203, 0, 21.312f),
            ("far", new Vector3(9.0417f, 0, 24.375f), 20261204, 0, 29.688f));

        static bool TryCurrentPin(string map, out PinnedRoutes routes)
        {
            routes = null;
            if (map == "mode-walled-castle" && extendedActorOrigin == "actual-local-foot-position" && !SingleLongActorReplay)
            {
                routes = WalledCatalogRoutes;
                return true;
            }
            return LongActorReplay && PinnedReplays.TryGetValue((map, extendedActorOrigin), out routes);
        }

        static void RecordPinnedOutcome(string map, string name, string status, string reason)
        {
            if (modeReplay == ModeReplay.DryEscape || !TryCurrentPin(map, out var routes)) return;
            var target = routes.targets.FirstOrDefault(entry => entry.name == name);
            if (target.name == null || !PinnedOutcomes.Add(name)) return;
            var origin = routes.origin;
            var goal = target.feet;
            File.AppendAllText(PinnedOutput, FormattableString.Invariant(
                $"{map},{extendedActorOrigin},{name},{routes.source},{target.seed},{target.serial},{origin.x:F4},{origin.y:F4},{origin.z:F4},{goal.x:F4},{goal.y:F4},{goal.z:F4},{Quote(routes.support)},{status},{Quote(reason)}\n"));
        }

        static void FinishPinnedOutcomes(string map, string reason)
        {
            if (!TryCurrentPin(map, out var routes)) return;
            foreach (var target in routes.targets)
                if (!SingleLongActorReplay || target.name == extendedActorStratum)
                    RecordPinnedOutcome(map, target.name, "unresolved", reason);
        }

        static void ResetActorTrials(CastlePlaySession session)
        {
            actorSession = session;
            Trials.Clear();
            PlannedOrigins.Clear();
            ObservedTargets.Clear();
            observedMotionTrial = -1;
            runner = null;
            ordinarySpawnWitness = null;
            ordinarySpawnProbeAt = -1;
            routeStartedMoving = false;
            trialIndex = passedTrials = failedTrials = unresolvedTrials = 0;
            lastActorFrame = -1;
        }

        static bool ProbeOrdinarySpawn()
        {
            if (ordinarySpawnProbeAt < 0)
            {
                ordinarySpawnProbeAt = EditorApplication.timeSinceStartup;
                UnityEngine.Random.InitState(Seed);
                ordinarySpawnWitness = actorSession.Bots().SpawnBot();
                if (!ordinarySpawnWitness)
                {
                    Append($"SPAWN-UNKNOWN {selected.id} {OrdinaryBotOrigin}: the ordinary population could not spawn a bot.");
                    return true;
                }
                ordinarySpawnWitness.Motor.InputSuspended = true;
                return false;
            }
            var motor = ordinarySpawnWitness ? ordinarySpawnWitness.Motor : null;
            if (motor && motor.Alive && motor.Grounded && motor.StandingSurface)
            {
                ReportSpawnReach(OrdinaryBotOrigin, motor.transform.position, motor.StandingSurface);
                if (Trials.Count > 0) return true;
            }
            else if (motor && motor.Alive && EditorApplication.timeSinceStartup - ordinarySpawnProbeAt < 8)
                return false;
            else Append($"SPAWN-UNKNOWN {selected.id} {OrdinaryBotOrigin}: genuine bot spawn did not settle on a standing support.");
            actorSession.SurvivorBots.Clear();
            ordinarySpawnWitness = null;
            return true;
        }

        static void PlanActorTrials(string originKind, RaycastHit origin, int anchor)
        {
            if (TryCurrentPin(selected.id, out _) && originKind != extendedActorOrigin) return;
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
                    if (parent.ContainsKey(next) || !InExhaustiveScope(Supports[next])) continue;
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
            if(modeReplay is ModeReplay.IslandSink or ModeReplay.DryEscape)ReportSinkSupportCandidates(origin,hops.Keys);
            int[] candidates = hops.Keys.Where(node => node != anchor &&
                Vector3.Distance(origin.point, Supports[node].feet) > ArrivalRadius * 2)
                .OrderBy(node => hops[node]).ThenBy(node => node).ToArray();
            if (candidates.Length == 0)
            {
                Append($"ACTOR UNRESOLVED {selected.id} {originKind}: no disjoint sampled destination from this spawn.");
                return;
            }
            int firstTrial = Trials.Count;
            if (LongActorReplay && originKind == extendedActorOrigin && TryCurrentPin(selected.id, out var pinned))
            {
                foreach (var target in pinned.targets)
                {
                    if (SingleLongActorReplay && target.name != extendedActorStratum) continue;
                    int destination = LocatePinnedTarget(candidates, target.feet, target.name, pinned.support, pinned.source);
                    if (destination >= 0) AddTrial(target.name, destination, target.seed, target.minimumSeconds, target.serial);
                }
            }
            else
            {
                var selectedDestinations = new HashSet<int>();
                foreach (var choice in RouteStrata)
                {
                    int destination = candidates[Mathf.RoundToInt((candidates.Length - 1) * choice.fraction)];
                    if (selectedDestinations.Add(destination)) AddTrial(choice.name, destination, Seed + Trials.Count, 9);
                }
            }
            Append($"ACTOR PLAN {selected.id} {originKind} sampledDestinations={Trials.Count - firstTrial}/{candidates.Length} waterHeight={world.WaterHeight(origin.point):F3}.");

            void AddTrial(string stratum, int destination, int seed, float minimumSeconds, int serial = 0)
            {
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
                    stratum = stratum, destination = destination, hops = hops[destination], seed = seed, serial = serial,
                    seconds = Mathf.Max(minimumSeconds, 5 + distance * 1.7f / walkSpeed),
                    sampledPath = string.Join(">", path)
                });
            }
        }

        static int LocatePinnedTarget(int[] reachable, Vector3 position, string stratum, string support, string source)
        {
            int target = reachable.Where(node => (Supports[node].feet - position).sqrMagnitude < .01f * .01f &&
                Supports[node].collider && PathOf(Supports[node].collider.transform) == support).DefaultIfEmpty(-1).First();
            // The original far target is raster node 229. Its dynamic top settled 10.4 mm between captures.
            if (target < 0 && selected.id == "mode-survival" && stratum == "far" && modeReplay == ModeReplay.RouteOnly &&
                Array.IndexOf(reachable, 229) >= 0)
            {
                var live = Supports[229];
                var delta = live.feet - position;
                if (Mathf.Abs(delta.x) < .001f && Mathf.Abs(delta.z) < .001f && Mathf.Abs(delta.y) <= .025f &&
                    live.collider && PathOf(live.collider.transform) == support &&
                    Physics.Raycast(position + Vector3.up * .05f, Vector3.down, out var hit, .1f, mask, QueryTriggerInteraction.Ignore) &&
                    hit.collider == live.collider)
                {
                    target = 229;
                    Append(FormattableString.Invariant($"SETTLED PIN node=229 original={position:F4} live={live.feet:F4} verticalDrift={delta.y:F4}m."));
                }
            }
            if (target < 0)
            {
                const string reason = "Exact endpoint missing from the current directed reachable sample.";
                Append(FormattableString.Invariant($"LONG ACTOR UNRESOLVED {selected.id}/{stratum} pinnedTarget={position:F4} support={support}: {reason}"));
                RecordPinnedOutcome(selected.id, stratum, "unresolved", reason);
            }
            else
                Append(FormattableString.Invariant($"LONG ACTOR PIN {selected.id}/{stratum} source={source} target={position:F4} node={target}"));
            return target;
        }

        static float ArrivalRadius => Mathf.Clamp(radius * 1.8f, .16f, .30f);
        static float VerticalTolerance => Mathf.Clamp(step + skin * 2, .075f, .13f);

        static bool RequiresAllActorResults => exhaustiveSelection != null || LongActorReplay || movingActorCases ||
            SessionState.GetBool(Actors + ".RailCrossings", false) || SessionState.GetBool(Actors + ".CampGapCrossings", false);

        static bool BeginActorTrials()
        {
            if (exhaustiveSelection != null) PrepareExhaustiveWindow();
            if (LongActorReplay)
            {
                bool pinned = TryCurrentPin(selected.id, out var replays);
                Trials.RemoveAll(trial => trial.originKind != extendedActorOrigin || (!pinned && trial.seconds <= ActorSimLimitSeconds) ||
                    (SingleLongActorReplay && trial.stratum != extendedActorStratum));
                Append($"LONG ACTOR PLAN {selected.id} origin={extendedActorOrigin} replayCases={Trials.Count}");
                int expected = SingleLongActorReplay ? 1 : replays?.targets.Length ?? 0;
                if (pinned && Trials.Count != expected)
                {
                    Append($"LONG ACTOR UNRESOLVED {selected.id}: missing {expected - Trials.Count}/{expected} requested pinned routes.");
                    SessionState.SetBool(Failed, true);
                }
            }
            if (Trials.Count > 0) return true;
            if (RequiresAllActorResults) SessionState.SetBool(Failed, true);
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
                var population = actorSession.Bots();
                if (trial.serial > 0)
                {
                    if (PopulationSerial?.FieldType != typeof(int) || population.Count != 0)
                    {
                        RecordActorTrial("unresolved", "Cannot reproduce the original actor spawn serial in an empty test population.");
                        return;
                    }
                    PopulationSerial.SetValue(population, trial.serial - 1);
                }
                UnityEngine.Random.InitState(trial.seed);
                if (ordinarySpawnWitness && trial.originKind == OrdinaryBotOrigin)
                {
                    runner = ordinarySpawnWitness;
                    ordinarySpawnWitness = null;
                }
                else runner = population.SpawnBot();
                if (!runner)
                {
                    RecordActorTrial("unresolved", "Real survivor population could not spawn a bot.");
                    return;
                }
                if (trial.serial > 0)
                    Append(FormattableString.Invariant($"LONG ACTOR INSTANCE {selected.id}/{trial.originKind}/{trial.stratum} reconstructedOriginalSerial={trial.serial} liveSerial={PopulationSerial.GetValue(population)} rngSeed={trial.seed} brainSeed={runner.Seed:F3}"));
                if (LongActorReplay && selected.id == "mode-walled-castle") runner.diagnostics = true;
                BeginModeReplayActor();
                runner.Motor.InputSuspended = true;
                if (trial.originKind == OrdinaryBotOrigin)
                    Append(FormattableString.Invariant($"ORDINARY ACTOR RELEASE {selected.id}/{trial.stratum} feet={runner.transform.position:F3} noTeleport=true"));
                else runner.Motor.Teleport(originFeet + Vector3.up * Mathf.Max(.035f, skin), Quaternion.identity);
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
                bool playing = modeReplay == ModeReplay.None && !recoverOrdinarySpawn ||
                    actorSession.Modes.Frame.phase == RoundPhase.Playing;
                if (!playing)
                {
                    if (wallElapsed >= 20)
                        RecordActorTrial("unresolved", "The live round did not reach Playing before the actor release window ended.");
                    return;
                }
                if (StandingAt(trial.originSupport, originFeet))
                {
                    if (SingleLongActorReplay && !string.IsNullOrEmpty(trial.sampledPath))
                    {
                        // Compare independent survey links with this motor's own clearance and support checks.
                        var from = runner.transform.position;
                        foreach (var text in trial.sampledPath.Split('>'))
                        {
                            if (!int.TryParse(text, out int id) || id < 0 || id >= Supports.Count) break;
                            var to = Supports[id].feet;
                            bool fits = CastleBotNavigation.Landing(runner.Motor, to, out _);
                            bool walks = CastleBotNavigation.Walkable(runner.Motor, from, to);
                            File.AppendAllText(ActorTrace, $"SURVEY EDGE {from:F3} -> {to:F3} node={id} motorLanding={fits} motorWalk={walks}\n");
                            from = to;
                        }
                    }
                    runner.Motor.InputSuspended = false;
                    if (movingActorCases) BeginMovingObjective(goal.pose, trial.seconds + 1);
                    else if (modeReplay != ModeReplay.DryEscape) runner.SetJourneyDestination(goalFeet, trial.seconds + 1);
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
            if (modeReplay == ModeReplay.RouteOnly && actorSession.Modes.Frame.phase != RoundPhase.Playing)
            {
                RecordActorTrial("unresolved", "The live round ended during the route-only journey.");
                SessionState.SetBool(Failed, true);
                return;
            }
            float distance = Vector3.Distance(runner.transform.position, goalFeet);
            if(modeReplay==ModeReplay.RouteOnly &&
                (!ReferenceEquals(BotObjectives.Current,modeFilter) || runner.ObjectiveId.Length!=0))
            {
                RecordActorTrial("unresolved","The route-only actor received a mode objective or lost its provider filter.");
                SessionState.SetBool(Failed,true);
                return;
            }
            ObserveModeReplay(trial, goalFeet);
            if(modeReplay is ModeReplay.IslandSink or ModeReplay.DryEscape)SampleSinkReplay(trial);
            if (modeReplay == ModeReplay.DryEscape)
            {
                if (sinkDeathRecorded || actorSession.Modes.Frame.phase != RoundPhase.Playing)
                    RecordActorTrial("fail", "The original actor died or the round ended before escape.");
                else if (longestDryHold >= 3)
                    RecordActorTrial("pass", "Original actor held dry grounded footing for three seconds after sinking.");
                else if (Time.time - routeStarted >= 90 || wallElapsed >= 240)
                    RecordActorTrial("fail", "No sustained dry footing within the escape window.");
                return;
            }
            if (LongActorReplay) ObserveLongRoute(distance);
            if (trial.checkDirectedEdge && !InDirectedCorridor(trial.origin, goal.feet, runner.transform.position, trial.witnessJumpRise))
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
                string detail = LongActorReplay ? FormattableString.Invariant($" nextGoal={runner.Goal:F3} waypoints={runner.RemainingWaypoints} plannerAge={runner.PlannerAge:F2} search={runner.LastRouteSearch} stationary={runner.StationaryReason} debug={runner.DebugState} brainSeed={runner.Seed:F3}") : "";
                if (trial.checkDirectedEdge && distance < .3f)
                {
                    var standing = runner.Motor.StandingSurface;
                    bool sameBody = standing && standing.attachedRigidbody && standing.attachedRigidbody == goal.collider.attachedRigidbody;
                    detail += $" exactCollider={standing == goal.collider} sameBody={sameBody} standingBounds={standing?.bounds} targetBounds={goal.collider.bounds} dwell={maximumExactDwell:F3}";
                }
                File.AppendAllText(ActorTrace, FormattableString.Invariant($"{traceKey} time={Time.time - routeStarted:F3} feet={runner.transform.position:F3} destination={goalFeet:F3} trip={runner.TripDestination:F3} objective={runner.ObjectiveId} closest={closestDistance:F3} grounded={runner.Motor.Grounded} support={support} intent={runner.Intent} routeChange={runner.LastRouteChange} routeFailures={runner.RouteFailures} recoveries={runner.Recoveries}{detail}\n"));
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
            hit.collider == expected && hit.normal.y >= slope && Clearance(hit);

        static bool StandingAt(Collider expected, Vector3 point)
        {
            if (!expected || !expected.enabled || !expected.gameObject.activeInHierarchy) return false;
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
                if (modeReplay != ModeReplay.DryEscape) ObservedTargets.Add(trial.destination);
            }
            else if (status == "fail")
            {
                failedTrials++;
                if (modeReplay != ModeReplay.Observe || !observedModePreemption)
                    SessionState.SetBool(Failed, true);
            }
            else
            {
                unresolvedTrials++;
                if (RequiresAllActorResults) SessionState.SetBool(Failed, true);
            }
            string support = goal.collider ? Quote(PathOf(goal.collider.transform)) : Quote("despawned");
            bool observedArrival = float.IsFinite(closestDistance) && routeStartedMoving;
            string closest = observedArrival ?
                FormattableString.Invariant($"{closestDistance:F6}") : "";
            string feet = runner ? FormattableString.Invariant($"{runner.transform.position.x:F6},{runner.transform.position.y:F6},{runner.transform.position.z:F6}") : ",,";
            string approach = observedArrival ?
                FormattableString.Invariant($"{closestFeet.x:F6},{closestFeet.y:F6},{closestFeet.z:F6},{closestGrounded},{Quote(closestSupport)},{maximumExactDwell:F6}") : ",,,,,";
            float elapsed = routeStartedMoving ? Time.time - routeStarted : 0;
            if (modeReplay == ModeReplay.DryEscape)
                File.AppendAllText(EscapeOutput, FormattableString.Invariant($"{selected.id},{trial.stratum},{trial.seed},{status},{elapsed:F3},{Quote(reason)}\n"));
            else File.AppendAllText(ActorOutput, FormattableString.Invariant($"{selected.id},{avatar.gameObject.scene.name},{MatchChoices.ModeId},{trial.seed},{trial.originKind},{trial.stratum},{trial.destination},{trial.hops},{trial.sampledPath},{support},{trial.seconds:F3},{status},{Quote(reason)},{elapsed:F3},{closest},{feet},{approach}\n"));
            if (LongActorReplay && observedArrival)
                Append(FormattableString.Invariant($"LONG ACTOR RESULT {selected.id}/{trial.originKind}/{trial.stratum} status={status} elapsed={elapsed:F3}s longestStill15cm={longestStill:F3}s longestWithout25cmCloser={longestWithoutApproach:F3}s closest={closestDistance:F3}m"));
            if (exhaustiveSelection != null) RecordExhaustiveResult(trial, status, reason);
            if (movingActorCases) RecordMovingResult(trial, status, reason);
            if (trial.originKind == extendedActorOrigin) RecordPinnedOutcome(selected.id, trial.stratum, status, reason);
            FinishModeReplayActor(trial, status);
            actorSession.SurvivorBots.Clear();
            runner = null;
            routeStartedMoving = false;
        }
    }
}
