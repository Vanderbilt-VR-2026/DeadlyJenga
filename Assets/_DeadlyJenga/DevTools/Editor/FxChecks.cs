using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // fx lane (Q77, Q25, Q43b, Q80, Q81): powerup screen effects, auras, pickup orbs, suit jets and the lobby
    // death overlay in a real Game.unity / Lobby.unity Play Mode run. VR is the player's real VR path without a
    // headset (no stereo device), so device rendering itself is still unverified.
    [InitializeOnLoad]
    public static class FxChecks
    {
        const string Key = "FxChecks";
        [Serializable] sealed class Scenes { public SceneSetup[] scenes; }
        static int checks, errors; static bool failed;
        static string Report => ProjectPath.Report("FxChecks.txt");

        static FxChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    checks = errors = 0; failed = false; Application.logMessageReceived += Log;
                    EditorApplication.delayCall += () =>
                    {
                        var go = new GameObject("Fx validation"); Object.DontDestroyOnLoad(go);
                        go.AddComponent<FxChecksDriver>().StartCoroutine(Guard());
                    };
                }
                if (state == PlayModeStateChange.EnteredEditMode) Restore();
            };
        }

        [MenuItem("Tools/Deadly Jenga/Validation/Check Powerup, Pickup and Death Effects")]
        public static void Run()
        {
            SessionState.SetBool(Key + "Lobby", MatchSetup.FromLobby);
            SessionState.SetBool(Key + "Local", MatchSetup.StartLocalSession);
            SessionState.SetBool(Key, true);
            MatchSetup.FromLobby = false; MatchSetup.StartLocalSession = false;
            MatchSetup.ModeId = "demo"; MatchSetup.MapId = "castle"; MatchSetup.BotTarget = 0; MatchSetup.HandCount = 0;
            File.WriteAllText(Report, "fx lane: powerup vignette, holographic screen, auras, pickup orbs, suit jets, lobby death overlay. Real Game/Lobby Play Mode; VR = real VR path without a headset.\n");
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void Restore()
        {
            Application.logMessageReceived -= Log; SessionState.SetBool(Key, false);
            MatchSetup.FromLobby = SessionState.GetBool(Key + "Lobby", false);
            MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
        }

        static void Log(string message, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            errors++; File.AppendAllText(Report, "ERROR " + message + "\n" + trace + "\n");
        }

        static void Note(string text) => File.AppendAllText(Report, "NOTE " + text + "\n");
        static void Check(bool pass, string text)
        {
            File.AppendAllText(Report, (pass ? "PASS " : "FAIL ") + text + "\n");
            checks++; if (!pass) failed = true;
        }

        static IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Checks());
            while (stack.Count > 0)
            {
                bool more = false; object current = null; Exception error = null;
                try { more = stack.Peek().MoveNext(); if (more) current = stack.Peek().Current; }
                catch (Exception e) { error = e; }
                if (error != null) { failed = true; File.AppendAllText(Report, "FAIL " + error + "\n"); break; }
                if (!more) { stack.Pop(); continue; }
                if (current is IEnumerator child) { stack.Push(child); continue; }
                yield return current;
            }
            bool bad = failed || errors > 0;
            File.AppendAllText(Report, "COMPLETE checks=" + checks + " runtimeErrors=" + errors + " " + (bad ? "FAIL" : "PASS") + "\n");
            int code = bad ? 1 : 0;
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm"); File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                EditorApplication.ExitPlaymode();
            }
            else if (Application.isBatchMode) { Restore(); EditorApplication.Exit(code); }
            else EditorApplication.ExitPlaymode();
        }

        sealed class Source : IEquipmentPickupSource
        {
            public EquipmentKind Kind { get; set; }
            public Vector3 Position { get; set; }
            public float Duration => 20;
        }

        static IEnumerator Checks()
        {
            Application.runInBackground = true; AudioListener.volume = 0;
            float until = Time.realtimeSinceStartup + 40;
            while (!(Services.Session is CastlePlaySession) && Time.realtimeSinceStartup < until) yield return null;
            var session = Services.Session as CastlePlaySession;
            Check(session, "Actual Game session initializes");
            if (!session) yield break;
            session.SetRole(false); session.SetMenu(false);
            session.SurvivorBots.AutoFill = false; session.SurvivorBots.Clear();
            var rules = session.Modes.Rules.Copy();
            rules.countdownSeconds = 0; rules.automaticDisasters = false; rules.fallDamage = false; rules.island = IslandRule.Walkable;
            session.Modes.Configure(rules); session.Modes.StartRound();
            yield return new WaitForSeconds(.5f);
            var player = session.Survivor();

            yield return Powerups(session, player);
            yield return Pickups(session, player);
            yield return SuitJets(session, player);
            yield return LobbyDeath();
        }

        static bool StereoReady(Material material, string label)
        {
            var shader = material ? material.shader : null;
            string path = shader ? AssetDatabase.GetAssetPath(shader) : "";
            string source = path.EndsWith(".shader") ? File.ReadAllText(path) : "";
            bool ok = shader && shader.isSupported && source.Contains("multi_compile_instancing") &&
                source.Contains("UNITY_VERTEX_OUTPUT_STEREO") && source.Contains("UNITY_SETUP_INSTANCE_ID");
            Check(ok, label + " shader is supported, from Resources and stereo instanced (" + (shader ? shader.name : "none") + ")");
            return ok;
        }

        static void InView(Renderer renderer, Camera camera, string label)
        {
            bool ok = renderer && renderer.enabled && renderer.gameObject.activeInHierarchy && camera &&
                (camera.cullingMask & (1 << renderer.gameObject.layer)) != 0 &&
                GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), renderer.bounds);
            Check(ok, label + " is enabled, on a layer the active camera draws and inside its view");
        }

        // ------------------------------------------------------------ Q77 powerup screen effects and auras
        static IEnumerator Powerups(CastlePlaySession session, CastleSurvivor player)
        {
            var receiver = (IAffectable)player;
            var speed = Resources.Load<EffectType>("Powerups/Speed2x");
            var jump = Resources.Load<EffectType>("Powerups/Jump3x");
            receiver.Apply(new Effect { type = speed, strength = 1, duration = 12, source = player.gameObject });
            receiver.Apply(new Effect { type = jump, strength = 1, duration = 12, source = player.gameObject });
            yield return Hold(session, player, 25);

            var hud = player.GetComponent<PowerupHud>();
            var body = player.GetComponent<CandyStaminaHud>();
            Check(hud && hud.Showing, "Desktop: holographic powerup screen animation shows");
            Check(body && body.Showing, "Desktop: coloured powerup vignette (body feedback tint) shows");
            Check(CandyPowerupAuras.ActiveCount > 0 && CandyPowerupAuras.TryGetStrength(session.Modes.LocalActorId, out var strength) && strength.y > .5f,
                "Aura is active for the local player");
            var ring = Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None).FirstOrDefault(l => l.name == "Jump floor ring" && l.enabled);
            Check(ring, "Jump aura floor ring is drawn");
            if (ring) StereoReady(ring.sharedMaterial, "Aura glow");

            // A survivor bot gets the full third-person aura from its own timers.
            var bots = session.SurvivorBots;
            var spawned = bots.SpawnOne(); yield return new WaitForSeconds(.4f);
            var bot = spawned ? spawned.GetComponent<IAffectable>() : null;
            if (bot != null)
            {
                bot.Apply(new Effect { type = speed, strength = 1, duration = 8, source = spawned });
                yield return new WaitForSeconds(.5f);
                Check(Object.FindObjectsByType<TrailRenderer>(FindObjectsSortMode.None).Any(t => t.name.StartsWith("Speed stream") && t.enabled),
                    "Bot speed aura streams are drawn");
            }
            else Note("No survivor bot spawned; third-person aura not checked");

            // The real VR path (player forced into VR mode; no stereo device in the editor).
            var field = player.GetType().GetField("controlMode");
            var refresh = player.GetType().GetMethod("RefreshMode");
            if (field == null || refresh == null) { Check(false, "VR mode switch found"); yield break; }
            const string Pref = "DeadlyJenga.PreferredControlMode";
            int oldPref = PlayerPrefs.GetInt(Pref, 0);
            var oldMode = field.GetValue(player);
            PlayerPrefs.SetInt(Pref, 0);
            field.SetValue(player, Enum.ToObject(field.FieldType, 2));
            refresh.Invoke(player, null);
            yield return new WaitForSeconds(.5f);
            receiver.Apply(new Effect { type = speed, strength = 1, duration = 8, source = player.gameObject });
            receiver.Apply(new Effect { type = jump, strength = 1, duration = 8, source = player.gameObject });
            yield return Hold(session, player, 25);
            Check(session.IsVR, "Player runs the VR path");
            var camera = session.ActiveCamera;
            foreach (var (renderer, material, label) in new[]
                     { (hud ? hud.VrRenderer : null, hud ? hud.ScreenMaterial : null, "VR holographic powerup screen"),
                       (body ? body.VrRenderer : null, body ? body.ScreenMaterial : null, "VR coloured powerup vignette") })
            {
                InView(renderer, camera, label);
                Check(renderer && camera && renderer.transform.parent == camera.transform, label + " rides on the head camera");
                if (material) StereoReady(material, label);
            }
            Capture(camera, "fx-vr-powerup-screen.png");
            field.SetValue(player, oldMode); refresh.Invoke(player, null);
            PlayerPrefs.SetInt(Pref, oldPref);
            receiver.Remove(speed); receiver.Remove(jump);
            bots.Clear();
            yield return new WaitForSeconds(.3f);
        }

        static IEnumerator Hold(CastlePlaySession session, CastleSurvivor player, int frames)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                session.SetMenu(false); player.InputSuspended = false;
                yield return null;
            }
        }

        // ------------------------------------------------------------ Q25 / Q81 pickups
        static IEnumerator Pickups(CastlePlaySession session, CastleSurvivor player)
        {
            var runtime = (IEquipmentRuntime)session.Modes;
            var forward = Vector3.ProjectOnPlane(session.ActiveCamera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            var spots = new Dictionary<EquipmentKind, Vector3>();
            int n = 0;
            foreach (var kind in new[] { EquipmentKind.Blaster, EquipmentKind.Speed, EquipmentKind.PoweredArmor })
            {
                var at = player.transform.position + forward * 3 + right * (n++ - 1) * 1.6f + Vector3.up * .6f;
                spots[kind] = at;
                Check(runtime.RegisterPickup(new Source { Kind = kind, Position = at }) != 0, kind + " pickup registers");
            }
            yield return new WaitForSeconds(1.2f);

            Transform Visual(Vector3 at) => Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith("Visual - ") && t.name.EndsWith(" pickup"))
                .OrderBy(t => (t.position - at).sqrMagnitude).FirstOrDefault(t => (t.position - at).sqrMagnitude < 1);

            var weapon = Visual(spots[EquipmentKind.Blaster]);
            Check(weapon, "Weapon pickup visual exists");
            if (weapon)
            {
                var shells = weapon.GetComponentsInChildren<Transform>()
                    .Where(t => t.name is "Pickup bubble shell" or "Outer pickup shell" or "Inner pickup shell").ToArray();
                Check(shells.Length == 1, "Weapon pickup has exactly one bubble (found " + shells.Length + ")");
                var lattice = weapon.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Pickup sugar lattice");
                if (shells.Length == 1 && lattice)
                {
                    float outer = shells[0].lossyScale.x * .5f, inner = lattice.lossyScale.x;
                    Check(Mathf.Abs(outer / inner - 1) <= .1f,
                        $"Outer orb matches the holographic lattice within 10% (outer {outer:F3} m, hologram {inner:F3} m)");
                }
                else Check(false, "Outer orb and holographic lattice both present");
            }

            var power = Visual(spots[EquipmentKind.Speed]);
            Check(power, "Speed powerup pickup visual exists");
            if (power)
            {
                var parts = power.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
                Check(parts.Any(r => r.name == "Pickup pad") && parts.Any(r => r.name == "Speed light column") &&
                      parts.Any(r => r is ParticleSystemRenderer), "Powerup spawn aura (pad, light column, sparkles) is drawn");
                Check(parts.All(r => r.sharedMaterial && r.sharedMaterial.shader.isSupported), "Powerup spawn aura shaders are supported");
            }

            var suit = Visual(spots[EquipmentKind.PoweredArmor]);
            Check(suit, "Iron Suit pickup visual exists");
            if (suit)
            {
                var model = suit.Find("Live equipment model");
                int meshes = model ? model.GetComponentsInChildren<MeshRenderer>().Length : 0;
                bool icon = model && model.GetComponent<SpriteRenderer>();
                EquipmentModelData.Parts.TryGetValue(EquipmentKind.PoweredArmor, out var registered);
                Check(meshes > 0 && !icon, $"Iron Suit pickup shows its 3D suit, not the icon (meshes {meshes}, registered parts {registered?.Length ?? -1})");
            }
            Capture(session.ActiveCamera, "fx-pickups.png");
        }

        // ------------------------------------------------------------ Q80 suit thrusters
        static IEnumerator SuitJets(CastlePlaySession session, CastleSurvivor player)
        {
            var runtime = session.Modes;
            var controls = player.GetComponent<CandyEquipment>();
            bool enabled = controls && controls.enabled;
            try
            {
                int pickup = ((IEquipmentRuntime)runtime).RegisterPickup(new Source { Kind = EquipmentKind.PoweredArmor, Position = player.transform.position + Vector3.up * .25f });
                Check(pickup != 0 && runtime.RequestPickup(pickup, true), "Suit is picked up");
                if (controls) controls.enabled = false;
                Check(runtime.RequestEquipment(true, false, false), "Suit is drawn");
                yield return null;
                Check(((IPoweredEquipmentRuntime)runtime).RequestThrust(true), "Thrust accepted");
                yield return null; yield return null;
                var feedback = session.GetComponent<CandyPoweredSuitFeedback>();
                Check(feedback && feedback.ActiveSuits > 0, "Suit jets are active");
                var flames = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                    .Where(r => (r.name == "White-hot exhaust core" || r.name == "Cyan exhaust envelope") && r.enabled && r.gameObject.activeInHierarchy).ToArray();
                Check(flames.Length >= 6, "Three jets each draw an envelope and a core (" + flames.Length + ")");
                Check(flames.All(r => r.sharedMaterial && r.sharedMaterial.shader.name == "Candy Tropical/Fx Glow" && r.sharedMaterial.GetFloat("_Flame") > .5f),
                    "Jets use the soft additive flame shader, not the flat opaque glow");
                if (flames.Length > 0) StereoReady(flames[0].sharedMaterial, "Suit thruster flame");
                Check(Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None).Any(l => l.name == "Tapered exhaust filament" && l.enabled),
                    "Exhaust filaments are drawn");
                var jet = flames.FirstOrDefault(r => r.name == "Cyan exhaust envelope");
                session.SetMenu(false);
                if (jet) CaptureAt(jet.bounds.center + new Vector3(1.4f, -.1f, 1.4f), jet.bounds.center + Vector3.up * .3f, "fx-suit-thrusters.png");
                runtime.RequestEquipment(false, false, false);
            }
            finally { if (controls) controls.enabled = enabled; }
            yield return new WaitForSeconds(.2f);
        }

        // ------------------------------------------------------------ Q43b lobby death overlay
        static IEnumerator LobbyDeath()
        {
            Object.DontDestroyOnLoad(Object.FindFirstObjectByType<FxChecksDriver>().gameObject);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ProjectPath.Find("Lobby.unity"), new LoadSceneParameters(LoadSceneMode.Single));
            float until = Time.realtimeSinceStartup + 40;
            while (!(Services.Session is IslandLobby) && Time.realtimeSinceStartup < until) yield return null;
            var lobby = Services.Session as IslandLobby;
            Check(lobby, "Lobby session initializes");
            if (!lobby) yield break;
            yield return new WaitForSeconds(1.5f);
            Check(MatchRuntime.Current == null, "Lobby has no match runtime (the match-only overlay path cannot fire)");
            var survivor = lobby.Survivor();
            var overlays = Object.FindObjectsByType<CandyDeathOverlay>(FindObjectsSortMode.None).Length;
            var reactions = Object.FindFirstObjectByType<DeadlyJenga.CandyAudio.CandyPlayerReactions>();
            int deathCues = reactions ? reactions.DeathCues : 0;
            survivor.Eliminate(null);
            yield return new WaitForSeconds(.35f);
            int played = reactions ? reactions.DeathCues - deathCues : -1;
            Check(played <= 1, "Lobby death plays at most one death cue from the reactions source (played " + played + ")");
            var canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).FirstOrDefault(c => c.name == "Candy death overlay");
            Check(CandyDeathOverlay.LobbyDeathShowing && canvas && canvas.enabled, "Lobby elimination shows the death overlay");
            Check(Object.FindObjectsByType<CandyDeathOverlay>(FindObjectsSortMode.None).Length == overlays + 1, "Exactly one overlay for one death");
            Capture(lobby.ActiveCamera, "fx-lobby-death.png");
        }

        // ------------------------------------------------------------ stills
        static void Capture(Camera camera, string name)
        {
            if (!camera) return;
            // The batch session reopens the menu (no cursor lock), so close it and hide nearby tablets for the still.
            Services.Session?.SetMenu(false);
            var tablets = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Where(c => c.isRootCanvas && c.renderMode == RenderMode.WorldSpace && c.gameObject.activeSelf &&
                    (c.transform.position - camera.transform.position).sqrMagnitude < 36 && c.name != "Candy death overlay")
                .Select(c => c.gameObject).ToList();
            foreach (var tablet in tablets) tablet.SetActive(false);
            var target = new RenderTexture(1280, 720, 24); var previous = RenderTexture.active; var old = camera.targetTexture;
            try
            {
                camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); pixels.Apply();
                string path = Path.GetFullPath(ProjectPath.Report(name));
                File.WriteAllBytes(path, pixels.EncodeToPNG()); Object.Destroy(pixels);
                File.AppendAllText(Report, "CAPTURE FILE " + path + "\n");
            }
            catch (Exception e) { Note("capture " + name + " failed: " + e.Message); }
            finally
            {
                camera.targetTexture = old; RenderTexture.active = previous; Object.Destroy(target);
                foreach (var tablet in tablets) if (tablet) tablet.SetActive(true);
            }
        }

        static void CaptureAt(Vector3 eye, Vector3 target, string name)
        {
            var go = new GameObject("Fx capture camera"); var camera = go.AddComponent<Camera>(); camera.enabled = false;
            camera.nearClipPlane = .02f; camera.fieldOfView = 50; camera.transform.position = eye; camera.transform.LookAt(target);
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.allowXRRendering = false;
            Capture(camera, name); Object.Destroy(go);
        }
    }

    public sealed class FxChecksDriver : MonoBehaviour { }
}
