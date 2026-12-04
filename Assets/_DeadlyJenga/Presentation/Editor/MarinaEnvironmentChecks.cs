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
    // Lobby environment checks for Evan's Quest playtest notes Q38-Q41, Q57 and Q59, in real Play Mode:
    // the floating projector is gone, palm trunks keep their shape, fronds sway, the gull
    // population stays inside its budget, the beach has Cargo's glimmering, lapping shallows, and
    // the palm crowns differ from each other. Run with -executeMethod ...MarinaEnvironmentChecks.RunBatch.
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
            File.WriteAllText(Report, "Mayhem Marina environment (Q38 projector, Q39 palms, Q40 breeze, Q41 gulls, Q57 shallows, Q59 crowns) in actual Unity Play Mode.\n");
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
            List<Vector2> SwayWeights(MeshRenderer renderer)
            {
                var weights = new List<Vector2>();
                var mesh = renderer ? renderer.GetComponent<MeshFilter>().sharedMesh : null;
                if (mesh && mesh.HasVertexAttribute(VertexAttribute.TexCoord3)) mesh.GetUVs(3, weights);
                return weights;
            }
            var frondWeights = SwayWeights(leaf);
            var stemWeights = SwayWeights(plants.FirstOrDefault(r => r.name.EndsWith("StudioLeafLight")));
            int moving = frondWeights.Count(w => w.x > .05f);
            float most = frondWeights.Count > 0 ? frondWeights.Max(w => w.x) : 0;
            // Shrubs used to supply zero-weight vertices in the shared leaf batch. The anchored
            // frond roots are the near-zero positive weights on the first rings of the stem tubes.
            int anchors = stemWeights.Count(w => w.x > 0 && w.x <= .001f);
            bool barkStill = plants.Where(r => r.name.EndsWith("StudioBark") || r.name.EndsWith("StudioBarkRings"))
                .All(r => SwayWeights(r).All(w => w.x == 0));
            Check(moving > 1000 && most > .3f && anchors > 0 && barkStill &&
                  frondWeights.Concat(stemWeights).All(w => float.IsFinite(w.x) && w.x >= 0 && w.x <= 1),
                $"Q40 Frond tips move, stem roots stay anchored and bark stays still ({moving} moving vertices, {anchors} anchors, strongest {most:0.00})");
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

            ShallowsChecks(marina);
            var nearestShip = CruiseDistanceChecks(lobby);
            var sunLeaf = CrownChecks(lobby);

            Capture(lobby, leaf, beach);
            CaptureShoreAndCrowns(marina, sunLeaf);
            CaptureCruiseShip(marina, nearestShip);
        }

        // Q57: the ocean knows the real shore, so it clears and glimmers over shallow sand like Cargo,
        // and the water edge laps up and back without uncovering the sand it is clipped against.
        static void ShallowsChecks(MayhemMarina marina)
        {
            var ocean = marina.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == "Marina ocean");
            var block = new MaterialPropertyBlock();
            if (ocean) ocean.GetPropertyBlock(block);
            var shader = ocean && ocean.sharedMaterial ? ocean.sharedMaterial.shader : null;
            Check(shader && shader.name == "Candy Tropical/Ocean" && !ShaderUtil.ShaderHasError(shader),
                "Q57 The lobby sea uses Cargo's ocean shader, compiled without errors (" + (shader ? shader.name : "none") + ")");
            Check(marina.ShoreHeights && block.GetTexture("_TerrainHeight") == marina.ShoreHeights && block.GetFloat("_HasTerrain") > .5f,
                "Q57 The sea reads the baked lobby shore heights");
            Check(block.GetFloat("_CatwalksCoast") > .5f && block.GetTexture("_CoastCaustics"),
                "Q57 The sea uses Cargo's coast water and refracted-light texture");
            float area = MayhemMarina.ShoreMapExtent / MayhemMarina.ShoreMapSize;
            area *= area;
            Check(marina.ShallowTexels * area > 150 && marina.DryTexels > 0,
                $"Q57 Shallow sand lies just past the beach ({marina.ShallowTexels * area:0} m2 under 0-1.2 m of water, {marina.DryTexels * area:0} m2 dry)");
            Check(marina.ShoreBakeMilliseconds < 250, $"Q57 The shore bake is cheap ({marina.ShoreBakeMilliseconds:0} ms once at load)");
            Check(Mathf.Approximately(block.GetFloat("_ShoreLap"), MayhemMarina.ShoreLap) && MayhemMarina.ShoreLap > .02f && MayhemMarina.ShoreLap < .07f,
                $"Q57 The water laps {MayhemMarina.ShoreLap * 100:0} cm up the sand and back (under the 7 cm clip margin)");
            var sand = marina.ShoreSand;
            var sandMaterial = sand ? sand.sharedMaterial : null;
            if (sandMaterial)
                Log($"Q57 beach sand {sand.name}: shader {sandMaterial.shader.name}, lap {(sandMaterial.HasProperty("_ShoreLap") ? sandMaterial.GetFloat("_ShoreLap") : -1):0.00}, " +
                    $"caustics {(sandMaterial.HasProperty("_CoastCaustics") && sandMaterial.GetTexture("_CoastCaustics") ? sandMaterial.GetTexture("_CoastCaustics").name : "none")}, coast {(sandMaterial.HasProperty("_CatwalksCoast") ? sandMaterial.GetFloat("_CatwalksCoast") : -1)}");
            else Log("Q57 beach sand renderer not found");
            Check(sandMaterial && sandMaterial.shader.name == "Candy Tropical/Sand" && Mathf.Approximately(sandMaterial.GetFloat("_ShoreLap"), MayhemMarina.ShoreLap) &&
                  sandMaterial.GetTexture("_CoastCaustics") && sandMaterial.GetFloat("_CatwalksCoast") > .5f && !ShaderUtil.ShaderHasError(sandMaterial.shader),
                "Q57 The beach sand glimmers like Cargo's and its wet line follows the lapping water");
        }

        // Cruise ships keep their distance: every hull vertex stays far from the lobby, the dock and the
        // toy-boat (Benchy) rings, and the outer liner still passes inside the 3D outer islands.
        public const float MinShipDistance = 320, BenchyClearance = 60;
        static readonly Vector2 Dock = new(-20.8f, -25);
        static Transform CruiseDistanceChecks(Transform lobby)
        {
            var fleet = lobby.GetComponentInChildren<MarinaCruiseShips>(true);
            Check(fleet && fleet.transform.childCount == 3, "Cruise The lobby has its three liners");
            if (!fleet) return null;
            float Flat(Vector3 world) { var p = lobby.InverseTransformPoint(world); return new Vector2(p.x, p.z).magnitude; }
            float FromDock(Vector3 world) { var p = lobby.InverseTransformPoint(world); return (new Vector2(p.x, p.z) - Dock).magnitude; }
            IEnumerable<Vector3> Hull(Transform ship) => ship.GetComponentsInChildren<MeshFilter>(true)
                .Where(f => f.sharedMesh && f.sharedMesh.isReadable)
                .SelectMany(f => f.sharedMesh.vertices.Select(v => f.transform.TransformPoint(v)));
            Transform nearestShip = null;
            float nearest = float.MaxValue, nearestDock = float.MaxValue, farthest = 0;
            foreach (Transform ship in fleet.transform)
            {
                var points = Hull(ship).ToArray();
                if (points.Length == 0) continue;
                float closest = points.Min(Flat);
                if (closest < nearest) { nearest = closest; nearestShip = ship; }
                nearestDock = Mathf.Min(nearestDock, points.Min(FromDock));
                farthest = Mathf.Max(farthest, points.Max(Flat));
                Log($"Cruise {ship.name}: hull {closest:0} to {points.Max(Flat):0} m from the lobby centre");
            }
            float benchy = 0;
            foreach (var boat in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                         .Where(t => t.name.StartsWith("Toy boat ") || t.name == "Harbor launch"))
                benchy = Mathf.Max(benchy, Flat(boat.position) + 15);
            if (benchy == 0) benchy = 245 + 15;
            var islands = lobby.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == "Marina outer islands");
            var islandMesh = islands ? islands.GetComponent<MeshFilter>().sharedMesh : null;
            float islandInner = islandMesh && islandMesh.isReadable ? islandMesh.vertices.Min(v => Flat(islands.transform.TransformPoint(v))) : 1000;
            Check(nearest >= MinShipDistance,
                $"Cruise The nearest liner hull stays {nearest:0} m from the lobby (minimum {MinShipDistance:0}; lanes start at {MarinaCruiseShips.InnerRoute:0} m, was 290)");
            Check(nearestDock >= MinShipDistance - 30, $"Cruise Liners stay {nearestDock:0} m from the boat dock");
            Check(nearest >= benchy + BenchyClearance,
                $"Cruise Liners stay {nearest - benchy:0} m outside the toy-boat route (furthest toy boat edge {benchy:0} m)");
            float outerLane = MarinaCruiseShips.InnerRoute + 2 * MarinaCruiseShips.RouteSpacing;
            Check(farthest + 5 < islandInner && outerLane + 25 < islandInner,
                $"Cruise The outer liner ({farthest:0} m) still passes inside the 3D outer islands ({islandInner:0} m)");
            return nearestShip;
        }

        static void CaptureCruiseShip(MayhemMarina marina, Transform ship)
        {
            if (!ship) return;
            var camera = new GameObject("Marina cruise capture camera").AddComponent<Camera>();
            camera.fieldOfView = 70;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 1500;
            try
            {
                var anchor = marina.Anchor("Arrival camera");
                camera.transform.position = anchor ? anchor.position : marina.transform.position + Vector3.up * 3;
                camera.transform.LookAt(ship.position + Vector3.up * 10);
                Object.DestroyImmediate(Shot(camera, Path.Combine(Path.GetFullPath("Logs/Captures/MarinaEnvironment"), "cruise-distance.png")));
            }
            finally { Object.DestroyImmediate(camera.gameObject); }
        }

        // Q59: palm crowns differ in frond count, reach, droop and colour, with the same leaf budget.
        static MeshRenderer CrownChecks(Transform lobby)
        {
            var crowns = MayhemMarina.PalmCrowns;
            Log("Q59 crowns: " + string.Join("; ", crowns.Select(c => $"{c.fronds} fronds x{c.reach:0.00} droop {c.droop:0.00} palette {c.palette} sun {c.sunFronds}")));
            int counts = crowns.Select(c => c.fronds).Distinct().Count();
            float reachLow = crowns.Count > 0 ? crowns.Min(c => c.reach) : 1, reachHigh = crowns.Count > 0 ? crowns.Max(c => c.reach) : 1;
            float droopLow = crowns.Count > 0 ? crowns.Min(c => c.droop) : 1, droopHigh = crowns.Count > 0 ? crowns.Max(c => c.droop) : 1;
            Check(crowns.Count >= 10, $"Q59 The lobby palms report their crowns ({crowns.Count})");
            Check(counts >= 3, $"Q59 Crowns differ in density ({counts} different frond counts, {crowns.Min(c => c.fronds)}-{crowns.Max(c => c.fronds)})");
            Check(reachHigh / reachLow > 1.2f && droopHigh / droopLow > 1.5f,
                $"Q59 Crowns differ in build and form (reach {reachLow:0.00}-{reachHigh:0.00}, droop {droopLow:0.00}-{droopHigh:0.00})");
            Check(crowns.Select(c => c.palette).Distinct().Count() == 3 && crowns.Sum(c => c.sunFronds) > 0,
                $"Q59 Crowns differ in colour (3 palettes, {crowns.Sum(c => c.sunFronds)} sun-yellowed fronds)");
            int leaflets = crowns.Sum(c => c.leaflets), before = crowns.Count * 8 * 14 * 2;
            Check(leaflets <= before * 1.05f, $"Q59 Leaf budget kept ({leaflets} leaflets, was {before})");
            var sunLeaf = lobby.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name.EndsWith("StudioLeafSun"));
            var uv3 = new List<Vector2>();
            var mesh = sunLeaf ? sunLeaf.GetComponent<MeshFilter>().sharedMesh : null;
            if (mesh && mesh.HasVertexAttribute(VertexAttribute.TexCoord3)) mesh.GetUVs(3, uv3);
            Check(sunLeaf && sunLeaf.sharedMaterial.shader.name == "DeadlyJenga/Marina Frond Sway" && uv3.Count(w => w.x > .05f) > 100,
                $"Q59 Sun-yellowed fronds sway in the breeze too ({uv3.Count(w => w.x > .05f)} moving vertices)");
            return sunLeaf;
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

        // Pictures for review: the beach edge from standing height and from the west deck,
        // a grove of palm crowns, and one sun-touched crown.
        static void CaptureShoreAndCrowns(MayhemMarina marina, MeshRenderer sunLeaf)
        {
            string folder = Path.GetFullPath("Logs/Captures/MarinaEnvironment");
            var camera = new GameObject("Marina shore capture camera").AddComponent<Camera>();
            camera.fieldOfView = 70;
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 900;
            try
            {
                var lobby = marina.transform;
                // The north cove: stand on the sand above the waterline and look out over the shallows.
                var shore = lobby.TransformPoint(new Vector3(-6.5f, 1.9f, 15.5f));
                camera.transform.position = shore;
                camera.transform.LookAt(lobby.TransformPoint(new Vector3(-9, -.5f, 21)));
                Object.DestroyImmediate(Shot(camera, Path.Combine(folder, "q57-shallows-a.png")));
                var wide = lobby.TransformPoint(new Vector3(-3, 9, 10));
                camera.transform.position = wide;
                camera.transform.LookAt(lobby.TransformPoint(new Vector3(-10, -.3f, 21)));
                Object.DestroyImmediate(Shot(camera, Path.Combine(folder, "q57-shallows-wide.png")));
                camera.transform.position = lobby.TransformPoint(new Vector3(-9, 9.5f, 4));
                camera.transform.LookAt(lobby.TransformPoint(new Vector3(-16, 4, 12)));
                camera.fieldOfView = 80;
                Object.DestroyImmediate(Shot(camera, Path.Combine(folder, "q59-palm-crowns.png")));
                if (sunLeaf)
                {
                    var crown = FirstPalm(sunLeaf);
                    var toward = lobby.position - crown.center; toward.y = 0;
                    camera.fieldOfView = 55;
                    camera.transform.position = crown.center + toward.normalized * 8f + Vector3.down * 1.5f;
                    camera.transform.LookAt(crown.center);
                    Object.DestroyImmediate(Shot(camera, Path.Combine(folder, "q59-sun-touched-crown.png")));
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
