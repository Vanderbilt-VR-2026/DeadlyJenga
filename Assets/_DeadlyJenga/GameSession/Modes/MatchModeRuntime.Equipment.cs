using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime : IEquipmentRuntime, IEquipmentStateReader, IPairedEquipmentRuntime, IXrMeleeRuntime, IPoweredEquipmentRuntime, IDemoEquipmentControls
    {
        readonly HashSet<string> holsteredDaggers = new HashSet<string>();
        readonly Dictionary<string,bool> equipmentHands=new Dictionary<string,bool>();
        readonly Dictionary<string,EquipmentState> equipment=new Dictionary<string,EquipmentState>();
        // Q94: running speed/jump powers live beside the single item slot, so they never replace or drop a weapon.
        readonly Dictionary<string,EquipmentState> activePowers=new Dictionary<string,EquipmentState>();
        readonly List<string> expiredPowers=new List<string>();
        readonly List<EquipmentPickup> pickups=new List<EquipmentPickup>();
        readonly Dictionary<IEquipmentPickupSource,int> authoredPickups=new Dictionary<IEquipmentPickupSource,int>();
        readonly Dictionary<string,float> weaponCooldown=new Dictionary<string,float>();
        readonly Dictionary<string,float> thrustSeen=new Dictionary<string,float>();
        readonly HashSet<string> sheriffDrops=new HashSet<string>();
        readonly List<KeyValuePair<string,EquipmentState>> equipmentTick=new List<KeyValuePair<string,EquipmentState>>();
        readonly List<EquipmentState> publishedEquipment = new();
        readonly EquipmentState equipmentToPublish = new();
        int nextPickup;bool stationsSeeded;
        [Serializable] public sealed class EquipmentCommand
        {public string action;public int pickup;public bool swap,drawn,left,shotgun,thrust,held,handSpecific,secondary,trackedMelee;public Vector3 position,forward;public int dropRequest;}

        bool AllowsSurvivalPickup(EquipmentKind kind)=>Rules.mode!=GameModeKind.Survival||
            kind is EquipmentKind.Speed or EquipmentKind.Jump or EquipmentKind.FlyingHand;

        static bool AllowsEquipmentPickup(EquipmentKind kind) =>
            kind != EquipmentKind.FlyingHand && !ReservedLoadoutWeapon(kind);

        static readonly EquipmentState emptyEquipment = new EquipmentState();

        public EquipmentState EquipmentFor(string id)
        {
            var snapshot = new EquipmentState();
            ReadEquipment(id, snapshot);
            return snapshot;
        }

        public void ReadEquipment(string id, EquipmentState destination)
        {
            if(string.IsNullOrEmpty(id)){emptyEquipment.CopyTo(destination);return;}
            EquipmentState state=null,power=null;
            if(Authority){equipment.TryGetValue(id,out state);activePowers.TryGetValue(id,out power);}
            else foreach(var value in frame.equipment)if(value.actor==id){state=value;break;}
            // Q94: a power-only entry (an old snapshot) still counts as the running power.
            if(power==null&&state!=null&&IsMovementPower(state.kind))power=state;
            bool noHeldWeapon = state == null || state.kind is EquipmentKind.None or EquipmentKind.Speed or EquipmentKind.Jump;
            if (noHeldWeapon && AllowsSurvivalPickup(EquipmentKind.Dagger) &&
                Rules.defaultDagger && !PublicPvpLoadout && Rules.punchEnabled && simulation?.Phase == RoundPhase.Playing)
            {
                var p = simulation.Find(id);
                var actor = FindActor(id);
                if (p != null && p.frame.alive && !p.frame.dying && p.frame.role != "hand" && p.frame.role != "spectator" &&
                    !(actor != null && actor.gameObject.TryGetComponent<IEnemyActor>(out var enemy) && enemy.IsEnemy))
                {
                    emptyEquipment.CopyTo(destination);
                    destination.actor=id;
                    destination.kind=EquipmentKind.Dagger;
                    destination.activePower=power?.kind??EquipmentKind.None;
                    destination.remaining=power?.remaining??20;
                    destination.powerRemaining=power?.remaining??0;
                    destination.drawn=!holsteredDaggers.Contains(id);
                    destination.builtIn=true;
                    destination.embeddedVictim=state?.embeddedVictim;
                    destination.embeddedPoint=state?.embeddedPoint??Vector3.zero;
                    destination.embedRemaining=state?.embedRemaining??0;
                    if (!equipmentHands.TryGetValue(id, out bool left))
                        left = actor != null && actor.gameObject.TryGetComponent<IBlasterControls>(out var controls)
                            ? controls.LeftHanded : state?.leftHanded ?? false;
                    destination.leftHanded = left;
                    return;
                }
            }
            (state??emptyEquipment).CopyTo(destination);
            if(state==null)destination.actor=id;
            // Q94: the authority keeps powers beside the slot. Alone, a power keeps the old power-only shape.
            if (!Authority)
            {
                if (id == LocalActorId && frame.phase == RoundPhase.Playing &&
                    frame.revision <= confirmedPowerRevision && Time.time < confirmedPowerUntil &&
                    Time.unscaledTime < confirmedPowerFreshUntil)
                {
                    float remaining = confirmedPowerUntil - Time.time;
                    if (destination.kind == EquipmentKind.None || IsMovementPower(destination.kind))
                    {
                        destination.kind = confirmedPower;
                        destination.remaining = remaining;
                        destination.activePower = EquipmentKind.None;
                        destination.powerRemaining = 0;
                    }
                    else
                    {
                        destination.activePower = confirmedPower;
                        destination.powerRemaining = remaining;
                    }
                }
                return;
            }
            if(power==null||power==state)return;
            if(destination.kind==EquipmentKind.None){destination.kind=power.kind;destination.remaining=power.remaining;}
            else{destination.activePower=power.kind;destination.powerRemaining=power.remaining;}
        }
        static bool IsMovementPower(EquipmentKind kind)=>kind is EquipmentKind.Speed or EquipmentKind.Jump;
        internal const string WeaponPickupPrefix = "weapon-pickup:";
        internal const string FireCommandPrefix = "fire:";
        bool SendEquipment(EquipmentCommand command)
        {
            if(Authority)return EquipmentCommandFor(LocalActorId,command);
            string prefix = command.action == "pickup" ? WeaponPickupPrefix :
                command.action == "trigger" || command.action == "attack" && !command.trackedMelee
                ? FireCommandPrefix : "equipment:";
            CommandRequested?.Invoke(prefix + JsonUtility.ToJson(command));
            return true;
        }
        internal void ReceiveFireCommand(string actor, EquipmentCommand command)
        {
            if (Authority && command != null && !command.trackedMelee && command.action is "attack" or "trigger")
                EquipmentCommandFor(actor, command);
        }

        public bool RequestThrust(bool active)=>SendEquipment(new EquipmentCommand{action="thrust",thrust=active});
        public bool RequestPickup(int id,bool swap)
        {
            if (!Authority && CommandRequested == null) return false;
            if (!Authority && Array.Exists(frame.pickups, pickup => pickup.id == id && IsMovementPower(pickup.kind)))
            {
                CommandRequested?.Invoke("power-touch:" + id);
                return true;
            }
            return SendEquipment(new EquipmentCommand{action="pickup",pickup=id,swap=swap});
        }

        internal bool WeaponStillAvailable(int id) =>
            Authority && simulation.Phase == RoundPhase.Playing &&
            pickups.Exists(pickup => pickup.id == id && pickup.availableIn <= 0 && !IsMovementPower(pickup.kind));

        internal bool TryTakeRequestedWeapon(string actor, EquipmentCommand request) =>
            Authority && request?.action == "pickup" && EquipmentCommandFor(actor, request);

        EquipmentKind confirmedPower;
        int confirmedPowerRevision, confirmedPickup;
        float confirmedPowerUntil, confirmedPowerFreshUntil;

        internal bool PowerStillAvailable(int id) =>
            pickups.Exists(pickup => pickup.id == id && IsMovementPower(pickup.kind) && pickup.availableIn <= 0);

        internal bool TryTakeTouchedPower(string actor, int pickup, out EquipmentState power)
        {
            power = null;
            return Authority && PowerStillAvailable(pickup) &&
                EquipmentCommandFor(actor, new EquipmentCommand { action = "pickup", pickup = pickup }) &&
                activePowers.TryGetValue(actor, out power);
        }

        internal void ConfirmTouchedPower(int id, int revision, EquipmentKind kind, float remaining)
        {
            if (Authority || session.VisitingLobby || frame.phase != RoundPhase.Playing || id < 1 ||
                revision < frame.revision || revision < confirmedPowerRevision ||
                !IsMovementPower(kind) || !float.IsFinite(remaining) || remaining <= 0 || remaining > 20)
                return;
            confirmedPower = kind;
            confirmedPowerRevision = revision;
            confirmedPickup = id;
            confirmedPowerUntil = Time.time + remaining;
            confirmedPowerFreshUntil = Time.unscaledTime + 1.5f;
            HideConfirmedPickup(frame);
        }

        void HideConfirmedPickup(MatchFrame snapshot)
        {
            if (confirmedPickup == 0 || snapshot.phase != RoundPhase.Playing ||
                snapshot.revision > confirmedPowerRevision || Time.unscaledTime >= confirmedPowerFreshUntil) return;
            int index = Array.FindIndex(snapshot.pickups, pickup => pickup.id == confirmedPickup);
            if (index < 0) return;
            if (snapshot.pickups[index].station) snapshot.pickups[index].availableIn = 15;
            else snapshot.pickups = Array.FindAll(snapshot.pickups, pickup => pickup.id != confirmedPickup);
        }
        public bool RequestEquipment(bool drawn,bool leftHanded,bool shotgun)=>SendEquipment(new EquipmentCommand{action="state",drawn=drawn,left=leftHanded,shotgun=shotgun});
        public bool RequestEquipmentAttack(Pose muzzle)=>SendEquipment(new EquipmentCommand{action="attack",position=muzzle.position,forward=muzzle.rotation*Vector3.forward});
        public bool RequestHandAttack(Pose muzzle, bool left) => SendEquipment(new EquipmentCommand
        {
            action = "attack", position = muzzle.position, forward = muzzle.rotation * Vector3.forward,
            left = left, handSpecific = true
        });

        public bool RequestXrMeleeStrike(Pose pose, bool left) => SendEquipment(new EquipmentCommand
        {
            action = "attack", trackedMelee = true, position = pose.position, forward = pose.rotation * Vector3.forward, left = left
        });

        readonly Dictionary<(string actor, bool left), float> xrMeleeSamples = new();

        bool AcceptXrMeleeSample(string id, IModeActor actor, EquipmentState state, EquipmentCommand command)
        {
            if (actor.IsBot || !EquipmentSpecifications.Get(state.kind).melee ||
                (state.shotgun && state.kind is (EquipmentKind.LaserAxe or EquipmentKind.Chainsaw)) ||
                (command.left != state.leftHanded && state.kind != EquipmentKind.LaserClaws)) return false;
            if (actor.IsLocal && actor.gameObject.GetComponent<IPlayableCharacter>()?.IsVR != true) return false;
            var hand = actor.HandPose(command.left);
            if (!Finite(hand.position) || (hand.position - command.position).sqrMagnitude > 1.21f) return false;
            var key = (id, command.left);
            // Bound duplicate network samples without applying the weapon's desktop cooldown.
            if (xrMeleeSamples.TryGetValue(key, out var last) && Time.time - last < .065f) return false;
            xrMeleeSamples[key] = Time.time;
            return true;
        }
        readonly Dictionary<(string actor, EquipmentKind kind, bool left), float> handCooldowns = new();
        bool HandShotCoolingDown(string id, EquipmentState state, EquipmentCommand command) =>
            command.handSpecific && handCooldowns.TryGetValue((id, state.kind, command.left), out float ready) && Time.time < ready;

        void SetShotCooldown(string id, EquipmentState state, EquipmentCommand command, float cooldown)
        {
            if (command.handSpecific) handCooldowns[(id, state.kind, command.left)] = Time.time + cooldown;
            else weaponCooldown[id] = Time.time + cooldown;
        }
        bool EquipmentCommandFor(string id,EquipmentCommand command)
        {
            if(command?.action=="drop"&&!BeginManualDropRequest(id,command.dropRequest))return false;
            var actor=FindActor(id);var p=simulation.Find(id);
            if(command==null||actor==null||p==null||!p.frame.alive||p.frame.dying||p.frame.role=="hand"||p.frame.role=="spectator"||simulation.Phase!=RoundPhase.Playing||MysteryActive&&mystery.IsDowned(id))return false;
            if(command.action=="pickup")return TakeEquipment(id,command.pickup,command.swap);
            if(command.action=="drop")return DropEquipmentManually(id);
            if (command.action == "pvp-slot") return SelectPvpWeapon(id, actor, command.secondary);
            var state=EquipmentFor(id);if(state.kind==EquipmentKind.None)return false;
            if(command.action=="trigger")return HoldArsenalTrigger(id,state,command);
            if(command.action=="reload")return ReloadEquipmentManually(id,state,actor);
            if(command.action=="thrust")
            {
                if(state.kind!=EquipmentKind.PoweredArmor||command.thrust&&!state.drawn)return false;
                state.thrust=command.thrust;equipment[id]=state;thrustSeen[id]=Time.time;PublishEquipment();return true;
            }
            if(command.action=="state")
            {
                equipmentHands[id]=command.left;
                if(command.drawn&&(state.kind<EquipmentKind.Blaster||simulation.CarriesFlag(id)))return false;
                if (command.drawn && !CanUseEquipmentDuringTraversal(actor, state.kind, command.left)) return false;
                bool dual=EquipmentSpecifications.Get(state.kind).modeSwitch;
                bool drawChanged=state.drawn!=command.drawn,modeChanged=dual&&state.shotgun!=command.shotgun;
                StopArsenalTrigger(id);state.triggerHeld=false;if(state.kind!=EquipmentKind.Blaster)state.charge=0;
                state.drawn=command.drawn;if(!state.drawn)state.thrust=false;state.leftHanded=command.left;state.shotgun=dual&&command.shotgun;
                if (state.builtIn)
                {
                    if (state.drawn) holsteredDaggers.Remove(id);
                    else holsteredDaggers.Add(id);
                    if (PublicPvpLoadout) equipment[id] = state;
                    else if (equipment.TryGetValue(id, out var underlying)) underlying.leftHanded = command.left;
                }
                else equipment[id]=state;
                if(modeChanged)weaponCooldown[id]=Mathf.Max(Time.time+.4f,weaponCooldown.TryGetValue(id,out float ready)?ready:0);
                if(drawChanged)AnnounceEquipment(id,state,state.drawn?EquipmentAction.Draw:EquipmentAction.Holster,actor.ViewPose.position);
                if(modeChanged)AnnounceEquipment(id,state,EquipmentAction.ModeSwitch,actor.ViewPose.position);
                if(state.roleIssued&&MysteryActive)mystery.SetSpecial(id,state.drawn);
                PublishEquipment();return true;
            }
            return command.action=="attack"&&AttackEquipment(id,state,command);
        }
        public int RegisterPickup(IEquipmentPickupSource source)
        {
            if(!Authority||source==null||source.Kind<EquipmentKind.Speed||source.Kind>EquipmentKind.Dagger||!Finite(source.Position)||(float.IsNaN(source.Duration)||float.IsInfinity(source.Duration)))return 0;
            if(authoredPickups.TryGetValue(source,out int id))return id;
            var pickup=AddPickup(source.Kind,source.Position,Mathf.Clamp(source.Duration,.1f,20));if(pickup==null)return 0;
            authoredPickups[source]=pickup.id;PublishEquipment();return pickup.id;
        }
        EquipmentPickup AddPickup(EquipmentKind kind,Vector3 point,float remaining=20,bool station=false)
        {
            if(pickups.Count>=128||!Finite(point)||!AllowsSurvivalPickup(kind)||!AllowsEquipmentPickup(kind))return null;
            var pickup=new EquipmentPickup{id=++nextPickup,kind=kind,position=point,remaining=remaining,station=station};pickups.Add(pickup);return pickup;
        }
        static bool PickupPathClear(Vector3 origin, Vector3 point)
        {
            var delta = point - origin;
            float distance = delta.magnitude;
            return distance < .01f || !Physics.Raycast(origin, delta / distance, distance * .92f,
                (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore);
        }

        static bool PickupWithinReach(Vector3 hand, Vector3 eye, Vector3 point) =>
            (hand - eye).sqrMagnitude < 1.4f * 1.4f && (hand - point).sqrMagnitude <= .62f * .62f &&
            PickupPathClear(hand, point);

        bool TakeEquipment(string id,int pickupId,bool swap)
        {
            var actor=FindActor(id);var pickup=pickups.Find(x=>x.id==pickupId);
            if(actor==null||pickup==null||!AllowsEquipmentPickup(pickup.kind)||!AllowsSurvivalPickup(pickup.kind)||pickup.availableIn>0||Vector3.Distance(actor.transform.position,pickup.position)>1.65f)return false;
            var eye = actor.ViewPose.position;
            if (!PickupPathClear(eye, pickup.position) && (actor.IsBot ||
                !PickupWithinReach(actor.HandPose(true).position, eye, pickup.position) &&
                !PickupWithinReach(actor.HandPose(false).position, eye, pickup.position))) return false;
            // Q94: a power is collected by walking into it and never touches the item slot.
            if(IsMovementPower(pickup.kind))return TakePower(id,actor,pickup);
            equipment.TryGetValue(id, out var heldItem);
            bool replaceOther = PvpPickupReplacesOther(heldItem, pickup.kind);
            var previous = replaceOther
                ? pvpOtherSlot.TryGetValue(id, out var stored) ? stored.Copy() : new EquipmentState { actor = id, leftHanded = heldItem.leftHanded }
                : heldItem?.Copy() ?? EquipmentFor(id);
            // Only a power running (no item): the slot is empty, and the power keeps going.
            if(IsMovementPower(previous.kind)&&!previous.builtIn)previous=new EquipmentState{actor=id,leftHanded=previous.leftHanded};
            if(previous.kind!=EquipmentKind.None&&!previous.builtIn&&!swap)return false;
            if(MysteryActive&&pickup.kind==EquipmentKind.SheriffHammer&&mystery.Role(id)!=MysteryRole.Sheriff&&!mystery.CanRecoverDroppedSheriff(id))return false;
            if(previous.kind!=EquipmentKind.None&&!previous.builtIn&&!ReservedLoadoutWeapon(previous.kind))
            {
                // Keep the old pickup id for a station and create exactly one dropped item.
                if(pickups.Count>=128)return false;
                var dropPoint=pickup.position;
                if(pickup.station&&TryDropPosition(actor,out var beside,.70f)&&
                    (beside-pickup.position).sqrMagnitude>.09f)dropPoint=beside;
                var dropped=AddPickup(previous.kind,dropPoint,previous.remaining);
                if(dropped==null)return false;
                RetainDroppedCapacity(dropped,previous);
                dropped.rocketCandyVariant=previous.rocketCandyVariant;
                AnnounceEquipment(id,previous,EquipmentAction.Drop,dropPoint);
            }
            StopArsenalTrigger(id);thrustSeen.Remove(id);
            sheriffDrops.Remove(id);
            var mover=actor.gameObject.GetComponent<IMovementState>();
            bool drawOnPickup=swap&&!actor.IsBot&&pickup.kind>=EquipmentKind.Blaster&&
                pickup.kind<=EquipmentKind.Dagger&&pickup.kind!=EquipmentKind.PoweredArmor&&
                !(MysteryActive&&pickup.kind==EquipmentKind.SheriffHammer)&&!simulation.CarriesFlag(id)&&
                (mover==null||!mover.Climbing&&!mover.Vaulting);
            // A pickup draws the new weapon when permitted and puts the other category away.
            if (replaceOther) StorePvpWeapon(id, heldItem);
            equipment[id]=new EquipmentState{
                actor=id,kind=pickup.kind,remaining=pickup.remaining,rounds=Mathf.Max(0,pickup.rounds),
                rocketCandyVariant=pickup.rocketCandyVariant,magazineInitialized=pickup.rounds>=0,leftHanded=previous.leftHanded,drawn=drawOnPickup
            };
            PrepareRocketCandy(equipment[id]);
            if (pickup.kind >= EquipmentKind.Blaster) holsteredDaggers.Remove(id);
            if(drawOnPickup)
                weaponCooldown[id]=Mathf.Max(Time.time+.48f,weaponCooldown.TryGetValue(id,out float ready)?ready:0);
            if(MysteryActive&&pickup.kind==EquipmentKind.SheriffHammer){mystery.RecoverDroppedSheriff(id);equipment[id].roleIssued=true;}
            AnnounceEquipment(id,equipment[id],previous.kind==EquipmentKind.None?EquipmentAction.Pickup:EquipmentAction.Swap,pickup.position);
            if(pickup.station)pickup.availableIn=15;else pickups.Remove(pickup);
            randomPickups.Remove(pickup.id);
            if(MysteryActive)mystery.SetSpecial(id,false);
            if (actor.IsBot)
            {
                botPickupReceipts[(id, pickup.id)] = Time.time;
                botDirector?.CompleteInteraction(new BotDirectorActor {
                    id = id, team = actor.Team, body = actor.gameObject, position = actor.transform.position
                });
            }
            PublishEquipment();return true;
        }
        // Collecting the same power again refreshes it; a different power replaces it. The held item is untouched.
        bool TakePower(string id,IModeActor actor,EquipmentPickup pickup)
        {
            var power=new EquipmentState{actor=id,kind=pickup.kind,remaining=Mathf.Clamp(pickup.remaining,.1f,20)};
            activePowers[id]=power;
            if(equipment.TryGetValue(id,out var held)&&IsMovementPower(held.kind))equipment.Remove(id);
            AnnounceEquipment(id,power,EquipmentAction.Pickup,pickup.position);
            if(pickup.station)pickup.availableIn=15;else pickups.Remove(pickup);
            randomPickups.Remove(pickup.id);
            if (actor.IsBot)
            {
                botPickupReceipts[(id, pickup.id)] = Time.time;
                botDirector?.CompleteInteraction(new BotDirectorActor {
                    id = id, team = actor.Team, body = actor.gameObject, position = actor.transform.position
                });
            }
            PublishEquipment();return true;
        }
        static void RetainDroppedCapacity(EquipmentPickup pickup, EquipmentState state)
        {
            pickup.availableIn = state.kind == EquipmentKind.ChainGun ? Mathf.Max(1, state.reloadRemaining) : 1;
            pickup.rounds = state.magazineInitialized ? state.rounds : -1;
        }

        void DropEquipment(string id,Vector3 point)
        {
            pvpOtherSlot.Remove(id, out var other);
            if(sheriffDrops.Contains(id))return;
            StopArsenalTrigger(id);
            if(!equipment.TryGetValue(id,out var state))
            {
                if(!MysteryActive||mystery.Role(id)!=MysteryRole.Sheriff)return;
                state=new EquipmentState{actor=id,kind=EquipmentKind.SheriffHammer,remaining=20,roleIssued=true};
            }
            if(state.kind==EquipmentKind.SheriffHammer)sheriffDrops.Add(id);
            DropFallenWeapon(id, point, state);
            if (other != null) DropFallenWeapon(id, point, other, .95f);
            equipment.Remove(id);weaponCooldown.Remove(id);thrustSeen.Remove(id);PublishEquipment();
        }
        void DropFallenWeapon(string id, Vector3 point, EquipmentState state, float distance = .68f)
        {
            if (state.kind == EquipmentKind.None || ReservedLoadoutWeapon(state.kind)) return;
            if (pickups.Count >= 128)
            {
                var oldest = pickups.Find(item => !item.station);
                if (oldest != null) pickups.Remove(oldest);
            }
            var dropPoint = FallenEquipmentPosition(id, point, distance);
            var drop = AddPickup(state.kind, dropPoint, state.remaining);
            if (drop == null) return;
            RetainDroppedCapacity(drop, state);
            drop.rocketCandyVariant = state.rocketCandyVariant;
            AnnounceEquipment(id, state, EquipmentAction.Drop, dropPoint);
        }

        public bool SpawnEquipment(EquipmentKind kind)
        {
            if(!Authority||!DeadlyJenga.CastlePrototype.SessionDevelopmentPolicy.CanExecuteLocal(session)||kind<EquipmentKind.Speed||kind>EquipmentKind.CompactSidearm||session.PlayingHand||DemoSpectating)return false;
            var actor=FindActor(LocalActorId);if(actor==null)return false;
            var direction=Vector3.ProjectOnPlane(actor.ViewPose.rotation*Vector3.forward,Vector3.up).normalized;
            var point=actor.transform.position+direction*1.8f+Vector3.up*.35f;
            if(Physics.CheckSphere(point,.2f,(1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore))return false;
            bool added=AddPickup(kind,point)!=null;PublishEquipment();return added;
        }
        public bool GiveEquipment(EquipmentKind kind)
        {
            if(!Authority||!DeadlyJenga.CastlePrototype.SessionDevelopmentPolicy.CanExecuteLocal(session)||kind<EquipmentKind.Speed||kind>EquipmentKind.CompactSidearm||session.PlayingHand||DemoSpectating||simulation.Phase!=RoundPhase.Playing)return false;
            string id=LocalActorId;var actor=FindActor(id);var participant=simulation.Find(id);
            if(actor==null||participant==null||!participant.frame.alive||participant.frame.dying)return false;
            return GiveEquipmentTo(id,kind,true,true);
        }
        bool GiveEquipmentTo(string id,EquipmentKind kind,bool dropPrevious,bool publish,bool announce=true)
        {
            var actor=FindActor(id);if(actor==null||!AllowsSurvivalPickup(kind))return false;
            if(kind==EquipmentKind.FlyingHand){if(actor.IsBot)return false;DropEquipment(id,actor.transform.position);AnnounceEquipment(id,new EquipmentState{kind=kind},EquipmentAction.Pickup,actor.transform.position);simulation.HandPower(id,30);return true;}
            if(IsMovementPower(kind))
            {
                // Q94: a granted power runs beside the held item, like a collected one.
                var power=new EquipmentState{actor=id,kind=kind,remaining=20};
                activePowers[id]=power;
                AnnounceEquipment(id,power,EquipmentAction.Pickup,actor.ViewPose.position);
                if(publish)PublishEquipment();return true;
            }
            equipment.TryGetValue(id, out var heldItem);
            bool replaceOther = PvpPickupReplacesOther(heldItem, kind);
            var previous = replaceOther
                ? pvpOtherSlot.TryGetValue(id, out var stored) ? stored.Copy() : new EquipmentState { actor = id, leftHanded = heldItem.leftHanded }
                : heldItem?.Copy() ?? EquipmentFor(id);
            if(IsMovementPower(previous.kind)&&!previous.builtIn)previous=new EquipmentState{actor=id,leftHanded=previous.leftHanded};
            if(dropPrevious&&previous.kind!=EquipmentKind.None&&!previous.builtIn&&previous.kind!=kind)
            {
                if (!ReservedLoadoutWeapon(previous.kind) && pickups.Count >= 128) return false;
                if (PublicPvpLoadout) DropFallenWeapon(id, actor.transform.position, previous);
                else DropEquipment(id,actor.transform.position);
            }
            var movement=actor.gameObject.GetComponent<IMovementState>();
            var state=new EquipmentState{actor=id,kind=kind,remaining=20,leftHanded=actor.gameObject.GetComponent<IBlasterControls>()?.LeftHanded??previous.leftHanded,shotgun=previous.kind==kind&&previous.shotgun,
                drawn=kind>=EquipmentKind.Blaster&&!simulation.CarriesFlag(id)&&(movement==null||!movement.Climbing&&!movement.Vaulting)};
            if (kind >= EquipmentKind.Blaster) holsteredDaggers.Remove(id);
            PrepareRocketCandy(state);
            StopArsenalTrigger(id);
            if (replaceOther) StorePvpWeapon(id, heldItem);
            equipment[id]=state;weaponCooldown.Remove(id);thrustSeen.Remove(id);sheriffDrops.Remove(id);
            if (announce) AnnounceEquipment(id,state,previous.kind==EquipmentKind.None?EquipmentAction.Pickup:EquipmentAction.Swap,actor.ViewPose.position);
            if(publish)PublishEquipment();return true;
        }
        void TickEquipment(float dt)
        {
            if(!Authority)return;
            if(Rules.mode!=GameModeKind.Survival&&!stationsSeeded&&Services.World!=null&&(MatchSetup.MapId=="mode-powerup-test"||MatchSetup.MapId=="powerup-test"))
            {
                stationsSeeded=true;
                for(int i=1;i<EquipmentSpecifications.All.Length;i++)
                {
                    var origin=Services.World.Center+new Vector3(((i-1)%8-3.5f)*2.5f,20,-7+(i-1)/8*3);
                    if(Physics.Raycast(origin,Vector3.down,out var hit,40,(1<<Layers.Surface)|(1<<Layers.Block)|1,QueryTriggerInteraction.Ignore))AddPickup((EquipmentKind)i,hit.point+Vector3.up*.35f,20,true);
                }
            }
            if(Rules.mode!=GameModeKind.Survival)foreach(var enemy in simulation.Enemies){var actor=FindActor(enemy.frame.id);if(actor?.gameObject.GetComponent<IEnemyActor>()?.ArchetypeId=="mushroom"&&!equipment.ContainsKey(enemy.frame.id))GiveEquipmentTo(enemy.frame.id,EquipmentKind.DualUzi,false,false);}
            foreach(var pickup in pickups)pickup.availableIn=Mathf.Max(0,pickup.availableIn-dt);
            equipmentTick.Clear();equipmentTick.AddRange(equipment);
            foreach(var pair in equipmentTick)
            {
                var actor=FindActor(pair.Key);var p=simulation.Find(pair.Key);
                if(actor==null){equipment.Remove(pair.Key);pvpOtherSlot.Remove(pair.Key);thrustSeen.Remove(pair.Key);continue;}
                if(p==null||!p.frame.alive||p.frame.dying||!actor.Alive){DropEquipment(pair.Key,actor.transform.position);continue;}
                var state=pair.Value;
                if(actor.IsBot&&state.kind==EquipmentKind.PoweredArmor)
                {
                    var movement=actor.gameObject.GetComponent<IMovementState>();
                    state.thrust=simulation.Phase==RoundPhase.Playing&&state.drawn&&movement!=null&&
                        !movement.Grounded&&!movement.Climbing&&!movement.Vaulting;
                }
                else if(state.thrust&&(simulation.Phase!=RoundPhase.Playing||!state.drawn||!thrustSeen.TryGetValue(pair.Key,out float seen)||Time.time-seen>1.2f))state.thrust=false;
                if(state.kind==EquipmentKind.Speed||state.kind==EquipmentKind.Jump){state.remaining-=dt;if(state.remaining<=0)equipment.Remove(pair.Key);}
                if(simulation.CarriesFlag(pair.Key)&&state.drawn){state.drawn=false;state.thrust=false;AnnounceEquipment(pair.Key,state,EquipmentAction.Holster,actor.ViewPose.position);}
            }
            expiredPowers.Clear();
            foreach(var pair in activePowers)
            {
                var actor=FindActor(pair.Key);var p=simulation.Find(pair.Key);
                pair.Value.remaining-=dt;
                if(actor==null||p==null||!p.frame.alive||p.frame.dying||!actor.Alive||pair.Value.remaining<=0)expiredPowers.Add(pair.Key);
            }
            foreach(var expired in expiredPowers)activePowers.Remove(expired);
            // Role weapons share the slot, but concealed roles never enter the public snapshot.
            if(MysteryActive)foreach(var p in simulation.Participants)
            {
                if(!p.frame.alive||p.frame.dying)continue;
                var personal=mystery.Personal(p.frame.id);var kind=personal.role==MysteryRole.Murderer?EquipmentKind.MurderSword:personal.role==MysteryRole.Sheriff?EquipmentKind.SheriffHammer:EquipmentKind.None;
                if(kind==EquipmentKind.None){if(equipment.TryGetValue(p.frame.id,out var old)&&old.roleIssued)equipment.Remove(p.frame.id);continue;}
                if(!equipment.ContainsKey(p.frame.id))equipment[p.frame.id]=new EquipmentState{actor=p.frame.id,kind=kind,roleIssued=true,drawn=personal.specialAttack,remaining=20};
                else if(equipment[p.frame.id].roleIssued)
                {
                    var state=equipment[p.frame.id];bool changed=state.drawn!=personal.specialAttack;
                    state.kind=kind;state.drawn=personal.specialAttack;
                    if(changed)AnnounceEquipment(p.frame.id,state,state.drawn?EquipmentAction.Draw:EquipmentAction.Holster,FindActor(p.frame.id)?.ViewPose.position??p.frame.position);
                }
            }
            TickPvpLoadout();TickDemoLoadout();TickArsenal(dt);PublishEquipment();
        }
        void PublishEquipment()
        {
            PublishArsenalState();frame.demoRespawnEquipment=respawnEquipment;
            publishedEquipment.Clear();
            pvpStored.Clear();
            foreach (var item in equipment.Values)
            {
                if (item.roleIssued && !item.drawn) continue;
                if (PublicPvpLoadout && pvpOtherSlot.TryGetValue(item.actor, out var other)) pvpStored.Add(other.Copy());
                ReadEquipment(item.actor, equipmentToPublish);
                if (equipmentToPublish.kind != EquipmentKind.None) publishedEquipment.Add(equipmentToPublish.Copy());
            }
            if (Authority && (Rules.defaultDagger || PublicPvpLoadout))
                foreach (var player in simulation.Participants)
                {
                    if (equipment.ContainsKey(player.frame.id)) continue;
                    ReadEquipment(player.frame.id, equipmentToPublish);
                    if (equipmentToPublish.builtIn) publishedEquipment.Add(equipmentToPublish.Copy());
                }
            // Q94: players carrying only a power (no item, no built-in dagger).
            foreach (var power in activePowers.Values)
            {
                if (equipment.ContainsKey(power.actor) || Published(power.actor)) continue;
                ReadEquipment(power.actor, equipmentToPublish);
                if (equipmentToPublish.kind != EquipmentKind.None) publishedEquipment.Add(equipmentToPublish.Copy());
            }
            frame.equipment = publishedEquipment.ToArray();
            frame.pvpStoredPrimaries = pvpStored.ToArray();
            pvpStored.Clear();
            publishedEquipment.Clear();
            var visiblePickups = pickups.Count == 0 ? Array.Empty<EquipmentPickup>() : new EquipmentPickup[pickups.Count];
            for (int i = 0; i < pickups.Count; i++)
            {
                var item = pickups[i];
                visiblePickups[i] = new EquipmentPickup
                {
                    id = item.id, rounds = item.rounds, rocketCandyVariant = item.rocketCandyVariant,
                    kind = item.kind, position = item.position, remaining = item.remaining,
                    availableIn = item.availableIn, station = item.station, randomSpawn = item.randomSpawn,
                    supportBlock = item.supportBlock, supportLocal = item.supportLocal, expiresIn = item.expiresIn
                };
            }
            frame.pickups = visiblePickups;
            PublishEquipmentAnnouncements();WritePowerupFrame();ruleCache.Clear();
        }
        bool Published(string actor)
        {
            foreach (var item in publishedEquipment) if (item.actor == actor) return true;
            return false;
        }
        void ResetEquipment(){activePowers.Clear();holsteredDaggers.Clear();pvpOtherSlot.Clear();pvpIssuedLife.Clear();ResetArsenal();xrMeleeSamples.Clear();loadoutAlive.Clear();ResetRandomPickups();ResetEquipmentAnnouncements();equipment.Clear();pickups.Clear();authoredPickups.Clear();weaponCooldown.Clear();handCooldowns.Clear();thrustSeen.Clear();sheriffDrops.Clear();stationsSeeded=false;PublishEquipment();}
        void RestoreEquipment(MatchFrame saved)
        {
            holsteredDaggers.Clear();
            pvpOtherSlot.Clear();
            pvpIssuedLife.Clear();
            ResetArsenal();respawnEquipment=saved.demoRespawnEquipment;loadoutAlive.Clear();foreach(var p in saved.players)loadoutAlive[p.id]=p.alive&&!p.dying&&p.role!="hand"&&p.role!="spectator";
            ResetRandomPickups();sheriffDrops.Clear();
            if(ValidPowerupSpawns(saved.powerupSpawns)){spawnSettings=CopySpawnSettings(saved.powerupSpawns);spawnMode=Rules.mode;nextRandomPickup=Time.time+saved.nextPowerupIn;}
            equipmentAnnouncements.Clear();equipmentEpoch=string.IsNullOrEmpty(saved.equipmentEpoch)?Guid.NewGuid().ToString("N"):saved.equipmentEpoch;
            equipmentSequence=Mathf.Max(0,saved.equipmentSequence);
            equipment.Clear();activePowers.Clear();pickups.Clear();authoredPickups.Clear();weaponCooldown.Clear();handCooldowns.Clear();thrustSeen.Clear();nextPickup=0;
            foreach(var state in saved.equipment??Array.Empty<EquipmentState>()){var copy=state.Copy();copy.thrust=false;copy.triggerHeld=false;if(copy.kind!=EquipmentKind.Blaster)copy.charge=0;equipmentHands[state.actor]=copy.leftHanded;
                if (copy.builtIn && !copy.drawn) holsteredDaggers.Add(state.actor);
                // Q94: powers go back beside the slot (from an item, a built-in dagger, or a power-only entry).
                float powerLeft=copy.PowerSecondsLeft;var power=copy.Power;
                if(power!=EquipmentKind.None&&powerLeft>0)activePowers[state.actor]=new EquipmentState{actor=state.actor,kind=power,remaining=Mathf.Min(powerLeft,20)};
                copy.activePower=EquipmentKind.None;copy.powerRemaining=0;
                if(IsMovementPower(copy.kind))continue;
                PrepareRocketCandy(copy);
                if(!copy.builtIn || PublicPvpLoadout)equipment[state.actor]=copy;}
            foreach (var stored in saved.pvpStoredPrimaries ?? Array.Empty<EquipmentState>())
                pvpOtherSlot[stored.actor] = stored.Copy();
            foreach (var player in saved.players)
                if (PublicPvpLoadout && player.alive && !player.dying && player.role == "survivor" &&
                    equipment.TryGetValue(player.id, out var active) && PvpSlotWeapon(active.kind))
                {
                    bool activeMelee = PvpMelee(active.kind);
                    if (!pvpOtherSlot.TryGetValue(player.id, out var other) || PvpMelee(other.kind) == activeMelee)
                    {
                        if (player.bot || activeMelee)
                            pvpOtherSlot[player.id] = PvpStarter(player.id, !activeMelee, active.leftHanded, false);
                        else pvpOtherSlot.Remove(player.id);
                    }
                    pvpIssuedLife[player.id] = player.deaths;
                }
            foreach (var pickup in saved.pickups ?? Array.Empty<EquipmentPickup>())
            {
                nextPickup = Mathf.Max(nextPickup, pickup.id);
                if (AllowsEquipmentPickup(pickup.kind) && (!pickup.randomSpawn || AllowsRandomPickup(pickup.kind)))
                    pickups.Add(pickup);
            }
            RestoreArsenal(saved);RestoreRandomPickups();stationsSeeded=pickups.Exists(x=>x.station);
        }
        static bool CanUseEquipmentDuringTraversal(IModeActor actor, EquipmentKind kind, bool weaponLeft)
        {
            var movement = actor.gameObject.GetComponent<IMovementState>();
            if (movement == null) return true;
            if (movement.Vaulting) return false;
            if (!movement.Climbing) return true;
            if (actor.gameObject.GetComponent<IPlayerView>()?.IsVR != true ||
                kind is EquipmentKind.PoweredArmor or EquipmentKind.DualUzi or EquipmentKind.Chainsaw or EquipmentKind.LaserClaws ||
                EquipmentSpecifications.Get(kind).twoHanded) return false;
            return movement.TryGetGrip(!weaponLeft, out _) && !movement.TryGetGrip(weaponLeft, out _);
        }

        bool AttackEquipment(string id,EquipmentState state,EquipmentCommand command,bool scheduled=false)
        {
            var source=FindActor(id);
            var participant=simulation.Find(id);
            if(participant==null||!participant.frame.alive||participant.frame.dying||simulation.Phase!=RoundPhase.Playing||MysteryActive&&mystery.IsDowned(id))return false;
            if(source==null||!state.drawn||state.kind<EquipmentKind.Blaster||simulation.CarriesFlag(id)||!Finite(command.position)||!Finite(command.forward)||command.forward.sqrMagnitude<.5f||command.forward.sqrMagnitude>2||Vector3.Distance(command.position,source.ViewPose.position)>2)return false;
            if (command.handSpecific && (state.kind is not (EquipmentKind.DualUzi or EquipmentKind.PoweredArmor) ||
                HandShotCoolingDown(id, state, command))) return false;
            bool xrMelee = command.trackedMelee;
            if (!CanUseEquipmentDuringTraversal(source, state.kind, command.handSpecific || xrMelee ? command.left : state.leftHanded)) return false;
            if(Physics.Linecast(source.ViewPose.position,command.position,(1<<Layers.Surface)|(1<<Layers.Block)|1,QueryTriggerInteraction.Ignore))return false;
            if(xrMelee && !AcceptXrMeleeSample(id,source,state,command))return false;
            if(state.kind>EquipmentKind.PoweredArmor)return AttackArsenal(id,source,participant.frame,state,command,scheduled);
            var specification=EquipmentSpecifications.Get(state.kind);
            if(specification.magazine>0){if(!state.magazineInitialized){state.magazineInitialized=true;state.rounds=specification.magazine;}if(state.reloadRemaining>0)return false;if(state.rounds==0){BeginMagazineReload(id,state);return false;}}
            if(!xrMelee && weaponCooldown.TryGetValue(id,out float ready)&&Time.time<ready)return false;
            if(state.roleIssued&&state.kind!=EquipmentKind.SheriffHammer)return Punch(id,command.position,command.forward,4);
            if(MysteryActive&&mystery.Personal(id).attackReadyIn>0)return false;
            float cooldown=state.kind==EquipmentKind.DualRifle?(state.shotgun?.20f:specification.cooldown):state.kind==EquipmentKind.SheriffHammer?(state.shotgun?.28f:.75f):(state.kind==EquipmentKind.Blaster||state.kind==EquipmentKind.PoweredArmor)?specification.cooldown:.9f;
            if (state.kind is EquipmentKind.Blaster or EquipmentKind.PoweredArmor)
            {
                if (plasma.Count >= 64 || state.kind == EquipmentKind.Blaster && state.reloadRemaining > 0) return false;
                if (state.kind == EquipmentKind.Blaster)
                {
                    AddBlasterHeat(state);
                    equipment[id] = state;
                }
                CommitEquipmentShot(id, state, command, cooldown, specification.magazine > 0);
                LaunchPlasma(id, state.kind, command.position, command.forward);
                AnnounceEquipment(id,state,EquipmentAction.Shot,command.position);return true;
            }
            bool revolver=state.kind==EquipmentKind.SheriffHammer;
            bool melee=state.kind!=EquipmentKind.DualRifle&&!revolver;float range=melee?1.4f:state.shotgun?(revolver?18:14):(revolver?90:65);
            var direction=command.forward.normalized;
            int pellets=!melee&&state.shotgun?7:1;
            bool checkBotSpread = pellets > 1 && source.IsBot;
            bool teamMode = checkBotSpread && ModeSimulation.TeamMode(Rules);
            var spreadRotation = pellets > 1 ? Quaternion.LookRotation(direction) : Quaternion.identity;
            var hits=new Dictionary<IModeActor,(float damage,Vector3 point)>();var endpoints=new Vector3[pellets];
            Vector3 splashPoint = default;
            float splashDistance = float.PositiveInfinity;
            for(int pellet=0;pellet<pellets;pellet++)
            {
                var aim=direction;
                if(pellets>1){float angle=pellet*Mathf.PI*2/6;aim=(direction+spreadRotation*(new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*(pellet==6?0:state.kind==EquipmentKind.DualRifle?.15f:.09f))).normalized;}
                float shotRadius=melee?.16f:state.kind==EquipmentKind.DualRifle?(state.shotgun?.10f:.075f):.025f;
                int count=Physics.SphereCastNonAlloc(command.position,shotRadius,aim,plasmaHits,range,(1<<Layers.Surface)|(1<<Layers.Block)|(1<<Layers.Survivor)|1,QueryTriggerInteraction.Collide);
                if(count==plasmaHits.Length){endpoints[pellet]=command.position;continue;}
                IModeActor target=null;float nearest=range;Vector3 endpoint=command.position+aim*range;
                for(int i=0;i<count;i++)
                {
                    var hit=plasmaHits[i];var candidate=hit.collider.GetComponentInParent<IModeActor>();
                    if(candidate==source||hit.collider.isTrigger&&candidate==null||hit.distance>=nearest)continue;
                    nearest=hit.distance;target=candidate;endpoint=hit.distance>0?hit.point:hit.collider.ClosestPoint(command.position);
                    if(!Finite(endpoint)||(endpoint-command.position).sqrMagnitude>(range+.05f)*(range+.05f))endpoint=command.position+aim*nearest;
                }
                endpoints[pellet]=endpoint;
                if (nearest < range && nearest < splashDistance)
                {
                    splashDistance = nearest;
                    splashPoint = endpoint - aim * .05f;
                }
                if(target==null)continue;
                bool alreadyHit = hits.TryGetValue(target, out var prior);
                // Only the nearest contact on a pellet will receive its impact.
                if (checkBotSpread && !alreadyHit && ProtectedBotGunContact(participant.frame,target.ActorId,teamMode))
                    return false;
                float damage=state.shotgun && !melee ? (revolver ? 10 : 13) * EquipmentSpecifications.WeaponDamageBoost : specification.damage;
                hits[target]=alreadyHit?(prior.damage+damage,prior.point):(damage,endpoint);
            }
            CommitEquipmentShot(id, state, command, cooldown, specification.magazine > 0);
            AnnounceEquipment(id,state,EquipmentAction.Shot,command.position,endpoints);
            foreach(var hit in hits)
            {
                var target=hit.Key;var p=simulation.Find(target.ActorId);if(p==null||!p.frame.alive||p.frame.dying||target.Team>=0&&target.Team==source.Team&&!Rules.friendlyFire)continue;
                float damage=hit.Value.damage;
                if(MysteryActive&&target.gameObject.GetComponent<IEnemyActor>()?.IsEnemy!=true&&MysteryPunch(id,target.ActorId,ref damage))continue;
                if (melee && state.kind==EquipmentKind.MurderSword)
                    RecordMeleeContact(id,state,target,hit.Value.point,.22f);
                var push=direction*(state.kind==EquipmentKind.BoxingGlove?22:4)+Vector3.up*(state.kind==EquipmentKind.BoxingGlove?6:.6f);
                ApplyCombatImpact(source,target,damage,push,hit.Value.point,!melee);
            }
            if (float.IsFinite(splashDistance))
                ApplyContactSplash(source, specification.damage, splashPoint, !melee, directHits: hits);
            return true;
        }

        bool ProtectedBotGunContact(MatchPlayerFrame source, string targetId, bool teamMode)
        {
            var target = simulation.Find(targetId);
            return target != null && target.present && target.frame.alive && !target.frame.dying &&
                PublicRelationship(Rules,teamMode,source,target.frame) is BotRelationship.Friendly or BotRelationship.Neutral;
        }

        void CommitEquipmentShot(string id, EquipmentState state, EquipmentCommand command, float cooldown, bool magazine)
        {
            if(!command.trackedMelee) SetShotCooldown(id,state,command,cooldown);
            if (!magazine) return;
            state.rounds--;
            equipment[id] = state;
            if (state.rounds == 0) BeginMagazineReload(id,state);
        }
    }
}
