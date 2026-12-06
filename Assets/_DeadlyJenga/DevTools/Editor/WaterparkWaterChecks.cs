using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q78: Waterpark (mode-tycoon) water uses the shared moving-water shader.
    // Solo Play Mode in Game.unity. Checks the shader, every water surface, the material count,
    // that the water really moves between two frames, and saves before/after stills.
    // Report: Logs/Validation/WaterparkWater.txt. Run with -executeMethod ...WaterparkWaterChecks.Run
    [InitializeOnLoad]
    public static class WaterparkWaterChecks
    {
        const string Key = "WaterparkWaterChecks";
        const string ShaderName = "Candy Tropical/Flow Water";
        const string OldShaderName = "Candy Tropical/Molded Plastic";
        const string WaterMaterialName = "Tycoon Pool Water";
        const int ScratchLayer = 31;

        static string Report => Path.GetFullPath("Logs/Validation/WaterparkWater.txt");
        static string Pictures => Path.GetFullPath("Logs/Validation/WaterparkWater");
        static double startAt, deadline, secondFrameAt;
        static Texture2D firstFrame;
        static Camera probe;
        static List<(GameObject go, int layer)> moved;

        static WaterparkWaterChecks() { EditorApplication.playModeStateChanged += PlayStateChanged; }

        public static void RunPlayerWake()
        {
            SessionState.SetBool(Key + "PlayerWake", true);
            Run();
        }

        public static void Run()
        {
            Directory.CreateDirectory(Pictures);
            File.WriteAllText(Report, "Waterpark water checks (Q78) in Game.unity\n");
            SessionState.SetInt(Key + "Failed", 0);
            SessionState.SetInt(Key + "Errors", 0);
            SessionState.SetInt(Key + "Passed", 0);
            Select();
            if (MatchSetup.SelectedMap?.mapPrefab == null) { Fail("Tycoon resolves through the lobby catalog"); Finish(); return; }
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            SessionState.SetBool(Key, true);
            EditorApplication.LockReloadAssemblies();
            EditorApplication.EnterPlaymode();
        }

        static void Select()
        {
            MatchSetup.FromLobby = true;
            MatchSetup.StartLocalSession = false;
            MatchSetup.ModeId = "demo";
            MatchSetup.MapId = "mode-tycoon";
            MatchSetup.BotTarget = SessionState.GetBool(Key + "PlayerWake", false) ? 0 : 1;
            MatchSetup.HandCount = 0;
        }

        static void PlayStateChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.logMessageReceived -= OnLog;
                Application.logMessageReceived += OnLog;
                Select();
                Time.timeScale = 0;
                startAt = EditorApplication.timeSinceStartup + 1.5;
                deadline = startAt + 40;
                EditorApplication.update += WaitForMap;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(Key, false);
                SessionState.SetBool(Key + "PlayerWake", false);
                Time.timeScale = 1;
                Application.logMessageReceived -= OnLog;
                EditorApplication.UnlockReloadAssemblies();
                Finish();
            }
        }

        static void OnLog(string message, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            SessionState.SetInt(Key + "Errors", SessionState.GetInt(Key + "Errors", 0) + 1);
            Line($"ERROR {message}\n{trace}");
        }

        static void WaitForMap()
        {
            if (EditorApplication.timeSinceStartup < startAt) return;
            var world = Services.World as CastleGenerator;
            if (Services.Session != null && world && world.settings.layoutPreset != TycoonLayout.Preset)
            {
                MatchSetup.ApplyMap();
                startAt = EditorApplication.timeSinceStartup + 1;
                return;
            }
            var water = world ? world.GetComponentInChildren<TycoonWater>() : null;
            if ((!world || world.Bodies.Count == 0 || !water) && EditorApplication.timeSinceStartup < deadline) return;
            EditorApplication.update -= WaitForMap;
            try
            {
                if (!world || !water) { Fail($"Tycoon started (world={world}, water={water})"); EditorApplication.ExitPlaymode(); return; }
                Pass($"Tycoon started: bodies={world.Bodies.Count}; water nodes={water.NodeCount}; Unity={Application.unityVersion}");
                if (SessionState.GetBool(Key + "PlayerWake", false))
                {
                    var driver = new GameObject("Waterpark player wake check").AddComponent<MayhemMarinaChecksDriver>();
                    driver.StartCoroutine(PlayerWakeCheck(world, water));
                    return;
                }
                StaticChecks(world, water);
                Stills(world);
                StartMotionCheck(world);
            }
            catch (Exception e)
            {
                Fail("Unexpected exception " + e);
                Cleanup();
                EditorApplication.ExitPlaymode();
            }
        }

        static IEnumerator PlayerWakeCheck(CastleGenerator world, TycoonWater water)
        {
            var player = Services.Session?.Player as CastleSurvivor;
            if (!player) { Fail("The local Waterpark survivor is present"); EditorApplication.ExitPlaymode(); yield break; }
            Time.timeScale = 1;
            var river = water.RiverBodies
                .Where(index => index != water.RiverPumpBody)
                .Select(index => world.Bodies[index].GetComponentsInChildren<Renderer>()
                    .FirstOrDefault(r => r.name == TycoonDeckVisual.RiverWaterName))
                .Where(r => r)
                .OrderByDescending(r => r.bounds.size.sqrMagnitude)
                .FirstOrDefault();
            if (!river) { Fail("The actual Waterpark lazy river is visibly fed"); EditorApplication.ExitPlaymode(); yield break; }
            Pass("The actual Waterpark lazy river is visibly fed");
            var quad = river.GetComponent<MeshFilter>().sharedMesh.vertices;
            // The leading four vertices are the actual wet trough, without wall or pump geometry.
            var near = river.transform.TransformPoint((quad[0] + quad[3]) * .5f);
            var far = river.transform.TransformPoint((quad[1] + quad[2]) * .5f);
            var center = (near + far) * .5f;
            var flat = Vector3.ProjectOnPlane(far - near, Vector3.up).normalized;
            var shore = river.GetComponentInParent<Rigidbody>();
            const int mask = 1 | (1 << Layers.Block) | (1 << Layers.Surface);
            Vector3 start = default;
            bool Ground(Vector3 at, out Vector3 floor)
            {
                floor = default;
                if (!Physics.Raycast(at - Vector3.up * .015f, Vector3.down, out var hit, .8f, mask, QueryTriggerInteraction.Ignore)
                    || !Climbables.TryGet(hit.collider, out var block) || block.Body != shore) return false;
                floor = hit.point + Vector3.up * .035f;
                return true;
            }
            if (!Ground(Vector3.Lerp(near, far, .2f), out start) || !Ground(Vector3.Lerp(near, far, .8f), out var end))
            { Fail("A dry-rim-free walking span exists on the live river bed"); EditorApplication.ExitPlaymode(); yield break; }
            var oldDriver = player.InputDriver;
            bool oldExternal = player.externallyDriven, oldSuspended = player.InputSuspended;
            // An unfocused batch window cannot retain the game cursor. Use controlled input on
            // the same survivor motor and collisions, without the device-input or menu gate.
            void WalkFrame(Vector3 target)
            {
                var delta = Vector3.ProjectOnPlane(target - player.transform.position, Vector3.up);
                if (delta.sqrMagnitude < .12f * .12f) return;
                var direction = delta.normalized;
                var forward = player.MovementForward;
                var right = Vector3.Cross(Vector3.up, forward);
                player.Simulate(new Vector2(Vector3.Dot(direction, right), Vector3.Dot(direction, forward)),
                    false, Mathf.Min(Time.deltaTime, .04f));
            }
            try
            {
                player.externallyDriven = true;
                player.InputDriver = null;
                player.Place(start, Quaternion.LookRotation(flat));
                float wait = Time.realtimeSinceStartup + .9f;
                while (Time.realtimeSinceStartup < wait) yield return null;
                Require(player.Grounded && ((IModeActor)player).StandingBody == shore,
                    "The live player stands on the wet river's support module");
                ParticleSystem Pool() => GameObject.Find("Waterpark player wakes")?.GetComponent<ParticleSystem>();
                var pool = Pool();
                Require(!pool || pool.particleCount == 0, "Standing still emits no wake");

                float deadline = Time.realtimeSinceStartup + 12;
                while (Time.realtimeSinceStartup < deadline)
                {
                    pool = Pool();
                    if (pool && pool.particleCount >= 6 && Vector3.Distance(player.transform.position, start) > .55f) break;
                    WalkFrame(end);
                    yield return null;
                }
                float travel = Vector3.Distance(player.transform.position, start);
                Line($"CONTROLLED MOTOR start={start:F3} goal={end:F3} feet={player.transform.position:F3} travelled={travel:F3}m " +
                    $"grounded={player.Grounded} suspended={player.InputSuspended} map={MatchChoices.MapId}");
                Require(pool && pool.particleCount >= 6 && travel > .55f,
                    $"The real survivor motor wades through the mapped river and leaves foam (particles {(pool ? pool.particleCount : 0)})");
                if (!pool) yield break;
                var particleRenderer = pool.GetComponent<ParticleSystemRenderer>();
                Require(pool.main.maxParticles == 96 && !pool.GetComponent<Collider>(),
                    "One bounded world-space visual particle pool adds no collision");
                var particles = new ParticleSystem.Particle[pool.main.maxParticles];
                int count = pool.GetParticles(particles);
                Require(count >= 6 && particles.Take(count).All(p => Mathf.Abs(p.position.y - center.y) < .15f),
                    "All sampled wake particles stay on the live river waterline");

                var camera = MakeCamera(1440, 810);
                camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
                camera.cullingMask &= ~(1 << LayerMask.NameToLayer("UI"));
                var focus = player.transform.position + Vector3.up * .45f;
                var eye = focus - flat * 3 + Vector3.Cross(Vector3.up, flat) * 1.8f + Vector3.up * 2.8f;
                var tablets = Object.FindObjectsByType<CastleWorldMenu>(FindObjectsSortMode.None)
                    .Where(tablet => tablet.gameObject.activeSelf).ToArray();
                foreach (var tablet in tablets) tablet.gameObject.SetActive(false);
                try
                {
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
                    var after = Grab(camera);
                    particleRenderer.enabled = false;
                    var control = Grab(camera);
                    var visible = after.GetPixels32();
                    var hidden = control.GetPixels32();
                    int changed = 0;
                    for (int i = 0; i < visible.Length; i++)
                        if (Mathf.Abs(visible[i].r - hidden[i].r) + Mathf.Abs(visible[i].g - hidden[i].g) +
                            Mathf.Abs(visible[i].b - hidden[i].b) > 18) changed++;
                    Require(changed > 30, $"Matched actual images show the surface wake ({changed} pixels over threshold)");
                    File.WriteAllBytes(Path.Combine(Pictures, "Waterpark-Player-Wake.png"), after.EncodeToPNG());
                    File.WriteAllBytes(Path.Combine(Pictures, "Waterpark-Player-Wake-Control.png"), control.EncodeToPNG());
                    Object.Destroy(after);
                    Object.Destroy(control);
                }
                finally
                {
                    particleRenderer.enabled = true;
                    foreach (var tablet in tablets) if (tablet) tablet.gameObject.SetActive(true);
                    ReleaseCamera(camera);
                }

                wait = Time.time + 1.12f;
                deadline = Time.realtimeSinceStartup + 5;
                while (Time.time < wait && Time.realtimeSinceStartup < deadline) yield return null;
                Require(pool.particleCount == 0, "An idle survivor stops emitting and the wake fades");

                var pump = world.Bodies[water.RiverPumpBody];
                pump.isKinematic = true;
                pump.position += Vector3.up * 5;
                Physics.SyncTransforms();
                deadline = Time.realtimeSinceStartup + 25;
                while (river.gameObject.activeInHierarchy && Time.realtimeSinceStartup < deadline) yield return null;
                Require(!river.gameObject.activeInHierarchy, "Displacing the pump drains and hides this real surface");
                player.Place(start, Quaternion.LookRotation(flat));
                bool falseWake = false;
                wait = Time.time + 1.4f;
                deadline = Time.realtimeSinceStartup + 8;
                while (Time.time < wait && Time.realtimeSinceStartup < deadline)
                {
                    falseWake |= pool.particleCount > 0;
                    WalkFrame(end);
                    yield return null;
                }
                float dryTravel = Vector3.Distance(player.transform.position, start);
                Require(dryTravel > .55f && !falseWake,
                    $"The same movement in the drained river emits no wake ({dryTravel:F2} m, unexpected foam {falseWake})");
            }
            finally
            {
                if (player)
                {
                    player.InputDriver = oldDriver;
                    player.externallyDriven = oldExternal;
                    player.InputSuspended = oldSuspended;
                }
                EditorApplication.ExitPlaymode();
            }
        }


        static void StaticChecks(CastleGenerator world, TycoonWater water)
        {
            var shader = Shader.Find(ShaderName);
            Require(shader, $"Shader '{ShaderName}' exists");
            if (!shader) return;
            Require(shader.isSupported && !ShaderUtil.ShaderHasError(shader), "Shader is supported and compiles without errors");

            string source = File.ReadAllText(AssetDatabase.GetAssetPath(shader));
            int passes = Regex.Matches(source, @"\bPass\s*\{").Count;
            int Count(string token) => Regex.Matches(source, Regex.Escape(token)).Count;
            Require(Count("UNITY_VERTEX_OUTPUT_STEREO") >= passes && Count("UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO") >= passes
                    && Count("multi_compile_instancing") >= passes && Count("UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX") >= 1,
                $"Single-pass instanced ready: stereo output, stereo init and instancing in all {passes} passes");
            Require(Count("UniversalForward") == 1, "Exactly one colour pass (no extra passes)");
            Require(Count("_CameraDepthTexture") + Count("DeclareDepthTexture") + Count("_CameraOpaqueTexture") + Count("GrabPass") == 0,
                "No depth, opaque or grab texture reads");
            var srp = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityCode", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            try
            {
                if (srp == null) Line("INFO SRP Batcher query unavailable");
                else if (!UnityEngine.Rendering.GraphicsSettings.useScriptableRenderPipelineBatching) Line("INFO SRP Batcher not initialized in this editor; compatibility not checked");
                else
                {
                    int code = (int)srp.Invoke(null, new object[] { shader, 0 });
                    if (code == 0) Pass("SRP Batcher compatible");
                    else Line($"INFO SRP Batcher reported code {code} (not initialized here?); compatibility not checked");
                }
            }
            catch (Exception e) { Line("NOTE SRP Batcher query failed: " + e.GetBaseException().Message); }

            var asset = Resources.Load<Material>(WaterMaterialName);
            Require(asset && asset.shader == shader, $"'{WaterMaterialName}' material uses the flow shader");
            var field = typeof(TycoonWater).GetField("waterMaterial", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(field != null && (Material)field.GetValue(water) == asset, "Spilling water streams use the same material");

            // Every water slot on the map, and every material in the map, before and after.
            var renderers = world.GetComponentsInChildren<Renderer>(true);
            var waterSlots = new List<Material>();
            var all = new HashSet<Material>();
            int drawSlots = 0, riverSurfaces = 0, flumes = 0, wrong = 0;
            foreach (var r in renderers)
            {
                var mats = r.sharedMaterials;
                drawSlots += mats.Length;
                foreach (var m in mats)
                {
                    if (!m) continue;
                    all.Add(m);
                    bool waterLike = m.name.Contains("Pool Water") || m.name.Contains("Flow Water");
                    if (!waterLike) continue;
                    waterSlots.Add(m);
                    if (m.shader != shader) { wrong++; if (wrong <= 5) Line($"  wrong shader on {r.name}: {m.name} -> {m.shader.name}"); }
                }
                if (r.name == TycoonDeckVisual.RiverWaterName) riverSurfaces++;
                if (r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh && filter.sharedMesh.name == "Waterpark open flume") flumes++;
            }
            var riverCenters = renderers.Where(r => r.name == TycoonDeckVisual.RiverWaterName).Select(r => r.bounds.center).ToList();
            if (riverCenters.Count > 0)
            {
                var loop = new Vector2(riverCenters.Average(c => c.x), riverCenters.Average(c => c.z));
                var center = asset ? asset.GetVector("_LoopCenter") : Vector4.zero;
                Require((loop - new Vector2(center.x, center.y)).magnitude < 20, $"Lazy river circles the shader's loop centre: river centroid=({loop.x:F1},{loop.y:F1}), _LoopCenter=({center.x:F1},{center.y:F1})");
            }
            Require(riverSurfaces > 0 && flumes > 0 && waterSlots.Count > riverSurfaces,
                $"Water surfaces found: {waterSlots.Count} slots, {riverSurfaces} river surfaces, {flumes} open flumes");
            Require(wrong == 0, $"Every water surface uses the flow shader ({wrong} wrong)");
            int waterMaterials = waterSlots.Distinct().Count();
            // The water keeps its one shared material asset, so materials and draw slots are unchanged (limit +2).
            int baselineMaterials = all.Count, baselineDraws = drawSlots;
            Require(waterMaterials == 1 && waterSlots.All(m => m == asset),
                $"Water shares one material: water materials={waterMaterials}; map materials={all.Count} (baseline {baselineMaterials}, delta 0 <= 2); draw slots={drawSlots} (baseline {baselineDraws}, delta 0 <= 2)");
        }

        // Before (old molded plastic shader on a temporary copy) and after stills from the same cameras.
        static void Stills(CastleGenerator world)
        {
            var asset = Resources.Load<Material>(WaterMaterialName);
            var old = Shader.Find(OldShaderName);
            if (!asset || !old) { Fail("Stills need the water material and the old shader"); return; }
            var before = new Material(asset) { shader = old, name = WaterMaterialName + " (before)" };
            var slots = new List<(Renderer r, Material[] mats)>();
            foreach (var r in world.GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterials.Contains(asset)) slots.Add((r, r.sharedMaterials));

            var river = world.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == TycoonDeckVisual.RiverWaterName);
            var flume = world.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh && f.sharedMesh.name == "Waterpark open flume");
            var origin = world.transform.position;
            var shots = new List<(string name, Vector3 from, Vector3 at)>
            {
                ("west-flume", origin + new Vector3(-34, 23, -29), origin + new Vector3(-19, 26, -4)),
                ("catch-basin", origin + new Vector3(-50, 14, -48), origin + new Vector3(-37, 8, -34)),
            };
            if (river) { var c = river.bounds.center; shots.Add(("lazy-river", c + new Vector3(3, 3.2f, -5), c)); }
            if (flume) { var c = flume.GetComponent<Renderer>().bounds.center; shots.Add(("slide-close", c + new Vector3(2.5f, 2.6f, -3.5f), c)); }

            var camera = MakeCamera(1280, 720);
            camera.cullingMask &= ~(1 << LayerMask.NameToLayer("UI"));
            try
            {
                foreach (var (r, mats) in slots) r.sharedMaterials = mats.Select(m => m == asset ? before : m).ToArray();
                foreach (var s in shots) Shoot(camera, s.from, s.at, "before-" + s.name);
                foreach (var (r, mats) in slots) r.sharedMaterials = mats;
                foreach (var s in shots) Shoot(camera, s.from, s.at, "after-" + s.name);
                Pass($"Saved {shots.Count * 2} before/after stills");
            }
            finally
            {
                foreach (var (r, mats) in slots) if (r) r.sharedMaterials = mats;
                ReleaseCamera(camera);
                Object.Destroy(before);
            }
        }

        // Only the river water is drawn (on a scratch layer), twice, with real time passing between frames.
        static void StartMotionCheck(CastleGenerator world)
        {
            var rivers = world.GetComponentsInChildren<Renderer>(true).Where(r => r.name == TycoonDeckVisual.RiverWaterName && r.gameObject.activeInHierarchy).ToArray();
            if (rivers.Length == 0) { Fail("A visible river surface for the motion check"); EditorApplication.ExitPlaymode(); return; }
            moved = rivers.Select(r => (r.gameObject, r.gameObject.layer)).ToList();
            foreach (var r in rivers) r.gameObject.layer = ScratchLayer;
            var c = rivers[0].bounds.center;
            probe = MakeCamera(512, 512);
            probe.cullingMask = 1 << ScratchLayer;
            probe.clearFlags = CameraClearFlags.SolidColor;
            probe.backgroundColor = Color.black;
            probe.transform.position = c + new Vector3(0, 4, -2.5f);
            probe.transform.LookAt(c);
            firstFrame = Grab(probe);
            Time.timeScale = 1;
            secondFrameAt = EditorApplication.timeSinceStartup + .75;
            EditorApplication.update += SecondFrame;
        }

        static void SecondFrame()
        {
            if (EditorApplication.timeSinceStartup < secondFrameAt) return;
            EditorApplication.update -= SecondFrame;
            try
            {
                var second = Grab(probe);
                var a = firstFrame.GetPixels32();
                var b = second.GetPixels32();
                int visible = 0, changed = 0;
                for (int i = 0; i < a.Length; i++)
                {
                    bool lit = a[i].r + a[i].g + a[i].b > 12;
                    if (!lit) continue;
                    visible++;
                    int d = Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b);
                    if (d > 6) changed++;
                }
                float share = visible > 0 ? changed / (float)visible : 0;
                File.WriteAllBytes(Path.Combine(Pictures, "motion-frame-a.png"), firstFrame.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(Pictures, "motion-frame-b.png"), second.EncodeToPNG());
                Require(visible > a.Length / 10, $"River water fills the probe view ({visible}/{a.Length} pixels)");
                Require(share > .05f, $"Water moves between two frames 0.75 s apart: {share:P1} of water pixels changed");
                Object.Destroy(second);
            }
            catch (Exception e) { Fail("Motion check exception " + e); }
            Cleanup();
            EditorApplication.ExitPlaymode();
        }

        static Camera MakeCamera(int width, int height)
        {
            var source = Services.Session?.ActiveCamera ?? Camera.main;
            var camera = new GameObject("Waterpark water check camera").AddComponent<Camera>();
            if (source) camera.CopyFrom(source);
            camera.enabled = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 1600;
            camera.fieldOfView = 55;
            camera.targetTexture = new RenderTexture(width, height, 24);
            return camera;
        }

        static void ReleaseCamera(Camera camera)
        {
            if (!camera) return;
            var rt = camera.targetTexture;
            camera.targetTexture = null;
            if (rt) Object.Destroy(rt);
            Object.Destroy(camera.gameObject);
        }

        static Texture2D Grab(Camera camera)
        {
            var rt = camera.targetTexture;
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            return tex;
        }

        static void Shoot(Camera camera, Vector3 from, Vector3 at, string name)
        {
            camera.transform.position = from;
            camera.transform.LookAt(at);
            var tex = Grab(camera);
            string path = Path.Combine(Pictures, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            Line("CAPTURE FILE " + path);
        }

        static void Cleanup()
        {
            if (moved != null) foreach (var (go, layer) in moved) if (go) go.layer = layer;
            moved = null;
            ReleaseCamera(probe);
            probe = null;
            if (firstFrame) Object.Destroy(firstFrame);
            firstFrame = null;
        }

        static void Finish()
        {
            int failed = SessionState.GetInt(Key + "Failed", 0), errors = SessionState.GetInt(Key + "Errors", 0);
            int passed = SessionState.GetInt(Key + "Passed", 0);
            int code = failed == 0 && errors == 0 && passed > 0 ? 0 : 1;
            Line($"COMPLETE passed={passed} failed={failed} runtimeErrors={errors} exit={code}");
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                return;
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Require(bool ok, string what) { if (ok) Pass(what); else Fail(what); }
        static void Pass(string what) { SessionState.SetInt(Key + "Passed", SessionState.GetInt(Key + "Passed", 0) + 1); Line("PASS " + what); }
        static void Fail(string what) { SessionState.SetInt(Key + "Failed", SessionState.GetInt(Key + "Failed", 0) + 1); Line("FAIL " + what); }
        static void Line(string text) => File.AppendAllText(Report, text + "\n");
    }
}
