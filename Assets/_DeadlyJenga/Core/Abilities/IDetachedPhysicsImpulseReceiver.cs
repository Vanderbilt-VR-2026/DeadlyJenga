using UnityEngine;

namespace DeadlyJenga.Core
{
    public interface IDetachedPhysicsImpulseReceiver
    {
        // True consumes both world-space deltas. False leaves the normal caller responsible for the impulse.
        bool TryApplyDetachedImpulse(Vector3 linearVelocityDelta, Vector3 angularVelocityDelta, GameObject source);
    }
}
