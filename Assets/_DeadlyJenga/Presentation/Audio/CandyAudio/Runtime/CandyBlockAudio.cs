using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // An ordinary block retains the same single component and both Unity contact messages.
    public sealed class CandyBlockAudio : CandyBlockAudioPose
    {
#if UNITY_EDITOR
        public static bool SkipWalledCollisionListenerForDiagnostics { get; set; }
        public static bool SkipEgyptianCollisionListenerForDiagnostics { get; set; }
#endif

        void OnCollisionEnter(Collision collision) => ObserveCollisionEnter(collision);
        void OnCollisionStay(Collision collision) => ObserveCollisionStay(collision);
    }
}
