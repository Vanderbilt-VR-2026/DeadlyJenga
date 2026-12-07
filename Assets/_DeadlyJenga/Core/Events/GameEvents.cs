using System;
using UnityEngine;

namespace DeadlyJenga.Core
{
    public enum MatchSoundCue : byte
    {
        HitConfirm, KillConfirm, PersonalHit, PersonalShot, NearbyHit, NearbyShot,
        PlayerDeath, IslandDeath, DrowningDeath, NearbyDeath
    }

    // Announcements. Whoever causes something raises it; whoever cares listens.
    public static class GameEvents
    {
        public static event Action<Rigidbody, Collider, Vector3, Bounds> BlockEnteredSand;
        public static event Action<Rigidbody> BlockLeftSand;
        public static void RaiseBlockEnteredSand(Rigidbody block, Collider shape, Vector3 surface, Bounds bounds)
            => BlockEnteredSand?.Invoke(block, shape, surface, bounds);
        public static void RaiseBlockLeftSand(Rigidbody block) => BlockLeftSand?.Invoke(block);

        public static event Action<Vector3, float> BlockHit;                  // position, strength
        public static event Action<GameObject, Vector3> Pushed;               // who, force
        // The match delivers only the cue selected for this listener, at its original position.
        public static event Action<MatchSoundCue, Vector3> MatchSound;
        public static void RaiseMatchSound(MatchSoundCue cue, Vector3 position) => MatchSound?.Invoke(cue, position);
        public static event Action<GameObject, float> Damaged;                // who, amount
        public static event Action<GameObject, GameObject> Eliminated;        // who, source
        public static event Action<GameObject, EffectType> EffectStarted;     // who, effect
        public static event Action<GameObject, EffectType> EffectEnded;
        public static event Action<HazardType, Vector3> HazardStarted;        // hazard, position
        public static event Action<HazardType, Vector3> HazardEnded;
        public static event Action<GameObject, string> Emoted;              // who, emote name
        public static event Action RoundStarted;
        public static event Action RoundEnded;
        public static event Action<float> DepartureStarted;
        public static event Action<GameObject> HomeStarted;
        public static void RaiseHomeStarted(GameObject home) => HomeStarted?.Invoke(home);
        public static event Action<GameObject> SessionStarted;                // the session object; menus and HUDs attach here
        public static event Action<GameObject> LobbyStarted;                  // the lobby object (also ILobbyControls); its terminals attach here
        public static event Action<GameObject, float> BlockCracked;           // block, stress
        public static event Action<GameObject, Vector3, Vector3> BlockBroken; // block, where it was, its velocity
        public static event Action<float> RewindStarted;                      // seconds being rewound
        public static event Action RewindEnded;
        public static event Action<GameObject, Vector3, Color, string, bool> BodyBurst; // who, where, body color, display name, is it the local player (looks only)

        public static void RaiseBlockHit(Vector3 position, float strength) => BlockHit?.Invoke(position, strength);
        public static void RaisePushed(GameObject who, Vector3 force) => Pushed?.Invoke(who, force);
        public static void RaiseDamaged(GameObject who, float amount) => Damaged?.Invoke(who, amount);
        public static void RaiseEliminated(GameObject who, GameObject source) => Eliminated?.Invoke(who, source);
        public static void RaiseEffectStarted(GameObject who, EffectType type) => EffectStarted?.Invoke(who, type);
        public static void RaiseEffectEnded(GameObject who, EffectType type) => EffectEnded?.Invoke(who, type);
        public static void RaiseHazardStarted(HazardType type, Vector3 position) => HazardStarted?.Invoke(type, position);
        public static void RaiseHazardEnded(HazardType type, Vector3 position) => HazardEnded?.Invoke(type, position);
        public static void RaiseEmoted(GameObject who, string emote) => Emoted?.Invoke(who, emote);
        public static void RaiseRoundStarted() => RoundStarted?.Invoke();
        public static void RaiseRoundEnded() => RoundEnded?.Invoke();
        public static void RaiseDepartureStarted(float seconds) => DepartureStarted?.Invoke(seconds);
        public static void RaiseSessionStarted(GameObject session) => SessionStarted?.Invoke(session);
        public static void RaiseLobbyStarted(GameObject lobby) => LobbyStarted?.Invoke(lobby);
        public static void RaiseBlockCracked(GameObject block, float stress) => BlockCracked?.Invoke(block, stress);
        public static void RaiseBlockBroken(GameObject block, Vector3 position, Vector3 velocity) => BlockBroken?.Invoke(block, position, velocity);
        public static void RaiseRewindStarted(float seconds) => RewindStarted?.Invoke(seconds);
        public static void RaiseRewindEnded() => RewindEnded?.Invoke();
        public static void RaiseBodyBurst(GameObject who, Vector3 position, Color color, string name, bool local) => BodyBurst?.Invoke(who, position, color, name, local);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            MatchSound = null; BlockEnteredSand = null; BlockLeftSand = null;
            BlockHit = null; Pushed = null; Damaged = null; Eliminated = null;
            EffectStarted = null; EffectEnded = null; HazardStarted = null; HazardEnded = null;
            RoundStarted = null; RoundEnded = null; Emoted = null; SessionStarted = null; LobbyStarted = null;
            BlockCracked = null; BlockBroken = null; RewindStarted = null; RewindEnded = null; BodyBurst = null;
            DepartureStarted=null; HomeStarted=null;
        }
    }
}
