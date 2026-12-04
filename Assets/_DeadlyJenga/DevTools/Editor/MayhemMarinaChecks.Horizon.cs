using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q62 (bigger, more numerous 3D islands), Q63 (panorama strips further out and
    // more of them) and the Q30 note (cruise ships further from the lobby), in the actual Marina lobby.
    // Batch entry: MayhemMarinaChecks.RunLobbyHorizon. Captures come first, so the same check also
    // records "before" pictures on older source (where its assertions are expected to fail).
    public static partial class MayhemMarinaChecks
    {
        // Measured on 2139de8a (run lobby-horizon-before): 5 islands, 3 painted pieces, 17 draw calls, 21.9k island triangles.
        const int BeforeIslandCount = 5, BeforeStripCount = 3;
        const float BeforeMeanIslandWidth = 99, BeforeLargestIsland = 188, BeforeStripRadius = 354, BeforeShipLane = 250;
        static readonly string[] BeforeIslandNames = { "Longback Ridge", "Needle Stack", "Split Saddle", "Shell Cay", "Pelican Keys" };

        public static void RunLobbyHorizon()
        {
            SessionState.SetBool(Key + "LobbyHorizon", true);
            RunLayout(false);
        }

        static float Bearing(Vector3 p) => Mathf.Repeat(Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg, 360);

        // Horizontal bearing range [center - half, center + half] covered by some points.
        static (float center, float half) BearingRange(IEnumerable<Vector3> points)
        {
            float reference = -1, low = 0, high = 0;
            foreach (var p in points)
            {
                float b = Bearing(p);
                if (reference < 0) reference = b;
                float d = Mathf.DeltaAngle(reference, b);
                low = Mathf.Min(low, d); high = Mathf.Max(high, d);
            }
            return (Mathf.Repeat(reference + (low + high) / 2, 360), (high - low) / 2);
        }

        static float Overlap((float center, float half) a, (float center, float half) b) =>
            a.half + b.half - Mathf.Abs(Mathf.DeltaAngle(a.center, b.center));

        static IEnumerator CheckLobbyHorizon(IslandLobby lobby)
        {
            var visual = MarinaVisual(lobby);
            var camera = Services.Session?.ActiveCamera;
            Check(camera, "Lobby has an active player camera");
            float far = camera.farClipPlane;
            var combined = visual.Find("Marina outer islands")?.GetComponent<MeshRenderer>();
            string stage = combined ? "after" : "before";
            yield return CaptureHorizon(visual, far, stage);

            Vector3[] Points(Renderer renderer)
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                return mesh.vertices.Select(v => visual.InverseTransformPoint(renderer.transform.TransformPoint(v))).ToArray();
            }
            float Width(Vector3[] points, float bearing)
            {
                var tangent = Quaternion.Euler(0, bearing, 0) * Vector3.right;
                var along = points.Select(p => Vector3.Dot(p, tangent)).ToArray();
                return along.Max() - along.Min();
            }

            // Islands: either the new shared mesh (split by its plan) or the five old renderers.
            var islands = new List<(string name, Vector3[] points)>();
            var islandRenderers = new List<Renderer>();
            if (combined)
            {
                islandRenderers.Add(combined);
                var plan = ((System.Array)typeof(MayhemMarina).GetField("OuterIslandPlan", AnyMember).GetValue(null)).Cast<ITuple>().ToArray();
                var centers = plan.Select(t => Quaternion.Euler(0, (float)t[1], 0) * Vector3.forward * (float)t[2]).ToArray();
                var groups = Points(combined).GroupBy(p =>
                {
                    var flat = new Vector3(p.x, 0, p.z); int best = 0;
                    for (int i = 1; i < centers.Length; i++) if ((flat - centers[i]).sqrMagnitude < (flat - centers[best]).sqrMagnitude) best = i;
                    return best;
                });
                foreach (var g in groups.OrderBy(g => g.Key)) islands.Add(((string)plan[g.Key][0], g.ToArray()));
            }
            else
                foreach (var name in BeforeIslandNames)
                {
                    var r = visual.Find(name)?.GetComponent<MeshRenderer>();
                    if (r) { islandRenderers.Add(r); islands.Add((name, Points(r))); }
                }
            var islandStats = islands.Select(i => (i.name, range: BearingRange(i.points), width: Width(i.points, BearingRange(i.points).center),
                inner: i.points.Min(p => new Vector2(p.x, p.z).magnitude), top: i.points.Max(p => p.y), count: i.points.Length)).ToArray();
            foreach (var s in islandStats)
                File.AppendAllText(Report, $"INFO island {s.name}: bearing {s.range.center:0}±{s.range.half:0.0}, width {s.width:0} m, inner edge {s.inner:0} m, top {s.top:0} m, {s.count} vertices\n");

            // Painted strips: each connected piece of the two painting meshes is one strip.
            var stripRenderers = new[] { "Marina distant island backdrop", "Painted candy resort islands" }
                .Select(n => visual.Find(n)?.GetComponent<MeshRenderer>()).Where(r => r).ToArray();
            var strips = new List<(string owner, Vector3[] points)>();
            foreach (var r in stripRenderers)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh; var points = Points(r);
                var parent = Enumerable.Range(0, points.Length).ToArray();
                int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
                var tris = mesh.triangles;
                for (int t = 0; t < tris.Length; t += 3) { parent[Root(tris[t + 1])] = Root(tris[t]); parent[Root(tris[t + 2])] = Root(tris[t]); }
                foreach (var piece in Enumerable.Range(0, points.Length).GroupBy(Root))
                    strips.Add((r.name, piece.Select(i => points[i]).ToArray()));
            }
            var stripStats = strips.Select(s => (s.owner, range: BearingRange(s.points), radius: s.points.Min(p => new Vector2(p.x, p.z).magnitude))).ToArray();
            foreach (var s in stripStats)
                File.AppendAllText(Report, $"INFO strip {s.owner}: bearing {s.range.center:0}±{s.range.half:0.0}, radius {s.radius:0} m\n");

            var horizon = islandRenderers.Concat(stripRenderers).ToArray();
            var materials = horizon.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToArray();
            int draws = horizon.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
            int islandTriangles = islandRenderers.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
            int stripTriangles = stripRenderers.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
            float farthest = horizon.SelectMany(Points).Max(p => p.magnitude);
            var fleet = lobby.GetComponentInChildren<MarinaCruiseShips>(true);
            var lanes = fleet ? fleet.transform.Cast<Transform>().Select(t => new Vector2(t.localPosition.x, t.localPosition.z).magnitude).OrderBy(d => d).ToArray() : new float[0];
            File.AppendAllText(Report, $"INFO {stage}: islands={islands.Count} meanWidth={(islandStats.Length > 0 ? islandStats.Average(s => s.width) : 0):0} largest={(islandStats.Length > 0 ? islandStats.Max(s => s.width) : 0):0} " +
                $"strips={strips.Count} nearestStrip={(stripStats.Length > 0 ? stripStats.Min(s => s.radius) : 0):0} renderers={horizon.Length} drawCalls={draws} materials={materials.Length} " +
                $"islandTris={islandTriangles} stripTris={stripTriangles} farthest={farthest:0} far={far:0} lobbyRadius={lobby.Radius:0} ships=[{string.Join(", ", lanes.Select(d => d.ToString("0")))}]\n");

            // Q62: more and bigger islands, still cheap.
            Check(combined, "Outer islands share one mesh renderer");
            Check(islands.Count >= 8 && islands.Count > BeforeIslandCount, $"Island count increased: {islands.Count} (was {BeforeIslandCount})");
            Check(islandStats.All(s => s.count > 400 && s.width > 50), "Every planned island is built and at least 50 m wide");
            float meanWidth = islandStats.Average(s => s.width), largest = islandStats.Max(s => s.width);
            Check(meanWidth >= BeforeMeanIslandWidth * 1.15f && largest > BeforeLargestIsland,
                $"Islands are bigger: mean width {meanWidth:0} m (was {BeforeMeanIslandWidth}), largest {largest:0} m (was {BeforeLargestIsland})");
            Check(combined.sharedMaterials.Length <= 4 && combined.GetComponent<MeshFilter>().sharedMesh.subMeshCount <= 4,
                "Whole archipelago draws with at most four shared materials");
            Check(islandTriangles <= 45000, $"Archipelago stays within 45k triangles ({islandTriangles})");
            Check(!combined.GetComponentInChildren<Collider>() && combined.GetComponents<MonoBehaviour>().Length == 0, "Islands have no colliders or scripts");

            // Q63: strips further out, more of them, layered behind the islands.
            Check(strips.Count >= 8 && strips.Count > BeforeStripCount, $"Painted strip count increased: {strips.Count} (was {BeforeStripCount})");
            float nearest = stripStats.Min(s => s.radius);
            Check(nearest >= 560 && nearest > BeforeStripRadius, $"Every painted strip sits at least 560 m out (nearest {nearest:0} m, was {BeforeStripRadius})");
            Check(islandStats.Max(s => s.inner) < nearest, "3D islands stand in front of the painted strips");
            var resorts = stripStats.Where(s => s.owner == "Painted candy resort islands").Select(s => s.range).ToList();
            var approved = stripStats.Where(s => s.owner == "Marina distant island backdrop").Select(s => s.range)
                .FirstOrDefault(r => Mathf.Abs(Mathf.DeltaAngle(r.center, 6.5f)) < 5);
            Check(approved.half > 35, "Original painted chain arc kept whole");
            resorts.Add(approved);
            foreach (var s in islandStats)
                Check(resorts.All(r => Overlap(s.range, r) < 1.5f), $"{s.name} does not cover a resort strip or the original chain");

            // Far clip, fog and sky.
            Check(farthest + lobby.Radius + 5 <= far, $"Farthest horizon point ({farthest:0} m) stays inside the {far:0} m far clip from the lobby edge");
            Check(RenderSettings.fog && Mathf.Exp(-RenderSettings.fogDensity * farthest) > .6f, "Fog tints but does not erase the far horizon");
            Check(RenderSettings.skybox && RenderSettings.skybox.GetFloat("_CoastDay") > .5f, "Marina coastal sky behind the strips");
            foreach (var r in stripRenderers)
                Check(r.sharedMaterial.shader.isSupported && r.sharedMaterial.GetTexture("_CoastHorizon") && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off,
                    r.name + " uses the supported painted coast shader with its artwork");
            Check(materials.Length <= 6 && draws <= 6, $"Horizon materials ({materials.Length}) and draw calls ({draws}) stay bounded");

            // Q30 note: cruise ships further from the lobby, and clear of the islands.
            Check(lanes.Length == 3 && lanes[0] >= 280 && lanes[0] > BeforeShipLane + 20, $"Nearest cruise lane moved out to {(lanes.Length > 0 ? lanes[0] : 0):0} m (was {BeforeShipLane})");
            Check(lanes.Length == 3 && lanes[2] + 25 < islandStats.Min(s => s.inner), "Outer cruise lane passes inside the 3D islands");
        }

        static IEnumerator CaptureHorizon(Transform visual, float far, string stage)
        {
            yield return null;
            var shots = new List<(string name, Vector3 eye, Vector3 look)>();
            foreach (int bearing in new[] { 0, 60, 120, 180, 240, 300 })
                shots.Add(("bearing-" + bearing.ToString("000"), new Vector3(0, 16, 3), Quaternion.Euler(0, bearing, 0) * Vector3.forward));
            shots.Add(("arrival", new Vector3(-11, 3.1f, -8.9f), Quaternion.Euler(0, 200, 0) * Vector3.forward));
            foreach (var shot in shots)
            {
                var eye = visual.TransformPoint(shot.eye);
                var go = new GameObject("Horizon capture camera"); var cam = go.AddComponent<Camera>();
                cam.enabled = false; cam.clearFlags = CameraClearFlags.Skybox; cam.fieldOfView = 50; cam.nearClipPlane = .1f; cam.farClipPlane = far;
                cam.stereoTargetEye = StereoTargetEyeMask.None; cam.allowHDR = true;
                var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = true; data.requiresDepthTexture = true; data.allowXRRendering = false;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(visual.TransformDirection(shot.look + Vector3.down * .04f)));
                var rt = new RenderTexture(1920, 1080, 24); cam.targetTexture = rt; var previous = RenderTexture.active;
                try
                {
                    cam.Render(); RenderTexture.active = rt;
                    var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); image.Apply();
                    string path = Path.GetFullPath(ProjectPath.Report($"LobbyHorizon-{stage}-{shot.name}.png"));
                    File.WriteAllBytes(path, image.EncodeToPNG()); Object.Destroy(image);
                    File.AppendAllText(Report, "CAPTURE FILE " + path + "\n");
                }
                finally { RenderTexture.active = previous; cam.targetTexture = null; rt.Release(); Object.Destroy(rt); Object.Destroy(go); }
                yield return null;
            }
        }
    }
}
