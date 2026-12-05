using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Modes;
using DeadlyJenga.Presentation;
using FlyingHand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q98 and Q92 in the real Game.unity, once on desktop and once with the emulated XR rig (PcSimulatedVR):
    //  - the Chaingun readout never shows a number, heat drops during a pause before overheat,
    //    firing is locked after overheat until it cools, and a bot obeys the same host rules;
    //  - the Storm Axe blade arcs and wielder current are on, enabled, and use the Resources energy shader
    //    that ships in the Android build. The XR pictures also render with the Mobile (Quest) quality level.
    // Emulated devices are not a headset. Saves nothing.
    [InitializeOnLoad]
    public static class ChaingunHeatAxeArcChecks
    {
        const string Key = "ChaingunHeatAxeArcChecks";
        const string ModePref = "DeadlyJenga.PreferredControlMode", SeenPref = "DeadlyJenga.MovementTutorialSeen.VR";
        static int checks, errors;
        static bool failed, completed;
        static string Report => ProjectPath.Report("ChaingunHeatAxeArcs.txt");
        static string ShotFolder => Path.GetFullPath(ProjectPath.Report("ChaingunHeatAxeArcs"));

        static ChaingunHeatAxeArcChecks() => EditorApplication.playModeStateChanged += Changed;

        [MenuItem("Tools/Deadly Jenga/Validation/Check Chaingun Heat and Storm Axe Arcs (Q98, Q92)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save edited scenes first.");
            Directory.CreateDirectory(ShotFolder);
            File.WriteAllText(Report, "Q98 Chaingun heat-only readout and cooling, Q92 Storm Axe arcs. Game.unity, desktop then emulated XR. No physical Quest claim.\n");
            foreach (var key in new[] { ModePref, SeenPref })
            {
                SessionState.SetInt(Key + key, PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : -1);
            }
            // Auto-detect lets the run force VR later; the VR movement tutorial stays out of the way.
            PlayerPrefs.DeleteKey(ModePref);
            PlayerPrefs.SetInt(SeenPref, 1);
            PlayerPrefs.Save();
            SessionState.SetBool(Key + "Lobby", MatchSetup.FromLobby);
            SessionState.SetBool(Key + "Local", MatchSetup.StartLocalSession);
            MatchSetup.FromLobby = false; MatchSetup.StartLocalSession = false;
            MatchSetup.MapId = "castle"; MatchSetup.ModeId = "demo"; MatchSetup.BotTarget = 0; MatchSetup.HandCount = 0;
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void Changed(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                checks = errors = 0; failed = completed = false;
                Application.logMessageReceived += Log;
                EditorApplication.delayCall += () => Object.FindFirstObjectByType<CastlePlaySession>().StartCoroutine(Guard());
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            Application.logMessageReceived -= Log;
            SessionState.SetBool(Key, false);
            foreach (var key in new[] { ModePref, SeenPref })
            {
                int value = SessionState.GetInt(Key + key, -1);
                if (value < 0) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetInt(key, value);
            }
            PlayerPrefs.Save();
            MatchSetup.FromLobby = SessionState.GetBool(Key + "Lobby", false);
            MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
            failed |= !completed;
            File.AppendAllText(Report, $"COMPLETE checks={checks} runtimeErrors={errors} failed={failed}. Desktop and emulated XR; headset not tested.\n");
            int result = failed || errors > 0 ? 1 : 0;
            if (!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", "")))
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", result.ToString());
            }
            else if (Application.isBatchMode) EditorApplication.Exit(result);
        }

        static void Log(string message, string trace, LogType kind)
        {
            if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert)
            {
                errors++;
                File.AppendAllText(Report, "ERROR " + message + "\n" + trace + "\n");
            }
        }

        static void Line(string text) => File.AppendAllText(Report, text + "\n");

        static void Check(bool pass, string label)
        {
            checks++;
            Line((pass ? "PASS " : "FAIL ") + label);
            if (!pass) failed = true;
        }

        static IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(Test());
            while (stack.Count > 0)
            {
                // An unfocused batch editor opens the pause menu, which would cover the HUD and pictures.
                var open = Services.Session as CastlePlaySession;
                if (open && open.MenuOpen) open.SetMenu(false);
                bool more = false; object value = null; Exception error = null;
                try { more = stack.Peek().MoveNext(); if (more) value = stack.Peek().Current; }
                catch (Exception e) { error = e; }
                if (error != null) { failed = true; Line("FAIL " + error); break; }
                if (!more) { stack.Pop(); continue; }
                if (value is IEnumerator child) { stack.Push(child); continue; }
                yield return value;
            }
            completed = !failed;
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Test()
        {
            Application.runInBackground = true;
            AudioListener.volume = 0;
            var session = Object.FindFirstObjectByType<CastlePlaySession>();
            float until = Time.realtimeSinceStartup + 30;
            while ((session.Player == null || session.Modes == null) && Time.realtimeSinceStartup < until) yield return null;
            Check(session.Player != null && session.Modes != null, "Actual Game initializes");
            if (session.Player == null || session.Modes == null) yield break;
            session.SetRole(false); session.SetMenu(false);
            session.SurvivorBots.AutoFill = false; session.SurvivorBots.Clear(); session.HandBots.Clear();
            if (session.Social != null) session.Social.VoiceEnabled = false;
            var runtime = session.Modes;
            var rules = ModeSimulation.Defaults(GameModeKind.Demo);
            rules.countdownSeconds = 0; rules.healthEnabled = true; rules.deathEnabled = false; rules.fallDamage = false;
            rules.friendlyFire = true; rules.island = IslandRule.Walkable;
            runtime.Configure(rules); runtime.StartRound();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Chaingun and axe fixture deck"; floor.layer = Layers.Surface;
            floor.transform.position = new Vector3(150, 9, 150); floor.transform.localScale = new Vector3(70, 2, 70);
            var player = session.Survivor();
            player.Place(new Vector3(150, 10.02f, 150), Quaternion.identity);
            player.InputSuspended = true;
            yield return new WaitForSeconds(.4f);

            Line("== Desktop pass");
            Check(!player.IsVR, "Desktop pass runs without VR");
            yield return Chaingun(session, runtime, player, "desktop");
            yield return BotChaingun(session, runtime);
            yield return StormAxe(session, runtime, player, "desktop", false);

            Line("== Emulated XR pass");
            PcSimulatedVR.Create();
            player.controlMode = ControlMode.VR;
            player.RefreshMode();
            yield return new WaitForSeconds(2);
            Check(player.IsVR && session.IsVR, "XR pass: the survivor is in VR through the emulated rig");
            if (!player.IsVR) yield break;
            player.Place(new Vector3(150, 10.02f, 150), Quaternion.identity);
            player.InputSuspended = true;
            yield return new WaitForSeconds(.4f);
            yield return Chaingun(session, runtime, player, "xr");
            yield return StormAxe(session, runtime, player, "xr", true);
            Object.Destroy(floor);
        }

        // ---------- Q98 Chaingun ----------
        static IEnumerator Chaingun(CastlePlaySession session, MatchModeRuntime runtime, CastleSurvivor player, string pass)
        {
            const EquipmentKind kind = EquipmentKind.ChainGun;
            var spec = EquipmentSpecifications.Get(kind);
            Check(runtime.GiveEquipment(kind) && runtime.EquipmentFor(runtime.LocalActorId).drawn, pass + ": Chaingun equips drawn");
            yield return new WaitForSeconds(.5f);
            // One frame lets the guard close a re-opened pause menu and the HUD canvas come back before sampling.
            yield return null;
            var held = (IHeldEquipmentRuntime)runtime;
            var up = new Pose(player.ViewPose.position, Quaternion.LookRotation(Vector3.up, Vector3.forward));

            ReadoutNumbers(pass + " drawn and cold");
            // Spin up, then a short burst that stays well below overheat.
            float start = Time.time;
            while (Time.time - start < spec.charge + 3f)
            {
                held.RequestEquipmentTrigger(true, up);
                yield return new WaitForSeconds(.07f);
            }
            var hot = runtime.EquipmentFor(runtime.LocalActorId);
            float heatBefore = Heat(hot);
            Check(hot.reloadRemaining <= 0 && heatBefore > .2f && heatBefore < .9f,
                $"{pass}: a short burst builds heat without overheating (heat {heatBefore:F2})");
            yield return null;
            ReadoutNumbers(pass + " firing");
            float gaugeHot = GaugeWidth();
            Check(gaugeHot > 10, $"{pass}: the HUD heat gauge fills while firing ({gaugeHot:F0}px)");
            yield return Picture(session, $"{pass}-chaingun-1-firing", false);

            held.RequestEquipmentTrigger(false, up);
            yield return new WaitForSeconds(.6f);
            yield return null;
            var paused = runtime.EquipmentFor(runtime.LocalActorId);
            float heatAfter = Heat(paused);
            Check(paused.reloadRemaining <= 0 && !paused.triggerHeld && heatAfter < heatBefore - .1f,
                $"{pass}: heat drops during a pause before overheat ({heatBefore:F2} -> {heatAfter:F2}, no lock)");
            float gaugeCool = GaugeWidth();
            Check(gaugeCool >= 0 && gaugeCool < gaugeHot, $"{pass}: the HUD heat gauge drains during the pause ({gaugeHot:F0} -> {gaugeCool:F0}px)");
            ReadoutNumbers(pass + " cooling");

            // Keep firing until the host locks the gun.
            float deadline = Time.realtimeSinceStartup + 20;
            EquipmentState locked;
            do
            {
                held.RequestEquipmentTrigger(true, up);
                yield return new WaitForSeconds(.07f);
                locked = runtime.EquipmentFor(runtime.LocalActorId);
            }
            while (locked.reloadRemaining <= 0 && Time.realtimeSinceStartup < deadline);
            Check(locked.reloadRemaining > 0 && locked.rounds == 0, pass + ": sustained fire overheats the Chaingun");
            int sequence = runtime.Frame.equipmentSequence;
            float holdUntil = Time.time + .6f;
            while (Time.time < holdUntil)
            {
                held.RequestEquipmentTrigger(true, up);
                yield return new WaitForSeconds(.07f);
            }
            yield return null;
            int lockedShots = Shots(runtime, runtime.LocalActorId, sequence);
            Check(lockedShots == 0 && !runtime.RequestEquipmentAttack(up),
                $"{pass}: firing is locked after overheat (shots while held {lockedShots})");
            ReadoutNumbers(pass + " overheated");
            Check(ReadoutText().Contains("OVERHEATED"), pass + ": the readout says OVERHEATED during the lock");
            yield return Picture(session, $"{pass}-chaingun-2-overheated", false);
            held.RequestEquipmentTrigger(false, up);

            deadline = Time.realtimeSinceStartup + spec.reloadSeconds + 2;
            while (runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining > 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            var cooled = runtime.EquipmentFor(runtime.LocalActorId);
            Check(cooled.reloadRemaining <= 0 && Heat(cooled) < .05f, pass + ": the lock ends once the gun has cooled");
            sequence = runtime.Frame.equipmentSequence;
            start = Time.time;
            while (Time.time - start < spec.charge + .4f)
            {
                held.RequestEquipmentTrigger(true, up);
                yield return new WaitForSeconds(.07f);
            }
            held.RequestEquipmentTrigger(false, up);
            Check(Shots(runtime, runtime.LocalActorId, sequence) > 0, pass + ": the cooled Chaingun fires again");

            string stats = CastleWorldMenu.WeaponWheelStats(kind);
            Check(!stats.Contains("Mag") && !stats.Contains(spec.magazine.ToString()),
                $"{pass}: the tablet weapon card shows no magazine for the Chaingun ('{stats.Replace('\n', ' ')}')");
            runtime.RequestEquipment(false, false, false);
            yield return new WaitForSeconds(.3f);
        }

        static float Heat(EquipmentState state)
        {
            int capacity = EquipmentSpecifications.Get(EquipmentKind.ChainGun).magazine;
            return state.magazineInitialized ? 1 - Mathf.Clamp(state.rounds, 0, capacity) / (float)capacity : 0;
        }

        static int Shots(MatchModeRuntime runtime, string actor, int after) =>
            runtime.Frame.equipmentActions.Count(a => a.id > after && a.kind == EquipmentKind.ChainGun &&
                a.action == EquipmentAction.Shot && a.actor == actor);

        static Text Readout() => Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(text => text.name == "Ammo or mode" && text.isActiveAndEnabled);

        static string ReadoutText() => Readout()?.text ?? "";

        static float GaugeWidth()
        {
            var fill = Object.FindObjectsByType<Image>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(image => image.name == "Heat gauge fill" && image.isActiveAndEnabled);
            return fill ? fill.rectTransform.sizeDelta.x : -1;
        }

        static void ReadoutNumbers(string when)
        {
            var readout = Readout();
            string text = readout ? readout.text : "";
            Check(readout && text.Length > 0 && !text.Any(char.IsDigit),
                $"Chaingun readout shows no ammo number ({when}: '{text}')");
            var texts = Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(t => t.isActiveAndEnabled && (t.name == "Ammo status" || t.name == "Weapon controls"))
                .Select(t => t.text).ToArray();
            Check(texts.All(t => !t.Contains("AMMO") && !t.Contains("RELOAD") && !t.Contains("reload") && !t.Any(char.IsDigit)),
                $"No ammo or reload prompt beside the Chaingun readout ({when}: '{string.Join(" | ", texts).Replace('\n', ' ')}')");
        }

        // A bot reaches the same authority path: heat builds, a pause cools it, overheat locks it.
        static IEnumerator BotChaingun(CastlePlaySession session, MatchModeRuntime runtime)
        {
            var created = session.SurvivorBots.SpawnOne();
            Check(created, "Chaingun bot spawns");
            if (!created) yield break;
            var bot = created.GetComponent<CastleSurvivor>();
            created.GetComponent<CastleBotBrain>().enabled = false;
            bot.InputSuspended = true;
            bot.Place(new Vector3(146, 10.02f, 150), Quaternion.identity);
            yield return new WaitForSeconds(.5f);
            string id = created.GetComponent<IModeActor>()?.ActorId;
            var give = typeof(MatchModeRuntime).GetMethod("GiveEquipmentTo",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            bool given = give != null && (bool)give.Invoke(runtime, new object[] { id, EquipmentKind.ChainGun, false, true });
            var bots = (IBotEquipmentRuntime)runtime;
            Check(given && bots.SetBotWeapon(created, true, false) && runtime.EquipmentFor(id).kind == EquipmentKind.ChainGun &&
                runtime.EquipmentFor(id).drawn, "Bot holds a drawn Chaingun");
            Pose Up() => new Pose(bot.ViewPose.position, Quaternion.LookRotation(Vector3.up, Vector3.forward));

            float start = Time.time;
            while (Time.time - start < EquipmentSpecifications.Get(EquipmentKind.ChainGun).charge + 3f)
            {
                bots.FireBotWeapon(created, Up());
                yield return new WaitForSeconds(.06f);
            }
            float before = Heat(runtime.EquipmentFor(id));
            bots.SetBotWeapon(created, true, false);
            yield return new WaitForSeconds(.6f);
            var paused = runtime.EquipmentFor(id);
            Check(before > .2f && paused.reloadRemaining <= 0 && Heat(paused) < before - .1f,
                $"Bot Chaingun heat drops during a pause before overheat ({before:F2} -> {Heat(paused):F2})");
            float deadline = Time.realtimeSinceStartup + 20;
            while (runtime.EquipmentFor(id).reloadRemaining <= 0 && Time.realtimeSinceStartup < deadline)
            {
                bots.FireBotWeapon(created, Up());
                yield return new WaitForSeconds(.06f);
            }
            Check(runtime.EquipmentFor(id).reloadRemaining > 0 && !bots.FireBotWeapon(created, Up()),
                "Bot Chaingun overheats and the host refuses its shots during the lock");
            bots.SetBotWeapon(created, true, false);
            session.SurvivorBots.Clear();
            yield return new WaitForSeconds(.3f);
        }

        // ---------- Q92 Storm Axe ----------
        static IEnumerator StormAxe(CastlePlaySession session, MatchModeRuntime runtime, CastleSurvivor player, string pass, bool questLook)
        {
            Check(runtime.GiveEquipment(EquipmentKind.LaserAxe) && runtime.EquipmentFor(runtime.LocalActorId).drawn,
                pass + ": Storm Axe equips drawn");
            yield return new WaitForSeconds(.8f);
            var effects = Object.FindFirstObjectByType<CandyArsenalEffects>();
            Check(effects, pass + ": weapon effects are attached to the session");
            if (!effects) yield break;
            var model = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Visual - LaserAxe");
            Check(model && model.gameObject.activeInHierarchy, pass + ": the held Storm Axe model is active");

            int arcsSeen = 0, wielderSeen = 0;
            bool near = true, bright = true;
            float closest = float.MaxValue;
            for (int frame = 0; frame < 20; frame++)
            {
                yield return null;
                var arcs = Lines(effects, "Storm blade arc");
                arcsSeen = Mathf.Max(arcsSeen, arcs.Length);
                var wielder = Lines(effects, "Storm wielder current");
                wielderSeen = Mathf.Max(wielderSeen, wielder.Length);
                // The player's own current must stay on the hands, never across the face.
                var eye = session.ActiveCamera;
                if (eye)
                    foreach (var line in wielder)
                        for (int j = 0; j < line.positionCount; j++)
                            closest = Mathf.Min(closest, Vector3.Distance(line.GetPosition(j), eye.transform.position));
                foreach (var arc in arcs)
                {
                    near &= model && Vector3.Distance(arc.GetPosition(0), model.position) < 1.5f;
                    bright &= arc.startColor.maxColorComponent <= 1 && arc.startColor.a > .9f && arc.startWidth > .004f;
                }
            }
            Check(arcsSeen >= 2, $"{pass}: Storm Axe blade arcs are active and enabled ({arcsSeen} lines)");
            Check(near, pass + ": blade arcs sit on the held axe");
            Check(bright, pass + ": blade arcs are opaque, visible width and need no HDR");
            Check(wielderSeen >= 3, $"{pass}: wielder current shows in axe mode ({wielderSeen} lines)");
            Check(closest > .18f, $"{pass}: the wielder's own current stays off the face (nearest {closest:F2}m from the eye)");
            Check(player.GetComponentsInChildren<MeshFilter>().Any(f => f.sharedMesh && f.sharedMesh.name == "Storm Axe blade current" &&
                f.GetComponent<MeshRenderer>().enabled), pass + ": the exported blade current mesh renders on the held axe");

            var shader = Resources.Load<Shader>("CandyOrdnance");
            var used = Lines(effects, "Storm blade arc").Concat(Lines(effects, "Storm wielder current"))
                .Select(l => l.sharedMaterial ? l.sharedMaterial.shader : null).Distinct().ToArray();
            string path = shader ? AssetDatabase.GetAssetPath(shader) : "";
            Check(shader && used.Length > 0 && used.All(s => s == shader) && shader.isSupported &&
                !ShaderUtil.ShaderHasError(shader) && path.Contains("/Resources/"),
                $"{pass}: arcs use the Android-safe Resources energy shader ({(shader ? shader.name : "missing")}, {path})");

            ClearPickups(runtime);
            yield return new WaitForSeconds(.2f);
            yield return Picture(session, $"{pass}-axe-1-first-person", false);
            yield return Picture(session, $"{pass}-axe-2-observer", true);
            if (questLook)
            {
                int previous = QualitySettings.GetQualityLevel();
                int mobile = Array.IndexOf(QualitySettings.names, "Mobile");
                if (mobile >= 0)
                {
                    QualitySettings.SetQualityLevel(mobile, true);
                    yield return null; yield return null;
                    Line("Quest look: quality level Mobile (no HDR) for the next pictures");
                    yield return Picture(session, $"{pass}-axe-3-first-person-quest-quality", false);
                    yield return Picture(session, $"{pass}-axe-4-observer-quest-quality", true);
                    Check(Lines(effects, "Storm blade arc").Length > 0, pass + ": blade arcs stay on at the Mobile quality level");
                    QualitySettings.SetQualityLevel(previous, true);
                    yield return null;
                }
            }

            Check(runtime.RequestEquipment(true, false, true), pass + ": Storm Axe enters bolt mode");
            yield return new WaitForSeconds(.5f);
            int boltArcs = 0;
            for (int frame = 0; frame < 10; frame++) { yield return null; boltArcs = Mathf.Max(boltArcs, Lines(effects, "Storm blade arc").Length); }
            Check(boltArcs >= 2, $"{pass}: blade arcs stay on in bolt mode ({boltArcs})");
            runtime.RequestEquipment(false, false, false);
            yield return null; yield return null; yield return null;
            Check(Lines(effects, "Storm blade arc").Length == 0 && Lines(effects, "Storm wielder current").Length == 0,
                pass + ": holstering clears blade arcs and wielder current");
            yield return new WaitForSeconds(.3f);
        }

        // Weapons swapped out earlier lie on the deck as pickups; clear them so the pictures show the axe.
        static void ClearPickups(MatchModeRuntime runtime)
        {
            var field = typeof(MatchModeRuntime).GetField("pickups",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            (field?.GetValue(runtime) as List<EquipmentPickup>)?.Clear();
        }

        static LineRenderer[] Lines(Component owner, string prefix) => owner.GetComponentsInChildren<LineRenderer>()
            .Where(line => line.enabled && line.name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();

        // ---------- pictures ----------
        // First person renders the player's own camera with the HUD; the observer looks back at the player.
        static IEnumerator Picture(CastlePlaySession session, string name, bool observer)
        {
            yield return null;
            const int width = 1280, height = 800;
            var eye = session.ActiveCamera;
            if (!eye) { Line("NOTE no active camera for " + name); yield break; }
            var target = new RenderTexture(width, height, 24);
            var old = RenderTexture.active;
            Camera camera = eye;
            GameObject temporary = null;
            var previousTarget = eye.targetTexture;
            var previousRect = eye.rect;
            var overlays = new List<Canvas>();
            try
            {
                if (observer)
                {
                    temporary = new GameObject("Picture observer");
                    camera = temporary.AddComponent<Camera>();
                    camera.CopyFrom(eye);
                    var player = session.Survivor();
                    var focus = player.ViewPose.position - Vector3.up * .25f;
                    var forward = Vector3.ProjectOnPlane(player.ViewPose.rotation * Vector3.forward, Vector3.up).normalized;
                    if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
                    var right = Vector3.Cross(Vector3.up, forward);
                    camera.transform.position = focus + forward * 1.6f + right * .7f + Vector3.up * .15f;
                    camera.transform.rotation = Quaternion.LookRotation(focus - camera.transform.position);
                    camera.fieldOfView = 50;
                    camera.stereoTargetEye = StereoTargetEyeMask.None;
                }
                else
                {
                    foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                        if (canvas.isRootCanvas && canvas.enabled && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                        {
                            overlays.Add(canvas);
                            canvas.renderMode = RenderMode.ScreenSpaceCamera;
                            canvas.worldCamera = eye;
                            canvas.planeDistance = eye.nearClipPlane + .05f;
                        }
                    Canvas.ForceUpdateCanvases();
                }
                camera.targetTexture = target;
                camera.rect = new Rect(0, 0, 1, 1);
                camera.Render();
                RenderTexture.active = target;
                var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory(ShotFolder);
                string file = Path.Combine(ShotFolder, name + ".png");
                File.WriteAllBytes(file, pixels.EncodeToPNG());
                Object.Destroy(pixels);
                Line("CAPTURE FILE " + file);
                Debug.Log("CAPTURE FILE " + file);
            }
            finally
            {
                RenderTexture.active = old;
                foreach (var canvas in overlays) { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null; }
                if (temporary) Object.Destroy(temporary);
                else { eye.targetTexture = previousTarget; eye.rect = previousRect; }
                target.Release();
                Object.Destroy(target);
            }
        }
    }
}
