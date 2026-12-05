using System;
using System.IO;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CandyAudio.Editor;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Q112: every map's match score should sit at the Waterpark score's loudness (within 2 dB).
    // Edit-mode check (no Play Mode, no asset writes). It resolves the cue each map really plays
    // (bank override first, then the code default), confirms the clip is the one that was measured,
    // and compares LUFS + 20*log10(cue volume * engine gain) with Waterpark. Not a headset measurement.
    public static class MapScoreLevelChecks
    {
        static string report;
        static int failures;

        public static void Run()
        {
            report = ProjectPath.Report("MapScoreLevels.txt");
            File.WriteAllText(report, "Q112 map score loudness vs Waterpark (Typhoon Ride)\n");
            failures = 0;
            int code = 1;
            try
            {
                var bank = Resources.Load<CandyAudioBank>("CandyAudio/Default");
                Check(bank, "Default audio bank loads");
                float reference = float.NaN;
                foreach (var score in CandyScoreLevels.Scores)
                {
                    var cue = Resolve(bank, score.sound);
                    var clip = cue != null && cue.variants != null && cue.variants.Length > 0 ? cue.variants[0] : null;
                    Check(cue != null && clip, $"{score.map}: cue resolves with a clip");
                    if (cue == null || !clip) continue;
                    Check(clip.name == score.clip && Mathf.Abs(clip.length - score.seconds) < .6f,
                        $"{score.map}: plays the measured recording {clip.name} ({clip.length:F1} s)");
                    float gain = CandyScoreLevels.PlaybackGain(score.sound);
                    float before = score.lufs + 20 * Mathf.Log10(score.defaultVolume);
                    float level = score.lufs + 20 * Mathf.Log10(cue.volume * gain);
                    if (score.sound == CandySound.WaterparkMusic) reference = level;
                    float output = cue.volume * gain * bank.master * bank.music;
                    float peak = score.peakDb + 20 * Mathf.Log10(output);
                    Log($"SCORE {score.map} | {clip.name} | bank volume {cue.volume:F2} | gain before {score.defaultVolume:F2} after {cue.volume * gain:F2} " +
                        $"| level before {before:F1} after {level:F1} LUFS | output volume {output:F2} | peak {peak:F1} dBFS");
                    Check(cue.bus == CandyBus.Music && cue.enabled, $"{score.map}: on the music bus and enabled");
                    Check(output <= 1, $"{score.map}: default-mix volume {output:F2} is not clamped");
                    Check(peak < 0, $"{score.map}: default-mix peak {peak:F1} dBFS does not clip");
                    Check(output < bank.master * bank.world, $"{score.map}: music stays under the world SFX bus ({output:F2} < {bank.master * bank.world:F2})");
                }
                Check(!float.IsNaN(reference) && Mathf.Abs(reference - CandyScoreLevels.ReferenceLufs) < .05f, $"Waterpark unchanged at {reference:F1} LUFS");
                foreach (var score in CandyScoreLevels.Scores)
                {
                    var cue = Resolve(bank, score.sound);
                    if (cue == null) continue;
                    float level = score.lufs + 20 * Mathf.Log10(cue.volume * CandyScoreLevels.PlaybackGain(score.sound));
                    Check(Mathf.Abs(level - reference) <= 2, $"{score.map}: {level - reference:+0.0;-0.0} dB from Waterpark (within 2 dB)");
                }

                // Twin Caldera plays its score on its own source at master x music (volume 1).
                var caldera = Resources.Load<AudioClip>("CandyAudio/Caldera/FireGiantCrosses");
                const float calderaLufs = -14.0f;
                Check(caldera, "Caldera score loads");
                Check(Mathf.Abs(calderaLufs - reference) <= 2, $"Twin Caldera (FireGiantCrosses): {calderaLufs - reference:+0.0;-0.0} dB from Waterpark, unchanged");
                Log(failures == 0 ? "COMPLETE" : "FAILED " + failures);
                code = failures == 0 ? 0 : 2;
            }
            catch (Exception error) { Log("FAIL " + error); Debug.LogException(error); }
            Finish(code);
        }

        // Mirrors the game: the bank's authored cue wins, otherwise the code default.
        static CandyAudioCue Resolve(CandyAudioBank bank, CandySound sound)
        {
            var authored = CandySoundCatalog.Authored(bank, sound);
            if (authored != null) return authored;
            if (sound == IceCastleAmbience.Score.sound) return IceCastleAmbience.Score;
            var dusk = EgyptianCowboySoundscape.CreateScore();
            if (sound == dusk.sound) return dusk;
            return CandyAudioDefaults.Find(sound);
        }

        static void Check(bool condition, string label)
        {
            if (!condition) failures++;
            Log((condition ? "PASS " : "FAIL ") + label);
        }

        static void Log(string line) { File.AppendAllText(report, line + "\n"); Debug.Log(line); }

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
