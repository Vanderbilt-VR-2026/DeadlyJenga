using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.World.Maps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Lobby props pass (Q44-Q48, Q55, Q56): builds the real Marina lobby in Play Mode and checks that
    // pots and bushes are gone, the moved palms, surfboards and clothing rack are at their new spots,
    // the floating practice tower is gone and no rock renders with a missing or white material.
    [InitializeOnLoad]
    public static class MarinaLobbyPropsChecks
    {
        const string Key = "MarinaLobbyPropsChecks";
        static string Output => Path.GetFullPath("Logs/Validation/LobbyProps");
        static bool failed;

        // Studio batch sizes (triangles) once the four potted palms are left out.
        static readonly (string name, int triangles)[] StudioAfterPots =
            { ("SS Coral", 36380), ("SS Ivory trim", 11064), ("SS Dark wood", 8684) };

        static MarinaLobbyPropsChecks() => EditorApplication.playModeStateChanged += State;

        [MenuItem("Tools/Deadly Jenga/Lobby/Check lobby props (Q44-Q56)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "report.txt"),
                "Lobby props Q44-Q56: real Lobby.unity Play Mode, desktop only. No headset or network claim.\n");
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
                failed = false;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("Lobby props check");
                Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                failed |= SessionState.GetBool(Key + "Failed", false);
                if (SessionState.GetBool(Key + "Legacy", false)) SessionState.SetBool(IslandLobby.LegacyLobbyPreference, true);
                else SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
                int exitCode = failed ? 2 : 0;
                Log("COMPLETE " + (failed ? "FAIL" : "PASS"));
                if (SessionState.GetString("DJWarm.id", "") != "")
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
                }
                else if (Application.isBatchMode) EditorApplication.Exit(exitCode);
            }
        }

        static void OnLog(string message, string stack, LogType kind)
        {
            if (kind is LogType.Error or LogType.Exception or LogType.Assert)
            {
                failed = true;
                SessionState.SetBool(Key + "Failed", true);
                Log("ERROR " + message + "\n" + stack);
            }
        }

        static void Log(string message)
        {
            File.AppendAllText(Path.Combine(Output, "report.txt"), message + "\n");
            Debug.Log(message);
        }

        static void Check(bool pass, string description)
        {
            Log((pass ? "PASS " : "FAIL ") + description);
            if (!pass) { failed = true; SessionState.SetBool(Key + "Failed", true); }
        }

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
            SessionState.SetBool(Key + "Failed", failed);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        static IEnumerator Checks()
        {
            Application.runInBackground = true;
            AudioListener.volume = 0;
            float deadline = Time.realtimeSinceStartup + 60;
            IslandLobby lobby;
            while (!(lobby = Object.FindFirstObjectByType<IslandLobby>()) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!lobby) throw new InvalidOperationException("Lobby did not load");
            yield return Wait(4);
            var marina = lobby.GetComponent<MayhemMarina>();
            Check(marina && marina.Built, "Marina built");
            if (!marina) yield break;
            Check(marina.BlenderArt, "Blender art active (sculpted shore and studio shop)");
            lobby.SetMenu(false);
            if (Services.Session?.SurvivorBots != null)
            {
                Services.Session.SurvivorBots.AutoFill = false;
                Services.Session.SurvivorBots.Running = false;
                Services.Session.SurvivorBots.Clear();
            }
            foreach (var r in lobby.Player.gameObject.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            Physics.SyncTransforms();
            var root = lobby.transform;
            Vector3 Local(Vector3 world) => root.InverseTransformPoint(world);
            Vector3 World(Vector3 local) => root.TransformPoint(local);
            const int Solid = ~(1 << Layers.Survivor);

            // Q47/Q48: palm leaves are the only leaf geometry left near the lobby. Bushes and potted
            // plants sat low (sand, decks, pot tops); every palm crown is well above 2.9 m. Since Q59 some
            // crowns droop, so the free-swinging tips of palm fronds (breeze weight in UV3) may hang lower.
            int lowLeaves = 0, leafVertices = 0, droopingTips = 0;
            var sway = new System.Collections.Generic.List<Vector2>();
            var lowSpots = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var filter in marina.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.name.StartsWith("Marina") || !filter.name.EndsWith("Leaf") && !filter.name.EndsWith("LeafLight")) continue;
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable) { Check(false, "Leaf batch readable: " + filter.name); continue; }
                mesh.GetUVs(3, sway);
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var p = Local(filter.transform.TransformPoint(vertices[i]));
                    if (new Vector2(p.x, p.z).magnitude > 40) continue;
                    leafVertices++;
                    if (p.y < 2.9f && i < sway.Count && sway[i].x > .3f) { droopingTips++; continue; }
                    if (p.y < 2.9f)
                    {
                        lowLeaves++;
                        string spot = $"{filter.name} near ({Mathf.Round(p.x)}, {Mathf.Round(p.y * 2) / 2}, {Mathf.Round(p.z)})";
                        lowSpots[spot] = lowSpots.TryGetValue(spot, out int seen) ? seen + 1 : 1;
                    }
                }
            }
            Log($"INFO {droopingTips} drooping palm-frond tip vertices hang below 2.9 m (allowed)");
            foreach (var spot in lowSpots.OrderByDescending(x => x.Value).Take(8)) Log($"INFO low leaf vertices: {spot.Value} {spot.Key}");
            Check(leafVertices > 0 && lowLeaves == 0, $"No bushes or potted plants: {lowLeaves} of {leafVertices} lobby leaf vertices sit below 2.9 m");
            var shop = marina.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Seaside Souvenirs (studio)");
            Check(shop, "Studio gift shop present");
            if (shop)
            {
                Check(!shop.Find("SS Palm leaf"), "Studio shop has no potted palm crowns");
                foreach (var (name, triangles) in StudioAfterPots)
                {
                    var part = shop.Find(name);
                    int count = part ? (int)part.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3 : -1;
                    Check(count == triangles, $"Studio {name} without pots, trunks and rims: {count} triangles (expected {triangles})");
                }
            }

            // Q44: both palms stand on sand, outside the stone ledge.
            foreach (var (label, spot) in new[] { ("south of west ramp", MayhemMarina.WestRampSouthPalm), ("north of west ramp", MayhemMarina.WestRampNorthPalm) })
            {
                var foot = MayhemMarina.PalmFoot(spot);
                float ledge = Mathf.Pow(foot.x / 24f, 2) + Mathf.Pow((foot.z - 4) / 21f, 2);
                // Rays on a ring around the trunk (the trunk has its own collision); the lowest hit is the ground.
                float ground = float.NaN;
                for (int k = 0; k < 8; k++)
                {
                    var ring = foot + Quaternion.Euler(0, k * 45, 0) * new Vector3(0, 8, .6f);
                    if (Physics.Raycast(World(ring), Vector3.down, out var hit, 12, Solid, QueryTriggerInteraction.Ignore)
                        && !(Local(hit.point).y >= ground)) ground = Local(hit.point).y;
                }
                Check(ledge > 1 && foot.y < 1 && Mathf.Abs(ground - foot.y) < .4f,
                    $"Palm {label} on sand: foot={foot}; ledge ellipse={ledge:F3} (>1 is outside the stone); ground={ground:F2}");
            }

            // Q45: the three surfboards moved, with their collision, to the shop's north end.
            var boards = marina.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("SB Surfboard")).ToArray();
            Check(boards.Length == 3 && boards.All(b => (b.transform.localPosition - MayhemMarina.BeachGearShift).sqrMagnitude < .0001f
                && Local(b.bounds.center).z > 8.9f && Local(b.bounds.center).z < 10.8f),
                "Surfboards at the north end of the storefront: " + string.Join(", ", boards.Select(b => Local(b.bounds.center).ToString("F2"))));
            Check(Physics.Raycast(World(new Vector3(6.6f, 3.01f, 9.75f)), root.right, 1.1f, Solid, QueryTriggerInteraction.Ignore),
                "Surfboard collision moved with the boards");
            // Q104 (after Q46): the clothing rack is back at its original spot by the style stage and the
            // south window (the Q46 move took it to the north end with the surfboards).
            var rackTurn = Quaternion.Euler(0, 90, 0) * Quaternion.Euler(0, -38, 0);
            var rackOriginal = new Vector3(MayhemMarina.Wardrobe.x, MayhemMarina.CinemaFloor, MayhemMarina.Wardrobe.z) + Quaternion.Euler(0, 90, 0) * new Vector3(2.35f, 0, 1.15f);
            var rackNorth = rackOriginal + MayhemMarina.BeachGearShift;
            bool Post(Vector3 anchor) => new[] { -.75f, .75f }.All(x =>
                Physics.CheckSphere(World(anchor + rackTurn * new Vector3(x, 1.2f, 0)), .1f, Solid, QueryTriggerInteraction.Ignore));
            Check((MayhemMarina.RackCenter - rackOriginal).sqrMagnitude < 1e-6f, $"Rack centre {MayhemMarina.RackCenter} is the original (pre-Q46, 543c815d3) spot {rackOriginal}");
            Check(Post(rackOriginal), $"Clothing rack posts stand at the original spot by the style stage: {rackOriginal}");
            Check(!Post(rackNorth), $"No rack posts left at the north end of the storefront: {rackNorth}");
            var rackArt = marina.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Hanging display avatar")
                .Select(t => Local(t.position)).Where(p => Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(rackOriginal.x, 0, rackOriginal.z)) < 1.2f).ToArray();
            Check(rackArt.Length >= 4, $"Rack hanging outfits drawn at the original spot ({rackArt.Length} within 1.2 m)");

            // Q106: the cyan "Customize Character" tag is bigger and lower, just above a player on the wardrobe spot.
            var tag = marina.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Wardrobe hologram");
            Check(tag, "Wardrobe name tag present");
            if (tag)
            {
                var label = tag.GetComponentInChildren<UnityEngine.UI.Text>(true);
                var top = Local(tag.position);
                float above = top.y - MayhemMarina.Wardrobe.y;
                float letters = label ? label.fontSize * tag.lossyScale.y / root.lossyScale.y : 0;
                Check(above > 1.0f && above < 1.6f, $"Name tag floats {above:F2} m above the wardrobe spot (was 2.35 m; player 0.85 m)");
                Check(letters >= .12f, $"Name tag letters are {letters * 100:F1} cm tall (was 8.3 cm), readable from a few metres");
                Check(Vector2.Distance(new Vector2(top.x, top.z), new Vector2(MayhemMarina.Wardrobe.x, MayhemMarina.Wardrobe.z)) < .2f, "Name tag sits over the wardrobe spot");
                var mirror = lobby.GetComponentsInChildren<Canvas>(true).FirstOrDefault(c => c.name == "Marina live wardrobe mirror");
                var tagCanvas = tag.GetComponent<Canvas>();
                Check(tagCanvas && (!mirror || tagCanvas.sortingOrder > mirror.sortingOrder),
                    $"Name tag draws over the live mirror behind it (order {(tagCanvas ? tagCanvas.sortingOrder : 0)} vs {(mirror ? mirror.sortingOrder : 0)})");
                Log($"INFO name tag '{(label ? label.text : "")}' at {top}, scale {tag.lossyScale.y:F4}");
                var facing = tag.rotation * Vector3.back;
                Capture(root, Local(tag.position + facing * 3.5f) + new Vector3(0, -1.3f + .8f, 0), top + Vector3.down * .3f, 60, "q106-name-tag-from-3.5m.png");
            }

            // Q55: no floating practice tower out from the gift shop.
            Check(!lobby.GetComponentInChildren<MarinaPracticePool>(true) && !Object.FindObjectsByType<MarinaPracticeBlock>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(),
                "No practice block tower or blocks in the lobby");
            Check(lobby.GetComponentsInChildren<LobbyMilkshake>(true).All(m => !m.gameObject.activeInHierarchy), "Old lobby milkshake stays hidden");
            var water = Physics.OverlapSphere(World(new Vector3(17, 1.2f, -8)), 3, Solid, QueryTriggerInteraction.Ignore).Where(c => c.attachedRigidbody).ToArray();
            Check(water.Length == 0, "No loose bodies where the tower floated: " + string.Join(", ", water.Select(c => c.name)));

            // Q56: rock chunks keep the rock finish; nothing renders with a missing or default material.
            var renderers = marina.GetComponentsInChildren<Renderer>(true);
            var chunk = renderers.FirstOrDefault(r => r.name.StartsWith("Marina") && r.name.EndsWith("RockChunk"));
            var chunkMap = chunk && chunk.sharedMaterial ? chunk.sharedMaterial.GetTexture("_BaseMap") : null;
            Check(chunk && chunkMap, $"Rock chunks use the coastal rock texture: {(chunk ? chunk.name : "missing")} map={(chunkMap ? chunkMap.name : "none")}");
            var broken = renderers.Where(r => r.sharedMaterials.Any(m => !m || !m.shader || m.shader.name == "Hidden/InternalErrorShader" || m.name.StartsWith("Default-Material"))).Select(r => r.name).ToArray();
            Check(broken.Length == 0, "Every Marina renderer has a real material: " + string.Join(", ", broken.Take(10)));
            var whiteRock = renderers.Where(r => r.name.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0 && r.sharedMaterial
                && r.sharedMaterial.HasProperty("_BaseColor") && !r.sharedMaterial.GetTexture("_BaseMap")
                && r.sharedMaterial.GetColor("_BaseColor").grayscale > .85f).Select(r => r.name).ToArray();
            Check(whiteRock.Length == 0, "No rock renderer is plain white: " + string.Join(", ", whiteRock));

            yield return Wait(1);
            Capture(root, new Vector3(1.6f, 3.6f, 2.6f), new Vector3(7.6f, 2.9f, 6.2f), 72, "lobby-props-storefront.png");
            Capture(root, new Vector3(3.2f, 3.3f, 6.2f), new Vector3(7.4f, 2.6f, 9.9f), 66, "lobby-props-north-corner.png");
            Capture(root, rackOriginal + new Vector3(-3.6f, 1.6f, 2.6f), rackOriginal + Vector3.up * 1.2f, 64, "q104-rack-original-spot.png");
            Capture(root, new Vector3(-17.5f, 4.6f, 8.8f), new Vector3(-24.3f, 2.4f, 8.9f), 72, "lobby-props-west-ramp-palms.png");
            Capture(root, new Vector3(9.5f, 4.2f, -2.5f), new Vector3(17, .6f, -8), 66, "lobby-props-shop-water.png");
            Capture(root, new Vector3(-12.5f, 3.1f, -10.5f), MayhemMarina.PlazaCenter + new Vector3(0, 1.6f, 2), 72, "lobby-props-plaza.png");
            Capture(root, new Vector3(-15, 3.4f, -1.5f), new Vector3(-15, 1.3f, 3.5f), 72, "lobby-props-garden-lounge.png");
            Capture(root, new Vector3(-29, 20, -37), new Vector3(0, 2.6f, 3), 61, "lobby-props-overview.png");
        }

        static void Capture(Transform root, Vector3 eyeLocal, Vector3 targetLocal, float fov, string filename)
        {
            var eye = root.TransformPoint(eyeLocal);
            var target = root.TransformPoint(targetLocal);
            var go = new GameObject("Lobby props camera");
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.fieldOfView = fov;
            camera.nearClipPlane = .08f;
            camera.farClipPlane = 700;
            camera.allowHDR = true;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            var urp = camera.GetUniversalAdditionalCameraData();
            urp.renderPostProcessing = true;
            urp.allowXRRendering = false;
            var texture = new RenderTexture(1600, 900, 24);
            camera.targetTexture = texture;
            var old = RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active = texture;
                var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                image.Apply();
                var path = Path.Combine(Output, filename);
                File.WriteAllBytes(path, image.EncodeToPNG());
                Object.Destroy(image);
                Log($"CAPTURE FILE {path}");
            }
            finally
            {
                RenderTexture.active = old;
                texture.Release();
                Object.Destroy(texture);
                Object.Destroy(go);
            }
        }
    }
}
