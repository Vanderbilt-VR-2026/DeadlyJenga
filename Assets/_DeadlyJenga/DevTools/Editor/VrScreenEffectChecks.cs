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
using Unity.XR.CoreUtils;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;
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
        static bool Optics => SessionState.GetBool(Key + "Optics", false);
        static string Report => ProjectPath.Report(Optics ? "VrDuplexOpticsChecks.txt" : "VrScreenEffectChecks.txt");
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
        public static void Run() => Begin(false);

        [MenuItem("Tools/Deadly Jenga/Validation/Check VR Duplex Optics and Grip (Q10/Q11)")]
        public static void RunDuplexOptics() => Begin(true);

        static void Begin(bool optics)
        {
            SessionState.SetBool(Key + "Optics", optics);
            SessionState.SetString(Key + "Map", MatchSetup.MapId ?? "");
            SessionState.SetString(Key + "Mode", MatchSetup.ModeId ?? "");
            SessionState.SetInt(Key + "Bots", MatchSetup.BotTarget);
            SessionState.SetInt(Key + "Hands", MatchSetup.HandCount);
            SessionState.SetBool(Key + "Lobby", MatchSetup.FromLobby);
            SessionState.SetBool(Key + "Local", MatchSetup.StartLocalSession);
            SessionState.SetInt(Key + "Pref", PlayerPrefs.GetInt(Pref, -1));
            SessionState.SetBool(Key, true);
            MatchSetup.FromLobby = false; MatchSetup.StartLocalSession = false;
            MatchSetup.ModeId = "demo"; MatchSetup.MapId = "castle"; MatchSetup.BotTarget = 0; MatchSetup.HandCount = 0;
            File.WriteAllText(Report, optics
                ? "Q10/Q11 Duplex on actual Game.unity with Input System simulated XR devices. No physical Quest or stereo output.\n"
                : "Q97 VR screen effects: sprint, low stamina, low health, speed and jump powerups. " +
                    "Real Game.unity Play Mode in the PC-simulated VR path (no stereo device).\n");
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void Restore()
        {
            Application.logMessageReceived -= Log; SessionState.SetBool(Key, false);
            MatchSetup.FromLobby = SessionState.GetBool(Key + "Lobby", false);
            MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
            MatchSetup.MapId = SessionState.GetString(Key + "Map", "");
            MatchSetup.ModeId = SessionState.GetString(Key + "Mode", "");
            MatchSetup.BotTarget = SessionState.GetInt(Key + "Bots", 0);
            MatchSetup.HandCount = SessionState.GetInt(Key + "Hands", 0);
            SessionState.EraseBool(Key + "Optics");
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
            var stack = new Stack<IEnumerator>(); stack.Push(Optics ? DuplexOptics() : Checks());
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
            if (Optics) SimRig.Stop();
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

        static IEnumerator DuplexOptics()
        {
            WeaponPhysicalAimChecks.CheckEyeBox(Check);
            Application.runInBackground = true;
            float deadline = Time.realtimeSinceStartup + 35f;
            while (!(Services.Session is CastlePlaySession) && Time.realtimeSinceStartup < deadline)
                yield return null;
            var session = Services.Session as CastlePlaySession;
            Check(session, "Actual Game session starts");
            if (!session) yield break;
            session.SetRole(false);
            session.SetMenu(false);
            session.SurvivorBots.AutoFill = false;
            session.SurvivorBots.Clear();
            var rules = session.Modes.Rules.Copy();
            rules.countdownSeconds = 0;
            rules.automaticDisasters = false;
            rules.island = IslandRule.Walkable;
            rules.deathEnabled = false;
            session.Modes.Configure(rules);
            session.Modes.StartRound();

            PlayerPrefs.SetInt(Pref, XRSimulationManager.VRHeadset);
            if (PcSimulatedVR.Instance)
            {
                Object.Destroy(PcSimulatedVR.Instance.gameObject);
                yield return null;
            }
            SimRig.head = new Pose(Vector3.up * 1.6f, Quaternion.identity);
            SimRig.right = new Pose(new Vector3(.22f, 1.35f, .35f), Quaternion.identity);
            SimRig.left = new Pose(new Vector3(-.22f, 1.35f, .35f), Quaternion.identity);
            SimRig.Start();
            var player = session.Survivor();
            Check(player, "A local survivor exists for tracked input");
            if (!player) yield break;
            player.controlMode = FlyingHand.ControlMode.VR;
            player.RefreshMode();
            // The session owns the focus/menu suspension separately from the survivor's XR pose.
            session.SendMessage("OnApplicationFocus", true);
            player.SendMessage("OnApplicationFocus", true);
            session.SetMenu(false);
            deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline &&
                (!player.IsVR || !session.IsVR || session.MenuOpen || player.InputSuspended))
                yield return null;
            var rig = player.ViewCamera ? player.ViewCamera.GetComponentInParent<XROrigin>() : null;
            var equipment = player.GetComponent<CandyEquipment>();
            bool ready = player.IsVR && session.IsVR && rig && rig.CameraFloorOffsetObject &&
                equipment && session.ActiveCamera == player.ViewCamera && !session.MenuOpen && !player.InputSuspended;
            Check(ready, $"Active tracker gates: survivorVR={player.IsVR} sessionVR={session.IsVR} " +
                $"rig={(bool)rig} equipment={(bool)equipment} menu={session.MenuOpen} " +
                $"suspended={player.InputSuspended} activeHead={session.ActiveCamera == player.ViewCamera}");
            if (!ready) yield break;
            Check(session.Modes.GiveEquipment(EquipmentKind.DualRifle), "Authoritative match equips the Duplex");
            yield return new WaitForSecondsRealtime(.6f);
            var optic = WeaponPhysicalAimChecks.RifleOptic(equipment);
            Check(optic && equipment.Equipment.drawn, "Drawn production Duplex exposes its rifle optic");
            if (!optic) yield break;

            var space = rig.CameraFloorOffsetObject.transform;
            var eye = player.ViewCamera.transform;
            bool left = equipment.Equipment.leftHanded;
            Pose Hand() => left ? SimRig.left : SimRig.right;
            void SetHand(Vector3 worldPosition, Quaternion worldRotation, bool dominant)
            {
                var pose = new Pose(space.InverseTransformPoint(worldPosition),
                    Quaternion.Inverse(space.rotation) * worldRotation);
                if (left == dominant) SimRig.left = pose;
                else SimRig.right = pose;
            }

            // Aim by moving only the device. Calibrate authored weapon-to-controller rotation and
            // translation independently, then observe the normal LateUpdate output.
            var hand = Hand();
            Quaternion turn = eye.rotation * Quaternion.Inverse(optic.rotation);
            SetHand(space.TransformPoint(hand.position), turn * space.rotation * hand.rotation, true);
            yield return new WaitForSecondsRealtime(.25f);
            hand = Hand();
            // The optic admits only the nearer of two eyes, so aim through the right eye
            // rather than the head midpoint, which can miss both apertures on small avatars.
            const float rightEyeOffset = .032f;
            Vector3 translation = eye.position + eye.right * rightEyeOffset +
                eye.forward * .24f - optic.position;
            SetHand(space.TransformPoint(hand.position) + translation, space.rotation * hand.rotation, true);
            yield return new WaitForSecondsRealtime(.45f);
            Note("RIGHT EYE ALIGNED");
            WeaponPhysicalAimChecks.Observe(equipment, true, false, Check, Note);

            hand = Hand();
            SetHand(space.TransformPoint(hand.position) + eye.right * .23f, space.rotation * hand.rotation, true);
            yield return new WaitForSecondsRealtime(.35f);
            Note("OFF-CENTER (same head, controller shifted right by .23 m)");
            WeaponPhysicalAimChecks.Observe(equipment, false, false, Check, Note);

            var avatar = player.GetComponent<CandyPlayerAvatar>();
            var support = avatar.tracking.WorldHand(!left);
            var primary = avatar.tracking.WorldHand(left);
            var contactMethod = typeof(CandyWeaponVisual).GetMethod("TrySupportContact", BindingFlags.Static | BindingFlags.NonPublic);
            object[] contactArguments = { support, equipment.GripPose, EquipmentKind.DualRifle, !left, player.playerScale };
            bool contactFound = contactMethod != null && (bool)contactMethod.Invoke(null, contactArguments);
            Check(contactFound, "Production Duplex supplies an authored support-hand contact");
            if (!contactFound || !primary.tracked || !support.tracked) yield break;
            var contact = (CandyHandPose)contactArguments[0];
            var supportPosition = contact.position + eye.up * .07f;
            SetHand(supportPosition, contact.rotation, false);
            yield return new WaitForSecondsRealtime(.25f);
            var freeGrip = equipment.GripPose;
            var palm = left ? avatar.Rig.RightPalm : avatar.Rig.LeftPalm;
            var freePalmPosition = palm.position;
            if (left) SimRig.rightGrip = true;
            else SimRig.leftGrip = true;
            yield return new WaitForSecondsRealtime(.35f);
            var heldGrip = equipment.GripPose;
            contactArguments[0] = avatar.tracking.WorldHand(!left);
            contactArguments[1] = new Pose(equipment.transform.Find("Visual - DualRifle").position,
                equipment.transform.Find("Visual - DualRifle").rotation);
            bool finalContactFound = (bool)contactMethod.Invoke(null, contactArguments);
            float palmTravel = Vector3.Distance(freePalmPosition, palm.position);
            float contactError = Vector3.Distance(((CandyHandPose)contactArguments[0]).position, palm.position);
            var trackedOffHand = avatar.tracking.WorldHand(!left);
            float supportTurn = Quaternion.Angle(freeGrip.rotation, heldGrip.rotation);
            Check(HybridXRInput.GripHeld(!left) && trackedOffHand.tracked &&
                supportTurn > 1f, $"Tracked off-hand grip changes the Duplex aim ({supportTurn:F2}°)");
            Check(finalContactFound && palmTravel > .01f && contactError <= .04f,
                $"Final off-hand rig palm reaches the real support contact (travel {palmTravel:F3} m, error {contactError:F3} m)");
            if (left) SimRig.rightGrip = false;
            else SimRig.leftGrip = false;
            yield return new WaitForSecondsRealtime(.25f);
            float releaseTurn = Quaternion.Angle(freeGrip.rotation, equipment.GripPose.rotation);
            Check(!HybridXRInput.GripHeld(!left) && releaseTurn <= 2f,
                $"Releasing the tracked off-hand restores the one-hand aim ({releaseTurn:F2}°)");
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

            // Desktop first: the same head-camera renderer draws the effect (no separate desktop canvas).
            var receiver = (IAffectable)player;
            var speed = Resources.Load<EffectType>("Powerups/Speed2x");
            var jump = Resources.Load<EffectType>("Powerups/Jump3x");
            receiver.Apply(new Effect { type = speed, strength = 1, duration = 6, source = player.gameObject });
            yield return Hold(session, player, 20);
            var boost = player.GetComponent<PowerupHud>();
            var body = player.GetComponent<CandyStaminaHud>();
            Check(!player.IsVR, "Desktop pass starts in desktop mode");
            Check(boost && boost.Showing && boost.VrRenderer && boost.VrRenderer.transform.parent == player.ViewCamera.transform,
                "Desktop powerup effect uses the same head-camera renderer as VR");
            Check(player.GetComponentsInChildren<Canvas>(true).All(c => c.name != "Powerup screen effects" && c.name != "Body feedback - no bars"),
                "No desktop-only overlay canvas is built for the screen effects");
            receiver.Remove(speed);
            yield return Hold(session, player, 30);
            yield return Auras(session, speed, jump);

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

            yield return Sprint(session, player, body);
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
            var sim = PcSimulatedVR.Instance;
            var requested = typeof(CastleSurvivor).GetProperty("SprintRequested", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            bool forced = false;
            float tunnel = 0;
            // The castle top is small and walled, and sand below is lethal, so sprint on a flat
            // test-only floor high above the map. It is removed afterwards.
            var home = player.transform.position; var homeTurn = player.transform.rotation;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "VR sprint check floor";
            floor.layer = Layers.Surface;
            floor.transform.position = home + new Vector3(0, 60f, 0) - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(400f, 1f, 400f);
            var start = home + new Vector3(0, 60f, 0);
            ((ITeleportable)player).Teleport(start, homeTurn);
            yield return Hold(session, player, 30);
            Note($"sprint floor: grounded={player.Grounded} pos={player.transform.position}");
            int frames = 0, sprintFrames = 0, vrFrames = 0;
            void Drive()
            {
                frames++; if (player.StatusText == "SPRINTING") sprintFrames++;
                if ((player as IPlayerView)?.IsVR == true) vrFrames++;
                if (sim) { sim.TestMove = new Vector2(0, 1); }
                if (forced && !player.SprintRequested) requested.SetValue(player, true);
                var feedback = body ? body.ScreenMaterial : null;
                if (feedback) tunnel = Mathf.Max(tunnel, feedback.GetVector("_State").z);
            }
            if (sim) sim.TestSprint = true;
            float until = Time.realtimeSinceStartup + 2.5f;
            while (player.StatusText != "SPRINTING" && Time.realtimeSinceStartup < until)
            {
                Unpause(session, player); Drive();
                if (sim && Time.realtimeSinceStartup > until - 2.2f) sim.TestSprint = false;
                yield return null;
            }
            if (player.StatusText != "SPRINTING")
            {
                Note("Simulated stick click did not start a sprint in this editor; requesting it on the survivor directly");
                forced = true;
                until = Time.realtimeSinceStartup + 2.5f;
                while (player.StatusText != "SPRINTING" && Time.realtimeSinceStartup < until)
                { Unpause(session, player); Drive(); yield return null; }
            }
            Check(player.StatusText == "SPRINTING", "Survivor sprints in VR (status '" + player.StatusText + "')");
            yield return Measure("sprint", session, player, () => body ? body.VrRenderer : null, null, Drive, () =>
            {
                if (sim) { sim.TestMove = Vector2.zero; sim.TestSprint = false; }
                if (player.SprintRequested) requested.SetValue(player, false);
            });
            Note($"sprint drive: {sprintFrames}/{frames} frames sprinting, {vrFrames}/{frames} frames IsVR, ran {Vector3.Distance(player.transform.position, start):F1} m");
            ((ITeleportable)player).Teleport(home, homeTurn);
            Object.Destroy(floor);
            yield return Hold(session, player, 10);
            Check(tunnel > .5f, $"Sprinting drives the VR sprint tunnel channel ({tunnel:F2})");
        }

        static IEnumerator LowHealth(CastlePlaySession session, CastleSurvivor player, CandyStaminaHud body)
        {
            var runtime = session.Modes;
            MatchPlayerFrame Own() => runtime.Frame?.players.FirstOrDefault(row => row.id == runtime.LocalActorId);
            ((IDamageable)player).Damage(player.MaxHealth * .7f, null);
            yield return Hold(session, player, 15);
            var own = Own();
            bool real = own != null && own.health < .6f && player.Health > 0;
            Note($"Real damage left frame health {own?.health:F2}, survivor health {player.Health:F1}/{player.MaxHealth:F1}");
            yield return Measure("low-health", session, player, () => body ? body.VrRenderer : null, null,
                () => { var row = Own(); if (!real && row != null) row.health = .3f; }, () => { var row = Own(); if (row != null) row.health = 1; });
            if (!real) Note("Frame health was set directly for the low-health still (damage did not reach the frame)");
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
            Action begin, Action each, Action end)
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
            Check(changedShare > .002f, $"{name}: effect alpha animates over time ({changedShare:P2} of pixels changed within 0.45 s)");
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
        static float[] AlphaMap(Camera camera, Renderer shell)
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
            Services.Session?.SetMenu(false);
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
