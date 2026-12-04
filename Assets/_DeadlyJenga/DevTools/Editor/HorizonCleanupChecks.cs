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
    // Q31 + Q33 horizon cleanup, from the real lobby: eye-height stills of the Marina lobby (4 directions),
    // then Cargo, Pileup, Circuit and Gingerbread launched through the lobby (4 directions each).
    // RunBefore only records stills; RunAfter also checks the soft far chain and the removed scenery.
    // Report: Logs/Validation/HorizonCleanupChecks-<stage>.txt. Each saved still is logged as CAPTURE FILE.
    [InitializeOnLoad]
    public static class HorizonCleanupChecks
    {
        const string Key = "HorizonCleanupChecks";
        const string ChainShader = "Candy Tropical/Far Horizon Strip";
        static readonly string[] Maps = { "castle", "block-spires", "tidal-circuit", "mode-gingerbread-kingdom" };
        static readonly string[] OldFarScenery = { "Offshore wooded bluff", "Outer northeast ridge", "Twin limestone headlands",
            "Western green ridge", "Southwest wooded islands", "Southern rock stack", "Southeast volcanic shore",
            "Candy island settlements", "Painted distant island chain and lighthouse", "Marina outer islands" };
        static string Stage => SessionState.GetString(Key + "Stage", "after");
        static bool After => Stage == "after";
        static string Report => ProjectPath.Report($"HorizonCleanupChecks-{Stage}.txt");
        static int failures;

        static HorizonCleanupChecks() => EditorApplication.playModeStateChanged += OnState;

        public static void RunBefore() => Start("before");
        public static void RunAfter() => Start("after");

        static void Start(string stage)
        {
            SessionState.SetString(Key + "Stage", stage);
            if (EditorApplication.isPlayingOrWillChangePlaymode || !ValidationRunGate.TryAcquire(Key))
                throw new InvalidOperationException("The Play Mode validation editor is busy.");
            File.WriteAllText(Report, $"Horizon cleanup ({stage}): lobby + {string.Join(", ", Maps)} at player eye height\n");
            SessionState.SetInt(Key + "Exit", 1);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failures = 0;
                var driver = new GameObject("Horizon cleanup checks");
                Object.DontDestroyOnLoad(driver);
                driver.AddComponent<ApprovedMapMatchDriver>().StartCoroutine(Run());
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            SessionState.SetBool(Key, false);
            ValidationRunGate.Release(Key);
            int code = SessionState.GetInt(Key + "Exit", 1);
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
            }
            else if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Line(string text) => File.AppendAllText(Report, text + "\n");
        static bool Check(bool pass, string detail)
        {
            if (!pass) failures++;
            Line((pass ? "PASS " : "FAIL ") + detail);
            return pass;
        }
        // Before-stage assertions are informational: the old scenery is expected there.
        static void Expect(bool pass, string detail) { if (After) Check(pass, detail); else Line("INFO " + detail + " = " + pass); }

        static IEnumerator Run()
        {
            Application.runInBackground = true;
            var steps = new System.Collections.Generic.Stack<IEnumerator>();
            steps.Push(Sequence());
            while (steps.Count > 0)
            {
                object step;
                try
                {
                    var top = steps.Peek();
                    if (!top.MoveNext()) { steps.Pop(); continue; }
                    step = top.Current;
                }
                catch (Exception e) { Check(false, e.ToString()); break; }
                if (step is IEnumerator child) steps.Push(child);
                else yield return step;
            }
            Line($"COMPLETE failures={failures}");
            SessionState.SetInt(Key + "Exit", failures == 0 ? 0 : 2);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Sequence()
        {
            yield return Lobby();
            foreach (var map in Maps) yield return Map(map);
        }

        static IEnumerator WaitForLobby()
        {
            float deadline = Time.realtimeSinceStartup + 60;
            while (Time.realtimeSinceStartup < deadline)
            {
                var lobby = IslandLobby.Current;
                var marina = lobby ? lobby.GetComponent<MayhemMarina>() : null;
                if (lobby && lobby.Player != null && lobby.Room && lobby.Room.Catalog && marina && marina.Built) yield break;
                yield return null;
            }
        }

        static IEnumerator Lobby()
        {
            yield return WaitForLobby();
            var lobby = IslandLobby.Current;
            var marina = lobby ? lobby.GetComponent<MayhemMarina>() : null;
            if (!Check(marina && marina.Built, "Marina lobby built")) yield break;
            lobby.SetMenu(false);
            yield return new WaitForSecondsRealtime(2);
            var plaza = marina.Anchor("Showtime plaza");
            var eye = (plaza ? plaza.position : marina.transform.position) + Vector3.up * 1.65f;
            foreach (int bearing in new[] { 0, 90, 180, 270 })
                Capture("lobby", bearing, eye, marina.transform.rotation * Quaternion.Euler(0, bearing, 0) * Vector3.forward, null);

            var renderers = marina.GetComponentsInChildren<MeshRenderer>(true);
            Expect(!renderers.Any(r => r.name == "Marina outer islands"), "Lobby 3D outer islands and candy towers removed");
            var chain = renderers.FirstOrDefault(r => r.name == "Marina distant island backdrop");
            var resorts = renderers.FirstOrDefault(r => r.name == "Painted candy resort islands");
            Expect(SoftStrip(chain) && Wraps(chain, marina.transform.position), "Lobby far chain is soft, alpha-blended and wraps 360 degrees");
            Expect(SoftStrip(resorts), "Lobby resort strips use the soft edge-faded shader");
            if (chain) Note("lobby chain", chain, eye);
        }

        static IEnumerator Map(string mapId)
        {
            yield return WaitForLobby();
            var lobby = IslandLobby.Current;
            if (!Check(lobby && lobby.Room && lobby.Room.Catalog, mapId + " lobby ready")) yield break;
            var room = lobby.Room;
            var catalog = room.Catalog;
            int mapIndex = Array.FindIndex(catalog.maps, map => map.id == mapId);
            if (!Check(mapIndex >= 0, mapId + " in catalog")) yield break;
            var entry = catalog.maps[mapIndex];
            var supported = catalog.modes.Where(mode => mode.available && entry.SupportsMode(mode.id)).ToArray();
            var selected = supported.FirstOrDefault(mode => mode.id == entry.recommendedMode) ?? supported.FirstOrDefault();
            if (!Check(selected != null, mapId + " playable mode")) yield break;
            int modeIndex = Array.IndexOf(catalog.modes, selected);
            room.SelectMode(modeIndex);
            float deadline = Time.realtimeSinceStartup + 10;
            while (room.ModeIndex != modeIndex && Time.realtimeSinceStartup < deadline) yield return null;
            room.SelectMap(mapIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while ((room.MapIndex != mapIndex || !room.CanLaunch) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!Check(room.MapIndex == mapIndex && room.CanLaunch, mapId + " can launch")) yield break;
            var setup = room.Setup;
            setup.population = 1;
            setup.hands = 0;
            setup.rules.healthEnabled = false;
            setup.rules.deathEnabled = false;
            setup.rules.countdownSeconds = 0;
            setup.rules.automaticDisasters = false;
            setup.rules.roundSeconds = 600;
            room.ConfigureSetup(setup);
            yield return null;
            room.Launch();

            CastlePlaySession session = null;
            deadline = Time.realtimeSinceStartup + 180;
            while (Time.realtimeSinceStartup < deadline)
            {
                session = Services.Session as CastlePlaySession;
                if (session && session.Modes && session.Survivor() && Services.World?.Blocks?.Count > 0 && MatchSetup.MapId == mapId) break;
                yield return null;
            }
            if (Check(session && session.Survivor() && Services.World != null && MatchSetup.MapId == mapId, mapId + " match loaded"))
            {
                session.SetMenu(false);
                yield return new WaitForSecondsRealtime(3);
                var player = session.Survivor();
                var eye = player.transform.position + Vector3.up * 1.6f;
                var hidden = player.GetComponentsInChildren<Renderer>(true).Where(r => !r.forceRenderingOff).ToArray();
                // Menus that may still be open would cover the horizon; hide them only for the stills.
                session.SetMenu(false);
                var panels = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.enabled && c.renderMode != RenderMode.ScreenSpaceOverlay).ToArray();
                foreach (var r in hidden) r.forceRenderingOff = true;
                foreach (var c in panels) c.enabled = false;
                try
                {
                    foreach (int bearing in new[] { 0, 90, 180, 270 })
                        Capture(mapId, bearing, eye, Quaternion.Euler(0, bearing, 0) * Vector3.forward, session.ActiveCamera);
                }
                finally
                {
                    foreach (var r in hidden) if (r) r.forceRenderingOff = false;
                    foreach (var c in panels) if (c) c.enabled = true;
                }
                CheckMap(mapId, eye);
            }
            if (session && session.Modes) session.Modes.ReturnToLobby();
            deadline = Time.realtimeSinceStartup + 60;
            while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline) yield return null;
            Check(IslandLobby.Current && Services.Session is IslandLobby, mapId + " returned to lobby");
        }

        static void CheckMap(string mapId, Vector3 eye)
        {
            var all = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            var old = all.Where(r => OldFarScenery.Contains(r.name)).Select(r => r.name).Distinct().ToArray();
            if (mapId == "mode-gingerbread-kingdom")
            {
                var spruce = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).FirstOrDefault(t => t.name == "Snow-laden spruce groups");
                var art = spruce ? spruce.GetComponentInChildren<MeshRenderer>() : null;
                Line($"INFO gingerbread spruce art materials: {(art ? string.Join(", ", art.sharedMaterials.Select(m => m ? m.name : "none")) : "missing")}");
                var mesh = art ? art.GetComponent<MeshFilter>().sharedMesh : null;
                Expect(mesh && mesh.subMeshCount == 3, $"Gingerbread outskirt settlements removed: spruce art keeps only cocoa, snow and spruce ({(mesh ? mesh.subMeshCount : -1)} parts)");
                Expect(RenderSettings.fog && RenderSettings.fogColor.b > .3f && RenderSettings.fogEndDistance <= 260,
                    $"Gingerbread forest fades into blue snow haze (fog {RenderSettings.fogColor}, {RenderSettings.fogStartDistance:0}-{RenderSettings.fogEndDistance:0} m)");
                return;
            }
            Expect(old.Length == 0, "Close 3D far islands and candy settlements removed" + (old.Length > 0 ? ": " + string.Join(", ", old) : ""));
            var chain = all.FirstOrDefault(r => r.name.StartsWith("Far painted island chain"));
            Expect(SoftStrip(chain) && Wraps(chain, eye), mapId + " soft painted far chain wraps 360 degrees");
            if (chain) Note(mapId + " chain", chain, eye);
            var coast = all.FirstOrDefault(r => r.name.StartsWith("Waterpark outer coast"));
            if (coast) Expect(SoftStrip(coast), mapId + " approved outer-coast strips use the soft shader");
            if (mapId == "tidal-circuit" && chain)
                Expect(chain.sharedMaterial.GetFloat("_Haze") > .1f, "Circuit chain is fainter than the island maps");
        }

        static bool SoftStrip(Renderer r) =>
            r && r.sharedMaterial && r.sharedMaterial.shader.name == ChainShader && r.sharedMaterial.shader.isSupported &&
            r.sharedMaterial.renderQueue >= 2501 && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off &&
            !r.GetComponent<Collider>() && r.GetComponents<MonoBehaviour>().Length == 0;

        // True when the strip's vertices leave no bearing gap wider than 6 degrees around the given point.
        static bool Wraps(Renderer r, Vector3 center)
        {
            if (!r) return false;
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            if (!mesh || !mesh.isReadable) return false;
            var bearings = mesh.vertices.Select(v => r.transform.TransformPoint(v) - center)
                .Select(d => Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360)).OrderBy(b => b).ToArray();
            float gap = 360 - bearings[bearings.Length - 1] + bearings[0];
            for (int i = 1; i < bearings.Length; i++) gap = Mathf.Max(gap, bearings[i] - bearings[i - 1]);
            return gap < 6;
        }

        static void Note(string label, Renderer r, Vector3 eye)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            var points = mesh.vertices.Select(v => r.transform.TransformPoint(v)).ToArray();
            float near = points.Min(p => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(eye.x, eye.z)));
            float far = points.Max(p => Vector3.Distance(p, eye));
            Line($"INFO {label}: {mesh.triangles.Length / 3} triangles, 1 draw, queue {r.sharedMaterial.renderQueue}, nearest {near:0} m, farthest {far:0} m from the eye");
            if (After) Check(far < 695, $"{label} stays inside the 700 m player far clip ({far:0} m)");
        }

        static void Capture(string scene, int bearing, Vector3 eye, Vector3 forward, Camera reference)
        {
            var go = new GameObject("Horizon cleanup camera");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false; cam.clearFlags = CameraClearFlags.Skybox; cam.fieldOfView = 75;
            cam.nearClipPlane = .1f; cam.farClipPlane = reference ? Mathf.Min(reference.farClipPlane, 700) : 700;
            cam.stereoTargetEye = StereoTargetEyeMask.None; cam.allowHDR = true;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.requiresDepthTexture = true; data.allowXRRendering = false;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up).normalized));
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            var previous = RenderTexture.active;
            try
            {
                cam.Render();
                RenderTexture.active = rt;
                var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                image.Apply();
                string path = Path.GetFullPath(ProjectPath.Report($"Horizon-{Stage}-{scene}-eye-{bearing:000}.png"));
                File.WriteAllBytes(path, image.EncodeToPNG());
                Object.Destroy(image);
                Line("CAPTURE FILE " + path);
            }
            finally
            {
                RenderTexture.active = previous; cam.targetTexture = null; rt.Release();
                Object.Destroy(rt); Object.Destroy(go);
            }
        }
    }
}
