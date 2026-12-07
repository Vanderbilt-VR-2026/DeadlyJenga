using System.Collections.Generic;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleDebris
    {
        sealed partial class WalledActivation
        {
            const int BudgetOldestScan = 96, BudgetOldestAttempts = 16;
            const int BudgetNativeScan = 112, BudgetNativeAttempts = 8, BudgetNativeStarts = 4;
            const float BudgetOldestAge = .65f, NativeSeparationLimit = .002f;
            static readonly ProfilerMarker BudgetCohortMarker = new("DJ.Walled.BudgetCohorts");
            readonly List<ActivationEntry> budgetOldest = new(BudgetOldestAttempts);
            readonly HashSet<int> budgetOldestIds = new();
            readonly int[] budgetAdmittedAgeBuckets = new int[26];
            readonly int[] budgetBlockerCounts = new int[6];
            readonly bool budgetCohorts;
            int budgetNativeCursor, budgetLateScanned, budgetLateTests, budgetLateStarted, budgetLateMoved;
            int budgetLateSupportBlocked, budgetPeerStarts, budgetOldestRetries, budgetOldestStarts;
            float budgetWorstBlockedAge;
            string budgetWorstBlocker = "";

            enum BudgetBlocker { Capacity, Static, Staged, Native, Filtered, Unknown }

            public bool BudgetCohortWitnessed => budgetCohorts && (budgetPeerStarts > 0 || budgetLateMoved > 0);

            string BudgetCohortEvidence() => budgetCohorts ?
                $"cohorts=on peerAdoptions={budgetPeerStarts} oldestRetries={budgetOldestRetries} " +
                $"oldestStarts={budgetOldestStarts} lateScanned={budgetLateScanned} lateTests={budgetLateTests} " +
                $"lateStarted={budgetLateStarted} lateMoved={budgetLateMoved} lateSupportBlocked={budgetLateSupportBlocked} " +
                $"queueAdmitP95Upper={BudgetLaunchP95Upper()} " +
                $"blockCapacity={budgetBlockerCounts[(int)BudgetBlocker.Capacity]} " +
                $"blockStatic={budgetBlockerCounts[(int)BudgetBlocker.Static]} " +
                $"blockStaged={budgetBlockerCounts[(int)BudgetBlocker.Staged]} " +
                $"blockNative={budgetBlockerCounts[(int)BudgetBlocker.Native]} " +
                $"blockFiltered={budgetBlockerCounts[(int)BudgetBlocker.Filtered]} " +
                $"blockUnknown={budgetBlockerCounts[(int)BudgetBlocker.Unknown]} worstBlocked=[{budgetWorstBlocker}]" :
                "cohorts=off";

            BudgetBlocker IdentifyBudgetBlocker(BudgetOverlap overlap)
            {
                if (overlap.full) return BudgetBlocker.Capacity;
                if (!overlap.blocker) return BudgetBlocker.Unknown;
                var body = overlap.blocker.attachedRigidbody;
                if (!body) return BudgetBlocker.Static;
                if (!owner.lookup.TryGetValue(body, out var block)) return BudgetBlocker.Unknown;
                if (block.activation is { airborne: true }) return BudgetBlocker.Filtered;
                if (block.activation is { staged: true }) return BudgetBlocker.Staged;
                return body.isKinematic ? BudgetBlocker.Unknown : BudgetBlocker.Native;
            }

            void RecordBudgetQueueBlocker(ActivationEntry entry, BudgetOverlap overlap)
            {
                var category = IdentifyBudgetBlocker(overlap);
                budgetBlockerCounts[(int)category]++;
                entry.rubbleLastBlocker = overlap.blocker;
                float age = Time.fixedTime - entry.queuedAt;
                if (age <= budgetWorstBlockedAge) return;
                budgetWorstBlockedAge = age;
                budgetWorstBlocker = $"age={age:F2}s original={entry.index}/{entry.bodyObject.name} " +
                    $"category={category} other={ColliderId(overlap.blocker)} " +
                    $"{(overlap.blocker ? overlap.blocker.name : "none")} depth={overlap.depth:F3}m count={overlap.count}";
            }

            void RecordBudgetLaunchAge(float age)
            {
                int slot = Mathf.Clamp(Mathf.FloorToInt(age * 5), 0, budgetAdmittedAgeBuckets.Length - 1);
                budgetAdmittedAgeBuckets[slot]++;
            }

            string BudgetLaunchP95Upper()
            {
                int total = 0;
                foreach (int count in budgetAdmittedAgeBuckets) total += count;
                if (total == 0) return "unsampled";
                int remaining = Mathf.CeilToInt(total * .95f);
                for (int i = 0; i < budgetAdmittedAgeBuckets.Length; i++)
                {
                    remaining -= budgetAdmittedAgeBuckets[i];
                    if (remaining <= 0) return i < budgetAdmittedAgeBuckets.Length - 1
                        ? $"{(i + 1) / 5f:F2}s" : ">=5.00s";
                }
                return "unsampled";
            }

            bool IsBudgetCohortPeer(Collider collider, float dt) => TryGetBudgetCohortPeer(collider, dt, out _);

            bool TryGetBudgetCohortPeer(Collider collider, float dt, out ActivationEntry peer)
            {
                peer = null;
                if (!collider || collider.isTrigger || !collider.enabled ||
                    collider.excludeLayers.value != ~0 || collider.layerOverridePriority != int.MaxValue)
                    return false;
                var body = collider.attachedRigidbody;
                if (!body || !body.isKinematic || !body.gameObject.activeInHierarchy ||
                    !owner.lookup.TryGetValue(body, out var other) || other.shape != collider ||
                    other.activation is not { airborne: true, rubbleCohortPaired: false } candidate ||
                    ActiveBudgetSand(candidate)) return false;
                var guard = BudgetGuard(candidate, body.position, candidate.flightVelocity, dt);
                if (TouchesForeground(ExpandBudgetGuard(guard, BudgetAdmissionMargin))) return false;
                peer = candidate;
                return true;
            }

            bool TryBudgetPeerAdoption(ActivationEntry entry, Pose pose, BudgetOverlap overlap, float dt)
            {
                if (overlap.full || entry.rubbleCohortPaired ||
                    !TryGetBudgetCohortPeer(overlap.blocker, dt, out var peer)) return false;
                var withoutPeer = CheckBudgetPose(entry, pose, filteredPeer: overlap.blocker);
                if (withoutPeer.full || withoutPeer.depth > NativeSeparationLimit) return false;
                // This pair already has no native contact: the peer's original solid is query-only.
                // Keep the real overlapping pose but never give it a native clearance certificate.
                entry.rubbleClearAt = float.NegativeInfinity;
                entry.rubbleLastBlocker = null;
                entry.rubbleCohortPaired = peer.rubbleCohortPaired = true;
                budgetPeerStarts++;
                return true;
            }

            int StartOldestBudgetFlights(float now, float dt)
            {
                budgetOldest.Clear();
                budgetOldestIds.Clear();
                for (int trimmed = 0; trimmed < BudgetOldestScan && pending.Count > 0 && !pending.Peek().queued; trimmed++)
                    pending.Dequeue();
                int scanned = 0;
                foreach (var entry in pending)
                {
                    if (++scanned > BudgetOldestScan || budgetOldest.Count >= BudgetOldestAttempts ||
                        now - entry.queuedAt < BudgetOldestAge) break;
                    if (!entry.staged || !entry.queued || !budgetOldestIds.Add(entry.index)) continue;
                    budgetOldest.Add(entry);
                }
                int started = 0;
                foreach (var entry in budgetOldest)
                {
                    if (!entry.staged || !entry.queued) continue;
                    budgetOldestRetries++;
                    if (LaunchBudgetQueued(entry, now, dt)) started++;
                }
                budgetOldestStarts += started;
                return started;
            }

            bool NativeBudgetDeparture(ActivationEntry entry, float dt, out Pose pose, out Vector3 velocity, out Vector3 spin)
            {
                pose = default;
                velocity = spin = Vector3.zero;
                var block = entry.block;
                var body = block.body;
                if (entry.rubbleEverUsed || entry.staged || entry.airborne || block.sinking || block.visual ||
                    !body || !body.gameObject.activeInHierarchy || !body.detectCollisions || body.isKinematic ||
                    body.IsSleeping() || !body.useGravity || body.constraints != RigidbodyConstraints.None ||
                    !block.shape || !block.shape.enabled || block.shape.isTrigger || block.shape.gameObject.layer != Layers.Block)
                    return false;
                pose = new Pose(body.position, body.rotation);
                velocity = body.linearVelocity;
                spin = body.angularVelocity;
                return block.origin.y - pose.position.y > .35f && (block.origin - pose.position).sqrMagnitude > .75f &&
                    velocity.y < -.6f && velocity.sqrMagnitude <= MaxQueuedVelocity * MaxQueuedVelocity &&
                    spin.sqrMagnitude <= 9 && !body.TryGetComponent<Joint>(out _) &&
                    pose.position.y - block.halfSize.magnitude > world.WaterHeight(pose.position) + .6f &&
                    !TouchesForeground(ExpandBudgetGuard(BudgetGuard(entry, pose.position, velocity, dt, spin),
                        BudgetAdmissionMargin));
            }

            bool BudgetNativePoseClear(ActivationEntry entry, Pose pose, Vector3 velocity, Vector3 spin, float dt)
            {
                var overlap = CheckBudgetPose(entry, pose);
                if (overlap.full || overlap.depth > NativeSeparationLimit) return false;
                var block = entry.block;
                var center = pose.position + pose.rotation * block.shapeCenter;
                var travel = velocity * (dt * 2) + Physics.gravity * (2 * dt * dt);
                float angle = spin.magnitude * 2 * dt;
                var half = block.halfSize + Vector3.one * (.008f + block.halfSize.magnitude * angle * .5f);
                if (BlockedBudgetNativeSweep(block.body, center, half, Vector3.down, pose.rotation, .16f)) return false;
                if (BlockedBudgetNativeSweep(block.body, center, half, travel.normalized, pose.rotation, travel.magnitude))
                    return false;
                var futureRotation = angle > .0001f
                    ? Quaternion.AngleAxis(angle * Mathf.Rad2Deg, spin.normalized) * pose.rotation
                    : pose.rotation;
                var next = CheckBudgetPose(entry, new Pose(pose.position + travel, futureRotation));
                return !next.full && next.depth <= NativeSeparationLimit;
            }

            bool BlockedBudgetNativeSweep(Rigidbody source, Vector3 center, Vector3 half, Vector3 direction,
                Quaternion rotation, float distance)
            {
                if (distance < .001f) return false;
                int count = ReadBudgetSupportSweep(center, half, direction, rotation, distance, handoffSweep);
                bool blocked = count == handoffSweep.Length;
                for (int i = 0; i < count; i++)
                {
                    var hit = handoffSweep[i];
                    handoffSweep[i] = default;
                    if (hit.collider && hit.rigidbody != source) blocked = true;
                }
                return blocked;
            }

            void AdoptDetachedBudgetBodies(float now, float dt)
            {
                if (entries.Count == 0 || FlightsStarted == 0 || !HazardActive) return;
                using var sample = BudgetCohortMarker.Auto();
                int maximum = Mathf.Min(BudgetNativeScan, entries.Count);
                for (int scanned = 0, probed = 0, started = 0;
                    scanned < maximum && probed < BudgetNativeAttempts && started < BudgetNativeStarts; scanned++)
                {
                    var entry = entries[budgetNativeCursor++];
                    if (budgetNativeCursor == entries.Count) budgetNativeCursor = 0;
                    budgetLateScanned++;
                    if (!NativeBudgetDeparture(entry, dt, out var pose, out var velocity, out var spin)) continue;
                    probed++;
                    budgetLateTests++;
                    if (!BudgetNativePoseClear(entry, pose, velocity, spin, dt))
                    {
                        budgetLateSupportBlocked++;
                        continue;
                    }
                    var body = entry.block.body;
                    var block = entry.block;
                    CertifyBudgetPose(entry, pose);
                    entry.rubbleEverUsed = entry.rubbleLateNative = true;
                    entry.stagedPosition = pose.position;
                    entry.stagedRotation = pose.rotation;
                    entry.airborne = true;
                    entry.flightBegan = now;
                    entry.flightVelocity = block.velocity = velocity;
                    entry.flightSpin = spin;
                    entry.rubbleGroundedAt = entry.rubbleSinkAt = entry.rubbleGroundWaitAt = float.NaN;
                    body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    body.isKinematic = true;
                    body.interpolation = RigidbodyInterpolation.Interpolate;
                    entry.farColliderOverride = new WalledFarColliderOverride(block.shape);
                    block.visual = true;
                    if (entry.bodyObject.TryGetComponent<CastleBlock>(out var castleBlock))
                        castleBlock.SetVisualDebris(true);
                    flights.Add(entry);
                    FlightsStarted++;
                    budgetLateStarted++;
                    started++;
                }
            }
        }
    }
}
