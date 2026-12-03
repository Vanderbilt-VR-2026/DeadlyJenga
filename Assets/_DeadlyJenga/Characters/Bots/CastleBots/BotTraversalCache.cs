using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;

namespace DeadlyJenga.CastleBots
{
    public static class BotTraversalCache
    {
        // Four slots per bucket keep misses bounded even when moving blocks produce many new keys.
        const int Buckets = 4096, EntriesPerBucket = 4;
        struct LinkEntry
        {
            public (Vector3Int from, Vector3Int to, int capability) key;
            public uint generation;
            public bool valid;
            public CastleBotRoute route;
            public float speed, until;
        }
        static readonly LinkEntry[] links = new LinkEntry[Buckets * EntriesPerBucket];
        static uint cacheGeneration;
        struct LandingEntry
        {
            public (Vector3Int cell, int height, int radius, int support) key;
            public uint generation;
            public bool valid;
            public float until;
        }
        static readonly LandingEntry[] landings = new LandingEntry[Buckets * EntriesPerBucket];
        static IWorldQuery world;
        static int worldRevision;
        public static int Hits { get; private set; }
        public static int Misses { get; private set; }
        static Vector3Int Cell(Vector3 p) => Vector3Int.RoundToInt(p * 50);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset() { InvalidateCaches(); world = null; worldRevision = 0; Hits = Misses = 0; }
        static void InvalidateCaches()
        {
            // A revision expires both caches without clearing their buffers on a gameplay frame.
            if (++cacheGeneration != 0) return;
            System.Array.Clear(links, 0, links.Length);
            System.Array.Clear(landings, 0, landings.Length);
            cacheGeneration = 1;
        }
        static void CheckWorld()
        {
            var active = Services.World;
            int revision = (active as ISyncedWorld)?.Revision ?? 0;
            if (ReferenceEquals(world, active) && worldRevision == revision) return;
            InvalidateCaches();
            world = active;
            worldRevision = revision;
        }
        public static bool Landing(CastleSurvivor motor,Vector3 point)
            => Landing(motor, point, default);
        internal static bool Landing(CastleSurvivor motor, CastleBotLanding support)
            => Landing(motor, support.Point, support);
        static bool Landing(CastleSurvivor motor, Vector3 point, CastleBotLanding support)
        {
            CheckWorld();
            int supportId = support.body ? support.body.GetInstanceID() : support.surface ? support.surface.GetInstanceID() : 0;
            var key=(Cell(point),Mathf.RoundToInt(motor.StandingHeight*1000),Mathf.RoundToInt(motor.Capsule.radius*1000),supportId);
            int first = (key.GetHashCode() & (Buckets - 1)) * EntriesPerBucket;
            int replace = first;
            float oldest = float.PositiveInfinity;
            float now = Time.time;
            for (int i = first; i < first + EntriesPerBucket; i++)
            {
                ref var entry = ref landings[i];
                if (entry.generation == cacheGeneration && entry.until > now && entry.key.Equals(key))
                    return entry.valid;
                float expires = entry.generation == cacheGeneration ? entry.until : float.NegativeInfinity;
                if (expires < oldest) { oldest = expires; replace = i; }
            }
            bool valid = CastleBotNavigation.Landing(motor, point, out var hit) &&
                (supportId == 0 || support.Matches(hit));
            landings[replace] = new LandingEntry { key = key, generation = cacheGeneration, valid = valid, until = now + .4f };
            return valid;
        }
        public static bool TryLink(CastleSurvivor motor, Vector3 from, Vector3 to, out CastleBotRoute route, out float speed)
        {
            CheckWorld();
            // Actor-specific restrictions cannot be shared between capability profiles.
            if (motor.ClimbPermission != null)
                return CastleBotNavigation.TryLink(motor, from, to, out route, out speed);
            var rules = MatchRuntime.Current?.RulesFor(motor.gameObject);
            int capability;
            unchecked
            {
                capability = Mathf.RoundToInt(motor.EffectiveWalkSpeed * 100);
                capability = capability * 31 + Mathf.RoundToInt(motor.StandingHeight * 100);
                capability = capability * 31 + Mathf.RoundToInt(motor.Capsule.radius * 100);
                capability = capability * 31 + Mathf.RoundToInt(motor.jumpHeight * 100);
                capability = capability * 31 + Mathf.RoundToInt(motor.gravity * 100);
                capability = capability * 31 + Mathf.RoundToInt(motor.vaultMaxRise * 100);
                capability = capability * 31 + Mathf.RoundToInt(motor.vaultReach * 100);
                capability = capability * 31 + Mathf.RoundToInt(motor.GripRemaining * 20);
                capability = capability * 31 + (motor.CarryingFlag ? 1 : 0);
                capability = capability * 31 + (rules == null || rules.canJump ? 1 : 0);
                capability = capability * 31 + (rules == null || rules.canVault ? 1 : 0);
                capability = capability * 31 + (rules == null || rules.canClimb ? 1 : 0);
                capability = capability * 31 + (rules!=null&&rules.enemyClimbBlocked?motor.Team:-1);
                capability = capability * 31 + (motor.climbingEnabled?1:0);
                capability = capability * 31 + Mathf.RoundToInt(motor.climbSpeed*100);
                capability = capability * 31 + Mathf.RoundToInt(motor.climbGripSeconds*100);
                capability = capability * 31 + Mathf.RoundToInt(CastleBotNavigation.MaximumDrop(motor)*100);
            }
            var key = (Cell(from), Cell(to), capability);
            int first = (key.GetHashCode() & (Buckets - 1)) * EntriesPerBucket;
            int replace = first;
            float oldest = float.PositiveInfinity;
            float now = Time.time;
            for (int i = first; i < first + EntriesPerBucket; i++)
            {
                ref var cached = ref links[i];
                if (cached.generation == cacheGeneration && cached.until > now && cached.key.Equals(key))
                {
                    Hits++;
                    route = cached.route;
                    speed = cached.speed;
                    return cached.valid;
                }
                float expires = cached.generation == cacheGeneration ? cached.until : float.NegativeInfinity;
                if (expires < oldest) { oldest = expires; replace = i; }
            }
            Misses++;
            bool valid = CastleBotNavigation.TryLink(motor, from, to, out route, out speed);
            links[replace] = new LinkEntry
            {
                key = key, generation = cacheGeneration, valid = valid, route = route, speed = speed, until = now + .5f
            };
            return valid;
        }
    }
}
