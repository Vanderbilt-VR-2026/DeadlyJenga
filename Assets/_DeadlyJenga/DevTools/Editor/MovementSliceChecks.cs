using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // One warm-editor run for the Q09/Q10 movement slice:
    // MovementArmsChecks (Characters logic), WristSeamChecks, ArmPoseCaptures (before/after stills)
    // and HandVisualRegression (rig checks), and the two Movement Settings rows in the player tablet.
    // Run: DeadlyJenga.DevTools.Editor.MovementSliceChecks.RunBatch
    public static class MovementSliceChecks
    {
        const string Report = "Logs/Validation/MovementSliceChecks.txt";

        public static void RunBatch()
        {
            var report = new StringBuilder(); int failed = 0;
            void Check(bool pass, string text) { report.AppendLine((pass ? "PASS " : "FAIL ") + text); if (!pass) failed++; }

            // 1. Characters logic (Player.Validation assembly, reached by name so DevTools needs no new reference).
            try
            {
                var arms = Type.GetType("DeadlyJenga.CastlePrototype.Editor.MovementArmsChecks, DeadlyJenga.Player.Validation");
                var args = new object[] { null };
                int armsFailed = (int)arms.GetMethod("Evaluate").Invoke(null, args);
                report.Append((string)args[0]);
                Check(armsFailed == 0, "MovementArmsChecks: " + armsFailed + " failures");
            }
            catch (Exception error) { Check(false, "MovementArmsChecks threw " + Inner(error)); }

            // 2. Menu rows: the tablet's Movement Settings draws both values.
            try
            {
                string source = File.ReadAllText(ProjectPath.Find("CastleWorldMenu.PlayerTablet.cs"));
                Check(source.Contains("\"Climb & Vault Simple Jump\"") && source.Contains("\"Climb & Vault AR Climb\"") &&
                      source.Contains("SendMessage(\"SetUseArClimb\"") && source.Contains("\"SurvivorVR.Climb.UseArClimb\""),
                    "Movement Settings has the Climb & Vault row (Simple Jump / AR Climb) driving SetUseArClimb and reading its saved value");
                Check(source.Contains("MovementToggle(\"Vertical look\"") && source.Contains("\"SurvivorVR.SeatedDualPitch\""),
                    "Movement Settings has the Vertical look row toggling SeatedDualPitch");
            }
            catch (Exception error) { Check(false, "Menu row check threw " + Inner(error)); }

            // A fresh editor can start in an unsaved untitled scene, which the scene-restoring checks cannot restore.
            // Open a saved scene first (never saved by these checks).
            try
            {
                var active = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
                if (string.IsNullOrEmpty(active.path))
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"), UnityEditor.SceneManagement.OpenSceneMode.Single);
            }
            catch (Exception error) { Check(false, "Opening a saved scene threw " + Inner(error)); }

            // 3. Rig checks. Each throws on its first failure and writes its own report.
            try { WristSeamChecks.Run(); Check(true, "WristSeamChecks.Run completed (Logs/Validation/WristSeams/report.txt)"); }
            catch (Exception error) { Check(false, "WristSeamChecks: " + Inner(error)); }
            try { int stills = ArmPoseCaptures.Run(); Check(stills == ArmPoses.All.Length * 4, "ArmPoseCaptures wrote " + stills + " before/after stills (Logs/Validation/ArmPoses)"); }
            catch (Exception error) { Check(false, "ArmPoseCaptures: " + Inner(error)); }
            try { HandVisualRegression.Run(); Check(true, "HandVisualRegression.Run completed (" + ProjectPath.Report("HandVisualRegression.txt") + ")"); }
            catch (Exception error) { Check(false, "HandVisualRegression: " + Inner(error)); }

            report.AppendLine("Failures=" + failed + "; editor only, no headset.");
            Directory.CreateDirectory("Logs/Validation");
            File.WriteAllText(Report, report.ToString());
            Debug.Log(report.ToString());
            string warmId = SessionState.GetString("DJWarm.id", "");
            if (Guid.TryParseExact(warmId, "N", out _))
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", failed == 0 ? "0" : "1");
            }
            else if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }

        static string Inner(Exception error) => (error is TargetInvocationException t && t.InnerException != null ? t.InnerException : error).Message;
    }
}
