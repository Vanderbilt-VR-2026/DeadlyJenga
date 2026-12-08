using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Presentation;
using UnityEditor;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class MarinaBlenderArtCapture
    {
        static void SetCombatInputPreferences(bool prepare)
        {
            foreach (var setting in new[] { (Mode, XRSimulationManager.VRHeadset), (Seen, 1), ("CandyBlaster.LeftHanded", 0) })
            {
                string saved = Key + "CombatInput" + setting.Item1;
                if (prepare) SessionState.SetInt(saved, PlayerPrefs.GetInt(setting.Item1, -1));
                int value = prepare ? setting.Item2 : SessionState.GetInt(saved, -1);
                if (value < 0) PlayerPrefs.DeleteKey(setting.Item1);
                else PlayerPrefs.SetInt(setting.Item1, value);
            }
            if (!prepare) PlayerPrefs.Save();
        }

        static IEnumerator CombatInputChecks()
        {
            Application.runInBackground = true;
            SimRig.head = new Pose(Vector3.up * 1.45f, Quaternion.identity);
            SimRig.left = new Pose(new Vector3(-.3f,1.15f,.28f), Quaternion.identity);
            SimRig.right = new Pose(new Vector3(.3f,1.15f,.28f),Quaternion.identity);
            SimRig.Start();
            var actions = new List<EquipmentActionFrame>();
            var sounds = new List<string>();
            void ActionPlayed(EquipmentActionFrame action) => actions.Add(action);
            void SoundPlayed(CandySound sound, AudioClip clip) => sounds.Add(clip.name);
            ILobbyCombatPracticeActions source = null;
            ILobbyCombatPractice practice = null;
            GameObject targetObject = null;
            try
            {
                float deadline = Time.realtimeSinceStartup + 45f;
                while ((!GameObject.Find("Tutorial Purple - Climb") || Services.Session?.ActiveCamera == null) &&
                    Time.realtimeSinceStartup < deadline) yield return null;
                var lobby = UnityEngine.Object.FindFirstObjectByType<IslandLobby>();
                var player = lobby?.Player as CastleSurvivor;
                var crate = GameObject.Find("Tutorial Purple - Climb");
                Check(lobby && player && crate, "Actual Marina and purple crate initialize");
                if (!lobby || !player || !crate) yield break;
                var equipment = player.GetComponent<CandyEquipment>();
                var tracking = player.GetComponent<CandyTrackingSource>();
                practice = equipment;
                source = equipment;
                if (PcSimulatedVR.Instance) UnityEngine.Object.Destroy(PcSimulatedVR.Instance.gameObject);
                player.controlMode = FlyingHand.ControlMode.VR;
                player.RefreshMode();
                lobby.SendMessage("OnApplicationFocus", true);
                player.SendMessage("OnApplicationFocus", true);
                lobby.SetMenu(false);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                bool Flag(string name) => typeof(IslandLobby).GetField(name, flags)?.GetValue(lobby) is true;
                var arrival = lobby.GetComponent<PlayerSpawnArrival>();
                bool Ready() => lobby.IsVR && player.IsVR && !lobby.MenuOpen && !player.InputSuspended && tracking &&
                    player.HasInputFocus && arrival && !arrival.Active && Flag("marinaArrivalPlaced") &&
                    HybridXRInput.ControllerTracked(false) && HybridXRInput.ControllerTracked(true);
                string Gates() =>
                    $"playerVr={player.IsVR} lobbyVr={lobby.IsVR} tracked={HybridXRInput.ControllerTracked(true)}/{HybridXRInput.ControllerTracked(false)} " +
                    $"paused={player.InputSuspended} menu={lobby.MenuOpen} motorFocus={player.HasInputFocus} lobbyFocus={Flag("focused")} " +
                    $"arrivalEffect={(bool)arrival} dropping={(arrival && arrival.Active)} progress={(arrival ? arrival.Progress : 0):F3} " +
                    $"arrivalPending={Flag("marinaArrivalPending")} arrivalPlaced={Flag("marinaArrivalPlaced")} " +
                    $"departing={Flag("departing")} drowning={Flag("marinaDrowning")} feet={player.FootPosition:F3} hint={lobby.SetupHint}";
                Log("Before input readiness: " + Gates());
                deadline = Time.realtimeSinceStartup + 40f;
                float nextFocus = Time.realtimeSinceStartup + .6f;
                int stableFrames = 0;
                int waitingFrames = 0;
                while (Time.realtimeSinceStartup < deadline && stableFrames < 8)
                {
                    yield return null;
                    waitingFrames++;
                    stableFrames = Ready() ? stableFrames + 1 : 0;
                    if (Time.realtimeSinceStartup < nextFocus || (Flag("focused") && player.HasInputFocus)) continue;
                    nextFocus = Time.realtimeSinceStartup + .75f;
                    lobby.SendMessage("OnApplicationFocus", true);
                    player.SendMessage("OnApplicationFocus", true);
                }
                Check(stableFrames >= 8, $"Tracked gameplay ready after {waitingFrames} rendered frames " + Gates());
                if (stableFrames < 8) yield break;

                targetObject = new GameObject("Practice input target") { layer = 2 };
                targetObject.transform.SetParent(crate.transform, false);
                var target = targetObject.AddComponent<BoxCollider>();
                target.isTrigger = true;
                target.excludeLayers = ~0;
                Physics.SyncTransforms();
                var green = crate.transform.parent.Find("Tutorial Green - Vault");
                Check(green, "The actual green crate supplies a reachable practice stance");
                if (!green) yield break;
                var forward = Vector3.ProjectOnPlane(green.position - crate.transform.position, Vector3.up).normalized;
                var localApproach = green.InverseTransformDirection(-forward);
                var localFeet = new Vector3(localApproach.x * .3f, .5f, localApproach.z * .3f);
                var feet = green.TransformPoint(localFeet) + Vector3.up * .04f;
                player.Teleport(feet, Quaternion.LookRotation(-forward));
                yield return new WaitForSecondsRealtime(.4f);
                Check(player.Grounded && Mathf.Abs(player.FootPosition.y - feet.y) < .15f,
                    $"The motor holds its real green crate approach ({player.FootPosition:F3})");
                if (!player.Grounded || Mathf.Abs(player.FootPosition.y - feet.y) >= .15f) yield break;
                source.EquipmentAction += ActionPlayed;
                CandyAudioEngine.SoundPlayed += SoundPlayed;
                Check(practice.Begin(target), "Normal practice loan equips a Barbed Bat");
                if (equipment.Equipment.kind != EquipmentKind.BarbedBat) yield break;
                var eye = player.ViewCamera.transform;
                var space = tracking.trackingOrigin;
                var hand = SimRig.right;
                void RotateWeapon(Vector3 worldForward)
                {
                    var muzzle = equipment.MuzzlePose;
                    var aim = Quaternion.LookRotation(worldForward, eye.up);
                    var turn = aim * Quaternion.Inverse(muzzle.rotation);
                    SimRig.right = new Pose(SimRig.right.position, Quaternion.Inverse(space.rotation) *
                        turn * space.rotation * SimRig.right.rotation);
                }

                RotateWeapon(forward);
                yield return new WaitForSecondsRealtime(.12f);
                int start = actions.Count;
                SimRig.right.position += Vector3.right * .25f;
                yield return new WaitForSecondsRealtime(.18f);
                Check(actions.Skip(start).Count(a => a.action == EquipmentAction.Shot) == 1 &&
                    actions.Skip(start).All(a => a.action != EquipmentAction.Impact) && !practice.BatHit &&
                    sounds.Any(name => name.StartsWith("barbed-bat_swing_")),
                    "Real tracked air swing yields one bat action, approved sound and no contact");

                equipment.SetEquipped(false);
                SimRig.right = hand;
                yield return new WaitForSecondsRealtime(EquipmentSpecifications.Get(EquipmentKind.BarbedBat).cooldown + .12f);
                equipment.SetEquipped(true);
                start = actions.Count;
                int soundStart = sounds.Count;
                RotateWeapon(forward);
                yield return null;
                SimRig.right.position += Vector3.right * .20f;
                float swingDeadline = Time.realtimeSinceStartup + .12f;
                while (!actions.Skip(start).Any(a => a.action == EquipmentAction.Shot) &&
                    Time.realtimeSinceStartup < swingDeadline) yield return null;
                Check(!practice.BatHit && actions.Skip(start).Count(a => a.action == EquipmentAction.Shot) == 1,
                    "Tracked stroke begins with the bat clear of the crate");
                RotateWeapon(target.bounds.center - equipment.MuzzlePose.position);
                Vector3 toward = (target.bounds.center - equipment.MuzzlePose.position).normalized;
                SimRig.right.position += space.InverseTransformVector(toward * .16f);
                bool contactSparks = false;
                float contactDeadline = Time.realtimeSinceStartup + .12f;
                do
                {
                    yield return null;
                    var emitter = lobby.transform.Find("Barbed Bat contact sparks")?.GetComponent<ParticleSystem>();
                    var renderer = emitter ? emitter.GetComponent<ParticleSystemRenderer>() : null;
                    contactSparks |= renderer && renderer.enabled && renderer.gameObject.activeInHierarchy &&
                        renderer.sharedMaterial && emitter.particleCount > 0;
                } while (Time.realtimeSinceStartup < contactDeadline);
                var contactActions = actions.Skip(start).Select(a => a.action).ToArray();
                var contactSounds = sounds.Skip(soundStart).ToArray();
                Check(practice.BatHit && contactActions.Count(a => a == EquipmentAction.Shot) == 1 &&
                    contactActions.Count(a => a == EquipmentAction.Impact) == 1 &&
                    contactSounds.Any(name => name.StartsWith("barbed-bat_hit-block_")),
                    $"Late contact in one tracked swing reaches the purple face (actions={string.Join(",", contactActions)}, sounds={string.Join(",", contactSounds)})");
                Check(contactSparks, "Purple-crate contact emits particles through the live bat impact renderer");
                if (!practice.BatHit) yield break;

                var pickup = (IEquipmentPickupSource)practice;
                var above = pickup.Position;
                above.y = target.bounds.max.y + .04f;
                player.Teleport(above, Quaternion.LookRotation(-forward));
                yield return new WaitForSecondsRealtime(.3f);
                PosePalm(tracking, true, pickup.Position + Vector3.up * .05f);
                yield return new WaitForSecondsRealtime(.2f);
                SetSimGrip(true, true);
                yield return new WaitForSecondsRealtime(.55f);
                SetSimGrip(true, false);
                Check(practice.PistolEquipped && sounds.Any(name => name.StartsWith("weapon_swap_")),
                    "The real tracked off-hand grip picks up the raised Alien Blaster");
                if (!practice.PistolEquipped) yield break;

                yield return new WaitForSecondsRealtime(.3f);
                var sights = lobby.GetComponent<CandyGunSights>();
                RotateWeapon(eye.forward);
                yield return new WaitForSecondsRealtime(.2f);
                var optic = player.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Blaster optic");
                var aperture = optic ? optic.Find("Optic lens") : null;
                Check(aperture, "The loaned Alien Blaster mounts its authored optic");
                if (!aperture) yield break;
                var correction = eye.position + eye.forward * .18f - aperture.position;
                SimRig.right.position += space.InverseTransformVector(correction);
                yield return new WaitForSecondsRealtime(.25f);
                Check(sights && sights.Aiming && !sights.DrawsScopeOverlay,
                    "The Alien Blaster optic recognizes physical alignment in the active VR camera");
                start = actions.Count;
                SimRig.rightTrigger = true;
                bool tracer = false, muzzleRendered = false;
                var trails = lobby.GetComponent<CandyBulletTrails>();
                CandyPlasmaView flash = null;
                float shotDeadline = Time.realtimeSinceStartup + .30f;
                do
                {
                    yield return null;
                    tracer |= trails && trails.ActiveCount > 0;
                    // The feedback listener first attaches the plasma component when a shot arrives.
                    if (!flash) flash = lobby.GetComponent<CandyPlasmaView>();
                    var muzzle = flash ? flash.transform.Find("Visual - plasma emitter flash") : null;
                    var renderer = muzzle ? muzzle.GetComponent<MeshRenderer>() : null;
                    var mesh = muzzle ? muzzle.GetComponent<MeshFilter>()?.sharedMesh : null;
                    muzzleRendered |= renderer && renderer.enabled && renderer.gameObject.activeInHierarchy &&
                        renderer.sharedMaterial && mesh && mesh.vertexCount > 0;
                } while (Time.realtimeSinceStartup < shotDeadline);
                SimRig.rightTrigger = false;
                Check(tracer && muzzleRendered,
                    $"The live shot presents a tracer and populated plasma muzzle mesh (tracer={tracer}, muzzle={muzzleRendered})");
                Check(actions.Skip(start).Count(a => a.action == EquipmentAction.Shot) == 1 &&
                    sounds.Any(name => name.StartsWith("alien-blaster_fire_")),
                    "Real tracked trigger yields one shot and the approved Alien Blaster cue");
                var retainedBlaster = equipment.Equipment;
                yield return null;
                SimRig.rightSecondary = true;
                yield return Wait(.10f);
                SimRig.rightSecondary = false;
                yield return Wait(.10f);
                Check(equipment.Equipment.kind == EquipmentKind.BarbedBat && pickup.Kind == EquipmentKind.None,
                    "Quest secondary input draws the retained practice bat without a ground drop");
                SimRig.rightSecondary = true;
                yield return Wait(.10f);
                SimRig.rightSecondary = false;
                Check(practice.PistolEquipped && ReferenceEquals(equipment.Equipment, retainedBlaster) &&
                    pickup.Kind == EquipmentKind.None,
                    "Quest secondary input returns to the same Alien Blaster without a drop");
            }
            finally
            {
                if (source != null) source.EquipmentAction -= ActionPlayed;
                CandyAudioEngine.SoundPlayed -= SoundPlayed;
                practice?.End();
                if (targetObject) UnityEngine.Object.Destroy(targetObject);
                SimRig.Stop();
            }
        }

        static IEnumerator PracticeChecks()
        {
            float deadline=Time.realtimeSinceStartup+60;
            while((Services.Session?.Player==null || !GameObject.Find("Tutorial Purple - Climb")) && Time.realtimeSinceStartup<deadline) yield return null;
            var player=(CastleSurvivor)Services.Session.Player;
            var movement=(ITutorialTraversal)player;
            var combat=player.GetComponent<ILobbyCombatPractice>();
            var controls=player.GetComponent<IEquipmentControls>();
            var purple=GameObject.Find("Tutorial Purple - Climb").transform;
            var proxy=new GameObject("Purple test target") { layer=2 };
            proxy.transform.SetParent(purple,false);
            var target=proxy.AddComponent<BoxCollider>(); target.isTrigger=true;
            Physics.SyncTransforms();
            const BindingFlags priv=BindingFlags.Instance|BindingFlags.NonPublic;
            bool Allow(string name)=>(bool)typeof(CastleSurvivor).GetProperty(name,priv).GetValue(player);
            var jump=movement.LimitTraversal(false,false);
            var actions = new List<EquipmentActionFrame>();
            var sounds = new List<string>();
            var source = (ILobbyCombatPracticeActions)combat;
            void ActionPlayed(EquipmentActionFrame action) => actions.Add(action);
            void SoundPlayed(CandySound sound, AudioClip clip) => sounds.Add(clip.name);
            source.EquipmentAction += ActionPlayed;
            CandyAudioEngine.SoundPlayed += SoundPlayed;
            yield return null;
            try
            {
                Check(!Allow("LessonVault") && !Allow("LessonClimb"),"Red lesson restricts both abilities on local motor");
                var vault=movement.LimitTraversal(true,false);
                jump.Dispose();
                Check(Allow("LessonVault") && !Allow("LessonClimb"),"Stale lease cannot clear newer green restriction");
                vault.Dispose();
                Check(Allow("LessonVault") && Allow("LessonClimb"),"Skipping restores both motor abilities");
                Check(combat.Begin(target) && controls.Equipment.kind==EquipmentKind.BarbedBat,"Practice supplies local bat");
                var field=combat.GetType().GetField("practice",priv);
                var runtime=(IEquipmentRuntime)field.GetValue(combat);
                var front=purple.TransformPoint(new Vector3(0,0,-.5f));
                var toward=new Pose(front-purple.forward*.5f,Quaternion.LookRotation(purple.forward));
                var away=new Pose(toward.position,Quaternion.LookRotation(-purple.forward));
                int eventStart = actions.Count;
                Check(runtime.RequestEquipmentAttack(away) && !combat.BatHit,"Bat miss swings without awarding a hit");
                Check(actions.Skip(eventStart).Select(x => x.action).SequenceEqual(new[]{EquipmentAction.Shot}),
                    "Bat air swing has one action and no contact");
                Check(sounds.Any(clip => clip.StartsWith("barbed-bat_swing_")) &&
                    !sounds.Any(clip => clip.StartsWith("barbed-bat_hit-block_")), "Approved air-swing cue is distinct from contact");
                yield return new WaitForSecondsRealtime(.12f);
                eventStart = actions.Count;
                Check(runtime.RequestEquipmentAttack(toward) && combat.BatHit,"Bat contact with real purple bounds unlocks pickup");
                Check(actions.Skip(eventStart).Select(x => x.action).SequenceEqual(new[]{EquipmentAction.Shot, EquipmentAction.Impact}) &&
                    sounds.Any(clip => clip.StartsWith("barbed-bat_hit-block_")),
                    "Purple contact produces one real impact and its approved block cue");
                var pickup = (IEquipmentPickupSource)combat;
                var anchor = pickup.Position;
                var bounds = target.bounds;
                Check(pickup.Kind == EquipmentKind.Blaster && anchor.y > bounds.max.y + .14f &&
                    anchor.y < bounds.max.y + .22f && Mathf.Abs(anchor.x - bounds.center.x) < bounds.extents.x &&
                    Mathf.Abs(anchor.z - bounds.center.z) < bounds.extents.z,
                    $"Practice Alien Blaster orb anchors above the top face, within its footprint ({anchor:F3})");
                Check(!runtime.RequestPickup(2,true) && runtime.RequestPickup(1,true) && combat.PistolEquipped,"Only the marked pickup equips the Alien Blaster");
                Check(sounds.Any(clip => clip.StartsWith("weapon_swap_")), "Taking the real lesson pickup plays the approved swap cue");
                yield return new WaitForSecondsRealtime(.12f);
                eventStart = actions.Count;
                Check(runtime.RequestEquipmentAttack(away) && controls.Equipment.charge > 0 && combat.Hits == 0 &&
                    actions.Skip(eventStart).Select(x => x.action).SequenceEqual(new[]{EquipmentAction.Shot}),
                    "Off-target blaster shot heats the weapon without awarding a hit");
                Check(sounds.Any(clip => clip.StartsWith("alien-blaster_fire_")), "Alien Blaster fire reaches the audio engine");
                runtime.RequestEquipment(false, controls.Equipment.leftHanded, false);
                Check(sounds.Any(clip => clip.StartsWith("weapon_holster_")), "Holstering uses the approved cue");
                runtime.RequestEquipment(true, controls.Equipment.leftHanded, false);
                var previousMouse=Mouse.current;
                var mouse=InputSystem.AddDevice<Mouse>();
                try
                {
                    for (int i = 0; i < 3; i++)
                    {
                        mouse.MakeCurrent();
                        InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
                        InputSystem.Update();
                        int soundStart = sounds.Count;
                        Check(runtime.RequestEquipmentAttack(toward), "On-target practice hit " + (i + 1));
                        yield return new WaitForSecondsRealtime(.25f);
                        Check(sounds.Skip(soundStart).Count(clip => clip.StartsWith("alien-blaster_impact_")) == 1,
                            "Each practice hit plays exactly one impact cue");
                    }
                    Check(combat.ScopedHits==3,"Desktop aim input counted on each accepted shot");
                }
                finally { InputSystem.RemoveDevice(mouse); previousMouse?.MakeCurrent(); }
                Check(combat.Hits == 3 && combat.ManualReloads == 0 && controls.Equipment.reloadRemaining <= 0,
                    "Three hits do not introduce a manual reload gate on the self-venting Alien Blaster");
                var slots = (IPvpLoadoutRuntime)runtime;
                Check(slots.RequestPvpWeapon(true) && controls.Equipment.kind == EquipmentKind.BarbedBat && pickup.Kind == EquipmentKind.None,
                    "Both practice weapons coexist and switching to the bat spawns no drop");
                Check(slots.RequestPvpWeapon(false) && combat.PistolEquipped &&
                    controls.Equipment.kind == EquipmentKind.Blaster && combat.Hits == 3,
                    "Returning to the Alien Blaster preserves accepted target hits");
                combat.End(); combat.End();
                Check(!combat.PistolEquipped && controls.Equipment.kind!=EquipmentKind.BarbedBat && controls.Equipment.kind!=EquipmentKind.Blaster,"Ending and repeated cleanup remove loaned equipment");
                yield return CombatCompletionChecks(player, purple);
                var originalPosition=player.FootPosition;
                var originalRotation=player.transform.rotation;
                try
                {
                    // A pooled background editor may lose desktop focus. The runtime deliberately cancels
                    // an active vault in that state. Model a focused player for the motor comparison.
                    Log($"Desktop motor focus on entry={player.HasInputFocus}");
                    player.SendMessage("OnApplicationFocus",true,SendMessageOptions.RequireReceiver);
                    var red=GameObject.Find("Tutorial Red - Jump").transform;
                    var green=GameObject.Find("Tutorial Green - Vault").transform;
                    var towardRed=green.InverseTransformPoint(red.position);
                    var face=Mathf.Abs(towardRed.x)>Mathf.Abs(towardRed.z)
                        ?Vector3.right*Mathf.Sign(towardRed.x):Vector3.forward*Mathf.Sign(towardRed.z);
                    var outNormal=green.TransformDirection(face);
                    var launch=green.TransformPoint(face*.5f)+outNormal*.63f;
                    float redTop=red.TransformPoint(Vector3.up*.5f).y;
                    float greenTop=green.TransformPoint(Vector3.up*.5f).y;
                    launch.y=redTop+.04f;
                    for(int attempt=0;attempt<2;attempt++)
                    {
                        bool useVault=attempt==1; bool vaulted=false,landedOnGreen=false;
                        float apex=redTop;
                        player.Teleport(launch,Quaternion.LookRotation(-outNormal));
                        for(int i=0;i<50 && !player.Grounded;i++)player.Simulate(Vector2.zero,false,1f/60);
                        Check(player.Grounded && Mathf.Abs(player.FootPosition.y-redTop)<.14f,"Launch supported by red crate");
                        for(int i=0;i<150;i++)
                        {
                            player.Simulate(vaulted?Vector2.zero:Vector2.up,i==0,1f/60);
                            if(!vaulted)apex=Mathf.Max(apex,player.FootPosition.y);
                            if(useVault && !vaulted && !player.Grounded && player.TryStartVault())
                            {
                                vaulted=true;
                                var dest=(Vector3)typeof(CastleSurvivor).GetField("vaultLastDestination",priv).GetValue(player);
                                Log($"Vault began tick={i} feet={player.FootPosition:F3} target={dest:F3}, green top={greenTop:F3}, focus={player.HasInputFocus}");
                            }
                            if(useVault && vaulted && (i%10==0 || player.ActionStatus.StartsWith("Vault blocked") || player.ActionStatus=="Landing blocked"))
                                Log($"Vault tick={i} feet={player.FootPosition:F3} grounded={player.Grounded} active={player.Vaulting} status={player.ActionStatus}");
                            var local=green.InverseTransformPoint(player.FootPosition);
                            landedOnGreen|=player.Grounded && Mathf.Abs(local.x)<=.5f && Mathf.Abs(local.z)<=.5f && Mathf.Abs(player.FootPosition.y-greenTop)<.15f;
                            if(landedOnGreen)break;
                        }
                        Log($"Red to green: rise={greenTop-redTop:F2} m, jump rise={apex-redTop:F2} m, vaulted={vaulted}, landed={landedOnGreen}");
                        Check(useVault ? vaulted && landedOnGreen : !landedOnGreen && greenTop-apex>.30f,
                            useVault?"Real vault lands on green from red":"Jump alone falls clearly short of green");
                    }
                    var entry=purple.TransformPoint(new Vector3(0,.16f,-.5f))-purple.forward*(player.GetComponent<CharacterController>().radius+.055f);
                    player.Teleport(entry,Quaternion.LookRotation(purple.forward));Physics.SyncTransforms();
                    bool latched=false;float travel=0,previous=0;float lapGrip=-1;
                    for(int tick=0;tick<1800;tick++)
                    {
                        player.Simulate(latched && lapGrip<0?Vector2.right:Vector2.zero,false,1f/60f,true);
                        var pos=purple.InverseTransformPoint(player.FootPosition);
                        float angle=Mathf.Atan2(pos.z,pos.x)*Mathf.Rad2Deg;
                        if(player.Climbing)
                        {
                            if(latched)travel+=Mathf.DeltaAngle(previous,angle);
                            previous=angle;latched=true;
                            if(Mathf.Abs(travel)>=359 && lapGrip<0)lapGrip=player.Stamina;
                        }
                        else if(latched)break;
                    }
                    Log($"Purple movement sample: latched={latched} travel={travel:F1} degrees grip after lap={lapGrip:F3} final={player.Stamina:F3} motor={player.ActionStatus}");
                    Check(latched && lapGrip>0,"Production motor continuously corners the actual purple crate");
                    Check(lapGrip>0 && !player.Climbing && player.Stamina<=0,"Holding after the lap exhausts grip");
                }
                finally { player.Teleport(originalPosition,originalRotation); }
            }
            finally
            {
                source.EquipmentAction -= ActionPlayed;
                CandyAudioEngine.SoundPlayed -= SoundPlayed;
                jump.Dispose();
                combat.End();
                UnityEngine.Object.Destroy(proxy);
            }
        }

        static IEnumerator CombatCompletionChecks(CastleSurvivor player, Transform purple)
        {
            var tutorial = UnityEngine.Object.FindFirstObjectByType<MovementTutorial>();
            if (!tutorial) { Check(false, "The live lobby owns a weapon tutorial panel"); yield break; }

            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            var tutorialType = typeof(MovementTutorial);
            var index = tutorialType.GetField("index", priv);
            int Step() => (int)index.GetValue(tutorial);
            var practice = player.GetComponent<ILobbyCombatPractice>();
            var runtimeField = practice.GetType().GetField("practice", priv);
            var initialPosition = player.FootPosition;
            var initialRotation = player.transform.rotation;
            const string preference = "DeadlyJenga.MovementTutorialSeen.Desktop";
            const string vrPreference = "DeadlyJenga.MovementTutorialSeen.VR";
            int previousDesktop = PlayerPrefs.GetInt(preference, -1);
            int previousVr = PlayerPrefs.GetInt(vrPreference, -1);
            try
            {
                var front = purple.TransformPoint(new Vector3(0, 0, -.5f));
                player.Teleport(front - purple.forward * 1.45f, Quaternion.LookRotation(purple.forward));
                ((IslandLobby)Services.Session).SetMenu(false);
                player.InputSuspended = false;
                MovementTutorial.Replay();
                float deadline = Time.realtimeSinceStartup + 10;
                while (Step() < 0 && Time.realtimeSinceStartup < deadline) yield return null;
                if (Step() < 0) { Check(false, "The real lobby reveals the tutorial"); yield break; }

                // Enter combat directly. The active panel still owns every subsequent transition.
                tutorialType.GetMethod("OfferCombat", priv).Invoke(tutorial, null);
                tutorialType.GetField("inviting", priv).SetValue(tutorial, false);
                tutorialType.GetMethod("StartCombat", priv).Invoke(tutorial, null);
                if (runtimeField.GetValue(practice) is not IEquipmentRuntime runtime)
                {
                    Check(false, "The weapon lesson borrowed its real local runtime");
                    yield break;
                }

                var attack = new Pose(front - purple.forward * .45f, Quaternion.LookRotation(purple.forward));
                Check(Step() == 0 && runtime.RequestEquipmentAttack(attack), "Start the live lesson at the purple crate");
                yield return null;
                Check(Step() == 1 && runtime.RequestPickup(1, true), "A bat contact advances to the raised blaster pickup");
                yield return null;
                Check(Step() == 2, "Taking the Alien Blaster opens target practice");
                for (int i = 0; i < 3; i++) runtime.RequestEquipmentAttack(attack);
                yield return null;
                Check(Step() == 3, "The real panel advances from three hits directly to its first slot switch");
                var slots = (IPvpLoadoutRuntime)runtime;
                Check(slots.RequestPvpWeapon(true), "Draw the retained bat");
                yield return null;
                Check(Step() == 4, "The real panel advances to switching back to the blaster");
                Check(slots.RequestPvpWeapon(false), "Draw the retained Alien Blaster");
                yield return null;
                Check(Step() == 5 && runtimeField.GetValue(practice) == null,
                    "The last switch completes the course and releases the borrowed loadout");
                yield return new WaitForSecondsRealtime(4.3f);
                Check(Step() == -1, "The completion card closes without replaying the weapon lesson");
            }
            finally
            {
                tutorialType.GetMethod("Stop", priv).Invoke(tutorial, new object[] { false });
                player.Teleport(initialPosition, initialRotation);
                if (previousDesktop < 0) PlayerPrefs.DeleteKey(preference); else PlayerPrefs.SetInt(preference, previousDesktop);
                if (previousVr < 0) PlayerPrefs.DeleteKey(vrPreference); else PlayerPrefs.SetInt(vrPreference, previousVr);
                PlayerPrefs.Save();
            }
        }
    }
}
