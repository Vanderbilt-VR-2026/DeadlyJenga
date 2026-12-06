using System;
using UnityEngine;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
namespace DeadlyJenga.CandyAudio
{
    [DefaultExecutionOrder(300),DisallowMultipleComponent]
    public sealed class CandyPlayerAudio : MonoBehaviour
    {
        IMovementState motor;Behaviour motorBehaviour;
        Vector3 previous;bool grounded,climbing,underwater;int vaults;
        float stepTravel,nextStep,fallSpeed,airtime,nextGrunt,previousGrip,nextGripWarning;
        bool staminaObserved,staminaEmpty;
        float previousIceSpeed,nextIceSkid;
        int airborneGravityCycle;
        bool triggerWasHeld;EquipmentKind triggerKind;float nextGripBuzz,nextBreath,nextHeal,lastHealth,nextHurt;IDamageable damageable;
        // Approved climbing grab (25 Nov 2026), with the older plant sound as a fallback.
        void Grab(Vector3 position,float gain,float pitch=1)
        {if(!CandyWeaponSuite.PlayExtra("climb","grab",position,GetInstanceID()))Sound(CandySound.ClimbPlant,position,gain,pitch);}
        // Approved powerup sounds (25 Nov 2026). The effect assets are the same ones the vision tint reads.
        IAffectable effects;EffectType speedBoost,jumpBoost;
        bool Boosted(EffectType type)=>type&&effects!=null&&effects.Has(type);
        IPlayerView playerView;
        readonly Vector3[] gripLast=new Vector3[2];readonly bool[] gripMoving=new bool[2];readonly float[] gripCooldown=new float[2];
        float voicePitch;
        [Range(0,1)] public float staminaBreathingVolume=.65f;
        void Awake()
        {
            motor=GetComponent<IMovementState>();motorBehaviour=motor as Behaviour;previous=transform.position;grounded=motor.Grounded;climbing=motor.Climbing;vaults=motor.VaultCount;
            playerView=GetComponent<IPlayerView>();
            effects=GetComponent<IAffectable>();
            speedBoost=Resources.Load<EffectType>("Powerups/Speed2x");jumpBoost=Resources.Load<EffectType>("Powerups/Jump3x");
            voicePitch=Mathf.Lerp(.86f,1.16f,Mathf.Abs(GetInstanceID()%101)/100f);
            var engine=CandyAudioEngine.Instance;if(engine&&!CandyJaguarAudio.IsJaguar(this))engine.Play(CandySound.Spawn,previous,.4f,GetInstanceID(),voicePitch);
        }
        void Sound(CandySound sound,Vector3 position,float gain=1,float pitch=1)
        {CandyAudioEngine.Instance.Play(sound,position,gain,GetInstanceID(),pitch*voicePitch);}
        readonly EquipmentState audioEquipment = new EquipmentState();
        void LateUpdate()
        {
            var engine=CandyAudioEngine.Instance;if(!engine||!motorBehaviour||CandyJaguarAudio.IsJaguar(this))return;
            var p=transform.position;var d=p-previous;previous=p;float dt=Mathf.Max(.001f,Time.deltaTime);
            if(d.magnitude>4){airborneGravityCycle=0;previousIceSpeed=0;stepTravel=0;fallSpeed=0;airtime=0;grounded=motor.Grounded;Sound(CandySound.Respawn,p,.45f);return;}
            bool nearby=CandyAudioWorld.Near(p,70);
            // VR controller buzz for the local player only (desktop has no haptic device, so this is a no-op there).
            bool feel=motor.IsLocal&&playerView!=null&&playerView.ControlledHere&&playerView.IsVR;
            var actor=GetComponent<IModeActor>();
            EquipmentState weapon=null;
            if(actor!=null && MatchRuntime.Current is IEquipmentStateReader reader)
            {
                reader.ReadEquipment(actor.ActorId,audioEquipment);
                weapon=audioEquipment;
            }
            else if(actor!=null)weapon=(MatchRuntime.Current as IEquipmentRuntime)?.EquipmentFor(actor.ActorId);
            bool held=nearby&&actor?.Alive==true&&weapon?.triggerHeld==true&&weapon.drawn;
            var heldKind=weapon?.kind??EquipmentKind.None;
            bool suite=CandyWeaponSuite.Held(transform,heldKind,held,triggerWasHeld&&heldKind==triggerKind,motor.IsLocal);
            if(triggerWasHeld&&heldKind!=triggerKind)CandyWeaponSuite.Held(transform,triggerKind,false,true,motor.IsLocal);
            triggerWasHeld=held;triggerKind=heldKind;
            if(held&&heldKind==EquipmentKind.NeedleDrill)
                suite=CandyWeaponSuite.TryHandlingLoop("needle-drill","spin-loop",transform,.55f,motor.IsLocal);
            ObserveAxeAudio(actor,weapon,nearby);
            bool venting=actor?.Alive==true&&weapon?.kind==EquipmentKind.Blaster&&weapon.reloadRemaining>0;
            if(venting&&!blasterVenting&&nearby)
                CandyWeaponSuite.TryHandlingSound("alien-blaster","reload",transform.position,GetInstanceID(),motor.IsLocal);
            blasterVenting=venting;
            bool chaingunCooling = actor?.Alive == true && weapon?.kind == EquipmentKind.ChainGun &&
                weapon.rounds == 0 && weapon.reloadRemaining > 0;
            if (!chaingunCooling) playedChaingunVent = false;
            else if (!playedChaingunVent && weapon.reloadRemaining <=
                EquipmentSpecifications.Get(EquipmentKind.ChainGun).reloadSeconds - .25f)
            {
                playedChaingunVent = true;
                if (nearby && weapon.drawn)
                    CandyWeaponSuite.TryHandlingSound("chaingun", "cool-vent", p, GetInstanceID(), motor.IsLocal);
            }
            if(held&&!suite&&(heldKind==EquipmentKind.NeedleDrill||heldKind==EquipmentKind.Chainsaw))
                engine.Loop(CandySound.WeaponTransform,transform,.35f,motor.IsLocal,Mathf.Lerp(.65f,1.4f,weapon.charge));
            // Local breathing uses the reserved voice pool and the Character/master mixer.
            // Stop requesting on menu, role change, disable or full stamina: the pool fades out.
            if(motor.IsLocal&&!motor.InputPaused&&motorBehaviour.isActiveAndEnabled&&CandyAudioEngine.WaveImmersion<.3f)
            {
                var breath=CandyBreathing.State(motor.Climbing,motor.Stamina);
                // Approved goofy small-creature breaths (25 Nov 2026): one breath at a time, faster and heavier
                // as grip runs out. The older breathing loop stays as the fallback.
                bool exhausted=breath==CandySound.BreathExhausted;
                bool breathing=breath.HasValue&&(motor.Climbing||exhausted||motor.Stamina<.7f);
                if(breathing&&Time.time>=nextBreath)
                {
                    string kind=exhausted||motor.Stamina<.3f?"breath-heavy":"breath-light";
                    if(CandyWeaponSuite.PlayExtra("stamina",kind,p+Vector3.up*motor.Height*.85f,GetInstanceID()))
                        nextBreath=Time.time+(exhausted?.8f:motor.Climbing?1.15f:1.45f)*UnityEngine.Random.Range(.9f,1.1f);
                    else engine.Loop(breath.Value,transform,staminaBreathingVolume*Mathf.Lerp(.55f,1,1-motor.Stamina),true,voicePitch);
                }
            }
            ObserveStamina(actor?.Alive != false);
            if(!grounded&&motor.Grounded&&airtime>.1f&&nearby)
            {
                // Approved landing weights (25 Nov 2026): soft pat, hard thump, heavy drop with candy debris.
                string landing=fallSpeed>12?"land-heavy":fallSpeed>5?"land-hard":"land-soft";
                bool gravityLanding=fallSpeed>5&&CandyFeedback.IsLowGravityLanding(airborneGravityCycle)&&
                    engine.Play(CandySound.LowGravityLanding,p,Mathf.Clamp(fallSpeed/10,.55f,1),GetInstanceID(),local:motor.IsLocal);
                if(!gravityLanding&&!CandyWeaponSuite.PlayExtra("move",landing,p,GetInstanceID()))
                    Sound(fallSpeed>5?CandySound.LandHard:CandySound.LandSoft,p,Mathf.Clamp(.2f+fallSpeed/12,.2f,1));
                stepTravel=0;
                if(feel)CandyFeedback.Pulse(Mathf.Clamp(.12f+fallSpeed/18,.12f,.8f),Mathf.Lerp(.05f,.16f,Mathf.Clamp01(fallSpeed/14)));
                if(Boosted(jumpBoost)&&airtime>.35f)CandyWeaponSuite.PlayExtra("jump-powerup","land",p,GetInstanceID());
            }
            if(grounded&&!motor.Grounded&&motor.VerticalSpeed>2&&!motor.Vaulting&&nearby)
            {
                if(CandyFeedback.LowGravityCycleAt(p)==0||
                    !engine.Play(CandySound.LowGravityJump,p,.8f,GetInstanceID(),local:motor.IsLocal))
                    Sound(CandySound.Jump,p,.45f);
                if(feel)CandyFeedback.Pulse(.12f,.04f);
                if(Vector3.ProjectOnPlane(d,Vector3.up).magnitude/dt>6f)CandyWeaponSuite.PlayExtra("move","whoosh",p,GetInstanceID());
                if(Boosted(jumpBoost))CandyWeaponSuite.PlayExtra("jump-powerup","jump",p,GetInstanceID());
            }
            // Speed boost: rushing wind under movement, louder and higher as the player runs faster.
            float ground=Vector3.ProjectOnPlane(d,Vector3.up).magnitude/dt;
            bool iceTravel=motor.IsLocal&&grounded&&motor.Grounded&&!motor.Climbing&&!motor.Vaulting&&
                !motor.InputPaused&&DisasterStates.Slipperiness>0;
            if(iceTravel&&ground>1.1f&&previousIceSpeed>2.1f&&previousIceSpeed-ground>.75f*dt&&Time.time>=nextIceSkid)
            {
                if(engine.Play(CandySound.FrostSkid,p,Mathf.Clamp(ground/5,.45f,1),GetInstanceID(),local:true))
                    nextIceSkid=Time.time+1.3f;
            }
            previousIceSpeed=iceTravel?ground:0;
            if(nearby&&Boosted(speedBoost)&&ground>.8f&&!motor.Climbing)
                CandyWeaponSuite.Loop("speed-powerup","run-loop",transform,Mathf.Clamp01(ground/9),motor.IsLocal,Mathf.Lerp(.85f,1.2f,Mathf.Clamp01(ground/12)));
            if(!motor.Grounded&&!motor.Vaulting&&!motor.Climbing)
            {
                fallSpeed=Mathf.Max(fallSpeed,-motor.VerticalSpeed);airtime+=dt;
                int cycle=CandyFeedback.LowGravityCycleAt(p);
                if(cycle!=0)airborneGravityCycle=cycle;
                else if(!CandyFeedback.IsLowGravityLanding(airborneGravityCycle))airborneGravityCycle=0;
            }
            else{airborneGravityCycle=0;fallSpeed=0;airtime=0;}
            if (motor.VerticalSpeed < -3 && !motor.Grounded && !motor.Vaulting && !motor.Climbing && nearby)
            {
                float speed = -motor.VerticalSpeed;
                float gain = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(3, motor.IsLocal ? 12 : 19, speed));
                CandyWeaponSuite.Loop("move", "fall-wind-loop", transform, gain, motor.IsLocal,
                    Mathf.Lerp(.88f, 1.16f, Mathf.InverseLerp(3, 24, speed)));
            }
            if(motor.Grounded&&!motor.Vaulting&&!motor.Climbing&&nearby)
            {
                stepTravel+=Vector3.ProjectOnPlane(d,Vector3.up).magnitude;
                if(stepTravel>Mathf.Max(.35f,motor.Scale*1.3f)&&Time.time>=nextStep)
                {
                    stepTravel=0;nextStep=Time.time+.19f;
                    var cue=CandySound.FootstepCandy;
                    bool polar=CandyAudioWorld.Instance && CandyAudioWorld.Instance.PolarActive;
                    int mask=(1<<Layers.Surface) | (polar ? 1<<Layers.Block : 0);
                    bool iceStep=false;
                    CandyAudioCue lobbyStep=null;
                    if(Physics.Raycast(p+Vector3.up*.2f,Vector3.down,out var hit,.65f,mask,QueryTriggerInteraction.Ignore))
                    {
                        iceStep=polar && (hit.collider.name=="Frosted ice tread" ||
                            (hit.rigidbody && hit.rigidbody.name.Contains(" step ",StringComparison.OrdinalIgnoreCase)));
                        // Lobby sand and wood (Q54) have their own steps; elsewhere this is null and nothing changes.
                        if(!polar)lobbyStep=CandyLobbyFootsteps.CueAt(hit.point);
                        if(hit.collider.TryGetComponent<CandyAudioSurface>(out var surface)&&surface.surface==CandySurface.Sand)cue=CandySound.FootstepSand;
                        else if (MatchChoices.MapId == "mode-tycoon" && Services.World != null)
                            cue = Vector3.Dot(hit.normal, Vector3.up) < .97f ? CandySound.WaterparkStairStep : CandySound.WaterparkDeckStep;
                    }
                    else cue=CandySound.FootstepSand;
                    float gain=Mathf.Clamp(Vector3.ProjectOnPlane(d,Vector3.up).magnitude/dt/7,.15f,.65f);
                    if(iceStep)
                        engine.PlayCue(IceCastleAmbience.DescribeAction(IceCastleAmbience.Action.Stair),hit.point,gain,GetInstanceID());
                    else if(lobbyStep!=null)engine.PlayCue(lobbyStep,p,gain,GetInstanceID(),Mathf.Clamp(1/motor.Scale*.5f,.85f,1.2f)*voicePitch);
                    else Sound(cue,p,gain,Mathf.Clamp(1/motor.Scale*.5f,.85f,1.2f));
                    if(Boosted(speedBoost))CandyWeaponSuite.PlayExtra("speed-powerup","footstep",p,GetInstanceID());
                    if(ground>4.5f)
                    {
                        if(!iceStep)CandyWeaponSuite.PlayExtra("move","sprint-step",p,GetInstanceID());
                        if(feel)CandyFeedback.Pulse(.07f,.03f);
                    }
                }
            }
            if(motor.VaultCount!=vaults)
            {
                vaults=motor.VaultCount;
                if(nearby)
                {
                    Sound(CandySound.VaultGrunt,p+Vector3.up*motor.Height*.8f,.65f);
                    CandyWeaponSuite.PlayExtra("move","whoosh",p,GetInstanceID());
                    Grab(p+transform.forward*.4f+Vector3.up*motor.Height,.4f);
                }
            }
            if(motor.Climbing&&nearby)
            {
                if(!climbing){Grab(p+Vector3.up*motor.Height*.8f,.5f);nextGrunt=Time.time+.5f;}
                for(int side=0;side<2;side++)
                {
                    if(!motor.TryGetGrip(side==0,out var grip))continue;
                    float movement=Vector3.Distance(grip.position,gripLast[side])/dt;
                    if(movement>.1f)gripMoving[side]=true;
                    if(gripMoving[side]&&movement<.035f&&Time.time>=gripCooldown[side])
                    {Grab(grip.position,.45f,side==0?1.07f:.96f);gripMoving[side]=false;gripCooldown[side]=Time.time+.25f;if(feel)CandyFeedback.Hand(side==0,.28f,.05f);}
                    gripLast[side]=grip.position;
                }
                if(Time.time>=nextGrunt&&Mathf.Abs(d.y)>.001f){Sound(CandySound.ClimbGrunt,p+Vector3.up*motor.Height*.8f,.5f);nextGrunt=Time.time+1.5f+Mathf.Abs(GetInstanceID()%5)*.15f;}
            }
            // Low grip: a quickening rumble while hanging on with little stamina left; a jolt if the grip gives out.
            if(feel&&motor.Climbing&&motor.Stamina<.25f&&Time.time>=nextGripBuzz)
            {
                float remaining=motor.Stamina/.25f;nextGripBuzz=Time.time+Mathf.Lerp(.18f,.45f,remaining);
                CandyFeedback.Pulse(Mathf.Lerp(.35f,.1f,remaining),.04f);
            }
            if(climbing&&!motor.Climbing&&!motor.Vaulting&&nearby)
            {
                // Grip gave out: the approved slip; an ordinary let-go keeps the release sound.
                bool slipped=motor.Stamina<.02f;
                if(!slipped||!CandyWeaponSuite.PlayExtra("climb","slip",p+Vector3.up*motor.Height*.8f,GetInstanceID()))
                    Sound(CandySound.ClimbRelease,p+Vector3.up*motor.Height*.7f,.4f);
                if(feel&&slipped)CandyFeedback.Pulse(.45f,.12f);
            }
            // Critical health: the approved candy heartbeat, louder as health drops (local player only).
            if(motor.IsLocal&&playerView!=null&&playerView.ControlledHere)
            {
                damageable??=GetComponent<IDamageable>();
                float health=damageable!=null&&damageable.MaxHealth>0?damageable.Health/damageable.MaxHealth:1;
                if(health>0&&health<.3f)
                    CandyWeaponSuite.Loop("body","low-health-loop",transform,Mathf.Lerp(1,.45f,health/.3f),true);
                // Healing: the fizzy candy body re-forming, at most once a second while health climbs.
                if(lastHealth>0&&health>lastHealth+.005f&&Time.time>=nextHeal)
                {nextHeal=Time.time+1;CandyWeaponSuite.PlayExtra("body","heal",p+Vector3.up*motor.Height*.6f,GetInstanceID());}
                lastHealth=health;
            }
            // Sliding down a block face while holding on.
            if(nearby&&motor.Climbing&&motor.VerticalSpeed<-1.2f)
                CandyWeaponSuite.Loop("move","slide-loop",transform,Mathf.Clamp01((-motor.VerticalSpeed-1.2f)/5+.35f),motor.IsLocal);
            var world=CandyAudioWorld.Instance;
            if(world)
            {
                if(!underwater&&p.y<=world.WaterHeight&&motor.VerticalSpeed<-.5f){world.Splash(p,Mathf.Clamp01(.4f-motor.VerticalSpeed*.05f),GetInstanceID(),true);underwater=true;}
                if(p.y>world.WaterHeight+.5f)underwater=false;
            }
            grounded=motor.Grounded;climbing=motor.Climbing;previousGrip=motor.Stamina;
        }
        bool axePowered,blasterVenting,playedChaingunVent;
        void ObserveAxeAudio(IModeActor actor, EquipmentState weapon, bool nearby)
        {
            bool powered=actor?.Alive==true&&weapon?.kind==EquipmentKind.LaserAxe&&weapon.drawn&&weapon.shotgun;
            if(powered&&!axePowered&&nearby)
                CandyWeaponSuite.TryHandlingSound("storm-axe","charge",transform.position,GetInstanceID(),motor.IsLocal);
            axePowered=powered;
            if(!powered||!nearby)return;
            CandyWeaponSuite.TryHandlingLoop("storm-axe","charged-loop",transform,.44f);
            if(motor.IsLocal&&playerView?.ControlledHere==true)
                CandyWeaponSuite.TryHandlingLoop("storm-axe","player-crackle",transform,.26f,true);
        }

        void ObserveStamina(bool alive)
        {
            if(!alive||!motor.IsLocal||motor.InputPaused||playerView==null||!playerView.ControlledHere)
            {
                staminaObserved=false;
                return;
            }
            bool empty=playerView.StaminaExhausted;
            if(staminaObserved)
            {
                const float strainedGrip = .35f;
                bool hanging = !empty && motor.Climbing && !motor.Vaulting && motor.Stamina < strainedGrip;
                float strain = .52f * (1 - motor.Stamina / strainedGrip);
                bool gripLoop = hanging &&
                    CandyWeaponSuite.TryHandlingLoop("climb", "creak-loop", transform, strain, true);
                if(!empty&&!gripLoop&&motor.Stamina<previousGrip-.0001f)
                    CandyWeaponSuite.TryHandlingLoop("stamina","drain-loop",transform,.58f,true);
                if(empty&&!staminaEmpty)
                {
                    if(!CandyWeaponSuite.TryHandlingSound("stamina","empty",transform.position,GetInstanceID(),true))
                        CandySoundSuite.Local(CandySound.StaminaEmpty);
                }
                else if(!empty&&staminaEmpty&&!CandyWeaponSuite.PlayExtra("stamina","recover",transform.position+Vector3.up*motor.Height*.85f,GetInstanceID()))
                    CandySoundSuite.Local(CandySound.StaminaUsable);
                else if(!empty&&motor.Stamina<.22f&&previousGrip>=.22f&&Time.unscaledTime>=nextGripWarning)
                {
                    CandySoundSuite.Local(CandySound.StaminaLow);
                    nextGripWarning=Time.unscaledTime+3;
                }
            }
            staminaEmpty=empty;
            staminaObserved=true;
        }
        void OnEnable(){GameEvents.Emoted+=OnEmoted;GameEvents.EffectStarted+=OnEffectStarted;GameEvents.EffectEnded+=OnEffectEnded;GameEvents.Damaged+=OnDamaged;}
        void OnDisable(){GameEvents.Emoted-=OnEmoted;GameEvents.EffectStarted-=OnEffectStarted;GameEvents.EffectEnded-=OnEffectEnded;GameEvents.Damaged-=OnDamaged;}
        // Approved candy-mayhem hits (25 Nov 2026): crack, splinter, squelch and sprinkles; heavy adds a syrup splat.
        static readonly Unity.Profiling.ProfilerMarker HurtMarker = new("DJ.Feedback.PlayerHurt");
        void OnDamaged(GameObject who,float amount)
        {
            if(who!=gameObject||amount<=0||float.IsNaN(amount)||!CandyAudioWorld.Near(transform.position,70)||Time.time<nextHurt)return;
            using var measurement = HurtMarker.Auto();
            nextHurt=Time.time+.15f;
            CandyWeaponSuite.PlayHurt(amount>=25,transform.position+Vector3.up*motor.Height*.6f,GetInstanceID());
        }
        void OnEffectStarted(GameObject who,EffectType type)
        {
            if(who!=gameObject||!type||!CandyAudioWorld.Near(transform.position,70))return;
            if(type==speedBoost)CandyWeaponSuite.PlayExtra("speed-powerup","collect",transform.position,GetInstanceID());
            else if(type==jumpBoost)CandyWeaponSuite.PlayExtra("jump-powerup","collect",transform.position,GetInstanceID());
        }
        void OnEffectEnded(GameObject who,EffectType type)
        {
            // Collecting the same orb again refreshes it; only a real run-out gets the power-down.
            if(who!=gameObject||!type||(type!=speedBoost&&type!=jumpBoost)||Boosted(type)||!CandyAudioWorld.Near(transform.position,70))return;
            CandyWeaponSuite.PlayExtra("powerup","expire",transform.position,GetInstanceID());
        }
        void OnEmoted(GameObject who,string emote)
        {
            if(who!=gameObject||motor==null||CandyJaguarAudio.IsJaguar(this)||!CandyAudioEngine.Instance||!CandyAudioWorld.Near(transform.position,70))return;
            if(Enum.TryParse<CandySound>(emote,out var cue))Sound(cue,transform.position+Vector3.up*motor.Height*.85f,.7f);else CandySignatureSounds.PlayEmote(who,emote);
        }
    }
}
