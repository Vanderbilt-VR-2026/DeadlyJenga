using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.Presentation.Editor
{
    // Lobby environment checks for Evan's Quest playtest notes Q38-Q41, in real Play Mode:
    // the floating projector is gone, palm trunks keep their shape, fronds sway, and the gull
    // population stays inside its budget. Run with -executeMethod ...MarinaEnvironmentChecks.RunBatch.
    [InitializeOnLoad]
    public static class MarinaEnvironmentChecks
    {
        const string Key = "MarinaEnvironmentChecks";
        static string Report => ProjectPath.Report("MarinaEnvironment.txt");
        static int failures;
        static double startedAt;
        static int step;

        static MarinaEnvironmentChecks() { EditorApplication.playModeStateChanged += OnPlayMode; }

        public static void RunBatch()
        {
            failures = 0;
            File.WriteAllText(Report, "Mayhem Marina environment (Q38 projector, Q39 palms, Q40 breeze, Q41 gulls) in actual Unity Play Mode.\n");
            SessionState.SetBool(Key, true);
            SessionState.SetInt(Key + "Failures", 0);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                startedAt = EditorApplication.timeSinceStartup;
                step = 0;
                EditorApplication.update += Tick;
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(Key, false);
                int failed = SessionState.GetInt(Key + "Failures", 1);
                Log(failed == 0 ? "RESULT PASS" : "RESULT FAIL (" + failed + " failed)");
                Finish(failed == 0 ? 0 : 1);
            }
        }

        static void Tick()
        {
            double waited = EditorApplication.timeSinceStartup - startedAt;
            var marina = Object.FindAnyObjectByType<MayhemMarina>();
            if (step == 0)
            {
                if (marina && marina.Built) { step = 1; startedAt = EditorApplication.timeSinceStartup; }
                else if (waited > 120) { Check(false, "Mayhem Marina was built in the lobby within 120 s"); Stop(); }
                return;
            }
            // Let the sea life fly a little and the first frames render before measuring.
            if (waited < 3) return;
            try { RunChecks(marina); }
            catch (System.Exception e) { Check(false, "Checks ran without an exception: " + e); }
            Stop();
        }

        static void Stop()
        {
            EditorApplication.update -= Tick;
            SessionState.SetInt(Key + "Failures", failures);
            EditorApplication.ExitPlaymode();
        }

        static void RunChecks(MayhemMarina marina)
        {
            var lobby = marina.transform;
            Physics.SyncTransforms();

            // Q38: the projector, its light beam and anything you could touch there are gone.
            Check(!lobby.GetComponentsInChildren<Transform>(true).Any(t => t.name.ToLowerInvariant().Contains("projector")),
                "Q38 No projector or projector beam object is left in the lobby");
            var spot = lobby.TransformPoint(MayhemMarina.RemovedProjectorSpot);
            var leftovers = Physics.OverlapSphere(spot, .45f, ~0, QueryTriggerInteraction.Collide);
            Check(leftovers.Length == 0, "Q38 No collider or pointer trigger where the projector hung (" +
                string.Join(", ", leftovers.Select(c => c.name)) + ")");

            // Q39: a leaning trunk keeps round, untwisted segments, and no palm part is squashed by scale.
            Check(LeaningTrunkTwist(out float twist) && twist < 25,
                $"Q39 A strongly leaning palm trunk has no twisted segment (largest ring turn {twist:0.0} deg, limit 25)");
            var plants = lobby.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.name.EndsWith("StudioBark") || r.name.EndsWith("StudioBarkRings") ||
                            r.name.EndsWith("StudioLeaf") || r.name.EndsWith("StudioLeafLight")).ToList();
            Check(plants.Count == 4, $"Q39 The palm bark, rings and frond meshes are present ({plants.Count} of 4)");
            foreach (var plant in plants)
            {
                var s = plant.transform.lossyScale;
                float low = Mathf.Min(s.x, Mathf.Min(s.y, s.z)), high = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
                Check(low > 0 && high / low < 1.001f, $"Q39 {plant.name} has an even, positive scale {s}");
            }

            // Q40: fronds use the breeze shader with per-vertex sway, driven by one shared value.
            var leaf = plants.FirstOrDefault(r => r.name.EndsWith("StudioLeaf"));
            var leafMaterial = leaf ? leaf.sharedMaterial : null;
            Check(leafMaterial && leafMaterial.shader.name == "DeadlyJenga/Marina Frond Sway" && leafMaterial.shader.isSupported,
                "Q40 Palm fronds use the supported Marina Frond Sway shader (" + (leafMaterial ? leafMaterial.shader.name : "none") + ")");
            if (leafMaterial)
                foreach (var message in ShaderUtil.GetShaderMessages(leafMaterial.shader))
                    Log($"Q40 frond shader {message.severity} ({message.platform}, line {message.line}): {message.message} {message.messageDetails}");
            Check(leafMaterial && !ShaderUtil.ShaderHasError(leafMaterial.shader) && leafMaterial.FindPass("ShadowCaster") >= 0,
                "Q40 The frond shader compiles without errors and still casts shadows");
            Check(leafMaterial && leafMaterial.IsKeywordEnabled("_CLEARCOAT"), "Q40 Fronds keep their candy clear coat");
            var uv3 = new List<Vector2>();
            var leafMesh = leaf ? leaf.GetComponent<MeshFilter>().sharedMesh : null;
            if (leafMesh && leafMesh.HasVertexAttribute(VertexAttribute.TexCoord3)) leafMesh.GetUVs(3, uv3);
            int moving = uv3.Count(w => w.x > .05f);
            float most = uv3.Count > 0 ? uv3.Max(w => w.x) : 0;
            Check(moving > 1000 && most <= 1 && most > .3f && uv3.Any(w => w.x == 0),
                $"Q40 Frond tips move and crowns and shrubs stay still ({moving} moving vertices, strongest {most:0.00})");
            var breeze = Shader.GetGlobalVector(MayhemMarina.FrondBreezeId);
            Check(breeze.x > .03f && breeze.x <= .2f && breeze.y > 0,
                $"Q40 The shared breeze is subtle: tips move {breeze.x:0.00} m at speed {breeze.y:0.0}");

            // Q41: more gulls in the lobby, a few more on tropical maps, within the budget.
            var flocks = lobby.GetComponentsInChildren<CandySeaLife>(true);
            var beach = flocks.FirstOrDefault(f => f.name == "Marina ocean wildlife");
            int total = flocks.Sum(f => f.VisibleGullCount);
            Log("Q41 lobby flocks: " + string.Join(", ", flocks.Select(f => $"{f.name} {f.VisibleGullCount} flying of {f.GullCount}")));
            Check(beach && beach.GullCount == CandySeaLife.MarinaBeachGulls,
                $"Q41 The lobby beach ring flies {(beach ? beach.GullCount : 0)} gulls (target {CandySeaLife.MarinaBeachGulls}, was 8)");
            Check(total <= CandySeaLife.MarinaBeachGulls + CandySeaLife.OffshoreGulls && flocks.All(f => f.GullCount <= CandySeaLife.MaxGulls),
                $"Q41 Lobby gulls stay inside the budget ({total} of {CandySeaLife.MarinaBeachGulls + CandySeaLife.OffshoreGulls}, was 16)");
            Check(beach && beach.VoicedGullCount == 0, "Q41 Lobby gulls leave calling to the Marina gull ambience");
            Check(!flocks.SelectMany(f => f.GetComponentsInChildren<Collider>(true)).Any() &&
                  !flocks.SelectMany(f => f.GetComponentsInChildren<Rigidbody>(true)).Any(),
                "Q41 Gulls have no colliders or physics");
            string map = MatchChoices.MapId;
            MatchChoices.MapId = "castle";
            var island = new GameObject("Tropical gull budget test").AddComponent<CandySeaLife>();
            island.Build(40, 90, gullCount: CandySeaLife.IslandGulls);
            MatchChoices.MapId = map;
            Check(island.GullCount == CandySeaLife.IslandGulls && island.VoicedGullCount <= CandySeaLife.VoicedGulls,
                $"Q41 A tropical map flies {island.GullCount} gulls (was 8), {island.VoicedGullCount} of them calling (limit {CandySeaLife.VoicedGulls})");
            Object.DestroyImmediate(island.gameObject);

            Capture(lobby, leaf, beach);
        }

        // Builds one steeply leaning trunk the way the lobby palms are built and measures how far
        // each ring turns against the one before it. A flipped ring pinches its segment.
        static bool LeaningTrunkTwist(out float largest)
        {
            largest = 180;
            const int sides = 12, rings = 17;
            var path = new List<Vector3>();
            var lean = new Vector3(1.93f, 0, .3f);
            for (int i = 0; i < rings; i++) { float t = i / 16f; path.Add(Vector3.up * (3.9f * t) + lean * t * t); }
            var root = new GameObject("Leaning trunk test").transform;
            using (var mesh = new MarinaMesh())
            {
                mesh.Tube(path, .2f, MarinaFinish.Wood, sides, false, .12f);
                mesh.Flush(root, 0);
                var filter = root.GetComponentInChildren<MeshFilter>();
                var vertices = filter ? filter.sharedMesh.vertices : new Vector3[0];
                if (vertices.Length < rings * (sides + 1)) { Object.DestroyImmediate(root.gameObject); return false; }
                largest = 0;
                for (int i = 1; i < rings; i++)
                {
                    var before = vertices[(i - 1) * (sides + 1)] - path[i - 1];
                    var after = vertices[i * (sides + 1)] - path[i];
                    largest = Mathf.Max(largest, Vector3.Angle(before, after));
                }
            }
            Object.DestroyImmediate(root.gameObject);
            return true;
        }

        // Pictures for review: one palm crown twice (the breeze moves it) and the lobby sky with gulls.
        static void Capture(Transform lobby, MeshRenderer leaf, CandySeaLife beach)
        {
            string folder = Path.GetFullPath("Logs/Captures/MarinaEnvironment");
            Directory.CreateDirectory(folder);
            var camera = new GameObject("Marina environment capture camera").AddComponent<Camera>();
            camera.fieldOfView = 55;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 900;
            try
            {
                if (leaf)
                {
                    var crown = FirstPalm(leaf);
                    var toward = lobby.position - crown.center; toward.y = 0;
                    camera.transform.position = crown.center + toward.normalized * 7.5f + Vector3.down * 1.2f;
                    camera.transform.LookAt(crown.center);
                    // The first offscreen render can use shader variants that are not ready yet; discard it.
                    var warmup = new RenderTexture(1280, 720, 24);
                    camera.targetTexture = warmup;
                    camera.Render();
                    camera.targetTexture = null;
                    Object.DestroyImmediate(warmup);
                    var first = Shot(camera, Path.Combine(folder, "q40-palm-breeze-a.png"));
                    Shader.SetGlobalVector(MayhemMarina.FrondBreezeId, Vector4.Scale(MayhemMarina.FrondBreeze, new Vector4(8, 1, 1, 1)));
                    var bent = Shot(camera, Path.Combine(folder, "q40-palm-breeze-exaggerated.png"));
                    Shader.SetGlobalVector(MayhemMarina.FrondBreezeId, MayhemMarina.FrondBreeze);
                    Log($"Q40 palm pixels changed by an 8x breeze: {Difference(first, bent):0.0}% (shows the fronds respond)");
                    Object.DestroyImmediate(first); Object.DestroyImmediate(bent);
                }
                if (beach)
                {
                    var anchor = lobby.GetComponent<MayhemMarina>().Anchor("Arrival camera");
                    camera.transform.position = anchor ? anchor.position : lobby.position + Vector3.up * 3;
                    camera.transform.LookAt(beach.transform.position + Vector3.up * 22 + (beach.transform.position - camera.transform.position).normalized * 10);
                    camera.fieldOfView = 80;
                    Object.DestroyImmediate(Shot(camera, Path.Combine(folder, "q41-lobby-gulls.png")));
                }
            }
            finally { Object.DestroyImmediate(camera.gameObject); }
        }

        static Bounds FirstPalm(MeshRenderer leaf)
        {
            var mesh = leaf.GetComponent<MeshFilter>().sharedMesh;
            var sway = new List<Vector2>();
            mesh.GetUVs(3, sway);
            var vertices = mesh.vertices;
            int first = sway.FindIndex(w => w.x > 0);
            var bounds = new Bounds(leaf.transform.TransformPoint(vertices[Mathf.Max(0, first)]), Vector3.zero);
            for (int i = Mathf.Max(0, first); i < sway.Count; i++)
                if (sway[i].x > 0 && Mathf.Approximately(sway[i].y, sway[first].y))
                    bounds.Encapsulate(leaf.transform.TransformPoint(vertices[i]));
            return bounds;
        }

        static Texture2D Shot(Camera camera, string path)
        {
            var target = new RenderTexture(1280, 720, 24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            picture.Apply();
            RenderTexture.active = null;
            camera.targetTexture = null;
            Object.DestroyImmediate(target);
            File.WriteAllBytes(path, picture.EncodeToPNG());
            File.AppendAllText(Report, "CAPTURE FILE " + path + "\n");
            Debug.Log("CAPTURE FILE " + path);
            return picture;
        }

        static float Difference(Texture2D a, Texture2D b)
        {
            var x = a.GetPixels32(); var y = b.GetPixels32();
            int changed = 0;
            for (int i = 0; i < x.Length; i++)
                if (Mathf.Abs(x[i].r - y[i].r) + Mathf.Abs(x[i].g - y[i].g) + Mathf.Abs(x[i].b - y[i].b) > 24) changed++;
            return 100f * changed / x.Length;
        }

        static void Check(bool passed, string label)
        {
            if (!passed) failures++;
            Log((passed ? "PASS " : "FAIL ") + label);
        }

        static void Log(string line)
        {
            File.AppendAllText(Report, line + "\n");
            Debug.Log("[MarinaEnvironmentChecks] " + line);
        }

        static void Finish(int code)
        {
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                return;
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
