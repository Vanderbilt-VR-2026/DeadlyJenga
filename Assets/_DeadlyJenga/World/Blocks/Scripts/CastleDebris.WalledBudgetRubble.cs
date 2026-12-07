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
            const int BudgetRubbleNativeLimit = 24, BudgetRubbleStarts = 72, BudgetRubbleScan = 192;
            const int GroundQueriesPerStep = 20;
            const float GroundCellSize = 1.5f, BudgetGuardLead = .22f;
            static readonly ProfilerMarker BudgetRubbleMarker = new("DJ.Walled.BudgetRubble");
            readonly Dictionary<Vector2Int, float> rubbleGround = new();
            readonly Collider[] handoffHits = new Collider[48];
            readonly bool budgetRubble;
            int budgetStep, groundQueries, groundWarmCursor, allGroundQueries, groundFallbacks, unsafeHandoffs;
            int sandEntries, sandRetired, waterRetired, dryRetired, nearReturns;

            public string BudgetRubbleEvidence() => budgetRubble ?
                $"nativeBudget={BudgetRubbleNativeLimit} groundCells={rubbleGround.Count} groundQueries={allGroundQueries} " +
                $"groundFallbacks={groundFallbacks} sandEntries={sandEntries} sandRetired={sandRetired} " +
                $"waterRetired={waterRetired} dryRest={dryRetired} guardReturns={nearReturns} unsafeHandoffs={unsafeHandoffs}" :
                "off";

            public bool BudgetRubbleWitnessed => budgetRubble && FlightsMoved >= 128 && sandEntries > 0 &&
                sandRetired + waterRetired > 0 && unsafeHandoffs == 0 && StopReason == null &&
                PeakQueueAge <= 2.25f && MaxQueueSeconds <= 2.25f && PeakBackgroundAwake <= 512;

            static bool HasInteractiveRubbleFlyer()
            {
                foreach (var flyer in Tracked.Flyers)
                    if (flyer.Interactive) return true;
                return false;
            }

            bool CanStartBudgetRubble(ActivationEntry entry, Vector3 velocity, float dt)
            {
                var body = entry.block.body;
                return !TouchesForeground(BudgetGuard(entry, body.position, velocity, dt));
            }

            Bounds BudgetGuard(ActivationEntry entry, Vector3 point, Vector3 speed, float dt)
            {
                float lead = BudgetGuardLead + dt;
                float radius = entry.block.halfSize.magnitude + entry.block.shapeCenter.magnitude;
                var path = new Bounds(point, Vector3.one * (radius * 2 + .045f));
                var ahead = path;
                ahead.center += speed * lead + Physics.gravity * (.5f * lead * lead);
                path.Encapsulate(ahead);
                return path;
            }

            bool CanRestoreBudgetRubble(ActivationEntry entry)
            {
                var block = entry.block;
                if (!block.body || !block.shape || !entry.bodyObject || !entry.bodyObject.activeInHierarchy)
                    return true;
                Physics.SyncTransforms();
                var bounds = block.shape.bounds;
                int count = physics.OverlapBox(bounds.center, bounds.extents + Vector3.one * .02f, handoffHits,
                    Quaternion.identity, FlightSolids, QueryTriggerInteraction.Ignore);
                bool clear = count < handoffHits.Length;
                for (int i = 0; i < count; i++)
                {
                    var other = handoffHits[i];
                    handoffHits[i] = null;
                    if (!other || other.attachedRigidbody == block.body) continue;
                    if (Physics.ComputePenetration(block.shape, block.body.position, block.body.rotation,
                        other, other.transform.position, other.transform.rotation, out _, out float penetration) &&
                        penetration > .055f)
                        clear = false;
                }
                if (!clear) unsafeHandoffs++;
                return clear;
            }

            void AdvanceBudgetRubble()
            {
                using var sample = BudgetRubbleMarker.Auto();
                budgetStep++;
                groundQueries = 0;
                if (flights.Count == 0 && Pending == 0 && groundWarmCursor < entries.Count)
                {
                    for (int scanned = 0; scanned < BudgetRubbleScan && groundQueries < GroundQueriesPerStep &&
                            groundWarmCursor < entries.Count; scanned++)
                    {
                        var origin = entries[groundWarmCursor++].block.origin;
                        GroundAt(origin, world.WaterHeight(origin));
                    }
                }
                int handoffs = 0;
                float now = Time.fixedTime, dt = Time.fixedDeltaTime;
                for (int i = flights.Count - 1; i >= 0; i--)
                {
                    var entry = flights[i];
                    if (!entry.airborne || !entry.block.body || !entry.bodyObject || !entry.bodyObject.activeInHierarchy)
                    {
                        RestoreFlight(entry, keepKinematic: false);
                        flights.RemoveAt(i);
                        continue;
                    }
                    var body = entry.block.body;
                    if (TouchesForeground(BudgetGuard(entry, body.position, entry.flightVelocity, dt)))
                    {
                        if (!CanRestoreBudgetRubble(entry))
                        {
                            Stop("unsafe actor rubble handoff", keepKinematic: false, replayPressure: true);
                            return;
                        }
                        RestoreFlight(entry, keepKinematic: false);
                        flights.RemoveAt(i);
                        nearReturns++;
                        handoffs++;
                        continue;
                    }
                    // All pieces are still queryable. Only distant pose integration is distributed.
                    if (((entry.index + budgetStep) & 1) != 0) continue;
                    bool remains = MoveBudgetRubble(entry, now, dt * 2);
                    if (stopped) return;
                    if (remains) continue;
                    RestoreFlight(entry, keepKinematic: true);
                    entry.bodyObject.SetActive(false);
                    flights.RemoveAt(i);
                }
                if (handoffs > 0) Physics.SyncTransforms();
                PeakHandoffsPerStep = Mathf.Max(PeakHandoffsPerStep, handoffs);
                PeakQueueAge = Mathf.Max(PeakQueueAge, OldestQueueSeconds);

                int attempts = Mathf.Min(BudgetRubbleScan, entries.Count);
                for (int n = 0, started = 0; n < attempts && started < BudgetRubbleStarts; n++)
                {
                    var entry = entries[flightCursor++];
                    if (flightCursor == entries.Count) flightCursor = 0;
                    if (!entry.staged || !entry.queued || !TryStartFlight(entry, now, dt)) continue;
                    entry.rubbleGroundedAt = entry.rubbleSinkAt = entry.rubbleGroundWaitAt = float.NaN;
                    started++;
                }
                PeakFlights = Mathf.Max(PeakFlights, flights.Count);
            }

            bool MoveBudgetRubble(ActivationEntry entry, float now, float dt)
            {
                var block = entry.block;
                var body = block.body;
                Vector3 at = body.position;
                var spin = entry.flightSpin;
                var q = body.rotation;
                float speedOfSpin = spin.magnitude;
                if (speedOfSpin > .001f)
                    q = Quaternion.AngleAxis(speedOfSpin * Mathf.Rad2Deg * dt, spin / speedOfSpin) * q;
                if (entry.rubbleSand)
                {
                    float pace = Mathf.Max(.1f, owner.SinkSpeed) * QuicksandPace *
                        (.75f + .25f * Mathf.Sin((now - entry.rubbleSinkAt) * 2.3f + entry.rubbleGround * 7));
                    body.Move(at + Vector3.down * (pace * dt), q);
                    entry.flightVelocity = block.velocity = Vector3.down * pace;
                    if (at.y + Extents(q, block.halfSize).y > entry.rubbleGround - .2f &&
                        now - entry.rubbleSinkAt <= QuicksandSeconds) return true;
                    sandRetired++;
                    return false;
                }

                var velocity = entry.flightVelocity;
                Vector3 offset = q * block.shapeCenter;
                float half = Extents(q, block.halfSize).y;
                var trial = at + velocity * dt + Physics.gravity * (.5f * dt * dt);
                float water = world.WaterHeight(trial + offset);
                float lowest = trial.y + offset.y - half;
                if (lowest < water + .01f)
                {
                    velocity *= Mathf.Exp(-3.2f * dt);
                    velocity.y = Mathf.Max(-.85f, velocity.y);
                    entry.flightSpin *= Mathf.Exp(-2.2f * dt);
                    trial = at + velocity * dt + Physics.gravity * (.5f * dt * dt);
                }

                float terrain = GroundAt(trial, water);
                if (float.IsNaN(terrain))
                {
                    if (float.IsNaN(entry.rubbleGroundWaitAt)) entry.rubbleGroundWaitAt = now;
                    else if (now - entry.rubbleGroundWaitAt >= .18f)
                        Stop("budget rubble terrain cache debt", keepKinematic: false, replayPressure: true);
                    return true;
                }
                entry.rubbleGroundWaitAt = float.NaN;
                if (float.IsFinite(terrain) && trial.y + offset.y - half <= terrain)
                {
                    trial.y = terrain + half - offset.y;
                    if (float.IsNaN(entry.rubbleGroundedAt)) entry.rubbleGroundedAt = now;
                    float friction = Mathf.Exp(-3.8f * dt);
                    velocity = new Vector3(velocity.x * friction, 0, velocity.z * friction);
                    entry.flightSpin = spin * Mathf.Exp(-4f * dt);
                    if (now - entry.rubbleGroundedAt >= .32f)
                    {
                        var trialBox = new Bounds(trial + offset, Extents(q, block.halfSize) * 2);
                        if (owner.SinkDebris && owner.FindSand(trialBox, out var hit) &&
                            Mathf.Abs(hit.point.y - terrain) <= .3f)
                        {
                            entry.rubbleGround = hit.point.y;
                            entry.rubbleSand = hit.collider;
                            entry.rubbleSinkAt = now;
                            sandEntries++;
                            GameEvents.RaiseBlockEnteredSand(body, block.shape, hit.point, trialBox);
                        }
                        else
                        {
                            // Keep a queryable resting proxy. Avoid retrying a failed sand classification every step.
                            entry.rubbleGroundedAt = float.PositiveInfinity;
                            dryRetired++;
                        }
                    }
                }
                else
                {
                    if (trial.y + offset.y + half <= water - 3f)
                    {
                        waterRetired++;
                        return false;
                    }
                    velocity += Physics.gravity * dt;
                }

                if ((trial - at).sqrMagnitude > .000001f || speedOfSpin > .001f) body.Move(trial, q);
                entry.flightVelocity = block.velocity = velocity;
                if (!entry.flightMoved && (trial - entry.stagedPosition).sqrMagnitude > 1)
                {
                    entry.flightMoved = true;
                    FlightsMoved++;
                }
                return true;
            }

            float GroundAt(Vector3 trial, float water)
            {
                var cell = new Vector2Int(Mathf.FloorToInt(trial.x / GroundCellSize),
                    Mathf.FloorToInt(trial.z / GroundCellSize));
                if (rubbleGround.TryGetValue(cell, out float height)) return height;
                if (groundQueries >= GroundQueriesPerStep)
                {
                    groundFallbacks++;
                    return float.NaN;
                }

                groundQueries++;
                allGroundQueries++;
                const float extra = 8;
                float top = Mathf.Max(world.TopHeight, trial.y) + extra;
                var sample = new Vector3((cell.x + .5f) * GroundCellSize, top, (cell.y + .5f) * GroundCellSize);
                height = physics.Raycast(sample, Vector3.down, out var hit, top - water + .06f, 1,
                    QueryTriggerInteraction.Ignore) && !hit.rigidbody && hit.normal.y > .4f && hit.point.y > water + .025f
                    ? hit.point.y : float.NegativeInfinity;
                rubbleGround.Add(cell, height);
                return height;
            }
        }

        public string WalledBudgetRubbleEvidence() => walledActivation?.BudgetRubbleEvidence() ?? "off";
        public bool WalledBudgetRubbleWitnessed => walledActivation != null && walledActivation.BudgetRubbleWitnessed;
    }
}
