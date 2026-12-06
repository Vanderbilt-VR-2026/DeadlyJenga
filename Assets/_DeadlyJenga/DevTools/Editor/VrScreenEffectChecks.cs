using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q97: sprint, low stamina, low health and powerup screen effects in the player's real VR path
    // (PC-simulated headset and controllers; the editor has no stereo device). Each effect must be a mesh on the
    // head camera, drawn by a stereo-instanced shader, actually visible in that camera's picture, kept inside the
    // lens area, and animated. One still per effect goes to Logs/Validation.
    [InitializeOnLoad]
    public static class VrScreenEffectChecks
    {
        const string Key = "VrScreenEffectChecks";
        const string Pref = "DeadlyJenga.PreferredControlMode";
        const int MapWidth = 320, MapHeight = 180;
        static int checks, errors; static bool failed;
        static string Report => ProjectPath.Report("VrScreenEffectChecks.txt");
        static bool focusChanged;
        static UnityEngine.InputSystem.InputSettings.BackgroundBehavior oldBackground;
        static UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode oldEditorInput;

        static VrScreenEffectChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    checks = errors = 0; failed = false; Application.logMessageReceived += Log;
                    EditorApplication.delayCall += () =>
                    {
                        var go = new GameObject("VR screen effect validation"); Object.DontDestroyOnLoad(go);
                        go.AddComponent<VrScreenEffectChecksDriver>().StartCoroutine(Guard());
                    };
                }
                if (state == PlayModeStateChange.EnteredEditMode) Restore();
            };
        }

        [MenuItem("Tools/Deadly Jenga/Validation/Check VR Screen Effects (Q97)")]
        public static void Run() => Start(false);

        public static void RunHealth() => Start(true);

        static void Start(bool healthOnly)
        {
            SessionState.SetBool(Key + "HealthOnly", healthOnly);
            SessionState.SetBool(Key + "Lobby", MatchSetup.FromLobby);
            SessionState.SetBool(Key + "Local", MatchSetup.StartLocalSession);
            SessionState.SetInt(Key + "Pref", PlayerPrefs.GetInt(Pref, -1));
            SessionState.SetBool(Key, true);
            MatchSetup.FromLobby = false; MatchSetup.StartLocalSession = false;
            MatchSetup.ModeId = "demo"; MatchSetup.MapId = "castle"; MatchSetup.BotTarget = 0; MatchSetup.HandCount = 0;
            string scope = healthOnly ? "Q97 VR health damage and recovery. " :
                "Q97 VR screen effects: sprint, low stamina, low health, speed and jump powerups. ";
            File.WriteAllText(Report, scope +
                "Real Game.unity Play Mode in the PC-simulated VR path (no stereo device).\n");
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void Restore()
        {
            Application.logMessageReceived -= Log; SessionState.SetBool(Key, false);
            MatchSetup.FromLobby = SessionState.GetBool(Key + "Lobby", false);
            MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
            int pref = SessionState.GetInt(Key + "Pref", -1);
            if (pref < 0) PlayerPrefs.DeleteKey(Pref); else PlayerPrefs.SetInt(Pref, pref);
            PlayerPrefs.Save();
            RestoreInput();
        }

        static void AllowUnfocusedInput()
        {
            if (focusChanged) return;
            var settings = UnityEngine.InputSystem.InputSystem.settings;
            oldBackground = settings.backgroundBehavior; oldEditorInput = settings.editorInputBehaviorInPlayMode; focusChanged = true;
            settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        }

        static void RestoreInput()
        {
            if (!focusChanged) return;
            var settings = UnityEngine.InputSystem.InputSystem.settings;
            settings.backgroundBehavior = oldBackground; settings.editorInputBehaviorInPlayMode = oldEditorInput; focusChanged = false;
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
            if (PcSimulatedVR.Instance) Object.Destroy(PcSimulatedVR.Instance.gameObject);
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
            rules.countdownSeconds = 0; rules.automaticDisasters = false; rules.fallDamage = false;
            rules.island = IslandRule.Walkable; rules.healthEnabled = true; rules.deathEnabled = false;
            session.Modes.Configure(rules); session.Modes.StartRound();
            yield return new WaitForSeconds(.5f);
            var player = session.Survivor();
            var body = player.GetComponent<CandyStaminaHud>();
            var boost = player.GetComponent<PowerupHud>();
            bool healthOnly = SessionState.GetBool(Key + "HealthOnly", false);
            var receiver = (IAffectable)player;
            var speed = Resources.Load<EffectType>("Powerups/Speed2x");
            var jump = Resources.Load<EffectType>("Powerups/Jump3x");

            if (!healthOnly)
            {
                // Desktop first: the same head-camera renderer draws the effect (no separate desktop canvas).
                receiver.Apply(new Effect { type = speed, strength = 1, duration = 6, source = player.gameObject });
                yield return Hold(session, player, 20);
                Check(!player.IsVR, "Desktop pass starts in desktop mode");
                Check(boost && boost.Showing && boost.VrRenderer && boost.VrRenderer.transform.parent == player.ViewCamera.transform,
                    "Desktop powerup effect uses the same head-camera renderer as VR");
                Check(player.GetComponentsInChildren<Canvas>(true).All(c => c.name != "Powerup screen effects" && c.name != "Body feedback - no bars"),
                    "No desktop-only overlay canvas is built for the screen effects");
                receiver.Remove(speed);
                yield return Hold(session, player, 30);
                yield return Auras(session, speed, jump);
            }

            // The real VR path: PC-simulated headset and controllers, player in VR mode.
            AllowUnfocusedInput();
            PcSimulatedVR.Create();
            var field = player.GetType().GetField("controlMode");
            var oldMode = field.GetValue(player);
            PlayerPrefs.SetInt(Pref, 0);
            field.SetValue(player, Enum.ToObject(field.FieldType, 2));
            player.RefreshMode();
            yield return Hold(session, player, 30);
            var camera = player.ViewCamera;
            Check(player.IsVR && session.IsVR, "Player runs the VR path");
            Check(camera && camera.isActiveAndEnabled && session.ActiveCamera == camera, "The VR head camera is the session's active camera");
            Note($"VR head camera '{(camera ? camera.name : "none")}' fov {(camera ? camera.fieldOfView : 0):F1} aspect {(camera ? camera.aspect : 0):F2} near {(camera ? camera.nearClipPlane : 0):F3}");

            if (healthOnly)
            {
                yield return LowHealth(session, player, body, true);
                field.SetValue(player, oldMode);
                player.RefreshMode();
                yield break;
            }

            yield return Sprint(session, player, body);

            yield return Measure("speed-powerup", session, player, () => boost ? boost.VrRenderer : null,
                () => receiver.Apply(new Effect { type = speed, strength = 1, duration = 20, source = player.gameObject }),
                null, () => receiver.Remove(speed));
            yield return Measure("jump-powerup", session, player, () => boost ? boost.VrRenderer : null,
                () => receiver.Apply(new Effect { type = jump, strength = 1, duration = 20, source = player.gameObject }),
                null, () => receiver.Remove(jump));
            yield return Measure("powerup-vignette", session, player, () => body ? body.VrRenderer : null,
                () => { receiver.Apply(new Effect { type = speed, strength = 1, duration = 20, source = player.gameObject });
                        receiver.Apply(new Effect { type = jump, strength = 1, duration = 20, source = player.gameObject }); },
                null, () => { receiver.Remove(speed); receiver.Remove(jump); });

            var grip = typeof(CastleSurvivor).GetProperty("GripRemaining", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            float tunnel = 0;
            yield return Measure("low-stamina", session, player, () => body ? body.VrRenderer : null,
                null, () => { grip.SetValue(player, .12f); if (body) tunnel = Mathf.Max(tunnel, body.Opacity); }, () => grip.SetValue(player, 1f));
            Check(tunnel > .5f, $"Low stamina drives the tunnel (opacity {tunnel:F2})");

            yield return LowHealth(session, player, body);

            field.SetValue(player, oldMode);
            player.RefreshMode();
        }

        // Q93: a survivor bot's full third-person aura: every part drawn, wide enough and not additive-only.
        static IEnumerator Auras(CastlePlaySession session, EffectType speed, EffectType jump)
        {
            var spawned = session.SurvivorBots.SpawnOne();
            yield return new WaitForSeconds(.4f);
            var bot = spawned ? spawned.GetComponent<IAffectable>() : null;
            if (bot == null) { Note("No survivor bot spawned; third-person aura not checked"); yield break; }
            bot.Apply(new Effect { type = speed, strength = 1, duration = 10, source = spawned });
            bot.Apply(new Effect { type = jump, strength = 1, duration = 10, source = spawned });
            float until = Time.realtimeSinceStartup + 3;
            TrailRenderer[] streams = null; LineRenderer[] lines = null; ParticleSystem sparks = null;
            while (Time.realtimeSinceStartup < until)
            {
                // Keep the bot moving so its foot sparks have ground speed.
                spawned.transform.position += spawned.transform.forward * Time.deltaTime * 3;
                var roots = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "Powerup aura").ToArray();
                streams = roots.SelectMany(r => r.GetComponentsInChildren<TrailRenderer>()).Where(t => t.enabled).ToArray();
                lines = roots.SelectMany(r => r.GetComponentsInChildren<LineRenderer>()).Where(l => l.enabled).ToArray();
                sparks = roots.SelectMany(r => r.GetComponentsInChildren<ParticleSystem>())
                    .FirstOrDefault(p => p.particleCount > 0 || p.emission.rateOverTime.constant > 0);
                if (streams.Length >= 4 && lines.Count(l => l.name.StartsWith("Jump spiral")) >= 3 && sparks) break;
                yield return null;
            }
            Check(streams != null && streams.Length >= 4, $"Speed aura draws its four wind streams ({streams?.Length ?? 0})");
            Check(lines != null && lines.Count(l => l.name.StartsWith("Jump spiral")) >= 3, "Jump aura draws its three spiral ribbons");
            Check(lines != null && lines.Any(l => l.name == "Jump floor ring"), "Jump aura draws its floor ring");
            Check(sparks, "Speed aura kicks up foot sparks while moving");
            var glow = streams?.FirstOrDefault()?.sharedMaterial;
            Check(glow && glow.GetFloat("_Body") > .3f, "Aura glow also covers what is behind it, so it reads without bloom on Quest");
            Check(streams != null && streams.All(t => t.widthMultiplier >= CandyPowerupAuras.StreamWidth * .5f * .99f) &&
                lines.Where(l => l.name.Contains("ring")).All(l => l.widthMultiplier >= CandyPowerupAuras.RingWidth * .99f) &&
                lines.Where(l => l.name.StartsWith("Jump spiral")).All(l => l.widthMultiplier >= CandyPowerupAuras.SpiralWidth * .5f * .99f),
                "Aura ribbons and rings use the wider Quest-readable widths");
            if (glow) StereoReady(glow, "Aura glow", false);
            var body = spawned.transform;
            var cameraGo = new GameObject("Aura capture camera"); var view = cameraGo.AddComponent<Camera>(); view.enabled = false;
            view.nearClipPlane = .02f; view.fieldOfView = 50;
            view.transform.position = body.position + body.forward * 2.6f + Vector3.up * 1.4f; view.transform.LookAt(body.position + Vector3.up * .8f);
            cameraGo.AddComponent<UniversalAdditionalCameraData>().allowXRRendering = false;
            Capture(view, "vrfx-aura-bot.png");
            Object.Destroy(cameraGo);
            session.SurvivorBots.Clear();
            yield return new WaitForSeconds(.3f);
        }

        static IEnumerator Sprint(CastlePlaySession session, CastleSurvivor player, CandyStaminaHud body)
        {
            const string SprintHold = "SurvivorVR.SprintHold";
            var sim = PcSimulatedVR.Instance;
            var requested = typeof(CastleSurvivor).GetProperty("SprintRequested", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            bool forced = false;
            var home = player.transform.position;
            var homeTurn = player.transform.rotation;
            int previousSprintHold = PlayerPrefs.GetInt(SprintHold, -1);
            // Match the existing arena collision fixture's flat course away from the tower.
            var start = new Vector3(150, 10.06f, 150);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "VR sprint check floor";
            floor.layer = Layers.Surface;
            floor.transform.position = new Vector3(150, 9, 150);
            floor.transform.localScale = new Vector3(70, 2, 70);
            // Cargo still applies its sand rule in Demo. A static Surface floor is treated as exposed sand.
            var support = floor.AddComponent<Rigidbody>();
            support.isKinematic = true;
            bool OnCourse() => player.Grounded && player.StandingBody == support && !player.Sinking;
            bool SprintingOnCourse() => OnCourse() && player.IsVR && player.StatusText == "SPRINTING";
            bool OtherChannelsClear()
            {
                var material = body ? body.ScreenMaterial : null;
                if (!material) return true;
                var state = material.GetVector("_State");
                const float tolerance = .02f;
                return state.x < tolerance && state.y < tolerance && state.w < tolerance &&
                    material.GetVector("_Powerups").sqrMagnitude < tolerance * tolerance &&
                    material.GetFloat("_Recovery") < tolerance && material.GetFloat("_Impact") < tolerance;
            }

            void Drive()
            {
                if (sim) { sim.TestMove = Vector2.up; sim.TestSprint = true; }
                if (forced && !player.SprintRequested) requested.SetValue(player, true);
            }

            try
            {
                PlayerPrefs.SetInt(SprintHold, 1);
                Physics.SyncTransforms();
                ((ITeleportable)player).Teleport(start, Quaternion.identity);
                float until = Time.realtimeSinceStartup + 2f;
                while ((!OnCourse() || !OtherChannelsClear()) && Time.realtimeSinceStartup < until)
                    yield return Hold(session, player, 1);
                bool ready = OnCourse() && OtherChannelsClear();
                Check(ready, $"VR sprint fixture is on its kinematic support with no sinking or other overlay at {player.transform.position}");
                if (!ready) yield break;

                until = Time.realtimeSinceStartup + 2f;
                while (OnCourse() && !SprintingOnCourse() && Time.realtimeSinceStartup < until)
                    yield return Hold(session, player, 1, Drive);
                if (OnCourse() && !SprintingOnCourse())
                {
                    Note("Simulated hold did not request sprint; using the survivor request for the visual check only");
                    forced = true;
                    until = Time.realtimeSinceStartup + 2f;
                    while (OnCourse() && !SprintingOnCourse() && Time.realtimeSinceStartup < until)
                        yield return Hold(session, player, 1, Drive);
                }
                Check(SprintingOnCourse(), $"Survivor sprints in VR on the test course (status '{player.StatusText}')");
                if (!SprintingOnCourse()) yield break;

                float SprintChannel() => body && body.ScreenMaterial ? body.ScreenMaterial.GetVector("_State").z : 0;
                until = Time.realtimeSinceStartup + 1f;
                while (SprintingOnCourse() && SprintChannel() < .8f && Time.realtimeSinceStartup < until)
                    yield return Hold(session, player, 1, Drive);

                int frames = 0, sprintFrames = 0, isolatedFrames = 0;
                float tunnel = SprintChannel();
                void ObserveSprint()
                {
                    Drive();
                    frames++;
                    if (SprintingOnCourse()) sprintFrames++;
                    float sprint = SprintChannel();
                    if (sprint > .5f && OtherChannelsClear()) isolatedFrames++;
                    tunnel = Mathf.Max(tunnel, sprint);
                }

                yield return Measure("sprint", session, player, () => body ? body.VrRenderer : null, null, ObserveSprint,
                    () => { if (sim) { sim.TestMove = Vector2.zero; sim.TestSprint = false; } });
                float distance = Vector3.ProjectOnPlane(player.transform.position - start, Vector3.up).magnitude;
                Check(frames >= 40 && sprintFrames == frames && distance >= 1,
                    $"VR sprint stayed on its support through the captures ({sprintFrames}/{frames} sprint frames, {distance:F1} m)");
                Check(frames >= 40 && isolatedFrames == frames,
                    $"Only the sprint channel was visible during sampling ({isolatedFrames}/{frames}, peak sprint {tunnel:F2})");
            }
            finally
            {
                if (sim) { sim.TestMove = Vector2.zero; sim.TestSprint = false; }
                if (previousSprintHold < 0) PlayerPrefs.DeleteKey(SprintHold);
                else PlayerPrefs.SetInt(SprintHold, previousSprintHold);
                ((ITeleportable)player).Teleport(home, homeTurn);
                Object.Destroy(floor);
            }
            yield return Hold(session, player, 10);
        }

        static IEnumerator LowHealth(CastlePlaySession session, CastleSurvivor player, CandyStaminaHud body, bool checkRecovery = false)
        {
            var runtime = session.Modes;
            MatchPlayerFrame Own() => runtime.Frame?.players.FirstOrDefault(row => row.id == runtime.LocalActorId);
            ((IDamageable)player).Damage(player.MaxHealth * .7f, null);
            yield return Hold(session, player, 15);
            var own = Own();
            float damagedHealth = player.Health;
            bool real = own != null && own.health < .6f && player.Health > 0;
            Check(real, $"Real damage reached the local match frame ({own?.health:F2}) and survivor ({player.Health:F1}/{player.MaxHealth:F1})");
            var material = body ? body.ScreenMaterial : null;
            Check(material && real && Vector4.Distance((Vector4)material.GetColor("_Ink"), (Vector4)own.color) < .01f,
                "Low-health shader uses the local player's color");
            if (!real) yield break;
            yield return Measure("low-health", session, player, () => body ? body.VrRenderer : null, null, null, null, requireAnimation: false);
            if (!checkRecovery) yield break;

            float until = Time.realtimeSinceStartup + player.healthRecoveryDelay + 8;
            while (Time.realtimeSinceStartup < until &&
                (!material || material.GetFloat("_Recovery") < .1f || player.Health <= damagedHealth + .1f))
                yield return null;
            bool healing = material && material.GetFloat("_Recovery") >= .1f && player.Health > damagedHealth + .1f;
            Check(healing, $"Natural gameplay regeneration paints the VR recovery wash (health {player.Health:F1}, wash {(material ? material.GetFloat("_Recovery") : 0):F2})");
            if (healing) Capture(player.ViewCamera, "vrfx-health-recovery.png");
        }

        // SetMenu(false) re-suspends input while the batch editor is unfocused, and suspending
        // input cancels a sprint, so only touch the session when something is actually paused.
        static void Unpause(CastlePlaySession session, CastleSurvivor player)
        {
            if (session.MenuOpen) session.SetMenu(false);
            if (player.InputSuspended) player.InputSuspended = false;
        }

        static IEnumerator Hold(CastlePlaySession session, CastleSurvivor player, int frames, Action each = null)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                Unpause(session, player); each?.Invoke();
                yield return null;
            }
        }

        static IEnumerator Measure(string name, CastlePlaySession session, CastleSurvivor player, Func<MeshRenderer> find,
            Action begin, Action each, Action end, bool requireAnimation = true)
        {
            begin?.Invoke();
            yield return Hold(session, player, 40, each);
            var camera = player.ViewCamera;
            var shell = find();
            var state = shell && shell.sharedMaterial && shell.sharedMaterial.HasProperty("_State") ? shell.sharedMaterial.GetVector("_State") : Vector4.zero;
            Note($"{name}: at measure status '{player.StatusText}' grounded={player.Grounded} pos={player.transform.position} state={state}");
            Check(shell && shell.gameObject.activeInHierarchy && shell.enabled, name + ": effect object is active and its renderer enabled");
            Check(shell && camera && shell.transform.parent == camera.transform, name + ": effect is parented to the VR head camera");
            Check(shell && camera && (camera.cullingMask & (1 << shell.gameObject.layer)) != 0 &&
                GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), shell.bounds),
                name + ": effect is on a layer the head camera draws and inside its view");
            Check(shell && !shell.GetComponentInParent<Canvas>(), name + ": effect is a mesh, not a canvas overlay");
            var material = shell ? shell.sharedMaterial : null;
            StereoReady(material, name);
            Check(material && material.GetVector("_HeadView").z > .5f, name + ": VR uses the head-fixed lens view (not per-eye buffer edges)");
            if (!shell || !camera) { end?.Invoke(); yield break; }

            var first = AlphaMap(camera, shell);
            var later = new List<float[]>();
            foreach (float gap in new[] { .2f, .25f })
            {
                yield return Hold(session, player, 1, each);
                float wait = Time.realtimeSinceStartup + gap;
                while (Time.realtimeSinceStartup < wait) { Unpause(session, player); each?.Invoke(); yield return null; }
                later.Add(AlphaMap(camera, shell));
            }
            float mean = first.Average(), peak = first.Max();
            int changed = 0; float inner = 0, total = 0;
            foreach (var second in later)
            {
                int differs = 0;
                for (int i = 0; i < first.Length; i++) if (Mathf.Abs(first[i] - second[i]) > .02f) differs++;
                changed = Mathf.Max(changed, differs);
            }
            for (int i = 0; i < first.Length; i++)
            {
                int x = i % MapWidth, y = i / MapWidth;
                bool border = x < MapWidth * .05f || x > MapWidth * .95f || y < MapHeight * .05f || y > MapHeight * .95f;
                total += first[i]; if (!border) inner += first[i];
            }
            float changedShare = changed / (float)first.Length;
            Note($"{name}: alpha mean {mean:F3}, peak {peak:F2}, inside the outer 5% border {inner / Mathf.Max(.0001f, total):P0}, animated pixels {changedShare:P2}");
            Check(mean > .004f && peak > .15f, $"{name}: effect is visible in the head camera's picture (mean alpha {mean:F3}, peak {peak:F2})");
            if (requireAnimation) Check(changedShare > .002f, $"{name}: effect alpha animates over time ({changedShare:P2} of pixels changed within 0.45 s)");
            Check(total > 0 && inner / total > .5f, $"{name}: most of the effect sits inside the view, not on the outermost edge");
            Capture(camera, "vrfx-" + name + ".png");
            end?.Invoke();
            yield return Hold(session, player, 30);
        }

        static void StereoReady(Material material, string label, bool overlay = true)
        {
            var shader = material ? material.shader : null;
            string path = shader ? AssetDatabase.GetAssetPath(shader) : "";
            string source = path.EndsWith(".shader") ? File.ReadAllText(path) : "";
            bool ok = shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader) && path.Contains("/Resources/") &&
                source.Contains("multi_compile_instancing") && source.Contains("UNITY_VERTEX_INPUT_INSTANCE_ID") &&
                source.Contains("UNITY_SETUP_INSTANCE_ID") && source.Contains("UNITY_VERTEX_OUTPUT_STEREO") &&
                source.Contains("UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO") && (!overlay || source.Contains("ZTest Always"));
            Check(ok, label + ": shader supports single-pass instanced stereo" + (overlay ? ", draws over the scene" : "") + " and ships from Resources (" +
                (shader ? shader.name : "none") + ")");
            if (overlay) Check(material && material.enableInstancing && material.renderQueue >= 4000,
                label + ": material is instanced and in a late queue (" + (material ? material.renderQueue : 0) + ")");
        }

        // The effect's own alpha in the head camera: draw only the effect over black, then over white.
        internal static float[] AlphaMap(Camera camera, Renderer shell)
        {
            const int Isolated = 31;
            int oldLayer = shell.gameObject.layer, oldMask = camera.cullingMask;
            var oldFlags = camera.clearFlags; var oldColor = camera.backgroundColor; var oldTarget = camera.targetTexture;
            var data = camera.GetUniversalAdditionalCameraData();
            bool oldPost = data.renderPostProcessing;
            var stack = data.cameraStack; var savedStack = stack != null ? stack.ToList() : null;
            var target = new RenderTexture(MapWidth, MapHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var previous = RenderTexture.active;
            var black = new Texture2D(MapWidth, MapHeight, TextureFormat.RGBA32, false, true);
            var white = new Texture2D(MapWidth, MapHeight, TextureFormat.RGBA32, false, true);
            try
            {
                shell.gameObject.layer = Isolated; camera.cullingMask = 1 << Isolated;
                camera.clearFlags = CameraClearFlags.SolidColor; data.renderPostProcessing = false; stack?.Clear();
                camera.targetTexture = target;
                camera.backgroundColor = Color.black; camera.Render();
                RenderTexture.active = target; black.ReadPixels(new Rect(0, 0, MapWidth, MapHeight), 0, 0); black.Apply();
                camera.backgroundColor = Color.white; camera.Render();
                RenderTexture.active = target; white.ReadPixels(new Rect(0, 0, MapWidth, MapHeight), 0, 0); white.Apply();
                var b = black.GetPixels(); var w = white.GetPixels();
                var alpha = new float[b.Length];
                for (int i = 0; i < b.Length; i++)
                    alpha[i] = Mathf.Clamp01(1 - ((w[i].r - b[i].r) + (w[i].g - b[i].g) + (w[i].b - b[i].b)) / 3);
                return alpha;
            }
            finally
            {
                shell.gameObject.layer = oldLayer; camera.cullingMask = oldMask;
                camera.clearFlags = oldFlags; camera.backgroundColor = oldColor; camera.targetTexture = oldTarget;
                data.renderPostProcessing = oldPost;
                if (savedStack != null) { stack.Clear(); stack.AddRange(savedStack); }
                RenderTexture.active = previous;
                Object.Destroy(target); Object.Destroy(black); Object.Destroy(white);
            }
        }

        static void Capture(Camera camera, string name)
        {
            var session = Services.Session;
            if (session?.MenuOpen == true) session.SetMenu(false);
            var tablets = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Where(c => c.isRootCanvas && c.renderMode == RenderMode.WorldSpace && c.gameObject.activeSelf &&
                    (c.transform.position - camera.transform.position).sqrMagnitude < 36)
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
    }

    public sealed class VrScreenEffectChecksDriver : MonoBehaviour { }
}
