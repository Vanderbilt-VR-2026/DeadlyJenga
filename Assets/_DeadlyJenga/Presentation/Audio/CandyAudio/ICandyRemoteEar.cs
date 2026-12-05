using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Q111: a virtual ear inside a running match. CandyAudioEngine plays the match sounds this ear
    // hears at Project(position) instead of culling them, so sounds already triggered on this
    // machine are reused rather than duplicated. LobbyLiveMapAudio is the one implementation.
    public interface ICandyRemoteEar
    {
        bool Live { get; }                       // false: no remote voices at all
        Vector3 Ear { get; }                     // match-space listening point
        bool Covers(Vector3 matchPosition);      // inside the watched match
        Vector3 Project(Vector3 matchPosition);  // where that point plays (lobby space)
        Transform BedAnchor { get; }             // loops on this transform are the bed
        int MaxVoices { get; }                   // bed + highlights
        int BedVoices { get; }                   // slots kept for the bed
        float EventsPerSecond { get; }           // remote one-shot rate limit
        float Gain { get; }                      // fade in/out, 0..1
        float MinDistance { get; }               // lobby-space rolloff of remote voices
        float MaxDistance { get; }
    }
}
