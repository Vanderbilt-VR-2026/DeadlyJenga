using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Gift shop Q64/Q65/Q66/Q70 in the real Lobby.unity Play Mode (desktop only, no headset or network claim):
    // cashier window glass, bright sign letters, bark on the gable, the coming-soon text and the hero suit annex.
    // Report: Logs/Validation/GiftShopChecks.txt. Stills: Logs/Validation/GiftShop/*.png.
    [InitializeOnLoad]
    public static class GiftShopChecks
    {
        const string Key = "GiftShopChecks";
        static string Report => ProjectPath.Report("GiftShopChecks.txt");
        static string Shots => Path.GetFullPath("Logs/Validation/GiftShop");
        static bool failed;

        static GiftShopChecks() { EditorApplication.playModeStateChanged += State; }

        [MenuItem("Tools/Deadly Jenga/Lobby/Check gift shop dressing")]
        public static void Run()
        {
            Directory.CreateDirectory(Shots);
            File.WriteAllText(Report, "Gift shop dressing, real Lobby.unity Play Mode, desktop only. No headset or network claim.\n");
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
                var go = new GameObject("Gift shop checks"); Object.DontDestroyOnLoad(go);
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
            MayhemMarina marina = null;
            while (!(marina = lobby.GetComponent<MayhemMarina>()) || !marina.Built)
            {
                if (Time.realtimeSinceStartup > deadline) throw new InvalidOperationException("Marina did not build");
                yield return null;
            }
            float settle = Time.realtimeSinceStartup + 4; while (Time.realtimeSinceStartup < settle) yield return null;
            lobby.SetMenu(false);
            var dressing = marina.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.EndsWith("Gift shop dressing"));
            Check(dressing, "Gift shop dressing root built (studio shop loaded)");
            if (!dressing)
            {
                Log("Studio shop present: " + marina.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Seaside Souvenirs (studio)"));
                yield break;
            }
            var visual = dressing.parent;

            // ---------- Q64: glass in the rear cashier window ----------
            var window = new Bounds(MayhemMarina.CashierWindowCenter, MayhemMarina.CashierWindowSize + Vector3.one * .04f);
            // The main Marina batches sit directly under the visual root and are named "Marina · <finish>".
            var glass = visual.Cast<Transform>().Where(t => t.name.StartsWith("Marina") && t.name.EndsWith(" Glass")).Select(t => t.GetComponent<MeshFilter>()).Where(f => f).ToArray();
            int inWindow = glass.Sum(f => f.sharedMesh.vertices.Count(v => window.Contains(visual.InverseTransformPoint(f.transform.TransformPoint(v)))));
            Check(inWindow >= 8, $"Cashier window has glass vertices ({inWindow})");
            var glassMaterial = glass.FirstOrDefault()?.GetComponent<Renderer>().sharedMaterial;
            Check(glass.Length == 1 && glassMaterial && glassMaterial.renderQueue >= 3000 && glassMaterial.shader.name.StartsWith("Universal Render Pipeline"),
                $"Window glass uses the one shared transparent URP glass batch ({glass.Length} batch, queue {glassMaterial?.renderQueue}, {glassMaterial?.shader.name})");
            var inside = visual.TransformPoint(new Vector3(16.3f, 4.1f, 4.1f));
            bool blocked = Physics.Raycast(inside, visual.right, out var hit, 1f);
            Check(blocked && Mathf.Abs(visual.InverseTransformPoint(hit.point).x - MayhemMarina.CashierWindowCenter.x) < .05f,
                $"Window glass is solid in the lobby collision (hit at {(blocked ? visual.InverseTransformPoint(hit.point).x.ToString("F3") : "none")})");

            // ---------- Q65: bright sign letters, halo, bark on the gables ----------
            float Glow(Material m) => m && m.IsKeywordEnabled("_EMISSION") ? m.GetColor("_EmissionColor").maxColorComponent : 0;
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            var neon = renderers.Select(r => r.sharedMaterial).FirstOrDefault(m => m && m.name == "Bent cyan neon glass");
            var shell = renderers.Select(r => r.sharedMaterial).FirstOrDefault(m => m && m.name == "SB Shell cream");
            var halo = renderers.Select(r => r.sharedMaterial).FirstOrDefault(m => m && m.name == "Cyan glass glow");
            Check(Glow(neon) >= 4f, $"CANDY / CLOTHES neon emission >= 4 ({Glow(neon):F2})");
            Check(Glow(shell) >= 1.5f, $"SUNRISE letters emissive >= 1.5 ({Glow(shell):F2})");
            Check(halo && halo.GetFloat("_Intensity") >= 1.5f, $"Neon halo panel intensity >= 1.5 ({(halo ? halo.GetFloat("_Intensity") : 0):F2})");
            var bark = dressing.Find("Gable bark staves")?.GetComponent<MeshFilter>();
            var barkMaterial = bark ? bark.GetComponent<Renderer>().sharedMaterial : null;
            var barkVerts = bark ? bark.sharedMesh.vertices : new Vector3[0];
            Check(barkMaterial && barkMaterial.GetTexture("_BaseMap")?.name == "GiftShopBark" && barkMaterial.GetTexture("_BumpMap")?.name == "GiftShopBarkNormal",
                "Gable staves use the bark albedo and groove normal map");
            int front = barkVerts.Count(v => v.x < 7.75f && v.y > 6.1f), back = barkVerts.Count(v => v.x > 16.95f && v.y > 6.1f);
            float span = barkVerts.Length > 0 ? barkVerts.Max(v => v.z) - barkVerts.Min(v => v.z) : 0;
            Check(front > 400 && back > 400 && span > 11.5f, $"Bark covers both D gables with grooved staves (front {front}, back {back} vertices, {span:F1} m wide)");
            Check(barkVerts.Length > 0 && barkVerts.Where(v => v.x < 7.75f).All(v => v.x > 7.715f),
                "Bark stays behind the front signs (no vertex in front of x = 7.715)");

            // ---------- Q66: coming-soon text ----------
            var texts = visual.GetComponentsInChildren<TextMesh>();
            var titles = texts.Where(t => t.text == MayhemMarina.ComingSoonTitle).ToArray();
            var notes = texts.Where(t => t.text == MayhemMarina.ComingSoonNote).ToArray();
            Check(MayhemMarina.ComingSoonTitle == "COMING\nSOON" &&
                  MayhemMarina.ComingSoonNote == "Accepting large unsolicited cash donations,\nloan forgiveness, and employment",
                "Coming-soon wording matches Evan's text, two lines each");
            Check(titles.Length == 2 && titles.All(t => t.fontStyle == FontStyle.Bold), $"Both sides show bold COMING / SOON ({titles.Length})");
            Check(notes.Length == 2 && notes.All(t => t.fontStyle == FontStyle.Normal), $"Both sides show the plain two-line note ({notes.Length})");
            Check(titles.Length == 2 && notes.Length == 2 && notes[0].transform.lossyScale.x < titles[0].transform.lossyScale.x * .8f &&
                  notes[0].transform.position.y < titles[0].transform.position.y, "Note is smaller and sits under the title");

            // ---------- Q70: hero suit annex paneling and tiki roof ----------
            Renderer Part(string name) => dressing.Find(name)?.GetComponent<Renderer>();
            var panels = Part("Hero annex teak paneling"); var timber = Part("Hero annex dark timber"); var roof = Part("Hero annex tiki roof");
            Check(panels && panels.sharedMaterial && panels.sharedMaterial.name == "SB Weathered teak planks" && timber && timber.sharedMaterial.name == "SB Dark timber",
                "Annex paneling reuses the shop's own teak and dark timber materials");
            Check(roof && roof.sharedMaterial.GetTexture("_BaseMap")?.name == "GiftShopThatch" && roof.sharedMaterial.GetTexture("_BumpMap"), "Annex roof uses the thatch texture and normal map");
            var loop = visual.Find("Hero suit vault loop");
            if (panels && roof && loop)
            {
                Bounds p = panels.bounds, r = roof.bounds;
                Check(p.Contains(new Vector3(loop.position.x, p.center.y, loop.position.z)) && p.size.y > 2.3f, $"Paneling wraps the hero suit housing (size {p.size})");
                Check(r.min.x <= p.min.x && r.max.x >= p.max.x && r.min.z <= p.min.z && r.max.z >= p.max.z && r.min.y >= p.max.y - .35f && r.max.y > p.max.y + .8f,
                    $"Tiki roof covers the annex footprint and rises over it (roof {r.min} to {r.max}, panels {p.min} to {p.max})");
            }
            else Check(false, "Annex parts and vault loop found");
            int calls = dressing.GetComponentsInChildren<Renderer>().Sum(x => x.sharedMaterials.Length);
            Check(calls <= 5, $"Dressing adds at most 5 draw calls ({calls})");

            // ---------- Stills ----------
            Directory.CreateDirectory(Shots);
            Capture(visual.TransformPoint(new Vector3(22.5f, 4.6f, 1.5f)), visual.TransformPoint(new Vector3(16.8f, 4.3f, 4.1f)), 55, "q64-cashier-window.png");
            Capture(visual.TransformPoint(new Vector3(.5f, 4.4f, 4.1f)), visual.TransformPoint(new Vector3(7.6f, 6.75f, 4.1f)), 62, "q65-front-gable-signs.png");
            Capture(visual.TransformPoint(new Vector3(23f, 6.4f, 4.1f)), visual.TransformPoint(new Vector3(16.9f, 6.9f, 4.1f)), 60, "q65-back-gable-bark.png");
            if (titles.Length > 0)
            {
                var t = titles[0].transform;
                Capture(t.position - t.forward * 1.25f + Vector3.up * .1f, t.position - t.up * .15f, 50, "q66-coming-soon.png");
            }
            Capture(visual.TransformPoint(new Vector3(21f, 6.2f, 19f)), visual.TransformPoint(new Vector3(13.4f, 3.6f, 12.5f)), 58, "q70-annex-roof.png");
            Capture(visual.TransformPoint(new Vector3(13.4f, 3.4f, 20.5f)), visual.TransformPoint(new Vector3(13.4f, 3.4f, 12.5f)), 60, "q70-annex-side.png");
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
