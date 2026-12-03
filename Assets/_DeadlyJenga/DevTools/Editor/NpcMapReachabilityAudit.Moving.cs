using System;
using System.Collections.Generic;
using System.IO;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcMapReachabilityAudit
    {
        static string MotionOutput => NpcFixtureEvidence.Output(Evidence, "NpcMapMovingSupports.csv");
        static MovingSupportObjective movingObjective;
        static Vector3 liveStart, liveGoal;
        static string startState, goalState;
        static float startDisplacement, goalDisplacement;
        static int observedMotionTrial = -1;

        public static void RunDeckShipMovingRoutesBatch() => RunMovingSupportRoutes("deck-ship");
        public static void RunDeckShipXlMovingRoutesBatch() => RunMovingSupportRoutes("deck-ship-xl");
        public static void RunDeckShipXlPlusMovingRoutesBatch() => RunMovingSupportRoutes("deck-ship-xlplus");
        public static void RunDeckShipXxlMovingRoutesBatch() => RunMovingSupportRoutes("deck-ship-xxl");

        static void RunMovingSupportRoutes(string map) => Begin(new[] { map }, true, movingActors: true);

        // A moving member can have its collider on a shared survivor collision body.
        static Rigidbody SupportBody(Collider collider) =>
            Climbables.TryGet(collider, out var owner) ? owner.Body : collider.attachedRigidbody;

        readonly struct SupportPose
        {
            readonly Collider collider;
            readonly Rigidbody body;
            readonly bool hasBody;
            readonly Vector3 local;
            public readonly Vector3 sampled;

            public SupportPose(Collider collider, Vector3 point)
            {
                this.collider = collider;
                body = SupportBody(collider);
                hasBody = body;
                sampled = point;
                local = hasBody ? Quaternion.Inverse(body.rotation) * (point - body.position)
                    : collider.transform.InverseTransformPoint(point);
            }

            public bool TryPoint(out Vector3 point, out string state)
            {
                point = sampled;
                if (!collider) { state = "removed"; return false; }
                if (!collider.enabled || !collider.gameObject.activeInHierarchy)
                {
                    state = "disabled";
                    return false;
                }
                if ((hasBody && !body) || SupportBody(collider) != body)
                {
                    state = "body-replaced";
                    return false;
                }
                point = hasBody ? body.position + body.rotation * local : collider.transform.TransformPoint(local);
                state = Vector3.Distance(point, sampled) > VerticalTolerance ? "relocated" : "stationary";
                return true;
            }
        }

        sealed class MovingSupportObjective : IBotObjectives
        {
            public IBotObjectives previous;
            public GameObject actor;
            public SupportPose pose;
            public float expires;

            public void Collect(GameObject owner, List<BotObjective> results)
            {
                if (owner != actor)
                {
                    previous?.Collect(owner, results);
                    return;
                }
                if (pose.TryPoint(out var target, out _))
                    results.Add(new BotObjective { id = "validation:live-support", kind = BotObjectiveKind.Travel,
                        position = target, radius = ArrivalRadius, priority = 10, expiresAt = expires });
            }
        }

        static void StartMovingActorOutput()
        {
            File.WriteAllText(MotionOutput, "map,scene,mode,seed,spawnKind,stratum,destinationNode,status,originState,goalState,maximumOriginDisplacement,maximumGoalDisplacement,liveGoalX,liveGoalY,liveGoalZ,reason\n");
            Append("MOVING ACTOR REPLAY follows support-local endpoints in the live collision body frame. The reported fixed-world graph is a sampled snapshot.");
        }

        static void BeginMovingObjective(SupportPose pose, float seconds)
        {
            movingObjective = new MovingSupportObjective { previous = BotObjectives.Current, actor = runner.gameObject,
                pose = pose, expires = Time.time + seconds };
            BotObjectives.Current = movingObjective;
        }

        static void RestoreMovingObjective()
        {
            if (movingObjective != null && ReferenceEquals(BotObjectives.Current, movingObjective))
                BotObjectives.Current = movingObjective.previous;
            movingObjective = null;
        }

        static bool UpdateMovingSupports(ActorTrial trial, Support goal, out string failure)
        {
            if (observedMotionTrial != trialIndex)
            {
                observedMotionTrial = trialIndex;
                startDisplacement = goalDisplacement = 0;
            }
            bool startAvailable = trial.originPose.TryPoint(out liveStart, out startState);
            bool goalAvailable = goal.pose.TryPoint(out liveGoal, out goalState);
            if (startAvailable) startDisplacement = Mathf.Max(startDisplacement, Vector3.Distance(liveStart, trial.origin));
            if (goalAvailable) goalDisplacement = Mathf.Max(goalDisplacement, Vector3.Distance(liveGoal, goal.feet));
            if (startAvailable && startDisplacement > VerticalTolerance) startState = "relocated";
            if (goalAvailable && goalDisplacement > VerticalTolerance) goalState = "relocated";
            if (!goalAvailable) failure = $"Sampled destination support became {goalState}.";
            else if (!startAvailable && (!routeStartedMoving || trial.checkDirectedEdge)) failure = $"Sampled origin support became {startState}.";
            else if (movingObjective != null && !ReferenceEquals(BotObjectives.Current, movingObjective))
                failure = "Mode replaced the moving-support diagnostic objective.";
            else failure = null;
            return failure == null;
        }

        static void RecordMovingResult(ActorTrial trial, string status, string reason)
        {
            bool observed = observedMotionTrial == trialIndex - 1;
            string motion = observed ? FormattableString.Invariant(
                $"{startState},{goalState},{startDisplacement:F6},{goalDisplacement:F6},{liveGoal.x:F6},{liveGoal.y:F6},{liveGoal.z:F6}") : ",,,,,,";
            File.AppendAllText(MotionOutput, FormattableString.Invariant(
                $"{selected.id},{avatar.gameObject.scene.name},{MatchChoices.ModeId},{trial.seed},{trial.originKind},{trial.stratum},{trial.destination},{status},{motion},{Quote(reason)}\n"));
            RestoreMovingObjective();
        }
    }
}
