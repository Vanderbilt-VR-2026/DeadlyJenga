using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    // On a frozen (kinematic) Shrine City body: reports hits so the tracker can let the body move again.
    public sealed class ShrineCityFrozenContact : MonoBehaviour
    {
        public ShrineCityJoints tracker;
        Rigidbody body;
        void Awake() => body = GetComponent<Rigidbody>();
        void OnCollisionEnter(Collision collision)
        {
            if (tracker && body && body.isKinematic) tracker.Hit(body, collision.relativeVelocity.magnitude);
        }
    }
}
