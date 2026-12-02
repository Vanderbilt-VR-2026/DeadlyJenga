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
                proofPassed = true;
                StartProofCase();
                EditorApplication.update += TickLongProof;
            }
            catch (Exception error)
            {
                File.AppendAllText(LongProofReport, "FAIL " + error + "\n");
                FinishLongProof(1);
            }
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
