using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class DisasterWarningHudChecks
    {
        const string Key = "DisasterWarningHudChecks";
        const string ControlModeKey = "DeadlyJenga.PreferredControlMode";
        static string Report => ProjectPath.Report("DisasterWarningHud.txt");
        [Serializable] sealed class SavedScenes { public SceneSetup[] values; }

        static bool automatic;
        static bool observedRunning;
        static int phase, cueCount, lastFrame, menuSettledFrame;
        static double deadline, nextObservation, hudDeadline;
        static AudioClip playedClip;
        static Texture warningArt;
        static Canvas canvas;
        static string activeLabel;
        static CastlePlaySession session;
        static readonly FieldInfo hudCanvas = typeof(CandyMatchHud).GetField("canvas", BindingFlags.Instance | BindingFlags.NonPublic);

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
                    " · real Lobby and Game HUD · " +
                    (Application.isBatchMode ? "editor XR mirror" : "interactive editor") + " playback evidence only\n");
                SessionState.SetBool(Key + ".automatic", scheduled);
                SessionState.SetBool(Key + ".background", Application.runInBackground);
                SessionState.SetBool(Key + ".hadControl", PlayerPrefs.HasKey(ControlModeKey));
                SessionState.SetInt(Key + ".control", PlayerPrefs.GetInt(ControlModeKey));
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
                cueCount = 0; lastFrame = -1; playedClip = null; warningArt = null; canvas = null; session = null; activeLabel = null;
                Application.runInBackground = true;
                observedRunning = false;
                menuSettledFrame = -1;
                nextObservation = 0;
                Advance(0, 90);
                CandyAudioEngine.SoundPlayed += OnSound;
                GameEvents.HazardEnded += OnHazardEnd;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                CandyAudioEngine.SoundPlayed -= OnSound;
                GameEvents.HazardEnded -= OnHazardEnd;
                EditorApplication.update -= Tick;
                Application.runInBackground = SessionState.GetBool(Key + ".background", false);
                if (Application.isBatchMode)
                {
                    if (SessionState.GetBool(Key + ".hadControl", false))
                        PlayerPrefs.SetInt(ControlModeKey, SessionState.GetInt(Key + ".control", 0));
                    else PlayerPrefs.DeleteKey(ControlModeKey);
                }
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

        static void OnHazardEnd(HazardType type, Vector3 _)
        {
            if (phase >= 5 && session)
                Log($"END hazard={type?.name} fixed={Time.fixedTime:F2} authority={session.HasWorldAuthority}");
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
                if (menuSettledFrame < 0)
                {
                    Check(match.Rules.mode == (automatic ? GameModeKind.Survival : GameModeKind.Demo) &&
                        MatchChoices.MapId == "castle" && match.Rules.automaticDisasters == automatic,
                        "Production Game session entered requested round with the expected scheduler setting");
                    if (Application.isBatchMode)
                    {
                        // Batch cannot lock the OS cursor. Use the normal stationary VR mirror.
                        PlayerPrefs.SetInt(ControlModeKey, 2);
                        var motor = session.Player.gameObject.GetComponent<CastleSurvivor>();
                        Check(motor, "Batch mirror has a real local survivor");
                        motor.controlMode = FlyingHand.ControlMode.VR;
                        motor.RefreshMode();
                    }
                    else if (!Application.isFocused)
                        session.SendMessage("OnApplicationFocus", true, SendMessageOptions.RequireReceiver);
                    session.SetMenu(false);
                    menuSettledFrame = Time.frameCount + 3;
                    return;
                }
                if (Time.frameCount < menuSettledFrame) return;
                Check(!session.MenuOpen && (!Application.isBatchMode || session.IsVR),
                    $"The gameplay menu stays closed on the normal view path (XR={session.IsVR}, cursor={Cursor.lockState})");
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

            var hud = session ? session.GetComponent<CandyMatchHud>() : null;
            if (!canvas && hud) canvas = hudCanvas.GetValue(hud) as Canvas;
            if (!canvas) return;
            var warningCard = canvas.transform.Find("Disaster warning");
            var active = (RectTransform)canvas.transform.Find("Active disasters");
            var waveState = Tracked.Waves.FirstOrDefault(view => view.Wave.active)?.Wave;
            if (phase == 5)
            {
                if (!canvas.isActiveAndEnabled || !warningCard.gameObject.activeInHierarchy) return;
                bool liveCountdown = automatic ? match.Frame.disasterWarningRemaining > 0 : waveState?.warningRemaining > 0;
                Check(liveCountdown, "Incoming card follows the live host or hazard countdown");
                Check(cueCount == 1 && playedClip, "The incoming card starts one real audio-engine cue");
                var source = CandyAudioEngine.Instance.GetComponentsInChildren<AudioSource>()
                    .FirstOrDefault(voice => voice.clip == playedClip && voice.spatialBlend == 0 && voice.volume > 0 && !voice.mute);
                Check(source && AudioListener.volume > 0, "Cue uses a local 2D voice at nonzero gain (" + playedClip.name + ")");
                activeLabel = warningCard.GetComponentsInChildren<Text>().Single(text => text.resizeTextForBestFit).text;
                Check(!active.gameObject.activeInHierarchy, "The hazard has not appeared as active during its initial warning");
                warningArt = warningCard.GetComponentInChildren<RawImage>().texture;
                Check(warningArt, "The central warning shows its illustration");
                Capture("disaster-warning");
                Advance(6, 55);
                return;
            }
            if (phase == 6)
            {
                bool center = canvas.isActiveAndEnabled && warningCard.gameObject.activeInHierarchy;
                bool side = canvas.isActiveAndEnabled && active.gameObject.activeInHierarchy;
                bool waveRunning = waveState is { active: true, warningRemaining: <= 0 };
                var runningLabels = automatic
                    ? DisasterStates.Active.Select(view => view?.Capture())
                        .Where(frame => frame != null && !frame.residualOnly && frame.warning <= 0)
                        .Select(frame => frame.label).ToArray()
                    : Array.Empty<string>();
                bool running = automatic ? waveRunning || runningLabels.Length>0 : waveRunning;
                double now = EditorApplication.timeSinceStartup;
                if (now >= nextObservation || running && !observedRunning)
                {
                    nextObservation = now + 4;
                    var spectating = (session.Demo as ISpectatorControls)?.Spectating ?? false;
                    Log($"OBS stage={phase} game={Time.time:F2} fixed={Time.fixedTime:F2} scale={Time.timeScale:F2} " +
                        $"captureDt={Time.captureDeltaTime:F4} authority={session.HasWorldAuthority} " +
                        $"focused={Application.isFocused} phase={match?.Frame?.phase} menu={session.MenuOpen} " +
                        $"spectating={spectating} scoreboard={CandyMatchHud.Expanded} xr={session.IsVR} " +
                        $"wave={waveState?.active}/{waveState?.warningRemaining:F2}/{waveState?.remaining:F2} " +
                        $"scheduled='{match?.Frame?.disasterWarning}'/{match?.Frame?.disasterWarningRemaining:F2} " +
                        $"activeHazards='{string.Join(", ",runningLabels)}' canvas={canvas.isActiveAndEnabled} center={center} " +
                        $"side={side} cards={active.GetComponentsInChildren<RawImage>().Length} cues={cueCount}");
                }
                if (running && !observedRunning)
                {
                    observedRunning = true;
                    hudDeadline = now + 3;
                }
                if (!observedRunning) return;
                if (!running || !side || center)
                {
                    if (now >= hudDeadline) throw new InvalidOperationException(
                        $"Active gameplay was observed, but the owned HUD did not complete the handoff. Active={running}, center={center}, side={side}.");
                    return;
                }
                Check(cueCount == 1, "Countdown refresh did not replay the cue");
                var card = active.GetComponentsInChildren<Text>()
                    .SingleOrDefault(text => string.Equals(text.text, activeLabel, StringComparison.OrdinalIgnoreCase));
                var art = active.GetComponentsInChildren<RawImage>().SingleOrDefault(image => image.texture == warningArt);
                Check(card && art && active.anchoredPosition.x > 0 &&
                    art.rectTransform.rect.width < warningCard.GetComponentInChildren<RawImage>(true).rectTransform.rect.width,
                    "The running hazard keeps the warning illustration and title in a smaller right-side card");
                Capture("disaster-active");
                if (session.IsVR)
                {
                    var camera = session.ActiveCamera;
                    Check(camera && canvas.renderMode == RenderMode.WorldSpace && canvas.worldCamera == camera,
                        "The live XR sidebar is on the active match camera's world-space canvas");
                    var corners = new Vector3[4];
                    active.GetWorldCorners(corners);
                    Check(corners.Select(camera.WorldToViewportPoint).All(point =>
                            point.z > 0 && point.x > .5f && point.x < 1 && point.y > 0 && point.y < 1),
                        "The active sidebar remains in the right half of the XR mirror view");
                }
                if (automatic) { Finish(); return; }
                session.Demo.Run(DemoCommand.StopDisasters);
                Advance(7, 15);
                return;
            }
            if (active.gameObject.activeInHierarchy || warningCard.gameObject.activeInHierarchy) return;
            Check(cueCount == 1, "Stopping the real Demo hazard clears its side indicator without another cue");
            Finish();
        }

        static void Capture(string name)
        {
            var eye = session.ActiveCamera;
            var target = new RenderTexture(1920, 1080, 24);
            var prior = RenderTexture.active;
            var previousTarget = eye.targetTexture;
            var data = eye.GetUniversalAdditionalCameraData();
            bool allowXr = data.allowXRRendering;
            try
            {
                data.allowXRRendering = false;
                eye.targetTexture = target;
                eye.Render();
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                string file = Path.GetFullPath(ProjectPath.Report(name + ".png"));
                File.WriteAllBytes(file, image.EncodeToPNG());
                UnityEngine.Object.Destroy(image);
                Log("CAPTURE FILE " + file);
                Debug.Log("CAPTURE FILE " + file);
            }
            finally
            {
                eye.targetTexture = previousTarget;
                data.allowXRRendering = allowXr;
                RenderTexture.active = prior;
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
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
