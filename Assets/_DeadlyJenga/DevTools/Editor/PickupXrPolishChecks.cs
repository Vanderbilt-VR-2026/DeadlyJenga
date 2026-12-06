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
using DeadlyJenga.Presentation;
using FlyingHand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using GripRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q86 / Q94 / Q95 in the real Game.unity (solo host, desktop editor, then the PC XR simulator).
    // Q95: the weapon bubble hugs its lattice and weapon on desktop and in XR, for station and dropped pickups.
    // Q94: walking into a powerup while armed collects it; the weapon stays and no prompt or button is involved.
    // Q86: in XR the prompt sits just above the pickup, faces the head, and shows about 30 degrees off the gaze.
    [InitializeOnLoad]
    public static class PickupXrPolishChecks
    {
        const string StateKey = "PickupXrPolishChecks";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int checks;
        static bool failed, completed;
        static string Report => ProjectPath.Report("PickupXrPolishChecks.txt");
        static string CaptureFolder => Path.Combine(Path.GetDirectoryName(Report), "PickupXrPolish");
        static CastlePlaySession session;
        static MatchModeRuntime runtime;
        static CastleSurvivor player;

        sealed class Source : IEquipmentPickupSource
        {
            public EquipmentKind Kind { get; set; }
            public Vector3 Position { get; set; }
            public float Duration => 20;
        }

        static PickupXrPolishChecks()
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
                File.AppendAllText(Report, $"COMPLETE checks={checks} failed={failed}. Desktop editor + PC XR simulator; Quest headset and guest not tested.\n");
                int result = failed ? 1 : 0;
                if (!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", "")))
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", result.ToString());
                }
                else if (Application.isBatchMode) EditorApplication.Exit(result);
            };
        }

        [MenuItem("Tools/Deadly Jenga/Validation/Check Pickup XR Polish")]
        public static void Run()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save edited scenes first.");
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "Pickup XR polish: Q86 prompt, Q94 powerups, Q95 weapon bubble (Game.unity Play Mode, solo host)\n");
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
            if (PcSimulatedVR.Instance) Object.Destroy(PcSimulatedVR.Instance.gameObject);
            EditorApplication.ExitPlaymode();
        }

        // ---------- runtime helpers ----------

        static Dictionary<string, EquipmentState> Table() =>
            (Dictionary<string, EquipmentState>)typeof(MatchModeRuntime).GetField("equipment", Any).GetValue(runtime);

        static EquipmentKind Held() => runtime.EquipmentFor(runtime.LocalActorId)?.kind ?? EquipmentKind.None;

        static void EmptySlot()
        {
            Table().Remove(runtime.LocalActorId);
            typeof(MatchModeRuntime).GetMethod("PublishEquipment", Any).Invoke(runtime, null);
        }

        static void ClearPickups()
        {
            ((List<EquipmentPickup>)typeof(MatchModeRuntime).GetField("pickups", Any).GetValue(runtime)).Clear();
            typeof(MatchModeRuntime).GetMethod("PublishEquipment", Any).Invoke(runtime, null);
        }

        static int Spawn(EquipmentKind kind, Vector3 point) =>
            runtime.RegisterPickup(new Source { Kind = kind, Position = point });

        static bool PickupExists(int id) => runtime.Frame.pickups.Any(p => p != null && p.id == id);

        static Transform Eye => session.ActiveCamera ? session.ActiveCamera.transform : player.viewCamera.transform;

        // A point `off` degrees from the gaze (tilted down, then turned by `turn`), at a distance the player can
        // reach: 1.0-1.5 m from the feet, above the floor, with a clear line of sight from the eye.
        // Tries every way around the gaze (down first), so a wall or a block on one side does not end the check.
        static bool Spot(float off, float turn, out Vector3 point, out float angle)
        {
            var eye = Eye;
            var tilted = Quaternion.AngleAxis(off, eye.right) * eye.forward;
            int blocked = 0, outOfReach = 0;
            for (int step = 0; step < 12; step++)
            {
                float roll = (step + 1) / 2 * 30 * (step % 2 == 0 ? 1 : -1);
                var direction = Quaternion.AngleAxis(turn, Vector3.up) * (Quaternion.AngleAxis(roll, eye.forward) * tilted);
                angle = Vector3.Angle(eye.forward, direction);
                for (float length = 1.8f; length > .5f; length -= .05f)
                {
                    point = eye.position + direction * length;
                    float feet = (point - player.transform.position).magnitude;
                    if (feet > 1.5f || feet < 1.0f || point.y < player.transform.position.y + .25f) { outOfReach++; continue; }
                    if (LineBlocked(eye.position, point)) { blocked++; continue; }
                    return true;
                }
            }
            Note($"Spot {off}/{turn}: none found (eye {eye.position}, forward {eye.forward}, feet {player.transform.position}, " +
                $"{blocked} blocked, {outOfReach} out of reach)");
            point = Vector3.zero;
            angle = 0;
            return false;
        }

        // Line of sight that ignores the player's own colliders.
        static bool LineBlocked(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            foreach (var hit in Physics.RaycastAll(from, delta.normalized, delta.magnitude,
                (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(player.transform)) return true;
            return false;
        }

        // ---------- what the equipment view drew ----------

        static CandyEquipmentView View => Object.FindFirstObjectByType<CandyEquipmentView>();

        static Transform PickupRoot(int id)
        {
            var view = View;
            if (!view) return null;
            var table = (System.Collections.IDictionary)typeof(CandyEquipmentView).GetField("pickups", Any).GetValue(view);
            if (table == null || !table.Contains(id)) return null;
            var visual = table[id];
            return (Transform)visual.GetType().GetField("root", Any).GetValue(visual);
        }

        static T ViewField<T>(string name) where T : class =>
            View ? typeof(CandyEquipmentView).GetField(name, Any).GetValue(View) as T : null;

        static Transform Find(Transform root, string name) =>
            root ? root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name) : null;

        // The farthest point of the weapon model from the orb centre (mesh bounds corners, so rotation does not inflate it).
        static float WeaponRadius(Transform model, Vector3 center)
        {
            float radius = 0;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                Bounds local;
                if (renderer is SpriteRenderer sprite && sprite.sprite) local = sprite.sprite.bounds;
                else if (renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh) local = filter.sharedMesh.bounds;
                else continue;
                for (int corner = 0; corner < 8; corner++)
                {
                    var p = local.center + Vector3.Scale(local.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    radius = Mathf.Max(radius, (renderer.transform.TransformPoint(p) - center).magnitude);
                }
            }
            return radius;
        }

        // Q95: measures one weapon pickup as drawn this frame.
        static void MeasureBubble(int id, EquipmentKind kind, string pass)
        {
            var root = PickupRoot(id);
            var orb = Find(root, "Weapon pickup orb") ?? Find(root, "Fallback weapon pickup orb");
            var shell = Find(orb, "Pickup bubble shell") ?? Find(orb, "Outer pickup shell");
            var lattice = Find(orb, "Pickup sugar lattice");
            var model = Find(root, "Live equipment model");
            if (!orb || !shell || !model)
            {
                Check(false, $"{pass}: {kind} pickup draws its orb, bubble and model (orb {orb}, shell {shell}, model {model})");
                return;
            }
            float shellRadius = shell.GetComponent<Renderer>().bounds.extents.x;
            float hexRadius = lattice ? lattice.lossyScale.x : 0;
            float weaponRadius = WeaponRadius(model, orb.position);
            float comets = orb.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Pickup comet")
                .Select(t => t.lossyScale.x).DefaultIfEmpty(0).Max();
            var pad = Find(root, "Pickup pad");
            Note($"{pass} {kind}: bubble r={shellRadius:F3} m, lattice (hex) r={hexRadius:F3} m, weapon r={weaponRadius:F3} m, " +
                $"comets r={comets:F3} m, pad d={(pad ? pad.lossyScale.x : 0):F3} m, " +
                $"shell mesh extents {(shell.TryGetComponent<MeshFilter>(out var shellMesh) && shellMesh.sharedMesh ? shellMesh.sharedMesh.bounds.extents.x : 0):F3}");
            // Everything this pickup draws, so any oversized part shows up in the report.
            foreach (var part in root.GetComponentsInChildren<Renderer>(true))
                Note($"    part '{part.name}' ({part.GetType().Name}) world size {part.bounds.size.x:F2} x {part.bounds.size.y:F2} x {part.bounds.size.z:F2}" +
                    $" active={part.gameObject.activeInHierarchy && part.enabled} scale={part.transform.lossyScale.x:F3}");
            if (lattice)
                Check(shellRadius <= hexRadius * 1.25f + .001f, $"{pass}: {kind} bubble ({shellRadius:F2} m) is within the hex extent x1.25 ({hexRadius * 1.25f:F2} m)");
            Check(shellRadius <= weaponRadius + .12f, $"{pass}: {kind} bubble hugs the weapon ({shellRadius:F2} m vs weapon {weaponRadius:F2} m + .12)");
            Check(shellRadius >= weaponRadius * .8f, $"{pass}: {kind} bubble still wraps the weapon ({shellRadius:F2} m vs weapon {weaponRadius:F2} m)");
            Check(comets <= shellRadius * 1.02f, $"{pass}: {kind} comets stay inside the bubble ({comets:F2} m)");
            Check(!pad || pad.lossyScale.x <= shellRadius * 2.4f, $"{pass}: {kind} ground pad stays near the bubble");
        }

        static void Capture(Camera source, Vector3 from, Vector3 at, string name)
        {
            Directory.CreateDirectory(CaptureFolder);
            var camera = source;
            GameObject temporary = null;
            if (!camera)
            {
                temporary = new GameObject("Pickup capture camera");
                camera = temporary.AddComponent<Camera>();
                camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
                camera.fieldOfView = 50;
                camera.nearClipPlane = .02f;
            }
            var texture = new RenderTexture(1280, 800, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            try
            {
                camera.targetTexture = texture;
                camera.Render();
                RenderTexture.active = texture;
                var image = new Texture2D(1280, 800, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                image.Apply();
                string path = Path.Combine(CaptureFolder, name + ".png");
                File.WriteAllBytes(path, image.EncodeToPNG());
                Object.Destroy(image);
                Note("Screenshot " + Path.GetFullPath(path));
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = active;
                texture.Release();
                Object.Destroy(texture);
                if (temporary) Object.Destroy(temporary);
            }
        }

        static IEnumerator Bubbles(string pass)
        {
            ClearPickups();
            EmptySlot();
            var kinds = new[] { EquipmentKind.Blaster, EquipmentKind.RocketLauncher, EquipmentKind.ChainGun,
                EquipmentKind.BoxingGlove, EquipmentKind.StockPistol, EquipmentKind.PoweredArmor };
            var center = player.transform.position + Vector3.up * 3.5f;
            var ids = new int[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                float a = i * Mathf.PI * 2 / kinds.Length;
                ids[i] = Spawn(kinds[i], center + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 2.2f);
            }
            yield return new WaitForSeconds(.4f);
            for (int i = 0; i < kinds.Length; i++) MeasureBubble(ids[i], kinds[i], pass);
            var orb = Find(PickupRoot(ids[0]), "Weapon pickup orb");
            if (orb)
            {
                var side = Vector3.ProjectOnPlane(orb.position - center, Vector3.up).normalized;
                Capture(null, orb.position + side * 1.1f + Vector3.up * .35f, orb.position, pass + "-weapon-orb");
            }

            // The dropped-weapon bubble uses the same sizing.
            ClearPickups();
            EmptySlot();
            Check(runtime.GiveEquipment(EquipmentKind.Blaster), pass + ": fixture equips the Alien Blaster to drop it");
            yield return null;
            Check(((IEquipmentDropRuntime)runtime).RequestDropEquipment(), pass + ": the blaster is dropped");
            yield return new WaitForSeconds(.3f);
            var dropped = runtime.Frame.pickups.FirstOrDefault(p => p != null && p.kind == EquipmentKind.Blaster);
            if (dropped != null)
            {
                MeasureBubble(dropped.id, EquipmentKind.Blaster, pass + " dropped");
                var droppedOrb = Find(PickupRoot(dropped.id), "Weapon pickup orb");
                if (droppedOrb)
                    Capture(null, droppedOrb.position + Vector3.ProjectOnPlane(droppedOrb.position - Eye.position, Vector3.up).normalized * -1.1f +
                        Vector3.up * .45f, droppedOrb.position, pass + "-dropped-orb");
            }
            else Check(false, pass + ": the dropped blaster appears as a pickup");
            ClearPickups();
        }

        // Unsuspends input the way a playing user has it. Returns false when this editor cannot give input focus.
        static IEnumerator Unsuspend(bool[] ready)
        {
            session.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
            player.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
            for (int i = 0; i < 12; i++)
            {
                if (session.MenuOpen) session.SetMenu(false);
                player.InputSuspended = false;
                yield return null;
            }
            yield return new WaitForSeconds(.1f);
            ready[0] = !session.MenuOpen && player.HasInputFocus && !player.InputSuspended;
            if (!ready[0])
                Note($"Input not available: menu={session.MenuOpen} focus={player.HasInputFocus} suspended={player.InputSuspended} " +
                    $"cursor={Cursor.lockState} VR={player.IsVR}");
        }

        // Q94 through the host alone: a power is collected beside a held weapon without a swap.
        static IEnumerator PowerHost()
        {
            ClearPickups();
            EmptySlot();
            Check(runtime.GiveEquipment(EquipmentKind.Blaster), "Q94 host: fixture arms the player with the Alien Blaster");
            yield return null;
            int speed = Spawn(EquipmentKind.Speed, player.transform.position + player.transform.forward * .4f + Vector3.up * .3f);
            Check(!PickupHoldGate.NeedsHold(new EquipmentState { kind = EquipmentKind.Speed, remaining = 10 }),
                "Q94 host: a carried power never needs a held swap");
            // Only announcements made by this pickup count (earlier fixtures may still have a Drop in the frame).
            int announcedBefore = runtime.Frame.equipmentSequence;
            Check(runtime.RequestPickup(speed, false), "Q94 host: an unconfirmed (walk-in) power pickup is accepted while armed");
            yield return new WaitForSeconds(.2f);
            var state = runtime.EquipmentFor(runtime.LocalActorId);
            Check(state.kind == EquipmentKind.Blaster && state.activePower == EquipmentKind.Speed && state.Power == EquipmentKind.Speed &&
                state.PowerSecondsLeft > 15, $"Q94 host: the blaster stays in the slot with speed beside it ({state.kind}, {state.activePower}, {state.PowerSecondsLeft:F1}s)");
            Check(player.PowerupSpeedMultiplier == 2, "Q94 host: the speed effect is applied to the armed player");
            Check(!runtime.Frame.pickups.Any(p => p != null && p.kind == EquipmentKind.Blaster), "Q94 host: no weapon was dropped");
            Check(!runtime.Frame.equipmentActions.Any(a => a.id > announcedBefore && a.action == EquipmentAction.Drop && a.kind == EquipmentKind.Blaster),
                "Q94 host: no Drop is announced for the blaster");
            var snapshot = JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson());
            Check(ModeFrameValidation.Frame(snapshot, Services.World.Blocks.Count), "Q94 host: the weapon + power snapshot validates for guests");
            typeof(MatchModeRuntime).GetMethod("RestoreEquipment", Any).Invoke(runtime, new object[] { snapshot });
            state = runtime.EquipmentFor(runtime.LocalActorId);
            Check(state.kind == EquipmentKind.Blaster && state.activePower == EquipmentKind.Speed, "Q94 host: authority restore keeps both the weapon and the power");
            int pistol = Spawn(EquipmentKind.StockPistol, player.transform.position + player.transform.forward * .4f + Vector3.up * .3f);
            Check(runtime.RequestPickup(pistol, true) && Held() == EquipmentKind.StockPistol &&
                runtime.EquipmentFor(runtime.LocalActorId).activePower == EquipmentKind.Speed, "Q94 host: a weapon swap keeps the running power");
            ClearPickups();
            EmptySlot();
            int jump = Spawn(EquipmentKind.Jump, player.transform.position + player.transform.forward * .4f + Vector3.up * .3f);
            yield return null;
            yield return null;
            // The jump egg bubble is .56 x .98 m (it drew twice that before the sphere-mesh fix).
            var jumpShell = Find(Find(PickupRoot(jump), "Jump pickup"), "Pickup bubble shell");
            if (jumpShell)
            {
                // Scale x mesh size: world bounds of a turned sphere grow (its mesh box rotates), the egg does not.
                var mesh = jumpShell.GetComponent<MeshFilter>().sharedMesh;
                var size = Vector3.Scale(jumpShell.lossyScale, mesh.bounds.size);
                Note($"Jump bubble size {size.x:F2} x {size.y:F2} x {size.z:F2} (scale x mesh size)");
                Check(size.y >= .9f && size.y <= 1.06f && size.x <= .75f, $"Jump: bubble is the .56 x .98 m egg ({size.x:F2} x {size.y:F2} m)");
            }
            else Check(false, "Jump: pickup draws its bubble");
            Check(runtime.RequestPickup(jump, false), "Q94 host: an empty-handed player also collects a power");
            int blaster = Spawn(EquipmentKind.Blaster, player.transform.position + player.transform.forward * .4f + Vector3.up * .3f);
            Check(!PickupHoldGate.NeedsHold(runtime.EquipmentFor(runtime.LocalActorId)) && runtime.RequestPickup(blaster, false) &&
                Held() == EquipmentKind.Blaster && runtime.EquipmentFor(runtime.LocalActorId).activePower == EquipmentKind.Jump,
                "Q94 host: with only a power running, a weapon is a plain pickup and the power keeps going");
            ClearPickups();
            EmptySlot();
            Table().Clear();
            typeof(MatchModeRuntime).GetField("activePowers", Any)?.FieldType.GetMethod("Clear")?.Invoke(
                typeof(MatchModeRuntime).GetField("activePowers", Any).GetValue(runtime), null);
            typeof(MatchModeRuntime).GetMethod("PublishEquipment", Any).Invoke(runtime, null);
        }

        // Q94 through the real CandyEquipment: walking into a power while armed collects it with no prompt or button.
        static IEnumerator PowerWalkIn(string pass, CandyEquipment equipment)
        {
            ClearPickups();
            EmptySlot();
            Check(runtime.GiveEquipment(EquipmentKind.Blaster), pass + ": fixture arms the player with the Alien Blaster");
            yield return new WaitForSeconds(.2f);
            int speed = Spawn(EquipmentKind.Speed, player.transform.position + player.transform.forward * 1.2f + Vector3.up * .3f);
            yield return new WaitForSeconds(.3f);
            bool prompted = equipment.PendingPickup == speed;
            Check(PickupExists(speed) && !prompted, pass + ": a power out of reach is neither collected nor prompted");
            // Walk into it (moved under the feet; no keys or grips are pressed).
            var live = ((List<EquipmentPickup>)typeof(MatchModeRuntime).GetField("pickups", Any).GetValue(runtime)).First(p => p.id == speed);
            live.position = player.transform.position + player.transform.forward * .25f + Vector3.up * .3f;
            float until = Time.realtimeSinceStartup + 2;
            while (PickupExists(speed) && Time.realtimeSinceStartup < until)
            {
                prompted |= equipment.PendingPickup == speed;
                yield return null;
            }
            var state = runtime.EquipmentFor(runtime.LocalActorId);
            Check(!PickupExists(speed), pass + ": walking into the speed powerup collects it without a button");
            Check(state.kind == EquipmentKind.Blaster && state.activePower == EquipmentKind.Speed,
                $"{pass}: the blaster is kept and speed runs beside it ({state.kind} + {state.activePower})");
            Check(!prompted, pass + ": no pickup prompt was shown for the power");
            Check(!runtime.Frame.pickups.Any(p => p != null && p.kind == EquipmentKind.Blaster), pass + ": no weapon was dropped");
            // CandyEquipment applies the effect on its next Update after the frame is published.
            until = Time.realtimeSinceStartup + 1;
            while (player.PowerupSpeedMultiplier != 2 && Time.realtimeSinceStartup < until) yield return null;
            Check(player.PowerupSpeedMultiplier == 2, pass + ": the speed effect is applied");
            ClearPickups();
        }

        // Q86: the prompt in the XR simulator.
        static IEnumerator XrPrompt(CandyEquipment equipment)
        {
            var hold = player.GetComponent<IEquipmentSwapHold>();
            ClearPickups();
            EmptySlot();
            yield return new WaitForSeconds(.2f);
            if (!Spot(30, 0, out var point, out float angle))
            {
                Check(false, "Q86 XR: found a reachable spot 30 degrees off the gaze");
                yield break;
            }
            int blaster = Spawn(EquipmentKind.Blaster, point);
            yield return new WaitForSeconds(.4f);
            Note($"Q86 XR: pickup {angle:F0} degrees off the gaze, {(point - player.transform.position).magnitude:F2} m from the feet, " +
                $"{(point - Eye.position).magnitude:F2} m from the eye");
            Check(equipment.PendingPickup == blaster, $"Q86 XR: a pickup 30 degrees off the gaze takes focus (focus {equipment.PendingPickup}, wanted {blaster})");
            var tag = ViewField<Canvas>("pickupTag");
            var panel = ViewField<RawImage>("pickupTagPanel");
            var action = ViewField<Text>("pickupTagAction");
            Check(tag && tag.enabled, "Q86 XR: the prompt is shown");
            if (tag && tag.enabled && panel)
            {
                var corners = new Vector3[4];
                panel.rectTransform.GetWorldCorners(corners);
                var middle = (corners[0] + corners[1] + corners[2] + corners[3]) * .25f;
                float width = (corners[3] - corners[0]).magnitude;
                var orb = Find(PickupRoot(blaster), "Weapon pickup orb");
                var orbCenter = orb ? orb.position : point;
                float aboveOrb = middle.y - orbCenter.y;
                float aboveBottom = corners[0].y - orbCenter.y;
                float aboveSpot = middle.y - point.y;
                float sideways = Vector3.ProjectOnPlane(middle - orbCenter, Vector3.up).magnitude;
                Note($"Q86 XR: prompt centre {aboveOrb:F2} m above the weapon (bottom edge {aboveBottom:F2} m, {aboveSpot:F2} m above the pickup point), " +
                    $"{sideways:F2} m toward the viewer, {width:F2} m wide, {(middle - Eye.position).magnitude:F2} m from the eye");
                Check(aboveOrb > 0 && aboveOrb <= .35f, $"Q86 XR: the prompt sits within .35 m above the pickup ({aboveOrb:F2} m)");
                Check(sideways <= .4f, "Q86 XR: the prompt stays beside the pickup, not floating off");
                var facing = Vector3.Angle(tag.transform.forward, middle - Eye.position);
                Check(facing < 12, $"Q86 XR: the prompt faces the head ({facing:F0} degrees)");
                Check(Vector3.Angle(tag.transform.up, Vector3.up) < 35, "Q86 XR: the prompt stays upright");
                Check(width >= .25f && width <= .6f, $"Q86 XR: the prompt is a readable size ({width:F2} m wide)");
                Check(action && action.text.StartsWith("Pick up"), $"Q86 XR: empty slot reads '{action?.text}'");
                Capture(session.ActiveCamera, default, default, "xr-prompt-pickup");
            }

            // Too far off the gaze (about 75 degrees) and out of hand reach: no prompt.
            ClearPickups();
            yield return null;
            if (Spot(30, 75, out var aside, out float asideAngle))
            {
                int far = Spawn(EquipmentKind.Blaster, aside);
                yield return new WaitForSeconds(.3f);
                Check(equipment.PendingPickup != far, $"Q86 XR: a pickup {asideAngle:F0} degrees off the gaze does not take focus");
            }
            else Note("Q86 XR: no clear spot 75 degrees off the gaze; that case was not checked");

            // Armed: the prompt asks for the hold and shows its fill bar.
            ClearPickups();
            Check(runtime.GiveEquipment(EquipmentKind.Blaster), "Q86 XR: fixture arms the player with the Alien Blaster");
            yield return new WaitForSeconds(.3f);
            Spot(30, 0, out point, out angle);
            int pistol = Spawn(EquipmentKind.StockPistol, point);
            yield return new WaitForSeconds(.4f);
            var track = ViewField<Image>("pickupHoldTrack");
            Check(equipment.PendingPickup == pistol && hold.PickupNeedsHold, "Q86 XR: armed focus on the pistol needs a hold");
            Check(tag && tag.enabled && action && action.text.StartsWith("Hold to swap"), $"Q86 XR: armed prompt reads '{action?.text}'");
            Check(track && track.enabled, "Q86 XR: the hold fill bar is shown on the armed prompt");
            if (tag && tag.enabled) Capture(session.ActiveCamera, default, default, "xr-prompt-hold-to-swap");
            Note("Q86 XR: the hold fill grows with a held grip near the pickup; the grip was not pressed in this run (see WeaponHoldSwapChecks for the gate).");
            ClearPickups();
            EmptySlot();
        }

        static IEnumerator NearbyXrGrip(CandyEquipment equipment)
        {
            var simulator = PcSimulatedVR.Instance;
            Check(simulator, "Nearby pickup has the active XR simulator");
            if (!simulator) yield break;
            var savedHead = GripRig.head;
            var savedLeft = GripRig.left;
            var savedRight = GripRig.right;
            GripRig.left = simulator.SimulatedControllerPose(true);
            GripRig.right = simulator.SimulatedControllerPose(false);
            GripRig.head = new Pose(Vector3.up * 1.45f, Quaternion.identity);
            simulator.enabled = false;
            GripRig.Start();

            try
            {
                float deadline = Time.realtimeSinceStartup + 2;
                while (!HybridXRInput.ControllerTracked(false) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                bool tracked = HybridXRInput.ControllerTracked(false);
                Check(tracked, "Unity sees the recorded right controller as tracked in Game input");
                if (!tracked) yield break;

                ClearPickups();
                EmptySlot();
                yield return new WaitForSeconds(.2f);
                var eye = Eye;
                var feet = player.transform.position;
                var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
                int pickupId = 0;
                foreach (float degrees in new[] { 125f, -125f, 155f, -155f, 180f })
                {
                    var spot = feet + Quaternion.AngleAxis(degrees, Vector3.up) * forward * .68f + Vector3.up * .5f;
                    if (LineBlocked(eye.position, spot) || Vector3.Angle(eye.forward, spot - eye.position) < 65 ||
                        Vector3.Distance(player.HandPose(true).position, spot) < .65f ||
                        Vector3.Distance(player.HandPose(false).position, spot) < .65f) continue;
                    pickupId = Spawn(EquipmentKind.Blaster, spot);
                    break;
                }
                Check(pickupId > 0, "Fixture has a clear pickup outside both hand reach and gaze");
                if (pickupId <= 0) yield break;
                yield return new WaitForSeconds(.2f);
                Check(equipment.PendingPickup == pickupId, "Nearby XR pickup takes focus without exact gaze or arm reach");

                GripRig.rightGrip = true;
                deadline = Time.realtimeSinceStartup + 1;
                bool gripArrived = false;
                while (PickupExists(pickupId) && Time.realtimeSinceStartup < deadline)
                {
                    gripArrived |= HybridXRInput.GripHeld(false);
                    yield return null;
                }
                Check(gripArrived || HybridXRInput.GripHeld(false), "Right controller grip arrives through Game input");
                Check(!PickupExists(pickupId) && Held() == EquipmentKind.Blaster,
                    "Relaxed controller grip takes the nearby pickup through the live equipment path");
            }
            finally
            {
                GripRig.Stop();
                GripRig.head = savedHead;
                GripRig.left = savedLeft;
                GripRig.right = savedRight;
                simulator.enabled = true;
                ClearPickups();
                EmptySlot();
            }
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
            var equipment = player.GetComponent<CandyEquipment>();

            // Q95 on desktop.
            yield return Bubbles("Desktop");
            // Q94 through the host.
            yield return PowerHost();

            // Desktop input: PC keeps its precise look (30 degrees off: no prompt) and powers are walked into.
            var ready = new bool[1];
            yield return Unsuspend(ready);
            if (ready[0] && !player.IsVR)
            {
                ClearPickups();
                EmptySlot();
                if (Spot(30, 0, out var point, out float angle))
                {
                    int id = Spawn(EquipmentKind.Blaster, point);
                    yield return new WaitForSeconds(.3f);
                    Check(equipment.PendingPickup != id, $"Desktop keeps its precise aim: a pickup {angle:F0} degrees off the crosshair is not focused");
                }
                yield return PowerWalkIn("Q94 desktop", equipment);
            }
            else File.AppendAllText(Report, "SKIP Desktop input section: this editor cannot give the desktop survivor input focus (pause menu holds input).\n");
            player.InputSuspended = true;

            // The PC XR simulator: the same survivor in VR mode.
            PcSimulatedVR.Create();
            player.controlMode = ControlMode.VR;
            player.RefreshMode();
            yield return new WaitForSeconds(2);
            Check(player.IsVR && session.IsVR, "XR simulator: the survivor plays in VR mode");
            if (!player.IsVR) yield break;
            yield return Bubbles("XR");
            yield return Unsuspend(ready);
            Check(ready[0], "XR simulator: the survivor has input focus");
            if (!ready[0]) yield break;
            yield return XrPrompt(equipment);
            yield return NearbyXrGrip(equipment);
            yield return PowerWalkIn("Q94 XR", equipment);
            player.InputSuspended = true;
            Note("Not verified on a Quest headset: real controller grip, hand-tracking pinch, and how the prompt reads through the lenses.");
        }
    }
}
