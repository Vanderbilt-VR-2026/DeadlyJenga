using DeadlyJenga.Core;
using System.Collections;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed class JunctionMember : MonoBehaviour, IClimbable, IGrabbable, IPushable
    {
        public Rigidbody Body { get; private set; }
        public Transform Visual { get; private set; }
        public Transform Anchor => transform;
        public bool CanClimb => isActiveAndEnabled;
        public float Grip => 1;
        public float Weight => Body.mass;
        public bool Replica { get; set; }
        // The authored foundations are embedded in the sand. Braces key into a named
        // bearing. Either can be unseated; gravity owns the body after that point.
        public bool Seated { get; private set; }
        Rigidbody bearing;
        Vector3 seatPosition, bearingPosition;
        Quaternion seatRotation, bearingRotation;
        internal bool SeatDisplaced => (transform.localPosition-seatPosition).sqrMagnitude>.04f ||
            Quaternion.Angle(transform.localRotation,seatRotation)>6;
        internal bool BearingMoved => bearing && (!bearing.gameObject.activeSelf ||
            (bearing.transform.localPosition-bearingPosition).sqrMagnitude>.01f ||
            Quaternion.Angle(bearing.transform.localRotation,bearingRotation)>4);
        internal void Seat(Rigidbody support)
        {
            Seated=true; bearing=support;
            seatPosition=transform.localPosition; seatRotation=transform.localRotation;
            if(bearing) { bearingPosition=bearing.transform.localPosition; bearingRotation=bearing.transform.localRotation; }
            Body.isKinematic=true;
        }
        internal void ReleaseSeat()
        {
            Seated=false;
            Body.isKinematic=false;
            Body.WakeUp();
        }
        bool held;
        Vector3 localGrip, targetGrip;
        Coroutine pulling;
        static readonly WaitForFixedUpdate PhysicsStep = new();
        bool Authority => !Replica && !(Services.Session is IWorldAuthority a && !a.HasWorldAuthority);

        internal void Setup(Rigidbody body, Transform visual)
        {
            Body = body;
            Visual = visual;
            foreach (var c in GetComponentsInChildren<Collider>()) Climbables.Register(c, this);
        }
        void OnDestroy()
        {
            foreach (var c in GetComponentsInChildren<Collider>()) Climbables.Unregister(c);
            foreach(var hull in GetComponents<MeshCollider>())
                if(hull.sharedMesh) Destroy(hull.sharedMesh);
            if (Visual && Visual.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh) Destroy(f.sharedMesh);
        }
        public bool CanGrab(GameObject hand) => Authority && (Seated || !Body.isKinematic) && !held;
        public bool TryStartGrab(GameObject hand, Vector3 point)
        {
            if (!CanGrab(hand)) return false;
            held = true;
            localGrip = transform.InverseTransformPoint(point);
            targetGrip = point;
            Body.WakeUp();
            pulling = StartCoroutine(DriveGrip());
            return true;
        }
        public void Hold(Vector3 point)
        {
            if (!held || !Authority) return;
            targetGrip = point;
        }
        IEnumerator DriveGrip()
        {
            while (held && Authority)
            {
                var at = transform.TransformPoint(localGrip);
                if (Vector3.Distance(targetGrip,at)>.45f)
                {
                    if(Seated) ReleaseSeat();
                    if(TryGetComponent<FixedJoint>(out var pile)) Destroy(pile);
                }
                if(Body.isKinematic) { yield return PhysicsStep; continue; }
                var pull = (targetGrip - at) * 100 - Body.GetPointVelocity(at) * 12;
                Body.AddForceAtPosition(Vector3.ClampMagnitude(pull, 120), at, ForceMode.Acceleration);
                yield return PhysicsStep;
            }
            held = false;
            pulling = null;
        }
        public void Release()
        {
            held = false;
            if(pulling != null) StopCoroutine(pulling);
            pulling = null;
        }
        void OnDisable() => Release();
        public void Push(Vector3 force, GameObject source)
        {
            if (!Authority) return;
            if (Seated && force.sqrMagnitude>1) ReleaseSeat();
            if (Body.isKinematic) return;
            Body.AddForce(force, ForceMode.VelocityChange);
            GameEvents.RaisePushed(gameObject, force);
        }
    }
}
