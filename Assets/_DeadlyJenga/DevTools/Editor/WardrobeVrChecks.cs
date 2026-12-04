using System;
using System.Collections;
using System.IO;
using System.Reflection;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    // Q14: the Marina wardrobe in a (simulated) headset keeps the player's own eye camera, shows the
    // tablet panel within reach and feeds the live world-space mirror. Desktop keeps the fitting view.
    [InitializeOnLoad]
    public static class WardrobeVrChecks
    {
        const string Key = "WardrobeVrChecks";
        const string Seen = "DeadlyJenga.MovementTutorialSeen.VR", Mode = "DeadlyJenga.PreferredControlMode";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static string Output => Path.GetFullPath("Logs/Validation/WardrobeVr");
        static bool failed;

        static WardrobeVrChecks() => EditorApplication.playModeStateChanged += State;

        [MenuItem("Tools/Deadly Jenga/Lobby/Check wardrobe in XR simulator (Q14)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "report.txt"), "Wardrobe Q14: real Lobby.unity, simulated headset and controllers. No physical Quest claim.\n");
            SessionState.SetBool(Key + "Legacy", SessionState.GetBool(IslandLobby.LegacyLobbyPreference, false));
            SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
            Preferences(true);
            SessionState.SetBool(Key + "Failed", false);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        // Start in VR mode with the movement tutorial already seen; restore the user's values afterwards.
        static void Preferences(bool prepare)
        {
            foreach (var key in new[] { Seen, Mode })
            {
                if (prepare) SessionState.SetInt(Key + key, PlayerPrefs.GetInt(key, -1));
                int value = prepare ? (key == Seen ? 1 : 2) : SessionState.GetInt(Key + key, -1);
                if (value < 0) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetInt(key, value);
            }
            PlayerPrefs.Save();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failed = false;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("Wardrobe VR check");
                Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                Preferences(false);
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
            SimRig.head = new Pose(new Vector3(0, 1.45f, 0), Quaternion.identity);
            SimRig.Start();
            try
            {
                float deadline = Time.realtimeSinceStartup + 90;
                IslandLobby lobby = null;
                while ((!(lobby = Object.FindFirstObjectByType<IslandLobby>()) || Services.Session?.ActiveCamera == null) && Time.realtimeSinceStartup < deadline) yield return null;
                if (!lobby || !lobby.IsVR) throw new InvalidOperationException("XR lobby unavailable");
                var keyboardRig = DeadlyJenga.Presentation.PcSimulatedVR.Instance;
                if (keyboardRig) keyboardRig.enabled = false;
                yield return Wait(4);
                lobby.SetMenu(false);
                var view = Object.FindFirstObjectByType<IslandLobbyView>();
                Check(view, "Island lobby view present");
                if (!view) yield break;
                var player = lobby.Player;
                var eye = player.ViewCamera;
                player.Place(view.WardrobePosition + Vector3.right * 1.7f, Quaternion.identity);
                yield return Wait(.5f);
                typeof(IslandLobbyView).GetMethod("OpenMarinaDetail", Any).Invoke(view, new object[] { "style" });
                yield return Wait(1);
                bool open = (bool)typeof(IslandLobbyView).GetField("wardrobeOpen", Any).GetValue(view);
                Check(open, "Wardrobe opens in the headset from the style tablet");
                var fitting = (Camera)typeof(IslandLobbyView).GetField("fittingCamera", Any).GetValue(view);
                Check(!fitting, "No third-person fitting camera in the headset");
                Check(eye && eye.enabled && player.ViewCamera == eye, "The player's own XR eye camera keeps rendering");
                var panel = (RectTransform)typeof(IslandLobbyView).GetField("wardrobePanel", Any).GetValue(view);
                float reach = panel && eye ? Vector3.Distance(panel.position, eye.transform.position) : -1;
                Check(panel && panel.gameObject.activeInHierarchy && reach > 0 && reach < 2.5f, $"Wardrobe panel is shown within controller reach: {reach:F2} m");
                var mirror = (RectTransform)typeof(IslandLobbyView).GetField("marinaMirror", Any).GetValue(view);
                var texture = (RenderTexture)typeof(IslandLobbyView).GetField("wardrobeTexture", Any).GetValue(view);
                Check(mirror && mirror.gameObject.activeInHierarchy && texture && texture.IsCreated(), "Live world-space mirror shows the wardrobe preview");
                if (open) view.SetWardrobeOpen(false);
                yield return null;
                Check(eye && eye.enabled, "Eye camera still on after closing the wardrobe");
            }
            finally { SimRig.Stop(); }
        }
    }
}
