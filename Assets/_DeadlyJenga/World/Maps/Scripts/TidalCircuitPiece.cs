using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    // Seated pieces sleep until a bearing is withdrawn. PhysX handles the remaining contacts.
    public sealed class TidalCircuitPiece : MonoBehaviour, IGrabbable
    {
        internal readonly List<TidalCircuitPiece> Supported = new();
        internal TidalCircuitMap Map;
        internal Rigidbody Body;
        internal bool Loose;
        internal bool Rotor;
        internal bool SustainedBearing;
        internal HingeJoint Hinge;
        internal Vector3 Rest;
        internal GameObject Holder;
        Vector3 offset, target, sustainedLoad;
        float lastLoadTime;
        public float Weight => Body.mass;
        public bool CanGrab(GameObject hand) => hand && !Holder && Map.Authoritative && isActiveAndEnabled && !Map.IsSinking(Body);
        public bool TryStartGrab(GameObject hand, Vector3 point)
        {
            if (!CanGrab(hand)) return false;
            Holder = hand;
            offset = Body.position - point;
            target = Body.position;
            Unseat();
            return true;
        }
        public void Hold(Vector3 point) => target = point + offset;
        public void Release() => Holder = null;
        internal void ApplyStructuralLoad(Vector3 impulse, GameObject source)
        {
            if (Loose || !Map.Authoritative) return;
            const float releaseSpeed = 4f;
            if (impulse.sqrMagnitude >= releaseSpeed * releaseSpeed)
            {
                Unseat();
                return;
            }

            if (!SustainedBearing || !source || !source.TryGetComponent<IHazard>(out _)) return;

            // A brief impact keeps the normal threshold. Repeated, aligned velocity changes
            // can pull a bearing free, while reversing forces and quiet intervals erase load.
            float now = Time.fixedTime;
            sustainedLoad = Vector3.MoveTowards(sustainedLoad, Vector3.zero, 4f * (now - lastLoadTime));
            lastLoadTime = now;
            sustainedLoad += impulse * .25f;
            if (sustainedLoad.sqrMagnitude >= releaseSpeed * releaseSpeed) Unseat();
        }

        internal void Unseat()
        {
            if (Loose || !Map.Authoritative) return;
            Loose = true;
            sustainedLoad = Vector3.zero;
            if (Hinge) { Hinge.useMotor = false; Destroy(Hinge); Hinge = null; }
            Body.isKinematic = false;
            Body.useGravity = true;
            Body.WakeUp();
            foreach (var child in Supported) child.Unseat();
        }
        void FixedUpdate()
        {
            if (Holder && Map.Authoritative)
                Body.AddForce(Vector3.ClampMagnitude((target - Body.position) * 32 - Body.linearVelocity * 8, 60), ForceMode.Acceleration);
        }
        void OnCollisionEnter(Collision hit)
        {
            if(Loose || !hit.rigidbody || hit.rigidbody.isKinematic)return;
            // A turning axle reacts against its own seated bearings every physics tick.
            if(hit.rigidbody.TryGetComponent<TidalCircuitPiece>(out var other) && other.Rotor && !other.Loose)return;
            if (hit.impulse.magnitude > Body.mass * 8)
                Unseat();
        }
    }
}
