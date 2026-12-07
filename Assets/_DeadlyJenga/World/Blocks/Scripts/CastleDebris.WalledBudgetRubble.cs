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
            const float BudgetAdmissionMargin = 6.1f, BudgetHandoffWatch = 2.1f;
            const float BudgetPenetrationLimit = .055f, BudgetRecoveryMaxDistance = .22f;
            const float BudgetMaxCertificateAge = .30f;
            static readonly ProfilerMarker BudgetRubbleMarker = new("DJ.Walled.BudgetRubble");
            readonly Dictionary<Vector2Int, float> rubbleGround = new();
            readonly Collider[] handoffHits = new Collider[48];
            readonly RaycastHit[] handoffSweep = new RaycastHit[24];
            readonly Collider[] wideHandoffHits = new Collider[192];
            readonly RaycastHit[] wideHandoffSweep = new RaycastHit[192];
            readonly bool budgetRubble;
            int budgetStep, groundQueries, groundWarmCursor, allGroundQueries, groundFallbacks, unsafeHandoffs;
            int sandEntries, sandRetired, waterRetired, dryRetired, nearReturns;
            int budgetNativeNearAtStart, budgetAdmissionGuard, budgetAdmissionOverlap, budgetCertified;
            int budgetImmediateSupport, budgetReturnedByNudge, budgetReturnedByCertificate;
            int budgetKnownSandOverlaps, budgetKnownSandSweepHits, budgetWideFrontierProbes, budgetNativeSandTransfers;
            string budgetFirstAdmissionOverlap = "", budgetFirstHandoff = "", budgetFirstFrontierProbe = "";

            readonly struct BudgetSupportProbe
            {
                public readonly string reason;
                public readonly Collider blocker, sand;
                public readonly float distance;
                public readonly int hitCount;
                public BudgetSupportProbe(string reason, Collider blocker, Collider sand, float distance, int hitCount)
                {
                    this.reason = reason;
                    this.blocker = blocker;
                    this.sand = sand;
                    this.distance = distance;
                    this.hitCount = hitCount;
                }
                public bool Hit => reason != null;
                public string Describe() => Hit ?
                    $"{reason} triggerId={ColliderId(blocker)} distance={distance:F3}m contacts={hitCount} " +
                    $"probeSandId={ColliderId(sand)}" : "none";
            }

            static int ColliderId(Collider collider) => collider ? collider.GetInstanceID() : 0;

            readonly struct BudgetOverlap
            {
                public readonly Collider blocker;
                public readonly Vector3 separation;
                public readonly float depth;
                public readonly bool full;
                public readonly int count, verifiedPeers;
                public BudgetOverlap(Collider blocker, Vector3 separation, float depth, bool full,
                    int count, int verifiedPeers)
                {
                    this.blocker = blocker;
                    this.separation = separation;
                    this.depth = depth;
                    this.full = full;
                    this.count = count;
                    this.verifiedPeers = verifiedPeers;
                }
                public bool Clear => !full && depth <= BudgetPenetrationLimit;
            }

            public string BudgetRubbleEvidence() => budgetRubble ?
                $"nativeBudget={BudgetRubbleNativeLimit} groundCells={rubbleGround.Count} groundQueries={allGroundQueries} " +
                $"groundFallbacks={groundFallbacks} sandEntries={sandEntries} sandRetired={sandRetired} " +
                $"waterRetired={waterRetired} dryRest={dryRetired} guardReturns={nearReturns} unsafeHandoffs={unsafeHandoffs} " +
                $"nativeStartBand={budgetNativeNearAtStart} admissionGuard={budgetAdmissionGuard} " +
                $"admissionOverlap={budgetAdmissionOverlap} certified={budgetCertified} earlySupport={budgetImmediateSupport} " +
                $"nudged={budgetReturnedByNudge} recoveredPose={budgetReturnedByCertificate} " +
                $"knownSandOverlaps={budgetKnownSandOverlaps} knownSandSweepHits={budgetKnownSandSweepHits} " +
                $"wideFrontierProbes={budgetWideFrontierProbes} nativeSandTransfers={budgetNativeSandTransfers} " +
                $"firstAdmission=[{budgetFirstAdmissionOverlap}] firstHandoff=[{budgetFirstHandoff}] " +
                $"firstFrontier=[{budgetFirstFrontierProbe}] {BudgetCohortEvidence()} {BudgetFarContactEvidence()}" :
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
                bool blockerNowFar = budgetCohorts && (budgetFarContacts
                    ? IsVerifiedFarFilteredPeer(entry.rubbleLastBlocker, dt) : IsBudgetCohortPeer(entry.rubbleLastBlocker, dt));
                if (Time.fixedTime < entry.rubbleNextClearance && !blockerNowFar) return false;
                var guard = BudgetGuard(entry, body.position, velocity, dt);
                if (TouchesForeground(ExpandBudgetGuard(guard, BudgetAdmissionMargin)))
                {
                    budgetAdmissionGuard++;
                    return false;
                }
                var pose = new Pose(body.position, body.rotation);
                var overlap = CheckBudgetPose(entry, pose);
                if (!overlap.Clear)
                {
                    if (budgetFarContacts ? TryBudgetAllPeerAdoption(entry, pose, guard, dt) :
                        budgetCohorts && TryBudgetPeerAdoption(entry, pose, overlap, dt)) return true;
                    if (budgetCohorts) RecordBudgetQueueBlocker(entry, overlap);
                    if (budgetFirstAdmissionOverlap.Length == 0)
                        budgetFirstAdmissionOverlap = DescribeBudgetContact(entry, "admission", guard, overlap);
                    entry.rubbleNextClearance = Time.fixedTime + .12f;
                    budgetAdmissionOverlap++;
                    return false;
                }
                entry.rubbleLastBlocker = null;
                CertifyBudgetPose(entry, pose);
                return true;
            }

            static Bounds ExpandBudgetGuard(Bounds bounds, float horizontalMargin)
            {
                bounds.Expand(new Vector3(2 * horizontalMargin, 0, 2 * horizontalMargin));
                return bounds;
            }

            Bounds BudgetGuard(ActivationEntry entry, Vector3 point, Vector3 speed, float dt, Vector3? angularVelocity = null)
            {
                float lead = BudgetGuardLead + dt;
                var block = entry.block;
                var current = block.body.rotation;
                var spin = angularVelocity ?? entry.flightSpin;
                float angularSpeed = spin.magnitude;
                var future = angularSpeed > .001f
                    ? Quaternion.AngleAxis(angularSpeed * Mathf.Rad2Deg * lead, spin / angularSpeed) * current
                    : current;
                float arc = block.halfSize.magnitude * Mathf.Min(1, angularSpeed * lead * .5f);
                var extent = Vector3.Max(Extents(current, block.halfSize), Extents(future, block.halfSize));
                extent += Vector3.one * (.025f + arc);
                var path = new Bounds(point + current * block.shapeCenter, extent * 2);
                var ahead = new Bounds(point + future * block.shapeCenter + speed * lead +
                    Physics.gravity * (.5f * lead * lead), extent * 2);
                path.Encapsulate(ahead);
                return path;
            }


            BudgetOverlap CheckBudgetPose(ActivationEntry entry, Pose pose, Collider retirementSand = null,
                Collider[] queryBuffer = null, bool supportOnly = false, Collider filteredPeer = null,
                float peerProbeDt = 0, bool ignoreLooseDuringSink = false)
            {
                var hits = queryBuffer ?? handoffHits;
                var block = entry.block;
                var center = pose.position + pose.rotation * block.shapeCenter;
                int count = physics.OverlapBox(center, block.halfSize + Vector3.one * .02f, hits,
                    pose.rotation, FlightSolids, QueryTriggerInteraction.Ignore);
                Collider offender = null;
                Vector3 correction = default;
                float maximum = 0;
                int verifiedPeers = 0;
                for (int i = 0; i < count; i++)
                {
                    var other = hits[i];
                    hits[i] = null;
                    if (!other || other.attachedRigidbody == block.body || filteredPeer && other == filteredPeer) continue;
                    if (retirementSand && other == retirementSand)
                    {
                        budgetKnownSandOverlaps++;
                        continue;
                    }
                    if (supportOnly && !IsBudgetNativeSupport(other, block.body)) continue;
                    if (!Physics.ComputePenetration(block.shape, pose.position, pose.rotation, other,
                            other.transform.position, other.transform.rotation, out var separation, out float depth))
                        continue;
                    if (peerProbeDt > 0 && depth > NativeSeparationLimit && IsVerifiedFarFilteredPeer(other, peerProbeDt))
                    {
                        verifiedPeers++;
                        continue;
                    }
                    if (ignoreLooseDuringSink && depth > BudgetPenetrationLimit &&
                        IsFarLooseDuringRetirement(entry, other))
                    {
                        budgetLooseSinkOverlaps++;
                        continue;
                    }
                    if (depth <= maximum) continue;
                    offender = other;
                    maximum = depth;
                    correction = separation * (depth + .025f);
                }
                return new BudgetOverlap(offender, correction, maximum, count == hits.Length, count, verifiedPeers);
            }

            void CertifyBudgetPose(ActivationEntry entry, Pose pose)
            {
                entry.rubbleClearPose = pose;
                entry.rubbleClearAt = Time.fixedTime;
                budgetCertified++;
            }

            string DescribeBudgetContact(ActivationEntry entry, string cause, Bounds reach, BudgetOverlap overlap)
            {
                var low = Cell(reach.min);
                var high = Cell(reach.max);
                var touched = "none";
                for (int x = low.x; x <= high.x && touched == "none"; x++)
                    for (int z = low.y; z <= high.y && touched == "none"; z++)
                    {
                        var cell = new Vector2Int(x, z);
                        if (foreground.Contains(cell)) touched = $"{cell.x}/{cell.y}:prev={previousForeground.Contains(cell)}";
                    }
                var body = entry.block.body;
                var actorCamera = Services.Session?.ActiveCamera;
                var blocker = overlap.blocker;
                string obstacle = blocker
                    ? $"{blocker.name}/{blocker.GetType().Name}/layer{blocker.gameObject.layer}/" +
                      $"at{blocker.bounds.center:F2}/size{blocker.bounds.size:F2}"
                    : "none";
                return $"{cause} index={entry.index} name={entry.bodyObject.name} at={body.position:F2} " +
                    $"half={entry.block.halfSize:F2} velocity={entry.flightVelocity:F2} forecast={reach.min:F2}->{reach.max:F2} " +
                    $"guardCell={touched} camera={(actorCamera ? actorCamera.transform.position.ToString("F2") : "none")} " +
                    $"blocker={obstacle} blockerId={ColliderId(blocker)} depth={overlap.depth:F4}m " +
                    $"separation={overlap.separation:F3} full={overlap.full} contacts={overlap.count} " +
                    $"sinkSurface={(entry.rubbleSand ? entry.rubbleSand.name : "none")} " +
                    $"sinkSurfaceId={ColliderId(entry.rubbleSand)} sameExactCollider={blocker && blocker == entry.rubbleSand} " +
                    $"certificate={entry.rubbleClearPose.position:F2}/age{Time.fixedTime - entry.rubbleClearAt:F2}s";
            }

            bool TryRestoreBudgetRubble(ActivationEntry entry, string cause, Bounds reach,
                BudgetSupportProbe frontier = default)
            {
                var block = entry.block;
                if (!block.body || !block.shape || !entry.bodyObject || !entry.bodyObject.activeInHierarchy)
                    return true;
                Physics.SyncTransforms();
                var body = block.body;
                var current = new Pose(body.position, body.rotation);
                var sand = frontier.Hit && ActiveBudgetSand(entry) == frontier.sand ? frontier.sand : null;
                var overlap = CheckBudgetPose(entry, current, sand);
                if (frontier.Hit && overlap.full)
                {
                    budgetWideFrontierProbes++;
                    overlap = CheckBudgetPose(entry, current, sand, wideHandoffHits);
                }
                if (overlap.Clear) return true;

                var certificate = entry.rubbleClearPose;
                string witness = DescribeBudgetContact(entry, cause, reach, overlap) + " trigger=[" + frontier.Describe() + "]";
                if (sand)
                {
                    // A replacement pose would change the physical trajectory of a native sinking body.
                    budgetFirstHandoff = witness + " resolution=fail-open";
                    unsafeHandoffs++;
                    return false;
                }
                if (!overlap.full && overlap.separation.sqrMagnitude <= BudgetRecoveryMaxDistance * BudgetRecoveryMaxDistance)
                {
                    var nudge = new Pose(current.position + overlap.separation, current.rotation);
                    if (CanResolveBudgetPose(entry, current, nudge))
                    {
                        CommitBudgetPose(body, nudge);
                        budgetReturnedByNudge++;
                        if (budgetFirstHandoff.Length == 0) budgetFirstHandoff = witness + " resolution=nudge";
                        return true;
                    }
                }
                if (Time.fixedTime - entry.rubbleClearAt <= BudgetMaxCertificateAge &&
                    Quaternion.Angle(current.rotation, certificate.rotation) <= 12 &&
                    CanResolveBudgetPose(entry, current, certificate))
                {
                    CommitBudgetPose(body, certificate);
                    budgetReturnedByCertificate++;
                    if (budgetFirstHandoff.Length == 0) budgetFirstHandoff = witness + " resolution=certificate";
                    return true;
                }
                budgetFirstHandoff = witness + " resolution=fail-open";
                unsafeHandoffs++;
                return false;
            }

            bool CanResolveBudgetPose(ActivationEntry entry, Pose current, Pose alternative)
            {
                if ((alternative.position - current.position).sqrMagnitude >
                    BudgetRecoveryMaxDistance * BudgetRecoveryMaxDistance) return false;
                var camera = Services.Session?.ActiveCamera;
                // A corrective movement is only allowed out of immediate player reach.
                float guard = entry.block.halfSize.magnitude + 2f;
                if (camera && (camera.transform.position - current.position).sqrMagnitude < guard * guard)
                    return false;
                foreach (var mover in Tracked.Movers)
                    if (mover is Component actor && actor &&
                        (actor.transform.position - current.position).sqrMagnitude < guard * guard)
                        return false;
                return CheckBudgetPose(entry, alternative).Clear;
            }

            static void CommitBudgetPose(Rigidbody body, Pose pose)
            {
                body.transform.SetPositionAndRotation(pose.position, pose.rotation);
                body.position = pose.position;
                body.rotation = pose.rotation;
            }

            static Collider ActiveBudgetSand(ActivationEntry entry)
            {
                var sand = entry.rubbleSand;
                return sand && sand.enabled && sand.gameObject.activeInHierarchy && !sand.attachedRigidbody &&
                    float.IsFinite(entry.rubbleSinkAt) ? sand : null;
            }

            BudgetSupportProbe ApproachingBudgetSupport(ActivationEntry entry, Bounds guard, float dt)
            {
                if (!TouchesForeground(ExpandBudgetGuard(guard, BudgetHandoffWatch))) return default;
                var block = entry.block;
                var body = block.body;
                var pose = new Pose(body.position, body.rotation);

                var sand = ActiveBudgetSand(entry);
                bool ignoreLoose = budgetFarContacts && sand && BeyondBudgetActorHorizon(guard);
                if (budgetFarContacts && sand && !ignoreLoose) budgetSinkHorizonVetoes++;
                var overlap = CheckBudgetPose(entry, pose, sand, supportOnly: ignoreLoose,
                    ignoreLooseDuringSink: ignoreLoose);
                if (overlap.full)
                {
                    budgetWideFrontierProbes++;
                    overlap = CheckBudgetPose(entry, pose, sand, wideHandoffHits, supportOnly: ignoreLoose,
                        ignoreLooseDuringSink: ignoreLoose);
                }
                if (overlap.full)
                    return new BudgetSupportProbe("overlap-full", overlap.blocker, sand, 0, overlap.count);
                if (!overlap.Clear)
                {
                    if (!IsBudgetNativeSupport(overlap.blocker, body))
                        overlap = CheckBudgetPose(entry, pose, sand, wideHandoffHits, supportOnly: true,
                            ignoreLooseDuringSink: ignoreLoose);
                    if (overlap.full || !overlap.Clear)
                        return new BudgetSupportProbe(overlap.full ? "overlap-full" : "native-overlap",
                            overlap.blocker, sand, 0, overlap.count);
                    return default;
                }
                if (!sand) CertifyBudgetPose(entry, pose);
                var travel = entry.flightVelocity * (dt * 2) + Physics.gravity * (dt * dt * 2);
                float distance = travel.magnitude;
                if (distance <= .001f) return default;
                var center = pose.position + pose.rotation * block.shapeCenter;
                int count = ReadBudgetSupportSweep(center, block.halfSize, travel / distance, pose.rotation, distance, handoffSweep);
                var hits = handoffSweep;
                if (count == hits.Length)
                {
                    for (int i = 0; i < count; i++) hits[i] = default;
                    budgetWideFrontierProbes++;
                    hits = wideHandoffSweep;
                    count = ReadBudgetSupportSweep(center, block.halfSize, travel / distance, pose.rotation, distance, hits);
                }
                Collider blocker = null;
                float closest = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    hits[i] = default;
                    if (sand && hit.collider == sand) budgetKnownSandSweepHits++;
                    else if (hit.distance < closest && IsBudgetNativeSupport(hit.collider, body))
                    {
                        if (ignoreLoose && IsFarLooseDuringRetirement(entry, hit.collider))
                        {
                            budgetLooseSinkSweepHits++;
                            continue;
                        }
                        blocker = hit.collider;
                        closest = hit.distance;
                    }
                }
                if (count == hits.Length)
                    return new BudgetSupportProbe("sweep-full", blocker, sand, closest, count);
                return blocker ? new BudgetSupportProbe("native-sweep", blocker, sand, closest, count) : default;
            }

            int ReadBudgetSupportSweep(Vector3 center, Vector3 half, Vector3 direction, Quaternion rotation,
                float distance, RaycastHit[] hits) =>
                physics.BoxCast(center, half, direction, hits, rotation, distance, FlightSolids, QueryTriggerInteraction.Ignore);

            void AdoptNativeBudgetSand(ActivationEntry entry, Collider sand)
            {
                var block = entry.block;
                entry.rubbleSand = null;
                RestoreFlight(entry, keepKinematic: false);
                block.sand = sand;
                block.ground = entry.rubbleGround;
                block.began = entry.rubbleSinkAt;
                block.sinking = true;
                owner.sinking.Add(block);
                EnableDynamicSand(block);
                budgetNativeSandTransfers++;
            }

            bool IsBudgetNativeSupport(Collider target, Rigidbody body)
            {
                if (!target || target.attachedRigidbody == body) return false;
                var carrier = target.attachedRigidbody;
                return !carrier || !owner.lookup.TryGetValue(carrier, out var neighbor) ||
                    neighbor.activation is not { airborne: true };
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
                    var reach = BudgetGuard(entry, body.position, entry.flightVelocity, dt);
                    bool actorGuard = TouchesForeground(reach);
                    var frontier = actorGuard ? default : ApproachingBudgetSupport(entry, reach, dt);
                    if (actorGuard || frontier.Hit)
                    {
                        if (frontier.Hit && budgetFirstFrontierProbe.Length == 0)
                            budgetFirstFrontierProbe = frontier.Describe();
                        if (!TryRestoreBudgetRubble(entry, frontier.Hit ? "frontier support" : "actor", reach, frontier))
                        {
                            Stop(frontier.Hit ? "unsafe frontier-support rubble handoff" : "unsafe actor rubble handoff",
                                keepKinematic: false, replayPressure: true);
                            return;
                        }
                        if (frontier.Hit && frontier.sand && ActiveBudgetSand(entry) == frontier.sand)
                            AdoptNativeBudgetSand(entry, frontier.sand);
                        else RestoreFlight(entry, keepKinematic: false);
                        flights.RemoveAt(i);
                        nearReturns++;
                        if (frontier.Hit) budgetImmediateSupport++;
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

                if (budgetCohorts) AdoptDetachedBudgetBodies(now, dt);
                int started = budgetCohorts ? StartOldestBudgetFlights(now, dt) : 0;
                int attempts = Mathf.Min(BudgetRubbleScan, entries.Count);
                for (int n = 0; n < attempts && started < BudgetRubbleStarts; n++)
                {
                    var entry = entries[flightCursor++];
                    if (flightCursor == entries.Count) flightCursor = 0;
                    if (!entry.staged || !entry.queued || budgetCohorts && budgetOldestIds.Contains(entry.index)) continue;
                    if (LaunchBudgetQueued(entry, now, dt)) started++;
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
                    if (entry.rubbleLateNative) budgetLateMoved++;
                }
                return true;
            }

            bool LaunchBudgetQueued(ActivationEntry entry, float now, float dt)
            {
                float age = now - entry.queuedAt;
                if (!TryStartFlight(entry, now, dt)) return false;
                entry.rubbleGroundedAt = entry.rubbleSinkAt = entry.rubbleGroundWaitAt = float.NaN;
                entry.rubbleEverUsed = true;
                if (budgetCohorts) RecordBudgetLaunchAge(age);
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
        public bool WalledBudgetCohortWitnessed => walledActivation != null && walledActivation.BudgetCohortWitnessed;
        public bool WalledBudgetFarContactsWitnessed =>
            walledActivation != null && walledActivation.BudgetFarContactsWitnessed;
    }
}
