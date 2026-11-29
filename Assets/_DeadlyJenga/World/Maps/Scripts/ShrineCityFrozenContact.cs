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
            // Players walking or landing on a frozen 2000 kg roof do not unfreeze it (their pushes and shots do, through
            // GameEvents.Pushed). Only blocks and debris hitting it count.
            if (collision.gameObject.layer == DeadlyJenga.Core.Layers.Survivor || collision.gameObject.layer == DeadlyJenga.Core.Layers.Surface) return;
            if (tracker && body && body.isKinematic) tracker.Hit(body, collision.relativeVelocity.magnitude);
        }
    }
}
