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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Hold-to-swap weapon pickups in the real Game.unity (desktop editor, solo host; no headset, no guest).
    // Empty slot: a tap picks up. Armed: a tap never swaps; a held press swaps and leaves the old weapon.
    // Holster and reload keep working afterwards.
    [InitializeOnLoad]
    public static class WeaponHoldSwapChecks
    {
        const string StateKey = "WeaponHoldSwapChecks";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int checks;
        static bool failed, completed;
        static string Report => ProjectPath.Report("WeaponHoldSwapChecks.txt");
        static CastlePlaySession session;
        static MatchModeRuntime runtime;
        static CastleSurvivor player;

        sealed class Source : IEquipmentPickupSource
        {
            public EquipmentKind Kind { get; set; }
            public Vector3 Position { get; set; }
            public float Duration => 20;
        }

        static WeaponHoldSwapChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(StateKey, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    checks = 0;
                    failed = completed = false;
                    EditorApplication.delayCall += () =>
                        Object.FindFirstObjectByType<CastlePlaySession>().StartCoroutine(Guard());
                }
                if (state != PlayModeStateChange.EnteredEditMode) return;
                SessionState.SetBool(StateKey, false);
                MatchSetup.FromLobby = SessionState.GetBool(StateKey + "Lobby", false);
                MatchSetup.StartLocalSession = SessionState.GetBool(StateKey + "Local", false);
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

        [MenuItem("Tools/Deadly Jenga/Validation/Check Weapon Hold Swap")]
        public static void Run()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save edited scenes first.");
            File.WriteAllText(Report, "Weapon hold-to-swap (Game.unity Play Mode, solo host, desktop editor)\n");
            SessionState.SetBool(StateKey + "Lobby", MatchSetup.FromLobby);
            SessionState.SetBool(StateKey + "Local", MatchSetup.StartLocalSession);
            SessionState.SetBool(StateKey, true);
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

        static Dictionary<string, EquipmentState> Table() =>
            (Dictionary<string, EquipmentState>)typeof(MatchModeRuntime).GetField("equipment", Any).GetValue(runtime);

        static EquipmentState Live() => Table().TryGetValue(runtime.LocalActorId, out var state) ? state : null;
        static EquipmentKind Held() => runtime.EquipmentFor(runtime.LocalActorId)?.kind ?? EquipmentKind.None;

        static void EmptySlot()
        {
            Table().Remove(runtime.LocalActorId);
            typeof(MatchModeRuntime).GetMethod("PublishEquipment", Any).Invoke(runtime, null);
        }

        static Vector3 InFront() => player.transform.position + player.transform.forward * .6f + Vector3.up * .2f;

        static int Spawn(EquipmentKind kind) => runtime.RegisterPickup(new Source { Kind = kind, Position = InFront() });

        static bool PickupExists(int id) => runtime.Frame.pickups.Any(p => p != null && p.id == id);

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

            var equipment = player.GetComponent<CandyEquipment>();
            var hold = player.GetComponent<IEquipmentSwapHold>();
            Check(equipment != null && hold != null, "The survivor exposes IEquipmentSwapHold for Presentation");

            // 1. The gate on its own, frame by frame (same rule the VR grip and desktop E use).
            GateRules();

            // 2. Gate decisions feed the real authoritative runtime (the command TakeFocusedPickup sends).
            EmptySlot();
            yield return null;
            Check(!PickupHoldGate.NeedsHold(runtime.EquipmentFor(runtime.LocalActorId)), "An empty slot needs no hold");
            var gate = new PickupHoldGate();
            int blaster = Spawn(EquipmentKind.Blaster);
            float t = 100;
            bool take = gate.Step(blaster, PickupHoldGate.NeedsHold(runtime.EquipmentFor(runtime.LocalActorId)), true, false, t);
            Check(take, "Empty slot: a tap takes the pickup on its press frame");
            Check(take && runtime.RequestPickup(blaster, true) && Held() == EquipmentKind.Blaster, "Empty slot: the tap equips the Alien Blaster");
            yield return null;

            int pistol = Spawn(EquipmentKind.StockPistol);
            bool armedHold = PickupHoldGate.NeedsHold(runtime.EquipmentFor(runtime.LocalActorId));
            Check(armedHold, "Armed: the pickup needs a hold");
            bool tapTook = gate.Step(pistol, armedHold, true, true, t) | gate.Step(pistol, armedHold, false, true, t + .1f) |
                gate.Step(pistol, armedHold, false, false, t + .15f) | gate.Step(pistol, armedHold, false, false, t + .8f);
            Check(!tapTook && Held() == EquipmentKind.Blaster && PickupExists(pistol), "Armed: a tap never swaps (blaster kept, pistol still on the ground)");

            bool early = gate.Step(pistol, armedHold, true, true, t + 1) | gate.Step(pistol, armedHold, false, true, t + 1.3f);
            float midway = gate.Progress;
            bool done = gate.Step(pistol, armedHold, false, true, t + 1 + PickupHoldGate.HoldSeconds + .01f);
            Check(!early && midway > .5f && midway < 1 && done, $"Armed: a {PickupHoldGate.HoldSeconds}s hold completes (progress at .3s {midway:F2})");
            var pistolPoint = runtime.Frame.pickups.First(p => p.id == pistol).position;
            Check(done && runtime.RequestPickup(pistol, true), "Armed: the held swap is accepted by the host without holstering");
            yield return null;
            var live = Live();
            Check(live != null && live.kind == EquipmentKind.StockPistol && live.drawn, "Armed: the stock pistol is equipped and drawn");
            var dropped = runtime.Frame.pickups.FirstOrDefault(p => p != null && p.kind == EquipmentKind.Blaster &&
                (p.position - pistolPoint).sqrMagnitude < .25f);
            Check(dropped != null, "Armed: the old Alien Blaster is left at the pickup spot");
            Check(runtime.Frame.equipmentActions.Any(a => a.action == EquipmentAction.Drop && a.kind == EquipmentKind.Blaster) &&
                runtime.Frame.equipmentActions.Any(a => a.action == EquipmentAction.Swap && a.kind == EquipmentKind.StockPistol),
                "Armed: the host announces Drop (blaster) and Swap (pistol) for audio and network copies");
            Check(!gate.Step(dropped?.id ?? 0, true, false, true, t + 3), "Still holding after a swap does not swap back");

            CheckGuestPickupRetry();

            // 3. The real CandyEquipment with a test keyboard (E = pickup, V = holster).
            yield return RealInput(equipment, hold);

            // 4. Holster and reload still work (host commands).
            yield return null;
            EmptySlot();
            Check(runtime.GiveEquipment(EquipmentKind.StockPistol), "Fixture equips the stock pistol");
            yield return null;
            Check(runtime.RequestEquipment(false, false, false) && Live()?.drawn == false, "Holster still works");
            Check(runtime.RequestEquipment(true, false, false) && Live()?.drawn == true, "Draw still works");
            yield return new WaitForSeconds(.6f);
            live = Live();
            live.magazineInitialized = true;
            live.rounds = 10;
            live.reloadRemaining = 0;
            Check(((IReloadEquipmentRuntime)runtime).RequestEquipmentReload() && Live().reloadRemaining > 0, "Manual reload still starts");
            var spec = EquipmentSpecifications.Get(EquipmentKind.StockPistol);
            yield return new WaitForSeconds(spec.reloadSeconds + .4f);
            Check(Live().rounds == spec.magazine, $"Reload refills the magazine ({Live().rounds}/{spec.magazine})");
            Note("Bots pick up through the host (unchanged). VR grip hold uses the same gate; not pressed on a headset in this run.");
        }

        static void CheckGuestPickupRetry()
        {
            var position = player.transform.position;
            var rotation = player.transform.rotation;
            int pickup = Spawn(EquipmentKind.DualRifle);
            var previous = Held();
            var root = new GameObject("Guest pickup transport fixture");
            root.SetActive(false);
            try
            {
                var transport = root.AddComponent<CastleFusionSession>();
                var type = typeof(CastleFusionSession);
                type.GetField("modeRuntime", Any).SetValue(transport, runtime);
                var peerType = type.GetNestedType("Peer", Any);
                var peer = Activator.CreateInstance(peerType, true);
                var pending = peerType.GetField("pendingWeaponPickup", Any);
                var request = new MatchModeRuntime.EquipmentCommand { action = "pickup", pickup = pickup, swap = true };
                pending.SetValue(peer, request);
                peerType.GetField("weaponPickupUntil", Any).SetValue(peer, 10.35f);
                var finish = type.GetMethod("TryFinishWeaponPickup", Any);

                player.Teleport(position - player.transform.forward * 4, rotation);
                Physics.SyncTransforms();
                finish.Invoke(transport, new[] { (object)runtime.LocalActorId, peer, 10f });
                Check(pending.GetValue(peer) != null && PickupExists(pickup) && Held() == previous,
                    "A queued guest swap preserves the old weapon while the host pose is out of reach");

                player.Teleport(position, rotation);
                Physics.SyncTransforms();
                finish.Invoke(transport, new[] { (object)runtime.LocalActorId, peer, 10.1f });
                Check(pending.GetValue(peer) == null && !PickupExists(pickup) && Held() == EquipmentKind.DualRifle,
                    "The host commits the queued swap once the actor is within reach");
                int drops = runtime.Frame.pickups.Count(p => p.kind == previous);
                finish.Invoke(transport, new[] { (object)runtime.LocalActorId, peer, 10.2f });
                Check(runtime.Frame.pickups.Count(p => p.kind == previous) == drops,
                    "A finished request does not create a second drop");
            }
            finally
            {
                player.Teleport(position, rotation);
                typeof(CastleFusionSession).GetField("modeRuntime", Any).SetValue(root.GetComponent<CastleFusionSession>(), null);
                Object.Destroy(root);
            }
        }

        static void GateRules()
        {
            var gate = new PickupHoldGate();
            Check(gate.Step(7, false, true, false, 0), "Gate: empty-slot tap takes on the press frame");
            gate.Reset();
            Check(!gate.Step(7, false, false, true, 0), "Gate: empty-slot held button without a new press does nothing");
            bool any = gate.Step(7, true, true, true, 0) | gate.Step(7, true, false, true, .2f) | gate.Step(7, true, false, false, .25f);
            Check(!any && gate.Progress == 0, "Gate: armed tap is cancelled on release");
            any = false;
            for (float time = 1; time < 3; time += .1f) any |= gate.Step(7, true, false, true, time);
            Check(!any, "Gate: a button held from before (no press near the item) never swaps");
            gate.Reset();
            gate.Step(7, true, true, true, 5);
            gate.Step(8, true, false, true, 5.3f);
            Check(gate.Progress == 0 && !gate.Step(8, true, false, true, 5.6f) && gate.Step(8, true, false, true, 5.76f),
                "Gate: focus moving to another item restarts the hold");
            Check(!PickupHoldGate.NeedsHold(new EquipmentState { kind = EquipmentKind.Dagger, builtIn = true }) &&
                !PickupHoldGate.NeedsHold(new EquipmentState { kind = EquipmentKind.Speed }) &&
                PickupHoldGate.NeedsHold(new EquipmentState { kind = EquipmentKind.ChainGun, drawn = false }),
                "Gate: built-in dagger and a running timed power tap (Q94: powers are not in the slot); a holstered weapon needs a hold");
        }

        static IEnumerator RealInput(CandyEquipment equipment, IEquipmentSwapHold hold)
        {
            var saved = InputSystem.settings;
            var savedFlags = saved.hideFlags;
            saved.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var settings = Object.Instantiate(saved);
            settings.hideFlags = HideFlags.HideAndDontSave;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = settings;
            var keys = InputSystem.AddDevice<Keyboard>("Hold swap test keyboard");
            try
            {
                session.SendMessage("OnApplicationFocus", true);
                // A batch editor starts unfocused; the survivor ignores input until it hears focus.
                player.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
                EmptySlot();
                // Clear earlier pickups so only the one under test can take focus.
                foreach (var pickup in runtime.Frame.pickups.Where(p => p != null).ToArray())
                    ((List<EquipmentPickup>)typeof(MatchModeRuntime).GetField("pickups", Any).GetValue(runtime)).RemoveAll(p => p.id == pickup.id);
                int blaster = Spawn(EquipmentKind.Blaster);
                // An unfocused batch editor may have opened the pause menu, which suspends input.
                for (int i = 0; i < 12; i++)
                {
                    if (session.MenuOpen) session.SetMenu(false);
                    player.InputSuspended = false;
                    yield return null;
                }
                yield return new WaitForSeconds(.1f);
                if (session.MenuOpen && Cursor.lockState != CursorLockMode.Locked)
                {
                    // Desktop play reopens the pause menu while the cursor is unlocked, and an unfocused
                    // editor cannot lock it (CastleInputValidation skips its keyboard checks for the same reason).
                    File.AppendAllText(Report, "SKIP Real keyboard E/V section: this editor cannot lock the cursor, so the pause menu holds input. Run interactively for it.\n");
                    yield break;
                }
                if (player.IsVR || equipment.PendingPickup != blaster)
                {
                    var eye = player.viewCamera ? player.viewCamera.transform.position : player.transform.position;
                    var spot = runtime.Frame.pickups.FirstOrDefault(p => p != null && p.id == blaster);
                    Note($"Focus diagnostics: focus={player.HasInputFocus} suspended={player.InputSuspended} alive={player.Alive} " +
                        $"climbing={player.Climbing} menu={Services.Session?.MenuOpen} phase={runtime.Frame.phase} " +
                        $"pickup={(spot == null ? "missing" : (spot.position - player.transform.position).magnitude.ToString("F2") + "m")} " +
                        $"blocked={(spot != null && Physics.Linecast(eye, spot.position, (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore))}");
                    Check(false, $"Real input: the pickup in front is focused (focus {equipment.PendingPickup}, wanted {blaster}, VR {player.IsVR})");
                    yield break;
                }
                Check(!hold.PickupNeedsHold, "Real input: empty slot reports no hold needed");
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.E));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return new WaitForSeconds(.2f);
                Check(Held() == EquipmentKind.Blaster, "Real input: E tap with an empty slot picks up the blaster");

                yield return new WaitForSeconds(.4f);
                int pistol = Spawn(EquipmentKind.StockPistol);
                yield return new WaitForSeconds(.2f);
                Check(equipment.PendingPickup == pistol && hold.PickupNeedsHold, "Real input: armed focus on the pistol needs a hold");
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.E));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return new WaitForSeconds(.6f);
                Check(Held() == EquipmentKind.Blaster && PickupExists(pistol), "Real input: E tap while armed does not swap");

                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.E));
                yield return new WaitForSecondsRealtime(.2f);
                float progress = hold.PickupHoldProgress;
                Check(progress > 0 && progress < 1 && Held() == EquipmentKind.Blaster, $"Real input: holding E shows progress ({progress:F2}) before swapping");
                yield return new WaitForSecondsRealtime(.45f);
                Check(Held() == EquipmentKind.StockPistol && Live()?.drawn == true, "Real input: holding E swaps to the pistol without holstering");
                Check(runtime.Frame.pickups.Any(p => p != null && p.kind == EquipmentKind.Blaster), "Real input: the blaster is left on the ground");
                yield return new WaitForSecondsRealtime(1.4f);
                Check(Held() == EquipmentKind.StockPistol, "Real input: keeping E held does not swap back to the dropped blaster");
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return new WaitForSeconds(.1f);

                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.V));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return new WaitForSeconds(.1f);
                Check(Live()?.drawn == false, "Real input: V still holsters");
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.V));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return new WaitForSeconds(.1f);
                Check(Live()?.drawn == true, "Real input: V draws again");
            }
            finally
            {
                player.InputSuspended = true;
                InputSystem.RemoveDevice(keys);
                InputSystem.settings = saved;
                saved.hideFlags = savedFlags;
                Object.Destroy(settings);
            }
        }
    }
}
