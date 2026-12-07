using Unity.Profiling;
using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using DeadlyJenga.CastlePrototype;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        public bool RequestPunch(GameObject source,Vector3 origin,Vector3 direction,float speed)
        {
            if(!source||!actorIds.TryGetValue(source,out string id)||direction.sqrMagnitude<.1f||float.IsNaN(speed)||float.IsInfinity(speed))return false;
            if(!Authority){CommandRequested?.Invoke("punch:"+JsonUtility.ToJson(new PunchCommand{origin=origin,direction=direction,speed=speed}));return true;}
            return Punch(id,origin,direction,speed);
        }
        [Serializable]public sealed class PunchCommand{public Vector3 origin,direction;public float speed;}
        public bool Punch(string id,Vector3 origin,Vector3 direction,float speed)
        {
            if(float.IsNaN(speed)||float.IsInfinity(speed)||float.IsNaN(origin.sqrMagnitude)||float.IsInfinity(origin.sqrMagnitude)||float.IsNaN(direction.sqrMagnitude)||float.IsInfinity(direction.sqrMagnitude))return false;
            var held=EquipmentFor(id);
            bool bash = UsesWeaponBash(held);
            if(held.builtIn&&held.drawn)return AttackEquipment(id,held,new EquipmentCommand{position=origin,forward=direction});
            if(held.drawn&&!held.roleIssued&&!bash)return false;
            if(held.drawn&&held.kind==EquipmentKind.SheriffHammer&&!bash)return AttackEquipment(id,held,new EquipmentCommand{action="attack",position=origin,forward=direction});
            var p=simulation.Find(id);var source=FindActor(id);
            if(p==null||source==null||!p.frame.alive||p.frame.role=="hand"||simulation.Phase!=RoundPhase.Playing||!RulesFor(source.gameObject).punchEnabled||simulation.CarriesFlag(id)||Time.time<p.nextPunch||speed<.4f||speed>50)return false;
            if((origin-source.ViewPose.position).sqrMagnitude>9||direction.sqrMagnitude<.1f)return false;
            var rules=RulesFor(source.gameObject);
            var profile=BashProfile(held.kind);
            if (bash)
            {
                var movement=source.gameObject.GetComponent<IMovementState>();
                if (movement?.Climbing==true || movement?.Vaulting==true || movement?.InputPaused==true ||
                    held.triggerHeld || held.reloadRemaining>0 ||
                    weaponCooldown.TryGetValue(id,out float shotReady) && Time.time<shotReady) return false;
                if (Physics.Linecast(source.ViewPose.position,origin,(1<<Layers.Block)|(1<<Layers.Surface)|1,
                    QueryTriggerInteraction.Ignore)) return false;
            }
            p.nextPunch=Time.time+(bash?Mathf.Max(profile.cooldown,rules.punchCooldown):rules.punchCooldown);direction.Normalize();
            AnnounceMysteryStrike(id);
            bool swordSwing=held.roleIssued&&held.drawn&&!bash&&held.kind==EquipmentKind.MurderSword;
            if(held.roleIssued&&held.drawn&&!bash&&!swordSwing)
                AnnounceEquipment(id,held,EquipmentAction.Shot,origin);
            var enemy=source.gameObject.GetComponent<IEnemyActor>();
            IModeActor target=null;float nearest=bash?profile.range:enemy?.IsEnemy==true&&enemy.ArchetypeId=="longhand"?3.4f:2.2f;
            foreach(var pair in actors)
            {
                if(pair.Key==id)continue;
                var other=pair.Value;var state=simulation.Find(pair.Key);
                if(!NetworkActors.Alive(other)||state==null||!state.frame.alive||state.frame.dying||state.frame.role=="hand"||state.frame.role=="spectator")continue;
                Vector3 delta=other.transform.position+Vector3.up*.6f-origin;
                float distance=delta.magnitude;
                if(distance>=nearest||distance<.01f||Vector3.Dot(delta/distance,direction)<.45f)continue;
                if(Physics.Raycast(origin,delta/distance,out var hit,distance,(1<<Layers.Block)|(1<<Layers.Surface),QueryTriggerInteraction.Ignore))continue;
                target=other;nearest=distance;
            }
            if (bash)
            {
                var endpoints=target==null?Array.Empty<Vector3>():new[]{target.transform.position+Vector3.up*.6f};
                AnnounceEquipment(id,held,EquipmentAction.Bash,origin,endpoints);
            }
            if(swordSwing)
            {
                if(target!=null)
                {
                    var torso=target.transform.position+Vector3.up*.6f;
                    var point=torso-(torso-origin).normalized*.20f;
                    AnnounceEquipment(id,held,EquipmentAction.Shot,origin,new[]{point});
                }
                else
                {
                    // Publish a contact point only if the swing reaches a surface.
                    const float bladeReach=1.4f;
                    int surfaces=(1<<Layers.Block)|(1<<Layers.Surface)|1;
                    bool hitSurface=Physics.SphereCast(origin,.16f,direction,out var contact,bladeReach,surfaces,QueryTriggerInteraction.Ignore);
                    AnnounceEquipment(id,held,EquipmentAction.Shot,origin,hitSurface?new[]{contact.point}:null);
                }
            }
            if(target==null)return true;
            string targetId=actorIds[target.gameObject];
            if(simulation.Shielded(targetId,direction))return true;
            if(held.roleIssued&&held.drawn&&held.kind==EquipmentKind.MurderSword&&nearest>.05f)
                {
                var torso=target.transform.position+Vector3.up*.6f;
                RecordMeleeContact(id,held,target,torso-(torso-origin).normalized*.20f,.24f);
            }
            float distanceScale=rules.punchDistance*(bash?profile.push:1);
            var push=Vector3.ProjectOnPlane(direction,Vector3.up).normalized*Mathf.Sqrt(2*9.81f*Mathf.Max(0,distanceScale))*.65f+Vector3.up*.8f;
            bool boostedBash = bash && held.kind != EquipmentKind.Blaster;
            float damage=rules.healthEnabled?rules.punchDamage*(bash?profile.damage/18f:1):0;
            if (boostedBash) damage *= EquipmentSpecifications.WeaponDamageBoost;
            if(source.gameObject.GetComponent<IEnemyActor>()?.IsEnemy!=true&&target.gameObject.GetComponent<IEnemyActor>()?.IsEnemy!=true&&MysteryPunch(id,targetId,ref damage,bash))return true;
            var targetState=simulation.Find(targetId);
            if(!rules.friendlyFire && (p.frame.team>=0&&p.frame.team==targetState?.frame.team || p.frame.role=="infected"&&targetState?.frame.role=="infected"))damage=0;
            if(!held.drawn&&!source.IsBot)PublishPunchContact(id,source,target,origin,direction);
            var impactPoint = target.transform.position + Vector3.up * .6f;
            ApplyCombatImpact(source,target,damage,push,impactPoint,false);
            if (boostedBash && damage > 0) ApplyContactSplash(source, damage, impactPoint, false, target);
            return true;
        }
        void PublishPunchContact(string attacker,IModeActor source,IModeActor target,Vector3 origin,Vector3 direction)
        {
            Collider body=target.gameObject.GetComponent<CharacterController>();
            if(!body)body=target.gameObject.GetComponentInChildren<CapsuleCollider>();
            if(!body||!body.enabled)return;
            float scale=Mathf.Max(.1f,source.gameObject.GetComponent<IMovementState>()?.Scale??1);
            var bounds=body.bounds;
            float radius=Mathf.Min(bounds.extents.x,bounds.extents.z,bounds.extents.y);
            if(radius<=0)return;
            var approach=origin-direction*.16f*scale;
            var axis=bounds.center;
            axis.y=Mathf.Clamp(approach.y,bounds.min.y+radius,bounds.max.y-radius);
            var outward=approach-axis;
            outward=outward.sqrMagnitude>.0001f?outward.normalized:-direction;
            var surface=axis+outward*radius;
            if((surface-origin).sqrMagnitude>.24f*.24f*scale*scale)return;
            if(expressions.Count>=32)expressions.RemoveAt(0);
            expressions.Add(new ExpressionFrame{id=++expressionSequence,actor=attacker,name="PunchContact",
                position=surface-outward*Mathf.Min(.085f*scale,radius*.55f),remaining=.55f});
            PublishEnemyActions();
        }
        public void ReceiveCommand(string sender,string command)
        {
            if(!Authority||string.IsNullOrEmpty(command)||command.Length>8192)return;
            if(command.StartsWith("equipment:",StringComparison.Ordinal)){try{EquipmentCommandFor(sender,JsonUtility.FromJson<EquipmentCommand>(command.Substring(10)));}catch(ArgumentException){}return;}
            if(command.StartsWith("blaster:",StringComparison.Ordinal)){try{FireBlaster(sender,JsonUtility.FromJson<BlasterCommand>(command.Substring(8)));}catch(ArgumentException){}return;}
            if(command.StartsWith("mystery:")){ReceiveMysteryCommand(sender,command.Substring(8));return;}
            if(command.StartsWith("punch:"))
            {try{var p=JsonUtility.FromJson<PunchCommand>(command.Substring(6));if(p!=null)Punch(sender,p.origin,p.direction,p.speed);}catch{}return;}
            if(command.StartsWith("spectate:")){if(int.TryParse(command.Substring(9),out int step))simulation.NextSpectator(sender,step);return;}
            // Configuration and powers are accepted only by the host's local UI command path.
        }
        public void ReceiveAdminCommand(string sender,string command)
        {
            var experience=RoomGameExperience.ForManagedMatch(session);
            if(experience)return; // Game commands require the versioned room channel.
            if(!SessionDevelopmentPolicy.CanExecutePeer(session,sender)||string.IsNullOrEmpty(command)||command.Length>8192)return;
            if(command=="start"){StartRoundAuthoritative();return;}
            if(command.StartsWith("hand:")){if(float.TryParse(command.Substring(5),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float time)&&!float.IsNaN(time)&&!float.IsInfinity(time))simulation.HandPower(sender,Mathf.Clamp(time,1,120));return;}
            if(command.StartsWith("configure:"))try{var rules=JsonUtility.FromJson<ModeRules>(command.Substring(10));if(rules!=null)ConfigureDevelopmentAuthorized(rules);}catch{}
        }
        static readonly ProfilerMarker eliminateMarker=new ProfilerMarker("DJ.Death.Eliminated");
        void OnEliminated(string id,EliminationOutcome outcome)
        {
            using var measurement=eliminateMarker.Auto();
            if(CuratedActorDeferred(id))return;
            var deadActor=FindActor(id);if(deadActor!=null)DropEquipment(id,deadActor.transform.position);
            if(corpseDeaths.Contains(id)){ApplyOutcome(id,outcome);return;}
            if(outcome==EliminationOutcome.FlyingHand)
            {
                pendingSpawns.Remove(id);
                ApplyOutcome(id,outcome);
                return;
            }
            if(transitionUntil.ContainsKey(id))return;
            var p=simulation.Find(id);if(p!=null){p.frame.dying=true;p.frame.deathProgress=0;p.frame.deathRemaining=.9f;p.frame.pendingOutcome=outcome.ToString();}
            transitionUntil[id]=Time.time+.9f;delayedOutcomes[id]=outcome;sinkStarted.Remove(id);
            if(p!=null){p.frame.sinking=false;p.frame.sinkProgress=0;}CaptureStats();
        }
        void TickTransitions()
        {
            if(!Authority||transitionUntil.Count==0)return;
            var done=new List<string>();foreach(var p in transitionUntil){var actor=simulation.Find(p.Key);if(actor!=null){actor.frame.deathRemaining=Mathf.Max(0,p.Value-Time.time);actor.frame.deathProgress=Mathf.Clamp01(1-actor.frame.deathRemaining/.9f);}if(Time.time>=p.Value)done.Add(p.Key);}
            foreach(string id in done){transitionUntil.Remove(id);var p=simulation.Find(id);if(p!=null){p.frame.dying=false;p.frame.deathProgress=0;p.frame.deathRemaining=0;p.frame.pendingOutcome=null;}var outcome=delayedOutcomes[id];delayedOutcomes.Remove(id);ApplyOutcome(id,outcome);}
        }
        static readonly ProfilerMarker outcomeMarker=new ProfilerMarker("DJ.Death.ApplyOutcome");
        void ApplyOutcome(string id,EliminationOutcome outcome)
        {
            using var measurement=outcomeMarker.Auto();
            if(CuratedActorDeferred(id))return;
            var enemy=FindActor(id)?.gameObject.GetComponent<IEnemyActor>();if(enemy?.IsEnemy==true){enemy.Despawn();return;}
            CaptureStats();
            if(id!=LocalActorId&&connectedHumans.Contains(id)){ResetRemoteHealth(id);RemoteEliminated?.Invoke(id,outcome);return;}
            if(id==LocalActorId&&outcome==EliminationOutcome.FlyingHand)
            {
                StartLocalTimedHand();
                return;
            }
            var actor=FindActor(id);if(actor==null)return;
            if(id!=LocalActorId&&!actor.IsBot){RemoteEliminated?.Invoke(id,outcome);return;}
            if(outcome==EliminationOutcome.Spectator){actor.ApplyModeRules(RulesFor(actor.gameObject));return;}
            if(id==LocalActorId)
            {
                if(outcome==EliminationOutcome.Spectator){actor.ApplyModeRules(RulesFor(actor.gameObject));return;}
                if(session.PlayingHand)session.SetRoleForMode(false);
            }
            Respawn(id,simulation.Find(id)?.frame.role??"survivor");CaptureStats();
        }
        static readonly ProfilerMarker respawnMarker=new ProfilerMarker("DJ.Death.Respawn");
        // Raised with the actor id and feet position each time the mode picks a spawn (read by checks).
        public static event Action<string,Vector3> SpawnChosen;
        // Bots that join after the round started still get the mode's spawn on arena-wide structures.
        readonly Dictionary<string,float> lateBotSpawns=new Dictionary<string,float>();
        bool lateBotSpawnsArmed;
        void TickLateBotSpawns()
        {
            if(lateBotSpawns.Count==0)return;
            var ready=new List<string>();foreach(var spawn in lateBotSpawns)if(Time.time>=spawn.Value)ready.Add(spawn.Key);
            foreach(var id in ready)
            {
                lateBotSpawns.Remove(id);
                var p=simulation.Find(id);
                if(p!=null&&p.frame.alive&&p.frame.role!="spectator"&&p.frame.role!="hand"&&FindActor(id)!=null)Respawn(id,p.frame.role);
            }
        }
        void Respawn(string id,string role)
        {
            using var measurement=respawnMarker.Auto();
            if(CuratedActorDeferred(id))return;
            var actor=FindActor(id);var p=simulation.Find(id);if(actor==null||p==null)return;
            if(id!=LocalActorId&&!actor.IsBot){pendingSpawns.Remove(id);ResetRemoteHealth(id);RemoteEliminated?.Invoke(id,EliminationOutcome.Respawn);return;}
            int ordinal=ParticipantOrdinal(p);
            Vector3 point=SpawnPoint(p.frame.team,ordinal,role,id);
            NoteSpawn(point);SpawnChosen?.Invoke(id,point);
            if(id==LocalActorId)ReserveSpawn(id,point);
            var rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane((Services.World?.Center??Vector3.zero)-point,Vector3.up).normalized+Vector3.forward*.001f);
            if(actor.gameObject.GetComponent<IPlayableCharacter>() is IPlayableCharacter playable)playable.Place(point,rotation);
            else actor.gameObject.GetComponent<ITeleportable>()?.Teleport(point,rotation);
            actor.ApplyModeRules(RulesFor(actor.gameObject));
        }
        readonly Dictionary<string,Pose> powerReturnOverrides=new Dictionary<string,Pose>();
        public Pose OutcomeSpawn(string id,bool reserve=false)
        {
            if(powerReturnOverrides.TryGetValue(id,out var powerReturn)){powerReturnOverrides.Remove(id);return powerReturn;}
            if(MysteryActive&&mystery.IsDowned(id)){var actor=FindActor(id);if(actor!=null)return new Pose(actor.transform.position,actor.transform.rotation);}
            var p=simulation.Find(id);var point=SpawnPoint(p?.frame.team??-1,ParticipantOrdinal(p),p?.frame.role??"survivor",id);
            NoteSpawn(point);SpawnChosen?.Invoke(id,point);
            if(reserve)ReserveSpawn(id,point);
            var direction=Vector3.ProjectOnPlane((Services.World?.Center??Vector3.zero)-point,Vector3.up);
            return new Pose(point,direction.sqrMagnitude>.01f?Quaternion.LookRotation(direction):Quaternion.identity);
        }
        int ParticipantOrdinal(ModeSimulation.Participant target)
        {
            int n=0;foreach(var p in simulation.Participants){if(p==target)break;if(!ModeSimulation.TeamMode(Rules)||p.frame.team==target?.frame.team)n++;}return n;
        }
        bool localTimedHand;
        Pose? remoteHandReturn;

        bool StartLocalTimedHand()
        {
            if(!session||!NetworkActors.Alive(session.Player)||session.VisitingLobby||
                CuratedActorDeferred(LocalActorId))return false;
            var survivor=session.Player.transform;
            var spawn=FindHandPowerSpawn(survivor.position);
            if(!session.TryEnterTimedHand(new Pose(spawn,survivor.rotation)))return false;
            localTimedHand=true;
            remoteHandReturn=null;
            return true;
        }

        static Vector3 FindHandPowerSpawn(Vector3 feet)
        {
            const int solids=(1<<Layers.Block)|(1<<Layers.Surface)|1;
            var world=Services.World;
            var center=feet+Vector3.up*2;
            if(world!=null)center.y=Mathf.Max(center.y,world.WaterHeight(center)+1.5f);
            if(!Physics.CheckSphere(center,.76f,solids,QueryTriggerInteraction.Ignore))return center;
            for(int i=0;i<8;i++)
            {
                float angle=i*Mathf.PI*.25f;
                var at=center+new Vector3(Mathf.Cos(angle)*2.1f,.35f,Mathf.Sin(angle)*2.1f);
                if(!Physics.CheckSphere(at,.76f,solids,QueryTriggerInteraction.Ignore))return at;
            }
            center.y=Mathf.Max(center.y+2,(world?.TopHeight??center.y)+2.5f);
            return center;
        }

        static bool IsTimedHand(MatchPlayerFrame row)=>row!=null&&row.alive&&
            row.role=="hand"&&row.handPowerRemaining>0;

        MatchPlayerFrame LocalPowerFrame()
        {
            if(frame.players==null)return null;
            foreach(var row in frame.players)if(row.id==LocalActorId)return row;
            return null;
        }

        void SyncLocalTimedHand()
        {
            if(!session||session.VisitingLobby||CuratedActorDeferred(LocalActorId)||
                session.Network&&session.Network.WaitingForWorld)return;
            var self=LocalPowerFrame();
            if(IsTimedHand(self))
            {
                if(!localTimedHand||!session.PlayingHand)StartLocalTimedHand();
                return;
            }
            if(!localTimedHand||self==null)return;
            var at=remoteHandReturn??new Pose(HandReturnPoint(FindParticipantRoot(LocalActorId)),Quaternion.identity);
            localTimedHand=false;
            remoteHandReturn=null;
            if(session.PlayingHand)session.SetRoleForMode(false);
            if(self.alive&&self.role!="spectator"&&NetworkActors.Alive(session.Player))
                session.Player.Place(at.position,at.rotation);
        }

        Vector3 HandReturnPoint(Transform root)
        {
            var flyer=root?root.GetComponent<IFlyingState>():null;
            var near=flyer?.ContactBodies!=null&&flyer.ContactBodies.Count>0&&flyer.ContactBodies[0]
                ?flyer.ContactBodies[0].position:flyer?.Anchor?flyer.Anchor.position:root?root.position:
                Services.World?.SafeSpawnPoint()??Vector3.zero;
            return SafeHandReturn(near);
        }

        void OnPowerFinished(string id)
        {
            var point=HandReturnPoint(FindParticipantRoot(id));
            if(id!=LocalActorId)powerReturnOverrides[id]=new Pose(point,Quaternion.identity);
            ApplyOutcome(id,EliminationOutcome.Respawn);
            if(id==LocalActorId)
            {
                localTimedHand=false;
                if(session.PlayingHand)session.SetRoleForMode(false);
                session.Player.Place(point,Quaternion.identity);
            }
        }
        Vector3 SafeHandReturn(Vector3 near)
        {
            for(int i=0;i<37;i++)
            {
                float angle=i*2.399963f,radius=i==0?0:2+i/12*3;
                var origin=near+new Vector3(Mathf.Sin(angle)*radius,3,Mathf.Cos(angle)*radius);
                if(!Physics.Raycast(origin,Vector3.down,out var hit,160,(1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore)||hit.normal.y<.65f)continue;
                if(Services.World is IWorldQuery world&&hit.point.y<=world.WaterHeight(hit.point)+.20f)continue;
                if(Rules.island!=IslandRule.Walkable&&!Climbables.TryGet(hit.collider,out _))continue;
                var point=hit.point+Vector3.up*.06f;
                if(!Physics.CheckCapsule(point+Vector3.up*.28f,point+Vector3.up*1.5f,.25f,(1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore))return point;
            }
            return Services.World?.SafeSpawnPoint()??near;
        }
        public void ApplyRemoteOutcome(EliminationOutcome outcome,Vector3 spawn,Quaternion rotation,string role)
        {
            if(CuratedActorDeferred(LocalActorId))return;
            if(Authority||session==null)return;
            if(outcome==EliminationOutcome.FlyingHand)
            {
                // The current authoritative frame also recovers this transition after a rejoin.
                SyncLocalTimedHand();
                return;
            }
            if(outcome==EliminationOutcome.Spectator)return;
            if(localTimedHand&&IsTimedHand(LocalPowerFrame()))
            {
                remoteHandReturn=new Pose(spawn,rotation);
                return;
            }
            if(session.PlayingHand)session.SetRoleForMode(false);
            session.Player.Place(spawn,rotation);
            if(outcome==EliminationOutcome.Respawn)session.ConfirmMatchSpawn();
        }
        void OnPhase(RoundPhase phase)
        {
            if(phase==RoundPhase.Countdown){ResetObjectiveDirector("New round");ResetBotPerception();mystery=null;ClearMysteryBodies();}
            if(phase==RoundPhase.Waiting||phase==RoundPhase.Victory||phase==RoundPhase.Results)ResetObjectiveDirector("Round phase changed");
            if(phase==RoundPhase.Playing){StartOpeningWeapons();ConfigureStatCollectors();BeginMystery();analyzer=new RoundStatAnalyzer(Time.timeAsDouble);sinkStarted.Clear();ResetDisasterRotation();disasters.Reset(Rules,simulation.Elapsed);CaptureStats();GameEvents.RaiseRoundStarted();}
            if(phase==RoundPhase.Victory)
            {
                FinishMysteryReplay();
                CaptureStats();
                FinishReport();
                GameEvents.RaiseRoundEnded();
                DemoDisasters.StopAll(session);
            }
        }
        static readonly ProfilerMarker captureStatsMarker=new ProfilerMarker("DJ.Match.CaptureStats");
        readonly List<SurvivorStatSample> statSamples = new List<SurvivorStatSample>();
        void CaptureStats()
        {
            using var measurement=captureStatsMarker.Auto();
            if(!Authority||stats==null||analyzer==null)return;
            statSamples.Clear();
            foreach(var p in simulation.Participants)if(p.present)statSamples.Add(new SurvivorStatSample(p.frame.id,p.frame.alive&&!p.frame.dying&&p.frame.role!="infected"&&p.frame.role!="hand"&&p.frame.role!="spectator",p.frame.bot,p.frame.height));
            LatestStats=stats.Sample(statSamples,Time.timeAsDouble);analyzer.Observe(LatestStats);
        }
        void OnOwnership(int block,int team)
        {
            var bodies=Services.World?.Blocks;if(bodies==null||block<0||block>=bodies.Count||!bodies[block])return;
            var color=team>=0?ModeNames.Colors[team]:Color.white;
            bodies[block].GetComponent<IBlockOwnership>()?.SetOwner(team,color);
            if(team>=0)GameEvents.RaiseEmoted(bodies[block].gameObject,"BlockClaimed");
        }
    }
}
