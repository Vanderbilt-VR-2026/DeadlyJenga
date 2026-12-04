using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q31 horizon cleanup (no near 3D islands; a soft painted island chain all the way round), Q63
    // (strips far out) and the Q30 note (cruise ships further from the lobby), in the actual Marina lobby.
    // Batch entry: MayhemMarinaChecks.RunLobbyHorizon. Captures come first, so the same check also
    // records "before" pictures on older source (where its assertions are expected to fail).
    public static partial class MayhemMarinaChecks
    {
        // Measured on 2139de8a (run lobby-horizon-before).
        const float BeforeShipLane = 250;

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

        static IEnumerator CheckLobbyHorizon(IslandLobby lobby)
        {
            var visual = MarinaVisual(lobby);
            var camera = Services.Session?.ActiveCamera;
            Check(camera, "Lobby has an active player camera");
            float far = camera.farClipPlane;
            var oldIslands = visual.Find("Marina outer islands")?.GetComponent<MeshRenderer>();
            string stage = oldIslands ? "before" : "after";
            yield return CaptureHorizon(visual, far, stage);

            Vector3[] Points(Renderer renderer)
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                return mesh.vertices.Select(v => visual.InverseTransformPoint(renderer.transform.TransformPoint(v))).ToArray();
            }

            // Painted strips: each connected piece of the two painting meshes is one strip.
            var chain = visual.Find("Marina distant island backdrop")?.GetComponent<MeshRenderer>();
            var resortsRenderer = visual.Find("Painted candy resort islands")?.GetComponent<MeshRenderer>();
            var stripRenderers = new[] { chain, resortsRenderer }.Where(r => r).ToArray();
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

            // Largest bearing gap the painted chain leaves uncovered.
            var covered = stripStats.Where(s => s.owner == "Marina distant island backdrop")
                .Select(s => (from: Mathf.Repeat(s.range.center - s.range.half, 360), to: s.range.half * 2)).OrderBy(s => s.from).ToArray();
            float gap = 360;
            if (covered.Length > 0)
            {
                gap = 0; float reach = covered[0].from + covered[0].to;
                foreach (var c in covered.Skip(1)) { gap = Mathf.Max(gap, c.from - reach); reach = Mathf.Max(reach, c.from + c.to); }
                gap = Mathf.Max(gap, covered[0].from + 360 - reach);
            }

            var horizon = stripRenderers.Concat(oldIslands ? new Renderer[] { oldIslands } : new Renderer[0]).ToArray();
            var materials = horizon.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToArray();
            int draws = horizon.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
            int stripTriangles = stripRenderers.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
            float farthest = horizon.SelectMany(Points).Max(p => p.magnitude);
            var fleet = lobby.GetComponentInChildren<MarinaCruiseShips>(true);
            var lanes = fleet ? fleet.transform.Cast<Transform>().Select(t => new Vector2(t.localPosition.x, t.localPosition.z).magnitude).OrderBy(d => d).ToArray() : new float[0];
            float nearest = stripStats.Length > 0 ? stripStats.Min(s => s.radius) : 0;
            File.AppendAllText(Report, $"INFO {stage}: strips={strips.Count} nearestStrip={nearest:0} chainGap={gap:0.0} renderers={horizon.Length} drawCalls={draws} " +
                $"materials={materials.Length} stripTris={stripTriangles} farthest={farthest:0} far={far:0} lobbyRadius={lobby.Radius:0} ships=[{string.Join(", ", lanes.Select(d => d.ToString("0")))}]\n");

            // Q31: no near 3D islands or candy towers; one soft painted chain all the way round.
            Check(!oldIslands, "Near 3D outer islands and candy towers are gone");
            Check(chain && resortsRenderer, "Painted chain and resort strips are built");
            foreach (var r in stripRenderers)
                Check(r.sharedMaterial && r.sharedMaterial.shader.name == "Candy Tropical/Far Horizon Strip" && r.sharedMaterial.GetTexture("_MainTex")
                    && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off && !r.GetComponentInChildren<Collider>(),
                    r.name + " uses the soft far-horizon strip shader with its artwork, no shadows or colliders");
            Check(gap < 6, $"Painted chain wraps the whole horizon (largest gap {gap:0.0}°)");
            Check(nearest >= 560, $"Every painted strip sits at least 560 m out (nearest {nearest:0} m)");

            // Far clip, fog and sky.
            Check(farthest + lobby.Radius + 5 <= far, $"Farthest horizon point ({farthest:0} m) stays inside the {far:0} m far clip from the lobby edge");
            Check(RenderSettings.fog && Mathf.Exp(-RenderSettings.fogDensity * farthest) > .6f, "Fog tints but does not erase the far horizon");
            Check(RenderSettings.skybox && RenderSettings.skybox.GetFloat("_CoastDay") > .5f, "Marina coastal sky behind the strips");
            Check(materials.Length <= 3 && draws <= 3, $"Horizon materials ({materials.Length}) and draw calls ({draws}) stay bounded");
            Check(stripTriangles <= 4000, $"Painted strips stay within 4k triangles ({stripTriangles})");

            // Q30 note: cruise ships stay out on the water, inside the painted horizon.
            Check(lanes.Length == 3 && lanes[0] >= 280 && lanes[0] > BeforeShipLane + 20, $"Nearest cruise lane at {(lanes.Length > 0 ? lanes[0] : 0):0} m (was {BeforeShipLane})");
            Check(lanes.Length == 3 && lanes[2] + 25 < nearest, "Outer cruise lane passes inside the painted strips");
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
