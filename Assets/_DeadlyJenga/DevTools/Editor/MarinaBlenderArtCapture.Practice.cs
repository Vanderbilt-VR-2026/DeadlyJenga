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
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(UnityEngine.InputSystem.Key.R));InputSystem.Update();
                    combat.GetType().GetMethod("UpdatePractice",priv).Invoke(combat,null);
                    Check(combat.Rounds==3 && combat.ManualReloads==1,"Manual R reload restores a practice magazine");
                }
                finally { InputSystem.RemoveDevice(keyboard); previousKeyboard?.MakeCurrent(); }
                combat.End(); combat.End();
                Check(!combat.PistolEquipped && controls.Equipment.kind!=EquipmentKind.BarbedBat && controls.Equipment.kind!=EquipmentKind.CompactSidearm,"Ending and repeated cleanup remove loaned equipment");
                var originalPosition=player.FootPosition;
                var originalRotation=player.transform.rotation;
                try
                {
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
