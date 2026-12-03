using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcMapReachabilityAudit
    {
        static readonly FieldInfo LiveSimulation=typeof(MatchModeRuntime).GetField("simulation",
            BindingFlags.Instance|BindingFlags.NonPublic);
        static readonly EventInfo DeathRecorded=typeof(ModeSimulation).GetEvent("DeathRecorded",
            BindingFlags.Instance|BindingFlags.NonPublic);
        static readonly Action<string,string,MatchSoundCue?> SinkDeathListener=RecordSinkAuthorityDeath;
        static ModeSimulation observedSinkSimulation;
        static IModeActor sinkActor;
        static MatchSoundCue? sinkDeathCause;
        static bool sinkDeathRecorded;
        static float nextSinkTrace,maximumSinkProgress;
        static float firstSinkTime, firstDryTime, drySince, longestDryHold;
        static string EscapeOutput => NpcFixtureEvidence.Output(Evidence, "NpcIslandEscapeResults.csv");

        public static void RunPrismaticDryEscapeBatch() => RunPrismaticDryEscape("");
        public static void RunPrismaticSoutheastDryEscapeBatch() => RunPrismaticDryEscape("southeast");
        public static void RunPrismaticEastDryEscapeBatch() => RunPrismaticDryEscape("east");
        static void RunPrismaticDryEscape(string stratum)
        {
            Begin(new[] {"mode-prismatic-citadel"}, true, extendedOrigin: FoundationOrigin, extendedStratum: stratum, modePolicy: ModeReplay.DryEscape);
            File.WriteAllText(EscapeOutput, "map,case,seed,status,elapsedSeconds,reason\n");
        }

        static string SinkOutput => NpcFixtureEvidence.Output(Evidence,"NpcMapIslandSink.csv");

        public static void RunPowerupIslandSinkBatch() => Begin(new[] {"mode-powerup-test"},true,
            extendedOrigin:"registered-safe-spawn",modePolicy:ModeReplay.IslandSink);

        public static void RunNinjaTempleMarshSurvivalBatch() => Begin(new[] { "mode-ninja-temple" }, true,
            extendedOrigin: "actual-local-foot-position", extendedStratum: "near", modePolicy: ModeReplay.IslandSink);

        static void StartSinkReplayOutput()
        {
            File.WriteAllText(SinkOutput,
                "map,case,actorSeed,frame,simSeconds,phase,islandRule,graceSeconds,moveScale,walkSpeed,canJump,canClimb,canVault,sinking,sinkProgress,grounded,solidBody,support,feetX,feetY,feetZ,viewY,waterY,intent,objective,tripX,tripY,tripZ,authorityCause,gripRemaining,climbing,vaulting\n");
        }

        static void BeginSinkReplayActor()
        {
            sinkActor=runner.GetComponent<IModeActor>();
            observedSinkSimulation=LiveSimulation?.GetValue(actorSession.Modes) as ModeSimulation;
            if(sinkActor==null || observedSinkSimulation==null || DeathRecorded?.GetAddMethod(true)==null)
                throw new InvalidOperationException("The fixture could not observe the authority's exact death cause.");
            DeathRecorded.GetAddMethod(true).Invoke(observedSinkSimulation,new object[] {SinkDeathListener});
            sinkDeathRecorded=false;
            sinkDeathCause=null;
            maximumSinkProgress=0;
            firstSinkTime = firstDryTime = drySince = -1;
            longestDryHold = 0;
            nextSinkTrace=float.NegativeInfinity;
            Append(FormattableString.Invariant(
                $"ISLAND SINK ORIGINS map={selected.id} authoredSafeSpawn={world.SafeSpawnPoint():F3} ordinaryBotSpawn={runner.transform.position:F3} actualLocalFeet={avatar.transform.position:F3}. Trial origin={Trials[trialIndex].originKind} at {Trials[trialIndex].origin:F3}."));
        }

        static void RecordSinkAuthorityDeath(string actorId,string killerId,MatchSoundCue? cause)
        {
            if(sinkActor==null || actorId!=sinkActor.ActorId)return;
            sinkDeathRecorded=true;
            sinkDeathCause=cause;
            Append(FormattableString.Invariant(
                $"ISLAND SINK AUTHORITY frame={Time.frameCount} actor={actorId} cause={cause?.ToString()??"no-cause"} killer={killerId??"none"}"));
            if(routeStartedMoving)WriteSinkObservation(Trials[trialIndex]);
        }

        static void SampleSinkReplay(ActorTrial trial)
        {
            var player=actorSession.Modes.Frame.players.FirstOrDefault(row=>row.id==sinkActor.ActorId);
            maximumSinkProgress=Mathf.Max(maximumSinkProgress,player?.sinkProgress??0);
            if (player?.sinking == true && firstSinkTime < 0) firstSinkTime = Time.time;
            bool dry = firstSinkTime >= 0 && player?.alive == true && !player.sinking &&
                runner.Motor.Grounded && runner.Motor.StandingBody;
            if (dry)
            {
                if (firstDryTime < 0) firstDryTime = Time.time;
                if (drySince < 0) drySince = Time.time;
                longestDryHold = Mathf.Max(longestDryHold, Time.time - drySince);
            }
            else drySince = -1;
            if(Time.time<nextSinkTrace)return;
            nextSinkTrace=Time.time+.25f;
            WriteSinkObservation(trial);
        }

        static void WriteSinkObservation(ActorTrial trial)
        {
            var player=actorSession.Modes.Frame.players.FirstOrDefault(row=>row.id==sinkActor.ActorId);
            var rules=actorSession.Modes.RulesFor(runner.gameObject);
            var feet=runner.transform.position;
            var trip=runner.TripDestination;
            var view=sinkActor.ViewPose.position;
            string support=runner.Motor.StandingSurface?PathOf(runner.Motor.StandingSurface.transform):"none";
            string body=runner.Motor.StandingBody?runner.Motor.StandingBody.name:"none";
            string cause=sinkDeathRecorded?sinkDeathCause?.ToString()??"no-cause":"";
            File.AppendAllText(SinkOutput,FormattableString.Invariant(
                $"{selected.id},{trial.stratum},{trial.seed},{Time.frameCount},{Time.time-routeStarted:F3},{actorSession.Modes.Frame.phase},{rules.island},{rules.sinkGraceSeconds:F3},{rules.moveScale:F3},{runner.Motor.EffectiveWalkSpeed:F3},{rules.canJump},{rules.canClimb},{rules.canVault},{player?.sinking??false},{player?.sinkProgress??0:F5},{runner.Motor.Grounded},{Quote(body)},{Quote(support)},{feet.x:F4},{feet.y:F4},{feet.z:F4},{view.y:F4},{world.WaterHeight(view):F4},{Quote(runner.Intent)},{Quote(runner.ObjectiveId)},{trip.x:F4},{trip.y:F4},{trip.z:F4},{cause},{runner.Motor.GripRemaining:F3},{runner.Motor.Climbing},{runner.Motor.Vaulting}\n"));
        }

        static void FinishSinkReplayActor(ActorTrial trial,string routeStatus)
        {
            if (observedSinkSimulation == null)
            {
                Append($"ISLAND SINK RESULT {selected.id}/{trial.stratum} rawRoute={routeStatus} actor observation did not start.");
                return;
            }
            if(runner && routeStartedMoving && !sinkDeathRecorded)WriteSinkObservation(trial);
            Append(FormattableString.Invariant(
                $"ISLAND SINK RESULT {selected.id}/{trial.stratum} rawRoute={routeStatus} maxObservedSink={maximumSinkProgress:F5} authorityObserved={sinkDeathRecorded} cause={sinkDeathCause?.ToString()??"none"}"));
            if (firstSinkTime >= 0)
                Append(FormattableString.Invariant($"ISLAND SINK FOOTING {selected.id}/{trial.stratum} firstDryAfterSinkSeconds={(firstDryTime < 0 ? -1 : firstDryTime - firstSinkTime):F3} longestContinuousDrySeconds={longestDryHold:F3}"));
            var director = actorSession.Modes.ObjectiveDirector;
            if (sinkActor != null && director != null)
                foreach (var entry in director.History)
                    if (entry.actor == sinkActor.ActorId)
                        Append(FormattableString.Invariant($"ISLAND OBJECTIVE sim={entry.time:F3} id={entry.objective} assignment={entry.assignment} outcome={entry.outcome} reason={entry.reason}"));
            RestoreSinkReplay();
        }

        static void RestoreSinkReplay()
        {
            if(observedSinkSimulation!=null)
                DeathRecorded?.GetRemoveMethod(true)?.Invoke(observedSinkSimulation,new object[] {SinkDeathListener});
            observedSinkSimulation=null;
            sinkActor=null;
        }

        static void ReportSinkSupportCandidates(RaycastHit origin,IEnumerable<int> reachable)
        {
            int walkSupport=reachable.Where(index=>SupportBody(Supports[index].collider))
                .OrderBy(index=>(Supports[index].feet-origin.point).sqrMagnitude).DefaultIfEmpty(-1).First();
            if(walkSupport>=0)
                Append(FormattableString.Invariant(
                    $"ISLAND SINK WALK REFUGE sample={walkSupport} pos={Supports[walkSupport].feet:F3} support={PathOf(Supports[walkSupport].collider.transform)}"));
            else Append("ISLAND SINK WALK REFUGE no body-backed destination in the independently sampled directed walk component. Unsampled movement is unresolved.");
            float closestDistance = float.PositiveInfinity;
            Vector3 closestSurface = default;
            Collider closestCollider = null;
            foreach(var body in world.Blocks.Where(body=>body))
                foreach(var collider in body.GetComponentsInChildren<Collider>())
                {
                    if(!collider.enabled || collider.isTrigger || SupportBody(collider)!=body)continue;
                    var nearest=collider.bounds.ClosestPoint(origin.point);
                    float horizontal=Vector3.ProjectOnPlane(nearest-origin.point,Vector3.up).magnitude;
                    bool canGrip=Climbables.TryGet(collider,out var owner) && owner.CanClimb;
                    if (canGrip && (collider is BoxCollider || collider is SphereCollider ||
                        collider is CapsuleCollider || collider is MeshCollider { convex: true }) &&
                        collider.bounds.SqrDistance(origin.point) < closestDistance * closestDistance)
                    {
                        var surface = collider.ClosestPoint(origin.point);
                        float distance = Vector3.Distance(origin.point, surface);
                        if (distance < closestDistance)
                        {
                            closestDistance = distance;
                            closestSurface = surface;
                            closestCollider = collider;
                        }
                    }
                    Append(FormattableString.Invariant(
                        $"ISLAND SINK BODY BOUNDS support={PathOf(collider.transform)} horizontalLowerBound={horizontal:F3}m boundsTop={collider.bounds.max.y:F3}m authoredClimbable={canGrip}; bounds do not establish a landing or grip."));
                }
            if (closestCollider)
                Append(FormattableString.Invariant($"ISLAND SINK NEAREST CLIMBABLE SURFACE support={PathOf(closestCollider.transform)} point={closestSurface:F3} distanceFromFeet={closestDistance:F3}m; sampled primitive and convex colliders only, grip and escape unverified."));
        }
    }
}
