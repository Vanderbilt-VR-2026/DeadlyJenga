using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    // No joints or per-frame attraction. Revisit support only when a connection breaks.
    public sealed class MagneticStructure : MonoBehaviour
    {
        public readonly List<MagneticBlock> Blocks = new List<MagneticBlock>();
        readonly List<List<int>> neighbors = new List<List<int>>();
        readonly Queue<int> queue = new Queue<int>();
        readonly List<Pose> rest = new List<Pose>();
        readonly List<float> authoredExposure = new List<float>();
        readonly List<CollisionDetectionMode> collisionModes = new List<CollisionDetectionMode>();
        readonly Queue<MagneticBlock> releases = new Queue<MagneticBlock>();
        readonly List<Vector3> releaseVelocity = new List<Vector3>();
        bool batchedBreakaway, pending;
        internal bool BatchesBreakaway => batchedBreakaway;
        public void UseBatchedBreakaway() => batchedBreakaway = true;
        // Resting supports (optional, before Add): a block stays held only while something it rests on is held.
        readonly List<List<int>> restsOn = new List<List<int>>(), carries = new List<List<int>>();
        bool resting;
        public void UseRestingSupport() => resting = true;

        void FixedUpdate()
        {
            if (Replica) return;
            if (pending)
            {
                pending = false;
                if (batchedBreakaway) DetachAroundBreaks();
                else Recompute();
                Changed?.Invoke();
            }
            if (releases.Count > 0) ReleasePieces();
        }

        static readonly ProfilerMarker ReleaseMarker = new ProfilerMarker("DJ.Magnet.Release");
        static readonly ProfilerMarker RecomputeMarker = new ProfilerMarker("DJ.Magnet.Recompute");

        void ReleasePieces()
        {
            using var sample = ReleaseMarker.Auto();
            // Every loose piece is let go the step it comes loose, so nothing hangs in the air.
            // A disaster limits how fast it breaks blocks instead (see TakeHazardBreak).
            bool shaking = UnderHazard;
            while (releases.Count > 0)
            {
                var block = releases.Dequeue();
                if (!block || !block.gameObject.activeSelf || !block.Body.isKinematic) continue;
                SetBody(block);
                var impulse = releaseVelocity[block.Index];
                releaseVelocity[block.Index] = Vector3.zero;
                if (shaking) impulse += LooseKick(block);
                if (impulse.sqrMagnitude > 0) block.Body.AddForce(impulse, ForceMode.VelocityChange);
            }
        }

        // Disaster wear (batched structures only). Maps may change these after building the structure.
        // Damage per 1 m/s of disaster push, on the most exposed (highest, outermost) block.
        public float hazardWear = 1;
        // Share of hazardWear that the lowest, innermost block takes.
        [Range(0, 1)] public float shelteredWear = .35f;
        // Outward speed (m/s) of a piece that comes loose while a disaster is acting on the structure.
        public float looseKick = 2.5f;
        // Share of the structure a disaster may break per second (pieces above a break fall with it).
        public float looseShare = .02f;
        // A push (m/s) from a player, hand or weapon that knocks a held block loose at once.
        public float pushRelease = .5f;
        // A hit by a moving body (relative m/s) that knocks a held block loose at once.
        public float hitRelease = 4f;
        float lastHazard = -10;
        struct BreakBudget
        {
            internal float tokens, updatedAt;
            internal bool started;

            internal bool Take(float rate, float burst, float now)
            {
                tokens = started ? Mathf.Min(burst, tokens + rate * (now - updatedAt)) : burst;
                started = true;
                updatedAt = now;
                if (tokens < 1) return false;
                tokens--;
                return true;
            }
        }

        BreakBudget defaultBudget;
        BreakBudget[] districtBudgets;
        float[] districtShares;

        internal void SetHazardBreakShares(params float[] shares)
        {
            districtShares = shares;
            districtBudgets = new BreakBudget[shares.Length];
        }
        Vector3 center;
        float bottom, height = 1, reach = 1;
        bool measured;
        public int BrokenCount { get { int n = 0; foreach (var b in Blocks) if (b && b.Broken) n++; return n; } }
        internal bool UnderHazard => Time.time - lastHazard < .5f;

        // A disaster may break one more held block now. Keeps one disaster from flattening the map.
        internal bool TakeHazardBreak(int group)
        {
            float rate = Mathf.Max(1, Blocks.Count * looseShare);
            if (districtBudgets == null) return defaultBudget.Take(rate, rate * .5f, Time.time);
            float districtRate = rate * districtShares[group];
            return districtBudgets[group].Take(districtRate, Mathf.Max(1, districtRate * .5f), Time.time);
        }

        // How much of a disaster push a supported block takes as damage.
        internal float HazardWear(MagneticBlock block)
        {
            lastHazard = Time.time;
            if (!measured) Measure();
            int index = block.Index;
            float exposure = authoredExposure[index];
            if (float.IsNaN(exposure))
            {
                // Rest bounds and positions are fixed; the map's wear tunings are still live.
                var p = rest[index].position;
                float high = (p.y - bottom) / height;
                float outer = new Vector2(p.x - center.x, p.z - center.z).magnitude / reach;
                exposure = Mathf.Clamp01((high + outer) * .6f);
                authoredExposure[index] = exposure;
            }
            return hazardWear * Mathf.Lerp(shelteredWear, 1, exposure);
        }

        void Measure()
        {
            measured = true;
            if (rest.Count == 0) return;
            var bounds = new Bounds(rest[0].position, Vector3.zero);
            foreach (var pose in rest) bounds.Encapsulate(pose.position);
            center = bounds.center;
            bottom = bounds.min.y;
            height = Mathf.Max(1, bounds.size.y);
            reach = 1;
            foreach (var pose in rest)
                reach = Mathf.Max(reach, new Vector2(pose.position.x - center.x, pose.position.z - center.z).magnitude);
        }

        // Pieces that come loose during a disaster tumble outward instead of standing in place.
        Vector3 LooseKick(MagneticBlock block)
        {
            if (looseKick <= 0) return Vector3.zero;
            if (!measured) Measure();
            var away = block.Body.position - center;
            away.y = 0;
            if (away.sqrMagnitude < .01f) away = Vector3.right;
            // A small fixed spread per block so pieces do not all leave on the same line.
            float turn = ((uint)block.Index * 2654435761u >> 24) / 255f * 60 - 30;
            away = Quaternion.Euler(0, turn, 0) * away.normalized;
            return (away + Vector3.up * .25f) * looseKick;
        }

        internal void AddReleaseVelocity(MagneticBlock block, Vector3 velocity)
            => releaseVelocity[block.Index] = Vector3.ClampMagnitude(releaseVelocity[block.Index] + velocity, 18f);

        public bool Replica { get; private set; }
        public int Recomputations { get; private set; }
        public event Action Changed;

        public void Add(MagneticBlock block)
        {
            block.Structure = this; block.Index = Blocks.Count;
            Blocks.Add(block); neighbors.Add(new List<int>());
            if (resting) { restsOn.Add(new List<int>()); carries.Add(new List<int>()); }
            if (batchedBreakaway)
            {
                releaseVelocity.Add(Vector3.zero);
                rest.Add(new Pose(block.Body.position, block.Body.rotation));
                authoredExposure.Add(float.NaN);
                collisionModes.Add(block.Body.collisionDetectionMode);
            }
        }
        public void Connect(int a, int b)
        {
            if (a == b || neighbors[a].Contains(b)) return;
            neighbors[a].Add(b); neighbors[b].Add(a);
        }
        // Resting mode: `upper` rests on `lower`.
        public void ConnectResting(int lower, int upper)
        {
            if (!resting || lower == upper || restsOn[upper].Contains(lower)) return;
            restsOn[upper].Add(lower); carries[lower].Add(upper);
            Connect(lower, upper);
        }
        public void Break(MagneticBlock block)
        {
            if (Replica || block.Structure != this || block.Broken) return;
            block.Broken = true;
            if (batchedBreakaway)
            {
                block.Supported = false;
                releases.Enqueue(block);
                broke.Add(block.Index);
                pending = true;
                return;
            }
            Recompute();
            Changed?.Invoke();
        }
        public int[] SaveBroken()
        {
            var broken = new List<int>();
            foreach (var block in Blocks) if (block.Broken) broken.Add(block.Index);
            return broken.ToArray();
        }
        public void Restore(int[] broken)
        {
            if (broken != null) foreach (int i in broken) Blocks[i].Broken = true;
            Recompute();
        }
        public void SetReplica(bool replica)
        {
            if (batchedBreakaway && Replica && !replica)
            {
                // Replica poses already arrived through the world snapshot.
                for (int i = 0; i < Blocks.Count; i++)
                {
                    var block = Blocks[i];
                    var pose = rest[i];
                    if (!block.gameObject.activeSelf || (block.Body.position - pose.position).sqrMagnitude > .0144f ||
                        Quaternion.Angle(block.Body.rotation, pose.rotation) > 2)
                        block.Broken = true;
                }
                Replica = false;
                foreach (var block in Blocks) if (block.Broken)
                {
                    block.Supported = false;
                    if (block.gameObject.activeSelf)
                    {
                        SetBody(block);
                    }
                }
                Recompute();
                return;
            }
            Replica = replica;
            foreach (var block in Blocks) SetBody(block);
        }
        void SetBody(MagneticBlock block)
        {
            bool pinned = Replica || block.Supported;
            bool wasPinned = block.Body.isKinematic;
            if (pinned && !block.Body.isKinematic)
            {
                block.Body.linearVelocity = Vector3.zero;
                block.Body.angularVelocity = Vector3.zero;
            }
            if (batchedBreakaway && pinned) block.Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            block.Body.isKinematic = pinned;
            if (batchedBreakaway && !pinned) block.Body.collisionDetectionMode = collisionModes[block.Index];
            block.Body.interpolation = Replica ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
            if (!pinned && wasPinned) block.Body.WakeUp();
        }
        // Only the blocks next to a break can lose support. Search from each one for a foundation;
        // a group that cannot reach one comes loose this step. Much cheaper than walking the whole map.
        readonly List<int> broke = new List<int>();
        readonly List<int> group = new List<int>();
        int[] seen, pathParent, foundationPath;
        int searchId, detachPass;

        void DetachAroundBreaks()
        {
            using var sample = RecomputeMarker.Auto();
            if (resting) { DropUnsupported(); return; }
            if (seen == null || seen.Length < Blocks.Count)
            {
                seen = new int[Blocks.Count];
                pathParent = new int[Blocks.Count];
                foundationPath = new int[Blocks.Count];
            }
            detachPass++;
            for (int i = 0; i < broke.Count; i++)
                foreach (int n in neighbors[broke[i]])
                {
                    if (Blocks[n].Broken || ReachesFoundation(n)) continue;
                    foreach (int g in group)
                    {
                        var block = Blocks[g];
                        block.Supported = false;
                        block.Broken = true;
                        releases.Enqueue(block);
                    }
                }
            broke.Clear();
        }

        // Resting mode: walk up from each break. A block whose every support is gone comes loose this step,
        // and the blocks it carried are checked in turn.
        void DropUnsupported()
        {
            queue.Clear();
            foreach (int i in broke) queue.Enqueue(i);
            broke.Clear();
            while (queue.Count > 0)
            {
                int a = queue.Dequeue();
                foreach (int c in carries[a])
                {
                    var block = Blocks[c];
                    if (block.Broken || block.foundationAnchor || StillRests(c)) continue;
                    block.Supported = false;
                    block.Broken = true;
                    releases.Enqueue(block);
                    queue.Enqueue(c);
                }
            }
        }

        bool StillRests(int index)
        {
            foreach (int s in restsOn[index])
                if (Blocks[s].Supported && !Blocks[s].Broken) return true;
            return false;
        }

        bool ReachesFoundation(int start)
        {
            if (foundationPath[start] == detachPass) return true;
            searchId++;
            queue.Clear();
            group.Clear();
            queue.Enqueue(start);
            seen[start] = searchId;
            pathParent[start] = -1;
            while (queue.Count > 0)
            {
                int a = queue.Dequeue();
                group.Add(a);
                if (Blocks[a].foundationAnchor || foundationPath[a] == detachPass)
                {
                    // Only nodes on the proven route are cached. A failed search
                    // cannot detach any node that still has a route to a foundation.
                    for (int member = a; member >= 0; member = pathParent[member])
                        foundationPath[member] = detachPass;
                    return true;
                }
                foreach (int b in neighbors[a])
                {
                    var next = Blocks[b];
                    // Same rule as Recompute: a weaker block cannot hold up a stronger one.
                    if (next.Broken || seen[b] == searchId || next.strength < Blocks[a].strength) continue;
                    seen[b] = searchId;
                    pathParent[b] = a;
                    queue.Enqueue(b);
                }
            }
            return false;
        }

        public void Recompute()
        {
            using var sample = RecomputeMarker.Auto();
            broke.Clear();
            Recomputations++;
            queue.Clear();
            foreach (var block in Blocks)
            {
                block.Supported = !block.Broken && block.foundationAnchor;
                if (block.Supported) queue.Enqueue(block.Index);
            }
            while (queue.Count > 0)
            {
                int a = queue.Dequeue();
                foreach (int b in resting ? carries[a] : neighbors[a])
                {
                    var next = Blocks[b];
                    // A weak bridge cannot become a replacement foundation for a strong tower.
                    if (next.Broken || next.Supported || Blocks[a].strength < next.strength) continue;
                    next.Supported = true; queue.Enqueue(b);
                }
            }
            foreach (var block in Blocks)
            {
                // Detachment is permanent until rebuild; fallen pieces never snap back remotely.
                bool detached = !block.Supported && !block.Broken;
                if (!block.Supported) block.Broken = true;
                if (batchedBreakaway && detached)
                    releases.Enqueue(block);
                else if (!batchedBreakaway || block.Supported && !block.Body.isKinematic)
                    SetBody(block);
            }
        }
    }
}
