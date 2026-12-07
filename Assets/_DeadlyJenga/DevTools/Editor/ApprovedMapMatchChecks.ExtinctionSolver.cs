using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        const string ExtinctionSolverBaseline = "mixed-extinction-solver-baseline";
        const string ExtinctionSolverDetached = "mixed-extinction-solver-detached";
        public static void RunMixedExtinctionSolverBaseline() => Start("fossil-basin::" + ExtinctionSolverBaseline);
        public static void RunMixedExtinctionSolverDetached() => Start("fossil-basin::" + ExtinctionSolverDetached);

        static IEnumerator MeasureExtinctionSolverContrast(CastlePlaySession session, string mapId, bool lower)
        {
            if (!Check(Services.World is FossilBasinMap, "detached solver trial entered Extinction Event")) yield break;
            var map = (FossilBasinMap)Services.World;
            var driver = new GameObject("Extinction solver comparison");
            var trial = driver.AddComponent<ExtinctionDetachedSolverTrial>();
            trial.Begin(map, lower);
            string preset = lower ? "detached-12x4" : "stock-24x8";
            Note($"EXTINCTION SOLVER {preset} before {trial.Describe()} fixedDelta={Time.fixedDeltaTime:F3}");
            Check(trial.BraceCount > 0 && trial.BridgeBearingCount == 6, "stock tail brace tier and both three-point bridge bearings are present");
            var camera = Services.Session.ActiveCamera;
            if (camera) CaptureExtinctionSolverView(map, camera, preset + "-stand");
            try
            {
                yield return MeasureMixedDisasterPerf(session, mapId, MapDisasterTier.Low);
                Check(trial.BraceTierIntact, "the sampled 64-iteration tail braces retain their authored solver tier");
                Check(!lower || trial.Applied > 0, "the treatment actually exercised the reduced solver tier");
                Note($"EXTINCTION SOLVER {preset} after {trial.Describe()}");
                if (camera) CaptureExtinctionSolverView(map, camera, preset + "-aftermath");
            }
            finally
            {
                trial.Restore();
                Object.Destroy(driver);
            }
        }

        static void CaptureExtinctionSolverView(FossilBasinMap map, Camera source, string name)
        {
            var capture = new GameObject("Extinction west review camera");
            try
            {
                var camera = capture.AddComponent<Camera>();
                camera.CopyFrom(source);
                camera.enabled = false;
                camera.fieldOfView = 56;
                var eye = map.transform.TransformPoint(new Vector3(-28, 22, -26));
                var look = map.transform.TransformPoint(new Vector3(-44, 10, 4));
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                string file = ProjectPath.Report("ExtinctionSolver-" + name + ".png");
                MapLiveCapture.RenderNow(camera, 1280, 720, file);
                Note($"CAPTURE FILE {Path.GetFullPath(file)}");
            }
            finally { Object.Destroy(capture); }
        }
    }

    public sealed class ExtinctionDetachedSolverTrial : MonoBehaviour
    {
        const int StockPosition = 24, StockVelocity = 8, TrialPosition = 12, TrialVelocity = 4;
        const float DisplacedSquared = .36f;
        const string SkullBridge = "Link bridge T rex switchback to brontosaurus skull";
        const string TideCauseway = "Link causeway tide landing to brontosaurus";
        static readonly ProfilerMarker SampleMarker = new("DJ.Fossil.SolverTrial");
        readonly List<(Rigidbody body, Vector3 initial)> candidates = new();
        readonly List<(Rigidbody body, Vector3 initial)> west = new();
        readonly List<(FixedJoint joint, Rigidbody owner)> joints = new();
        readonly List<Rigidbody> braces = new();
        readonly HashSet<Rigidbody> attached = new(), treated = new(), everTreated = new();
        FossilBasinMap map;
        bool lower;
        float nextSample;
        float peakWestSpeed, peakWestAngularSpeed;
        int peakEligible, peakTreated;

        public int BraceCount => braces.Count;
        public bool BraceTierIntact => braces.All(body => body && body.solverIterations == 64);
        public int Applied => everTreated.Count;
        public int BridgeBearingCount => BridgeBearing(SkullBridge, new Vector3(-30.8f, 18.55f, 7.25f), new Vector3(-32.45f, 18.55f, 7.25f)) +
            BridgeBearing(TideCauseway, new Vector3(-25.9f, 3.04f, -7.4f), new Vector3(-46.1f, 3.04f, 4.6f));

        public void Begin(FossilBasinMap world, bool apply)
        {
            map = world;
            lower = apply;
            foreach (var body in world.Blocks)
            {
                if (!body) continue;
                if (body.solverIterations == StockPosition && body.solverVelocityIterations == StockVelocity)
                    candidates.Add((body, body.position));
                if (body.solverIterations == 64) braces.Add(body);
                foreach (var joint in body.GetComponents<FixedJoint>()) joints.Add((joint, body));
                if (body.name.StartsWith("Brontosaurus ", StringComparison.Ordinal) || body.name is SkullBridge or TideCauseway)
                    west.Add((body, body.position));
            }
            FindAttachedBodies();
            candidates.RemoveAll(entry => !attached.Contains(entry.body));
        }

        void FindAttachedBodies()
        {
            attached.Clear();
            foreach (var (joint, owner) in joints)
            {
                if (!joint) continue;
                attached.Add(owner);
                if (joint.connectedBody) attached.Add(joint.connectedBody);
            }
        }

        void FixedUpdate()
        {
            if (!map || Time.fixedTime < nextSample) return;
            nextSample = Time.fixedTime + .16f;
            using var sample = SampleMarker.Auto();
            FindAttachedBodies();
            int eligible = 0;
            foreach (var (body, initial) in candidates)
            {
                if (!body || !body.gameObject.activeInHierarchy || body.isKinematic) continue;
                bool detached = !attached.Contains(body) && (body.position - initial).sqrMagnitude >= DisplacedSquared;
                if (!detached)
                {
                    if (treated.Remove(body)) SetBudget(body, StockPosition, StockVelocity);
                    continue;
                }
                if (body.IsSleeping()) continue;
                eligible++;
                if (lower && treated.Add(body))
                {
                    SetBudget(body, TrialPosition, TrialVelocity);
                    everTreated.Add(body);
                }
            }
            peakEligible = Mathf.Max(peakEligible, eligible);
            peakTreated = Mathf.Max(peakTreated, treated.Count);
            foreach (var entry in west)
            {
                var body = entry.body;
                if (!body || !body.gameObject.activeInHierarchy) continue;
                peakWestSpeed = Mathf.Max(peakWestSpeed, body.linearVelocity.magnitude);
                peakWestAngularSpeed = Mathf.Max(peakWestAngularSpeed, body.angularVelocity.magnitude);
            }
        }

        public void Restore()
        {
            foreach (var body in treated)
                if (body) SetBudget(body, StockPosition, StockVelocity);
            treated.Clear();
            enabled = false;
        }

        static void SetBudget(Rigidbody body, int position, int velocity)
        {
            body.solverIterations = position;
            body.solverVelocityIterations = velocity;
        }

        int BridgeBearing(string name, Vector3 start, Vector3 end)
        {
            var target = west.FirstOrDefault(entry => entry.body && entry.body.name == name).body;
            if (!target || !target.gameObject.activeInHierarchy) return 0;
            var shapes = target.GetComponentsInChildren<BoxCollider>();
            int count = 0;
            for (int i = 1; i <= 3; i++)
            {
                var point = map.transform.TransformPoint(Vector3.Lerp(start, end, i * .25f));
                var ray = new Ray(point + Vector3.up, Vector3.down);
                if (shapes.Any(shape => shape.Raycast(ray, out var hit, 2f) && hit.normal.y >= .86f)) count++;
            }
            return count;
        }

        public string Describe()
        {
            var poses = west.Select(entry => entry.body
                ? $"{entry.body.name}={Vector3.Distance(entry.initial, entry.body.position):F2}m/{entry.body.gameObject.activeInHierarchy}/{entry.body.solverIterations}x{entry.body.solverVelocityIterations}"
                : "destroyed");
            return $"braces={BraceCount} bridgeBearing={BridgeBearingCount}/6 candidates={candidates.Count} joints={joints.Count(j => j.joint)}/{joints.Count} " +
                $"peakEligibleAwake={peakEligible} peakApplied={peakTreated} everApplied={Applied} " +
                $"westPeakSpeed/Angular={peakWestSpeed:F2}/{peakWestAngularSpeed:F2} westFinalPose=[{string.Join(", ", poses)}]";
        }
    }
}
