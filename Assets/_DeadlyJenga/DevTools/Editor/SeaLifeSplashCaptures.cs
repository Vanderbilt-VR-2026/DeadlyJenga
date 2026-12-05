using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyArt;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q99 picture sequences: the Marina beach humpback and dolphin pod leaping out of the sea and falling back in,
    // seen from the lobby shore (the player's spawn camera), from the moored Benchy's deck and from close by.
    // It only steers the sea life through its private timing fields, so the same fixture also records
    // "before" pictures on source that predates the Q99 splash fix. Desktop render only; no headset claim.
    // Batch entry: SeaLifeSplashCaptures.Run. Pictures: Logs/Captures/sealife-splashes-<before|after>/.
    [InitializeOnLoad]
    public static class SeaLifeSplashCaptures
    {
        const string Key = "SeaLifeSplashCaptures";
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static string Report => ProjectPath.Report("SeaLifeSplashCaptures.txt");
        static bool failed;

        static SeaLifeSplashCaptures() { EditorApplication.playModeStateChanged += State; }

        [MenuItem("Tools/Deadly Jenga/Lobby/Capture sea life splashes")]
        public static void Run()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "Q99 sea life splash pictures, real Lobby.unity Play Mode, desktop render only. No headset claim.\n");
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
                var go = new GameObject("Sea life splash captures"); Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                if (SessionState.GetBool(Key + "Legacy", false)) SessionState.SetBool(IslandLobby.LegacyLobbyPreference, true);
                bool bad = SessionState.GetBool(Key + "Failed", false);
                Log("COMPLETE " + (bad ? "FAIL" : "PASS"));
                int code = bad ? 2 : 0;
                if (SessionState.GetString("DJWarm.id", "") != "") { Directory.CreateDirectory("Logs/Warm"); File.WriteAllText("Logs/Warm/exit.txt", code.ToString()); }
                else if (Application.isBatchMode) EditorApplication.Exit(code);
            }
        }

        static void OnLog(string message, string stack, LogType kind)
        {
            if (kind is LogType.Error or LogType.Exception or LogType.Assert) { failed = true; Log("ERROR " + message + "\n" + stack); }
        }
        static void Log(string message) => File.AppendAllText(Report, message + "\n");

        static IEnumerator Guard()
        {
            var run = Captures();
            while (true)
            {
                bool next;
                try { next = run.MoveNext(); }
                catch (Exception e) { failed = true; Log("FAIL " + e); break; }
                if (!next) break;
                yield return run.Current;
            }
            Time.captureDeltaTime = 0;
            SessionState.SetBool(Key + "Failed", failed);
            EditorApplication.ExitPlaymode();
        }

        static object Get(object target, string field) => target.GetType().GetField(field, Fields)?.GetValue(target);
        static void Set(object target, string field, object value)
        {
            var info = target.GetType().GetField(field, Fields);
            if (info == null) throw new MissingFieldException(target.GetType().Name, field);
            info.SetValue(target, value);
        }

        static bool Busy(CandySeaLife sea) => (float)Get(sea, "dolphinStart") >= 0 || (float)Get(sea, "whaleStart") >= 0;
        static void Quiet(CandySeaLife sea) { Set(sea, "nextDolphins", 1e9f); Set(sea, "nextWhale", 1e9f); }

        static IEnumerator Captures()
        {
            Application.runInBackground = true; AudioListener.volume = 0;
            float deadline = Time.realtimeSinceStartup + 60; IslandLobby lobby;
            while (!(lobby = Object.FindFirstObjectByType<IslandLobby>()) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!lobby) throw new InvalidOperationException("Lobby did not load");
            CandySeaLife beach = null;
            while (!(beach = lobby.GetComponentsInChildren<CandySeaLife>(true).FirstOrDefault(s => s.name == "Marina ocean wildlife")))
            {
                if (Time.realtimeSinceStartup > deadline) throw new InvalidOperationException("Marina beach sea life did not build");
                yield return null;
            }
            float settle = Time.realtimeSinceStartup + 4; while (Time.realtimeSinceStartup < settle) yield return null;
            lobby.SetMenu(false);

            // Hold every flock still, then wait for anything already leaping to finish.
            var seas = Object.FindObjectsByType<CandySeaLife>(FindObjectsSortMode.None);
            foreach (var s in seas) Quiet(s);
            deadline = Time.realtimeSinceStartup + 20;
            while (seas.Any(Busy) && Time.realtimeSinceStartup < deadline) yield return null;

            string stage = typeof(CandySeaLife).GetField("whaleCrossing", Fields) != null ? "after" : "before";
            var player = Services.Session.ActiveCamera;
            var shore = player.transform.position;
            var centre = beach.transform.position;
            float far = (float)Get(beach, "far");
            var outward = shore - centre; outward.y = 0;
            if (outward.magnitude < 5) { outward = player.transform.forward; outward.y = 0; }
            outward.Normalize();
            var across = Vector3.Cross(Vector3.up, outward);
            Log($"INFO stage={stage} shore={shore} seaCentre={centre} far={far:F0} water={centre.y:F2} hidesWith={(Get(beach, "hideWith") as Transform)?.name}");

            // The moored Benchy's deck, if the lobby has it.
            var hull = lobby.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Moored Benchy");
            Vector3? deck = null;
            if (hull)
            {
                var parts = hull.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
                if (parts.Length > 0)
                {
                    var b = parts[0].bounds; foreach (var r in parts) b.Encapsulate(r.bounds);
                    deck = new Vector3(b.center.x, b.min.y + b.size.y * .55f + 1.6f, b.center.z);
                }
            }

            var output = new CaptureOutput("Sea life splashes " + stage, Path.Combine("Logs", "Captures", "sealife-splashes-" + stage));
            Time.captureDeltaTime = 1f / 72;

            // Humpback: launches about 1.4 s after it starts, belly-flops near 5 s, the slick lingers.
            var whaleAt = centre + outward * (far * 1.1f);
            yield return Sequence(beach, output, stage, "humpback", whaleAt, outward, across, shore, deck, 18,
                new[] { 1.3f, 1.8f, 2.4f, 2.8f, 3.8f, 4.9f, 5.2f, 5.7f, 7f, 10f });

            // Dolphin pod: crossing the view, launches near 0.8 s, lands near 2.9 s.
            var podFrom = centre + outward * (far * .95f) - across * 10;
            yield return Sequence(beach, output, stage, "dolphins", podFrom, outward, across, shore, deck, 7,
                new[] { .8f, .95f, 1.15f, 1.5f, 2.1f, 2.95f, 3.1f, 3.35f, 3.8f, 4.6f });

            Time.captureDeltaTime = 0;
            output.Finish(false);
        }

        static IEnumerator Sequence(CandySeaLife sea, CaptureOutput output, string stage, string animal, Vector3 at, Vector3 outward, Vector3 across,
            Vector3 shore, Vector3? deck, float frame, float[] times)
        {
            bool whale = animal == "humpback";
            if (whale) Set(sea, "nextWhale", Time.time); else Set(sea, "nextDolphins", Time.time);
            yield return null;
            float start = whale ? (float)Get(sea, "whaleStart") : (float)Get(sea, "dolphinStart") - .8f;
            // The sea life picks its own spot when it starts; move it to the spot the cameras watch.
            var local = sea.transform.InverseTransformPoint(at); local.y = 0;
            if (whale)
            {
                Set(sea, "whalePoint", local);
                Set(sea, "whaleYaw", Quaternion.LookRotation(sea.transform.InverseTransformDirection(across)));
                Set(sea, "nextWhale", 1e9f);
            }
            else
            {
                Set(sea, "dolphinFrom", local);
                Set(sea, "dolphinDir", sea.transform.InverseTransformDirection(across).normalized);
                Set(sea, "nextDolphins", 1e9f);
            }
            var focus = at + (whale ? Vector3.zero : across * 10) + Vector3.up * (frame * .3f);
            // Close view from the open-sea side, looking back toward the island.
            var close = focus + outward * (frame * 2f) + across * (frame * .7f) + Vector3.up * (frame * .25f - frame * .3f);
            Log($"INFO {animal}: breach at {at} ({Vector3.Distance(Flat(shore), Flat(at)):F0} m from the shore camera" +
                (deck.HasValue ? $", {Vector3.Distance(Flat(deck.Value), Flat(at)):F0} m from the Benchy deck)" : ", no Benchy deck found)"));
            for (int i = 0; i < times.Length; i++)
            {
                while (Time.time - start < times[i]) yield return null;
                string label = $"{animal} t={times[i]:F2}s";
                Shot(output, $"{stage}-{animal}-shore-{i:00}.png", label + " shore", shore, focus, 55);
                if (deck.HasValue) Shot(output, $"{stage}-{animal}-deck-{i:00}.png", label + " Benchy deck", deck.Value, focus, 55);
                Shot(output, $"{stage}-{animal}-close-{i:00}.png", label + " close", close, focus, 50);
            }
            float until = Time.realtimeSinceStartup + 20;
            while (Busy(sea) && Time.realtimeSinceStartup < until) yield return null;
            Set(sea, "nextDolphins", 1e9f); Set(sea, "nextWhale", 1e9f);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

        static void Shot(CaptureOutput output, string file, string label, Vector3 eye, Vector3 target, float fov)
        {
            var player = Services.Session.ActiveCamera;
            var go = new GameObject("Sea life splash camera"); var camera = go.AddComponent<Camera>();
            camera.enabled = false; camera.clearFlags = CameraClearFlags.Skybox; camera.fieldOfView = fov;
            camera.nearClipPlane = .1f; camera.farClipPlane = player ? player.farClipPlane : 1500; camera.allowHDR = true;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            var urp = camera.GetUniversalAdditionalCameraData(); urp.allowXRRendering = false;
            var source = player ? player.GetUniversalAdditionalCameraData() : null;
            urp.renderPostProcessing = source ? source.renderPostProcessing : true;
            urp.requiresDepthTexture = source && source.requiresDepthTexture;
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24); camera.targetTexture = rt; var old = RenderTexture.active;
            try
            {
                camera.Render(); RenderTexture.active = rt;
                var image = new Texture2D(w, h, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, w, h), 0, 0); image.Apply();
                string path = output.PathFor(file);
                File.WriteAllBytes(path, image.EncodeToPNG()); Object.Destroy(image);
                output.Add(path, label, "image", w, h);
                Log("CAPTURE FILE " + path);
            }
            finally { RenderTexture.active = old; camera.targetTexture = null; rt.Release(); Object.Destroy(rt); Object.Destroy(go); }
        }
    }
}
