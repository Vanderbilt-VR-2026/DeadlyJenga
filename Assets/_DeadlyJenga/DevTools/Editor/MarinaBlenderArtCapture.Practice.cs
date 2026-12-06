using System;
using System.Collections;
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
                Check(!runtime.RequestEquipmentAttack(away) && !combat.BatHit,"Bat miss awards nothing");
                Check(runtime.RequestEquipmentAttack(toward) && combat.BatHit,"Bat contact with real purple bounds unlocks pickup");
                var pickup = (IEquipmentPickupSource)combat;
                var anchor = pickup.Position;
                var bounds = target.bounds;
                Check(pickup.Kind == EquipmentKind.CompactSidearm && anchor.y > bounds.max.y + .14f &&
                    anchor.y < bounds.max.y + .22f && Mathf.Abs(anchor.x - bounds.center.x) < bounds.extents.x &&
                    Mathf.Abs(anchor.z - bounds.center.z) < bounds.extents.z,
                    $"Practice pistol orb anchors above the top face, within its footprint ({anchor:F3})");
                Check(!runtime.RequestPickup(2,true) && runtime.RequestPickup(1,true) && combat.PistolEquipped,"Only marked swap replaces the bat");
                Check(!runtime.RequestEquipmentAttack(away) && combat.Rounds==3,"Off-target trigger preserves ammunition");
                var previousMouse=Mouse.current;
                var mouse=InputSystem.AddDevice<Mouse>();
                try
                {
                    InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Right)); InputSystem.Update();
                    for(int i=0;i<3;i++) Check(runtime.RequestEquipmentAttack(toward),"On-target practice hit "+(i+1));
                    Check(combat.ScopedHits==3,"Desktop aim input counted on each accepted shot");
                }
                finally { InputSystem.RemoveDevice(mouse); previousMouse?.MakeCurrent(); }
                Check(combat.Hits==3 && combat.Rounds==0 && !runtime.RequestEquipmentAttack(toward),"Empty pistol waits for manual reload");
                var previousKeyboard=Keyboard.current;
                var keyboard=InputSystem.AddDevice<Keyboard>();
                try
                {
                    ((IslandLobby)Services.Session).SetMenu(false); player.InputSuspended=false;
                    keyboard.MakeCurrent();
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(UnityEngine.InputSystem.Key.R));InputSystem.Update();
                    combat.GetType().GetMethod("UpdatePractice",priv).Invoke(combat,null);
                    Log($"Reload input: desktop={!player.IsVR}, R={Keyboard.current.rKey.isPressed}, paused={player.InputSuspended}, menu={Services.Session.MenuOpen}, rounds={combat.Rounds}, reloads={combat.ManualReloads}");
                    Check(combat.Rounds==3 && combat.ManualReloads==1,"Manual R reload restores a practice magazine");
                }
                finally { InputSystem.RemoveDevice(keyboard); previousKeyboard?.MakeCurrent(); }
                combat.End(); combat.End();
                Check(!combat.PistolEquipped && controls.Equipment.kind!=EquipmentKind.BarbedBat && controls.Equipment.kind!=EquipmentKind.CompactSidearm,"Ending and repeated cleanup remove loaned equipment");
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
            finally { jump.Dispose(); combat.End(); UnityEngine.Object.Destroy(proxy); }
        }
    }
}
