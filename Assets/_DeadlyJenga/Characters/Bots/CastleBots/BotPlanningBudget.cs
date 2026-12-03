using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace DeadlyJenga.CastleBots
{
    // Simulation-time credits preserve each bot's share across rendering rates.
    public static class BotPlanningBudget
    {
        public static int MaximumEdgesPerFrame = 160, MaximumSensingPerFrame = 24;
        public static float EdgesPerSecond = 2400, SensesPerSecond = 300;
        public static double MaximumMillisecondsPerFrame = Application.isMobilePlatform?2:4;
        public static int EdgesUsed { get; private set; }
        public static int SensingUsed { get; private set; }
        internal static bool FrameTimeExhausted => watch.Elapsed.TotalMilliseconds >= MaximumMillisecondsPerFrame;
        [System.Flags]
        internal enum SenseDenial { None = 0, SharedCredits = 1, OwnerCredits = 2, FrameTime = 4 }
        sealed class Account { public float edgeTime, senseTime, edges = 4, senses = 1; }
        static readonly Dictionary<int, Account> owners = new Dictionary<int, Account>();
        static readonly Stopwatch watch = new Stopwatch();
        static int frame = -1, workDepth;
        static float remainingEdges, remainingSenses;
        public enum WorkKind { Unknown, InitialPlan, SearchAdvance, LocalFallback, Hazard, StaticGeometry }
#if UNITY_EDITOR
        public static System.Action<int, float, int, WorkKind, double, double> WorkObserved;
        static int observedOwner;
        static WorkKind observedKind;
        static long workStarted;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            owners.Clear(); frame = -1; remainingEdges = 40; remainingSenses = 8;
            EdgesUsed = SensingUsed = 0; workDepth = 0; watch.Reset();
        }
        static void BeginFrame()
        {
            if (frame != Time.frameCount)
            {
                frame = Time.frameCount; EdgesUsed = SensingUsed = 0;
                bool running=watch.IsRunning; watch.Reset(); if(running)watch.Start();
                float dt = Mathf.Min(.1f, Time.deltaTime);
                remainingEdges = Mathf.Min(MaximumEdgesPerFrame, remainingEdges + dt * EdgesPerSecond);
                remainingSenses = Mathf.Min(MaximumSensingPerFrame, remainingSenses + dt * SensesPerSecond);
            }
        }
        static Account Begin(int owner)
        {
            BeginFrame();
            if (!owners.TryGetValue(owner, out var account))
            {
                account = new Account { edgeTime = Time.time, senseTime = Time.time };
                owners.Add(owner, account);
            }
            return account;
        }

        internal static void RemoveOwner(int owner) => owners.Remove(owner);

        public static bool TryEdge(int owner = 0, int population = 1)
        {
            var account = Begin(owner);
            float now = Time.time;
            account.edges = Mathf.Min(64, account.edges + Mathf.Clamp01(now - account.edgeTime)
                * EdgesPerSecond / Mathf.Max(1, population));
            account.edgeTime = now;
            if (remainingEdges < 1 || account.edges < 1 || FrameTimeExhausted)
                return false;
            remainingEdges--; account.edges--; EdgesUsed++;
            return true;
        }

        public static bool TrySense() => TrySense(0, 1);
        public static bool TrySense(int owner, int population) => TrySense(owner, population, out _);

        internal static bool TrySense(int owner, int population, out SenseDenial denial)
        {
            var account = Begin(owner);
            float now = Time.time;
            account.senses = Mathf.Min(3, account.senses + Mathf.Clamp01(now - account.senseTime)
                * SensesPerSecond / Mathf.Max(1, population));
            account.senseTime = now;
            denial = SenseDenial.None;
            if (remainingSenses < 1) denial |= SenseDenial.SharedCredits;
            if (account.senses < 1) denial |= SenseDenial.OwnerCredits;
            if (FrameTimeExhausted) denial |= SenseDenial.FrameTime;
            if (denial != SenseDenial.None) return false;
            remainingSenses--; account.senses--; SensingUsed++;
            return true;
        }
        public static void BeginWork() => BeginWork(0, WorkKind.Unknown);

        internal static void BeginWork(int owner, WorkKind kind)
        {
            BeginFrame();
            if (workDepth++ != 0) return;
#if UNITY_EDITOR
            if (WorkObserved != null)
            {
                observedOwner = owner;
                observedKind = kind;
                workStarted = watch.ElapsedTicks;
            }
#endif
            watch.Start();
        }

        public static void EndWork()
        {
            if (workDepth <= 0 || --workDepth != 0) return;
            watch.Stop();
#if UNITY_EDITOR
            if (WorkObserved != null)
            {
                const double secondsPerMillisecond = .001;
                double millisecondsPerTick = 1 / (Stopwatch.Frequency * secondsPerMillisecond);
                WorkObserved(frame, Time.time, observedOwner, observedKind,
                    workStarted * millisecondsPerTick, watch.ElapsedTicks * millisecondsPerTick);
            }
#endif
        }
    }
}
