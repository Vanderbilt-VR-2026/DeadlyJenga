using System;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class DisasterWarningHudChecks
    {
        const string Key = "DisasterWarningHudChecks";
        static string Report => ProjectPath.Report("DisasterWarningHud.txt");
        [Serializable] sealed class SavedScenes { public SceneSetup[] values; }

        static bool automatic;
        static int phase, cueCount, lastFrame;
        static double deadline;
        static AudioClip playedClip;
        static Canvas canvas;
        static string activeLabel;
        static CastlePlaySession session;

        static DisasterWarningHudChecks() => EditorApplication.playModeStateChanged += OnPlayMode;
        public static void Run() => Start(false);
        public static void RunAutomatic() => Start(true);

        static void Start(bool scheduled)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty) ||
                !ValidationRunGate.TryAcquire(Key))
                throw new InvalidOperationException("The validation editor must be idle with saved scenes.");
            try
            {
                File.WriteAllText(Report, (scheduled ? "Scheduled Cargo Survival" : "Manual Cargo Demo") +
                    " · real Lobby and Game HUD · editor playback evidence only\n");
                SessionState.SetBool(Key + ".automatic", scheduled);
                SessionState.SetString(Key + ".scenes", JsonUtility.ToJson(new SavedScenes { values = EditorSceneManager.GetSceneManagerSetup() }));
                SessionState.SetInt(Key + ".exit", 2);
                SessionState.SetBool(Key, true);
                EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
                EditorApplication.EnterPlaymode();
            }
            catch
            {
                SessionState.SetBool(Key, false);
                ValidationRunGate.Release(Key);
                throw;
            }
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                automatic = SessionState.GetBool(Key + ".automatic", false);
                cueCount = 0; lastFrame = -1; playedClip = null; canvas = null; session = null; activeLabel = null;
                Advance(0, 90);
                CandyAudioEngine.SoundPlayed += OnSound;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                CandyAudioEngine.SoundPlayed -= OnSound;
                EditorApplication.update -= Tick;
                SessionState.SetBool(Key, false);
                ValidationRunGate.Release(Key);
                var saved = JsonUtility.FromJson<SavedScenes>(SessionState.GetString(Key + ".scenes", ""));
                if (saved?.values?.Length > 0 && saved.values.All(scene => !string.IsNullOrEmpty(scene.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(saved.values);
                int result = SessionState.GetInt(Key + ".exit", 2);
                if (!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", "")))
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", result.ToString());
                }
                else if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(result);
            }
        }

        static void OnSound(CandySound sound, AudioClip clip)
        {
            if (sound != CandySound.DisasterWarningTone) return;
            cueCount++;
            playedClip = clip;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                if (EditorApplication.timeSinceStartup > deadline)
                    throw new TimeoutException($"stage {phase}, active label '{activeLabel}', cues {cueCount}");
                TickMatch();
            }
            catch (Exception error)
            {
                Log("FAIL " + error);
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
            }
        }

        static void TickMatch()
        {
            var lobby = IslandLobby.Current;
            string mode = automatic ? "survival" : "demo";
            if (phase <= 3)
            {
                if (!lobby || lobby.Player == null || !lobby.Room || !lobby.Room.Catalog || !lobby.CanConfigure) return;
                var room = lobby.Room;
                if (phase == 0)
                {
                    if (!automatic && lobby.Experience != GameExperience.Demo)
                    {
                        lobby.SetExperience(GameExperience.Demo);
                        return;
                    }
                    Check(lobby.SelectMode(mode), "Lobby accepts requested mode");
                    Advance(1, 25);
                    return;
                }
                if (room.Catalog.modes[room.ModeIndex].id != mode) return;
                if (phase == 1)
                {
                    Check(lobby.SelectMap("castle"), "Lobby accepts Cargo");
                    Advance(2, 25);
                    return;
                }
                if (room.Catalog.maps[room.MapIndex].id != "castle") return;
                if (phase == 2)
                {
                    var setup = room.Setup;
                    setup.population = automatic ? 4 : 1;
                    setup.hands = 0;
                    setup.rules.automaticDisasters = automatic;
                    room.ConfigureSetup(setup);
                    Advance(3, 20);
                    return;
                }
                if (!lobby.CanStart) return;
                lobby.StartOrCancel();
                Advance(4, 120);
                return;
            }

            var match = MatchRuntime.Current;
            if (phase == 4)
            {
                session = Services.Session as CastlePlaySession;
                if (!session || session.Player == null || !session.Player.gameObject || match?.Frame?.phase != RoundPhase.Playing) return;
                Check(match.Rules.mode == (automatic ? GameModeKind.Survival : GameModeKind.Demo) &&
                    MatchChoices.MapId == "castle" && match.Rules.automaticDisasters == automatic,
                    "Production Game session entered requested round with the expected scheduler setting");
                session.SetMenu(false);
                if (!automatic)
                {
                    var demo = session.Demo;
                    int wave = Enumerable.Range(0, demo.DisasterCount)
                        .First(i => demo.DisasterLabel(i).Contains("tsunami", StringComparison.OrdinalIgnoreCase));
                    int warning = Array.FindIndex(demo.DisasterParameters(wave).ToArray(), p => p.id == "warning");
                    Check(warning >= 0, "Production Tsunami exposes a warning countdown");
                    demo.SetDisasterValue(wave, warning, 6);
                    Log("REQUEST " + demo.LaunchDisaster(wave));
                }
                Advance(5, 70);
                return;
            }

            if (!canvas) canvas = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(view => view.name == "Visual - match telemetry" && view.isActiveAndEnabled);
            if (!canvas || !canvas.isActiveAndEnabled) return;
            var warningCard = canvas.transform.Find("Disaster warning");
            var active = canvas.transform.Find("Active disasters").GetComponent<Text>();
            var waveState = Tracked.Waves.FirstOrDefault(view => view.Wave.active)?.Wave;
            if (phase == 5)
            {
                if (!warningCard.gameObject.activeInHierarchy) return;
                bool liveCountdown = automatic ? match.Frame.disasterWarningRemaining > 0 : waveState?.warningRemaining > 0;
                Check(liveCountdown, "Incoming card follows the live host or hazard countdown");
                Check(cueCount == 1 && playedClip, "The incoming card starts one real audio-engine cue");
                var source = CandyAudioEngine.Instance.GetComponentsInChildren<AudioSource>()
                    .FirstOrDefault(voice => voice.clip == playedClip && voice.spatialBlend == 0 && voice.volume > 0 && !voice.mute);
                Check(source && AudioListener.volume > 0, "Cue uses a local 2D voice at nonzero gain (" + playedClip.name + ")");
                activeLabel = automatic ? match.Frame.disasterWarning : "Tsunami";
                Check(!active.enabled, "The scheduled hazard has not appeared as active during its initial warning");
                Advance(6, 55);
                return;
            }
            if (phase == 6)
            {
                if (!active.enabled || warningCard.gameObject.activeInHierarchy) return;
                Check(cueCount == 1, "Countdown refresh did not replay the cue");
                Check(active.text.Contains("ACTIVE DISASTERS") &&
                    (automatic || active.text.Contains(activeLabel, StringComparison.OrdinalIgnoreCase)) &&
                    active.rectTransform.anchoredPosition.x > 0 && active.preferredHeight <= active.rectTransform.rect.height,
                    "Warning gives way to a readable right-side active indicator (" + active.text.Replace('\n', ' ') + ")");
                if (automatic) { Finish(); return; }
                session.Demo.Run(DemoCommand.StopDisasters);
                Advance(7, 15);
                return;
            }
            if (active.enabled || warningCard.gameObject.activeInHierarchy) return;
            Check(cueCount == 1, "Stopping the real Demo hazard clears its side indicator without another cue");
            Finish();
        }

        static void Advance(int next, double seconds)
        {
            phase = next;
            deadline = EditorApplication.timeSinceStartup + seconds;
        }

        static void Check(bool passed, string label)
        {
            if (!passed) throw new InvalidOperationException(label);
            Log("PASS " + label);
        }

        static void Finish()
        {
            Log("COMPLETE PASS");
            SessionState.SetInt(Key + ".exit", 0);
            EditorApplication.update -= Tick;
            EditorApplication.ExitPlaymode();
        }

        static void Log(string line) => File.AppendAllText(Report, line + "\n");
    }
}
