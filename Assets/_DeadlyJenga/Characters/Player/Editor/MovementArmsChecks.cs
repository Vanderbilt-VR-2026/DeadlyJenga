using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using DeadlyJenga.CandyPlayers;

namespace DeadlyJenga.CastlePrototype.Editor
{
    // Q09 (VR climb & vault mode value) and Q10 (arm estimate). Pure logic, no scene, no devices.
    // Run: DeadlyJenga.CastlePrototype.Editor.MovementArmsChecks.RunBatch
    public static class MovementArmsChecks
    {
        const float Upper = .29f, Fore = .27f;

        // Writes Logs/Validation/MovementArmsChecks.txt and returns the number of failures.
        public static int Evaluate(out string text)
        {
            var report = new StringBuilder(); int failed = 0;
            text = "";
            void Check(bool pass, string text) { report.AppendLine((pass ? "PASS " : "FAIL ") + text); if (!pass) failed++; }
            string key = CastleSurvivor.ArClimbPreference;
            bool hadKey = PlayerPrefs.HasKey(key); int oldValue = PlayerPrefs.GetInt(key, 1);
            try
            {
                // Q09: climb & vault mode.
                PlayerPrefs.DeleteKey(key);
                Check(CastleSurvivor.ArClimbSaved, "With no saved choice, VR keeps today's grip (AR) climb");
                PlayerPrefs.SetInt(key, 0);
                Check(!CastleSurvivor.ArClimbSaved, "A saved Simple Jump choice is read back");
                Check(CastleSurvivor.UsesGripClimb(true, true, false) && !CastleSurvivor.UsesGripClimb(false, true, false),
                    "Simple Jump turns off the grip motor in VR, so Jump climbs and vaults again");
                Check(!CastleSurvivor.UsesGripClimb(true, false, false) && !CastleSurvivor.UsesGripClimb(true, true, true),
                    "Desktop and bot survivors never use the grip motor");

                // Q10: arm estimate. Right arm in a body frame: x out, y up, z forward.
                Vector3 outward = Vector3.right, down = Vector3.down, shoulder = new Vector3(.21f, 1.40f, 0);
                Vector3 Elbow(Vector3 wrist, Vector3 pole) => CandyArmEstimate.SolveJoint(shoulder, wrist, Upper, Fore, pole);
                float ForearmMiss(Vector3 wrist, Vector3 elbow, Vector3 forward) => Vector3.Angle(wrist - elbow, forward);

                // Weapon held high in front of the face, pointing ahead.
                Vector3 raised = new Vector3(.15f, 1.65f, .38f), aim = new Vector3(0, -.1f, 1).normalized;
                Vector3 oldElbow = Elbow(raised, CandyArmEstimate.BodyPole(raised - shoulder, outward, down));
                Vector3 newElbow = Elbow(raised, CandyArmEstimate.ElbowPole(raised - shoulder, outward, down, Vector3.forward, aim));
                float oldMiss = ForearmMiss(raised, oldElbow, aim), newMiss = ForearmMiss(raised, newElbow, aim);
                report.AppendLine("  raised weapon forearm-to-hand angle: old " + oldMiss.ToString("0.0") + " deg, new " + newMiss.ToString("0.0") + " deg");
                Check(newMiss < oldMiss - 5, "Raised weapon: forearm lines up with the hand better than before");
                Check(newElbow.y < raised.y - .05f && newElbow.y < shoulder.y + .2f, "Raised weapon: elbow stays below the hand (no chicken wing)");
                Check(Mathf.Abs(Vector3.Distance(shoulder, newElbow) - Upper) < .002f && Mathf.Abs(Vector3.Distance(newElbow, raised) - Fore) < .002f,
                    "Raised weapon: bone lengths hold and the tracked wrist is reached");

                // Arm hanging, hand pointing down: nothing to learn from the hand, body pole is kept.
                Vector3 hanging = new Vector3(.25f, .85f, .05f);
                Vector3 bodyPole = CandyArmEstimate.BodyPole(hanging - shoulder, outward, down);
                Check(Vector3.Angle(bodyPole, CandyArmEstimate.ElbowPole(hanging - shoulder, outward, down, Vector3.forward, Vector3.down)) < 2,
                    "Hanging arm keeps the existing down-and-out elbow");

                // Reach across the chest with the hand pointing outward: the elbow is never pulled into the chest.
                Vector3 across = new Vector3(-.15f, 1.25f, .30f);
                Vector3 bodyElbow = Elbow(across, CandyArmEstimate.BodyPole(across - shoulder, outward, down));
                Vector3 handElbow = Elbow(across, CandyArmEstimate.ElbowPole(across - shoulder, outward, down, Vector3.forward, Vector3.right));
                Check(handElbow.x >= bodyElbow.x - .01f, "Cross-body reach never pulls the elbow toward the chest");
                // Both hands together in front of the chest, pointing ahead (HandVisualRegression pose).
                Vector3 centre = new Vector3(.05f, 1.1f, .45f);
                Vector3 centreBody = Elbow(centre, CandyArmEstimate.BodyPole(centre - shoulder, outward, down));
                Vector3 centreHand = Elbow(centre, CandyArmEstimate.ElbowPole(centre - shoulder, outward, down, Vector3.forward, Vector3.forward));
                Check(centreHand.x >= centreBody.x - .001f, "Hands together in front never pull the elbow toward the chest");
                // Hand at the chest centre, slightly behind the shoulders (seated HandVisualRegression pose).
                Vector3 onChest = new Vector3(0, 1.32f, -.07f);
                Vector3 chestBody = Elbow(onChest, CandyArmEstimate.BodyPole(onChest - shoulder, outward, down));
                Vector3 chestHand = Elbow(onChest, CandyArmEstimate.ElbowPole(onChest - shoulder, outward, down, Vector3.forward, Vector3.forward));
                Check(chestHand.z >= chestBody.z - .001f && chestHand.x >= chestBody.x - .001f,
                    "Hand on the chest never pulls the elbow backward into the body");
                // A hand at or behind the chest plane (ahead = 0) gets exactly the pre-slice elbow.
                Check(CandyArmEstimate.ElbowPole(raised - shoulder, outward, down, Vector3.forward, aim, 0) ==
                      CandyArmEstimate.BodyPole(raised - shoulder, outward, down),
                    "Hands at or behind the chest keep the original torso-only elbow");

                // Hand at chest height pointing down: the upward hint is damped, elbow stays near or below the shoulder.
                Vector3 chest = new Vector3(.2f, 1.25f, .35f);
                Vector3 pointDown = Elbow(chest, CandyArmEstimate.ElbowPole(chest - shoulder, outward, down, Vector3.forward, Vector3.down));
                Check(pointDown.y <= shoulder.y + .1f, "Hand pointing down does not throw the elbow above the shoulder");

                // Left arm mirrors the right arm.
                Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);
                Vector3 right = CandyArmEstimate.ElbowPole(raised - shoulder, outward, down, Vector3.forward, aim);
                Vector3 left = CandyArmEstimate.ElbowPole(Mirror(raised) - Mirror(shoulder), -outward, down, Vector3.forward, Mirror(aim));
                Check(Vector3.Angle(Mirror(right), left) < .5f, "Left and right arms mirror");

                // Shoulder shrug: none for a low hand, a little for a raised one, capped.
                float low = CandyArmEstimate.Shrug(-.3f), mid = CandyArmEstimate.Shrug(.15f), high = CandyArmEstimate.Shrug(.6f);
                Check(low == 0 && mid > 0 && mid < high && Mathf.Abs(high - CandyArmEstimate.MaxShrug) < 1e-5f,
                    "Shoulder shrugs only for a raised hand and never past " + CandyArmEstimate.MaxShrug + " m");
            }
            catch (Exception error) { report.AppendLine("FAIL " + error); failed++; }
            finally { if (hadKey) PlayerPrefs.SetInt(key, oldValue); else PlayerPrefs.DeleteKey(key); }

            report.AppendLine("Failures=" + failed + "; pure logic only, no headset, no avatar render.");
            Directory.CreateDirectory("Logs/Validation");
            File.WriteAllText("Logs/Validation/MovementArmsChecks.txt", report.ToString());
            text = report.ToString();
            Debug.Log(text);
            return failed;
        }

        public static void RunBatch() => Finish(Evaluate(out _));

        // Ends a batch or warm-editor run with the right exit code.
        public static void Finish(int failed)
        {
            string warmId = SessionState.GetString("DJWarm.id", "");
            if (Guid.TryParseExact(warmId, "N", out _))
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", failed == 0 ? "0" : "1");
            }
            else if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }
    }
}
