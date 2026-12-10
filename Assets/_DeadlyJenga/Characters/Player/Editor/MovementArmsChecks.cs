using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using DeadlyJenga.CandyPlayers;

namespace DeadlyJenga.CastlePrototype.Editor
{
    // Q09 (VR climb & vault mode value) and Q10 (two-bone arm IK, CandyArmEstimate). Pure logic, no scene, no devices.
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
                Check(CastleSurvivor.ArClimbSaved, "With no saved choice, VR uses grip climbing");
                PlayerPrefs.SetInt(key, 1);
                Check(CastleSurvivor.ArClimbSaved, "A saved VR Climb choice is preserved");
                PlayerPrefs.SetInt(key, 0);
                Check(!CastleSurvivor.ArClimbSaved, "A saved Simple Jump choice is read back");
                Check(CastleSurvivor.UsesGripClimb(true, true, false) && !CastleSurvivor.UsesGripClimb(false, true, false),
                    "Simple Jump turns off the grip motor in VR, so Jump climbs and vaults again");
                Check(!CastleSurvivor.UsesGripClimb(true, false, false) && !CastleSurvivor.UsesGripClimb(true, true, true),
                    "Desktop and bot survivors never use the grip motor");

                // Q10: two-bone arm IK in torso space (x right, y up, z forward). Right arm unless noted.
                const float R = 1, L = -1;
                Vector3 Elbow(Vector3 hand, float side)
                {
                    Vector3 shoulder = CandyArmEstimate.Shoulder(hand, side, 1, 1);
                    Vector3 hint = CandyArmEstimate.ElbowHint(hand, side, 1, 1);
                    Vector3 pole = CandyArmEstimate.Pole(hint, hand - shoulder, Vector3.right * side, Vector3.down);
                    return CandyArmEstimate.SolveJoint(shoulder, hand, Upper, Fore, pole);
                }
                // A simple chest ellipse (half width .19, half depth .14) between the waist and the shoulders.
                bool InChest(Vector3 p) => p.y > .9f && p.y < 1.25f && p.x * p.x / (.19f * .19f) + p.z * p.z / (.14f * .14f) < 1;
                bool ArmClear(Vector3 hand, float side)
                {
                    Vector3 shoulder = CandyArmEstimate.Shoulder(hand, side, 1, 1), elbow = Elbow(hand, side);
                    for (int i = 0; i <= 20; i++)
                        if (InChest(Vector3.Lerp(shoulder, elbow, i / 20f)) || InChest(Vector3.Lerp(elbow, hand, i / 20f))) return false;
                    return true;
                }

                // Hint: out, down and a little back for a hand on its own side.
                Vector3 relaxed = CandyArmEstimate.ElbowHint(new Vector3(.30f, .75f, .09f), R, 1, 1);
                Check(relaxed.x > .4f && relaxed.y < -.3f && relaxed.z < 0, "Relaxed hand: elbow hint points out, down and slightly back " + relaxed.ToString("F2"));
                // Flare: the hint swings outward as the hand comes in toward the midline.
                float own = CandyArmEstimate.ElbowHint(new Vector3(.25f, 1.15f, .35f), R, 1, 1).x;
                float middle = CandyArmEstimate.ElbowHint(new Vector3(.02f, 1.15f, .35f), R, 1, 1).x;
                Check(middle > own + .05f, "Hands toward the midline flare the elbows outward (" + own.ToString("F2") + " -> " + middle.ToString("F2") + ")");
                // Past the midline the hint turns forward so crossed arms stay in front of the chest.
                Check(CandyArmEstimate.ElbowHint(new Vector3(-.25f, 1.1f, .3f), R, 1, 1).z > .2f, "Crossed arm: elbow hint turns forward");
                // Hands on hips: elbows out and back.
                Vector3 hips = CandyArmEstimate.ElbowHint(new Vector3(.21f, .96f, 0), R, 1, 1);
                Check(hips.x > .5f && hips.z < -.2f, "Hands on hips: elbow hint out and back " + hips.ToString("F2"));

                // Realistic poses keep both arm segments out of the chest.
                var poses = new (string name, Vector3 hand)[]
                {
                    ("hands together at sternum", new Vector3(.05f, 1.12f, .36f)), ("clap", new Vector3(.11f, 1.22f, .40f)),
                    ("rifle support hand", new Vector3(-.03f, 1.22f, .50f)), ("rifle trigger hand", new Vector3(.16f, 1.19f, .24f)),
                    ("reach across", new Vector3(-.24f, 1.10f, .38f)), ("hands on hips", new Vector3(.21f, .96f, 0)),
                    ("arms crossed", new Vector3(-.2f, 1.15f, .23f)), ("raised weapon", new Vector3(.25f, 1.8f, .4f)),
                };
                foreach (var pose in poses)
                    Check(ArmClear(pose.hand, R), "Arm stays out of the chest: " + pose.name + " (elbow " + Elbow(pose.hand, R).ToString("F2") + ")");
                Vector3 sternumElbow = Elbow(new Vector3(.05f, 1.12f, .36f), R);
                Check(sternumElbow.x > .2f && sternumElbow.y < 1.12f, "Hands meeting at the sternum: elbow out to the side and below the hands");

                // Raised weapon: elbow below the hand, bone lengths hold, the wrist is reached.
                Vector3 raised = new Vector3(.25f, 1.7f, .35f), raisedElbow = Elbow(raised, R), raisedShoulder = CandyArmEstimate.Shoulder(raised, R, 1, 1);
                Check(raisedElbow.y < raised.y - .05f, "Raised weapon: elbow stays below the hand");
                Check(Mathf.Abs(Vector3.Distance(raisedShoulder, raisedElbow) - Upper) < .002f && Mathf.Abs(Vector3.Distance(raisedElbow, raised) - Fore) < .002f,
                    "Raised weapon: bone lengths hold and the tracked wrist is reached");

                // Left arm mirrors the right arm.
                Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);
                foreach (var pose in poses)
                    if (Vector3.Distance(Mirror(Elbow(pose.hand, R)), Elbow(Mirror(pose.hand), L)) > .001f)
                        Check(false, "Left and right arms mirror: " + pose.name);
                Check(true, "Left and right arms mirror for every pose");

                // A hint parallel to the reach falls back to the torso-only pole instead of flipping.
                Vector3 reach = new Vector3(1, -.8f, 0);
                Check(CandyArmEstimate.Pole(reach.normalized, reach, Vector3.right, Vector3.down) == CandyArmEstimate.BodyPole(reach, Vector3.right, Vector3.down),
                    "Hint along the reach falls back to the body pole");

                // Shoulder: forward roll toward a reach, capped; shrug only for a raised hand, capped.
                float Roll(Vector3 hand) => CandyArmEstimate.Shoulder(hand, R, 1, 1).z;
                float Lift(Vector3 hand) => CandyArmEstimate.Shoulder(hand, R, 1, 1).y - CandyArmEstimate.ShoulderHeight;
                Check(Roll(new Vector3(.30f, .75f, .09f)) < .02f && Lift(new Vector3(.30f, .75f, .09f)) == 0, "Relaxed hand: shoulder stays put");
                float reachRoll = Roll(new Vector3(.2f, 1.2f, .50f));
                Check(reachRoll > .03f && reachRoll <= CandyArmEstimate.MaxRoll + 1e-5f, "Forward reach rolls the shoulder forward, at most " + CandyArmEstimate.MaxRoll + " (" + reachRoll.ToString("F3") + ")");
                Check(Roll(raised) < .02f, "Raised hand: shoulder lifts but barely rolls forward (" + Roll(raised).ToString("F3") + ")");
                Check(Roll(new Vector3(-.3f, 1.0f, .45f)) <= CandyArmEstimate.MaxRoll + CandyArmEstimate.MaxStretchRoll + 1e-5f, "Over-reach roll stays capped");
                float low = CandyArmEstimate.Shrug(-.3f), mid = CandyArmEstimate.Shrug(.15f), high = CandyArmEstimate.Shrug(.6f);
                Check(low == 0 && mid > 0 && mid < high && Mathf.Abs(high - CandyArmEstimate.MaxShrug) < 1e-5f && Lift(raised) > 0,
                    "Shoulder shrugs only for a raised hand and never past " + CandyArmEstimate.MaxShrug + " m");

                // Chest yaw: average of head and hands, clamped.
                Check(CandyArmEstimate.ChestYaw(0, new Vector3(0, 1.1f, .4f)) == 0, "Hands centred and head ahead: chest faces ahead");
                Check(CandyArmEstimate.ChestYaw(0, new Vector3(.25f, 1.1f, .35f)) > 10, "Hands out to the right: chest turns right");
                Check(Mathf.Approximately(CandyArmEstimate.ChestYaw(30, new Vector3(0, .9f, 0)), 15), "Hands at the sides: chest turns half way to the head");
                Check(CandyArmEstimate.ChestYaw(90, new Vector3(1, 1, .4f)) == CandyArmEstimate.MaxChestYaw &&
                      CandyArmEstimate.ChestYaw(-90, new Vector3(-1, 1, .4f)) == -CandyArmEstimate.MaxChestYaw, "Chest yaw is clamped to " + CandyArmEstimate.MaxChestYaw + " degrees");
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
