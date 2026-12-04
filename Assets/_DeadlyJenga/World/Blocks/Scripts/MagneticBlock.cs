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
        public float MaxHealth => breakawayResistance > 0 ? breakawayResistance : strength == 1 ? 3 : strength == 2 ? 8 : 20;
        public float Health => Broken ? 0 : Mathf.Max(0, MaxHealth - damage);
        float damage;
        float quakeMinimumAcceleration, quakeGrace, quakeLoad;
        GameObject quakeSource;
        CastleBlock block;

        internal void ConfigureQuakeBearing(float minimumAcceleration, float graceSeconds)
        {
            quakeMinimumAcceleration = minimumAcceleration;
            quakeGrace = graceSeconds;
        }
        public Rigidbody Body => (block ? block : block = GetComponent<CastleBlock>()).Body;

        void Awake() { block = GetComponent<CastleBlock>(); block.RegisterMagnet(this); }

        void OnDisable()
        {
            if (Supported && Structure && Structure.isActiveAndEnabled && Structure.BatchesBreakaway)
                Structure.Break(this);
        }

        public bool TryPush(Vector3 velocity) => TryPush(velocity, null);

        internal bool TryPush(Vector3 velocity, GameObject source)
        {
            if (!Structure) return false;
            if (Structure.Replica) return true;
            if (!Supported && !Body.isKinematic) return false;
            if (!Supported && !Structure.BatchesBreakaway) return false;
            float load = velocity.magnitude;
            bool tunedQuake = false;
            if (Supported) load = QuakeBearingLoad(load, source, out tunedQuake);
            Damage(load, null);
            if (!Supported)
            {
                if (tunedQuake)
                {
                    // Only the knee just released by a real quake gets this bounded lateral kick.
                    var horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
                    velocity += horizontal.normalized * .9f;
                }
                if (Structure.BatchesBreakaway) Structure.AddReleaseVelocity(this, velocity);
                else Body.AddForce(velocity, ForceMode.VelocityChange);
            }
            return true;
        }
        float QuakeBearingLoad(float ordinaryLoad, GameObject source, out bool tunedQuake)
        {
            tunedQuake = false;
            if (quakeMinimumAcceleration <= 0 || !source ||
                !source.TryGetComponent<IHazard>(out var hazard) || !hazard.Active ||
                !hazard.Type || hazard.Type.name != "Earthquake" ||
                !source.TryGetComponent<IDisasterState>(out var state) ||
                !source.TryGetComponent<IDemoHazard>(out var settings))
                return ordinaryLoad;

            var frame = state.Capture();
            if (frame?.values == null) return ordinaryLoad;
            float acceleration = 0, warning = 0;
            var parameters = settings.Parameters;
            for (int i = 0; i < Mathf.Min(frame.values.Length, parameters.Count); i++)
            {
                if (parameters[i].id == "force") acceleration = frame.values[i];
                if (parameters[i].id == "warning") warning = frame.values[i];
            }
            if (acceleration < quakeMinimumAcceleration) return ordinaryLoad;
            tunedQuake = true;
            if (source != quakeSource)
            {
                quakeSource = source;
                quakeLoad = 0;
            }

            // Integrate elapsed shaking at this authored knee. Update only when the normal
            // budgeted quake scan reaches it, and count ordinary quake load toward the total.
            float exposed = Mathf.Max(0f, frame.age - warning - quakeGrace);
            float due = Mathf.Min(MaxHealth, exposed * Mathf.Min(3f, acceleration * .18f));
            float accepted = Mathf.Max(ordinaryLoad, due - quakeLoad);
            quakeLoad += accepted;
            return accepted;
        }

        public void Damage(float amount, GameObject source)
        {
            if (!Structure || Structure.Replica || Broken || !Supported || amount <= 0 || float.IsNaN(amount)) return;
            damage += amount;
            if (!Structure.BatchesBreakaway || damage >= MaxHealth) GameEvents.RaiseDamaged(gameObject, amount);
            if (damage >= MaxHealth) Structure.Break(this);
        }
        public void Eliminate(GameObject source) => Damage(MaxHealth, source);
        [ContextMenu("Break magnetic connections (Play Mode)")]
        void BreakFromInspector() { if (Application.isPlaying) Eliminate(gameObject); }
        void OnCollisionEnter(Collision collision) => ApplyContact(collision);
        void OnCollisionStay(Collision collision) => ApplyContact(collision);
        void ApplyContact(Collision collision)
        {
            if (!Supported || !collision.rigidbody || collision.rigidbody.isKinematic) return;
            if (Structure.BatchesBreakaway && collision.relativeVelocity.sqrMagnitude < 4f) return;
            // Convert contact impulse to the same velocity-change units used by IPushable.
            Damage(collision.impulse.magnitude / Mathf.Max(1, Body.mass), collision.gameObject);
        }
    }
}
