using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q24 manual reload in the real Game.unity (desktop editor, solo host; no headset, no guest).
    // Partial magazines reload on request, full/holstered/chain gun/melee/loaded rocket are refused,
    // the empty-magazine auto reload still works, and the HUD shows the reload button when ammo is low.
    [InitializeOnLoad]
    public static class ManualReloadChecks
    {
        const string Key = "ManualReloadChecks";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int checks;
        static bool failed, completed;
        static string Report => ProjectPath.Report("ManualReloadChecks.txt");
        static CastlePlaySession session;
        static MatchModeRuntime runtime;
        static CastleSurvivor player;

        static ManualReloadChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    checks = 0;
                    failed = completed = false;
                    EditorApplication.delayCall += () =>
                        Object.FindFirstObjectByType<CastlePlaySession>().StartCoroutine(Guard());
                }
                if (state != PlayModeStateChange.EnteredEditMode) return;
                SessionState.SetBool(Key, false);
                MatchSetup.FromLobby = SessionState.GetBool(Key + "Lobby", false);
                MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
                failed |= !completed;
                File.AppendAllText(Report, $"COMPLETE checks={checks} failed={failed}. Desktop editor; Quest and guest not tested.\n");
                int result = failed ? 1 : 0;
                if (!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", "")))
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", result.ToString());
                }
                else if (Application.isBatchMode) EditorApplication.Exit(result);
            };
        }

        public static void Run()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save edited scenes first.");
            File.WriteAllText(Report, "Q24 manual reload (Game.unity Play Mode, solo host, desktop editor)\n");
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

        static void Check(bool pass, string label)
        {
            File.AppendAllText(Report, (pass ? "PASS " : "FAIL ") + label + "\n");
            checks++;
            if (!pass) failed = true;
        }

        static void Note(string line) => File.AppendAllText(Report, "  " + line + "\n");

        static IEnumerator Guard()
        {
            var run = Checks();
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
            completed = checks > 0;
            EditorApplication.ExitPlaymode();
        }

        // The host's live copy (EquipmentFor only returns a snapshot).
        static EquipmentState Live()
        {
            var table = (Dictionary<string, EquipmentState>)typeof(MatchModeRuntime).GetField("equipment", Any).GetValue(runtime);
            return table.TryGetValue(runtime.LocalActorId, out var state) ? state : null;
        }

        static IEnumerator Arm(EquipmentKind kind, bool alternate = false)
        {
            Check(runtime.GiveEquipment(kind), "Fixture equips " + kind);
            yield return null;
            Check(runtime.RequestEquipment(true, false, alternate), kind + " is drawn" + (alternate ? " in its alternate mode" : ""));
            yield return null;
            var state = Live();
            if (state == null) yield break;
            state.magazineInitialized = true;
            state.rounds = EquipmentSpecifications.Get(kind).magazine;
            state.reloadRemaining = 0;
        }

        static void SetRounds(int rounds)
        {
            var state = Live();
            state.rounds = rounds;
            state.reloadRemaining = 0;
        }

        static IEnumerator Checks()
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

            Check(runtime is IReloadEquipmentRuntime, "The match runtime offers IReloadEquipmentRuntime");
            var reload = (IReloadEquipmentRuntime)runtime;

            // Stock pistol: full refused, partial accepted, refill completes, double request refused.
            yield return Arm(EquipmentKind.StockPistol);
            var spec = EquipmentSpecifications.Get(EquipmentKind.StockPistol);
            Check(!reload.RequestEquipmentReload() && Live().reloadRemaining <= 0, "Full stock pistol refuses a reload");
            SetRounds(10);
            Check(reload.RequestEquipmentReload(), "Stock pistol at 10/24 accepts a manual reload");
            Check(Mathf.Abs(Live().reloadRemaining - spec.reloadSeconds) < .1f,
                $"The normal reload timer starts ({Live().reloadRemaining:F2}s of {spec.reloadSeconds}s)");
            Check(!reload.RequestEquipmentReload(), "A second request during the reload is refused");
            yield return new WaitForSeconds(spec.reloadSeconds + .4f);
            Check(Live().rounds == spec.magazine && Live().reloadRemaining <= 0, $"Reload refills the magazine ({Live().rounds}/{spec.magazine})");

            // HUD: low ammo shows the reload button instead of plain LOW AMMO.
            SetRounds(2);
            yield return new WaitForSeconds(.3f);
            // The HUD's own text helpers (the live canvas can be hidden in a background editor).
            var readout = typeof(DeadlyJenga.Presentation.CandyEquipmentView).GetNestedTypes(Any)
                .FirstOrDefault(t => t.GetMethod("ReloadButton", Any) != null);
            Check(readout != null, "HUD readout has a reload button label");
            if (readout != null)
            {
                var pistol = new EquipmentState { kind = EquipmentKind.StockPistol, drawn = true, rounds = 2, magazineInitialized = true };
                var rocket = new EquipmentState { kind = EquipmentKind.RocketLauncher, drawn = true, rounds = 1, magazineInitialized = true };
                string label = (string)readout.GetMethod("ReloadButton", Any).Invoke(null, new object[] { pistol, spec, false, null });
                string vrLabel = (string)readout.GetMethod("ReloadButton", Any).Invoke(null, new object[] { pistol, spec, true, null });
                string hint = (string)readout.GetMethod("ControlHint", Any).Invoke(null, new object[] { pistol, spec, false });
                string rocketHint = (string)readout.GetMethod("ControlHint", Any).Invoke(null, new object[] { rocket, EquipmentSpecifications.Get(EquipmentKind.RocketLauncher), false });
                Check(label == "U" && vrLabel == "X", $"Reload button reads U on keyboard (R is mode) and X in VR ({label}/{vrLabel})");
                Check((hint.Contains("U reload") || hint.Contains("D-PAD DOWN reload")) && !rocketHint.Contains("reload"), "Control hint lists reload for the pistol, not the rocket: \"" + hint + "\"");
            }
            var caption = Resources.FindObjectsOfTypeAll<Text>().FirstOrDefault(t => t.name == "Ammo status" && t.enabled && t.gameObject.scene.IsValid());
            Note("Live low-ammo caption: \"" + (caption ? caption.text : "HUD hidden in this editor") + "\"");

            // Holstered weapons are refused.
            SetRounds(10);
            runtime.RequestEquipment(false, false, false);
            yield return null;
            Check(!reload.RequestEquipmentReload() && Live().reloadRemaining <= 0, "Holstered weapon refuses a reload");

            // Chain gun stays excluded (Codex's heat system owns it).
            yield return Arm(EquipmentKind.ChainGun);
            SetRounds(50);
            Check(!reload.RequestEquipmentReload() && Live().reloadRemaining <= 0, "Chain gun refuses a manual reload");

            // Chainsaw: saw mode has no magazine to reload; wheel-launcher mode does.
            yield return Arm(EquipmentKind.Chainsaw);
            SetRounds(3);
            Check(!reload.RequestEquipmentReload(), "Chainsaw in saw mode refuses a reload");
            runtime.RequestEquipment(true, false, true);
            yield return new WaitForSeconds(.5f);
            SetRounds(3);
            Check(reload.RequestEquipmentReload(), "Chainsaw in wheel-launcher mode accepts a partial reload");

            // Rocket launcher: only once the lollipop is fired.
            yield return Arm(EquipmentKind.RocketLauncher);
            Check(!reload.RequestEquipmentReload(), "Loaded rocket launcher refuses a reload");
            SetRounds(0);
            Check(reload.RequestEquipmentReload(), "Empty rocket launcher accepts a reload");

            // The automatic empty-magazine reload is unchanged (revolver fire on an empty cylinder).
            yield return Arm(EquipmentKind.SheriffHammer);
            yield return new WaitForSeconds(.9f);
            SetRounds(0);
            var view = player.ViewPose;
            runtime.RequestEquipmentAttack(new Pose(view.position, view.rotation));
            Check(Live().reloadRemaining > 0, "Firing an empty revolver still starts the automatic reload");

            // Client rule and host rule agree for every weapon, mode and ammo level.
            var client = typeof(CandyEquipment).GetMethod("ReloadUseful", Any);
            var host = typeof(MatchModeRuntime).GetMethod("CanReloadManually", Any);
            int mismatches = 0;
            foreach (EquipmentKind kind in Enum.GetValues(typeof(EquipmentKind)))
            foreach (bool alternate in new[] { false, true })
            foreach (int rounds in new[] { 0, 1, EquipmentSpecifications.Get(kind).magazine })
            {
                var state = new EquipmentState { kind = kind, drawn = true, shotgun = alternate, rounds = rounds, magazineInitialized = true };
                if ((bool)client.Invoke(null, new object[] { state }) != (bool)host.Invoke(null, new object[] { state })) mismatches++;
            }
            Check(mismatches == 0, $"Client button rule matches the host rule ({mismatches} mismatches)");
            Note("Bindings: VR off-hand A/X (two controllers), desktop R or U (U where R is mode), gamepad D-pad down. Not pressed in this run.");
        }
    }
}
