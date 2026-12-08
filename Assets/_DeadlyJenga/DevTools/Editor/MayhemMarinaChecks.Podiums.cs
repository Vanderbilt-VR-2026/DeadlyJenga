using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q67 (podium metals and engraved plates), Q68 (podium drum z-fighting),
    // Q69 (no seal/"manatee" in the lobby) and Q71 (tikis face the lobby) in the actual Marina.
    // Batch entry: MayhemMarinaChecks.RunPodiums.
    public static partial class MayhemMarinaChecks
    {
        public static void RunPodiums()
        {
            SessionState.SetBool(Key + "Podiums", true);
            RunLayout(false);
        }

        // The podium check plus the world-physics lane's Marina check, in one editor run.
        public static void RunPodiumsAndPhysics()
        {
            SessionState.SetBool(Key + "PodiumsPhysics", true);
            RunPodiums();
        }

        static IEnumerator CheckPodiums(IslandLobby lobby)
        {
            var visual = MarinaVisual(lobby);
            var marina = lobby.GetComponent<MayhemMarina>();
            CheckPodiumMetals(visual);
            CheckEngravedPlates(visual);
            CheckDrumTops(visual);
            yield return CheckNoSeal(lobby);
            CheckTikiFacing(visual, marina);
            yield return CheckTikis(lobby);
            yield return CapturePodiums(lobby, visual, marina);
            if (SessionState.GetBool(Key + "PodiumsPhysics", false))
            {
                SessionState.SetBool(Key + "PodiumsPhysics", false);
                yield return CheckMarinaPhysics(lobby);
            }
        }

        static T Member<T>(string name) => (T)typeof(MayhemMarina).GetField(name, AnyMember).GetValue(null);

        static void CheckPodiumMetals(Transform visual)
        {
            var renderers = visual.GetComponentsInChildren<MeshRenderer>(true);
            var hues = new List<Vector3>();
            foreach (var metal in MarinaPodium.Metals)
            {
                var users = renderers.Where(r => r.name.EndsWith(" " + metal)).ToArray();
                Check(users.Length >= 2 && users.Select(r => r.sharedMaterial).Distinct().Count() == 1,
                    $"{metal}: step and drum share one material ({users.Length} renderers)");
                var m = users[0].sharedMaterial;
                Check(m.shader.name == "Candy Tropical/Marina Podium Lustre" && m.enableInstancing &&
                    m.shader.isSupported && !ShaderUtil.ShaderHasError(m.shader),
                    $"{metal}: supported per-eye podium shader with instancing");
                // Q88: on Quest (no reflection probe) full metal renders black, so the metals are
                // tinted diffuse colour to avoid black results on mobile and a brushed normal map.
                Check(m.GetFloat("_Metallic") is >= .15f and <= .30f && m.GetFloat("_Smoothness") is >= .5f and <= .8f && m.GetTexture("_BumpMap") && m.GetFloat("_Lustre") >= .4f,
                    $"{metal}: tinted low-metallic brushed finish (metallic {m.GetFloat("_Metallic"):F2}, smoothness {m.GetFloat("_Smoothness"):F2})");
                Color.RGBToHSV(m.GetColor("_BaseColor"), out float h, out float s, out float v);
                Check(v >= .6f, $"{metal}: albedo is bright, not near black (value {v:F2})");
                hues.Add(new Vector3(h * 360, s, v));
                File.AppendAllText(Report, $"{metal} hue={h * 360:F0} sat={s:F2} val={v:F2}\n");
            }
            Check(hues[0].x is > 32 and < 55 && hues[0].y > .45f, "1st is gold");
            Check(hues[1].y < .1f && hues[1].z > .8f, "2nd is silver");
            Check(hues[2].x is > 5 and < 28 && hues[2].x < hues[0].x - 10 && hues[2].y > .45f, "3rd is a reddish bronze, redder than the gold");
            var all = renderers.Where(r => MarinaPodium.Metals.Any(f => r.name.EndsWith(" " + f)) || r.name.EndsWith(" " + MarinaFinish.PodiumEngraving))
                .Select(r => r.sharedMaterial).Distinct().Count();
            Check(all == 4, $"Whole podium uses four shared materials ({all})");
        }

        static void CheckEngravedPlates(Transform visual)
        {
            var podium = Member<Vector3>("FamePodium");
            var steps = Member<Vector3[]>("FameSteps");
            var turn = Member<Quaternion>("FameTurn");
            var filters = visual.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh && !f.GetComponentInParent<MarinaFamePiston>()).ToArray();
            Vector3[] World(MeshFilter f) => f ? f.sharedMesh.vertices.Select(f.transform.TransformPoint).ToArray() : new Vector3[0];
            var groove = World(filters.FirstOrDefault(f => f.name.EndsWith(" " + MarinaFinish.PodiumEngraving)));
            Check(groove.Length > 0, "Engraved groove floors exist");
            for (int i = 0; i < steps.Length; i++)
            {
                var top = podium + turn * steps[i];
                var outward = visual.rotation * (turn * Vector3.back);
                var right = Vector3.Cross(outward, Vector3.up).normalized;
                var face = visual.TransformPoint(top - Vector3.up * (steps[i].y * .5f)) + outward * .5f;
                bool OnPlate(Vector3 p) => Mathf.Abs(Vector3.Dot(p - face, right)) < MarinaPodium.PlateWidth * .5f + .002f &&
                    Mathf.Abs(p.y - face.y) < MarinaPodium.PlateHeight * .5f + .002f && Vector3.Dot(p - face, outward) is > 0 and < .05f;
                var cut = groove.Where(OnPlate).ToArray();
                var skin = World(filters.First(f => f.name.EndsWith(" " + MarinaPodium.Metals[i]))).Where(OnPlate).ToArray();
                Check(cut.Length > 40 && skin.Length > 40, $"{MarinaPodium.Labels[i]} plate carries its engraving ({cut.Length} groove, {skin.Length} skin vertices)");
                float wide = cut.Max(p => Vector3.Dot(p - face, right)) - cut.Min(p => Vector3.Dot(p - face, right));
                float tall = cut.Max(p => p.y) - cut.Min(p => p.y);
                float depth = skin.Max(p => Vector3.Dot(p - face, outward)) - cut.Max(p => Vector3.Dot(p - face, outward));
                Check(wide > .15f && wide < MarinaPodium.PlateWidth && tall > .08f && tall < MarinaPodium.PlateHeight,
                    $"{MarinaPodium.Labels[i]} letters span {wide:F3} x {tall:F3} m on the plate");
                Check(depth > .0025f, $"{MarinaPodium.Labels[i]} letters are cut {depth * 1000:F1} mm below the plate surface");
            }
        }

        // No two upward faces of a podium drum may overlap at the same height (Q68 z-fighting).
        static void CheckDrumTops(Transform visual)
        {
            var pistons = visual.GetComponentsInChildren<MarinaFamePiston>(true);
            Check(pistons.Length == 3, "Three podium drums built");
            foreach (var piston in pistons)
            {
                var tops = new List<(Vector3 a, Vector3 b, Vector3 c)>();
                foreach (var filter in piston.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter.sharedMesh;
                    var v = mesh.vertices;
                    var t = mesh.triangles;
                    for (int k = 0; k < t.Length; k += 3)
                    {
                        Vector3 a = filter.transform.TransformPoint(v[t[k]]), b = filter.transform.TransformPoint(v[t[k + 1]]), c = filter.transform.TransformPoint(v[t[k + 2]]);
                        var n = Vector3.Cross(b - a, c - a);
                        if (n.sqrMagnitude > 1e-12f && n.normalized.y > .995f) tops.Add((a, b, c));
                    }
                }
                int samples = 0, fights = 0;
                var center = piston.transform.position;
                for (int x = -30; x <= 30; x++)
                for (int z = -30; z <= 30; z++)
                {
                    // Off-grid sample points so none falls exactly on a shared triangle edge.
                    var p = new Vector2(center.x + x * .0197f + .00113f, center.z + z * .0193f + .00071f);
                    var heights = new List<float>();
                    foreach (var (a, b, c) in tops)
                        if (Inside(p, a, b, c, out float y)) heights.Add(y);
                    if (heights.Count == 0) continue;
                    samples++;
                    heights.Sort();
                    for (int k = 1; k < heights.Count; k++)
                        if (heights[k] - heights[k - 1] < .0005f) { fights++; break; }
                }
                Check(samples > 500 && fights == 0, $"{piston.name}: no coplanar overlapping tops ({samples} samples, {fights} overlaps)");
            }
        }

        static bool Inside(Vector2 p, Vector3 a, Vector3 b, Vector3 c, out float y)
        {
            y = 0;
            Vector2 A = new(a.x, a.z), B = new(b.x, b.z), C = new(c.x, c.z);
            float d = (B.y - C.y) * (A.x - C.x) + (C.x - B.x) * (A.y - C.y);
            if (Mathf.Abs(d) < 1e-12f) return false;
            float u = ((B.y - C.y) * (p.x - C.x) + (C.x - B.x) * (p.y - C.y)) / d;
            float w = ((C.y - A.y) * (p.x - C.x) + (A.x - C.x) * (p.y - C.y)) / d;
            if (u <= 0 || w <= 0 || u + w >= 1) return false;
            y = u * a.y + w * b.y + (1 - u - w) * c.y;
            return true;
        }

        static IEnumerator CheckNoSeal(IslandLobby lobby)
        {
            var controls = lobby.GetComponent<IWildlifeControls>();
            float until = Time.realtimeSinceStartup + 8;
            IWildlifeActor[] wild;
            while (!MarinaResidentRoster(controls, (wild = lobby.GetComponentsInChildren<IWildlifeActor>()).Select(a => a.Species)) &&
                Time.realtimeSinceStartup < until) yield return null;
            Check(controls.Species.Contains(IslandLobby.MarinaLeftOutSpecies), "Seal is still a known species (menus and audio keep their order)");
            Check(MarinaResidentRoster(controls, wild.Select(a => a.Species)),
                $"Marina roster among {wild.Length} animals excludes automatic seal/manatee and ray");
            Check(!lobby.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("Island wildlife") && t.name.ToLowerInvariant().Contains(IslandLobby.MarinaLeftOutSpecies)),
                "No seal object or collider left anywhere in the lobby");
        }

        static void CheckTikiFacing(Transform visual, MayhemMarina marina)
        {
            var heart = Member<Vector3>("LobbyHeart");
            Check(marina.TikiPoses.Count == 3, "Three tiki poses recorded");
            foreach (var pose in marina.TikiPoses)
            {
                var forward = pose.rotation * Vector3.forward;
                var toward = heart - pose.position;
                forward.y = toward.y = 0;
                float dot = Vector3.Dot(forward.normalized, toward.normalized);
                Check(dot > .7f, $"Tiki at {pose.position.x:F1}, {pose.position.z:F1} faces the lobby centre (dot {dot:F2})");
                // The collision shell is built through the same facing: probe straight at the face and the back.
                var chest = visual.TransformPoint(pose.position + Vector3.up * 1.5f);
                var look = visual.TransformDirection(forward.normalized);
                bool front = Physics.Raycast(chest + look * 2.5f, -look, out var a, 2.5f, 1 << Layers.Surface, QueryTriggerInteraction.Ignore);
                bool back = Physics.Raycast(chest - look * 2.5f, look, out var b, 2.5f, 1 << Layers.Surface, QueryTriggerInteraction.Ignore);
                Check(front && back && a.distance > .2f && b.distance > .2f, $"Tiki collider surrounds the turned carving (front hit at {a.distance:F2} m, back at {b.distance:F2} m)");
            }
        }

        static IEnumerator CapturePodiums(IslandLobby lobby, Transform visual, MayhemMarina marina)
        {
            var output = new CaptureOutput("podiums-q67-q71");
            var camera = new GameObject("Podium capture camera").AddComponent<Camera>();
            camera.fieldOfView = 50;
            camera.nearClipPlane = .03f;
            var texture = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
            camera.targetTexture = texture;
            var picture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            var podium = Member<Vector3>("FamePodium");
            Vector3 At(float x, float y, float z) => visual.TransformPoint(podium + new Vector3(x, y, z));
            var shots = new List<(string name, Vector3 eye, Vector3 target)>
            {
                ("podiums-front", At(0, 1.0f, -3.4f), At(0, .45f, 0)),
                ("podiums-plates-close", At(.2f, .75f, -1.35f), At(0, .35f, -.5f)),
                ("podium-drum-top", At(.6f, 1.9f, -1.6f), At(0, .76f, 0)),
            };
            for (int i = 0; i < marina.TikiPoses.Count; i++)
            {
                var pose = marina.TikiPoses[i];
                var face = visual.TransformPoint(pose.position + Vector3.up * 1.6f);
                var look = visual.TransformDirection(pose.rotation * Vector3.forward);
                shots.Add(($"tiki-{i + 1}-face", face + look * 4f + Vector3.up * .3f, face));
            }
            try
            {
                foreach (var (name, eye, target) in shots)
                {
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                    yield return null;
                    camera.Render();
                    RenderTexture.active = texture;
                    picture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                    picture.Apply();
                    RenderTexture.active = null;
                    string path = output.PathFor(name + ".png");
                    File.WriteAllBytes(path, picture.EncodeToPNG());
                    output.Add(path, name, "image", 1600, 900);
                    File.AppendAllText(Report, "CAPTURE FILE " + Path.GetFullPath(path) + "\n");
                }

                // Q88: Quest has no reflection probe, so render the podiums with every reflection off
                // and read the real pixel colour of each podium drum.
                float savedReflections = RenderSettings.reflectionIntensity;
                var probes = Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None).Where(p => p.enabled).ToArray();
                RenderSettings.reflectionIntensity = 0;
                foreach (var probe in probes) probe.enabled = false;
                try
                {
                    var eye = At(0, 1.0f, -3.4f);
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(At(0, .45f, 0) - eye));
                    yield return null;
                    camera.Render();
                    RenderTexture.active = texture;
                    picture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                    picture.Apply();
                    RenderTexture.active = null;
                    string path = output.PathFor("q88-podiums-no-reflections.png");
                    File.WriteAllBytes(path, picture.EncodeToPNG());
                    output.Add(path, "q88-podiums-no-reflections", "image", 1600, 900);
                    File.AppendAllText(Report, "CAPTURE FILE " + Path.GetFullPath(path) + "\n");

                    var bright = picture.GetPixels32();
                    var finishes = MarinaPodium.Metals.Select(MarinaPodium.Material).ToArray();
                    var strengths = finishes.Select(material => material.GetFloat("_Lustre")).ToArray();
                    Color32[] unpolished;
                    try
                    {
                        foreach (var finish in finishes) finish.SetFloat("_Lustre", 0);
                        RenderTexture.active = texture;
                        camera.Render();
                        RenderTexture.active = texture;
                        picture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                        picture.Apply();
                        unpolished = picture.GetPixels32();
                        RenderTexture.active = null;
                    }
                    finally
                    {
                        for (int i = 0; i < finishes.Length; i++) finishes[i].SetFloat("_Lustre", strengths[i]);
                    }
                    int highlightPixels = 0;
                    for (int i = 0; i < bright.Length; i++)
                    {
                        var a = bright[i];
                        var b = unpolished[i];
                        if (a.r + a.g + a.b - b.r - b.g - b.b > 32) highlightPixels++;
                    }
                    Check(highlightPixels > 800, $"The metal produces visible lustre without probes ({highlightPixels} lit pixels)");

                    var steps = Member<Vector3[]>("FameSteps");
                    for (int i = 0; i < steps.Length; i++)
                    {
                        var sum = Color.clear;
                        int count = 0;
                        // Sample the bare metal of each drum's front (the step faces carry the dark
                        // engraved plate across most of their width, which is not the metal colour).
                        foreach (float side in new[] { -.2f, 0f, .2f })
                        {
                            var spot = At(steps[i].x + side, steps[i].y + .085f, -Mathf.Sqrt(.47f * .47f - side * side) - .006f);
                            var vp = camera.WorldToViewportPoint(spot);
                            int px = Mathf.RoundToInt(vp.x * 1600), py = Mathf.RoundToInt(vp.y * 900);
                            for (int x = -3; x <= 3; x++)
                            for (int y = -3; y <= 3; y++)
                            {
                                var pixel = bright[Mathf.Clamp(py + y, 0, 899) * 1600 + Mathf.Clamp(px + x, 0, 1599)];
                                sum += (Color)pixel;
                                count++;
                            }
                        }
                        var c = sum / count;
                        Color.RGBToHSV(c, out float h, out float s, out float v);
                        float luminance = .2126f * c.r + .7152f * c.g + .0722f * c.b;
                        var metal = MarinaPodium.Metals[i];
                        File.AppendAllText(Report, $"{metal} no-reflection pixel rgb=({c.r:F2},{c.g:F2},{c.b:F2}) hue={h * 360:F0} sat={s:F2} lum={luminance:F2}\n");
                        Check(luminance > .2f, $"{metal}: reads bright without reflections (luminance {luminance:F2}, not black)");
                        bool hue = i switch
                        {
                            0 => h * 360 is > 25 and < 60 && s > .3f,
                            1 => s < .25f,
                            _ => h * 360 is > 4 and < 35 && s > .3f,
                        };
                        Check(hue, $"{metal}: still reads as {(i == 0 ? "gold" : i == 1 ? "silver" : "bronze")} without reflections (hue {h * 360:F0}, sat {s:F2})");
                    }
                }
                finally
                {
                    RenderSettings.reflectionIntensity = savedReflections;
                    foreach (var probe in probes) if (probe) probe.enabled = true;
                }
                output.Finish(false);
            }
            finally
            {
                camera.targetTexture = null;
                Object.Destroy(camera.gameObject);
                Object.Destroy(texture);
                Object.Destroy(picture);
            }
        }
    }
}
