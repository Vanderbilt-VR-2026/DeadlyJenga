using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    [RequireComponent(typeof(CastleBlock))]
    public sealed class MagneticBlock : MonoBehaviour, IDamageable
    {
        [Range(1, 3)] public int strength = 3;
        public bool foundationAnchor;
        public MagneticStructure Structure { get; internal set; }
        public int Index { get; internal set; }
        public bool Broken { get; internal set; }
        public bool Supported { get; internal set; }
        public float breakawayResistance;
        internal int hazardBreakGroup;
        public float MaxHealth => breakawayResistance > 0 ? breakawayResistance : strength == 1 ? 3 : strength == 2 ? 8 : 20;
        public float Health => Broken ? 0 : Mathf.Max(0, MaxHealth - damage);
        float damage;
        CastleBlock block;
        public Rigidbody Body => (block ? block : block = GetComponent<CastleBlock>()).Body;

        void Awake() { block = GetComponent<CastleBlock>(); block.RegisterMagnet(this); }

        void OnDisable()
        {
            if (Supported && Structure && Structure.isActiveAndEnabled && Structure.BatchesBreakaway)
                Structure.Break(this);
        }

        public bool TryPush(Vector3 velocity) => TryPush(velocity, null);

        public bool TryPush(Vector3 velocity, GameObject source)
        {
            if (!Structure) return false;
            if (Structure.Replica) return true;
            if (!Supported && !Body.isKinematic) return false;
            if (!Supported && !Structure.BatchesBreakaway) return false;
            if (Supported && Structure.BatchesBreakaway)
            {
                // A disaster wears a held block down over its duration, high and outer blocks first.
                if (IsHazard(source)) Wear(velocity.magnitude * Structure.HazardWear(this), source);
                // Anything else (players, hands, weapons) knocks it loose at once, like a normal body.
                else if (velocity.magnitude >= Structure.pushRelease) Eliminate(source);
                else Damage(velocity.magnitude, source);
            }
            else Damage(velocity.magnitude, source);
            if (!Supported)
            {
                if (Structure.BatchesBreakaway) Structure.AddReleaseVelocity(this, velocity);
                else Body.AddForce(velocity, ForceMode.VelocityChange);
            }
            return true;
        }
        static GameObject lastSource;
        static bool lastWasHazard;
        static bool IsHazard(GameObject source)
        {
            if (!source) return false;
            if (source != lastSource) { lastSource = source; lastWasHazard = source.TryGetComponent<IHazard>(out _); }
            return lastWasHazard;
        }

        public void Damage(float amount, GameObject source)
        {
            if (!Structure || Structure.Replica || Broken || !Supported || amount <= 0 || float.IsNaN(amount)) return;
            damage += amount;
            if (!Structure.BatchesBreakaway || damage >= MaxHealth) GameEvents.RaiseDamaged(gameObject, amount);
            if (damage >= MaxHealth) Structure.Break(this);
        }
        public void Eliminate(GameObject source) => Damage(MaxHealth, source);

        // Disaster wear may only finish a block while the structure's break rate allows it.
        void Wear(float amount, GameObject source)
        {
            if (Broken || amount <= 0 || float.IsNaN(amount)) return;
            if (damage + amount >= MaxHealth && !Structure.TakeHazardBreak(hazardBreakGroup))
            {
                damage = Mathf.Max(damage, MaxHealth - .001f);
                return;
            }
            Damage(amount, source);
        }
        [ContextMenu("Break magnetic connections (Play Mode)")]
        void BreakFromInspector() { if (Application.isPlaying) Eliminate(gameObject); }
        void OnCollisionEnter(Collision collision) => ApplyContact(collision);
        void OnCollisionStay(Collision collision) => ApplyContact(collision);
        void ApplyContact(Collision collision)
        {
            if (!Supported) return;
            var otherBody = collision.rigidbody;
            if (!otherBody || otherBody.isKinematic) return;
            bool batched = Structure.BatchesBreakaway;
            var velocity = batched ? collision.relativeVelocity : Vector3.zero;
            if (batched && velocity.sqrMagnitude < 4f) return;
            // A hard hit knocks a held block loose at once. Other contacts use
            // the same velocity-change units as IPushable.
            float amount = batched && velocity.magnitude >= Structure.hitRelease
                ? MaxHealth
                : collision.impulse.magnitude / Mathf.Max(1, Body.mass);
            // During a disaster, falling pieces share its break rate so one disaster cannot chain through the map.
            if (batched && Structure.UnderHazard) Wear(amount, collision.gameObject);
            else Damage(amount, collision.gameObject);
        }
    }
}
