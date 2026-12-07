using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q99 (Quest playtest): leaping sea animals showed no impact on the ocean going out or coming back in.
    // In the real Lobby.unity Marina this drives a leap for every sea animal type (hand-built dolphin pod and
    // humpback, the four authored dolphins, Sunveil and Polaris in all three whale actions) and checks that each
    // animal rises out of the water and falls back in, with a splash, ripple ring, water sheets and foam patch
    // spawned at both surface crossings within 0.3 m of the waterline; that the splash pools use mobile-safe
    // shaders with no lights, shadows or camera depth; and that a splash allocates nothing after warm-up.
    // Time runs at a fixed 72 Hz (Quest frame rate). Desktop only; no headset claim.
    // Batch entry: SeaLifeSplashChecks.Run. Report: Logs/Validation/SeaLifeSplashChecks.txt.
    [InitializeOnLoad]
    public static class SeaLifeSplashChecks
    {
        const string Key = "SeaLifeSplashChecks";
        static string Report => ProjectPath.Report("SeaLifeSplashChecks.txt");
        static int checks, failures;
        static string Pictures => Path.GetFullPath(Path.Combine("Logs", "Validation", "SeaLifeSplashReview"));

        static SeaLifeSplashChecks() { EditorApplication.playModeStateChanged += State; }

        [MenuItem("Tools/Deadly Jenga/Lobby/Check sea life splashes")]
        public static void Run()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "Ocean wildlife splashes, real Lobby.unity, fixed 72 Hz desktop Play Mode. No physical headset.\n");
            Directory.CreateDirectory(Pictures);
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
                checks = failures = 0;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("Sea life splash checks"); Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                if (SessionState.GetBool(Key + "Legacy", false)) SessionState.SetBool(IslandLobby.LegacyLobbyPreference, true);
                bool bad = SessionState.GetBool(Key + "Failed", false);
                int code = bad ? 2 : 0;
                if (SessionState.GetString("DJWarm.id", "") != "") { Directory.CreateDirectory("Logs/Warm"); File.WriteAllText("Logs/Warm/exit.txt", code.ToString()); }
                else if (Application.isBatchMode) EditorApplication.Exit(code);
            }
        }

        static void OnLog(string message, string stack, LogType kind)
        {
            if (kind is LogType.Error or LogType.Exception or LogType.Assert) { failures++; Log("ERROR " + message + "\n" + stack); }
        }
        static void Log(string message) => File.AppendAllText(Report, message + "\n");
        static void Check(bool pass, string what) { checks++; if (!pass) failures++; Log((pass ? "PASS " : "FAIL ") + what); }

        static IEnumerator Guard()
        {
            var run = Checks();
            while (true)
            {
                bool next;
                try { next = run.MoveNext(); }
                catch (Exception e) { failures++; Log("FAIL " + e); break; }
                if (!next) break;
                yield return run.Current;
            }
            Time.captureDeltaTime = 0;
            CandySeaLife.Splashed -= Record;
            CandyAudioEngine.OneShotPlayed -= RecordAudio;
            Log($"COMPLETE checks={checks} failures={failures} {(failures > 0 ? "FAIL" : "PASS")}");
            SessionState.SetBool(Key + "Failed", failures > 0);
            EditorApplication.ExitPlaymode();
        }

        sealed class Seen { public CandySeaLife sea; public CandySeaLife.SplashRecord record; public int rings, sheets, patches; }
        static readonly List<Seen> seen = new(256);
        static void Record(CandySeaLife sea, CandySeaLife.SplashRecord r) =>
            seen.Add(new Seen { sea = sea, record = r, rings = sea.LiveRings, sheets = sea.LiveSheets, patches = sea.LivePatches });

        static readonly List<int> played = new();
        static void RecordAudio(int owner, CandySound sound, AudioClip clip)
        {
            if (clip) played.Add((int)sound);
        }

        static IEnumerator Checks()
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
            float settle = Time.realtimeSinceStartup + 3; while (Time.realtimeSinceStartup < settle) yield return null;
            lobby.SetMenu(false);

            var flocks = Object.FindObjectsByType<CandySeaLife>(FindObjectsSortMode.None);
            foreach (var s in flocks)
            {
                s.AutoPlay = false;
                Log($"INFO flock '{s.name}' authored={s.Authored} humpback={s.HasHumpback} water={s.WaterHeight:F2} whale={s.WhaleSize} dolphin={s.DolphinSize}");
            }
            Check(beach.HasHumpback && !beach.Authored, "Marina beach flock has the hand-built humpback and dolphins");

            // An authored flock (Sunveil, Polaris and the four named dolphins) on the same water. The Marina's
            // offshore flock is authored only on maps with the approved coast, so the check builds its own.
            var authoredGo = new GameObject("Splash check Â· authored flock");
            authoredGo.transform.SetParent(beach.transform.parent, false);
            authoredGo.transform.position = beach.transform.position;
            var authored = authoredGo.AddComponent<CandySeaLife>();
            authored.Build(32, 64, false, null, gullCount: 0, authoredPoses: true);
            authored.AutoPlay = false;
            Check(authored.Authored, "Authored sea life loads its creature poses");

            deadline = Time.realtimeSinceStartup + 20;
            while (flocks.Any(s => s.DolphinsBusy || s.WhaleBusy) && Time.realtimeSinceStartup < deadline) yield return null;

            CandySeaLife.Splashed -= Record; CandySeaLife.Splashed += Record;
            CandyAudioEngine.OneShotPlayed -= RecordAudio;
            CandyAudioEngine.OneShotPlayed += RecordAudio;
            Time.captureDeltaTime = 1f / 72;
            var outward = (Vector3.forward + Vector3.right * .3f).normalized;

            // Dolphin pods: each of the four dolphins must leave and re-enter the water once.
            foreach (var sea in new[] { beach, authored })
            {
                seen.Clear();
                played.Clear();
                var from = sea.transform.position + outward * 145;
                sea.LeapDolphins(from, Vector3.Cross(Vector3.up, outward));
                yield return null;
                yield return Watch(sea, sea.DolphinName(1), sea.Authored ? "authored-pod" : "marina-pod", outward, false);
                for (int i = 0; i < 4; i++) Judge(sea, sea.DolphinName(i), sea.DolphinAction(i), sea.DolphinSize);
                if (sea.Authored)
                {
                    var landing = new[] { 38057, 38060, 38063, 38066 };
                    Check(landing.All(played.Contains), "At 145 m the live mixer accepted all four authored dolphin landing recordings");
                }
                else
                {
                    Check(played.Count(id => id == 921) == 4 && played.Count(id => id == 922) == 4,
                        $"Hand-built dolphin contact mixer accepts four separate breaches and four landings (heard {played.Count(id => id == 921)}/{played.Count(id => id == 922)})");
                    Check(played.Contains(920), "The hand-built pod also produces its vocal call");
                }
            }

            // Whales: the humpback, then Sunveil and Polaris in each action.
            seen.Clear();
            played.Clear();
            beach.BreachWhale(0, null, beach.transform.position + outward * 165, 90);
            yield return null;
            yield return Watch(beach, "Humpback", "marina-humpback", outward, true);
            Judge(beach, "Humpback", "Breach and belly-flop", beach.WhaleSize);
            Check(played.Contains(923) && played.Contains(924) && played.Contains(925),
                "At 165 m the hand-built whale emits the blow, contact slap and submerge recordings");
            for (int whale = 0; whale < 2; whale++)
                foreach (var action in CandySeaLife.WhaleActions)
                {
                    seen.Clear();
                    played.Clear();
                    authored.BreachWhale(whale, action, authored.transform.position + outward * 165, 90);
                    yield return null;
                    string animal = whale == 0 ? "Sunveil" : "Polaris";
                    yield return Watch(authored, animal, animal.ToLowerInvariant() + "-" + action.ToLowerInvariant().Replace(",", "").Replace(' ', '-'), outward, true);
                    Judge(authored, animal, action, authored.WhaleSize);
                    Check(played.Contains(whale == 0 ? 38069 : 38073),
                        $"{animal} {action}: mixer accepts the authored landing splash at 165 m");
                }
            CandySeaLife.Splashed -= Record;
            CandyAudioEngine.OneShotPlayed -= RecordAudio;
            Time.captureDeltaTime = 0;

            Shaders(beach);
            Allocation(beach);
            UnityEngine.Object.Destroy(authoredGo);
            foreach (var s in flocks) if (s) s.AutoPlay = true;
        }

        static IEnumerator Watch(CandySeaLife sea, string animal, string file, Vector3 outward, bool whale)
        {
            float until = Time.realtimeSinceStartup + 50;
            bool exitShot = false, entryShot = false;
            while ((whale ? sea.WhaleBusy : sea.DolphinsBusy) && Time.realtimeSinceStartup < until)
            {
                for (int i = 0; i < seen.Count; i++)
                {
                    var hit = seen[i].record;
                    if (seen[i].sea != sea || hit.animal != animal || (hit.entry ? entryShot : exitShot)) continue;
                    if (Time.time - hit.time < (whale ? .34f : .25f)) continue;
                    if (hit.entry) entryShot = true; else exitShot = true;
                    string phase = hit.entry ? "entry" : "exit";
                    string name = file + "-" + phase;
                    var along = Vector3.Cross(Vector3.up, outward);
                    var focus = hit.at + Vector3.up * (whale ? 3.5f : 1.4f);
                    var eye = focus + outward * (whale ? 52f : 23f) - along * (whale ? 20f : 8f) + Vector3.up * (whale ? 4.5f : 2.7f);
                    Compare(sea, name, eye, focus, false, file == "marina-humpback" || file == "marina-pod");
                    if (file == "marina-humpback" && hit.entry)
                        Compare(sea, name + "-underwater", new Vector3(eye.x, hit.water - 2.8f, eye.z), focus, true, true);
                    Log($"INFO {name}: contact at {hit.at:F3}, capture {Time.time-hit.time:F3} s after contact. Eye {eye:F3}, focus {focus:F3}.");
                }
                yield return null;
            }
            Check(exitShot && entryShot, $"{animal}: rendered and measured both contact phases");
        }

        static void Compare(CandySeaLife sea, string name, Vector3 from, Vector3 focus, bool underwater, bool retainControl)
        {
            var go = new GameObject("Wildlife splash evidence camera");
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.fieldOfView = 49f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 800f;
            camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(focus - from));
            var urp = camera.GetUniversalAdditionalCameraData();
            urp.allowXRRendering = false;
            const int width = 1280, height = 720;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            var lastTarget = RenderTexture.active;
            var renderers = new List<ParticleSystemRenderer>();
            sea.SplashRenderers(renderers);
            bool[] wasEnabled = renderers.Select(renderer => renderer.enabled).ToArray();
            Color32[] ReadFrame(string path)
            {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                if (path != null) File.WriteAllBytes(Path.Combine(Pictures, path + ".png"), image.EncodeToPNG());
                return image.GetPixels32();
            }
            try
            {
                camera.targetTexture = target;
                var live = ReadFrame(name);
                foreach (var renderer in renderers) renderer.enabled = false;
                var hidden = ReadFrame(retainControl ? name + "-effects-hidden" : null);
                int changed = 0;
                for (int i = 0; i < live.Length; i++)
                {
                    var a = live[i]; var b = hidden[i];
                    if (Math.Abs(a.r-b.r) + Math.Abs(a.g-b.g) + Math.Abs(a.b-b.b) > 25) changed++;
                }
                Check(underwater ? changed <= 5 : changed >= 25,
                    $"{name}: {changed} rendered pixels differ from the same-frame control with this flock's effects hidden");
            }
            finally
            {
                for (int i = 0; i < renderers.Count; i++) renderers[i].enabled = wasEnabled[i];
                RenderTexture.active = lastTarget;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
                Object.Destroy(go);
            }
        }

        // One animal's leap: the first crossing comes out of the water, the second goes back in, both at the surface.
        static void Judge(CandySeaLife sea, string animal, string action, float size)
        {
            var mine = seen.Where(s => s.sea == sea && s.record.animal == animal).ToList();
            string name = $"{animal} ({action})";
            var exit = mine.FirstOrDefault(s => !s.record.entry);
            var entry = mine.FirstOrDefault(s => s.record.entry);
            foreach (var s in mine)
            {
                var r = s.record;
                Log($"INFO {name} {(r.entry ? "entry" : "exit ")} t={r.time:F2} frame={r.frame} at=({r.at.x:F1},{r.at.y:F2},{r.at.z:F1}) water={r.water:F2} " +
                    $"bodyBefore={r.before.y - r.water:+0.00;-0.00} bodyAfter={r.after.y - r.water:+0.00;-0.00} speed={r.speed:F1} m/s rings={s.rings} sheets={s.sheets} patches={s.patches}");
            }
            Check(mine.Count == 2 && exit != null && entry != null && mine[0] == exit,
                $"{name}: rises out of the water and falls back in, one splash each way ({mine.Count} splashes)");
            foreach (var s in new[] { exit, entry })
            {
                if (s == null) continue;
                var r = s.record; string way = r.entry ? "entry" : "exit";
                float lo = Mathf.Min(r.before.y, r.after.y), hi = Mathf.Max(r.before.y, r.after.y);
                Check(Mathf.Abs(r.at.y - r.water) <= .3f && lo <= r.water && hi >= r.water,
                    $"{name} {way}: splash on the waterline ({r.at.y - r.water:+0.00;-0.00} m) in the frame the body crossed it");
                float along = Vector2.Distance(new Vector2(r.at.x, r.at.z), new Vector2(r.after.x, r.after.z));
                Check(along <= Mathf.Max(.3f, r.speed / 72 * 3), $"{name} {way}: splash sits where the body broke the surface ({along:F2} m off)");
                Check(s.rings > 0 && s.sheets > 0 && s.patches > 0, $"{name} {way}: ripple ring, water sheets and foam patch spawned");
            }
            if (exit != null && entry != null)
                Check(entry.record.time - exit.record.time > .5f, $"{name}: spends {entry.record.time - exit.record.time:F2} s in the air between the splashes");
        }

        static void Shaders(CandySeaLife sea)
        {
            var renderers = new List<ParticleSystemRenderer>();
            sea.SplashRenderers(renderers);
            Check(renderers.Count == 6, $"Splash pools: spray, mist, foam, sheets, rings, patches ({renderers.Count})");
            int budget = 0;
            foreach (var r in renderers)
            {
                var m = r.sharedMaterial; var shader = m ? m.shader : null;
                string path = shader ? AssetDatabase.GetAssetPath(shader) : "";
                string source = path.EndsWith(".shader") ? File.ReadAllText(path) : "";
                bool depth = source.Contains("SampleSceneDepth") || source.Contains("_CameraDepthTexture");
                bool depthOff = !depth || (m.HasProperty("_SoftDepth") && m.GetFloat("_SoftDepth") < .5f);
                bool safe = shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader) && source.Contains("multi_compile_instancing")
                    && source.Contains("UNITY_VERTEX_OUTPUT_STEREO") && !source.Contains("#pragma target 4") && !source.Contains("#pragma target 5")
                    && !source.Contains("#pragma geometry") && !source.Contains("#pragma hull") && depthOff;
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                Check(block.GetFloat("_ClipAtSurface") == 1f && Mathf.Abs(block.GetFloat("_Waterline") - sea.WaterHeight) < .015f,
                    $"{r.name}: this flock's surface plane controls visibility");
                var ps = r.GetComponent<ParticleSystem>();
                budget += ps.main.maxParticles;
                Check(safe && r.shadowCastingMode == ShadowCastingMode.Off && !r.receiveShadows && m.renderQueue >= 3000,
                    $"{r.name}: mobile-safe transparent shader '{shader?.name}', stereo instancing, no depth read, no shadows (queue {m?.renderQueue})");
                Check(!ps.main.loop && !ps.main.playOnAwake && !ps.emission.enabled && !ps.collision.enabled && !ps.lights.enabled,
                    $"{r.name}: pooled burst system (no looping emission, collision or particle lights, max {ps.main.maxParticles})");
            }
            Check(!sea.GetComponentInChildren<Light>(true), "No real-time lights in the sea life");
            Check(budget <= 1100, $"Particle budget per flock stays small ({budget})");
        }

        // A splash must only emit into the existing pools.
        static void Allocation(CandySeaLife sea)
        {
            var at = sea.transform.position + Vector3.forward * 60;
            int rings = sea.LiveRings, sheets = sea.LiveSheets, patches = sea.LivePatches;
            sea.TestSplash(at, Vector3.forward, 9, 12, false, false);
            Check(sea.LiveRings > rings && sea.LiveSheets > sheets && sea.LivePatches > patches,
                $"One splash adds rings ({rings}->{sea.LiveRings}), sheets ({sheets}->{sea.LiveSheets}) and a foam patch ({patches}->{sea.LivePatches})");
            for (int i = 0; i < 4; i++) { sea.TestSplash(at, Vector3.forward, 9, 12, i % 2 == 1, false); sea.TestSplash(at, Vector3.right, 40, 15, i % 2 == 1, true); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 40; i++) sea.TestSplash(at, Vector3.forward, i % 2 == 0 ? 9 : 40, 12, i % 4 < 2, i % 2 == 1);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(bytes == 0, $"40 splashes after warm-up allocate {bytes} bytes");
        }
    }
}
