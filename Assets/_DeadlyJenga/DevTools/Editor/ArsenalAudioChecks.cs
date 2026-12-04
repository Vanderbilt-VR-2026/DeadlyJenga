using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CandyAudio.Editor;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Q21 arsenal audio audit and Q13 tutorial cues: one static edit-mode check (no Play Mode, no scene saves).
    // Every weapon and mode must resolve to approved fire or swing/hit sounds with real clips and audible range.
    public static class ArsenalAudioChecks
    {
        static string report;

        public static void Run()
        {
            report = ProjectPath.Report("ArsenalAudioChecks.txt");
            File.WriteAllText(report, "Q21 arsenal audio + Q13 tutorial cues (edit-mode cue/clip audit; not headset loudness)\n");
            int code = 1;
            try
            {
                Arsenal();
                Tutorial();
                Log("COMPLETE");
                code = 0;
            }
            catch (Exception error) { Log("FAIL " + error); Debug.LogException(error); }
            Finish(code);
        }

        static void Arsenal()
        {
            const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Static;
            var melee = typeof(CandyWeaponSuite).GetMethod("MeleeId", any);
            var ranged = typeof(CandyWeaponSuite).GetMethod("RangedId", any);
            foreach (EquipmentKind kind in Enum.GetValues(typeof(EquipmentKind)))
            {
                if (kind < EquipmentKind.Blaster || kind == EquipmentKind.FlyingHand) continue;
                var spec = EquipmentSpecifications.Get(kind);
                foreach (bool mode in spec.modeSwitch || kind == EquipmentKind.Chainsaw ? new[] { false, true } : new[] { false })
                {
                    var action = new EquipmentActionFrame { kind = kind, shotgun = mode, action = EquipmentAction.Shot };
                    string swing = (string)melee.Invoke(null, new object[] { action });
                    string gun = (string)ranged.Invoke(null, new object[] { action });
                    string label = kind + (mode ? " (alt mode)" : "");
                    Check(swing != null || gun != null, label + ": has an approved sound set");
                    if (swing != null)
                    {
                        Expect(swing, "swing", label, c => c.volume >= .8f && c.maxDistance >= 35);
                        Expect(swing, "hit-block", label, c => c.volume >= .9f && c.maxDistance >= 90);
                        Expect(swing, "hit-player", label, c => c.volume >= .9f && c.maxDistance >= 90);
                    }
                    else
                    {
                        Expect(gun, "fire", label, c => c.volume >= .95f && c.maxDistance >= 150 && c.minDistance >= 6);
                        Expect(gun, "impact", label, c => c.maxDistance >= 90);
                    }
                }
            }
            var saw = CandyWeaponSuite.DescribeHandling("chainsaw", "swing");
            Check(saw.variants.Length == 4 && saw.variants.All(c => c && c.channels == 1), "Chainsaw melee: 4 new mono takes per cue");
            var entries = CandySoundCatalog.Build(Resources.Load<CandyAudioBank>("CandyAudio/Default"));
            foreach (var cue in new[] { "swing", "hit-block", "hit-player" })
                Check(entries.Any(e => e.id == CandySignatureSounds.Id("suite/chainsaw_" + cue)), "Sound Studio lists chainsaw " + cue);
        }

        static void Expect(string weapon, string cue, string label, Func<CandyAudioCue, bool> loud)
        {
            var sound = CandyWeaponSuite.DescribeHandling(weapon, cue);
            Check(sound != null && sound.variants.Length > 0 && sound.variants.All(c => c && c.samples > 0),
                label + ": " + weapon + " " + cue + " (" + (sound?.variants.Length ?? 0) + " takes)");
            Check(loud(sound), label + ": " + weapon + " " + cue + " volume " + sound.volume + ", range " + sound.minDistance + "-" + sound.maxDistance + " m");
        }

        static void Tutorial()
        {
            var entries = CandySoundCatalog.Build(Resources.Load<CandyAudioBank>("CandyAudio/Default"));
            foreach (CandyTutorialSounds.Cue cue in Enum.GetValues(typeof(CandyTutorialSounds.Cue)))
            {
                var sound = CandyTutorialSounds.Describe(cue);
                Check(sound.variants.Length == 4 && sound.variants.All(c => c && c.channels == 1 && c.samples > 0) && sound.bus == CandyBus.UI,
                    "Tutorial " + cue + ": 4 mono takes on the UI bus");
                Check(entries.Count(e => e.id == sound.sound) == 1, "Sound Studio lists tutorial " + cue);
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
