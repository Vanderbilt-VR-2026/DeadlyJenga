using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    // Gift shop Q108-Q110 in the real Lobby.unity Play Mode with the XR simulator (no physical Quest claim):
    // - Q109: every item on the two back-wall bays rests within 2 cm of a shelf (or of the item it is stacked on),
    //   none overlap, none poke into the wall, and each shelf's spacing is even;
    // - Q108: the hero suit opening, its housing roof, canopy and the HERO SUITS sign sit just above the half-size suits;
    // - Q110: the new props are there, each under 10k triangles, and a 0.9 m wide player still reaches every display.
    // Stills (before/after by the studio bake) and the simulated headset's eye view go to Logs/Validation/GiftShopFill.
    // Report: Logs/Validation/GiftShopFillChecks.txt.
    [InitializeOnLoad]
    public static class GiftShopFillChecks
    {
        const string Key = "GiftShopFillChecks";
        const string Seen = "DeadlyJenga.MovementTutorialSeen.VR", Mode = "DeadlyJenga.PreferredControlMode";
        static string Report => ProjectPath.Report("GiftShopFillChecks.txt");
        static string Shots => Path.GetFullPath("Logs/Validation/GiftShopFill");
        static bool failed;

        static GiftShopFillChecks() { EditorApplication.playModeStateChanged += State; }

        [MenuItem("Tools/Deadly Jenga/Lobby/Check gift shop fill (Q108-Q110)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            Directory.CreateDirectory(Shots);
            File.WriteAllText(Report, "Gift shop Q108-Q110: real Lobby.unity Play Mode, XR simulator. No physical Quest or network claim.\n");
            SessionState.SetBool(Key + "Legacy", SessionState.GetBool(IslandLobby.LegacyLobbyPreference, false));
            SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
            Preferences(true);
            SessionState.SetBool(Key + "Failed", false);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        // Start in VR mode with the movement tutorial already seen; restore the user's values afterwards.
        static void Preferences(bool prepare)
        {
            foreach (var key in new[] { Seen, Mode })
            {
                if (prepare) SessionState.SetInt(Key + key, PlayerPrefs.GetInt(key, -1));
                int value = prepare ? (key == Seen ? 1 : 2) : SessionState.GetInt(Key + key, -1);
                if (value < 0) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetInt(key, value);
            }
            PlayerPrefs.Save();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failed = false;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("Gift shop fill checks"); Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                Preferences(false);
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
            SimRig.Stop();
            SessionState.SetBool(Key + "Failed", failed);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        const float Floor = 1.89f;

        static IEnumerator Checks()
        {
            Application.runInBackground = true; AudioListener.volume = 0;
            SimRig.head = new Pose(new Vector3(0, 1.45f, 0), Quaternion.identity);
            SimRig.Start();
            float deadline = Time.realtimeSinceStartup + 90; IslandLobby lobby = null;
            while ((!(lobby = Object.FindFirstObjectByType<IslandLobby>()) || Services.Session?.ActiveCamera == null) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!lobby) throw new InvalidOperationException("Lobby did not load");
            MayhemMarina marina = null;
            while (!(marina = lobby.GetComponent<MayhemMarina>()) || !marina.Built)
            {
                if (Time.realtimeSinceStartup > deadline) throw new InvalidOperationException("Marina did not build");
                yield return null;
            }
            var keyboardRig = DeadlyJenga.Presentation.PcSimulatedVR.Instance;
            if (keyboardRig) keyboardRig.enabled = false;
            yield return Wait(4);
            var dressing = marina.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.EndsWith("Gift shop dressing"));
            Check(dressing, "Studio gift shop loaded");
            if (!dressing) yield break;
            var visual = dressing.parent;
            var layoutText = Resources.Load<TextAsset>("MayhemMarina/Studio/StudioLayout").text;
            string tag = layoutText.Contains("giftShopFix") ? "after" : "before";
            Log($"INFO studio bake state: {tag} (giftShopFix {(tag == "after" ? "present" : "absent")})");

            ShelfItems(layoutText);
            SkinSuits(visual);
            Props(visual);
            Walkway(visual);

            // ---------- Stills ----------
            Directory.CreateDirectory(Shots);
            Vector3 W(float x, float y, float z) => visual.TransformPoint(new Vector3(x, y, z));
            Capture(W(8.4f, 2.75f, 4.1f), W(15f, 2.2f, 4.1f), 70, tag + "-entrance.png");
            Capture(W(12.6f, 2.7f, 3.2f), W(16.5f, 2.35f, -0.6f), 62, tag + "-back-right.png");
            Capture(W(15.3f, 2.5f, 2.6f), W(16.5f, 2.4f, 0.1f), 55, tag + "-back-right-shelves.png");
            Capture(W(12.6f, 2.7f, 5.0f), W(16.5f, 2.35f, 8.8f), 62, tag + "-back-left.png");
            Capture(W(12.9f, 2.6f, 4.6f), W(13.35f, 3.0f, 10f), 70, tag + "-hero-wall.png");
            Capture(W(12f, 5.6f, -1.2f), W(12.5f, 1.9f, 5.5f), 75, tag + "-overview.png");
            Capture(W(11.6f, 2.45f, 5.4f), W(13.4f, 2.0f, 7.05f), 60, tag + "-souvenir-table.png");
            Capture(W(14.6f, 2.45f, 8.0f), W(16.0f, 2.2f, 9.45f), 60, tag + "-candy-cart.png");
            Capture(W(12.2f, 2.5f, 1.4f), W(12.4f, 2.2f, -1.5f), 65, tag + "-beach-corner.png");
            Capture(W(10.9f, 2.5f, 4.1f), W(9.4f, 2.2f, 7.5f), 70, tag + "-front-left.png");
            var approved = dressing.Find("Approved gift shop displays");
            if (approved) CaptureApprovedShop(approved, visual, tag);

            // ---------- XR simulator: the player's own eye in the shop ----------
            var player = lobby.Player;
            Check(lobby.IsVR && player != null, "Lobby runs in XR (simulated headset)");
            if (player == null) yield break;
            player.Place(W(8.8f, Floor, 4.1f), visual.rotation * Quaternion.Euler(0, 90, 0));
            yield return Wait(1.5f);
            var eye = player.ViewCamera;
            Check(eye && eye.enabled, "XR eye camera renders in the shop");
            if (eye)
            {
                var body = player.gameObject.GetComponent<CharacterController>();
                Log($"INFO shop local player scale {player.transform.lossyScale}; " +
                    $"eye above entry floor {eye.transform.position.y - W(8.8f, Floor, 4.1f).y:F2} m; " +
                    $"controller height {(body ? body.height * body.transform.lossyScale.y : 0):F2} m");
                Capture(eye.transform.position, eye.transform.position + eye.transform.forward, 90, tag + "-xr-eye-entrance.png");
            }
            player.Place(W(13.2f, Floor, 3.0f), visual.rotation * Quaternion.LookRotation(new Vector3(.45f, 0, 1f)));
            yield return Wait(1.5f);
            if (eye) Capture(eye.transform.position, eye.transform.position + eye.transform.forward, 90, tag + "-xr-eye-hero-wall.png");
            player.Place(W(13.0f, Floor, 2.6f), visual.rotation * Quaternion.LookRotation(new Vector3(1f, 0, -.8f)));
            yield return Wait(1.5f);
            if (eye) Capture(eye.transform.position, eye.transform.position + eye.transform.forward, 90, tag + "-xr-eye-back-right.png");
            if (approved && player.gameObject.GetComponent<IAvatarShowcase>() is { } showcase)
            {
                bool wasVisible = showcase.Showcasing;
                try
                {
                    showcase.Showcasing = true;
                    player.Place(W(10.65f, Floor, 8.35f), visual.rotation * Quaternion.LookRotation(new Vector3(.9f, 0, -.35f)));
                    yield return Wait(1.25f);
                    Capture(W(12.42f, 3.25f, 6.30f), W(9.85f, 3.02f, 7.76f), 66, tag + "-approved-player-scale.png");
                }
                finally { showcase.Showcasing = wasVisible; }
            }
        }

        // ---------- Q109: shelf items on the two back bays (baked StudioMesh) ----------
        [Serializable] sealed class StudioNames { public Finish[] materials; public int meshCount; }
        [Serializable] sealed class Finish { public string name; }
        struct Part { public Vector3 min, max; }

        static readonly HashSet<string> NotGoods = new()
        {
            "SS Honey wood", "SS Teal enamel", "SS Ivory trim", "SS Warm LED", "SS Cream", "SS Wallpaper stripes",
            "SS Floor planks", "SS Palm leaf", "SB Dark timber", "SS Mint glow"
        };

        static void ShelfItems(string layoutText)
        {
            var names = JsonUtility.FromJson<StudioNames>(layoutText);
            var data = Resources.Load<TextAsset>("MayhemMarina/Studio/StudioMesh");
            const float X0 = 15.9f, X1 = 16.62f, Y0 = 1.95f, Y1 = 3.05f;
            var shelves = new List<(float y, float x0, float x1, float z0, float z1)>();
            var parts = new List<Part>();
            using var input = new GZipStream(new MemoryStream(data.bytes), CompressionMode.Decompress);
            using var reader = new BinaryReader(input);
            for (int m = 0; m < names.meshCount; m++)
            {
                string name = names.materials[m].name;
                int v = reader.ReadInt32(), n = reader.ReadInt32();
                var p = new Vector3[v];
                for (int i = 0; i < v; i++)
                {
                    p[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    reader.ReadBytes(20);
                }
                var index = new int[n];
                for (int i = 0; i < n; i++) index[i] = reader.ReadInt32();
                bool goods = !NotGoods.Contains(name);
                if (name != "SS Honey wood" && !goods) continue;
                // Weld by position, so each modelled piece (jar, lid, candy) is one part.
                var weld = new Dictionary<Vector3Int, int>(); var parent = new List<int>(); var tris = new List<int[]>();
                int Root(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
                for (int t = 0; t + 2 < n; t += 3)
                {
                    Vector3 a = p[index[t]], b = p[index[t + 1]], c = p[index[t + 2]];
                    var lo = Vector3.Min(a, Vector3.Min(b, c)); var hi = Vector3.Max(a, Vector3.Max(b, c));
                    if (lo.x < X0 || hi.x > X1 || hi.y > Y1 || lo.y < (goods ? Y0 : Y0 - .1f)) continue;
                    if (!goods)
                    {
                        var normal = Vector3.Cross(b - a, c - a);
                        if (normal.magnitude > 4e-5f && normal.normalized.y > .95f) shelves.Add(((a.y + b.y + c.y) / 3, lo.x, hi.x, lo.z, hi.z));
                        continue;
                    }
                    var ids = new int[3];
                    for (int k = 0; k < 3; k++)
                    {
                        var q = p[index[t + k]];
                        var key = new Vector3Int(Mathf.RoundToInt(q.x * 10000), Mathf.RoundToInt(q.y * 10000), Mathf.RoundToInt(q.z * 10000));
                        if (!weld.TryGetValue(key, out ids[k])) { ids[k] = parent.Count; weld[key] = ids[k]; parent.Add(ids[k]); }
                    }
                    int r = Root(ids[0]); parent[Root(ids[1])] = r; parent[Root(ids[2])] = r;
                    tris.Add(new[] { index[t], index[t + 1], index[t + 2], ids[0] });
                }
                var groups = new Dictionary<int, Part>();
                foreach (var tri in tris)
                {
                    int r = Root(tri[3]);
                    var part = groups.TryGetValue(r, out var g) ? g : new Part { min = Vector3.positiveInfinity, max = Vector3.negativeInfinity };
                    for (int k = 0; k < 3; k++) { part.min = Vector3.Min(part.min, p[tri[k]]); part.max = Vector3.Max(part.max, p[tri[k]]); }
                    groups[r] = part;
                }
                // Big pieces are the bay frame, backer and sign, not goods.
                parts.AddRange(groups.Values.Where(g => Mathf.Max(g.max.x - g.min.x, g.max.y - g.min.y, g.max.z - g.min.z) <= .2f));
            }

            // Parts whose boxes touch belong to one item (a jar with its lid and candies).
            int count = parts.Count; var owner = Enumerable.Range(0, count).ToArray();
            int Find(int a) { while (owner[a] != a) a = owner[a] = owner[owner[a]]; return a; }
            var order = Enumerable.Range(0, count).OrderBy(i => parts[i].min.z).ToArray();
            const float e = .001f;
            for (int ii = 0; ii < count; ii++)
            {
                var a = parts[order[ii]];
                for (int jj = ii + 1; jj < count; jj++)
                {
                    var b = parts[order[jj]];
                    if (b.min.z > a.max.z + e) break;
                    if (b.min.x <= a.max.x + e && a.min.x <= b.max.x + e && b.min.y <= a.max.y + e && a.min.y <= b.max.y + e) owner[Find(order[ii])] = Find(order[jj]);
                }
            }
            var items = Enumerable.Range(0, count).GroupBy(Find).Select(g => new Part
            {
                min = g.Select(i => parts[i].min).Aggregate(Vector3.Min),
                max = g.Select(i => parts[i].max).Aggregate(Vector3.Max)
            }).ToList();
            bool Over((float y, float x0, float x1, float z0, float z1) s, Vector3 c) => c.x >= s.x0 - .002f && c.x <= s.x1 + .002f && c.z >= s.z0 - .002f && c.z <= s.z1 + .002f;
            // Shelf goods only: items standing over a shelf board, away from the corner palms (removed at runtime).
            items = items.Where(it =>
            {
                var c = (it.min + it.max) * .5f;
                return shelves.Any(s => Over(s, c)) && !(Mathf.Abs(c.x - 16.25f) < .35f && (Mathf.Abs(c.z + 1.3f) < .35f || Mathf.Abs(c.z - 9.5f) < .35f));
            }).ToList();
            Log($"INFO shelf analysis: {shelves.Count} shelf-top faces, {parts.Count} goods parts, {items.Count} items");

            foreach (var (bay, z0, z1) in new[] { ("Sweets bay (back right)", -1.7f, 1.85f), ("Souvenirs bay (back left)", 6.35f, 9.85f) })
            {
                var here = items.Where(it => { float cz = (it.min.z + it.max.z) * .5f; return cz >= z0 && cz <= z1; }).ToList();
                int resting = 0, floating = 0, sunk = 0, wall = 0; float worst = 0;
                var onShelf = new Dictionary<float, List<Part>>();
                foreach (var it in here)
                {
                    var c = (it.min + it.max) * .5f;
                    float shelf = shelves.Where(s => Over(s, c) && s.y <= it.min.y + .03f).Select(s => s.y).DefaultIfEmpty(Floor).Max();
                    // Stacked goods (a pile of gift boxes) rest on the item below them.
                    float stack = here.Where(o => !o.Equals(it) && o.max.y <= it.min.y + .03f && o.max.y > shelf && o.min.x <= c.x && c.x <= o.max.x && o.min.z <= c.z && c.z <= o.max.z)
                        .Select(o => o.max.y).DefaultIfEmpty(shelf).Max();
                    float gap = it.min.y - Mathf.Max(shelf, stack);
                    if (Mathf.Abs(gap) > Mathf.Abs(worst)) worst = gap;
                    if (gap > .02f) floating++; else if (gap < -.02f) sunk++; else resting++;
                    if (it.max.x > 16.585f) wall++;
                    if (stack <= shelf)
                    {
                        float key = Mathf.Round(shelf * 100) / 100;
                        if (!onShelf.TryGetValue(key, out var row)) onShelf[key] = row = new List<Part>();
                        row.Add(it);
                    }
                }
                var widths = here.Select(it => Mathf.Max(it.max.x - it.min.x, it.max.z - it.min.z)).OrderBy(w => w).ToArray();
                float median = widths.Length > 0 ? widths[widths.Length / 2] : 0;
                int merged = widths.Count(w => w > 1.8f * median);
                Check(here.Count >= 12 && floating == 0 && sunk == 0, $"{bay}: {here.Count} items, {resting} rest within 2 cm of a shelf or the item below, {floating} floating, {sunk} sunk (worst gap {worst * 100:F1} cm)");
                Check(merged == 0, $"{bay}: no overlapping items ({merged} item boxes wider than 1.8x the {median * 100:F1} cm median)");
                Check(wall == 0, $"{bay}: no item pokes into the back wall ({wall})");
                foreach (var row in onShelf.OrderBy(k => k.Key))
                {
                    var sorted = row.Value.OrderBy(it => it.min.z).ToList();
                    var gaps = sorted.Zip(sorted.Skip(1), (a, b) => b.min.z - a.max.z).ToArray();
                    float min = gaps.Length > 0 ? gaps.Min() : 0, max = gaps.Length > 0 ? gaps.Max() : 0;
                    Check(min >= -.002f, $"  {bay} shelf at {row.Key - Floor:F2} m: {sorted.Count} items, gaps {min * 100:F1}..{max * 100:F1} cm, no overlap");
                    Log($"INFO   spacing spread {(max - min) * 100:F1} cm ({(max - min <= .03f ? "even" : "uneven: mixed goods")})");
                }
            }
        }

        static void SkinSuits(Transform visual)
        {
            var track = visual.GetComponentInChildren<MarinaPodTrack>();
            Check(track && track.transform.childCount == 28, "Skin Suits has 28 interleaved pods");
            if (!track) return;
            var pods = track.transform.Cast<Transform>().ToArray();
            var figures = pods.SelectMany(p => p.GetComponentsInChildren<Transform>())
                .Where(t => t.name == "Display mannequin").ToArray();
            Check(figures.Length == 28, $"All 28 pods are occupied ({figures.Length} figures)");
            var sign = visual.GetComponentsInChildren<TextMesh>().SingleOrDefault(t => t.text == "SKIN SUITS");
            Check(sign && sign.GetComponent<MeshRenderer>().enabled, "Skin Suits lettering is rendered on the shop sign");

            float cap = pods.Max(p => Top(p, visual));
            var brass = visual.GetComponentsInChildren<MeshFilter>().FirstOrDefault(
                f => f.transform.parent == visual && f.name.EndsWith(" Brass", StringComparison.Ordinal));
            float canopy = 0;
            if (brass && brass.sharedMesh)
            {
                var vertices = brass.sharedMesh.vertices;
                var normals = brass.sharedMesh.normals;
                canopy = vertices.Where((p, i) => normals[i].y < -.9f &&
                    p.x > 12f && p.x < 14.7f && p.z > 8.8f && p.z < 9.1f && p.y > 3f && p.y < 3.3f)
                    .Select(p => p.y).DefaultIfEmpty(0).Min();
            }
            // Begin in the aisle, outside the new solid fascia, and test immediately above the canopy.
            bool FrontCovers(float x) => Hit(visual, new Vector3(x, canopy + .05f, 9.50f),
                Vector3.forward, .70f, out float depth) && depth >= 9.67f;
            bool fasciaHit = FrontCovers(13.35f);
            bool fasciaLeft = FrontCovers(11.15f);
            bool fasciaRight = FrontCovers(15.55f);
            Check(canopy > 0 && canopy - cap is >= .025f and <= .055f,
                $"Cover clears the pod rims by {(canopy - cap) * 100:F1} cm at the brass underside, with 2 cm of trim");
            Check(fasciaHit && fasciaLeft && fasciaRight,
                 $"The wall meets the canopy across the center and sides ({fasciaHit}/{fasciaLeft}/{fasciaRight})");

            float[] radii = pods.Select(p =>
            {
                float radius = 0;
                foreach (var part in p.GetComponentsInChildren<MeshFilter>())
                {
                    if (!part.sharedMesh) continue;
                    if (part.sharedMesh.isReadable)
                    {
                        foreach (var vertex in part.sharedMesh.vertices)
                        {
                            var local = p.InverseTransformPoint(part.transform.TransformPoint(vertex));
                            radius = Mathf.Max(radius, new Vector2(local.x, local.z).magnitude);
                        }
                    }
                    else
                    {
                        var b = part.sharedMesh.bounds;
                        for (int corner = 0; corner < 8; corner++)
                        {
                            var at = new Vector3((corner & 1) == 0 ? b.min.x : b.max.x,
                                (corner & 2) == 0 ? b.min.y : b.max.y, (corner & 4) == 0 ? b.min.z : b.max.z);
                            var local = p.InverseTransformPoint(part.transform.TransformPoint(at));
                            radius = Mathf.Max(radius, new Vector2(local.x, local.z).magnitude);
                        }
                    }
                }
                var baked = new Mesh();
                try
                {
                    foreach (var renderer in p.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        if (!renderer.enabled || !renderer.sharedMesh) continue;
                        renderer.BakeMesh(baked);
                        foreach (var vertex in baked.vertices)
                        {
                            var local = p.InverseTransformPoint(renderer.transform.TransformPoint(vertex));
                            radius = Mathf.Max(radius, new Vector2(local.x, local.z).magnitude);
                        }
                    }
                }
                finally { Object.Destroy(baked); }
                return radius * p.localScale.x;
            }).ToArray();
            float clearance = float.MaxValue;
            try
            {
                for (int sample = 0; sample <= 336; sample++)
                {
                    track.Place(sample * .25f);
                    for (int i = 0; i < pods.Length; i++)
                    {
                        int next = (i + 1) % pods.Length;
                        float separation = Vector3.Distance(pods[i].localPosition, pods[next].localPosition);
                        clearance = Mathf.Min(clearance, separation - radii[i] - radii[next]);
                    }
                }
            }
            finally { track.Place(Time.time); }
            Check(clearance > .015f, $"Pods clear their neighbors around the whole loop ({clearance * 100:F1} cm minimum)");
            Check(track.GetComponentsInChildren<Light>(true).Length == 42, "The display retains its 42-light allocation");
        }

        // ---------- Q110: new props ----------
        [Serializable] sealed class PropsLayout { public PropCount[] propTriangles; public int totalTriangles; public PropSolid[] solids; }
        [Serializable] sealed class PropCount { public string prop; public int triangles; }
        [Serializable] sealed class PropSolid { public string prop; public float[] p, size; }

        static void Props(Transform visual)
        {
            var json = Resources.Load<TextAsset>("MayhemMarina/Studio/GiftShopPropsLayout");
            var props = visual.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "Gift shop props");
            Check(json && props, "Q110 gift shop props loaded (one mesh, one material)");
            if (!json || !props) return;
            var layout = JsonUtility.FromJson<PropsLayout>(json.text);
            foreach (var p in layout.propTriangles) Check(p.triangles < 10000, $"  {p.prop}: {p.triangles} triangles (< 10000)");
            var renderer = props.GetComponent<MeshRenderer>();
            Log($"INFO placed props batch: {props.sharedMesh.GetIndexCount(0) / 3} triangles (layout says {layout.totalTriangles}), material {renderer.sharedMaterial.name}, emission {renderer.sharedMaterial.IsKeywordEnabled("_EMISSION")}");
            Check(props.sharedMesh.GetIndexCount(0) / 3 == layout.totalTriangles, "Props batch matches its layout");
            Check(!props.GetComponentInChildren<Light>(true), "Props add no real-time lights (lamps glow from the emission map)");
            foreach (var solid in layout.solids)
            {
                var top = new Vector3(solid.p[0], solid.p[1] + solid.size[1] * .5f + .6f, solid.p[2]);
                bool hit = Hit(visual, top, Vector3.down, 1.2f, out float y);
                Check(hit && Mathf.Abs(y - (solid.p[1] + solid.size[1] * .5f)) < .03f, $"  {solid.prop} blocks the player (collision top {y - Floor:F2} m)");
            }
            foreach (var light in visual.GetComponentsInChildren<Light>(true))
            {
                var p = visual.InverseTransformPoint(light.transform.position);
                if (p.x > 7.95f && p.x < 16.75f && p.z > -1.8f && p.z < 10.9f) Log($"INFO light {light.name} at {p}");
            }
        }

        // ---------- Walkways: a 0.9 m wide body reaches every display from the door ----------
        static void Walkway(Transform visual)
        {
            const float step = .1f, radius = .45f, x0 = 8.0f, x1 = 16.7f, z0 = -1.75f, z1 = 9.95f;
            int nx = Mathf.RoundToInt((x1 - x0) / step) + 1, nz = Mathf.RoundToInt((z1 - z0) / step) + 1;
            var free = new bool[nx, nz];
            float scale = visual.lossyScale.y;
            var hits = new Collider[16];
            for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                {
                    free[i, k] = Blockers(visual, x0 + i * step, z0 + k * step, radius * scale, hits) == 0;
                }
            var seen = new bool[nx, nz];
            (int, int) Cell(float x, float z) => (Mathf.RoundToInt((x - x0) / step), Mathf.RoundToInt((z - z0) / step));
            var start = Cell(8.6f, 4.1f);
            var queue = new Queue<(int, int)>();
            if (free[start.Item1, start.Item2]) { queue.Enqueue(start); seen[start.Item1, start.Item2] = true; }
            int reached = 0;
            while (queue.Count > 0)
            {
                var (i, k) = queue.Dequeue(); reached++;
                foreach (var (di, dk) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int a = i + di, b = k + dk;
                    if (a < 0 || b < 0 || a >= nx || b >= nz || seen[a, b] || !free[a, b]) continue;
                    seen[a, b] = true; queue.Enqueue((a, b));
                }
            }
            int open = 0; foreach (bool f in free) if (f) open++;
            Log($"INFO walkway grid {nx}x{nz} at {step * 100:F0} cm: {open} cells clear for a {radius * 2:F1} m body, {reached} reachable from the door");
            Check(free[start.Item1, start.Item2], "Door is clear for a 0.9 m wide body");
            if (visual.GetComponentsInChildren<Transform>().Any(t => t.name == "Approved gift shop displays"))
            {
                foreach (var (name, x, z) in new[]
                {
                    ("round display north", 12.25f, 5.62f), ("oval display front", 11.91f, 1.70f),
                    ("gummy bears", 10.65f, 8.35f), ("cherries, door-side of the original table", 10.35f, -.25f),
                    ("new wrapping desk", 14.44f, 5.11f), ("wave cabinet", 15.5f, 2.48f)
                })
                {
                    var (i, k) = Cell(x, z);
                    Check(seen[i, k], $"  Reach {name} ({x:F2}, {z:F2}) with 0.9 m clearance");
                }
            }
            foreach (var (what, x, z) in new[]
            {
                ("checkout counter front", 14.4f, 4.1f), ("hero suit opening", 13.35f, 8.3f), ("sweets bay front", 15.75f, 0.1f),
                ("souvenirs bay front", 15.75f, 8.1f), ("souvenir table", 12.6f, 7.05f), ("candy cart", 15.3f, 9.3f),
                ("plush stand", 11.25f, 0.95f), ("postcard spinner", 10.3f, 2.2f), ("sunglasses spinner", 10.5f, 6.05f),
                ("beach bin and lifebuoy", 12.65f, -0.65f), ("hat shelf", 14.4f, -0.8f), ("south table", 11.2f, 2.0f), ("north table", 11.2f, 6.4f)
            })
            {
                var (i, k) = Cell(x, z);
                Check(seen[i, k], $"  Reach {what} ({x:F2}, {z:F2}) with 0.9 m clearance");
                if (seen[i, k]) continue;
                // Name what closes the pocket: blockers at the target and on a ring around it.
                var names = new HashSet<string>();
                for (int a = 0; a < 16; a++)
                {
                    float ang = a * Mathf.PI / 8, rx = a == 0 ? 0 : .3f;
                    int n = Blockers(visual, x + Mathf.Cos(ang) * rx, z + Mathf.Sin(ang) * rx, radius * scale, hits);
                    for (int h = 0; h < n; h++) names.Add($"{hits[h].name} ({hits[h].GetType().Name})");
                }
                foreach (var name in names) Log($"INFO     blocked near there by {name}");
                // Map of the 3 m around the target: # blocked, . clear but cut off, o reached, X target. Rows run +z first.
                for (int b = k + 15; b >= k - 15; b--)
                {
                    var row = new System.Text.StringBuilder($"INFO     z {z0 + b * step,5:F2} ");
                    for (int a = i - 15; a <= i + 15; a++)
                        row.Append(a < 0 || b < 0 || a >= nx || b >= nz ? ' ' : a == i && b == k ? 'X' : !free[a, b] ? '#' : seen[a, b] ? 'o' : '.');
                    Log(row.ToString());
                }
                Log($"INFO     columns x {x0 + (i - 15) * step:F2} to {x0 + (i + 15) * step:F2}");
                // Where the nearest blocked cells touch: push-out direction from the blocking collider.
                for (int a = 0; a < 8; a++)
                {
                    float ang = a * Mathf.PI / 4, px = x + Mathf.Cos(ang) * .3f, pz = z + Mathf.Sin(ang) * .3f;
                    int n = Blockers(visual, px, pz, radius * scale, hits);
                    if (n == 0) continue;
                    var capsule = new GameObject("Walkway probe").AddComponent<CapsuleCollider>();
                    capsule.radius = radius * scale; capsule.height = (1.4f - .75f) * scale + 2 * radius * scale;
                    capsule.transform.SetPositionAndRotation(visual.TransformPoint(new Vector3(px, Floor + (.75f + 1.4f) * .5f, pz)), visual.rotation);
                    for (int h = 0; h < n; h++)
                        if (Physics.ComputePenetration(capsule, capsule.transform.position, capsule.transform.rotation,
                            hits[h], hits[h].transform.position, hits[h].transform.rotation, out var dir, out float depth))
                        {
                            var d = visual.InverseTransformDirection(dir);
                            Log($"INFO     probe ({px:F2}, {pz:F2}) pushed {depth / scale * 100:F0} cm toward ({d.x:F2}, {d.y:F2}, {d.z:F2}) by {hits[h].name}");
                        }
                    Object.DestroyImmediate(capsule.gameObject);
                }
            }
        }

        // The body is a capsule from just above step height to head height, so floor lips and the sand under
        // the floor do not count; furniture, walls and props do. Moving things (rigidbodies, characters) are ignored.
        static int Blockers(Transform visual, float x, float z, float radius, Collider[] hits)
        {
            var a = visual.TransformPoint(new Vector3(x, Floor + .3f + .45f, z));
            var b = visual.TransformPoint(new Vector3(x, Floor + 1.4f, z));
            int n = Physics.OverlapCapsuleNonAlloc(a, b, radius, hits, ~0, QueryTriggerInteraction.Ignore), kept = 0;
            for (int h = 0; h < n; h++)
                if (!hits[h].attachedRigidbody && !hits[h].GetComponentInParent<CharacterController>()) hits[kept++] = hits[h];
            return kept;
        }

        static float Top(Transform root, Transform visual)
        {
            var renderers = root.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
            if (renderers.Length == 0) return 0;
            var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
            return visual.InverseTransformPoint(b.max).y;
        }

        static bool Hit(Transform visual, Vector3 local, Vector3 dir, float distance, out float value)
        {
            bool hit = Physics.Raycast(visual.TransformPoint(local), visual.TransformDirection(dir), out var info, distance * visual.lossyScale.y, ~0, QueryTriggerInteraction.Ignore);
            var p = hit ? visual.InverseTransformPoint(info.point) : Vector3.zero;
            value = dir.y != 0 ? p.y : dir.z != 0 ? p.z : p.x;
            return hit;
        }

        static void CaptureApprovedShop(Transform approved, Transform visual, string tag)
        {
            string[] expected = { "XL Cherry", "XL Mango and Raspberry Gummy Bears", "XL Sour Worm",
                "XL Sea Salt Toffee", "XL Ribbon Lollipop", "Round 360 Candy Display", "Oval 360 Showcase",
                "Wave Wall Merchandise Cabinet", "Salt Bar Merchandise Table", "Seaside Wrapping Desk",
                "Coastal Clothes Rail" };
            Check(approved.childCount == expected.Length && expected.All(name => approved.Find(name)),
                "All 11 approved Blender display assets load at their own mounts");
            var filters = approved.GetComponentsInChildren<MeshFilter>();
            long triangles = filters.Where(f => f.sharedMesh).Sum(f => f.sharedMesh.GetIndexCount(0) / 3);
            Check(filters.Length is >= 11 and <= 14 && triangles is >= 85000 and <= 145000,
                $"Approved shop contents stay within checked renderer and triangle budgets ({filters.Length} renderers, {triangles:N0} triangles)");
            var worlds = approved.GetComponentsInChildren<MeshRenderer>();
            var coat = worlds.Where(r => r.sharedMaterial).Select(r => r.sharedMaterial).Distinct().ToArray();
            Check(coat.Length is >= 1 and <= 2 && coat.All(m => m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap")),
                "Approved finishes use at most two shared textured materials");
            Log($"INFO approved finishes color space {QualitySettings.activeColorSpace}; renderers {worlds.Length}");
            foreach (var material in coat)
                Log($"INFO approved finish {material.name}, shader {material.shader.name}, base texture {material.GetTexture("_BaseMap")?.name}, smoothness {material.GetFloat("_Smoothness"):F2}");
            // Revised review targets in local room meters. Keep this independent of the loaded layout.
            var expectedSizes = new[]
            {
                new Vector3(1.005f, 1.964f, 1.842f),
                new Vector3(1.004f, 1.835f, 2.223f),
                new Vector3(0.396f, 0.884f, 2.274f),
                new Vector3(0.537f, 0.476f, 1.983f),
                new Vector3(0.536f, 2.065f, 1.087f),
                new Vector3(1.299f, 1.018f, 1.299f),
                new Vector3(0.881f, 0.839f, 1.697f),
                new Vector3(0.289f, 1.275f, 1.102f),
                new Vector3(0.768f, 0.746f, 0.768f),
                new Vector3(0.442f, 0.750f, 1.157f),
                new Vector3(0.357f, 1.231f, 1.138f),
            };
            for (int i = 0; i < expected.Length; i++)
            {
                var mount = approved.Find(expected[i]);
                var parts = mount ? mount.GetComponentsInChildren<MeshFilter>() : Array.Empty<MeshFilter>();
                if (parts.Length == 0) { Check(false, $"Scale measurement has no mesh for {expected[i]}"); continue; }
                var bounds = parts[0].sharedMesh.bounds;
                foreach (var part in parts) bounds.Encapsulate(part.sharedMesh.bounds);
                var measured = Vector3.Scale(bounds.size, mount.lossyScale);
                var roomMeters = Vector3.Scale(expectedSizes[i], visual.lossyScale);
                Check((measured - roomMeters).sqrMagnitude < .03f * .03f,
                    $"{expected[i]} rendered bounds {measured:F3} m match revised player-scale dimensions {roomMeters:F3} m");
                float anchor = expected[i] switch { "XL Sour Worm" => 4.10f, "XL Sea Salt Toffee" => 4.03f, _ => Floor };
                float bottom = visual.InverseTransformPoint(mount.TransformPoint(Vector3.up * bounds.min.y)).y;
                Check(Mathf.Abs(bottom - anchor) < .025f,
                    $"{expected[i]} keeps its floor or shelf contact at {bottom:F3} local m");
            }
            var props = approved.Cast<Transform>().Select(mount =>
            {
                var bounds = new Bounds();
                bool first = true;
                foreach (var renderer in mount.GetComponentsInChildren<MeshRenderer>())
                {
                    if (first) bounds = renderer.bounds;
                    else bounds.Encapsulate(renderer.bounds);
                    first = false;
                }
                return (mount.name, bounds);
            }).ToArray();
            for (int i = 0; i < props.Length; i++)
                for (int j = i + 1; j < props.Length; j++)
                    if (props[i].bounds.Intersects(props[j].bounds))
                        Check(false, $"Shop displays overlap: {props[i].name} and {props[j].name}");
            Check(props.Length == expected.Length && !props.SelectMany((prop, i) =>
                props.Skip(i + 1).Select(other => prop.bounds.Intersects(other.bounds))).Any(overlap => overlap),
                "All 11 approved displays have separate rendered bounds");
            var lollipop = props.Single(prop => prop.name == "XL Ribbon Lollipop").bounds;
            float candyEdge = visual.InverseTransformPoint(lollipop.max).z;
            Check(candyEdge < 8.80f, $"Lollipop clears the Skin Suits canopy (candy ends at {candyEdge:F2} m, cover begins at 8.86 m)");

            Vector3 W(float x,float y,float z) => visual.TransformPoint(new Vector3(x,y,z));
            Capture(W(15.90f, 3.65f, 4.15f), W(9.15f, 2.6f, 4.10f), 76, tag + "-approved-reverse.png");
            Capture(W(11.76f, 2.97f, 6.43f), W(9.12f, 3.13f, 7.85f), 64, tag + "-approved-gummy-bears.png");
            Capture(W(11.16f, 3.22f, 3.56f), W(9.14f, 3.45f, .42f), 63, tag + "-approved-cherry.png");
            Capture(W(12.14f, 3.24f, 5.85f), W(12.92f, 2.80f, 2.35f), 68, tag + "-approved-round-and-oval.png");
            Capture(W(13.44f, 3.18f, 5.18f), W(12.42f, 3.70f, -.94f), 66, tag + "-approved-worm-and-rail.png");
            Capture(W(13.12f, 3.10f, 6.66f), W(16.02f, 3.82f, 8.14f), 62, tag + "-approved-toffee-and-desk.png");
            Capture(W(14.0f, 3.41f, 1.94f), W(16.24f, 2.79f, 2.41f), 58, tag + "-approved-wave-cabinet.png");
            Capture(W(11.0f, 3.20f, 6.18f), W(11.62f, 3.49f, 7.78f), 62, tag + "-approved-lollipop.png");
        }

        static void Capture(Vector3 eye, Vector3 target, float fov, string file, int w = 1440, int h = 900)
        {
            var go = new GameObject("Gift shop review camera"); var camera = go.AddComponent<Camera>();
            camera.enabled = false; camera.clearFlags = CameraClearFlags.Skybox; camera.fieldOfView = fov;
            camera.nearClipPlane = .03f; camera.farClipPlane = 900; camera.allowHDR = true;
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
