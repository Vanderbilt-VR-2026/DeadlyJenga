using System;
using System.IO;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Checks the VR chaingun grip and which platform animates the support hand during reloads.
    public static class WeaponFixChecks
    {
        const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static string report;

        public static void Run()
        {
            report = ProjectPath.Report("WeaponFixChecks.txt");
            File.WriteAllText(report, "Chaingun VR hold angle and platform-specific reload hands (edit-mode pose checks)\n");
            int code = 1;
            try
            {
                ChainGunHold();
                ReloadSupportHands();
                DesktopRocketReloadHand();
                Log("COMPLETE");
                code = 0;
            }
            catch (Exception error) { Log("FAIL " + error.Message); }
            Finish(code);
        }

        static Pose DrawnPose(EquipmentKind kind, CandyHandPose hand, bool left) =>
            (Pose)typeof(CandyWeaponVisual).GetMethod("DrawnPose", Statics)
                .Invoke(null, new object[] { kind, hand, left, 1f });

        static void ChainGunHold()
        {
            var grip = typeof(CandyEquipment).GetMethod("ChainGunVrGrip", Statics);
            float roll = (float)typeof(CandyEquipment).GetField("ChainGunVrRoll", Statics).GetValue(null);
            Check(grip != null && Mathf.Approximately(roll, 86f), "Chaingun VR grip roll is 86 degrees (" + roll + ")");
            foreach (bool left in new[] { false, true })
            foreach (var wrist in new[] { Quaternion.identity, Quaternion.Euler(25, -40, 15), Quaternion.Euler(-10, 120, -30) })
            {
                var hand = new CandyHandPose { position = new Vector3(.3f, 1.2f, .4f), rotation = wrist, tracked = true };
                var before = DrawnPose(EquipmentKind.ChainGun, hand, left);
                var after = (Pose)grip.Invoke(null, new object[] { before, hand.position, left });
                var pistol = DrawnPose(EquipmentKind.StockPistol, hand, left);
                string tag = (left ? "left" : "right") + " " + wrist.eulerAngles;
                float oldTilt = Vector3.Angle(before.rotation * Vector3.up, pistol.rotation * Vector3.up);
                float newTilt = Vector3.Angle(after.rotation * Vector3.up, pistol.rotation * Vector3.up);
                Log($"  {tag}: up vs pistol before {oldTilt:F1} deg, after {newTilt:F1} deg");
                Check(oldTilt > 60, "old hold was on its side " + tag);
                Check(newTilt < 1, "Chaingun stands upright like a pistol " + tag);
                Check(Vector3.Angle(after.rotation * Vector3.forward, before.rotation * Vector3.forward) < .5f,
                    "aim direction unchanged " + tag);
                Check(Mathf.Abs(Vector3.Distance(after.position, hand.position) - Vector3.Distance(before.position, hand.position)) < .001f,
                    "rear grip stays in the hand " + tag);
            }
        }

        static void ReloadSupportHands()
        {
            var gate = typeof(CandyEquipment).GetMethod("UsesWeaponSupportDuringReload", Statics);
            Check(gate != null, "Equipment has a shared reload support rule");
            foreach (var kind in new[] { EquipmentKind.RocketLauncher, EquipmentKind.GrenadeLauncher,
                EquipmentKind.ChainGun, EquipmentKind.Chainsaw, EquipmentKind.LaserAxe })
            {
                var state = new EquipmentState { kind = kind, drawn = true, reloadRemaining = .5f };
                Check(!(bool)gate.Invoke(null, new object[] { state, true }), kind + " leaves the VR support hand tracked while reloading");
                Check((bool)gate.Invoke(null, new object[] { state, false }), kind + " keeps desktop reload support");
                state.reloadRemaining = 0;
                Check((bool)gate.Invoke(null, new object[] { state, true }), kind + " restores normal VR support after reload");
            }
        }

        static void DesktopRocketReloadHand()
        {
            var pose = typeof(CandyWeaponVisual).GetMethod("PoseRocketLoadingHand", Statics);
            Check(pose != null, "Desktop rocket loading animation exists");
            float reload = EquipmentSpecifications.Get(EquipmentKind.RocketLauncher).reloadSeconds;
            var muzzle = (Vector3)typeof(CandyWeaponVisual).GetField("RocketMuzzle", Statics).GetValue(null);
            float scale = (float)typeof(CandyWeaponVisual).GetField("HandheldScale", Statics).GetValue(null);
            var primary = new CandyHandPose { position = new Vector3(.25f, 1.3f, .2f), rotation = Quaternion.Euler(5, 10, 0), tracked = true };
            var weapon = DrawnPose(EquipmentKind.RocketLauncher, primary, false);
            var muzzleWorld = weapon.position + weapon.rotation * muzzle * scale;
            var rest = new CandyHandPose { position = new Vector3(-.35f, .9f, 0), rotation = Quaternion.identity, tracked = true,
                skeleton = CandyHandSkeleton.Rest(true, .2f) };
            foreach (float phase in new[] { 0f, .3f, .5f })
            {
                var state = new EquipmentState { kind = EquipmentKind.RocketLauncher, drawn = true, reloadRemaining = reload * (1 - phase) };
                var args = new object[] { rest, weapon, state, true, 1f };
                pose.Invoke(null, args);
                var support = (CandyHandPose)args[0];
                float toMuzzle = Vector3.Distance(support.position, muzzleWorld);
                Log($"  phase {phase:F1}: support hand {toMuzzle:F2} m from muzzle (rest {Vector3.Distance(rest.position, muzzleWorld):F2})");
                if (phase == 0) Check(Vector3.Distance(support.position, rest.position) < .01f, "reload starts from the resting hand");
                else Check(toMuzzle < .45f && support.skeletonTracked, $"support hand feeds the lollipop at phase {phase:F1}");
            }
        }

        static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            Log("PASS " + label);
        }

        static void Log(string line) => File.AppendAllText(report, line + "\n");

        static void Finish(int code)
        {
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                return;
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
