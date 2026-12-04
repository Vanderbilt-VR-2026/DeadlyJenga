using System;
using System.IO;
using System.Linq;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype.Editor
{
    // Q72-Q76 checks for Sphinx Junction's far desert: horizon floor, painted strips, prop distance,
    // skybox import and wrap, slow sinking in the sand, and the sand detail layer.
    // Runs Game.unity in Demo on the map, writes Logs/Validation/SphinxJunctionHorizon.txt and stills
    // under Logs/Captures/SphinxJunctionHorizon, then exits (2 on any FAIL).
    public static class SphinxJunctionHorizonChecks
    {
        const string Key = "SphinxJunctionHorizonChecks";
        const string Folder = "Logs/Captures/SphinxJunctionHorizon";
        // The island maps paint their farthest coast at up to 552 m (CandyCatwalksCoast waterpark arc).
        const float IslandHorizon = 552, StripMinimum = 380, PropMinimum = 150;
        static SphinxJunctionMap map;
        static Rigidbody debris;
        static int phase;
        static float began, sinkStartY, sunkBefore;
        static double deadline;
        static bool failed;

        public static void Run()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(ProjectPath.Report("SphinxJunctionHorizon.txt"), "Game.unity / Demo / Sphinx Junction far desert\n");
            SessionState.SetBool(Key, true);
            SessionState.SetInt(Key + "Exit", 2);
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void SelectMap()
        {
            if (!SessionState.GetBool(Key, false)) return;
            MatchChoices.MapId = "mode-sphinx-junction"; MatchChoices.ModeId = "demo";
            MatchChoices.HandCount = 0; MatchChoices.BotTarget = 0;
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    phase = 0; failed = false; deadline = EditorApplication.timeSinceStartup + 240;
                    EditorApplication.update += Tick;
                }
                if (state == PlayModeStateChange.EnteredEditMode)
                {
                    EditorApplication.update -= Tick;
                    SessionState.EraseBool(Key);
                    int code = SessionState.GetInt(Key + "Exit", 2);
                    if (SessionState.GetString("DJWarm.id", "") != "")
                    {
                        Directory.CreateDirectory("Logs/Warm"); File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                    }
                    else EditorApplication.delayCall += () => EditorApplication.Exit(code);
                }
            };
        }

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Horizon check timed out at phase " + phase);
                if (phase == 0)
                {
                    map = Services.World as SphinxJunctionMap;
                    if (!map || map.Blocks.Count == 0 || !Services.Session?.Player?.ViewCamera || !map.transform.Find("Far desert and horizon strips")) return;
                    began = Time.time; phase = 1; return;
                }
                float elapsed = Time.time - began;
                if (phase == 1 && elapsed > 3)
                {
                    StaticChecks();
                    Services.Session.Player.Place(map.SafeSpawnPoint(), Quaternion.identity);
                    Shot("Sky-open-desert", new(20, 4, -20), new(96, 10, -109), 60);
                    Shot("C8-horizon", new(-1, 3.46f, -22.9f), new(-65, 7, -75), 65);
                    Shot("B1-overview-intact", new(.9066f, 49.177f, -116), new(.9066f, 9.772f, 3), 33.398f);
                    Shot("Horizon-high-ring", new(0, 40, -60), new(0, 8, -400), 70);
                    Shot("Sand-closeup", new(14, 1.0f, -36), new(17, -.74f, -33), 60);
                    DropDebris();
                    began = Time.time; phase = 2; return;
                }
                if (phase == 2 && elapsed > 2.5f)
                {
                    Check(debris.gameObject.activeSelf && map.IsSinkingInSand(debris), "Debris dropped on open sand is caught and sinking: " + debris.name);
                    Check(debris.position.y + 4 > map.SandHeight, "Caught debris stays near the surface instead of falling through");
                    sinkStartY = debris.position.y;
                    Shot("Sand-sinking", map.transform.InverseTransformPoint(debris.position) + new Vector3(-5, 2.2f, -5), map.transform.InverseTransformPoint(debris.position), 55);
                    began = Time.time; phase = 3; return;
                }
                if (phase == 3 && elapsed > 2)
                {
                    float rate = (sinkStartY - debris.position.y) / elapsed;
                    Log($"Sink rate {rate:F2} m/s");
                    Check(debris.gameObject.activeSelf && rate > .1f && rate < 1f, "Debris sinks slowly (0.1-1 m/s) into the sand");
                    began = Time.time; phase = 4; return;
                }
                if (phase == 4 && (!debris.gameObject.activeSelf || elapsed > 30))
                {
                    Check(!debris.gameObject.activeSelf && map.SunkInSand > sunkBefore, "Sunk debris disappears under the sand and is counted");
                    Finish();
                }
            }
            catch (Exception e)
            {
                Check(false, "Exception: " + e.Message);
                Debug.LogException(e);
                Finish();
            }
        }

        static void StaticChecks()
        {
            var root = map.transform;
            float Radius(Vector3 world) { var p = root.InverseTransformPoint(world); return new Vector2(p.x, p.z).magnitude; }
            (float min, float max) Span(string path)
            {
                var part = root.Find(path);
                var mesh = part ? part.GetComponent<MeshFilter>()?.sharedMesh : null;
                if (!mesh) return (0, 0);
                var radii = mesh.vertices.Select(v => Radius(part.TransformPoint(v))).ToArray();
                return (radii.Min(), radii.Max());
            }

            var floor = Span("Far desert and horizon strips/Open desert to the horizon");
            Log($"Far sand reaches {floor.max:F0} m");
            Check(floor.max >= IslandHorizon, $"Q72 sand floor reaches the island maps' horizon radius ({IslandHorizon} m)");
            var strips = Span("Far desert and horizon strips/Painted desert horizon strips");
            var stripRenderer = root.Find("Far desert and horizon strips/Painted desert horizon strips")?.GetComponent<MeshRenderer>();
            Log($"Strips span {strips.min:F0}-{strips.max:F0} m");
            Check(stripRenderer && stripRenderer.sharedMaterial.GetTexture("_StripTex") && strips.min >= StripMinimum,
                $"Q72 painted horizon strips exist beyond {StripMinimum} m with their atlas");
            Check(stripRenderer && !ShaderUtil.ShaderHasError(stripRenderer.sharedMaterial.shader), "Q72 horizon shader compiles");
            var props = Span("Canyon outcrops and desert pyramids");
            Log($"Props span {props.min:F0}-{props.max:F0} m (play radius {map.Radius:F0} m)");
            Check(props.min >= PropMinimum && props.min - map.Radius >= 100 && props.max < strips.min,
                $"Q73 canyon and pyramid props sit beyond {PropMinimum} m and inside the strips");

            var sky = RenderSettings.skybox;
            var panorama = sky ? sky.GetTexture("_MainTex") as Texture2D : null;
            Check(panorama && panorama.width == 4096 && panorama.height == 2048 && panorama.wrapModeU == TextureWrapMode.Repeat &&
                panorama.filterMode == FilterMode.Trilinear && panorama.mipmapCount > 1 && !ShaderUtil.ShaderHasError(sky.shader),
                "Q74 skybox is a 2:1 4096 x 2048 panorama, repeating across, trilinear with mips");
            if (panorama)
            {
                var path = AssetDatabase.GetAssetPath(panorama);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                var android = importer ? importer.GetPlatformTextureSettings("Android") : null;
                Check(android != null && android.overridden && android.maxTextureSize >= 4096 && android.format == TextureImporterFormat.ASTC_5x5,
                    "Q74 Quest import keeps 4096 px at ASTC 5x5 (about 7 MB with mips)");
                var copy = new Texture2D(2, 2);
                copy.LoadImage(File.ReadAllBytes(path));
                float seam = 0;
                for (int y = 0; y < copy.height; y += 4)
                {
                    Color a = copy.GetPixel(0, y), b = copy.GetPixel(copy.width - 1, y);
                    seam += Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
                }
                seam /= copy.height / 4 * 3;
                UnityEngine.Object.DestroyImmediate(copy);
                Log($"Panorama seam difference {seam * 255:F2}/255");
                Check(seam * 255 < 1.5f, "Q74 panorama left and right edges meet without a seam");
            }

            var quicksand = root.Find("Flowing quicksand")?.GetComponent<MeshRenderer>();
            var detail = quicksand ? quicksand.sharedMaterial.GetTexture("_DetailTex") : null;
            Check(detail && detail.name == "SphinxJunctionSandDetail" && detail.wrapMode == TextureWrapMode.Repeat && detail.mipmapCount > 1 &&
                quicksand.sharedMaterial.GetFloat("_DetailScale") > 1 && !ShaderUtil.ShaderHasError(quicksand.sharedMaterial.shader),
                "Q76 sand material has the tiling close-range detail layer");
            var camera = Services.Session.ActiveCamera;
            Check(camera && camera.farClipPlane >= 1150, "Live camera reaches the far sand and strips (far plane " + (camera ? camera.farClipPlane : 0) + ")");
        }

        static void DropDebris()
        {
            var jointed = UnityEngine.Object.FindObjectsByType<Joint>(FindObjectsSortMode.None)
                .Where(j => j.connectedBody).Select(j => j.connectedBody).ToHashSet();
            debris = map.Blocks.Where(b => b.gameObject.activeSelf && !b.isKinematic && !b.GetComponent<Joint>() && !jointed.Contains(b))
                .Where(b => b.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger).Select(c => c.bounds.size.y).DefaultIfEmpty(0).Max() >= 2)
                .OrderBy(b => b.mass).First();
            sunkBefore = map.SunkInSand;
            debris.position = map.transform.TransformPoint(40, 4, -39);
            debris.linearVelocity = Vector3.zero; debris.angularVelocity = Vector3.zero;
            debris.WakeUp();
            Physics.SyncTransforms();
            Log("Dropped " + debris.name + " over open sand");
        }

        static void Shot(string name, Vector3 eye, Vector3 target, float fov)
        {
            var path = Path.GetFullPath(Path.Combine(Folder, name + ".png"));
            var result = UnderneathTreeLookdev.Shoot(path, map.transform.TransformPoint(eye), map.transform.TransformPoint(target), fov, 1600, 900);
            if (result != path) Log("Capture failed " + name + ": " + result);
            else Debug.Log("CAPTURE FILE " + path);
        }

        static void Log(string line) { File.AppendAllText(ProjectPath.Report("SphinxJunctionHorizon.txt"), line + "\n"); Debug.Log(line); }
        static void Check(bool pass, string what) { Log((pass ? "PASS " : "FAIL ") + what); failed |= !pass; }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            SessionState.SetInt(Key + "Exit", failed ? 2 : 0);
            EditorApplication.ExitPlaymode();
        }
    }
}
