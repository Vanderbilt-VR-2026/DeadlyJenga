using System;
using System.Globalization;
using System.IO;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcMapReachabilityAudit
    {
        const string LongEvidence = "NpcMapReachabilityAudit.LongProbeEvidence";
        const int ProofSamplesPerUpdate = 7;
        static readonly string[] ProofExpected = { "walk-sampled", "blocked-or-nonwalk", "unknown-gap" };
        static readonly string[] ProofCases = { "clear", "thin-wall", "floor-gap" };
        static string LongProofReport => NpcFixtureEvidence.Output(LongEvidence, "NpcLongCorridorProbe.txt");
        static Scene previousProofScene, scratchProofScene;
        static GameObject proofFloor, proofWall, proofWest, proofEast;
        static Vector3 proofOrigin;
        static WalkProbe proofProbe;
        static int proofCase, proofUpdates;
        static bool proofPassed;

        public static void RunLongCorridorProbeBatch()
        {
            RequireBatchEditor();
            NpcFixtureEvidence.Begin(LongEvidence, "NpcLongCorridorProbe");
            File.WriteAllText(LongProofReport, "Unity batch Editor physics fixture. A 9 m corridor uses the live audit floor/clearance queries and resumes after at most seven sampled steps per Editor update.\n");
            previousProofScene = SceneManager.GetActiveScene();
            try
            {
                scratchProofScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(scratchProofScene);
                proofOrigin = new Vector3(5000, -500, 5000);
                var fixture = new GameObject("Temporary long-corridor probe geometry").transform;
                fixture.position = proofOrigin;
                proofFloor = ProofBox(fixture, "Continuous support", new Vector3(0, -.125f, 0), new Vector3(12, .25f, 2));
                proofWall = ProofBox(fixture, "Thin barrier past the old sample cap", new Vector3(2.9f, .45f, 0), new Vector3(.025f, .9f, 2));
                proofWest = ProofBox(fixture, "Support before gap", new Vector3(-1.7f, -.125f, 0), new Vector3(8.6f, .25f, 2));
                proofEast = ProofBox(fixture, "Support after gap", new Vector3(4.7f, -.125f, 0), new Vector3(2.6f, .25f, 2));
                radius = .12f;
                height = .85f;
                skin = .025f;
                slope = .259f;
                step = .025f;
                mask = 1 << Layers.Surface;
                proofCase = 0;
                proofPassed = CheckSlopeClearance(fixture);
                StartProofCase();
                EditorApplication.update += TickLongProof;
            }
            catch (Exception error)
            {
                File.AppendAllText(LongProofReport, "FAIL " + error + "\n");
                FinishLongProof(1);
            }
        }

        static bool CheckSlopeClearance(Transform fixture)
        {
            var origin = fixture.position + Vector3.forward * 10;
            var rampRoot = new GameObject("Compound sloped support");
            rampRoot.transform.SetParent(fixture, true);
            rampRoot.transform.position = origin;
            rampRoot.AddComponent<Rigidbody>().isKinematic = true;
            var ramp = ProofBox(rampRoot.transform, "40 degree support", new Vector3(0, -.1f, 0), new Vector3(4, .2f, 4));
            ramp.transform.localRotation = Quaternion.Euler(0, 0, 40);
            var side = ProofBox(rampRoot.transform, "Sibling side obstruction", new Vector3(.11f, .42f, 0), new Vector3(.03f, .3f, 1));
            var ceiling = ProofBox(rampRoot.transform, "Sibling ceiling obstruction", new Vector3(0, .83f, 0), new Vector3(1, .06f, 1));
            side.SetActive(false);
            ceiling.SetActive(false);
            Physics.SyncTransforms();
            var support = ramp.GetComponent<Collider>();
            var ray = new Ray(origin + Vector3.up, Vector3.down);
            bool hitsFloor = support.Raycast(ray, out var floor, 2);
            float probeRadius = radius * .96f;
            bool oldOverlapped = hitsFloor && Physics.CheckCapsule(floor.point + Vector3.up * (probeRadius + skin),
                floor.point + Vector3.up * (height - probeRadius), probeRadius, mask, QueryTriggerInteraction.Ignore);
            bool convexClear = hitsFloor && oldOverlapped && Clearance(floor);
            side.SetActive(true);
            Physics.SyncTransforms();
            bool sideBlocked = hitsFloor && !Clearance(floor) && side.GetComponent<Collider>().attachedRigidbody == support.attachedRigidbody;
            side.SetActive(false);
            ceiling.SetActive(true);
            Physics.SyncTransforms();
            bool ceilingBlocked = hitsFloor && !Clearance(floor);
            rampRoot.SetActive(false);

            var concave = new GameObject("Concave floor and ceiling in one collider") { layer = Layers.Surface };
            concave.transform.SetParent(fixture, true);
            concave.transform.position = origin;
            var mesh = new Mesh();
            try
            {
                mesh.vertices = new[] {
                    new Vector3(-1, -.94f, -1), new Vector3(-1, -.94f, 1), new Vector3(1, .74f, -1), new Vector3(1, .74f, 1),
                    new Vector3(-.5f, .69f, -.5f), new Vector3(-.5f, .69f, .5f), new Vector3(.5f, .69f, -.5f), new Vector3(.5f, .69f, .5f)
                };
                mesh.triangles = new[] { 0, 1, 2, 1, 3, 2, 4, 6, 5, 5, 6, 7 };
                var collider = concave.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                Physics.SyncTransforms();
                bool concaveBlocked = collider.Raycast(ray, out var concaveFloor, 2) &&
                    concaveFloor.normal.y > .7f && !Clearance(concaveFloor);
                Emit("isolated convex tread self-contact is accepted", convexClear);
                Emit("same-rigidbody side obstruction is rejected", sideBlocked);
                Emit("same-rigidbody ceiling is rejected", ceilingBlocked);
                Emit("floor and overhead geometry on one concave mesh stay blocked", concaveBlocked);
                return convexClear && sideBlocked && ceilingBlocked && concaveBlocked;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(concave);
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            static void Emit(string label, bool passed) =>
                File.AppendAllText(LongProofReport, $"{(passed ? "PASS" : "FAIL")} {label}\n");
        }

        static GameObject ProofBox(Transform parent, string label, Vector3 position, Vector3 size)
        {
            var child = new GameObject(label);
            child.transform.SetParent(parent, false);
            child.transform.localPosition = position;
            child.layer = Layers.Surface;
            child.AddComponent<BoxCollider>().size = size;
            return child;
        }

        static void StartProofCase()
        {
            proofFloor.SetActive(proofCase != 2);
            proofWall.SetActive(proofCase == 1);
            proofWest.SetActive(proofCase == 2);
            proofEast.SetActive(proofCase == 2);
            Physics.SyncTransforms();
            proofProbe = StartWalkProbe(proofOrigin + Vector3.left * 4.5f, proofOrigin + Vector3.right * 4.5f);
            proofUpdates = 0;
        }

        static void TickLongProof()
        {
            try
            {
                proofUpdates++;
                for (int i = 0; i < ProofSamplesPerUpdate && proofProbe.result == null; i++)
                    AdvanceWalkProbe(ref proofProbe);
                if (proofProbe.result == null) return;
                bool passed = proofProbe.result == ProofExpected[proofCase] &&
                    proofProbe.completed > MaximumImmediateProbeSamples && proofUpdates > 1;
                proofPassed &= passed;
                File.AppendAllText(LongProofReport, $"{(passed ? "PASS" : "FAIL")} {ProofCases[proofCase]} expected={ProofExpected[proofCase]} actual={proofProbe.result} samples={proofProbe.completed}/{proofProbe.samples} editorUpdates={proofUpdates}\n");
                if (++proofCase < ProofCases.Length) StartProofCase();
                else FinishLongProof(proofPassed ? 0 : 1);
            }
            catch (Exception error)
            {
                File.AppendAllText(LongProofReport, "FAIL " + error + "\n");
                FinishLongProof(1);
            }
        }

        static void FinishLongProof(int code)
        {
            EditorApplication.update -= TickLongProof;
            if (previousProofScene.IsValid() && previousProofScene.isLoaded) SceneManager.SetActiveScene(previousProofScene);
            if (scratchProofScene.IsValid() && scratchProofScene.isLoaded) EditorSceneManager.CloseScene(scratchProofScene, true);
            NpcFixtureEvidence.Announce(LongEvidence, $"end code={code}");
            if (string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", ""))) EditorApplication.Exit(code);
            else File.WriteAllText("Logs/Warm/exit.txt", code.ToString(CultureInfo.InvariantCulture));
        }
    }
}
