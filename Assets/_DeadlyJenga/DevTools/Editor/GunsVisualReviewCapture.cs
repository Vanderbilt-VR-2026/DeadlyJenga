using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Evidence for the Guns visual review (28 Nov): Alien Blaster surfaces and charge lights in each state,
    // the accepted dagger beside the v2 study, the original and revised stamina look, and the
    // speed and jump auras with the on-screen powerup animations. Desktop editor only; no headset.
    // Comparison switches added by the candidate are found by name, so the same fixture also runs on the baseline.
    [InitializeOnLoad]
    public static class GunsVisualReviewCapture
    {
        sealed class PickupSource : IEquipmentPickupSource
        { public EquipmentKind Kind { get; set; } public Vector3 Position { get; set; } public float Duration { get; set; } = 1; }
        const string Key = "GunsVisualReviewCapture";
        static int checks, errors;
        static bool failed, completed;
        static string Label => SessionState.GetString(Key + "Label", "candidate");
        static string Report => ProjectPath.Report("GunsVisualReview.txt");
        static string Output => Path.Combine(Path.GetDirectoryName(Application.dataPath), "ArtDirection", "GunsVisualReview", Label);

        static GunsVisualReviewCapture()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    checks = errors = 0;
                    failed = completed = false;
                    Application.logMessageReceived += Log;
                    EditorApplication.delayCall += () =>
                        Object.FindFirstObjectByType<CastlePlaySession>().StartCoroutine(Guard());
                }
                if (state == PlayModeStateChange.EnteredEditMode)
                {
                    Application.logMessageReceived -= Log;
                    SessionState.SetBool(Key, false);
                    MatchSetup.FromLobby = SessionState.GetBool(Key + "Lobby", false);
                    MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
                    failed |= !completed;
                    File.AppendAllText(Report, $"COMPLETE checks={checks} runtimeErrors={errors} failed={failed}. Desktop editor; Quest not tested.\n");
                    try { File.Copy(Report, Path.Combine(Output, "GunsVisualReview.txt"), true); } catch (IOException) { }
                    int result = failed ? 1 : 0;
                    if (!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", "")))
                    {
                        Directory.CreateDirectory("Logs/Warm");
                        File.WriteAllText("Logs/Warm/exit.txt", result.ToString());
                    }
                    else if (Application.isBatchMode)
                        EditorApplication.Exit(result);
                }
            };
        }

        public static void Run() => Start("candidate");
        public static void RunBaseline() => Start("baseline");
        public static void CaptureBlasterPanel() => Start("blaster-panel-images");
        public static void CaptureBlasterRingContrast() => Start("blaster-ring-contrast");
        public static void RunBlasterPanel() => Start("blaster-panel");
        public static void RunDroppedWeapon() => Start("dropped-weapon");
        public static void RunDroppedPvpPistol() => Start("dropped-pvp-pistol");

        static void Start(string label)
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save edited scenes first.");
            SessionState.SetString(Key + "Label", label);
            Directory.CreateDirectory(Output);
            File.WriteAllText(Report, $"Guns visual review capture ({label}). Desktop editor, actual Game.unity Play Mode.\n");
            SessionState.SetBool(Key + "Lobby", MatchSetup.FromLobby);
            SessionState.SetBool(Key + "Local", MatchSetup.StartLocalSession);
            SessionState.SetBool(Key, true);
            MatchSetup.FromLobby = false;
            MatchSetup.StartLocalSession = false;
            MatchSetup.MapId = "castle";
            MatchSetup.ModeId = "demo";
            MatchSetup.BotTarget = 0;
            MatchSetup.HandCount = 0;
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void Log(string message, string trace, LogType kind)
        {
            if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert)
            {
                errors++;
                File.AppendAllText(Report, "ERROR " + message + "\n");
            }
        }

        static void Check(bool pass, string label)
        {
            File.AppendAllText(Report, (pass ? "PASS " : "FAIL ") + label + "\n");
            checks++;
            if (!pass) failed = true;
        }

        static void Note(string line) => File.AppendAllText(Report, "  " + line + "\n");

        static IEnumerator Guard()
        {
            var run = Capture();
            while (true)
            {
                bool more = false;
                object value = null;
                try
                {
                    more = run.MoveNext();
                    if (more) value = run.Current;
                }
                catch (Exception error)
                {
                    failed = true;
                    File.AppendAllText(Report, "FAIL " + error + "\n");
                    break;
                }
                if (!more) break;
                yield return value;
            }
            completed = !failed || checks > 0;
            EditorApplication.ExitPlaymode();
        }

        // Optional switches the candidate adds; the baseline simply does not have them.
        static Type FindType(string fullName) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType(fullName)).FirstOrDefault(t => t != null);
        static bool SetSwitch(string type, string member, bool value)
        {
            var t = FindType(type);
            var property = t?.GetProperty(member, BindingFlags.Public | BindingFlags.Static);
            if (property != null) { property.SetValue(null, value); return true; }
            var field = t?.GetField(member, BindingFlags.Public | BindingFlags.Static);
            if (field != null) { field.SetValue(null, value); return true; }
            return false;
        }

        static CastlePlaySession session;
        static MatchModeRuntime runtime;
        static CastleSurvivor player;
        static Camera view, close;
        static RenderTexture rt;
        static Texture2D pixels;

        static IEnumerator Capture()
        {
            session = Object.FindFirstObjectByType<CastlePlaySession>();
            float until = Time.realtimeSinceStartup + 40;
            while ((session.Player == null || session.Modes == null || Services.World == null) && Time.realtimeSinceStartup < until)
                yield return null;
            Check(session.Player != null && session.Modes != null, "Actual Game initializes");
            session.SetRole(false);
            session.SetMenu(false);
            session.SurvivorBots.AutoFill = false;
            session.SurvivorBots.Clear();
            session.HandBots?.Clear();
            if (session.Social != null) session.Social.VoiceEnabled = false;
            session.Demo.Run(DemoCommand.StopDisasters);
            runtime = session.Modes;
            player = session.Survivor();
            var rules = ModeSimulation.Defaults(GameModeKind.Demo);
            rules.countdownSeconds = 0;
            rules.deathEnabled = false;
            rules.fallDamage = false;
            runtime.Configure(rules);
            runtime.StartRound();
            var top = Services.World.Blocks.Where(b => b && b.GetComponent<Collider>())
                .Select(b => b.GetComponent<Collider>().bounds).OrderByDescending(b => b.max.y).First();
            player.Place(new Vector3(top.center.x, top.max.y + .03f, top.center.z), Quaternion.Euler(0, 35, 0));
            player.InputSuspended = true;
            yield return new WaitForSeconds(1);

            if (Label is "dropped-weapon" or "dropped-pvp-pistol")
            {
                var kind = Label == "dropped-pvp-pistol" ? EquipmentKind.CompactSidearm : EquipmentKind.SheriffHammer;
                yield return DroppedWeapon(kind);
                yield break;
            }

            if (Label == "blaster-panel")
            {
                yield return AlienBlaster(false);
                yield break;
            }

            view = session.ActiveCamera;
            rt = new RenderTexture(1280, 800, 24);
            pixels = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            close = new GameObject("Guns review camera").AddComponent<Camera>();
            close.enabled = false;
            close.fieldOfView = 32;
            close.nearClipPlane = .02f;
            close.clearFlags = CameraClearFlags.SolidColor;
            close.backgroundColor = new Color(.10f, .11f, .13f);
            if (Label == "blaster-panel-images" || Label == "blaster-ring-contrast") close.clearFlags = CameraClearFlags.Skybox;
            try
            {
                if (Label == "blaster-ring-contrast")
                {
                    yield return BlasterRingContrast();
                    yield break;
                }
                yield return AlienBlaster();
                if (Label == "blaster-panel-images") yield break;
                yield return Daggers();
                if (Label != "baseline") yield return PvpPistol();
                yield return Pickups();
                yield return Stamina();
                yield return Auras();
                yield return VrScreens();
            }
            finally
            {
                SetSwitch("DeadlyJenga.CandyPlayers.CandyWeaponVisual", "DaggerV2Preview", true);
                SetSwitch("DeadlyJenga.CastlePrototype.CandyStaminaHud", "RevisedLook", true);
                rt.Release();
                Object.Destroy(rt);
                Object.Destroy(pixels);
                Object.Destroy(close.gameObject);
            }
        }

        static IEnumerator BlasterRingContrast()
        {
            Check(runtime.GiveEquipment(EquipmentKind.Blaster), "The local survivor equips the production Blaster");
            yield return new WaitForSeconds(1.1f);
            var model = player.transform.Find("Visual - Blaster");
            var glass = model ? model.Find("Crimson Alien Blaster body glass")?.GetComponent<MeshRenderer>() : null;
            var mesh = glass ? glass.GetComponent<MeshFilter>()?.sharedMesh : null;
            Check(glass && mesh && mesh.isReadable, "The ready pose exposes the authored transparent ring mesh");
            if (!glass || !mesh || !mesh.isReadable) yield break;

            var positions = mesh.vertices;
            var triangles = mesh.triangles;
            var rings = new[] { new List<int>(), new List<int>(), new List<int>() };
            int Ring(float depth) => depth < .356f ? 0 : depth < .426f ? 1 : 2;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int strand = Ring(positions[triangles[i]].z);
                if (strand != Ring(positions[triangles[i + 1]].z) || strand != Ring(positions[triangles[i + 2]].z))
                    throw new InvalidDataException("The ring split would cut an authored triangle.");
                rings[strand].Add(triangles[i]);
                rings[strand].Add(triangles[i + 1]);
                rings[strand].Add(triangles[i + 2]);
            }
            Check(rings.All(ring => ring.Count > 0), "Three disconnected rings retain all original triangles");
            var stock = glass.sharedMaterial;
            var unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            Check(stock && unlitShader && unlitShader.isSupported, "The original glass and the unlit diagnostic each have a supported shader");
            if (!stock || !unlitShader || !unlitShader.isSupported) yield break;

            var focus = model.TransformPoint(new Vector3(0, .045f, .20f));
            close.transform.position = model.TransformPoint(new Vector3(.94f, .37f, .035f));
            close.transform.LookAt(focus, model.up);
            Shoot(close, "Blaster-rings-1-stock.png");

            var unlit = new Material(unlitShader) { renderQueue = stock.renderQueue };
            var pieces = new List<(GameObject instance, Mesh mesh)>();
            try
            {
                unlit.SetColor("_BaseColor", mesh.colors[0]);
                unlit.SetFloat("_Surface", 1);
                unlit.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                unlit.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                unlit.SetFloat("_ZWrite", 0);
                unlit.SetOverrideTag("RenderType", "Transparent");
                unlit.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                glass.sharedMaterial = unlit;
                Shoot(close, "Blaster-rings-2-unlit.png");

                glass.sharedMaterial = stock;
                glass.enabled = false;
                foreach (var ring in rings)
                {
                    var instance = new GameObject("Diagnostic glass ring", typeof(MeshFilter), typeof(MeshRenderer));
                    instance.layer = glass.gameObject.layer;
                    instance.transform.SetParent(glass.transform, false);
                    var piece = Object.Instantiate(mesh);
                    pieces.Add((instance, piece));
                    piece.SetTriangles(ring, 0, false);
                    var bounds = new Bounds(positions[ring[0]], Vector3.zero);
                    foreach (int index in ring) bounds.Encapsulate(positions[index]);
                    piece.bounds = bounds;
                    instance.GetComponent<MeshFilter>().sharedMesh = piece;
                    instance.GetComponent<MeshRenderer>().sharedMaterial = stock;
                }
                Shoot(close, "Blaster-rings-3-separate-draws.png");
            }
            finally
            {
                foreach (var (instance, piece) in pieces)
                {
                    instance.SetActive(false);
                    Object.Destroy(instance);
                    Object.Destroy(piece);
                }
                glass.enabled = true;
                glass.sharedMaterial = stock;
                Object.Destroy(unlit);
            }

            Shoot(close, "Blaster-rings-4-restored.png");
        }

        // ---------------------------------------------------------------- Alien Blaster
        static IEnumerator AlienBlaster(bool capture = true)
        {
            Check(runtime.GiveEquipment(EquipmentKind.Blaster), "Alien Blaster equips from a normal developer grant");
            session.SetMenu(false);
            yield return new WaitForSeconds(1.1f);
            session.SetMenu(false);
            var model = player.transform.Find("Visual - Blaster");
            Check(model, "Held Alien Blaster model exists");
            if (!model) yield break;
            var closed = model.Find("Crimson Alien Blaster body opaque")?.GetComponent<MeshRenderer>();
            var open = model.Find("Open cooling hatch pose/Crimson Alien cooling pose opaque")?.GetComponent<SkinnedMeshRenderer>();
            Check(closed && open, "Both reviewed Alien Blaster hatch poses load");
            if (!closed || !open) yield break;
            Check(!model.Find("Blaster charge segment 0"), "The top charge overlay is gone");
            CheckSideLenses(closed.GetComponent<MeshFilter>().sharedMesh, "closed");
            CheckSideLenses(open.sharedMesh, "open");
            if (capture) DescribeRenderers(model);
            bool panelImages = Label == "blaster-panel-images";

            var spec = EquipmentSpecifications.Get(EquipmentKind.Blaster);
            var held = (IHeldEquipmentRuntime)runtime;
            var front = player.transform.forward;
            var aim = new Pose(player.ViewPose.position + front * .4f, Quaternion.LookRotation(front + Vector3.down * .1f));
            IEnumerator Shots(string state)
            {
                yield return null;
                var paint = new MaterialPropertyBlock();
                if (panelImages && state == "3-overheat-vent")
                {
                    float peakDeadline = Time.time + .28f;
                    while (open.gameObject.activeInHierarchy && Time.time < peakDeadline)
                    {
                        open.GetPropertyBlock(paint);
                        if (paint.GetFloat("_BlasterVentFlash") > .88f) break;
                        yield return null;
                    }
                }
                var panel = open.gameObject.activeInHierarchy ? (Renderer)open : closed;
                panel.GetPropertyBlock(paint);
                float remaining = paint.GetFloat("_BlasterCharge");
                float flash = paint.GetFloat("_BlasterVentFlash");
                Note($"Side panel at {state}: charge {remaining:F2}, flash {flash:F2}");
                if (state == "1-ready" || state == "4-recovered")
                    Check(remaining > .98f && flash == 0, "Side lenses show full charge at " + state);
                if (state == "2-spent")
                    Check(remaining > 0 && remaining < .97f && flash == 0, "Side lenses show charge use");
                if (state == "3-overheat-vent")
                    Check(panel == open && remaining == 0 && flash > 0, "Open hatch pose flashes its side lenses red");
                if (!capture) yield break;
                if (panelImages)
                {
                    var focus = model.TransformPoint(new Vector3(0, .045f, .20f));
                    close.transform.position = model.TransformPoint(new Vector3(.94f, .37f, .035f));
                    close.transform.LookAt(focus, model.up);
                    Shoot(close, "Blaster-" + state + "-side.png");
                    ShootFirstPerson("Blaster-" + state + "-first-person.png");
                    yield break;
                }
                ShootFirstPerson("Blaster-" + state + "-first-person.jpg");
                var bounds = BoundsOf(model.gameObject);
                // From above and behind the sight, where the player looks along the gun.
                close.transform.position = bounds.center + (-model.forward * .9f + Vector3.up * .55f + player.transform.right * .25f).normalized *
                    Mathf.Max(.45f, bounds.extents.magnitude * 3.2f);
                close.transform.LookAt(bounds.center);
                Shoot(close, "Blaster-" + state + "-close.jpg");
                close.transform.position = bounds.center + (player.transform.right + Vector3.up * .2f).normalized * Mathf.Max(.45f, bounds.extents.magnitude * 3.2f);
                close.transform.LookAt(bounds.center);
                Shoot(close, "Blaster-" + state + "-side.jpg");
            }
            yield return Shots("1-ready");
            // Use the same accepted attack entry point as the vent check.
            for (int shot = 0; shot < 2; shot++)
            {
                Check(runtime.RequestEquipmentAttack(aim), $"Partial-charge shot {shot + 1} fires");
                if (shot == 0) yield return new WaitForSeconds(spec.cooldown + .04f);
            }
            yield return new WaitForSeconds(.14f);
            yield return Shots("2-spent");
            // Overheat: keep firing until the authoritative vent starts.
            float deadline = Time.time + 8;
            while (runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining <= 0 && Time.time < deadline)
            {
                held.RequestEquipmentTrigger(true, aim);
                runtime.RequestEquipmentAttack(aim);
                yield return new WaitForSeconds(Mathf.Max(.06f, spec.cooldown + .02f));
            }
            held.RequestEquipmentTrigger(false, aim);
            bool venting = runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining > 0;
            Check(venting, "The Alien Blaster reaches its overheat vent");
            yield return new WaitForSeconds(.3f);
            yield return Shots("3-overheat-vent");
            var flashPaint = new MaterialPropertyBlock();
            float low = 1, high = 0;
            float flashUntil = Time.time + .4f;
            while (Time.time < flashUntil && open.gameObject.activeInHierarchy)
            {
                open.GetPropertyBlock(flashPaint);
                float flash = flashPaint.GetFloat("_BlasterVentFlash");
                low = Mathf.Min(low, flash);
                high = Mathf.Max(high, flash);
                yield return null;
            }
            Check(high - low > .4f, "Red refill indicator pulses");
            deadline = Time.time + spec.reloadSeconds + 3;
            while (runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining > 0 && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(1.5f);
            yield return Shots("4-recovered");
            if (!capture || panelImages) yield break;

            // Pickup: the same model as the world pickup draws it.
            var lying = player.transform.position + player.transform.right * 3 + Vector3.up * .6f;
            runtime.RegisterPickup(new PickupSource { Kind = EquipmentKind.Blaster, Position = lying });
            yield return new WaitForSeconds(.6f);
            var pickup = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Where(t => t.name == "Live equipment model").OrderBy(t => (t.position - lying).sqrMagnitude).FirstOrDefault();
            Check(pickup, "Alien Blaster world pickup model exists");
            if (pickup) { Note("Alien Blaster pickup renderers:"); DescribeRenderers(pickup); }
            close.transform.position = lying + (-player.transform.right * .9f + front * .9f + Vector3.up * .45f).normalized * 1.6f;
            close.transform.LookAt(lying);
            Shoot(close, "Blaster-5-pickup.jpg");
        }

        static void CheckSideLenses(Mesh mesh, string pose)
        {
            var finishes = new List<Vector4>();
            mesh.GetUVs(0, finishes);
            var positions = mesh.vertices;
            var left = new HashSet<int>();
            var right = new HashSet<int>();
            int tagged = 0;
            for (int i = 0; i < finishes.Count; i++)
            {
                if (finishes[i].w >= 0) continue;
                tagged++;
                int segment = Mathf.RoundToInt(-finishes[i].w);
                if (positions[i].x < -.095f) left.Add(segment);
                if (positions[i].x > .095f) right.Add(segment);
            }
            var expected = Enumerable.Range(1, 5);
            Check(tagged == 600 && left.SetEquals(expected) && right.SetEquals(expected),
                "Only the five lenses on each side are tagged for the " + pose + " hatch pose");
        }

        // Exact renderer and material identity, plus how many surfaces would glow pale (the white patches).
        static void DescribeRenderers(Transform root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;
                var material = renderer.sharedMaterial;
                var mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                string pale = "";
                if (mesh && mesh.isReadable && material && material.shader.name.StartsWith("DeadlyJenga/"))
                {
                    var colors = mesh.colors; var finish = new List<Vector4>(); mesh.GetUVs(0, finish);
                    int glowingPale = 0;
                    for (int i = 0; i < colors.Length && i < finish.Count; i++)
                        if (finish[i].z > .3f && colors[i].maxColorComponent > .55f && colors[i].grayscale > .45f) glowingPale++;
                    pale = $", pale self-lit vertices {glowingPale}/{colors.Length}";
                }
                Note($"{renderer.name} [{renderer.GetType().Name}, {(renderer.enabled && renderer.gameObject.activeInHierarchy ? "shown" : "hidden")}] " +
                    $"mesh {(mesh ? mesh.name : "-")}, material {(material ? material.name : "none")}, shader {(material ? material.shader.name : "-")}, " +
                    $"queue {(material ? material.renderQueue : 0)}{pale}");
            }
        }

        // ---------------------------------------------------------------- Daggers
        static IEnumerator Daggers()
        {
            bool hasPreview = FindType("DeadlyJenga.CandyPlayers.CandyWeaponVisual")?.GetProperty("DaggerV2Preview") != null;
            Note("Dagger v2 preview switch present: " + hasPreview);
            var looks = hasPreview ? new[] { false, true } : new[] { false };
            int spot = 0;
            foreach (bool v2 in looks)
            {
                SetSwitch("DeadlyJenga.CandyPlayers.CandyWeaponVisual", "DaggerV2Preview", v2);
                string name = v2 ? "Dagger-v2" : "Dagger-current";
                // Hand over another weapon first so the dagger model is rebuilt with the chosen look.
                runtime.GiveEquipment(EquipmentKind.CompactSidearm);
                yield return new WaitForSeconds(.6f);
                Check(runtime.GiveEquipment(EquipmentKind.Dagger), name + " equips");
                session.SetMenu(false);
                yield return new WaitForSeconds(1.1f);
                session.SetMenu(false);
                var model = player.transform.Find("Visual - Dagger");
                Check(model, name + " held model exists");
                if (!model) continue;
                bool isV2 = model.GetComponentsInChildren<Renderer>().Any(r => r.sharedMaterial && r.sharedMaterial.name.StartsWith("Candy tint"));
                Check(isV2 == v2, name + (v2 ? " shows the v2 rock-candy study" : " shows the accepted dagger"));
                Note(name + " renderers:");
                DescribeRenderers(model);
                ShootFirstPerson(name + "-1-player-eye.jpg");
                var bounds = BoundsOf(model.gameObject);
                float distance = Mathf.Max(.35f, bounds.extents.magnitude / Mathf.Sin(close.fieldOfView * Mathf.Deg2Rad * .5f) * 1.1f);
                close.transform.position = bounds.center + (player.transform.right + Vector3.up * .25f).normalized * distance;
                close.transform.LookAt(bounds.center);
                Shoot(close, name + "-2-side.jpg");
                var lying = player.transform.position - player.transform.right * 3 + player.transform.forward * (spot++ * 2.4f - 1.2f) + Vector3.up * .6f;
                runtime.RegisterPickup(new PickupSource { Kind = EquipmentKind.Dagger, Position = lying });
                yield return new WaitForSeconds(.6f);
                close.transform.position = lying + (player.transform.right * .9f + player.transform.forward * .9f + Vector3.up * .45f).normalized * 1.6f;
                close.transform.LookAt(lying);
                Shoot(close, name + "-3-pickup.jpg");
            }
            SetSwitch("DeadlyJenga.CandyPlayers.CandyWeaponVisual", "DaggerV2Preview", true);
        }


        static IEnumerator PvpPistol()
        {
            const EquipmentKind kind = EquipmentKind.CompactSidearm;
            bool equipped = runtime.GiveEquipment(kind);
            Check(equipped, "Ordinary developer equipment grant equips the production PvP pistol");
            if (!equipped) yield break;
            yield return new WaitForSeconds(.8f);
            var model = player.transform.Find("Visual - " + kind);
            var reservoir = model ? model.GetComponentInChildren<CandyJuiceReloadView>() : null;
            Check(reservoir, "The held PvP pistol uses its production water reservoir");
            if (!reservoir) yield break;

            void ShootPistolSide(string file)
            {
                var bounds = BoundsOf(model.gameObject);
                float distance = Mathf.Max(.45f, bounds.extents.magnitude /
                    Mathf.Sin(close.fieldOfView * Mathf.Deg2Rad * .5f) * 1.16f);
                close.transform.position = bounds.center +
                    (player.transform.right + Vector3.up * .26f).normalized * distance;
                close.transform.LookAt(bounds.center);
                ShootWithoutNearbyPickups(close, file);
            }

            ShootPistolSide("PvpPistol-1-held-side.png");
            ShootFirstPerson("PvpPistol-2-player-eye.png");

            var specification = EquipmentSpecifications.Get(kind);
            var shot = new Pose(player.ViewPose.position + Vector3.up * .4f,
                Quaternion.LookRotation((view.transform.forward + Vector3.up * .32f).normalized));
            for (int round = 0; round < specification.magazine; round++)
            {
                float shotDeadline = Time.time + specification.cooldown + .5f;
                bool fired = runtime.RequestEquipmentAttack(shot);
                while (!fired && Time.time < shotDeadline)
                {
                    yield return null;
                    fired = runtime.RequestEquipmentAttack(shot);
                }
                Check(fired, $"The live PvP pistol fires dose {round + 1}");
                if (!fired) yield break;
                if (round == 0)
                {
                    yield return null;
                    ShootFirstPerson("PvpPistol-3-after-first-shot.png");
                }
            }

            bool sawPour = false;
            float refillDeadline = Time.time + specification.reloadSeconds + .5f;
            while (Time.time < refillDeadline && runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining > 0)
            {
                yield return null;
                if (sawPour || reservoir.SupportHandWeight <= .5f ||
                    reservoir.VisibleFill <= .1f || reservoir.VisibleFill >= .95f) continue;
                ShootFirstPerson("PvpPistol-4-refill-pour.png");
                ShootPistolSide("PvpPistol-4b-refill-side.png");
                sawPour = true;
            }
            Check(sawPour, "The production reload shows the support hand and partial juice fill");
            yield return null;
            Check(reservoir.VisibleFill > .99f &&
                runtime.EquipmentFor(runtime.LocalActorId).rounds == specification.magazine,
                "The reservoir returns with its full visible and live ammunition count");
            ShootFirstPerson("PvpPistol-5-refilled.png");

            var pickup = player.transform.position - player.transform.right * 4.5f +
                player.transform.forward * 2.6f + Vector3.up * .7f;
            int pickupId = runtime.RegisterPickup(new PickupSource { Kind = kind, Position = pickup });
            Check(pickupId > 0 && runtime.Frame.pickups.Any(item => item.id == pickupId && item.kind == kind),
                "The authoritative frame publishes the registered PvP pistol pickup");
            if (pickupId <= 0) yield break;
            yield return new WaitForSeconds(.65f);
            var pickupView = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .FirstOrDefault(item => item.name == "Visual - " + specification.name + " pickup" &&
                    (item.position - pickup).sqrMagnitude < 2);
            Check(pickupView, "The registered PvP pistol pickup renders near the marked position");
            if (!pickupView) yield break;
            close.transform.position = pickup + (player.transform.right + Vector3.up * .48f).normalized * 1.7f;
            close.transform.LookAt(pickupView.position);
            Shoot(close, "PvpPistol-6-pickup.png");
        }

        // ---------------------------------------------------------------- pickup looks (approved 29 Nov)
        static IEnumerator Pickups()
        {
            var front = player.transform.forward;
            var side = player.transform.right;
            int index = 0;
            foreach (var kind in new[] { EquipmentKind.Speed, EquipmentKind.Jump, EquipmentKind.Chainsaw })
            {
                var spot = player.transform.position + side * (4.5f + index * 2.6f) + front * 1.5f + Vector3.up * .6f;
                index++;
                runtime.RegisterPickup(new PickupSource { Kind = kind, Position = spot });
                yield return new WaitForSeconds(.8f);
                var root = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                    .Where(t => t.name.StartsWith("Visual - ") && t.name.EndsWith(" pickup"))
                    .OrderBy(t => (t.position - spot).sqrMagnitude).FirstOrDefault();
                Check(root, "Pickup visual exists: " + kind);
                if (!root) continue;
                var names = root.GetComponentsInChildren<Transform>(true).Select(t => t.name).ToList();
                bool hasPad = names.Contains("Pickup pad");
                bool hasCore = kind == EquipmentKind.Speed ? names.Contains("Speed bolt core") :
                    kind == EquipmentKind.Jump ? names.Contains("Jump arrow core") && names.Contains("Pickup bubble shell") :
                    names.Contains("Pickup bubble shell") && names.Contains("Pickup comet");
                Check(hasPad && hasCore, $"{kind} pickup uses the approved look (pad {hasPad}, core/shell {hasCore})");
                var renderers = root.GetComponentsInChildren<Renderer>(true);
                var broken = renderers.Where(r => r.sharedMaterial && (!r.sharedMaterial.shader.isSupported ||
                    ShaderUtil.ShaderHasError(r.sharedMaterial.shader))).Select(r => r.name + " (" + r.sharedMaterial.shader.name + ")").ToList();
                Check(broken.Count == 0, $"{kind} pickup shaders compile ({string.Join(", ", broken)})");
                close.transform.position = spot + (-side * .8f - front * 1.2f + Vector3.up * .55f).normalized * 2.4f;
                close.transform.LookAt(spot + Vector3.up * .15f);
                Shoot(close, $"Pickup-{kind}-close.jpg");
                close.transform.position = spot + (-side * .6f - front * 1f + Vector3.up * .25f).normalized * 9f;
                close.transform.LookAt(spot);
                Shoot(close, $"Pickup-{kind}-far.jpg");
            }
        }

        static IEnumerator DroppedWeapon(EquipmentKind kind)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Dropped weapon fixture floor";
            floor.transform.position = player.transform.position + Vector3.up * 4;
            floor.transform.localScale = new Vector3(8, .25f, 8);
            player.Place(floor.transform.position + Vector3.up * .15f, Quaternion.identity);
            Physics.SyncTransforms();
            Check(runtime.GiveEquipment(kind), "Fixture equips " + kind);
            yield return new WaitForSeconds(.65f);
            var existing = runtime.Frame.pickups.Select(p => p.id).ToHashSet();
            Check(runtime.RequestDropEquipment(), "The player drops the weapon through the normal action");
            var drop = runtime.Frame.pickups.FirstOrDefault(p => p.kind == kind && !existing.Contains(p.id));
            Check(drop != null, "The drop creates a live weapon pickup");
            if (drop == null) yield break;
            yield return null;
            CheckDropLook(drop.position, "while settling");
            yield return new WaitForSeconds(1.1f);
            CheckDropLook(drop.position, "once ready");
            if (kind == EquipmentKind.CompactSidearm)
            {
                Check(runtime.GiveEquipment(EquipmentKind.Dagger), "A dagger can be held before swapping to the pistol");
                Check(runtime.RequestPickup(drop.id, true), "The dropped production pistol can be picked up through the swap action");
                var recovered = runtime.EquipmentFor(runtime.LocalActorId);
                Check(recovered.kind == kind && recovered.drawn &&
                    (drop.rounds < 0 || recovered.magazineInitialized && recovered.rounds == drop.rounds),
                    "The pistol draws on swap and keeps its dropped ammunition count");
            }
        }

        static void CheckDropLook(Vector3 point, string state)
        {
            var root = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .FirstOrDefault(t => t.name.StartsWith("Visual - ") && t.name.EndsWith(" pickup") &&
                    (t.position - point).sqrMagnitude < .0025f);
            Check(root, "Drop visual is present " + state);
            if (!root) return;
            var contents = root.GetComponentsInChildren<Transform>().Select(t => t.name).ToArray();
            Check(contents.Count(name => name is "Pickup bubble shell" or "Outer pickup shell" or "Inner pickup shell") == 1,
                "Exactly one visible bubble shell " + state);
            Check(contents.Contains("Live equipment model"), "The weapon is visible in the bubble " + state);
            Check(!contents.Contains("Pickup comet") && !contents.Contains("Pickup sugar lattice"),
                "Extra outlines are hidden " + state);
        }

        // ---------------------------------------------------------------- Stamina
        static IEnumerator Stamina()
        {
            runtime.GiveEquipment(EquipmentKind.CompactSidearm);
            yield return new WaitForSeconds(.6f);
            var shader = Resources.Load<Shader>("CandyScenery/CandyBodyFeedback");
            Check(shader && shader.isSupported, "The real stamina screen shader loads");
            if (!shader) yield break;
            bool revisedExists = shader.FindPropertyIndex("_StaminaStyle") >= 0;
            Note("Revised stamina look present: " + revisedExists);
            // The same material the game's stamina view builds, set to matched stamina levels.
            var material = new Material(shader) { name = "Stamina comparison" };
            material.SetTexture("_Masks", Resources.Load<Texture2D>("CandyScenery/CandyBodyMasks"));
            material.SetTexture("_SandTex", Resources.Load<Texture2D>("CandyScenery/CatwalksSandGrain"));
            material.SetColor("_Ink", player.GetComponent<IModeActor>()?.Color ?? Color.cyan);
            try
            {
                foreach (int style in revisedExists ? new[] { 0, 1 } : new[] { 0 })
                {
                    string look = style == 0 ? "original" : "revised";
                    material.SetFloat("_StaminaStyle", style);
                    foreach (float level in new[] { .25f, .5f, .75f, 1f })
                    {
                        material.SetVector("_State", new Vector4(level, 0, 0, 0));
                        material.SetFloat("_StaminaRecover", 0);
                        material.SetFloat("_FeedbackTime", 12.3f);
                        yield return null;
                        ShootFirstPerson($"Stamina-{look}-{Mathf.RoundToInt(level * 100):000}.jpg", material);
                    }
                    // Motion: the same level a moment later.
                    material.SetVector("_State", new Vector4(.75f, 0, 0, 0));
                    material.SetFloat("_FeedbackTime", 13.1f);
                    ShootFirstPerson($"Stamina-{look}-075-later.jpg", material);
                    // Recovery: stamina coming back at half.
                    material.SetVector("_State", new Vector4(.5f, 0, 0, 0));
                    material.SetFloat("_StaminaRecover", 1);
                    ShootFirstPerson($"Stamina-{look}-recovering-050.jpg", material);
                }
                // The real view follows the switch too.
                Check(!revisedExists || SetSwitch("DeadlyJenga.CastlePrototype.CandyStaminaHud", "RevisedLook", true),
                    "The stamina look switch exists and is left on the approved revised look");
            }
            finally { Object.Destroy(material); }
        }

        // ---------------------------------------------------------------- Speed and jump auras
        static IEnumerator Auras()
        {
            var receiver = (IAffectable)player;
            var speed = Resources.Load<EffectType>("Powerups/Speed2x");
            var jump = Resources.Load<EffectType>("Powerups/Jump3x");
            var auraType = FindType("DeadlyJenga.Presentation.CandyPowerupAuras");
            Note("Speed and jump aura component present: " + (auraType != null));
            int AuraCount() => auraType == null ? 0 : (int)auraType.GetProperty("ActiveCount").GetValue(null);

            IEnumerator Phase(string file)
            {
                for (int frame = 0; frame < 6; frame++)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    session.SetMenu(false);
                    player.InputSuspended = false;
                    yield return null;
                }
                var overlays = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                    .Where(c => c.enabled && (c.name == "Body feedback - no bars" || c.name == "Powerup screen effects"))
                    .Select(c => c.GetComponentInChildren<UnityEngine.UI.Image>()?.materialForRendering).Where(m => m).ToArray();
                var timed = player as ITimedEffects;
                Note($"{file}: speed {timed?.SecondsRemaining(speed):F1}s jump {timed?.SecondsRemaining(jump):F1}s, screen layers {overlays.Length}, auras {AuraCount()}");
                ShootFirstPerson(file, overlays);
                player.InputSuspended = true;
            }

            // First person, one powerup at a time, through activation, active and expiry (short 5 s effects).
            foreach (var (type, name) in new[] { (speed, "speed"), (jump, "jump") })
            {
                receiver.Apply(new Effect { type = type, strength = 1, duration = 5 });
                yield return new WaitForSeconds(.12f);
                yield return Phase($"Aura-fp-{name}-1-activation.jpg");
                yield return new WaitForSeconds(1.2f);
                yield return Phase($"Aura-fp-{name}-2-active.jpg");
                yield return new WaitForSeconds(2.2f);
                yield return Phase($"Aura-fp-{name}-3-ending-blink.jpg");
                yield return new WaitForSeconds(1.8f);
                yield return Phase($"Aura-fp-{name}-4-expired.jpg");
                Check(!receiver.Has(type), $"{name} powerup expires on time");
            }
            receiver.Apply(new Effect { type = speed, strength = 1, duration = 6 });
            receiver.Apply(new Effect { type = jump, strength = 1, duration = 6 });
            yield return new WaitForSeconds(1);
            yield return Phase("Aura-fp-both-active.jpg");
            Check(receiver.Has(speed) && receiver.Has(jump), "Speed and jump active together");
            // Retrigger while active: a fresh pickup pushes the timer back up.
            yield return new WaitForSeconds(3.5f);
            float before = ((ITimedEffects)player).SecondsRemaining(speed);
            receiver.Apply(new Effect { type = speed, strength = 1, duration = 6 });
            yield return new WaitForSeconds(.1f);
            float after = ((ITimedEffects)player).SecondsRemaining(speed);
            Check(after > before + 2, $"Retrigger while active resets the speed timer ({before:F1}s -> {after:F1}s)");
            yield return Phase("Aura-fp-speed-retrigger.jpg");

            // Third person on a survivor bot with both powerups.
            var bot = session.SurvivorBots.SpawnOne();
            Check(bot, "A survivor bot spawns for the third-person aura pictures");
            if (bot)
            {
                session.SurvivorBots.Running = false;
                // Solid ground: a spot in front of the player is off the tower edge, and a falling bot smears its trails.
                var spot = Services.World.SafeSpawnPoint();
                bot.GetComponent<ITeleportable>()?.Teleport(spot, Quaternion.LookRotation(-player.transform.forward));
                yield return new WaitForSeconds(.6f);
                var botEffects = bot.GetComponent<IAffectable>();
                var actor = bot.GetComponent<IModeActor>()?.ActorId;
                IEnumerator Third(string file)
                {
                    bot.GetComponent<ITeleportable>()?.Teleport(spot, Quaternion.LookRotation(-player.transform.forward));
                    yield return new WaitForSeconds(.8f);
                    bot.GetComponent<ITeleportable>()?.Teleport(spot, Quaternion.LookRotation(-player.transform.forward));
                    yield return null;
                    Note($"{file}: bot {Vector3.Distance(bot.transform.position, spot):F2} m from its spot, auras {AuraCount()}");
                    var bounds = BoundsOf(bot);
                    close.transform.position = bounds.center + (player.transform.right * .8f - player.transform.forward * .3f + Vector3.up * .35f).normalized *
                        (bounds.extents.magnitude / Mathf.Sin(close.fieldOfView * Mathf.Deg2Rad * .5f) * 1.25f);
                    close.transform.LookAt(bounds.center);
                    close.cullingMask = ~0;
                    Shoot(close, file);
                }
                botEffects?.Apply(new Effect { type = speed, strength = 1, duration = 8 });
                yield return Third("Aura-3p-speed.jpg");
                botEffects?.Remove(speed);
                botEffects?.Apply(new Effect { type = jump, strength = 1, duration = 8 });
                yield return Third("Aura-3p-jump.jpg");
                botEffects?.Apply(new Effect { type = speed, strength = 1, duration = 8 });
                yield return Third("Aura-3p-both.jpg");
                // The floor ring must lie flat under the feet (its normal near world up, all points level).
                var floorRing = Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                    .Where(l => l.name == "Jump floor ring" && l.enabled)
                    .OrderBy(l => (l.transform.position - bot.transform.position).sqrMagnitude).FirstOrDefault();
                if (floorRing)
                {
                    var points = new Vector3[floorRing.positionCount];
                    floorRing.GetPositions(points);
                    for (int i = 0; i < points.Length; i++) points[i] = floorRing.transform.TransformPoint(points[i]);
                    float rise = points.Max(p => p.y) - points.Min(p => p.y);
                    float upright = Mathf.Abs(Vector3.Dot(floorRing.transform.forward, Vector3.up));
                    float width = points.Max(p => p.x) - points.Min(p => p.x);
                    Check(upright > .95f && rise < .05f && width > .2f,
                        $"The jump floor ring lies flat (normal·up {upright:F2}, height spread {rise:F3} m, width {width:F2} m)");
                }
                else Check(false, "The jump floor ring is shown under the bot");
                if (auraType != null)
                {
                    var args = new object[] { actor, null };
                    bool found = (bool)auraType.GetMethod("TryGetStrength").Invoke(null, args);
                    Check(found && ((Vector2)args[1]).x > .5f && ((Vector2)args[1]).y > .5f, "The bot shows both auras in third person");
                }
                botEffects?.Remove(speed);
                botEffects?.Remove(jump);
            }
            receiver.Remove(speed);
            receiver.Remove(jump);
            yield return new WaitForSeconds(1.2f);
            yield return Phase("Aura-fp-cleanup.jpg");
            Check(auraType == null || AuraCount() == 0, $"Every aura cleans up after the powerups end ({AuraCount()} left)");
            Check(GameObject.Find("Powerup aura") == null, "No aura objects remain");
            if (bot) session.SurvivorBots.Clear();
        }


        // ---------------------------------------------------------------- VR screen layers
        // Runs the real headset path (player forced into VR mode, no stereo device): the stamina and
        // powerup screen layers must ride on the head camera, on a layer that camera draws.
        static IEnumerator VrScreens()
        {
            var field = player.GetType().GetField("controlMode");
            var refresh = player.GetType().GetMethod("RefreshMode");
            if (field == null || refresh == null) { Note("VR mode switch not found; VR screen check skipped"); yield break; }
            const string Pref = "DeadlyJenga.PreferredControlMode";
            int oldPref = PlayerPrefs.GetInt(Pref, 0);
            var oldMode = field.GetValue(player);
            var receiver = (IAffectable)player;
            var speed = Resources.Load<EffectType>("Powerups/Speed2x");
            var jump = Resources.Load<EffectType>("Powerups/Jump3x");
            try
            {
                PlayerPrefs.SetInt(Pref, 0);
                field.SetValue(player, Enum.ToObject(field.FieldType, 2));
                refresh.Invoke(player, null);
                yield return new WaitForSeconds(.5f);
                Check(session.IsVR, "The player runs the VR path for the screen-layer check");
                receiver.Apply(new Effect { type = speed, strength = 1, duration = 6 });
                receiver.Apply(new Effect { type = jump, strength = 1, duration = 6 });
                for (int frame = 0; frame < 20; frame++)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    session.SetMenu(false);
                    player.InputSuspended = false;
                    yield return null;
                }
                view = session.ActiveCamera;
                foreach (var name in new[] { "Body feedback - no bars", "Powerup screen effects" })
                {
                    var canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).FirstOrDefault(c => c.name == name);
                    bool ok = canvas && canvas.enabled && canvas.renderMode == RenderMode.WorldSpace &&
                        canvas.transform.parent == view.transform && (view.cullingMask & (1 << canvas.gameObject.layer)) != 0;
                    Check(ok, $"VR: '{name}' is shown on the head camera, on a layer it draws " +
                        $"({(canvas ? canvas.renderMode + ", parent " + (canvas.transform.parent ? canvas.transform.parent.name : "-") + ", layer " + canvas.gameObject.layer : "missing")})");
                }
                // Camera renders draw world-space canvases, so these are the actual VR layers (no overlay pasted on).
                ShootFirstPerson("VR-speed-and-jump.jpg");
                var feedback = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).FirstOrDefault(c => c.name == "Body feedback - no bars");
                var stamina = feedback ? feedback.GetComponentInChildren<UnityEngine.UI.Image>()?.material : null;
                if (stamina)
                {
                    stamina.SetVector("_State", new Vector4(.85f, 0, 0, 0));
                    ShootFirstPerson("VR-stamina-085-with-powerups.jpg");
                    // Sprinting while exhausted: the VR comfort veil must not grey out the tunnel.
                    stamina.SetVector("_State", new Vector4(.85f, 0, 1, 0));
                    ShootFirstPerson("VR-stamina-085-sprinting.jpg");
                    // Sprinting at full stamina: the VR comfort veil must still show.
                    stamina.SetVector("_State", new Vector4(0, 0, 1, 0));
                    ShootFirstPerson("VR-sprinting-full-stamina.jpg");
                }
                receiver.Remove(speed);
                receiver.Remove(jump);
                player.InputSuspended = true;
            }
            finally
            {
                PlayerPrefs.SetInt(Pref, oldPref);
                field.SetValue(player, oldMode);
                refresh.Invoke(player, null);
            }
        }

        // ---------------------------------------------------------------- pictures
        static void ShootFirstPerson(string file, params Material[] overlays) =>
            ShootWithoutNearbyPickups(view, file, overlays);

        static void ShootWithoutNearbyPickups(Camera camera, string file, params Material[] overlays)
        {
            var hidden = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Where(c => c.isRootCanvas && c.renderMode == RenderMode.WorldSpace && c.gameObject.activeSelf &&
                    !ScreenLayer(c) && (c.transform.position - camera.transform.position).sqrMagnitude < 4)
                .Select(c => c.gameObject).ToList();
            // Weapons handed over earlier drop as pickups right in front of the player; keep them out of these views.
            hidden.AddRange(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Where(t => t.name == "Live equipment model" && t.parent && t.gameObject.activeInHierarchy &&
                    (t.position - camera.transform.position).sqrMagnitude < 16)
                .Select(t => t.parent.gameObject));
            foreach (var item in hidden) item.SetActive(false);
            try { Shoot(camera, file, overlays); }
            finally { foreach (var item in hidden) if (item) item.SetActive(true); }
        }

        static void Shoot(Camera camera, string file, params Material[] overlays)
        {
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var tablets = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Where(c => c.isRootCanvas && c.renderMode == RenderMode.WorldSpace && c.gameObject.activeSelf &&
                    !ScreenLayer(c) && (c.transform.position - camera.transform.position).sqrMagnitude < 36)
                .Select(c => c.gameObject).ToList();
            foreach (var tablet in tablets) tablet.SetActive(false);
            try
            {
                camera.targetTexture = rt;
                camera.Render();
                // Screen overlays are skipped by camera renders; draw their materials over the picture.
                foreach (var overlay in overlays) if (overlay) Graphics.Blit(Texture2D.whiteTexture, rt, overlay);
                RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                pixels.Apply();
                var image = file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? pixels.EncodeToPNG() : pixels.EncodeToJPG(90);
                File.WriteAllBytes(Path.Combine(Output, file), image);
                var colors = pixels.GetPixels32();
                int magenta = 0;
                foreach (var c in colors) if (c.r > 245 && c.g < 12 && c.b > 245) magenta++;
                Check(magenta < colors.Length / 500, $"No missing-shader magenta in {file} ({magenta} pixels)");
            }
            finally
            {
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                foreach (var tablet in tablets) if (tablet) tablet.SetActive(true);
            }
        }

        // The VR stamina and powerup layers are world-space canvases on the head camera; keep them in pictures.
        static bool ScreenLayer(Canvas canvas) => canvas.name == "Body feedback - no bars" || canvas.name == "Powerup screen effects";

        static Bounds BoundsOf(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>()
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer) && !(r is TrailRenderer) && !(r is LineRenderer)).ToArray();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one * .3f);
            var total = renderers[0].bounds;
            foreach (var r in renderers) total.Encapsulate(r.bounds);
            return total;
        }
    }
}
