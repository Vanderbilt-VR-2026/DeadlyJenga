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
            public Transform support;
            public Vector3 supportPosition;
            public Quaternion supportRotation;
            public Vector3 requestedVelocity;
            public bool staged, queued;
            public float queuedAt;
        }

        // Only the first release of an untouched distant support is budgeted.
        sealed class WalledActivation
        {
            const float CellSize = 6;
            const int NearCells = 2, HandCells = 3;
            const int StagePerStep = 96, ReleasePerStep = 14, BackgroundAwakeLimit = 384;
            const float MaxQueuedVelocity = 12;
            const int SupportLayers = (1 << Layers.Block) | 1;
            static readonly ProfilerMarker StepMarker = new("DJ.Walled.Activation");

            readonly List<ActivationEntry> entries = new();
            readonly Queue<ActivationEntry> pending = new();
            readonly HashSet<Vector2Int> foreground = new();
            readonly Dictionary<GameObject, bool> hazardSources = new();
            readonly IWorldQuery world;
            readonly PhysicsScene physics;
            int cursor;
            bool stopped;

            public int Staged { get; private set; }
            public int Pending { get; private set; }
            public int BackgroundAwake { get; private set; }
            public int DeferredReleases { get; private set; }
            public int ImmediateReleases { get; private set; }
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

            public WalledActivation(CastleDebris owner, IWorldQuery world)
            {
                this.world = world;
                physics = owner.gameObject.scene.GetPhysicsScene();
                foreach (var block in owner.blocks)
                {
                    if (block.shape is not BoxCollider || block.compound != null) continue;
                    var entry = new ActivationEntry { block = block };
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
                if (stopped || entry == null || !entry.staged) return false;
                if (!SupportedHazardSource(source) || IsForeground(block.body.position) ||
                    Services.Session?.Multiplayer != null)
                {
                    Release(entry, keepKinematic: false, applyPressure: true);
                    ImmediateReleases++;
                    return false;
                }

                entry.requestedVelocity = Vector3.ClampMagnitude(entry.requestedVelocity + velocity, MaxQueuedVelocity);
                Queue(entry);
                return true;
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

                BackgroundAwake = 0;
                foreach (var entry in entries)
                {
                    var body = entry.block.body;
                    if (!body || !body.gameObject.activeInHierarchy)
                    {
                        Release(entry, keepKinematic: false, applyPressure: false);
                        continue;
                    }
                    bool nearby = IsForeground(body.position);
                    if (entry.staged)
                    {
                        if (nearby)
                        {
                            Release(entry, keepKinematic: false, applyPressure: true);
                            ImmediateReleases++;
                        }
                        else if (SupportMoved(entry)) Queue(entry);
                    }
                    else if (!nearby && !body.isKinematic && !body.IsSleeping()) BackgroundAwake++;
                }

                for (int n = 0; n < StagePerStep && cursor < entries.Count; n++, cursor++)
                    TryStage(entries[cursor]);

                int admitted = 0;
                while (pending.Count > 0 && admitted < ReleasePerStep &&
                       BackgroundAwake + admitted < BackgroundAwakeLimit)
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

            void TryStage(ActivationEntry entry)
            {
                var block = entry.block;
                var body = block.body;
                if (!body || !block.shape || !block.shape.enabled || !body.gameObject.activeInHierarchy ||
                    body.isKinematic || !body.IsSleeping() || block.sinking || block.visual ||
                    IsForeground(body.position) || (body.position - block.origin).sqrMagnitude > .0025f ||
                    Quaternion.Angle(body.rotation, block.rotation) > 2) return;

                var bounds = block.shape.bounds;
                if (bounds.min.y <= world.WaterHeight(bounds.center) + .2f) return;

                // A piece without a reliable real support remains fully native.
                Vector3 from = new(bounds.center.x, bounds.min.y + .08f, bounds.center.z);
                if (!physics.Raycast(from, Vector3.down, out var hit, .24f, SupportLayers,
                        QueryTriggerInteraction.Ignore) || hit.rigidbody == body || hit.normal.y < .5f)
                    return;
                if (hit.rigidbody && !hit.rigidbody.TryGetComponent<CastleBlock>(out _)) return;

                entry.support = hit.collider.transform;
                entry.supportPosition = entry.support.position;
                entry.supportRotation = entry.support.rotation;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
                entry.staged = true;
                Staged++;
                PeakStaged = Mathf.Max(PeakStaged, Staged);
            }

            static bool SupportMoved(ActivationEntry entry) => !entry.support ||
                !entry.support.gameObject.activeInHierarchy ||
                (entry.support.position - entry.supportPosition).sqrMagnitude > .0025f ||
                Quaternion.Angle(entry.support.rotation, entry.supportRotation) > 2;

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
                foreach (var entry in entries)
                    Release(entry, keepKinematic, applyPressure: replayPressure);
                pending.Clear();
                hazardSources.Clear();
            }
        }

        WalledActivation walledActivation;
        internal bool EnableWalledActivation(IWorldQuery world)
        {
            if (!Authoritative || groups || world == null || Services.Session?.Multiplayer != null) return false;
            walledActivation ??= new WalledActivation(this, world);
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
                $"awakeBackground={budget.BackgroundAwake} peakBackgroundAwake={budget.PeakBackgroundAwake} " +
                $"deferredReleases={budget.DeferredReleases} oldestPendingSeconds={budget.OldestQueueSeconds:F2} " +
                $"immediateReleases={budget.ImmediateReleases} maxQueueSeconds={budget.MaxQueueSeconds:F2} " +
                $"stop={budget.StopReason ?? "none"}";
        }
    }
}
