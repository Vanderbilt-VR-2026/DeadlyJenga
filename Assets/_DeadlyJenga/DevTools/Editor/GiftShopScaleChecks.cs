using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Gift shop Q27 in the real Lobby.unity Play Mode (desktop only, no headset or network claim):
    // interior props, display figures and suit pods are player scale (0.85 m players), the building is not,
    // lobby collision still holds, and where the Q46 hanger and the shop residents stand.
    // Report: Logs/Validation/GiftShopScaleChecks.txt. Stills: Logs/Validation/GiftShopScale/*.png.
    [InitializeOnLoad]
    public static class GiftShopScaleChecks
    {
        const string Key = "GiftShopScaleChecks";
        static string Report => ProjectPath.Report("GiftShopScaleChecks.txt");
        static string Shots => Path.GetFullPath("Logs/Validation/GiftShopScale");
        static bool failed;

        static GiftShopScaleChecks() { EditorApplication.playModeStateChanged += State; }

        [MenuItem("Tools/Deadly Jenga/Lobby/Check gift shop scale")]
        public static void Run()
        {
            Directory.CreateDirectory(Shots);
            File.WriteAllText(Report, "Gift shop scale (Q27), real Lobby.unity Play Mode, desktop only. No headset or network claim.\n");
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
                var go = new GameObject("Gift shop scale checks"); Object.DontDestroyOnLoad(go);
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
            Check(dressing, "Studio gift shop loaded");
            if (!dressing) yield break;
            var visual = dressing.parent;
            const float Floor = 1.89f;
            var playerCapsule = lobby.Player?.gameObject.GetComponent<CharacterController>();
            if (!playerCapsule) throw new InvalidOperationException("Lobby player capsule missing");
            float playerHeight = playerCapsule.height * playerCapsule.transform.lossyScale.y;
            Log($"Live lobby player capsule height {playerHeight:F3} m");
            // Shop interior in the shop's own coordinates (walls at x 7.95 / 16.75, z -1.8 / 10).
            bool InShop(Vector3 local) => local.x > 7.95f && local.x < 16.75f && local.z > -1.8f && local.z < 10f;

            // ---------- Building keeps its size ----------
            Check(Hit(visual, new Vector3(8.7f, 2.5f, 4.1f), Vector3.down, 1, out var floorHit) && Mathf.Abs(floorHit - Floor) < .05f,
                $"Shop floor still walkable at the entrance (top {floorHit:F3})");
            Check(Hit(visual, new Vector3(16.3f, 4.1f, 4.1f), Vector3.right, 1, out _), "Back wall / cashier window still solid");

            // ---------- Props: collision tops ----------
            void Top(string what, float x, float z, float most)
            {
                bool hit = Hit(visual, new Vector3(x, 4.5f, z), Vector3.down, 3, out var y);
                Check(hit && y - Floor < most && y - Floor > .05f, $"{what} collision top {(y - Floor):F2} m above the floor (under {most} m)");
            }
            Top("Checkout counter", 15.2f, 4.1f, .6f);
            Top("Centrepiece", 12.15f, 4.1f, .55f);
            Top("Table south", 10.35f, .8f, .5f);
            Top("Table north", 10.35f, 7.4f, .5f);
            Top("Glass case", 13.95f, .7f, .55f);
            Check(Hit(visual, new Vector3(14f, 2.1f, 4.1f), Vector3.right, 2, out _), "Counter front is solid at player height");

            // ---------- Props: visible mesh tops ----------
            var studioRoot = marina.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Seaside Souvenirs (studio)") ?? visual;
            var batches = studioRoot.GetComponentsInChildren<MeshFilter>()
                .Where(f => f.sharedMesh && f.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled &&
                    f.name.StartsWith("S", StringComparison.Ordinal)).ToArray();
            var shopVertices = batches.SelectMany(f => VisibleVertices(f.sharedMesh)
                .Select(v => visual.InverseTransformPoint(f.transform.TransformPoint(v)))).ToArray();
            var ceilingVertices = shopVertices.Where(p => p.x > 10.8f && p.x < 13.9f && p.z > 2.2f && p.z < 6.2f &&
                p.y >= 5.9f && p.y <= 6.2f).ToArray();
            float ceiling = ceilingVertices.Length > 0 ? ceilingVertices.Max(p => p.y) : 0;
            Check(Mathf.Abs(ceiling - 6.06f) < .025f && ceilingVertices.Length >= 32,
                $"Rendered central ceiling remains at its authored height ({ceiling:F3})");
            void MeshTop(string what, float x0, float x1, float z0, float z1, float most)
            {
                float top = shopVertices.Where(p => p.x > x0 && p.x < x1 && p.z > z0 && p.z < z1 && p.y > 1.8f && p.y < 4.9f)
                    .Select(p => p.y - Floor).DefaultIfEmpty().Max();
                Check(top > .1f && top < most, $"{what} art stands {top:F2} m tall (under {most} m, player {playerHeight:F2} m)");
            }
            Check(batches.Length > 20 && shopVertices.Length > 1000,
                $"Rendered Studio art supplies {shopVertices.Length} referenced vertices across {batches.Length} batches");
            MeshTop("Counter", 14.8f, 15.6f, 2.4f, 5.8f, .8f);
            MeshTop("Centrepiece", 11.2f, 13.1f, 2.7f, 5.5f, 1f);
            MeshTop("Table south", 10f, 10.7f, .2f, 1.4f, .8f);
            MeshTop("Table north", 10f, 10.7f, 6.8f, 8f, .8f);
            MeshTop("Glass case", 13.7f, 14.2f, .2f, 1.2f, .7f);
            MeshTop("Window display south", 8.1f, 8.9f, -.5f, 1.8f, 1f);
            MeshTop("Window display north", 8.1f, 8.9f, 6.5f, 8.4f, 1f);

            // ---------- Display figures and suit pods ----------
            var figures = marina.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name == "Display mannequin" || t.name == "Hanging display avatar")
                .Select(t => (t, b: Bounds(t))).Where(x => x.b.size.y > 0).ToArray();
            var inShop = figures.Where(x => InShop(visual.InverseTransformPoint(x.b.center))).ToArray();
            var bodies = inShop.Where(x => x.b.size.y > .4f).ToArray();
            float tallest = bodies.Length > 0 ? bodies.Max(x => x.b.size.y) : 0;
            Check(bodies.Length >= 8 && tallest <= 1f, $"{bodies.Length} display figures in the shop, tallest {tallest:F2} m (player {playerHeight:F2} m)");
            foreach (var x in bodies) Log($"  figure {x.t.name} at {visual.InverseTransformPoint(x.b.center)} height {x.b.size.y:F2}");
            var heads = inShop.Where(x => x.b.size.y <= .4f).ToArray();
            Check(heads.Length == 0 || heads.Max(x => x.b.size.y) < .3f, $"{heads.Length} hat heads, largest {(heads.Length > 0 ? heads.Max(x => x.b.size.y) : 0):F2} m");
            var pods = visual.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Suit pod ")).ToArray();
            Check(pods.Length > 0 && pods.All(p => Mathf.Abs(p.lossyScale.y - visual.lossyScale.y * .5f) < .01f), $"{pods.Length} hero suit pods at half scale");
            var podFigures = figures.Where(x => pods.Any(p => x.t.IsChildOf(p))).ToArray();
            Check(podFigures.Length > 0 && podFigures.All(x => x.b.size.y <= 1f), $"Suit pod figures player sized (tallest {(podFigures.Length > 0 ? podFigures.Max(x => x.b.size.y) : 0):F2} m)");

            // ---------- Q46 hanger (owned by the lobby-props lane) ----------
            var shift = typeof(MayhemMarina).GetField("BeachGearShift", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Log("INFO Q46 clothes rack (style stage) at " + MayhemMarina.Wardrobe + (shift != null ? ", beach gear shift " + shift.GetValue(null) : ", lobby-props BeachGearShift not in this branch"));
            int crowd = figures.Count(x => Vector3.Distance(visual.InverseTransformPoint(x.b.center), MayhemMarina.Wardrobe) < 3f);
            Log($"INFO Display figures within 3 m of the rack: {crowd}");

            // ---------- Shop residents (Characters lane) ----------
            foreach (var role in new[] { "Cashier", "Worker" })
            {
                var resident = lobby.transform.Find("Marina resident " + role);
                Check(resident && InShop(visual.InverseTransformPoint(resident.position)), role + " remains at its shop station");
                if (!resident) continue;
                float modelHeight = Bounds(resident).size.y;
                var collider = resident.GetComponent<CapsuleCollider>();
                float contactHeight = collider ? collider.bounds.size.y : 0;
                Check(modelHeight >= .72f * playerHeight && modelHeight <= 1.18f * playerHeight,
                    $"{role} render height {modelHeight:F2} m at player scale ({playerHeight:F2} m)");
                var body = resident.GetComponent<Rigidbody>();
                Check(collider && body && body.isKinematic && contactHeight > .55f * modelHeight &&
                    contactHeight <= modelHeight && Mathf.Abs(collider.bounds.min.y - resident.position.y) < .03f,
                    $"{role} contact hull follows its scaled body ({contactHeight:F2} m) with grounded base");
            }

            // ---------- Lighting ----------
            foreach (var light in visual.GetComponentsInChildren<Light>(true).Where(l => InShop(visual.InverseTransformPoint(l.transform.position))))
                Log($"INFO light {light.name} {light.type} intensity {light.intensity:F2} range {light.range:F1} at {visual.InverseTransformPoint(light.transform.position)}");

            // ---------- Stills ----------
            Directory.CreateDirectory(Shots);
            Capture(visual.TransformPoint(new Vector3(8.4f, 2.75f, 4.1f)), visual.TransformPoint(new Vector3(15f, 2.2f, 4.1f)), 70, "q27-entrance-eye.png");
            Capture(visual.TransformPoint(new Vector3(9f, 2.75f, 9.3f)), visual.TransformPoint(new Vector3(14f, 2.2f, 1f)), 70, "q27-corner-north.png");
            Capture(visual.TransformPoint(new Vector3(16.2f, 2.75f, 9.3f)), visual.TransformPoint(new Vector3(9f, 2.2f, 0f)), 70, "q27-corner-back.png");
            Capture(visual.TransformPoint(new Vector3(12f, 5.6f, 8.8f)), visual.TransformPoint(new Vector3(12.5f, 1.9f, 2f)), 75, "q27-overview.png");
            var counterEye = visual.TransformPoint(new Vector3(13.2f, 2.75f, 4.1f));
            Capture(counterEye, visual.TransformPoint(new Vector3(16f, 2.4f, 4.1f)), 65, "q27-counter.png");
            Capture(visual.TransformPoint(MayhemMarina.Wardrobe + new Vector3(3.5f, 1.2f, 2.5f)), visual.TransformPoint(MayhemMarina.Wardrobe + Vector3.up * .6f), 60, "q46-rack.png");
        }

        static bool Hit(Transform visual, Vector3 local, Vector3 dir, float distance, out float y)
        {
            bool hit = Physics.Raycast(visual.TransformPoint(local), visual.TransformDirection(dir), out var info, distance * visual.lossyScale.y, ~0, QueryTriggerInteraction.Ignore);
            var p = hit ? visual.InverseTransformPoint(info.point) : Vector3.zero;
            y = dir.y != 0 ? p.y : p.x;
            return hit;
        }

        static IEnumerable<Vector3> VisibleVertices(Mesh mesh)
        {
            using var access = MeshUtility.AcquireReadOnlyMeshData(mesh);
            var data = access[0];
            using var vertices = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
            data.GetVertices(vertices);
            var used = new bool[data.vertexCount];
            for (int slot = 0; slot < data.subMeshCount; slot++)
            {
                var surface = data.GetSubMesh(slot);
                using var indices = new NativeArray<int>(surface.indexCount, Allocator.Temp);
                data.GetIndices(indices, slot);
                for (int i = 0; i < indices.Length; i++)
                {
                    int vertex = indices[i];
                    if (used[vertex]) continue;
                    used[vertex] = true;
                    yield return vertices[vertex];
                }
            }
        }

        static Bounds Bounds(Transform root)
        {
            var bounds = new Bounds();
            bool started = false;
            var baked = new Mesh();
            try
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>().Where(r => r.enabled))
                {
                    Mesh mesh;
                    if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
                    {
                        skin.BakeMesh(baked);
                        mesh = baked;
                    }
                    else if (renderer is MeshRenderer && renderer.TryGetComponent<MeshFilter>(out var filter))
                        mesh = filter.sharedMesh;
                    else continue;
                    if (!mesh || mesh.vertexCount == 0) continue;
                    foreach (var vertex in VisibleVertices(mesh))
                    {
                        var world = renderer.transform.TransformPoint(vertex);
                        if (started) bounds.Encapsulate(world);
                        else { bounds = new Bounds(world, Vector3.zero); started = true; }
                    }
                }
                return bounds;
            }
            finally { Object.Destroy(baked); }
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
