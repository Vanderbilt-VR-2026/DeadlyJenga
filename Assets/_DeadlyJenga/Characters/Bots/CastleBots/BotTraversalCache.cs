using System.Collections.Generic;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;

namespace DeadlyJenga.CastleBots
{
    public static class BotTraversalCache
    {
        // Four slots per bucket keep misses bounded even when moving blocks produce many new keys.
        const int LinkBuckets = 4096, LinksPerBucket = 4;
        struct LinkEntry
        {
            public (Vector3Int from, Vector3Int to, int capability) key;
            public uint generation;
            public bool valid;
            public CastleBotRoute route;
            public float speed, until;
        }
        static readonly LinkEntry[] links = new LinkEntry[LinkBuckets * LinksPerBucket];
        static uint linkGeneration;
        struct LandingEntry { public bool valid; public float until; }
        static readonly Dictionary<(Vector3Int,int,int,int),LandingEntry> landings=new Dictionary<(Vector3Int,int,int,int),LandingEntry>();
        static IWorldQuery world;
        static int worldRevision;
        public static int Hits { get; private set; }
        public static int Misses { get; private set; }
        static Vector3Int Cell(Vector3 p) => Vector3Int.RoundToInt(p * 50);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset() { InvalidateLinks(); landings.Clear(); world = null; worldRevision = 0; Hits = Misses = 0; }
        static void InvalidateLinks()
        {
            // A revision invalidates all old links without clearing the buffer on a gameplay frame.
            if (++linkGeneration != 0) return;
            System.Array.Clear(links, 0, links.Length);
            linkGeneration = 1;
        }
        static void CheckWorld()
        {
            var active = Services.World;
            int revision = (active as ISyncedWorld)?.Revision ?? 0;
            if (ReferenceEquals(world, active) && worldRevision == revision) return;
            InvalidateLinks();
            landings.Clear();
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
            if(landings.TryGetValue(key,out var entry)&&Time.time<entry.until)return entry.valid;
            bool valid = CastleBotNavigation.Landing(motor, point, out var hit) &&
                (supportId == 0 || support.Matches(hit));
            if(landings.Count>16000)landings.Clear();
            landings[key]=new LandingEntry{valid=valid,until=Time.time+.4f};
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
            int first = (key.GetHashCode() & (LinkBuckets - 1)) * LinksPerBucket;
            int replace = first;
            float oldest = float.PositiveInfinity;
            float now = Time.time;
            for (int i = first; i < first + LinksPerBucket; i++)
            {
                ref var cached = ref links[i];
                if (cached.generation == linkGeneration && cached.until > now && cached.key.Equals(key))
                {
                    Hits++;
                    route = cached.route;
                    speed = cached.speed;
                    return cached.valid;
                }
                float expires = cached.generation == linkGeneration ? cached.until : float.NegativeInfinity;
                if (expires < oldest) { oldest = expires; replace = i; }
            }
            Misses++;
            bool valid = CastleBotNavigation.TryLink(motor, from, to, out route, out speed);
            links[replace] = new LinkEntry
            {
                key = key, generation = linkGeneration, valid = valid, route = route, speed = speed, until = now + .5f
            };
            return valid;
        }
    }
}
