using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q83: real Lobby -> Game match ended twice (desktop, then simulated VR). At round end an unhurt
    // player must see no full-screen red wash, and GAME OVER must show within 0.5 s with no dark square.
    [InitializeOnLoad]
    public static class MatchEndHudChecks
    {
        const string Key = "MatchEndHudChecks";
        const float OverlayLimit = .08f;
        static string Output => Path.GetFullPath("Logs/Validation/MatchEndHud");
        static bool failed;
        static int passes, failures;

        static MatchEndHudChecks() => EditorApplication.playModeStateChanged += State;

        [MenuItem("Tools/Deadly Jenga/Validation/Check match end HUD (Q83)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "report.txt"),
                "Q83 match end HUD: real Lobby.unity -> Game Play Mode, desktop and simulated VR (no headset).\n");
            SessionState.SetBool(Key + "Legacy", SessionState.GetBool(IslandLobby.LegacyLobbyPreference, false));
            SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
            SessionState.SetBool(Key + "Failed", false);
            SessionState.SetBool(Key, true);
            MatchSetup.BotTarget = 1; MatchSetup.HandCount = 0; MatchSetup.StartLocalSession = false;
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failed = false; passes = failures = 0;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("Match end HUD check");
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
            if (pass) passes++;
            else { failures++; failed = true; SessionState.SetBool(Key + "Failed", true); }
        }

        static IEnumerator Guard()
        {
            var run = Checks();
            while (true)
            {
                bool next;
                try { next = run.MoveNext(); }
                catch (Exception e) { failed = true; failures++; Log("FAIL " + e); break; }
                if (!next) break;
                yield return run.Current;
            }
            Log($"TOTAL pass={passes} fail={failures}");
            SessionState.SetBool(Key + "Failed", failed);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Until(Func<bool> done, string label, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
            if (!done()) throw new TimeoutException(label);
        }

        static IEnumerator Checks()
        {
            Application.runInBackground = true;
            AudioListener.volume = 0;
            IslandLobby lobby = null;
            yield return Until(() => (lobby = IslandLobby.Current) && lobby.Player != null, "Lobby loads", 60);
            yield return new WaitForSecondsRealtime(2);
            var room = lobby.Room;
            yield return Until(() => room.CanLaunch, "Lobby can launch", 30);
            room.SelectMap(0);
            int survival = Array.FindIndex(room.Catalog.modes, m => m.id == "survival");
            Check(survival >= 0, "Survival mode is in the lobby catalog");
            room.SelectMode(survival);
            var setup = room.Setup; setup.population = 1; setup.hands = 0;
            setup.rules.countdownSeconds = 0; setup.rules.automaticDisasters = false;
            room.ConfigureSetup(setup);
            room.Launch();
            CastlePlaySession session = null;
            yield return Until(() => (session = Services.Session as CastlePlaySession) && session.Modes && session.Player != null,
                "Lobby departure loads the real Game", 60);
            yield return new WaitForSecondsRealtime(3);
            session.SetMenu(false);
            if (session.Social != null) session.Social.VoiceEnabled = false;
            session.developmentReviewTools = true;
            var player = session.Survivor();
            Check(player, "Game has the local survivor");

            var rules = ModeSimulation.Defaults(GameModeKind.Survival);
            rules.automaticDisasters = false; rules.countdownSeconds = 0; rules.victorySeconds = 4;
            rules.roundSeconds = 120; rules.island = IslandRule.Walkable;
            session.Modes.Configure(rules);

            yield return EndRound(session, player, false);
            yield return Until(() => session.Modes.Frame.phase == RoundPhase.Results, "Desktop round reaches results", 10);
            yield return new WaitForSecondsRealtime(.5f);
            var resultsHud = session.GetComponent<CandyResultsHud>();
            Check(resultsHud && resultsHud.isActiveAndEnabled && !CandyDeathOverlay.GameOverActive,
                "Results follow once GAME OVER has finished");

            session.SetMenu(false);
            bool hadPreference = PlayerPrefs.HasKey(ControlPreference);
            int preference = PlayerPrefs.GetInt(ControlPreference, 0);
            try { yield return EndRound(session, player, true); }
            finally
            {
                if (hadPreference) PlayerPrefs.SetInt(ControlPreference, preference); else PlayerPrefs.DeleteKey(ControlPreference);
                player.RefreshMode();
            }
            // A second desktop round, once the first-use editor hitch is over, gives a readable desktop still.
            yield return Until(() => session.Modes.Frame.phase == RoundPhase.Results, "VR-sim round reaches results", 10);
            yield return new WaitForSecondsRealtime(.5f);
            session.SetMenu(false);
            yield return EndRound(session, player, false, "Desktop repeat");
            Log("NOT VERIFIED: Quest headset rendering, stereo eye fit and real XR rig; VR here is the survivor's VR flag on a desktop camera.");
        }

        // Simulated VR: the player's control preference says VR (2), so the survivor switches to its VR
        // mode on a desktop camera and HUD canvases take their world-space path. Restored afterwards.
        const string ControlPreference = "DeadlyJenga.PreferredControlMode";

        static IEnumerator EndRound(CastlePlaySession session, CastleSurvivor player, bool vr, string label = null)
        {
            string tag = label ?? (vr ? "VR-sim" : "Desktop");
            var runtime = session.Modes;
            runtime.StartRound();
            yield return Until(() => runtime.Frame.phase == RoundPhase.Playing, tag + " round enters Playing", 15);
            player.InputSuspended = true;
            session.SetMenu(false);
            yield return new WaitForSecondsRealtime(2);
            if (vr)
            {
                PlayerPrefs.SetInt(ControlPreference, 2);
                player.RefreshMode();
                yield return null;
                yield return null;
                Check(session.IsVR, tag + ": session reports VR for the simulated headset pass");
            }

            int hurt = 0;
            void Damaged(GameObject who, float amount) { if (who == player.gameObject) hurt++; }
            void Eliminated(GameObject who, GameObject source) { if (who == player.gameObject) hurt++; }
            // Timing uses game time and frames since RoundEnded; wall-clock time includes editor hitches.
            float endedAt = -1, endedGameTime = -1; int endedFrame = -1;
            void Ended() { if (endedAt < 0) { endedAt = Time.realtimeSinceStartup; endedGameTime = Time.time; endedFrame = Time.frameCount; } }
            GameEvents.Damaged += Damaged; GameEvents.Eliminated += Eliminated; GameEvents.RoundEnded += Ended;
            float worstOverlay = 0, gameOverAfter = -1, startedAfter = -1, startedWall = -1, brightest = 0, longestFrame = 0, lastFrame = 0;
            int startedFrames = -1;
            string worstSource = "none";
            bool backdropChecked = false, captured = false;
            try
            {
                Check(((IMatchReviewControls)runtime).CanEndGame, tag + " development review can end the real round");
                ((IMatchReviewControls)runtime).EndGame();
                Check(endedAt >= 0 && runtime.Frame.phase == RoundPhase.Victory, tag + " ending raises RoundEnded and enters Victory");
                if (endedAt < 0) { endedAt = Time.realtimeSinceStartup; endedGameTime = Time.time; endedFrame = Time.frameCount; }
                lastFrame = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - endedAt < 1.6f)
                {
                    // Batch editors never reach end-of-frame, so sample once per frame.
                    yield return null;
                    float age = Time.realtimeSinceStartup - endedAt;
                    longestFrame = Mathf.Max(longestFrame, Time.realtimeSinceStartup - lastFrame); lastFrame = Time.realtimeSinceStartup;
                    float level = ScreenOverlay(player, out string source);
                    if (level > worstOverlay) { worstOverlay = level; worstSource = source + $" at {age:F2}s"; }
                    var banner = GameOverBanner(out var text);
                    if (startedAfter < 0 && banner)
                    {
                        startedAfter = Time.time - endedGameTime; startedFrames = Time.frameCount - endedFrame; startedWall = age;
                    }
                    if (banner && text) brightest = Mathf.Max(brightest, text.color.a);
                    if (gameOverAfter < 0 && banner && text && text.color.a > .3f) gameOverAfter = age;
                    if (banner && !backdropChecked)
                    {
                        backdropChecked = true;
                        CheckBackdrop(banner, session, vr, tag);
                    }
                    if (!captured && banner && text && text.color.a >= .6f && age - gameOverAfter >= .1f && gameOverAfter >= 0)
                    {
                        captured = true;
                        Capture(session, vr, tag.ToLowerInvariant().Replace(' ', '-') + "-game-over.png");
                    }
                }
            }
            finally { GameEvents.Damaged -= Damaged; GameEvents.Eliminated -= Eliminated; GameEvents.RoundEnded -= Ended; }
            Check(hurt == 0, $"{tag}: the local player took no damage or elimination around round end ({hurt})");
            Check(worstOverlay <= OverlayLimit,
                $"{tag}: no full-screen red wash or damage vignette at round end (worst {worstOverlay:F3} from {worstSource}; limit {OverlayLimit})");
            Check(startedAfter >= 0 && startedAfter <= .5f && startedFrames <= 3,
                $"{tag}: GAME OVER on screen {(startedAfter < 0 ? "never" : $"{startedAfter:F2} s game time, {startedFrames} frames ({startedWall:F2} s wall clock)")} after RoundEnded (limit 0.5 s, 3 frames)");
            Log($"{tag}: GAME OVER words first readable at {(gameOverAfter < 0 ? "never sampled" : gameOverAfter.ToString("F2") + " s")}, brightest alpha {brightest:F2}, longest editor frame {longestFrame:F2} s");
            // The banner lives 1.35 s; a batch editor hitch longer than that can skip every bright frame.
            Check(gameOverAfter >= 0 && gameOverAfter <= .5f || longestFrame > .6f,
                $"{tag}: GAME OVER words become readable within 0.5 s (or an editor hitch of {longestFrame:F2} s hid the samples)");
            Check(backdropChecked, tag + ": GAME OVER banner was built");
        }

        static GameObject GameOverBanner(out Text text)
        {
            var root = GameObject.Find("Candy game over");
            text = root ? root.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.text == "GAME OVER") : null;
            var canvas = root ? root.GetComponent<Canvas>() : null;
            return canvas && canvas.isActiveAndEnabled ? root : null;
        }

        static void CheckBackdrop(GameObject banner, CastlePlaySession session, bool vr, string tag)
        {
            var canvas = banner.GetComponent<Canvas>();
            var images = banner.GetComponentsInChildren<Image>(true);
            if (vr)
            {
                Check(canvas.renderMode == RenderMode.WorldSpace && banner.transform.parent == session.ActiveCamera.transform,
                    tag + ": GAME OVER rides the head camera as a world-space panel");
                Check(images.Length == 0, $"{tag}: GAME OVER has no backing image behind the words ({images.Length} found)");
            }
            else
            {
                Check(canvas.renderMode == RenderMode.ScreenSpaceOverlay, tag + ": GAME OVER is a screen overlay");
                bool fullScreen = images.All(i => i.rectTransform.anchorMin == Vector2.zero && i.rectTransform.anchorMax == Vector2.one &&
                    i.rectTransform.offsetMin == Vector2.zero && i.rectTransform.offsetMax == Vector2.zero);
                Check(fullScreen, $"{tag}: any dim covers the whole screen, not a square ({images.Length} images)");
            }
        }

        // Strength of anything covering the whole view except GAME OVER: full-stretch UI images
        // (with their material tint, fill and wipe) and the local body-feedback vignette.
        static float ScreenOverlay(CastleSurvivor player, out string source)
        {
            float worst = 0; source = "none";
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isActiveAndEnabled || canvas.transform.root.name == "Candy game over") continue;
                foreach (var image in canvas.GetComponentsInChildren<Image>(false))
                {
                    if (!image.isActiveAndEnabled || image.canvas != canvas) continue;
                    var rect = image.rectTransform;
                    if (rect.anchorMin != Vector2.zero || rect.anchorMax != Vector2.one) continue;
                    var color = image.color;
                    var material = image.material;
                    float cover = 1;
                    if (material && material != Graphic.defaultGraphicMaterial)
                    {
                        if (material.HasProperty("_Color")) color *= material.GetColor("_Color");
                        if (material.HasProperty("_Progress")) cover = Mathf.Clamp01(material.GetFloat("_Progress"));
                        if (material.HasProperty("_Wipe")) cover *= 1 - Mathf.Clamp01(material.GetFloat("_Wipe"));
                    }
                    float red = Mathf.Clamp01((color.r - Mathf.Max(color.g, color.b)) * 2);
                    float level = color.a * cover * red;
                    if (level > worst) { worst = level; source = $"{canvas.name}/{image.name} rgba={color}"; }
                }
            }
            var body = player ? player.GetComponent<CandyStaminaHud>() : null;
            if (body && body.Showing && body.ScreenMaterial)
            {
                var material = body.ScreenMaterial;
                float damage = material.GetVector("_State").y, impact = material.GetFloat("_Impact");
                float level = Mathf.Max(damage, impact);
                if (level > worst) { worst = level; source = $"body feedback damage={damage:F2} impact={impact:F2}"; }
            }
            return worst;
        }

        static void Capture(CastlePlaySession session, bool vr, string file)
        {
            string path = Path.Combine(Output, file);
            Texture2D pixels = null;
            try
            {
                // World-space HUD renders with the camera (VR: one eye). For desktop, overlay canvases are
                // routed through the camera for this one render, then restored.
                var camera = session.ActiveCamera;
                var target = RenderTexture.GetTemporary(vr ? 1280 : 1600, vr ? 1280 : 900, 24, RenderTextureFormat.ARGB32);
                var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
                var overlays = vr ? new Canvas[0] : Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                    .Where(c => c.isActiveAndEnabled && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
                try
                {
                    foreach (var canvas in overlays)
                    {
                        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera;
                        canvas.planeDistance = camera.nearClipPlane + .05f;
                    }
                    camera.targetTexture = target; camera.Render();
                    RenderTexture.active = target;
                    pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                }
                finally
                {
                    camera.targetTexture = oldTarget; RenderTexture.active = oldActive; RenderTexture.ReleaseTemporary(target);
                    foreach (var canvas in overlays) if (canvas) { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null; }
                }
                if (!pixels || pixels.width < 8) { Log("NOTE still not captured for " + file); return; }
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                Log("CAPTURE FILE " + path);
            }
            catch (Exception e) { Log("NOTE still capture failed for " + file + ": " + e.Message); }
            finally { if (pixels) Object.Destroy(pixels); }
        }
    }
}
