using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // HUD/UI playtest pass (Q07, Q11, Q14, Q15): real Lobby.unity Play Mode, desktop only.
    [InitializeOnLoad]
    public static class HudUiPlaytestChecks
    {
        const string Key = "HudUiPlaytestChecks";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static string Output => Path.GetFullPath("Logs/Validation/HudUiPlaytest");
        static bool failed;

        static HudUiPlaytestChecks() => EditorApplication.playModeStateChanged += State;

        [MenuItem("Tools/Deadly Jenga/Lobby/Check HUD and UI playtest fixes (Q07-Q15)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "report.txt"), "HUD/UI Q07 Q11 Q14 Q15: real Lobby.unity Play Mode, desktop only. No headset claim.\n");
            SessionState.SetBool(Key + "Legacy", SessionState.GetBool(IslandLobby.LegacyLobbyPreference, false));
            SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
            SessionState.SetBool(Key + "Failed", false);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failed = false;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("HUD UI check");
                Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                failed |= SessionState.GetBool(Key + "Failed", false);
                if (SessionState.GetBool(Key + "Legacy", false)) SessionState.SetBool(IslandLobby.LegacyLobbyPreference, true);
                else SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
                int exitCode = failed ? 2 : 0;
                Log("COMPLETE " + (failed ? "FAIL" : "PASS"));
                if (SessionState.GetString("DJWarm.id", "") != "")
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
                }
                else if (Application.isBatchMode) EditorApplication.Exit(exitCode);
            }
        }

        static void OnLog(string message, string stack, LogType kind)
        {
            if (kind is LogType.Error or LogType.Exception or LogType.Assert)
            {
                failed = true;
                SessionState.SetBool(Key + "Failed", true);
                Log("ERROR " + message + "\n" + stack);
            }
        }

        static void Log(string message)
        {
            File.AppendAllText(Path.Combine(Output, "report.txt"), message + "\n");
            Debug.Log(message);
        }

        static void Check(bool pass, string description)
        {
            Log((pass ? "PASS " : "FAIL ") + description);
            if (!pass) { failed = true; SessionState.SetBool(Key + "Failed", true); }
        }

        static IEnumerator Guard()
        {
            var run = Checks();
            while (true)
            {
                bool next;
                try { next = run.MoveNext(); }
                catch (Exception e) { failed = true; Log("FAIL " + e); break; }
                if (!next) break;
                yield return run.Current;
            }
            SessionState.SetBool(Key + "Failed", failed);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        static IEnumerator Checks()
        {
            Application.runInBackground = true;
            AudioListener.volume = 0;
            float deadline = Time.realtimeSinceStartup + 60;
            IslandLobby lobby;
            while (!(lobby = Object.FindFirstObjectByType<IslandLobby>()) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!lobby) throw new InvalidOperationException("Lobby did not load");
            yield return Wait(4);

            // Q07: elimination text starts at zero scale, so it never shows at canvas size (600-900 m)
            // when a death is raised after the effects' Update in the same frame.
            var effects = new GameObject("Q07 effects").AddComponent<EliminationEffects>();
            typeof(EliminationEffects).GetMethod("Label", Any).Invoke(effects, new object[] { Vector3.up * 3, "Tester is OUT!", Color.red });
            typeof(EliminationEffects).GetMethod("Banner", Any).Invoke(effects, null);
            foreach (var name in new[] { "Out label", "Eliminated banner" })
            {
                var t = effects.transform.Find(name);
                Check(t && t.lossyScale.magnitude < .01f, $"{name} is hidden until its first tick: scale={(t ? t.lossyScale.ToString("F4") : "missing")}");
            }
            yield return null;
            yield return null;
            var label = effects.transform.Find("Out label");
            Check(label && label.lossyScale.x < .01f, $"Out label after ticking stays human sized: scale={(label ? label.lossyScale.x.ToString("F4") : "gone")}");
            Object.Destroy(effects.gameObject);

            // Q11: health regeneration sound no longer doubled.
            var suite = typeof(EliminationEffects).Assembly.GetType("DeadlyJenga.CandyAudio.CandySoundSuite");
            var mix = suite?.GetMethod("MixGain", Any);
            if (mix != null)
            {
                var sound = Enum.Parse(mix.GetParameters()[0].ParameterType, "HealthRegenerating");
                float gain = (float)mix.Invoke(null, new[] { sound });
                Check(gain <= 1, $"Health regeneration mix gain {gain} (was 2)");
            }
            else Check(false, "CandySoundSuite.MixGain found");

            // Q14: hero suit vault shows approved skins only, has no glass tube or fog, and turns smoothly.
            var looks = (AvatarAppearance[])typeof(MayhemMarina).GetField("suitLooks", Any).GetValue(null);
            var armored = looks.Where(l => l.skin is AvatarSkin.CyberSamurai or AvatarSkin.SpacePirate or AvatarSkin.CandyKnight).ToArray();
            Check(armored.Length == 0 && looks.Length == 14, "Hero suit vault has no Iron Suit look-alikes: " + string.Join(",", looks.Select(l => l.skin)));
            var track = Object.FindFirstObjectByType<MarinaPodTrack>();
            Check(track && track.transform.childCount == (Resources.Load<TextAsset>("MayhemMarina/Studio/StudioLayout") ? 28 : 14), "Expected suit pods present");
            if (track)
            {
                Check(!track.GetComponentsInChildren<Renderer>(true).Any(r => r.name.EndsWith("Glass")), "Suit pods have no glass tube");
                var pods = Enumerable.Range(0, track.transform.childCount).Select(i => track.transform.GetChild(i)).ToArray();
                const float sampleInterval = .02f;
                const int sampleCount = 3000;
                float worst = 0;
                try
                {
                    // Seed the first comparison from the same clock as the samples.
                    track.Place(0f);
                    var last = pods.Select(p => p.localRotation).ToArray();
                    for (int sample = 1; sample <= sampleCount; sample++)
                    {
                        track.Place(sample * sampleInterval);
                        for (int i = 0; i < pods.Length; i++)
                        {
                            worst = Mathf.Max(worst, Quaternion.Angle(last[i], pods[i].localRotation));
                            last[i] = pods[i].localRotation;
                        }
                    }
                }
                finally { track.Place(Time.time); }
                Check(worst < 2, $"Suit pods turn smoothly: largest turn per 0.02 s = {worst:F2} deg (limit 2 deg)");
            }
            Check(!GameObject.Find("Hero suit vault mist") && !Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.name.Contains("Fog machine")),
                "No fog mist in front of the hero suit vault");

            // Q14: the wardrobe opens from the style tablet even when the player stands 1.7 m away.
            var view = Object.FindFirstObjectByType<IslandLobbyView>();
            Check(view, "Island lobby view present");
            if (view)
            {
                var position = (Vector3)typeof(IslandLobbyView).GetProperty("WardrobePosition", Any).GetValue(view);
                lobby.Player.Place(position + Vector3.right * 1.7f, Quaternion.identity);
                yield return Wait(.5f);
                typeof(IslandLobbyView).GetMethod("OpenMarinaDetail", Any).Invoke(view, new object[] { "style" });
                yield return Wait(.5f);
                var open = (bool)typeof(IslandLobbyView).GetField("wardrobeOpen", Any).GetValue(view);
                Check(open, "Wardrobe opens from 1.7 m away (used to refuse silently)");
                if (open) view.SetWardrobeOpen(false);
            }
        }
    }
}
