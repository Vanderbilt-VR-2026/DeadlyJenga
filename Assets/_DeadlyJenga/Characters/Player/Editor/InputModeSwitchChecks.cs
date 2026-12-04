using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using DeadlyJenga.CandyPlayers;

namespace DeadlyJenga.CastlePrototype.Editor
{
    // Q61: controller / bare-hand auto switching. Pure logic, no scene, no devices.
    // Run: DeadlyJenga.CastlePrototype.Editor.InputModeSwitchChecks.RunBatch
    public static class InputModeSwitchChecks
    {
        const float Frame = 1f / 72f;
        static InputModeSwitch.Side Hand => new InputModeSwitch.Side { handTracked = true };
        static InputModeSwitch.Side Held => new InputModeSwitch.Side { controllerTracked = true };
        static InputModeSwitch.Side Used => new InputModeSwitch.Side { controllerTracked = true, controllerInput = true };
        static InputModeSwitch.Side Nothing => default;

        // Feeds the same frame for a number of seconds; returns how many times the mode changed.
        static int Run(InputModeSwitch modes, bool auto, InputModeSwitch.Side left, InputModeSwitch.Side right, ref float now, float seconds)
        {
            int changes = 0;
            for (float end = now + seconds; now < end; now += Frame)
                if (modes.Step(auto, left, right, now)) changes++;
            return changes;
        }

        public static void RunBatch()
        {
            var report = new StringBuilder(); int failed = 0;
            void Check(bool pass, string text) { report.AppendLine((pass ? "PASS " : "FAIL ") + text); if (!pass) failed++; }
            int savedHand = PlayerPrefs.GetInt("CandyBlaster.LeftHanded", 0);
            try
            {
                float now = 0;
                // Manual mode never switches, whatever the hands and controllers do.
                var modes = new InputModeSwitch();
                int changes = Run(modes, false, Held, Hand, ref now, 3) + Run(modes, false, Nothing, Hand, ref now, 3) +
                    Run(modes, false, Hand, Hand, ref now, 3) + Run(modes, false, Used, Used, ref now, 3);
                Check(changes == 0 && !modes.HandsActive, "Manual mode never switches input mode");

                // Auto starts on controllers and stays there while both controllers are held.
                modes = new InputModeSwitch(); now = 0;
                Check(Run(modes, true, Held, Held, ref now, 3) == 0 && !modes.HandsActive, "Auto stays on controllers while both are held");

                // A controller still tracked does not count as put down, even if a hand is reported on that side.
                var handAndController = new InputModeSwitch.Side { handTracked = true, controllerTracked = true };
                Check(Run(modes, true, Held, handAndController, ref now, 3) == 0 && !modes.HandsActive,
                    "Auto ignores a hand on a side whose controller is still tracked");

                // Short blips (shorter than the debounce) never switch.
                for (int i = 0; i < 10; i++)
                {
                    Run(modes, true, Held, Hand, ref now, InputModeSwitch.HandsDelay * .5f);
                    Run(modes, true, Held, Held, ref now, .1f);
                }
                Check(!modes.HandsActive, "Auto ignores bare-hand blips shorter than " + InputModeSwitch.HandsDelay + " s");

                // Controller put down + bare hand tracked: switches only after the debounce.
                Run(modes, true, Held, Hand, ref now, InputModeSwitch.HandsDelay * .8f);
                Check(!modes.HandsActive, "Auto waits the debounce before switching to hands");
                changes = Run(modes, true, Held, Hand, ref now, InputModeSwitch.HandsDelay);
                Check(changes == 1 && modes.HandsActive, "Auto switches to hands once: controller untracked + bare hand tracked for the debounce");

                // Losing the bare hand, or the held controller being used, does not switch back.
                changes = Run(modes, true, Used, Nothing, ref now, 2);
                Check(changes == 0 && modes.HandsActive, "Hands mode stays while the other, still-held controller is used");

                // The put-down controller comes back into tracking with no input (e.g. lying on a desk): stays on hands.
                changes = Run(modes, true, Held, Held, ref now, 2);
                Check(changes == 0 && modes.HandsActive, "Hands mode stays when the put-down controller is only tracked again");

                // Input for one frame then tracking lost: blip, no switch.
                modes.Step(true, Held, Used, now); now += Frame;
                changes = Run(modes, true, Held, Nothing, ref now, 1);
                Check(changes == 0 && modes.HandsActive, "A one-frame controller blip does not switch back");

                // Real use: tracked + input, held for the short debounce.
                changes = Run(modes, true, Held, Used, ref now, InputModeSwitch.ControllersDelay * .5f);
                Check(changes == 0 && modes.HandsActive, "Switch back waits the short controller debounce");
                changes = Run(modes, true, Held, Held, ref now, InputModeSwitch.ControllersDelay);
                Check(changes == 1 && !modes.HandsActive, "Auto switches back to controllers once the put-down controller is tracked and used");

                // Both controllers put down: hands; either one used again: controllers.
                Run(modes, true, Hand, Hand, ref now, InputModeSwitch.HandsDelay + .1f);
                Check(modes.HandsActive, "Both controllers down + both hands tracked switches to hands");
                Run(modes, true, Used, Nothing, ref now, InputModeSwitch.ControllersDelay + .1f);
                Check(!modes.HandsActive, "Picking either controller back up and using it returns to controllers");

                // Switching auto off while on hands drops back to the manual choice and stays put.
                Run(modes, true, Held, Hand, ref now, InputModeSwitch.HandsDelay + .1f);
                modes.Step(false, Held, Hand, now); now += Frame;
                Check(!modes.HandsActive && Run(modes, false, Held, Hand, ref now, 3) == 0, "Turning Auto off stops all switching");

                // Handedness: the weapon hand is the player's setting in every combination.
                bool handOk = true;
                foreach (bool preferred in new[] { false, true })
                foreach (bool single in new[] { false, true })
                foreach (bool singleLeft in new[] { false, true })
                    handOk &= InputModeSwitch.WeaponHandLeft(preferred, single, singleLeft) == preferred;
                Check(handOk, "Weapon hand never follows a single held controller");

                // Running the auto logic never writes the dominant-hand setting.
                PlayerPrefs.SetInt("CandyBlaster.LeftHanded", 1);
                modes = new InputModeSwitch(); now = 0;
                Run(modes, true, Held, Hand, ref now, 2); Run(modes, true, Used, Used, ref now, 2);
                Run(modes, true, Hand, Held, ref now, 2); Run(modes, true, Used, Used, ref now, 2);
                bool leftKept = PlayerPrefs.GetInt("CandyBlaster.LeftHanded", 0) == 1;
                PlayerPrefs.SetInt("CandyBlaster.LeftHanded", 0);
                Run(modes, true, Hand, Held, ref now, 2); Run(modes, true, Used, Used, ref now, 2);
                Check(leftKept && PlayerPrefs.GetInt("CandyBlaster.LeftHanded", 1) == 0, "Auto mode never changes the saved dominant hand");
            }
            catch (Exception error) { report.AppendLine("FAIL " + error); failed++; }
            finally { PlayerPrefs.SetInt("CandyBlaster.LeftHanded", savedHand); }

            report.AppendLine("Failures=" + failed + "; pure logic only, no headset or live XR devices.");
            Directory.CreateDirectory("Logs/Validation");
            File.WriteAllText("Logs/Validation/InputModeSwitchChecks.txt", report.ToString());
            Debug.Log(report.ToString());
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
