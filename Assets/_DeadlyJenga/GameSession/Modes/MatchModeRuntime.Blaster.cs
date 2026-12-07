using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime : IBlasterRuntime
    {
        sealed class Shot{public EquipmentKind kind;public string owner;public int id;public Vector3 position,direction;public float life;}
        readonly List<Shot> plasma=new List<Shot>();
        readonly List<PlasmaImpactFrame> plasmaImpacts=new List<PlasmaImpactFrame>();
        readonly Dictionary<string,float> shotCooldowns=new Dictionary<string,float>();
        readonly RaycastHit[] plasmaHits=new RaycastHit[64];
        readonly Collider[] plasmaOverlaps=new Collider[64];
        readonly HashSet<Rigidbody> plasmaBlocks=new HashSet<Rigidbody>();
        bool blasterTesting;int nextPlasmaId;
        const float PlasmaRadius = .12f, PlasmaRange = 70f;
        static float PlasmaSpeed(EquipmentKind kind) => kind == EquipmentKind.Blaster ? 24f : 14f;
        const float BlasterHeatPerShot = 1f / 10f;
        const float BlasterVentSeconds = 1.45f;

        static void AddBlasterHeat(EquipmentState state)
        {
            state.charge = Mathf.Clamp01(state.charge + BlasterHeatPerShot);
            if (state.charge >= 1) state.reloadRemaining = BlasterVentSeconds;
        }

        void CoolBlaster(string id, EquipmentState state, float dt)
        {
            if (state.reloadRemaining > 0)
            {
                state.reloadRemaining = Mathf.Max(0, state.reloadRemaining - dt);
                state.charge = Mathf.MoveTowards(state.charge, 0, dt * .44f);
                return;
            }
            float lastReady = weaponCooldown.TryGetValue(id, out var gameplayReady) ? gameplayReady : 0;
            if (shotCooldowns.TryGetValue(id, out var testReady)) lastReady = Mathf.Max(lastReady, testReady);
            if (Time.time >= lastReady + .24f)
                state.charge = Mathf.MoveTowards(state.charge, 0, dt * .32f);
        }
        [Serializable] public sealed class BlasterCommand{public Vector3 position,forward;}
        public bool BlasterTestingEnabled=>Authority?blasterTesting:frame.blaster?.testingEnabled==true;
        public void SetBlasterTesting(bool enabled)
        {
            if(!Authority||enabled&&!DeadlyJenga.CastlePrototype.SessionDevelopmentPolicy.CanExecuteLocal(session))return;
            blasterTesting=enabled;
            if(enabled&&!equipment.ContainsKey(LocalActorId))
            {
                equipment[LocalActorId]=new EquipmentState{actor=LocalActorId,kind=EquipmentKind.Blaster,remaining=20};
                AnnounceEquipment(LocalActorId,equipment[LocalActorId],EquipmentAction.Pickup,FindActor(LocalActorId)?.ViewPose.position??Vector3.zero);
            }
            if(!enabled&&EquipmentFor(LocalActorId).kind==EquipmentKind.Blaster)
            {
                var state=EquipmentFor(LocalActorId);
                if(state.drawn)AnnounceEquipment(LocalActorId,state,EquipmentAction.Holster,FindActor(LocalActorId)?.ViewPose.position??Vector3.zero);
                equipment.Remove(LocalActorId);
            }
            PublishEquipment();plasma.Clear();plasmaImpacts.Clear();shotCooldowns.Clear();frame.blaster=CaptureBlaster();
        }
        void ResetBlaster(){blasterTesting=false;plasma.Clear();plasmaImpacts.Clear();shotCooldowns.Clear();}
        public bool RequestBlasterShot(GameObject source,Pose muzzle)
        {
            if(!source||!actorIds.TryGetValue(source,out var id)||!BlasterTestingEnabled)return false;
            var command=new BlasterCommand{position=muzzle.position,forward=muzzle.rotation*Vector3.forward};
            if(!Authority){CommandRequested?.Invoke("blaster:"+JsonUtility.ToJson(command));return true;}
            return FireBlaster(id,command);
        }
        bool FireBlaster(string id,BlasterCommand command)
        {
            var actor=FindActor(id);var p=simulation.Find(id);var state=EquipmentFor(id);
            if(state.kind!=EquipmentKind.Blaster||!state.drawn||state.reloadRemaining>0||!blasterTesting||simulation.Phase!=RoundPhase.Playing||actor==null||p==null||!p.frame.alive||p.frame.dying||p.frame.role=="hand"||p.frame.role=="spectator"||simulation.CarriesFlag(id)||plasma.Count>=64||command==null)return false;
            if(!Finite(command.position)||!Finite(command.forward)||command.forward.sqrMagnitude<.5f||command.forward.sqrMagnitude>2||Vector3.Distance(command.position,actor.ViewPose.position)>2)return false;
            if(shotCooldowns.TryGetValue(id,out var ready)&&Time.time<ready)return false;
            if(Physics.Linecast(actor.ViewPose.position,command.position,(1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore))return false;
            shotCooldowns[id]=Time.time+EquipmentSpecifications.Get(EquipmentKind.Blaster).cooldown;
            AddBlasterHeat(state);
            equipment[id]=state;
            LaunchPlasma(id, EquipmentKind.Blaster, command.position, command.forward);
            AnnounceEquipment(id,EquipmentFor(id),EquipmentAction.Shot,command.position);return true;
        }
        static bool Finite(Vector3 p)=>!float.IsNaN(p.sqrMagnitude)&&!float.IsInfinity(p.sqrMagnitude);
        void TickBlaster(float dt)
        {
            if(!Authority)return;
            if(simulation.Phase!=RoundPhase.Playing)
            {plasma.Clear();plasmaImpacts.Clear();return;}
            for(int i=plasmaImpacts.Count-1;i>=0;i--){plasmaImpacts[i].remaining-=dt;if(plasmaImpacts[i].remaining<=0)plasmaImpacts.RemoveAt(i);}
            int mask=(1<<Layers.Block)|(1<<Layers.Surface)|(1<<Layers.Survivor)|1;
            for(int i=plasma.Count-1;i>=0;i--)
            {
                var shot=plasma[i];float distance=PlasmaSpeed(shot.kind)*Mathf.Min(dt,shot.life);shot.life-=dt;
                int overlaps=Physics.OverlapSphereNonAlloc(shot.position,PlasmaRadius,plasmaOverlaps,mask,QueryTriggerInteraction.Collide);bool touching=false;IModeActor direct=null;Vector3 contact=default;
                for(int h=0;h<overlaps;h++)
                {
                    var collider=plasmaOverlaps[h];var actor=collider.GetComponentInParent<IModeActor>();
                    if(actor!=null&&actor.ActorId==shot.owner||collider.isTrigger&&actor==null)continue;
                    touching=true;direct=actor;contact=collider.ClosestPoint(shot.position);break;
                }
                if(touching){ExplodePlasma(shot,shot.position,direct,contact);plasma.RemoveAt(i);continue;}
                if(overlaps==plasmaOverlaps.Length){plasma.RemoveAt(i);continue;}
                int count=Physics.SphereCastNonAlloc(shot.position,PlasmaRadius,shot.direction,plasmaHits,distance,mask,QueryTriggerInteraction.Collide);
                if(count==plasmaHits.Length){plasma.RemoveAt(i);continue;}
                bool collided=false;float nearest=float.PositiveInfinity;Vector3 point=default;
                for(int h=0;h<count;h++)
                {
                    var hit=plasmaHits[h];var actor=hit.collider.GetComponentInParent<IModeActor>();
                    if(actor!=null&&actor.ActorId==shot.owner||hit.collider.isTrigger&&actor==null)continue;
                    if(hit.distance<nearest){nearest=hit.distance;point=hit.point+hit.normal*.04f;collided=true;direct=actor;contact=hit.point;}
                }
                if(collided){ExplodePlasma(shot,point,direct,contact);plasma.RemoveAt(i);}
                else if(shot.life<=0)plasma.RemoveAt(i);
                else shot.position+=shot.direction*distance;
            }
            frame.blaster=CaptureBlaster();
        }
        void LaunchPlasma(string owner, EquipmentKind kind, Vector3 position, Vector3 forward)
        {
            plasma.Add(new Shot
            {
                id = ++nextPlasmaId, owner = owner, kind = kind, position = position,
                direction = forward.normalized, life = PlasmaRange / PlasmaSpeed(kind)
            });
        }

        void ExplodePlasma(Shot shot,Vector3 point,IModeActor direct,Vector3 impact)
        {
            if(plasmaImpacts.Count>=64)plasmaImpacts.RemoveAt(0);plasmaImpacts.Add(new PlasmaImpactFrame{id=shot.id,position=point,remaining=.4f,kind=shot.kind});
            AnnounceEquipment(shot.owner,new EquipmentState{kind=shot.kind},EquipmentAction.Impact,point);
            var source=FindActor(shot.owner);if(source==null)return;
            float blastRadius = shot.kind == EquipmentKind.Blaster ? 3.5f : 2.5f * EquipmentSpecifications.WeaponSplashBoost;
            foreach(var pair in actors)
            {
                var target=pair.Value;var p=simulation.Find(pair.Key);if(!NetworkActors.Alive(target)||p==null||!p.frame.alive||p.frame.dying||p.frame.role=="hand"||p.frame.role=="spectator")continue;
                var contact=target.transform.position+Vector3.up*EquipmentSpecifications.PlasmaDamageHeight;var delta=contact-point;float distance=delta.magnitude;if(distance>blastRadius)continue;
                if(Physics.Raycast(point,delta.normalized,distance,(1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore))continue;
                if(!Rules.friendlyFire&&source.Team>=0&&source.Team==target.Team&&pair.Key!=shot.owner)continue;
                float falloff=Mathf.Lerp(1,.25f,Mathf.Clamp01(distance/blastRadius));float damage=EquipmentSpecifications.Get(shot.kind).damage*falloff;
                var push=(Vector3.ProjectOnPlane(delta,Vector3.up).normalized*4+Vector3.up)*falloff;
                ApplyCombatImpact(source,target,damage,push,target==direct?impact:contact,true);
            }
            plasmaBlocks.Clear();var blocks=Services.World?.Blocks;if(blocks==null)return;
            foreach(var body in blocks)if(body&&(body.worldCenterOfMass-point).sqrMagnitude<blastRadius*blastRadius&&plasmaBlocks.Add(body))
            {var delta=body.worldCenterOfMass-point;float distance=delta.magnitude;if(!Physics.Raycast(point,delta.normalized,out var hit,distance,(1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore)||HitAbilities.Get<Rigidbody>(hit.collider)==body)body.GetComponent<IPushable>()?.Push((delta.normalized+Vector3.up*.2f)*Mathf.Lerp(4,1,distance/blastRadius),source.gameObject);}
        }
        BlasterFrame CaptureBlaster()
        {
            var state=new BlasterFrame{enabled=blasterTesting||plasma.Count>0||plasmaImpacts.Count>0,testingEnabled=blasterTesting,shots=new PlasmaShotFrame[plasma.Count],impacts=new PlasmaImpactFrame[plasmaImpacts.Count]};
            for(int i=0;i<plasmaImpacts.Count;i++){var hit=plasmaImpacts[i];state.impacts[i]=new PlasmaImpactFrame{id=hit.id,position=hit.position,remaining=hit.remaining,kind=hit.kind};}
            for(int i=0;i<plasma.Count;i++)state.shots[i]=new PlasmaShotFrame{id=plasma[i].id,position=plasma[i].position,velocity=plasma[i].direction*PlasmaSpeed(plasma[i].kind),kind=plasma[i].kind};return state;
        }
    }
}
