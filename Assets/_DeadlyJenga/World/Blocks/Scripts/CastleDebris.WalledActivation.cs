using System.Collections.Generic;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleDebris
    {
        internal sealed class ActivationEntry
        {
            public Block block;
            public int index;
            public GameObject bodyObject;
            public Vector2Int cell;
            public Vector3 stagedPosition;
            public Quaternion stagedRotation;
            public SupportSample support;
            public Vector3 supportPosition;
            public Quaternion supportRotation;
            public Vector3 requestedVelocity;
            public bool staged, queued, airborne, flightMoved, flightExtended;
            public float flightBegan;
            public Collider rubbleSand;
            public float rubbleGround, rubbleGroundedAt, rubbleSinkAt, rubbleGroundWaitAt, rubbleNextClearance;
            public bool rubbleEverUsed, rubbleLateNative, rubbleCohortPaired;
            public Collider rubbleLastBlocker;
            public Pose rubbleClearPose;
            public float rubbleClearAt;
            public WalledFarColliderOverride farColliderOverride;
            public Vector3 flightVelocity, flightSpin;
            public float queuedAt;
        }

        internal sealed class SupportSample
        {
            public Transform transform;
            public ActivationEntry block;
            public int frame;
            public bool active;
            public Vector3 position;
            public Quaternion rotation;
        }

        // Only the first release of an untouched distant support is budgeted.
        sealed partial class WalledActivation
        {
            const float CellSize = 6;
            const int NearCells = 2, HandCells = 3;
            const int StagePerStep = 96, ReleasePerStep = 14, BackgroundAwakeLimit = 384;
            const float MaxQueuedVelocity = 12;
            const int SupportLayers = (1 << Layers.Block) | 1;
            static readonly ProfilerMarker StepMarker = new("DJ.Walled.Activation");

            readonly List<ActivationEntry> entries = new();
            readonly List<ActivationEntry> promotions = new();
            readonly Dictionary<Vector2Int, List<ActivationEntry>> stagedByCell = new();
            readonly Dictionary<Transform, SupportSample> supports = new();
            readonly Queue<ActivationEntry> pending = new();
            HashSet<Vector2Int> foreground = new();
            HashSet<Vector2Int> previousForeground = new();
            readonly Dictionary<GameObject, bool> hazardSources = new();
            readonly CastleDebris owner;
            readonly IWorldQuery world;
            readonly PhysicsScene physics;
            int cursor, supportFrame;
            bool stopped;

            public int Staged { get; private set; }
            public int Pending { get; private set; }
            public int BackgroundAwake { get; private set; }
            public bool BackgroundSampled { get; private set; }
            public int DeferredReleases { get; private set; }
            public int ImmediateReleases { get; private set; }
            public int GuardSweepReleases { get; private set; }
            public int GuardPushReleases { get; private set; }
            public int DirectPushReleases { get; private set; }
            public int UnknownHazardReleases { get; private set; }
            public int TransportPushReleases { get; private set; }
            public int FailOpenBodies { get; private set; }
            public int CancellationBodies { get; private set; }
            public int PeakStaged { get; private set; }
            public int PeakBackgroundAwake { get; private set; }
            public float MaxQueueSeconds { get; private set; }
            public float OldestQueueSeconds
            {
                get
                {
                    float now = Time.fixedTime;
                    foreach (var entry in pending)
                        if (entry.queued) return Mathf.Max(0, now - entry.queuedAt);
                    return 0;
                }
            }
            public string StopReason { get; private set; }

            public WalledActivation(CastleDebris owner, IWorldQuery world, bool farMotion, bool solidFarShape, bool boundedFarFlight, bool budgetRubble, bool budgetCohorts, bool budgetFarContacts)
            {
                this.owner = owner;
                this.farMotion = farMotion;
                this.solidFarShape = solidFarShape;
                this.boundedFarFlight = boundedFarFlight;
                this.budgetRubble = budgetRubble;
                this.budgetCohorts = budgetCohorts;
                this.budgetFarContacts = budgetFarContacts;
                this.world = world;
                physics = owner.gameObject.scene.GetPhysicsScene();
                foreach (var block in owner.blocks)
                {
                    if (block.shape is not BoxCollider || block.compound != null) continue;
                    var entry = new ActivationEntry
                    {
                        block = block, bodyObject = block.body.gameObject, index = entries.Count
                    };
                    block.activation = entry;
                    entries.Add(entry);
                }
            }

            static Vector2Int Cell(Vector3 point) =>
                new(Mathf.FloorToInt(point.x / CellSize), Mathf.FloorToInt(point.z / CellSize));

            void Guard(Vector3 position, int radius)
            {
                var cell = Cell(position);
                for (int x = cell.x - radius; x <= cell.x + radius; x++)
                    for (int z = cell.y - radius; z <= cell.y + radius; z++)
                        foreground.Add(new Vector2Int(x, z));
            }

            bool UpdateForeground()
            {
                (foreground, previousForeground) = (previousForeground, foreground);
                foreground.Clear();
                var session = Services.Session;
                if (session == null || !session.ActiveCamera) return false;
                // A multiplayer transport can exist before its first actor pose or visible roster entry.
                if (session.Multiplayer != null) return false;
                Guard(session.ActiveCamera.transform.position, NearCells);
                foreach (var mover in Tracked.Movers)
                    if (mover is Component actor && actor && actor.gameObject.activeInHierarchy)
                        Guard(actor.transform.position, NearCells);
                foreach (var hand in Tracked.Flyers)
                {
                    if (!hand.Interactive) continue;
                    if (!hand.Anchor) return false;
                    Vector3 position = hand.Anchor.position;
                    Guard(position, HandCells);
                    Guard(position + hand.Velocity * .15f, HandCells);
                }
                return true;
            }

            bool IsForeground(Vector3 position) => foreground.Contains(Cell(position));

            static bool KnownKind(string kind) => kind is "Tornado" or "Earthquake" or "Tsunami";

            bool HasOtherHazard()
            {
                foreach (var hazard in DisasterStates.Active)
                    if (hazard is IHazard { Active: true } && !KnownKind(hazard.Capture()?.kind))
                        return true;
                return false;
            }

            bool SupportedHazardSource(GameObject source)
            {
                if (!source) return false;
                if (hazardSources.TryGetValue(source, out bool result)) return result;
                result = source.GetComponent<IWaveState>() != null ||
                    source.GetComponent<IDisasterState>() is { } state && KnownKind(state.Capture()?.kind);
                if (hazardSources.Count >= 12) hazardSources.Clear();
                hazardSources.Add(source, result);
                return result;
            }

            public bool TryPush(Block block, Vector3 velocity, GameObject source)
            {
                var entry = block?.activation;
                if (stopped || entry == null || !entry.staged && !entry.airborne) return false;
                bool hasTransport = Services.Session?.Multiplayer != null;
                if (entry.airborne)
                {
                    bool supported = SupportedHazardSource(source);
                    if (supported && !hasTransport && !IsForeground(block.body.position))
                    {
                        entry.flightVelocity = Vector3.ClampMagnitude(entry.flightVelocity + velocity, MaxQueuedVelocity);
                        block.velocity = entry.flightVelocity;
                        if (boundedFarFlight) GameEvents.RaisePushed(block.body.gameObject, velocity);
                        return true;
                    }
                    FarPushHandoffs++;
                    RecordImmediatePush(source, supported, hasTransport);
                    if (budgetRubble && !TryRestoreBudgetRubble(entry, "direct", BudgetGuard(entry,
                            block.body.position, entry.flightVelocity, Time.fixedDeltaTime)))
                        Stop("unsafe direct rubble handoff", keepKinematic: false, replayPressure: true);
                    else
                    {
                        RestoreFlight(entry, keepKinematic: false);
                        if (budgetRubble) Physics.SyncTransforms();
                    }
                    return false;
                }
                bool supportedHazard = SupportedHazardSource(source);
                if (!supportedHazard || foreground.Contains(entry.cell) || hasTransport)
                {
                    Release(entry, keepKinematic: false, applyPressure: true);
                    RecordImmediatePush(source, supportedHazard, hasTransport);
                    return false;
                }

                entry.requestedVelocity = Vector3.ClampMagnitude(entry.requestedVelocity + velocity, MaxQueuedVelocity);
                Queue(entry);
                return true;
            }

            void RecordImmediatePush(GameObject source, bool supportedHazard, bool transport)
            {
                ImmediateReleases++;
                if (transport) TransportPushReleases++;
                else if (supportedHazard) GuardPushReleases++;
                else if (source && source.GetComponent<IHazard>() != null) UnknownHazardReleases++;
                else DirectPushReleases++;
            }

            void Queue(ActivationEntry entry)
            {
                if (!entry.staged || entry.queued) return;
                entry.queued = true;
                entry.queuedAt = Time.fixedTime;
                pending.Enqueue(entry);
                Pending++;
            }

            public void Step()
            {
                if (stopped) return;
                using var sample = StepMarker.Auto();
                if (budgetRubble && HasInteractiveRubbleFlyer())
                {
                    Stop("interactive flyer active", keepKinematic: false, replayPressure: true);
                    return;
                }
                if (!UpdateForeground())
                {
                    // There may be a startup frame before the camera exists. Do not stage anything until it does.
                    if (Services.Session?.Multiplayer != null)
                        Stop("network transport active", keepKinematic: false, replayPressure: true);
                    else if (Staged > 0)
                        Stop("actor coverage unavailable", keepKinematic: false, replayPressure: true);
                    return;
                }
                if (HasOtherHazard())
                {
                    Stop("unsupported active hazard", keepKinematic: false, replayPressure: true);
                    return;
                }

                PromoteForeground();
                supportFrame++;
                foreach (var entry in entries)
                {
                    if (!entry.staged) continue;
                    if (!entry.bodyObject || !entry.bodyObject.activeInHierarchy)
                        Release(entry, keepKinematic: false, applyPressure: false);
                    else if (SupportMoved(entry, useSample: true)) Queue(entry);
                }

                for (int n = 0; n < StagePerStep && cursor < entries.Count; n++, cursor++)
                    TryStage(entries[cursor]);

                AdvanceFarMotion();
                if (stopped) return;
                BackgroundSampled = Pending > 0 || budgetRubble && FlightsStarted > 0;
                if (!BackgroundSampled)
                {
                    pending.Clear();
                    return;
                }

                BackgroundAwake = 0;
                foreach (var entry in entries)
                {
                    if (entry.staged || !entry.bodyObject || !entry.bodyObject.activeInHierarchy) continue;
                    var body = entry.block.body;
                    if (body && !body.isKinematic && !body.IsSleeping() && !IsForeground(body.position))
                        BackgroundAwake++;
                }

                int admitted = 0;
                int awakeLimit = budgetRubble ? BudgetRubbleNativeLimit : BackgroundAwakeLimit;
                while (pending.Count > 0 && admitted < ReleasePerStep &&
                       BackgroundAwake + admitted < awakeLimit)
                {
                    var entry = pending.Dequeue();
                    if (!entry.staged) continue;
                    var body = entry.block.body;
                    if (!body || !body.gameObject.activeInHierarchy)
                    {
                        Release(entry, keepKinematic: false, applyPressure: false);
                        continue;
                    }
                    MaxQueueSeconds = Mathf.Max(MaxQueueSeconds, Time.fixedTime - entry.queuedAt);
                    Release(entry, keepKinematic: false, applyPressure: true, forceWake: true);
                    DeferredReleases++;
                    admitted++;
                }
                PeakBackgroundAwake = Mathf.Max(PeakBackgroundAwake, BackgroundAwake + admitted);
            }

            void PromoteForeground()
            {
                foreach (var cell in foreground)
                {
                    if (previousForeground.Contains(cell) || !stagedByCell.TryGetValue(cell, out var candidates))
                        continue;
                    foreach (var entry in candidates)
                        if (entry.staged) promotions.Add(entry);
                }
                if (promotions.Count == 0) return;
                // Preserve the original list order for simultaneously entering multiple cells.
                promotions.Sort((a, b) => a.index.CompareTo(b.index));
                foreach (var entry in promotions)
                {
                    bool active = entry.bodyObject && entry.bodyObject.activeInHierarchy;
                    Release(entry, keepKinematic: false, applyPressure: active);
                    if (!active) continue;
                    ImmediateReleases++;
                    GuardSweepReleases++;
                }
                promotions.Clear();
            }

            void TryStage(ActivationEntry entry)
            {
                var block = entry.block;
                var body = block.body;
                if (!body || !block.shape || !block.shape.enabled || !body.gameObject.activeInHierarchy ||
                    body.isKinematic || !body.IsSleeping() || block.sinking || block.visual ||
                    IsForeground(body.position) || (body.position - block.origin).sqrMagnitude > .0025f ||
                    Quaternion.Angle(body.rotation, block.rotation) > 2) return;

                if (budgetRubble && TouchesForeground(ExpandBudgetGuard(
                    BudgetGuard(entry, body.position, Vector3.zero, Time.fixedDeltaTime), BudgetAdmissionMargin)))
                {
                    budgetNativeNearAtStart++;
                    return;
                }
                var bounds = block.shape.bounds;
                if (bounds.min.y <= world.WaterHeight(bounds.center) + .2f) return;

                // A piece without a reliable real support remains fully native.
                Vector3 from = new(bounds.center.x, bounds.min.y + .08f, bounds.center.z);
                if (!physics.Raycast(from, Vector3.down, out var hit, .24f, SupportLayers,
                        QueryTriggerInteraction.Ignore) || hit.rigidbody == body || hit.normal.y < .5f)
                    return;
                if (hit.rigidbody && !hit.rigidbody.TryGetComponent<CastleBlock>(out _)) return;

                var support = hit.collider.transform;
                if (!supports.TryGetValue(support, out var sample))
                {
                    ActivationEntry supportBlock = null;
                    if (hit.rigidbody && support == hit.rigidbody.transform &&
                        owner.lookup.TryGetValue(hit.rigidbody, out var carrier))
                        supportBlock = carrier.activation;
                    sample = new SupportSample { transform = support, block = supportBlock };
                    supports.Add(support, sample);
                }
                entry.support = sample;
                entry.supportPosition = support.position;
                entry.supportRotation = support.rotation;
                entry.stagedPosition = body.transform.position;
                entry.stagedRotation = body.transform.rotation;
                entry.cell = Cell(body.position);
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
                entry.staged = true;
                if (!stagedByCell.TryGetValue(entry.cell, out var cell))
                {
                    cell = new List<ActivationEntry>();
                    stagedByCell.Add(entry.cell, cell);
                }
                cell.Add(entry);
                Staged++;
                PeakStaged = Mathf.Max(PeakStaged, Staged);
            }

            bool SupportMoved(ActivationEntry entry, bool useSample = false)
            {
                var sample = entry.support;
                if (!useSample || sample.frame != supportFrame)
                {
                    // A staged crate cannot move without first leaving this representation.
                    if (sample.block is { staged: true } held)
                    {
                        sample.active = held.bodyObject && held.bodyObject.activeInHierarchy;
                        sample.position = held.stagedPosition;
                        sample.rotation = held.stagedRotation;
                    }
                    else
                    {
                        var support = sample.transform;
                        sample.active = support && support.gameObject.activeInHierarchy;
                        if (sample.active) support.GetPositionAndRotation(out sample.position, out sample.rotation);
                    }
                    sample.frame = supportFrame;
                }
                return !sample.active || (sample.position - entry.supportPosition).sqrMagnitude > .0025f ||
                    Quaternion.Angle(sample.rotation, entry.supportRotation) > 2;
            }

            void Release(ActivationEntry entry, bool keepKinematic, bool applyPressure, bool forceWake = false)
            {
                if (!entry.staged) return;
                var block = entry.block;
                var body = block.body;
                if (entry.queued) Pending--;
                entry.staged = entry.queued = false;
                Staged--;
                var velocity = entry.requestedVelocity;
                entry.requestedVelocity = Vector3.zero;
                if (!body) return;

                body.isKinematic = keepKinematic;
                body.collisionDetectionMode = keepKinematic ? CollisionDetectionMode.Discrete : block.detection;
                if (keepKinematic || !body.gameObject.activeInHierarchy) return;
                if (applyPressure && velocity.sqrMagnitude > .000001f)
                {
                    body.AddForce(velocity, ForceMode.VelocityChange);
                    GameEvents.RaisePushed(body.gameObject, velocity);
                }
                else if (forceWake || SupportMoved(entry)) body.WakeUp();
                else body.Sleep();
            }

            public void Stop(string reason, bool keepKinematic, bool replayPressure = false)
            {
                if (stopped) return;
                stopped = true;
                StopReason = reason;
                if (replayPressure) FailOpenBodies = Staged + flights.Count;
                else CancellationBodies = Staged + flights.Count;
                foreach (var entry in flights)
                    RestoreFlight(entry, keepKinematic);
                flights.Clear();
                foreach (var entry in entries)
                    Release(entry, keepKinematic, applyPressure: replayPressure);
                pending.Clear();
                stagedByCell.Clear();
                supports.Clear();
                hazardSources.Clear();
                if (budgetRubble) Physics.SyncTransforms();
            }
        }

        WalledActivation walledActivation;
        internal bool EnableWalledActivation(IWorldQuery world, bool farMotion, bool solidFarShape, bool boundedFarFlight,
            bool budgetRubble = false, bool budgetCohorts = false, bool budgetFarContacts = false)
        {
            if (!Authoritative || groups || world == null || Services.Session?.Multiplayer != null) return false;
            walledActivation ??= new WalledActivation(this, world, farMotion, solidFarShape, boundedFarFlight, budgetRubble,
                budgetCohorts && budgetRubble && farMotion && solidFarShape,
                budgetFarContacts && budgetCohorts && budgetRubble && farMotion && solidFarShape);
            return true;
        }

        internal bool TryStageWalledPush(Block block, Vector3 force, GameObject source) =>
            walledActivation != null && Authoritative && walledActivation.TryPush(block, force, source);

        internal void PrepareWalledActivationRewind() =>
            walledActivation?.Stop("rewind playback", keepKinematic: false);

        public bool IsWalledActivationStaged(Rigidbody body) => walledActivation != null && body &&
            lookup.TryGetValue(body, out var entry) && entry.activation is { staged: true };

        public bool HasWalledActivation => walledActivation != null;
        public bool WalledActivationWitnessed => walledActivation is
            { PeakStaged: > 0, DeferredReleases: > 0, StopReason: null };

        public string WalledActivationEvidence()
        {
            var budget = walledActivation;
            return budget == null ? "off" :
                $"staged={budget.Staged} peak={budget.PeakStaged} pending={budget.Pending} " +
                $"awakeBackground={(budget.BackgroundSampled ? budget.BackgroundAwake.ToString() : "unsampled")} " +
                $"peakSampledBackgroundAwake={budget.PeakBackgroundAwake} " +
                $"deferredReleases={budget.DeferredReleases} oldestPendingSeconds={budget.OldestQueueSeconds:F2} " +
                $"immediateReleases={budget.ImmediateReleases} guardSweep={budget.GuardSweepReleases} " +
                $"guardPush={budget.GuardPushReleases} directPush={budget.DirectPushReleases} " +
                $"unknownHazardPush={budget.UnknownHazardReleases} transportPush={budget.TransportPushReleases} " +
                $"failOpenBodies={budget.FailOpenBodies} cancellationBodies={budget.CancellationBodies} " +
                $"maxQueueSeconds={budget.MaxQueueSeconds:F2} " +
                $"stop={budget.StopReason ?? "none"} {budget.FlightEvidence()}";
        }
    }
}
