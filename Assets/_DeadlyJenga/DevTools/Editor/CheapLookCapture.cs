using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Before/after stills for the cheap look pass. Every view is rendered twice from the same camera in the
    // same frame: look grade off (before) and on (after). Lobby, then each map launched from the real lobby.
    // Editor desktop renders at Quest-like settings (LDR target), not headset captures.
    [InitializeOnLoad]
    public static class CheapLookCapture
    {
        const string Key = "CheapLookCapture";
        const int Width = 1600, Height = 900;
        static readonly string[] Maps = { "castle", "mode-walled-castle" };
        static readonly string[] Shaders = { "Candy Tropical/Ocean", "Candy Tropical/Sand", "Candy Tropical/Molded Plastic" };
        static string Report => ProjectPath.Report("CheapLookCapture.txt");
        static string Folder => Path.GetFullPath(Path.Combine("Logs", "Captures", "CheapLook"));
        static int failures;
        static string context;

        static CheapLookCapture() => EditorApplication.playModeStateChanged += OnState;

        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !ValidationRunGate.TryAcquire(Key))
                throw new InvalidOperationException("The Play Mode validation editor is busy.");
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Report, "Cheap look pass stills. Each view: grade 0 (before) and grade 1 (after), same camera, same frame. " +
                "Desktop Editor, LDR target, not a headset capture.\n");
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
                context = "startup";
                var driver = new GameObject("Cheap look capture");
                Object.DontDestroyOnLoad(driver);
                driver.AddComponent<ApprovedMapMatchDriver>().StartCoroutine(Guarded(RunAll()));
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

        static bool Check(bool pass, string detail)
        {
            if (!pass) failures++;
            File.AppendAllText(Report, $"{(pass ? "PASS" : "FAIL")} [{context}] {detail}\n");
            return pass;
        }

        static void Note(string detail) => File.AppendAllText(Report, $"INFO [{context}] {detail}\n");

        // Runs nested coroutines and turns an exception into a FAIL line instead of a stuck run.
        static IEnumerator Guarded(IEnumerator root)
        {
            var steps = new System.Collections.Generic.Stack<IEnumerator>();
            steps.Push(root);
            while (steps.Count > 0)
            {
                object step;
                try
                {
                    var top = steps.Peek();
                    if (!top.MoveNext()) { steps.Pop(); continue; }
                    step = top.Current;
                }
                catch (Exception e)
                {
                    Check(false, e.ToString());
                    break;
                }
                if (step is IEnumerator child) steps.Push(child);
                else yield return step;
            }
            CandyLookGrade.Strength = CandyLookGrade.Default;
            Note($"COMPLETE failures={failures}");
            SessionState.SetInt(Key + "Exit", failures == 0 ? 0 : 2);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator RunAll()
        {
            Application.runInBackground = true;
            Check(Mathf.Approximately(Shader.GetGlobalFloat("_DJLookGrade"), 1f), "look grade is on by default at play start");
            context = "lobby";
            float deadline = Time.realtimeSinceStartup + 40;
            IslandLobby lobby = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                lobby = IslandLobby.Current;
                if (lobby && lobby.Player != null && lobby.Room && lobby.Room.Catalog && Services.Session?.ActiveCamera) break;
                yield return null;
            }
            if (!Check(lobby && Services.Session?.ActiveCamera, "lobby ready")) yield break;
            yield return new WaitForSecondsRealtime(3);
            var eye = Services.Session.ActiveCamera.transform;
            var flat = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            if (flat.sqrMagnitude < .1f) flat = Vector3.forward;
            Shoot("wide", eye.position - flat * 14 + Vector3.up * 7, eye.position + flat * 12);
            Shoot("high", eye.position - flat * 30 + Vector3.up * 18, eye.position + flat * 20);

            foreach (var map in Maps) yield return Map(map);
        }

        static IEnumerator Map(string mapId)
        {
            context = mapId;
            var room = IslandLobby.Current ? IslandLobby.Current.Room : null;
            if (!Check(room && room.Catalog, "lobby room ready")) yield break;
            var catalog = room.Catalog;
            int mapIndex = Array.FindIndex(catalog.maps, map => map.id == mapId);
            if (!Check(mapIndex >= 0, "map in catalog")) yield break;
            var entry = catalog.maps[mapIndex];
            var supported = catalog.modes.Where(mode => mode.available && entry.SupportsMode(mode.id)).ToArray();
            var selected = supported.FirstOrDefault(mode => mode.id == entry.recommendedMode) ?? supported.FirstOrDefault();
            if (!Check(selected != null, "playable mode")) yield break;
            int modeIndex = Array.IndexOf(catalog.modes, selected);
            room.SelectMode(modeIndex);
            float deadline = Time.realtimeSinceStartup + 10;
            while (room.ModeIndex != modeIndex && Time.realtimeSinceStartup < deadline) yield return null;
            room.SelectMap(mapIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while ((room.MapIndex != mapIndex || !room.CanLaunch) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!Check(room.MapIndex == mapIndex && room.CanLaunch, "can launch")) yield break;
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
            deadline = Time.realtimeSinceStartup + 240;
            while (Time.realtimeSinceStartup < deadline)
            {
                session = Services.Session as CastlePlaySession;
                if (session && session.Modes && session.Survivor() && Services.World?.Blocks?.Count > 0 &&
                    session.Modes.Frame?.phase == RoundPhase.Playing) break;
                yield return null;
            }
            if (!Check(session && session.Survivor() && Services.World?.Blocks?.Count > 0 && MatchSetup.MapId == mapId, "match playing"))
                yield break;
            session.SetMenu(false);
            var arrival = session.GetComponent<PlayerSpawnArrival>();
            deadline = Time.realtimeSinceStartup + 60;
            while (((arrival && arrival.Active) || !session.Survivor().Grounded) && Time.realtimeSinceStartup < deadline) yield return null;
            yield return new WaitForSecondsRealtime(3);

            var world = Services.World;
            var eye = session.ActiveCamera.transform;
            Note($"world center={world.Center} top={world.TopHeight:0.0} radius={world.Radius:0.0} blocks={world.Blocks.Count}");
            var target = new Vector3(world.Center.x, Mathf.Lerp(world.Center.y, world.TopHeight, .4f), world.Center.z);
            // Player eye turned toward the castle (UI layer hidden so an open menu does not cover it).
            Shoot("eye", eye.position, new Vector3(target.x, eye.position.y, target.z));
            var side = new Vector3(.75f, .5f, -1f).normalized;
            Shoot("overview", target + side * Mathf.Max(25, world.Radius * 2.4f), target);
            var outward = Vector3.ProjectOnPlane(eye.position - world.Center, Vector3.up).normalized;
            if (outward.sqrMagnitude < .1f) outward = Vector3.right;
            float water = world.WaterHeight(world.Center);
            // From the sea looking back at the island, then along the sea to the horizon.
            var boat = world.Center + outward * (world.Radius + 14);
            boat.y = water + 3;
            Shoot("from-sea", boat, target);
            var along = Quaternion.Euler(0, 70, 0) * outward;
            Shoot("horizon", boat, boat + along * 100 + Vector3.up * 2);

            session.Modes.ReturnToLobby();
            deadline = Time.realtimeSinceStartup + 60;
            while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline) yield return null;
            Check(IslandLobby.Current, "returned to lobby");
        }

        // Renders one view with the grade off then on, and lists the graded shaders it can see.
        static void Shoot(string view, Vector3 position, Vector3 lookAt)
        {
            var source = Services.Session.ActiveCamera;
            var go = new GameObject("Cheap look camera");
            var camera = go.AddComponent<Camera>();
            camera.CopyFrom(source);
            camera.enabled = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.fieldOfView = 70;
            camera.cullingMask &= ~(1 << LayerMask.NameToLayer("UI"));
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position, Vector3.up));
            var planes = GeometryUtility.CalculateFrustumPlanes(camera);
            var target = new RenderTexture(Width, Height, 24);
            target.Create();
            camera.targetTexture = target;
            var pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            string name = context + "-" + view;
            try
            {
                camera.Render();  // first render warms up anything streamed in, so before and after match
                foreach (var (grade, tag) in new[] { (0f, "before"), (1f, "after") })
                {
                    CandyLookGrade.Strength = grade;
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    pixels.Apply();
                    string file = Path.Combine(Folder, $"{name}-{tag}.png");
                    File.WriteAllBytes(file, pixels.EncodeToPNG());
                    Note($"STILL {file}");
                }
            }
            finally
            {
                CandyLookGrade.Strength = CandyLookGrade.Default;
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(pixels);
                Object.Destroy(go);
            }

            var seen = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && GeometryUtility.TestPlanesAABB(planes, r.bounds))
                .SelectMany(r => r.sharedMaterials.Where(m => m && m.shader).Select(m => m.shader.name)).ToList();
            string graded = string.Join(", ", Shaders.Select(s => $"{s.Split('/').Last()}={seen.Count(n => n == s)}"));
            Note($"VIEW {name} pos={position} look={lookAt} materials={seen.Count} graded: {graded}");
        }
    }
}
