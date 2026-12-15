using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime:IHeldEquipmentRuntime
    {
        const float WheelSpinUp=.60f, WheelLaunchInterval=.42f;
        const float ChaingunIntervalScale = .5f, ChaingunSpreadScale = .5f, ChaingunDamageScale = 1.32f;
        const int ChaingunShotsPerFrame = 3;
        float chaingunCoolingCredit;

        sealed class HeldWeapon {public Pose pose;public float seen,start;public double nextChaingunShot;public bool down;public int burst;}
        sealed class ArsenalProjectile {public int id,rocketCandyVariant,spikerCrystal;public string owner;public EquipmentKind kind;public Vector3 position,velocity;public float life,bornAt;}
        readonly Dictionary<string,HeldWeapon> heldWeapons=new Dictionary<string,HeldWeapon>();
        readonly List<ArsenalProjectile> arsenalProjectiles=new List<ArsenalProjectile>();
        readonly List<string> heldIds=new List<string>();int nextArsenalProjectile;
        readonly HashSet<IModeActor> arsenalVictims=new HashSet<IModeActor>();
        public bool RequestEquipmentTrigger(bool held,Pose muzzle)=>SendEquipment(new EquipmentCommand{action="trigger",held=held,position=muzzle.position,forward=muzzle.rotation*Vector3.forward});
        void StopArsenalTrigger(string id){heldWeapons.Remove(id);if(equipment.TryGetValue(id,out var s)){s.triggerHeld=false;if(s.kind!=EquipmentKind.Blaster)s.charge=0;}}
        void ResetArsenal(){chaingunCoolingCredit=0;heldWeapons.Clear();arsenalProjectiles.Clear();frame.weaponProjectiles=Array.Empty<EquipmentProjectileFrame>();}
        bool HoldArsenalTrigger(string id,EquipmentState state,EquipmentCommand command)
        {
            if(state.kind<=EquipmentKind.PoweredArmor)return false;
            if(!command.held){StopArsenalTrigger(id);PublishEquipment();return true;}
            var actor=FindActor(id);if(!state.drawn||!Finite(command.position)||!Finite(command.forward)||command.forward.sqrMagnitude<.5f||command.forward.sqrMagnitude>2||(command.position-actor.ViewPose.position).sqrMagnitude>4)return false;
            if(!heldWeapons.TryGetValue(id,out var held)){held=new HeldWeapon{start=Time.time};heldWeapons[id]=held;}
            if(!held.down){held.start=Time.time;held.burst=0;}held.down=true;held.seen=Time.time;held.pose=new Pose(command.position,Quaternion.LookRotation(command.forward));return true;
        }
        void TickArsenal(float dt)
        {
            heldIds.Clear();heldIds.AddRange(heldWeapons.Keys);
            foreach(string id in heldIds)
            {
                var held=heldWeapons[id];var state=EquipmentFor(id);var actor=FindActor(id);
                if(actor==null||!actor.Alive||!state.drawn||Time.time-held.seen>.4f||simulation.Phase!=RoundPhase.Playing){StopArsenalTrigger(id);continue;}
                var spec=EquipmentSpecifications.Get(state.kind);float charge=state.kind==EquipmentKind.Chainsaw&&state.shotgun?WheelSpinUp:spec.charge;
                if (state.kind == EquipmentKind.ChainGun && state.reloadRemaining > 0) continue;
                state.triggerHeld=true;state.charge=charge>0?Mathf.Clamp01((Time.time-held.start)/charge):1;equipment[id]=state;
                // Bots submit each shot after a fresh aim and safety decision.
                if(actor.IsBot)continue;
                if(state.kind==EquipmentKind.StockPistol&&state.shotgun&&held.burst>=3)continue;
                if(!spec.automatic&&!(state.kind==EquipmentKind.Chainsaw&&state.shotgun)&&held.burst>0)continue;
                var shot = new EquipmentCommand { position = held.pose.position, forward = held.pose.rotation * Vector3.forward };
                if (state.kind == EquipmentKind.ChainGun)
                {
                    TickHeldChaingun(id, held, shot, spec.cooldown * ChaingunIntervalScale);
                }
                else if (AttackEquipment(id, state, shot) && heldWeapons.TryGetValue(id, out held))
                {
                    held.burst++;
                }
            }
            TickMagazines(dt);
            TickArsenalProjectiles(dt);
        }
        void TickHeldChaingun(string id, HeldWeapon held, EquipmentCommand shot, float interval)
        {
            double now = Time.timeAsDouble;
            double oldest = now - interval * (ChaingunShotsPerFrame - 1);
            double due = held.nextChaingunShot > 0 ? Math.Max(oldest, held.nextChaingunShot) : now;
            for (int i = 0; i < ChaingunShotsPerFrame && due <= now; i++)
            {
                // Keep accepted shots on an absolute clock. The cooldown table also
                // serves weapon switching and one-shot requests, so it cannot carry bursts.
                if (!AttackEquipment(id, EquipmentFor(id), shot, scheduled: true) ||
                    !heldWeapons.TryGetValue(id, out held)) break;
                due += interval;
                held.nextChaingunShot = due;
            }
        }

        // The ordinary attack validator still checks actor, life, mode, muzzle and cover.
        bool AttackEquipment(string id,EquipmentCommand command)=>AttackEquipment(id,EquipmentFor(id),command);
        bool AttackArsenal(string id,IModeActor source,MatchPlayerFrame sourceFrame,EquipmentState state,EquipmentCommand command,bool scheduled)
        {
            var spec=EquipmentSpecifications.Get(state.kind);float required=state.kind==EquipmentKind.Chainsaw&&state.shotgun?WheelSpinUp:spec.charge;
            if(required>0)
            {
                if(!heldWeapons.TryGetValue(id,out var held)){heldWeapons[id]=new HeldWeapon{start=Time.time,seen=Time.time,pose=new Pose(command.position,Quaternion.LookRotation(command.forward))};return false;}
                if(Time.time-held.start<required)return false;
            }
            PrepareRocketCandy(state);
            if(state.reloadRemaining>0||state.embedRemaining>0)return false;
            if(spec.magazine>0&&(!spec.melee||state.shotgun)){if(!state.magazineInitialized){state.rounds=spec.magazine;state.magazineInitialized=true;}if(state.rounds<=0){BeginMagazineReload(id,state);return false;}}
            bool chaingun = state.kind == EquipmentKind.ChainGun;
            bool activeSchedule = chaingun && heldWeapons.TryGetValue(id, out var schedule) && schedule.nextChaingunShot > 0;
            // A simultaneous direct request cannot add shots to an already running human burst.
            if (activeSchedule && !scheduled && !source.IsBot) return false;
            if (!command.trackedMelee && !(activeSchedule && scheduled) &&
                weaponCooldown.TryGetValue(id, out float ready) && Time.time < ready) return false;
            float cooldown=state.kind==EquipmentKind.StockPistol&&state.shotgun?.095f:state.kind==EquipmentKind.LaserAxe&&state.shotgun?1.2f:state.kind==EquipmentKind.Chainsaw&&state.shotgun?WheelLaunchInterval:spec.cooldown;
            if (chaingun) cooldown *= ChaingunIntervalScale;
            bool projectile=spec.projectileSpeed>0||state.kind==EquipmentKind.Chainsaw&&state.shotgun;
            if(projectile&&arsenalProjectiles.Count>=64)return false;
            if (state.kind == EquipmentKind.PretzelPinwheel && arsenalProjectiles.Exists(p => p.kind == state.kind && p.owner == id)) return false;
            var direction=command.forward.normalized;
            bool spiker = state.kind == EquipmentKind.DualUzi;
            bool spikerLeft = command.handSpecific ? command.left : state.leftHanded;
            if (spiker)
            {
                // Older snapshots and dropped magazines carry only the combined round count.
                int combinedSpent = spec.magazine - state.rounds;
                if (state.spikerLeftSpent + state.spikerRightSpent != combinedSpent)
                {
                    state.spikerLeftSpent = (combinedSpent + (state.leftHanded ? 1 : 0)) / 2;
                    state.spikerRightSpent = combinedSpent - state.spikerLeftSpent;
                }
                if (!command.handSpecific && (spikerLeft ? state.spikerRightSpent < state.spikerLeftSpent :
                    state.spikerLeftSpent < state.spikerRightSpent)) spikerLeft = !spikerLeft;
            }
            if(spiker&&!command.handSpecific&&spikerLeft!=state.leftHanded)
            {
                var actor=FindActor(id);
                if(actor?.gameObject.GetComponent<IEnemyActor>()?.ArchetypeId!="mushroom")
                {
                    if(actor==null)return false;
                    var primary=actor.HandPose(state.leftHanded);
                    var secondary=actor.HandPose(!state.leftHanded);
                    if(!Finite(primary.position)||!Finite(secondary.position))return false;
                    var primaryForward=primary.rotation*Vector3.forward;
                    var secondaryForward=secondary.rotation*Vector3.forward;
                    if(!Finite(primaryForward)||!Finite(secondaryForward)||primaryForward.sqrMagnitude<.5f||primaryForward.sqrMagnitude>2||secondaryForward.sqrMagnitude<.5f||secondaryForward.sqrMagnitude>2)return false;
                    // Transfer the validated scaled muzzle offset between the actual two grip poses.
                    var offset=Quaternion.Inverse(primary.rotation)*(command.position-primary.position);
                    var alternate=secondary.position+secondary.rotation*offset;
                    if(!Finite(offset)||!Finite(alternate)||(alternate-actor.ViewPose.position).sqrMagnitude>4)return false;
                    if(Physics.Linecast(actor.ViewPose.position,alternate,(1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore))return false;
                    command.position=alternate;
                    direction=secondaryForward.normalized;
                }
            }
            int spikerCrystal = 0;
            if (spiker)
            {
                int spent = spikerLeft ? state.spikerLeftSpent : state.spikerRightSpent;
                if (spent >= spec.magazine / 2) return false;
                // 1–5 are the left set. 6–10 are the right set. Six shots spend each crystal.
                spikerCrystal = (spikerLeft ? 1 : 6) + spent / 6;
                if (spikerLeft) state.spikerLeftSpent++;
                else state.spikerRightSpent++;
            }
            int firedCandyVariant=state.kind==EquipmentKind.BananaSplit ? spec.magazine-state.rounds : state.rocketCandyVariant;
            bool spendsRound = spec.magazine > 0 && (!spec.melee || state.shotgun);
            bool rangedHitscan = !projectile && (!spec.melee || state.kind == EquipmentKind.LaserAxe && state.shotgun);
            bool checkBotContact = rangedHitscan && source.IsBot;
            int roundsAfterShot = state.rounds - (spendsRound ? 1 : 0);
            if (!checkBotContact) CommitEquipmentShot(id,state,command,cooldown,spendsRound);
            if(projectile)
            {
                arsenalProjectiles.Add(new ArsenalProjectile{id=++nextArsenalProjectile,owner=id,kind=state.kind,rocketCandyVariant=firedCandyVariant,spikerCrystal=spikerCrystal,bornAt=Time.time,position=command.position,velocity=direction*(state.kind==EquipmentKind.Chainsaw?22:spec.projectileSpeed),life=state.kind==EquipmentKind.BananaSplit?spec.range/spec.projectileSpeed:state.kind==EquipmentKind.PretzelPinwheel?2f:state.kind==EquipmentKind.DualUzi?.85f:state.kind==EquipmentKind.GrenadeLauncher?3.5f:5});
                PublishArsenalState();AnnounceEquipment(id,state,EquipmentAction.Shot,command.position,rocketCandyVariant:firedCandyVariant,spikerCrystal:spikerCrystal);return true;
            }
            float range=state.kind==EquipmentKind.LaserAxe&&state.shotgun?35:spec.range;
            float radius=state.kind==EquipmentKind.LaserAxe&&state.shotgun?.5f:spec.radius;
            float spread=state.kind==EquipmentKind.StockPistol?(state.shotgun?.002f:spec.spread*(1+Mathf.Min(3,heldWeapons.TryGetValue(id,out var recoil)?recoil.burst*.15f:0))):spec.spread;
            if (chaingun) spread *= ChaingunSpreadScale;
            float shotDamage = chaingun ? spec.damage * ChaingunDamageScale : spec.damage;
            int spreadStep=spec.magazine>0?spec.magazine-roundsAfterShot:0;
            if(spread>0)direction=(direction+Quaternion.LookRotation(direction)*new Vector3(Mathf.Sin(spreadStep*2.4f),Mathf.Cos(spreadStep*1.7f),0)*spread).normalized;
            bool defer = chaingun && scheduled;
            int count=Physics.SphereCastNonAlloc(command.position,radius,direction,plasmaHits,range,(1<<Layers.Block)|(1<<Layers.Surface)|(1<<Layers.Survivor)|1,QueryTriggerInteraction.Collide);
            if(count==plasmaHits.Length)
            {
                // Never resolve an uncertain contact. A bot can reassess; for a
                // human the accepted Chaingun round still produces a muzzle shot without a tracer.
                if (checkBotContact) return false;
                if (chaingun) AnnounceEquipment(id, state, EquipmentAction.Shot, command.position, deferUntilTick: defer);
                return true;
            }
            IModeActor target=null;float nearest=range;Vector3 endpoint=command.position+direction*range;bool contact=false;Vector3 contactPoint=endpoint;
            if(spec.melee)
            {
                int touching=Physics.OverlapSphereNonAlloc(command.position,radius,plasmaOverlaps,(1<<Layers.Survivor)|(1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Collide);
                if(touching==plasmaOverlaps.Length)return !checkBotContact;
                for(int i=0;i<touching;i++){var collider=plasmaOverlaps[i];var candidate=collider.GetComponentInParent<IModeActor>();if(candidate==source||collider.isTrigger&&candidate==null)continue;target=candidate;nearest=0;endpoint=command.position;contact=true;contactPoint=collider.ClosestPoint(command.position);break;}
            }
            for(int i=0;i<count;i++){var hit=plasmaHits[i];var candidate=hit.collider.GetComponentInParent<IModeActor>();if(candidate==source||hit.collider.isTrigger&&candidate==null||hit.distance>=nearest)continue;nearest=hit.distance;endpoint=command.position+direction*nearest;target=candidate;contact=true;contactPoint=hit.distance>0?hit.point:hit.collider.ClosestPoint(command.position);}
            if (checkBotContact)
            {
                if (target != null &&
                    ProtectedBotGunContact(sourceFrame,target.ActorId,ModeSimulation.TeamMode(Rules)))
                    return false;
                CommitEquipmentShot(id,state,command,cooldown,spendsRound);
            }
            // TickEquipment publishes the full bounded batch once this frame.
            AnnounceEquipment(id,state,EquipmentAction.Shot,command.position,new[]{endpoint},deferUntilTick:defer);
            if(target!=null)
            {
                float damage=shotDamage;
                if(spec.melee&&!(state.kind==EquipmentKind.LaserAxe&&state.shotgun))
                {
                    if(state.kind==EquipmentKind.Dagger)damage=target.MaxHealth*(target.Health>=target.MaxHealth-.01f?.34f:.5f)*EquipmentSpecifications.WeaponDamageBoost;
                    else if(state.kind==EquipmentKind.FlamingMarshmallow)damage=target.MaxHealth*.5f*EquipmentSpecifications.WeaponDamageBoost;
                    else if(state.kind==EquipmentKind.SawStaff||state.kind==EquipmentKind.Chainsaw||state.kind==EquipmentKind.LaserAxe)damage=target.MaxHealth*EquipmentSpecifications.WeaponDamageBoost;
                }
                bool alive=target.Alive;bool accepted=ArsenalDamage(source,target,damage,direction*spec.push+Vector3.up*.4f,contactPoint,!spec.melee||state.kind==EquipmentKind.LaserAxe&&state.shotgun);
                if(accepted)AnnounceEquipment(id,state,EquipmentAction.Impact,contactPoint,deferUntilTick:defer);
                if(accepted && spec.melee && !state.shotgun)
                {
                    bool heavyKill=alive&&!target.Alive&&state.kind is EquipmentKind.SawStaff or EquipmentKind.Chainsaw or EquipmentKind.LaserAxe;
                    RecordMeleeContact(id,state,target,contactPoint,heavyKill?.65f:.22f);
                }
            }
            else if(contact&&source!=null)AnnounceEquipment(id,state,EquipmentAction.Impact,contactPoint,deferUntilTick:defer);
            if (contact) ApplyContactSplash(source, shotDamage, contactPoint - direction * .05f, rangedHitscan, target);
            return true;
        }
        void RecordMeleeContact(string id, EquipmentState state, IModeActor target, Vector3 point, float duration)
        {
            if (!Finite(point) || string.IsNullOrEmpty(target.ActorId)) return;
            if (state.builtIn)
            {
                if (!equipment.TryGetValue(id,out var underlying))
                    underlying=new EquipmentState { actor=id };
                state=underlying;
            }
            state.embeddedVictim = target.ActorId;
            state.embeddedPoint = point;
            state.embedRemaining = duration;
            equipment[id] = state;
        }
        static void PrepareRocketCandy(EquipmentState state)
        {
            if(state.kind!=EquipmentKind.RocketLauncher)return;
            int capacity=EquipmentSpecifications.Get(state.kind).magazine;
            state.rounds=state.magazineInitialized?Mathf.Clamp(state.rounds,0,capacity):capacity;
            state.magazineInitialized=true;
            if(state.rocketCandyVariant<1||state.rocketCandyVariant>RocketCandy.VariantCount)
                state.rocketCandyVariant=UnityEngine.Random.Range(1,RocketCandy.VariantCount+1);
        }

        void BeginMagazineReload(string id,EquipmentState state)
        {
            if(state.reloadRemaining>0)return;
            if(state.kind==EquipmentKind.RocketLauncher)
            {
                int next=UnityEngine.Random.Range(1,RocketCandy.VariantCount);
                state.rocketCandyVariant=next>=state.rocketCandyVariant?next+1:next;
            }
            if (state.kind == EquipmentKind.ChainGun)
            {
                state.triggerHeld = false;
                state.charge = 0;
            }
            state.reloadRemaining=EquipmentSpecifications.Get(state.kind).reloadSeconds;equipment[id]=state;
            AnnounceEquipment(id,state,EquipmentAction.Reload,FindActor(id)?.ViewPose.position??Vector3.zero);
        }
        // Chaingun rounds carry remaining thermal capacity in whole shot units.
        // The existing lock timer protects the overheated gun until a full cool-down.
        void TickMagazines(float dt)
        {
            var chaingun = EquipmentSpecifications.Get(EquipmentKind.ChainGun);
            chaingunCoolingCredit += dt * chaingun.magazine / chaingun.reloadSeconds;
            int cooledShots = Mathf.FloorToInt(chaingunCoolingCredit);
            chaingunCoolingCredit -= cooledShots;
            foreach (var pickup in pickups)
            {
                if (pickup.kind != EquipmentKind.ChainGun || pickup.rounds < 0 ||
                    pickup.rounds >= chaingun.magazine) continue;
                if (pickup.rounds == 0)
                {
                    if (pickup.availableIn <= 0) pickup.rounds = chaingun.magazine;
                }
                else pickup.rounds = Mathf.Min(chaingun.magazine, pickup.rounds + cooledShots);
            }
            foreach(var pair in equipment)
            {
                var state=pair.Value;var spec=EquipmentSpecifications.Get(state.kind);
                if (state.kind == EquipmentKind.Blaster)
                {
                    CoolBlaster(pair.Key, state, dt);
                    continue;
                }
                PrepareRocketCandy(state);
                if(spec.magazine>0&&!state.magazineInitialized){state.rounds=spec.magazine;state.magazineInitialized=true;}
                if (state.kind == EquipmentKind.PretzelPinwheel && state.rounds == 0 &&
                    arsenalProjectiles.Exists(p => p.owner == pair.Key && p.kind == state.kind))
                    continue;
                if(state.reloadRemaining>0){state.reloadRemaining=Mathf.Max(0,state.reloadRemaining-dt);if(state.reloadRemaining==0){state.rounds=spec.magazine;state.spikerLeftSpent=state.spikerRightSpent=0;if(heldWeapons.TryGetValue(pair.Key,out var held)){held.start=Time.time;held.nextChaingunShot=0;if(state.kind!=EquipmentKind.RocketLauncher)held.burst=0;}}}
                if (state.kind == EquipmentKind.ChainGun && !state.triggerHeld && state.reloadRemaining <= 0)
                    state.rounds = Mathf.Min(chaingun.magazine, state.rounds + cooledShots);
                if(state.embedRemaining>0){state.embedRemaining=Mathf.Max(0,state.embedRemaining-dt);if(state.embedRemaining==0)state.embeddedVictim=null;}
            }
        }
        bool ArsenalDamage(IModeActor source,IModeActor target,float damage,Vector3 push,Vector3 point,bool shot=true)
        {
            if(source==null||target==null)return false;var p=simulation.Find(target.ActorId);
            if(p==null||!p.frame.alive||p.frame.dying||p.frame.role=="hand"||p.frame.role=="spectator"||source!=target&&source.Team>=0&&source.Team==target.Team&&!Rules.friendlyFire)return false;
            if(MysteryActive&&source.gameObject.GetComponent<IEnemyActor>()?.IsEnemy!=true&&target.gameObject.GetComponent<IEnemyActor>()?.IsEnemy!=true&&MysteryPunch(source.ActorId,target.ActorId,ref damage))return false;
            ApplyCombatImpact(source,target,damage,push,point,shot);
            return true;
        }
        // A small secondary impact softens clean misses without turning ordinary shots or swings into grenades.
        void ApplyContactSplash(IModeActor source, float damage, Vector3 point, bool shot,
            IModeActor direct = null, Dictionary<IModeActor, (float damage, Vector3 point)> directHits = null)
        {
            if (MysteryActive) return;
            const float reach = .8f * EquipmentSpecifications.WeaponSplashBoost;
            const int cover = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            foreach (var target in actors.Values)
            {
                if (!NetworkActors.Alive(target) || target == source || target == direct ||
                    directHits?.ContainsKey(target) == true) continue;
                var delta = target.transform.position + Vector3.up * EquipmentSpecifications.PlasmaDamageHeight - point;
                if (delta.sqrMagnitude >= reach * reach) continue;
                float distance = delta.magnitude;
                if (distance > .08f && Physics.Raycast(point, delta / distance, distance - .04f, cover, QueryTriggerInteraction.Ignore))
                    continue;
                float falloff = 1 - distance / reach;
                ArsenalDamage(source, target, damage * .25f * falloff, delta.normalized * falloff, point, shot);
            }
        }

        void TickArsenalProjectiles(float dt)
        {
            if(simulation.Phase!=RoundPhase.Playing){arsenalProjectiles.Clear();frame.weaponProjectiles=Array.Empty<EquipmentProjectileFrame>();return;}
            for(int i=arsenalProjectiles.Count-1;i>=0;i--)
            {
                var shot=arsenalProjectiles[i];var spec=EquipmentSpecifications.Get(shot.kind);bool done=false;
                if (shot.kind == EquipmentKind.PretzelPinwheel)
                {
                    if (TickPretzel(shot, spec, dt)) arsenalProjectiles.RemoveAt(i);
                    continue;
                }
                int overlaps=Physics.OverlapSphereNonAlloc(shot.position,Mathf.Max(.08f,spec.radius),plasmaOverlaps,(1<<Layers.Block)|(1<<Layers.Surface)|(1<<Layers.Survivor)|1,QueryTriggerInteraction.Collide);
                for(int h=0;h<overlaps;h++){var shape=plasmaOverlaps[h];var actor=shape.GetComponentInParent<IModeActor>();if(actor?.ActorId==shot.owner||shape.isTrigger&&actor==null)continue;ImpactArsenal(shot,actor,shape.ClosestPoint(shot.position),actor==null);done=true;break;}
                if(done||overlaps==plasmaOverlaps.Length){arsenalProjectiles.RemoveAt(i);continue;}
                float elapsed=Mathf.Min(dt,Mathf.Max(0,Time.time-shot.bornAt));if(elapsed<=0)continue;
                int steps=Mathf.Clamp(Mathf.CeilToInt(elapsed/.025f),1,8);float step=elapsed/steps;
                for(int n=0;n<steps;n++)
                {
                    var delta=shot.velocity*step+Vector3.down*(spec.gravity*step*step*.5f);shot.velocity+=Vector3.down*spec.gravity*step;shot.life-=step;
                    int count=Physics.SphereCastNonAlloc(shot.position,Mathf.Max(.08f,spec.radius),delta.normalized,plasmaHits,delta.magnitude,(1<<Layers.Block)|(1<<Layers.Surface)|(1<<Layers.Survivor)|1,QueryTriggerInteraction.Collide);
                    if(count==plasmaHits.Length){done=true;break;}
                    float nearest=delta.magnitude;bool hit=false;IModeActor direct=null;Vector3 point=default;
                    for(int h=0;h<count;h++){var contact=plasmaHits[h];var actor=contact.collider.GetComponentInParent<IModeActor>();if(actor?.ActorId==shot.owner||contact.collider.isTrigger&&actor==null||contact.distance>nearest)continue;nearest=contact.distance;hit=true;direct=actor;point=contact.distance>0?contact.point:contact.collider.ClosestPoint(shot.position);}
                    shot.position+=delta.normalized*nearest;
                    if(hit||shot.life<=0){ImpactArsenal(shot,direct,point,hit&&direct==null);done=true;break;}
                }
                if(done)arsenalProjectiles.RemoveAt(i);
            }
        }
        // Remaining time also encodes outbound (>1) versus returning flight for host migration.
        bool TickPretzel(ArsenalProjectile shot, EquipmentSpecification spec, float dt)
        {
            var owner = FindActor(shot.owner);
            if (owner == null || !owner.Alive) return true;
            if (shot.life <= 1)
            {
                var hand = owner.HandPose(EquipmentFor(shot.owner).leftHanded).position;
                var delta = hand - shot.position;
                float step = 28 * dt;
                if (delta.sqrMagnitude <= step * step || shot.life <= dt) return true;
                shot.velocity = delta.normalized * 28;
                shot.position += shot.velocity * dt;
                shot.life -= dt;
                return false;
            }
            var direction = shot.velocity.normalized;
            float distance = shot.velocity.magnitude * Mathf.Min(dt, shot.life - 1);
            int mask = (1 << Layers.Block) | (1 << Layers.Surface) | (1 << Layers.Survivor) | 1;
            int count = Physics.SphereCastNonAlloc(shot.position,spec.radius,direction,plasmaHits,distance,mask,QueryTriggerInteraction.Collide);
            IModeActor victim = null;
            bool contact = false;
            for (int i=0; i<count && count<plasmaHits.Length; i++)
            {
                var hit=plasmaHits[i];
                var actor=hit.collider.GetComponentInParent<IModeActor>();
                if (actor==owner || hit.collider.isTrigger && actor==null || hit.distance>distance) continue;
                distance=hit.distance;
                victim=actor;
                contact=true;
            }
            shot.position += direction*distance;
            if (contact)
            {
                if (victim!=null) ArsenalDamage(owner,victim,spec.damage,direction*spec.push,shot.position);
                AnnounceEquipment(shot.owner,new EquipmentState{kind=shot.kind},EquipmentAction.Impact,shot.position);
            }
            shot.life = contact || count==plasmaHits.Length ? 1 : Mathf.Max(1,shot.life-dt);
            return false;
        }
        void RestoreArsenal(MatchFrame saved)
        {
            foreach(var shot in saved.weaponProjectiles??Array.Empty<EquipmentProjectileFrame>()){arsenalProjectiles.Add(new ArsenalProjectile{id=shot.id,kind=shot.kind,owner=shot.owner,rocketCandyVariant=shot.rocketCandyVariant,spikerCrystal=shot.spikerCrystal,bornAt=Time.time,position=shot.position,velocity=shot.velocity,life=shot.remaining});nextArsenalProjectile=Mathf.Max(nextArsenalProjectile,shot.id);}
        }
        void PublishArsenalState()
        {
            frame.weaponProjectiles=new EquipmentProjectileFrame[arsenalProjectiles.Count];
            for(int i=0;i<arsenalProjectiles.Count;i++){var s=arsenalProjectiles[i];frame.weaponProjectiles[i]=new EquipmentProjectileFrame{id=s.id,kind=s.kind,owner=s.owner,rocketCandyVariant=s.rocketCandyVariant,spikerCrystal=s.spikerCrystal,position=s.position,velocity=s.velocity,remaining=s.life};}
        }
        void ImpactArsenal(ArsenalProjectile shot,IModeActor direct,Vector3 contact,bool solidContact)
        {
            var source=FindActor(shot.owner);var spec=EquipmentSpecifications.Get(shot.kind);
            // The launch-mode impact flag marks a world contact for cosmetic wheel lodging.
            bool lodge = shot.kind==EquipmentKind.Chainsaw && solidContact;
            AnnounceEquipment(shot.owner,new EquipmentState{kind=shot.kind,shotgun=lodge},
                EquipmentAction.Impact,lodge?contact:shot.position,rocketCandyVariant:shot.rocketCandyVariant,spikerCrystal:shot.spikerCrystal);
            if(source==null)return;
            if (shot.kind is EquipmentKind.DualUzi or EquipmentKind.Chainsaw)
            {
                bool wheel = shot.kind == EquipmentKind.Chainsaw;
                float damage = wheel ? 55 * EquipmentSpecifications.WeaponDamageBoost : spec.damage;
                var direction = shot.velocity.normalized;
                if (direct != null) ArsenalDamage(source, direct, damage, direction * (wheel ? 8f : spec.push), contact);
                if (direct != null || solidContact)
                    ApplyContactSplash(source, damage, contact - direction * .05f, true, direct);
                return;
            }
            int count=Physics.OverlapSphereNonAlloc(shot.position,spec.blastRadius,plasmaOverlaps,1<<Layers.Survivor,QueryTriggerInteraction.Collide);
            arsenalVictims.Clear();
            for(int i=0;i<count;i++)
            {
                var shape=plasmaOverlaps[i];var target=shape.GetComponentInParent<IModeActor>();
                if(target==null)continue;
                var point=shape.ClosestPoint(shot.position);float distance=Vector3.Distance(point,shot.position);
                if(distance>.05f&&Physics.Raycast(shot.position,(point-shot.position).normalized,distance-.03f,(1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore))continue;
                float falloff=Mathf.Lerp(1,.2f,Mathf.Clamp01(distance/spec.blastRadius));var push=((point-shot.position).normalized+Vector3.up*.35f)*spec.push*falloff;
                if(arsenalVictims.Add(target))ArsenalDamage(source,target,spec.damage*falloff,push,point);
            }
        }
    }
}
