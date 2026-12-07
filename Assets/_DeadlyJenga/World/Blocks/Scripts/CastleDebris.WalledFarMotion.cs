using System.Collections.Generic;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleDebris
    {
        public readonly struct WalledFarColliderOverride
        {
            readonly LayerMask excludeLayers;
            readonly int priority;

            public WalledFarColliderOverride(Collider collider)
            {
                excludeLayers = collider.excludeLayers;
                priority = collider.layerOverridePriority;
                collider.layerOverridePriority = int.MaxValue;
                collider.excludeLayers = ~0;
            }

            public void Restore(Collider collider)
            {
                collider.excludeLayers = excludeLayers;
                collider.layerOverridePriority = priority;
            }
        }

        sealed partial class WalledActivation
        {
            const int FlightLimit = 512, AttemptsPerStep = 72, StartsPerStep = 14;
            const float FlightDebtSeconds = .8f, FlightTimeLimit = 1.5f, GuardLeadSeconds = .18f;
            const float ClearFlightSafetyLimit = 4.5f;
            const int FlightSolids = ~((1 << Layers.Surface) | (1 << Layers.Survivor));
            static readonly ProfilerMarker FarMarker = new("DJ.Walled.FarMotion");
            readonly Collider[] flightHits = new Collider[48];
            readonly List<ActivationEntry> flights = new();
            readonly bool farMotion, solidFarShape, boundedFarFlight;
            enum FlightObstruction { None, ActorGuard, Shore, NativeContact, QueryFull }
            int flightCursor;

            public int FlightsStarted { get; private set; }
            public int FlightsMoved { get; private set; }
            public int FlightsRejected { get; private set; }
            public int FlightsRestored { get; private set; }
            public int FarBoundaryHandoffs { get; private set; }
            public int FarActorHandoffs { get; private set; }
            public int FarShoreHandoffs { get; private set; }
            public int FarNativeContactHandoffs { get; private set; }
            public int FarQueryFullHandoffs { get; private set; }
            public int FarExtendedFlights { get; private set; }
            public int FarNativeReturns { get; private set; }
            public int FarExpiryHandoffs { get; private set; }
            public int FarInactiveHandoffs { get; private set; }
            public int FarPushHandoffs { get; private set; }
            public int PeakFlights { get; private set; }
            public int PeakHandoffsPerStep { get; private set; }
            public float PeakQueueAge { get; private set; }

            public string FlightEvidence() => farMotion ?
                $"farCollider={(solidFarShape ? "solid-filtered" : "trigger")} " +
                $"farStarted={FlightsStarted} farMoved={FlightsMoved} farRejected={FlightsRejected} " +
                $"farRestored={FlightsRestored} farActive={flights.Count} peakFar={PeakFlights} " +
                $"peakHandoffs={PeakHandoffsPerStep} peakQueueAge={PeakQueueAge:F2} " +
                $"farBoundary={FarBoundaryHandoffs} farExpiry={FarExpiryHandoffs} " +
                $"farInactive={FarInactiveHandoffs} farPush={FarPushHandoffs} " +
                $"farActor={FarActorHandoffs} farShore={FarShoreHandoffs} farNativeContact={FarNativeContactHandoffs} " +
                $"farQueryFull={FarQueryFullHandoffs} farExtended={FarExtendedFlights} farNativeReturns={FarNativeReturns}" : "far=off";

            void AdvanceFarMotion()
            {
                if (!farMotion) return;
                if (budgetRubble)
                {
                    AdvanceBudgetRubble();
                    return;
                }
                using var sample = FarMarker.Auto();
                float dt = Time.fixedDeltaTime, now = Time.fixedTime;
                int handoffs = 0;
                for (int i = flights.Count - 1; i >= 0; i--)
                {
                    var entry = flights[i];
                    if (!entry.airborne)
                    {
                        flights.RemoveAt(i);
                        continue;
                    }
                    var body = entry.block.body;
                    bool inactive = !body || !entry.bodyObject || !entry.bodyObject.activeInHierarchy;
                    float age = now - entry.flightBegan;
                    bool expired = now >= entry.flightBegan + (boundedFarFlight ? ClearFlightSafetyLimit : FlightTimeLimit);
                    var position = default(Vector3);
                    var rotation = default(Quaternion);
                    var obstruction = inactive || expired ? FlightObstruction.None :
                        FlightStep(entry, entry.flightVelocity, dt, out position, out rotation);
                    if (inactive || expired || obstruction != FlightObstruction.None)
                    {
                        if (inactive) FarInactiveHandoffs++;
                        else if (expired) FarExpiryHandoffs++;
                        else
                        {
                            FarBoundaryHandoffs++;
                            switch (obstruction)
                            {
                                case FlightObstruction.ActorGuard: FarActorHandoffs++; break;
                                case FlightObstruction.Shore: FarShoreHandoffs++; break;
                                case FlightObstruction.NativeContact: FarNativeContactHandoffs++; break;
                                case FlightObstruction.QueryFull: FarQueryFullHandoffs++; break;
                            }
                        }
                        RestoreFlight(entry, keepKinematic: false);
                        flights.RemoveAt(i);
                        handoffs++;
                        continue;
                    }
                    if (boundedFarFlight && !entry.flightExtended && age >= FlightTimeLimit)
                    {
                        entry.flightExtended = true;
                        FarExtendedFlights++;
                    }
                    body.Move(position, rotation);
                    entry.flightVelocity += Physics.gravity * dt;
                    entry.block.velocity = entry.flightVelocity;
                    if (!entry.flightMoved && (position - entry.stagedPosition).sqrMagnitude > 1)
                    {
                        entry.flightMoved = true;
                        FlightsMoved++;
                    }
                }
                PeakHandoffsPerStep = Mathf.Max(PeakHandoffsPerStep, handoffs);

                int attempts = Mathf.Min(AttemptsPerStep, entries.Count);
                int started = 0;
                for (int n = 0; n < attempts && started < StartsPerStep && flights.Count < FlightLimit; n++)
                {
                    var entry = entries[flightCursor++];
                    if (flightCursor == entries.Count) flightCursor = 0;
                    if (!entry.staged || !entry.queued || now - entry.queuedAt < FlightDebtSeconds) continue;
                    if (TryStartFlight(entry, now, dt)) started++;
                }
                PeakFlights = Mathf.Max(PeakFlights, flights.Count);
                PeakQueueAge = Mathf.Max(PeakQueueAge, OldestQueueSeconds);
            }

            bool TryStartFlight(ActivationEntry entry, float now, float dt)
            {
                var block = entry.block;
                var body = block.body;
                if (!body || !entry.bodyObject.activeInHierarchy || !block.shape || !block.shape.enabled ||
                    block.trigger || IsForeground(body.position)) return false;

                var launch = entry.requestedVelocity;
                var spin = Vector3.Cross(Vector3.up, launch) * .16f;
                entry.flightSpin = Vector3.ClampMagnitude(spin, 1.8f);
                if (budgetRubble ? !CanStartBudgetRubble(entry, launch, dt) :
                    FlightStep(entry, launch, dt, out _, out _) != FlightObstruction.None)
                {
                    FlightsRejected++;
                    return false;
                }

                MaxQueueSeconds = Mathf.Max(MaxQueueSeconds, now - entry.queuedAt);
                entry.staged = entry.queued = false;
                Staged--;
                Pending--;
                entry.requestedVelocity = Vector3.zero;
                entry.airborne = true;
                entry.flightBegan = now;
                entry.flightVelocity = launch;
                block.velocity = launch;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                if (solidFarShape) entry.farColliderOverride = new WalledFarColliderOverride(block.shape);
                else block.shape.isTrigger = true;
                block.visual = true;
                if (entry.bodyObject && entry.bodyObject.TryGetComponent<CastleBlock>(out var castleBlock))
                    castleBlock.SetVisualDebris(true);
                flights.Add(entry);
                FlightsStarted++;
                if ((boundedFarFlight || budgetRubble) && launch.sqrMagnitude > .000001f)
                    GameEvents.RaisePushed(entry.bodyObject, launch);
                return true;
            }

            FlightObstruction FlightStep(ActivationEntry entry, Vector3 velocity, float dt,
                out Vector3 next, out Quaternion rotation)
            {
                var block = entry.block;
                Vector3 position = block.body.position;
                Quaternion current = block.body.rotation;
                Vector3 gravity = Physics.gravity;
                float angularSpeed = entry.flightSpin.magnitude;
                rotation = angularSpeed > .00001f
                    ? Quaternion.AngleAxis(angularSpeed * Mathf.Rad2Deg * dt, entry.flightSpin / angularSpeed) * current
                    : current;
                next = position + velocity * dt + gravity * (.5f * dt * dt);

                float guardDt = dt + GuardLeadSeconds;
                Vector3 projected = position + velocity * guardDt + gravity * (.5f * guardDt * guardDt);
                var half = Vector3.Max(Extents(current, block.halfSize), Extents(rotation, block.halfSize));
                half += Vector3.one * (.022f + angularSpeed * block.halfSize.magnitude * dt);
                Vector3 centre = position + current * block.shapeCenter;
                Vector3 targetCentre = next + rotation * block.shapeCenter;
                var transit = new Bounds(centre, half * 2);
                transit.Encapsulate(new Bounds(targetCentre, half * 2));
                float nearWater = Mathf.Max(world.WaterHeight(centre), world.WaterHeight(targetCentre));
                if (transit.min.y <= nearWater + .35f) return FlightObstruction.Shore;
                var guard = transit;
                var guardHalf = Vector3.one * (block.halfSize.magnitude + block.shapeCenter.magnitude);
                guard.Encapsulate(new Bounds(projected, guardHalf * 2));
                if (TouchesForeground(guard)) return FlightObstruction.ActorGuard;

                int count = physics.OverlapBox(transit.center, transit.extents, flightHits,
                    Quaternion.identity, FlightSolids, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int i = 0; i < count; i++)
                {
                    var hit = flightHits[i];
                    flightHits[i] = null;
                    if (!hit || hit.attachedRigidbody == block.body) continue;
                    // Two already queued and distant crates may cross in this diagnostic.
                    if (hit.attachedRigidbody &&
                        owner.lookup.TryGetValue(hit.attachedRigidbody, out var neighbor) &&
                        neighbor.activation is { } other &&
                        (solidFarShape && other.airborne && !IsForeground(other.block.body.position) ||
                         other.staged && other.queued && !foreground.Contains(other.cell) &&
                         Time.fixedTime - other.queuedAt >= FlightDebtSeconds))
                        continue;
                    blocked = true;
                }
                if (count == flightHits.Length) return FlightObstruction.QueryFull;
                return blocked ? FlightObstruction.NativeContact : FlightObstruction.None;
            }

            bool TouchesForeground(Bounds bounds)
            {
                var low = Cell(bounds.min);
                var high = Cell(bounds.max);
                for (int x = low.x; x <= high.x; x++)
                    for (int z = low.y; z <= high.y; z++)
                        if (foreground.Contains(new Vector2Int(x, z))) return true;
                return false;
            }

            void RestoreFlight(ActivationEntry entry, bool keepKinematic)
            {
                if (!entry.airborne) return;
                entry.airborne = false;
                if (entry.rubbleSand)
                {
                    if (entry.block.body) GameEvents.RaiseBlockLeftSand(entry.block.body);
                    entry.rubbleSand = null;
                }
                var block = entry.block;
                block.visual = false;
                var body = block.body;
                FlightsRestored++;
                if (!body) return;
                if (block.shape)
                {
                    if (solidFarShape) entry.farColliderOverride.Restore(block.shape);
                    else block.shape.isTrigger = block.trigger;
                }
                body.isKinematic = keepKinematic;
                body.collisionDetectionMode = keepKinematic ? CollisionDetectionMode.Discrete : block.detection;
                body.interpolation = keepKinematic ? RigidbodyInterpolation.None : block.interpolation;
                if (!keepKinematic && body.gameObject.activeInHierarchy)
                {
                    FarNativeReturns++;
                    body.linearVelocity = entry.flightVelocity;
                    body.angularVelocity = entry.flightSpin;
                }
                if (entry.bodyObject && entry.bodyObject.TryGetComponent<CastleBlock>(out var castleBlock))
                    castleBlock.SetVisualDebris(false);
            }
        }

        public bool TryGetWalledFlightMotion(Rigidbody body, out Vector3 velocity, out Vector3 spin)
        {
            if (walledActivation != null && body && lookup.TryGetValue(body, out var block) &&
                block.activation is { airborne: true } entry)
            {
                velocity = entry.flightVelocity;
                spin = entry.flightSpin;
                return true;
            }
            velocity = spin = Vector3.zero;
            return false;
        }

        public bool WalledBoundedFarFlightWitnessed => walledActivation is
            { FarExtendedFlights: > 0, FarExpiryHandoffs: 0, FarNativeReturns: < 1166, PeakHandoffsPerStep: <= 26 };

        public bool WalledFarMotionWitnessed => walledActivation is
            { FlightsStarted: > 0, FlightsMoved: > 0, PeakQueueAge: <= 2.25f, MaxQueueSeconds: <= 2.25f, StopReason: null };
    }
}
