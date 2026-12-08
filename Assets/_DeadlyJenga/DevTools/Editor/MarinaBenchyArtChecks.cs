using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Marina Benchy art pass in the real Lobby.unity Play Mode (desktop only, no headset or network claim):
    // the moored boat loads Blender's weighted normals, UVs and baked AO, uses the clear-coat candy template,
    // and keeps its Q52 scale and collision. Stills from the Q52 dock and side cameras.
    // Report: Logs/Validation/MarinaBenchyArtChecks.txt. Stills: Logs/Validation/MarinaBenchyArt/*.png.
    [InitializeOnLoad]
    public static class MarinaBenchyArtChecks
    {
        const string Key = "MarinaBenchyArtChecks";
        static string Report => ProjectPath.Report("MarinaBenchyArtChecks.txt");
        static string Shots => Path.GetFullPath("Logs/Validation/MarinaBenchyArt");
        static bool failed;

        static MarinaBenchyArtChecks() { EditorApplication.playModeStateChanged += State; }

        [MenuItem("Tools/Deadly Jenga/Lobby/Check Marina Benchy art")]
        public static void Run()
        {
            Directory.CreateDirectory(Shots);
            File.WriteAllText(Report, "Marina Benchy art pass, real Lobby.unity Play Mode, desktop only. No headset or network claim.\n");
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
                var go = new GameObject("Marina Benchy art checks"); Object.DontDestroyOnLoad(go);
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
        static void Check(bool pass, string what) { Log((pass ? "PASS " : "FAIL ") + what); if (!pass) failed = true; }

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

        static IEnumerator Checks()
        {
            Application.runInBackground = true; AudioListener.volume = 0;
            float deadline = Time.realtimeSinceStartup + 60; IslandLobby lobby;
            while (!(lobby = Object.FindFirstObjectByType<IslandLobby>()) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!lobby) throw new InvalidOperationException("Lobby did not load");
            Transform launch = null;
            while (!(launch = lobby.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Harbor launch")))
            {
                if (Time.realtimeSinceStartup > deadline) throw new InvalidOperationException("Moored Benchy art did not build");
                yield return null;
            }
            float settle = Time.realtimeSinceStartup + 4; while (Time.realtimeSinceStartup < settle) yield return null;
            lobby.SetMenu(false);
            var hull = lobby.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Moored Benchy");
            Check(hull && launch.IsChildOf(hull), "Moored Benchy art sits on the moored hull");
            if (hull)
            {
                Check(Mathf.Abs(hull.localScale.x - 2.5f) < .01f, $"Hull keeps its Q52 scale ({hull.localScale.x:F2})");
                int boxes = hull.GetComponentsInChildren<Collider>(true).Count(c => !c.isTrigger);
                Check(boxes >= 22, $"Hull keeps its collision ({boxes} solid colliders)");
                Log($"INFO hull local position {hull.localPosition}");
                var wake = hull.GetComponentsInChildren<MeshFilter>()
                    .FirstOrDefault(filter => filter.name.StartsWith("Moored Benchy bow", StringComparison.Ordinal));
                var water = ((IWorldQuery)lobby).WaterHeight(hull.position);
                if (wake && wake.sharedMesh)
                    Log($"INFO world-scale displacement {wake.sharedMesh.bounds.size}, crest y {wake.transform.position.y:F3}, water y {water:F3}");
                Check(wake && wake.sharedMesh && wake.sharedMesh.bounds.max.z > 4 &&
                    wake.sharedMesh.bounds.min.z < -9 && Mathf.Abs(wake.transform.position.y - water - .12f) < .016f,
                    "Moored boat shows separate bow and aft crests aligned to the Marina ocean");
            }

            var parts = launch.GetComponentsInChildren<MeshRenderer>(true);
            Check(parts.Length == 2, $"Boat has its white and red parts ({parts.Length})");
            int tris = 0;
            foreach (var r in parts)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh; var m = r.sharedMaterial;
                tris += mesh.triangles.Length / 3;
                Check(mesh.uv.Length == mesh.vertexCount && mesh.normals.Length == mesh.vertexCount, $"{mesh.name} carries Blender normals and UVs ({mesh.vertexCount} vertices)");
                Check(m && m.IsKeywordEnabled("_CLEARCOAT") && m.GetFloat("_ClearCoatMask") > .9f, $"{mesh.name} uses the clear-coat candy material ({m?.shader.name})");
                var ao = m ? m.GetTexture("_BaseMap") : null;
                Check(ao && ao.name == mesh.name + "AO", $"{mesh.name} has its baked AO map ({ao?.name})");
                Check(r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On && r.receiveShadows, $"{mesh.name} casts and receives shadows");
            }
            Check(tris > 0 && tris < 10000, $"Boat stays under 10k triangles ({tris})");

            // ---------- Stills (same cameras as the Q52 / boarding-step evidence, lobby-relative) ----------
            Directory.CreateDirectory(Shots);
            var o = lobby.transform.position;
            Capture(o + new Vector3(-25.6f, 2.6f, -22.6f), o + new Vector3(-22.6f, 1.0f, -26.5f), 50, "Marina-Benchy-Art-Dock.png", 2560, 1440);
            Capture(o + new Vector3(-6, 7, -44), o + new Vector3(-20.8f, 2.2f, -28.5f), 50, "Marina-Benchy-Art-Side.png", 2560, 1440);
            Capture(o + new Vector3(-14f, 2.4f, -36f), o + new Vector3(-20.8f, 2.6f, -28.5f), 50, "Marina-Benchy-Art-Close.png", 2560, 1440);
        }

        static void Capture(Vector3 eye, Vector3 target, float fov, string file, int w = 1440, int h = 900)
        {
            var go = new GameObject("Gift shop review camera"); var camera = go.AddComponent<Camera>();
            camera.enabled = false; camera.clearFlags = CameraClearFlags.Skybox; camera.fieldOfView = fov;
            camera.nearClipPlane = .05f; camera.farClipPlane = 900; camera.allowHDR = true;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            var urp = camera.GetUniversalAdditionalCameraData(); urp.renderPostProcessing = true; urp.allowXRRendering = false;
            var rt = new RenderTexture(w, h, 24); camera.targetTexture = rt; var old = RenderTexture.active;
            try
            {
                camera.Render(); RenderTexture.active = rt;
                var image = new Texture2D(w, h, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, w, h), 0, 0); image.Apply();
                string path = Path.Combine(Shots, file);
                File.WriteAllBytes(path, image.EncodeToPNG()); Object.Destroy(image);
                Log("CAPTURE FILE " + path);
            }
            finally { RenderTexture.active = old; rt.Release(); Object.Destroy(rt); Object.Destroy(go); }
        }
    }
}
