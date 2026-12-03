using System;
using System.Collections;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;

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
                for(int i=0;i<3;i++) Check(runtime.RequestEquipmentAttack(toward),"On-target practice hit "+(i+1));
                Check(combat.Hits==3 && combat.Rounds==0 && !runtime.RequestEquipmentAttack(toward),"Empty pistol waits for manual reload");
                combat.End(); combat.End();
                Check(!combat.PistolEquipped && controls.Equipment.kind!=EquipmentKind.BarbedBat && controls.Equipment.kind!=EquipmentKind.CompactSidearm,"Ending and repeated cleanup remove loaned equipment");
            }
            finally { jump.Dispose(); combat.End(); UnityEngine.Object.Destroy(proxy); }
        }
    }
}
