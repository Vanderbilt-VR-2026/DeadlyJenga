using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    // How the survivor responds to the shared abilities in Core.
    // Teleport(position, rotation) already exists in CastleSurvivor.cs.
    public sealed partial class CastleSurvivor : IPushable, IDamageable, IAffectable, ITeleportable, IMovementState, IPlayerView, IHazardMotion, IDeveloperGodMode
    {
        bool developerGodMode;
        public bool CanSetGodMode => isActiveAndEnabled && !externallyDriven && Services.Session?.PlayingHand==false && ReferenceEquals(Services.Session?.Player,this) &&
            Services.Session?.Demo?.CanCommand==true && Services.Session.Demo.DemoMode &&
            MatchRuntime.Current?.Authority==true && MatchRuntime.Current.Rules.mode==GameModeKind.Demo;
        public bool GodModeEnabled => developerGodMode && CanSetGodMode;
        public void SetGodMode(bool enabled)
        {
            if(enabled&&!CanSetGodMode)return;
            developerGodMode=enabled;
            if(enabled)Revive();
            ClearHoverFlight();ResetClimb(true);Vaulting=false;support=null;
            verticalSpeed=peakFallSpeed=0;slopeVelocity=iceVelocity=Vector3.zero;
            waveCarryUntil = 0;
        }
        void MoveDeveloperFlight(Vector2 walking,bool rise,bool fast,float seconds)
        {
            if(!GodModeEnabled)return;
            verticalSpeed=peakFallSpeed=0;slopeVelocity=iceVelocity=Vector3.zero;
            Grounded=false;Vaulting=false;support=null;
            if(InputSuspended||!vrInputFocused||!viewCamera||!Capsule.enabled||!float.IsFinite(seconds)||seconds<=0)return;
            // Look where you want to fly. Hold sprint for fast travel; release the movement input to brake.
            float speed=(fast?18f:3f)*playerScale;
            var direction=viewCamera.transform.forward*walking.y+viewCamera.transform.right*walking.x;
            if(rise)direction+=Vector3.up;
            if(!IsVR&&UnityEngine.InputSystem.Keyboard.current?.leftCtrlKey.isPressed==true)direction+=Vector3.down;
            Capsule.Move(Vector3.ClampMagnitude(direction,1)*speed*Mathf.Min(seconds,.05f));
            ActionStatus=fast?"God flight: FAST":"God flight: SLOW";
        }

        [Header("Health")]
        public float maxHealth = 100;
        [Min(0)] public float healthRecoveryDelay = 10;
        [Min(0)] public float healthRecoveryPerSecond = 5;
        float lastDamageAt = float.NegativeInfinity;
        float waveCarryUntil;
        float health = -1;
        bool eliminated;
        readonly Dictionary<EffectType, float> effectsEndAt = new Dictionary<EffectType, float>();
        readonly List<EffectType> expired = new List<EffectType>();

        public float MaxHealth => maxHealth;
        public Vector3 HazardVelocity => slopeVelocity + Vector3.up * verticalSpeed;
        public float Health => health < 0 ? maxHealth : health;

        public void Push(Vector3 force, GameObject source)
        {
            if(ParticipationBlocked)return;
            if (Alive && source && source.TryGetComponent<IWaveState>(out var wave) && wave.Wave.active)
                waveCarryUntil = Time.time + .1f;
            if(force.sqrMagnitude<=1.21f&&source&&source.TryGetComponent<IDisasterState>(out _))
            {
                if(!Climbing&&!Vaulting)
                {
                    slopeVelocity+=Vector3.ProjectOnPlane(force,Vector3.up);
                    verticalSpeed+=force.y;
                }
            }
            else ApplyTraversalImpulse(force);
            GameEvents.RaisePushed(gameObject, force);
        }

        public void Damage(float amount, GameObject source)
        {
            if(GodModeEnabled)return;
            if(ParticipationBlocked)return;
            if (eliminated || amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            health = Mathf.Max(0, Health - amount);
            lastDamageAt = Time.time;
            GameEvents.RaiseDamaged(gameObject, amount);
            if (health <= 0 && !IgnoreFatalDamage) Eliminate(source);
        }

        public void Eliminate(GameObject source)
        {
            if(GodModeEnabled)return;
            if(ParticipationBlocked)return;
            if (eliminated) return;
            ClearSprint();ClearMovementPowerups();
            waveCarryUntil = 0;
            eliminated = true;
            health = 0;
            GameEvents.RaiseEliminated(gameObject, source);
        }

        // Called by whoever respawns this survivor.
        public void Revive()
        {
            ClearSprint();ClearMovementPowerups();
            waveCarryUntil = 0;
            eliminated = false;
            health = maxHealth;
            lastDamageAt = float.NegativeInfinity;
        }

        public void Apply(Effect effect)
        {
            if(ParticipationBlocked)return;
            if (!effect.type) return;
            bool isNew = !effectsEndAt.ContainsKey(effect.type);
            effectsEndAt[effect.type] = effect.duration > 0 ? Time.time + effect.duration : float.PositiveInfinity;
            if (isNew) GameEvents.RaiseEffectStarted(gameObject, effect.type);
            // Reactions to specific effects (slippery, low gravity...) get added here.
        }

        public void Remove(EffectType type)
        {
            if (type && effectsEndAt.Remove(type)) GameEvents.RaiseEffectEnded(gameObject, type);
        }

        public bool Has(EffectType type) => SecondsRemaining(type)>0;

        // IMovementState (Grounded, Climbing, Vaulting, VerticalSpeed, VaultCount already exist)
        public float Stamina => GripRemaining;
        public float Height => StandingHeight;
        public float Scale => playerScale;
        public bool IsLocal => !externallyDriven && viewCamera && viewCamera.isActiveAndEnabled;
        public bool InputPaused => InputSuspended;

        // IPlayerView (IsVR, StaminaExhausted, StaminaRecovering already exist)
        public Camera ViewCamera => viewCamera;
        public bool ControlledHere => !externallyDriven;
        public bool TryGetGrip(bool left, out Pose grip)
        {
            if (!ManualVRClimb) return TryGetClimbGrip(left, out grip);
            int side = left ? 0 : 1;
            var face = heldFaces[side];
            grip = default;
            if (!Climbing || !face) return false;
            grip = new Pose(face.transform.TransformPoint(localGrip[side]), face.transform.rotation);
            return true;
        }

        void LateUpdate()
        {
            RecoverHealth(Time.deltaTime);
            if (effectsEndAt.Count == 0) return;
            expired.Clear();
            foreach (var pair in effectsEndAt) if (Time.time >= pair.Value) expired.Add(pair.Key);
            foreach (var type in expired) Remove(type);
        }
        void RecoverHealth(float seconds)
        {
            if(eliminated || Health>=maxHealth || modeRules?.downed==true)return;
            var match=MatchRuntime.Current;
            if(match!=null&&(!match.Frame.rules.healthEnabled||match.Frame.phase!=RoundPhase.Playing))return;
            float recovering=Mathf.Min(Mathf.Max(0,seconds),Mathf.Max(0,Time.time-lastDamageAt-healthRecoveryDelay));
            health=Mathf.Min(maxHealth,Health+recovering*Mathf.Max(0,healthRecoveryPerSecond));
        }
    }
}
