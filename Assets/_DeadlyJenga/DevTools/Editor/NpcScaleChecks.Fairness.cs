using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcScaleChecks
    {
        const float FairnessSampleInterval = .5f;
        const float SustainedWaitSeconds = 1;
        const float LongIdleSeconds = 2;
        const BindingFlags BotFields = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly PropertyInfo EligiblePlanner = typeof(CastleBotBrain).GetProperty("PlanningPending", BotFields);
        static readonly FieldInfo LastPlannerService = typeof(CastleBotBrain).GetField("lastPlanningService", BotFields);
        static readonly FieldInfo CurrentIdle = typeof(CastleBotBrain).GetField("idleFor", BotFields);
        static readonly Dictionary<int, PendingObservation> PendingOwners = new Dictionary<int, PendingObservation>(100);
        static readonly List<FairnessObservation> FairnessSamples = new List<FairnessObservation>(64);
        static bool CanReadService => EligiblePlanner != null && LastPlannerService != null;
        static string FairnessCsv => NpcFixtureEvidence.Output(Evidence, WaveRun ? "NpcTsunamiFairness.csv" : "NpcScaleFairness.csv");
        static float fairnessNext, previousFairnessSample;
        static readonly Dictionary<int, InitialPlanObservation> InitialPlanOwners = new Dictionary<int, InitialPlanObservation>(100);
        const int WorkTraceCapacity = 24000;
        static readonly List<PlannerWork> PlannerWorkRows = new List<PlannerWork>(WorkTraceCapacity);
        static int workTraceDropped;
        static string WorkTraceCsv => NpcFixtureEvidence.Output(Evidence, "NpcPlannerWork.csv");

        struct PlannerWork
        {
            public int Frame, Owner;
            public float SimulationTime;
            public BotPlanningBudget.WorkKind Kind;
            public double BeforeMs, AfterMs;
        }

        static string InitialPlanCsv => NpcFixtureEvidence.Output(Evidence, "NpcPlanAdmissionOwners.csv");

        struct InitialPlanObservation
        {
            public int SharedCredits, OwnerCredits, FrameTime, Started, Usable, InitialFallbackDeferrals;
            public float LastSampleAt, GreatestObservedWait, LongestResolvedWait, FirstUsableAt;
        }

        struct PendingObservation
        {
            public float LastService, FirstObserved, LatestObserved;
        }

        struct FairnessObservation
        {
            public int Eligible, Waiting, Blocked, Idle, LongIdleHistory, BotId;
            public float SimTime, MostObservedWait, MostPlannerAge;
            public int DeniedPlan, DeniedFallback, GrantedPlan, BlockedAfterPlanDenial;
        }

        static void StartFairnessOutput()
        {
            if (PursuitRun)
                File.WriteAllText(InitialPlanCsv, "population,case,seed,scene,map,mode,runActorId,lastSampleSimSeconds,sharedCreditDenials,personalCreditDenials,frameTimeDenials,planStarts,startsWithGoalOrPlanner,maxObservedOpenWaitSimSeconds,maxResolvedWaitSimSeconds,firstUsableStartSimSeconds,initialFallbackWorkDeferrals\n");
            File.WriteAllText(FairnessCsv, "population,case,seed,scene,map,mode,simulationSeconds,eligiblePlannerBots,observedPendingWithoutServiceAtLeast1s,blockedWithoutEligiblePlanner,currentUnexplainedIdleAtLeast2s,lifetimeLongestIdleAtLeast2s,maxObservedPendingGapSeconds,maxPlannerAgeSeconds,longestWaitingBotRunInstanceId,botsDeniedInitialSenseInInterval,botsDeniedFallbackSenseInInterval,botsGrantedInitialSenseInInterval,blockedAfterInitialSenseDenial\n");
        }

        static void ResetFairness()
        {
            PlannerWorkRows.Clear();
            workTraceDropped = 0;
            BotPlanningBudget.WorkObserved = PursuitRun ? ObservePlannerWork : null;
            PendingOwners.Clear();
            InitialPlanOwners.Clear();
            FairnessSamples.Clear();
            previousFairnessSample = fairnessNext = Time.time;
        }

        static void ObservePlannerWork(int frame, float now, int owner, BotPlanningBudget.WorkKind kind,
            double before, double after)
        {
            if (PlannerWorkRows.Count == WorkTraceCapacity)
            {
                workTraceDropped++;
                return;
            }
            PlannerWorkRows.Add(new PlannerWork { Frame = frame, Owner = owner, SimulationTime = now,
                Kind = kind, BeforeMs = before, AfterMs = after });
        }

        static void SampleFairness(IReadOnlyList<CastleBotBrain> bots)
        {
            float now = Time.time;
            if (now < fairnessNext) return;
            fairnessNext = now + FairnessSampleInterval;
            var observation = new FairnessObservation
            {
                SimTime = now, Eligible = CanReadService ? 0 : -1, Waiting = CanReadService ? 0 : -1,
                Blocked = CanReadService ? 0 : -1, Idle = CurrentIdle != null ? 0 : -1,
                MostObservedWait = CanReadService ? 0 : -1
            };
            for (int i = 0; i < bots.Count; i++)
            {
                var bot = bots[i];
                if (!bot || !bot.Motor || !bot.Motor.Alive) continue;
                // These actors requested work before a journey planner existed, or requested local fallback.
                bool denied = bot.LastPlanSenseDenied > previousFairnessSample;
                if (denied) observation.DeniedPlan++;
                if (bot.LastFallbackSenseDenied > previousFairnessSample) observation.DeniedFallback++;
                if (bot.LastPlanSenseGranted > previousFairnessSample) observation.GrantedPlan++;
                if (denied && bot.LastPlanSenseDenied > bot.LastPlanSenseGranted &&
                    bot.MovementState == BotMovementState.Blocked) observation.BlockedAfterPlanDenial++;
                int id = bot.GetInstanceID();
                if (PursuitRun) ObserveInitialPlan(bot, id, now);
                observation.MostPlannerAge = Mathf.Max(observation.MostPlannerAge, bot.PlannerAge);
                if (bot.LongestIdle >= LongIdleSeconds) observation.LongIdleHistory++;
                if (CurrentIdle != null && (float)CurrentIdle.GetValue(bot) >= LongIdleSeconds) observation.Idle++;
                if (!CanReadService) continue;
                if (!(bool)EligiblePlanner.GetValue(bot))
                {
                    PendingOwners.Remove(id);
                    if (bot.MovementState == BotMovementState.Blocked) observation.Blocked++;
                    continue;
                }
                observation.Eligible++;
                float lastService = (float)LastPlannerService.GetValue(bot);
                if (!PendingOwners.TryGetValue(id, out var pending) || pending.LastService != lastService ||
                    now - pending.LatestObserved > FairnessSampleInterval * 1.75f)
                {
                    pending = new PendingObservation { FirstObserved = now, LastService = lastService };
                }
                pending.LatestObserved = now;
                PendingOwners[id] = pending;
                float wait = Mathf.Min(now - pending.FirstObserved, bot.PlannerAge);
                if (wait >= SustainedWaitSeconds) observation.Waiting++;
                if (wait > observation.MostObservedWait)
                {
                    observation.MostObservedWait = wait;
                    observation.BotId = id;
                }
            }
            previousFairnessSample=now;
            FairnessSamples.Add(observation);
        }

        static void ObserveInitialPlan(CastleBotBrain bot, int id, float now)
        {
            InitialPlanOwners.TryGetValue(id, out var row);
            row.SharedCredits = bot.InitialSharedCreditDenials;
            row.OwnerCredits = bot.InitialOwnerCreditDenials;
            row.FrameTime = bot.InitialFrameTimeDenials;
            row.Started = bot.InitialPlanStarts;
            row.Usable = bot.InitialUsablePlanStarts;
            row.FirstUsableAt = bot.FirstUsableInitialPlanAt;
            row.InitialFallbackDeferrals = bot.InitialFallbackWorkDeferrals;
            row.LongestResolvedWait = bot.LongestResolvedInitialWait;
            if (bot.FirstDeniedInitialPlan >= 0 && bot.Motor.Grounded && !bot.Motor.InputSuspended &&
                bot.MovementState == BotMovementState.Blocked && bot.StationaryReason == "No usable local route")
                row.GreatestObservedWait = Mathf.Max(row.GreatestObservedWait, now - bot.FirstDeniedInitialPlan);
            row.LastSampleAt = now;
            InitialPlanOwners[id] = row;
        }

        static void SaveFairness(int population, string scenario)
        {
            if (PursuitRun)
            {
                BotPlanningBudget.WorkObserved = null;
                using (var work = File.CreateText(WorkTraceCsv))
                {
                    work.WriteLine("population,case,seed,scene,map,mode,frame,simulationSeconds,runActorId,kind,beforeMs,afterMs,frameLimitMs");
                    foreach (var row in PlannerWorkRows)
                        work.WriteLine(FormattableString.Invariant($"{population},{scenario},{row.Frame},{row.SimulationTime:F3},{row.Owner},{row.Kind},{row.BeforeMs:F5},{row.AfterMs:F5},{BotPlanningBudget.MaximumMillisecondsPerFrame:F3}"));
                }
                File.AppendAllText(Report, $"Planner work trace records={PlannerWorkRows.Count} dropped={workTraceDropped}.\n");
                using var admission = File.AppendText(InitialPlanCsv);
                foreach (var actor in InitialPlanOwners)
                {
                    var row = actor.Value;
                    admission.WriteLine(FormattableString.Invariant($"{population},{scenario},{actor.Key},{row.LastSampleAt:F3},{row.SharedCredits},{row.OwnerCredits},{row.FrameTime},{row.Started},{row.Usable},{row.GreatestObservedWait:F3},{row.LongestResolvedWait:F3},{row.FirstUsableAt:F3},{row.InitialFallbackDeferrals}"));
                }
            }
            using var writer = File.AppendText(FairnessCsv);
            foreach (var observation in FairnessSamples)
                writer.WriteLine(FormattableString.Invariant($"{population},{scenario},{observation.SimTime:F3},{observation.Eligible},{observation.Waiting},{observation.Blocked},{observation.Idle},{observation.LongIdleHistory},{observation.MostObservedWait:F3},{observation.MostPlannerAge:F3},{observation.BotId},{observation.DeniedPlan},{observation.DeniedFallback},{observation.GrantedPlan},{observation.BlockedAfterPlanDenial}"));
            if (FairnessSamples.Count == 0)
            {
                File.AppendAllText(Report, "Planner fairness unavailable: no steady simulation observation.\n");
                return;
            }
            File.AppendAllText(Report, FormattableString.Invariant($"Sensing per interval: max bots denied initial plan={FairnessSamples.Max(row=>row.DeniedPlan)}, denied local fallback={FairnessSamples.Max(row=>row.DeniedFallback)}, granted initial plan={FairnessSamples.Max(row=>row.GrantedPlan)}, sampled blocked after latest initial plan denial={FairnessSamples.Max(row=>row.BlockedAfterPlanDenial)}.\n"));
            File.AppendAllText(Report, FormattableString.Invariant($"Planner fairness observations={FairnessSamples.Count} maxEligible={FairnessSamples.Max(row => row.Eligible)} maxPendingWithoutService1s={FairnessSamples.Max(row => row.Waiting)} maxObservedPendingGapSeconds={FairnessSamples.Max(row => row.MostObservedWait):F3} maxPlannerAgeSeconds={FairnessSamples.Max(row => row.MostPlannerAge):F3} maxBlockedWithoutEligiblePlanner={FairnessSamples.Max(row => row.Blocked)} maxIdle2s={FairnessSamples.Max(row => row.Idle)} botsWithLifetimeIdle2s={FairnessSamples.Max(row => row.LongIdleHistory)}\n"));
        }
    }
}
