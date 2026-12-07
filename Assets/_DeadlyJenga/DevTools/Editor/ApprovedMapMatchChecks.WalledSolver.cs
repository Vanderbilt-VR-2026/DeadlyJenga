using System.Collections;
using System.Collections.Generic;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        static IEnumerator MeasureWalledRubbleSolver(CastlePlaySession session, string mapId,
            IWorldQuery world, Camera camera)
        {
            if (!Check(mapId == "mode-walled-castle" && camera && CountJoints(world) == 0,
                "solver contrast is limited to the live, unjointed Castle and a known local camera"))
                yield break;

            var probe = new GameObject("Castle rubble solver contrast").AddComponent<WalledRubbleSolverProbe>();
            probe.Initialize(world.Blocks, camera.transform);
            try
            {
                yield return MeasureMixedDisasterPerf(session, mapId, MapDisasterTier.Low);
                Note($"WALLED SOLVER sampled peak={probe.PeakRelaxed} of {world.Blocks.Count}, " +
                    $"queries={probe.SampleCount}, meanQueryMs={probe.MeanSampleMilliseconds:F3}");
                Check(probe.PeakRelaxed > 0, "contrast exercised the lower solver tier");
            }
            finally
            {
                probe.Restore();
                Object.Destroy(probe.gameObject);
            }
        }
    }

    // Test-only contrast for already fallen bodies away from the local survivor.
    public sealed class WalledRubbleSolverProbe : MonoBehaviour
    {
        struct Entry
        {
            public Rigidbody Body;
            public float StartHeight;
            public int PositionIterations, VelocityIterations;
            public bool Relaxed;
        }

        Entry[] entries;
        Transform view;
        float nextSample;
        double sampleMilliseconds;
        public int PeakRelaxed { get; private set; }
        public int SampleCount { get; private set; }
        public double MeanSampleMilliseconds => SampleCount == 0 ? 0 : sampleMilliseconds / SampleCount;

        public void Initialize(IReadOnlyList<Rigidbody> blocks, Transform survivorView)
        {
            view = survivorView;
            entries = new Entry[blocks.Count];
            for (int i = 0; i < blocks.Count; i++)
            {
                var body = blocks[i];
                if (!body) continue;
                entries[i] = new Entry
                {
                    Body = body, StartHeight = body.position.y,
                    PositionIterations = body.solverIterations,
                    VelocityIterations = body.solverVelocityIterations
                };
            }
        }

        void LateUpdate()
        {
            if (entries == null || !view || Time.fixedTime < nextSample) return;
            nextSample = Time.fixedTime + .12f;
            double start = Time.realtimeSinceStartupAsDouble;
            int relaxed = 0;
            Vector3 origin = view.position;
            for (int i = 0; i < entries.Length; i++)
            {
                ref var entry = ref entries[i];
                var body = entry.Body;
                if (!body) continue;
                bool useReduced = false;
                if (entry.PositionIterations > 8 && body.gameObject.activeInHierarchy &&
                    !body.isKinematic && !body.IsSleeping())
                {
                    Vector3 position = body.position;
                    float distance = entry.Relaxed ? 12f : 16f;
                    useReduced = position.y <= entry.StartHeight - 3f &&
                        (origin - position).sqrMagnitude >= distance * distance;
                }
                if (entry.Relaxed != useReduced) SetReduced(ref entry, useReduced);
                if (entry.Relaxed) relaxed++;
            }
            PeakRelaxed = Mathf.Max(PeakRelaxed, relaxed);
            sampleMilliseconds += (Time.realtimeSinceStartupAsDouble - start) * 1000;
            SampleCount++;
        }

        static void SetReduced(ref Entry entry, bool reduced)
        {
            entry.Body.solverIterations = reduced ? 8 : entry.PositionIterations;
            entry.Body.solverVelocityIterations = reduced
                ? Mathf.Min(2, entry.VelocityIterations) : entry.VelocityIterations;
            entry.Relaxed = reduced;
        }

        public void Restore()
        {
            if (entries == null) return;
            for (int i = 0; i < entries.Length; i++)
                if (entries[i].Relaxed && entries[i].Body) SetReduced(ref entries[i], false);
            entries = null;
        }

        void OnDisable() => Restore();
    }
}
