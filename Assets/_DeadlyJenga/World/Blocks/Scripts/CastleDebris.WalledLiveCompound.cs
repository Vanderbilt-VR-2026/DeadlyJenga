using System.Collections.Generic;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleDebris
    {
        sealed class WalledLiveCompounds
        {
            const int MaxGroups = 8, ScanPerFrame = 64, QueriesPerFrame = 12, AttemptsPerFrame = 2;
            const float HoldLimit = .8f, GuardRadius = 12f, Lead = .13f;
            const int SupportLayers = 1 | (1 << Layers.Block) | (1 << Layers.Surface);
            static readonly ProfilerMarker Marker = new("DJ.Walled.LiveCompounds");
            readonly CastleDebris owner;
            readonly IWorldQuery world;
            readonly GameObject earthquake;
            readonly IHazard earthquakeHazard;
            readonly PhysicsScene physics;
            readonly List<CastleBlock> candidates = new(4);
            readonly List<Vector3> actors = new();
            readonly List<Live> live = new(MaxGroups);
            readonly Collider[] neighbors = new Collider[20], supports = new Collider[40];
            int cursor, renderFrame = -1, attemptsThisFrame, scannedThisFrame, queryThisFrame;
            int scanned, fallers, neighborQueries, denseSeeds, admitted, rejected;
            int directOrHazard, foreGuard, shore, support, expired, rightsFailed, stops, currentSaved, peakSaved;
            float peakMotion;
            int acceptedEarthquake, rejectedEarthquake;

            sealed class Live
            {
                public WalledDetachedCompound compound;
                public int saved;
                public float started;
                public Vector3 origin;
            }

            public WalledLiveCompounds(CastleDebris owner, IWorldQuery world, GameObject earthquake = null)
            {
                this.owner = owner;
                this.world = world;
                this.earthquake = earthquake;
                earthquakeHazard = earthquake ? earthquake.GetComponent<IHazard>() : null;
                physics = owner.gameObject.scene.GetPhysicsScene();
            }

            public string Evidence() =>
                $"scanned={scanned} fallerSeeds={fallers} neighborQueries={neighborQueries} denseSeeds={denseSeeds} " +
                $"sectorCandidates={admitted + rejected} admitted={admitted} rejected={rejected} " +
                $"live={live.Count} physicalDynamicSaved={currentSaved} peakDynamicSaved={peakSaved} peakTravel={peakMotion:F2}m " +
                $"directOrHazard={directOrHazard} actor={foreGuard} shore={shore} support={support} " +
                $"expiry={expired} queryRightsFailures={rightsFailed} failOpen={stops} " +
                $"exactEarthquakeImpulses={EarthquakeImpulses(true)} rejectedEarthquakeImpulses={EarthquakeImpulses(false)}";

            public int EarthquakeImpulses(bool accepted)
            {
                int count = accepted ? acceptedEarthquake : rejectedEarthquake;
                foreach (var item in live)
                    count += accepted ? item.compound.AcceptedEarthquakeImpulses : item.compound.RejectedEarthquakeImpulses;
                return count;
            }

            bool EarthquakeScopeIsCurrent()
            {
                if (!earthquake || earthquakeHazard?.Active != true ||
                    !(Time.fixedDeltaTime > 0 && Time.fixedDeltaTime <= .05f)) return false;
                foreach (var wave in Tracked.Waves)
                    if (wave.Wave.active) return false;
                foreach (var hazard in DisasterStates.Active)
                    if (hazard is IHazard { Active: true } && !ReferenceEquals(hazard, earthquakeHazard))
                        return false;
                return true;
            }

            bool ClearEarthquakeImpulse(WalledDetachedCompound compound, Bounds swept)
            {
                if (!EarthquakeScopeIsCurrent() || !RefreshActors()) return false;
                var water = world.WaterHeight(swept.center);
                return float.IsFinite(swept.center.sqrMagnitude) && float.IsFinite(swept.extents.sqrMagnitude) &&
                    float.IsFinite(water) && swept.min.y > water + .4f &&
                    !TouchesActor(swept) && !ApproachesSupport(compound, swept);
            }

            public bool Witnessed => admitted > 0 && peakSaved >= 2 && peakMotion > .25f && rightsFailed == 0;

            bool RefreshActors()
            {
                actors.Clear();
                if (!owner.Authoritative || !ReferenceEquals(Services.World, world) ||
                    Services.Session?.ActiveCamera is not { } camera || !camera ||
                    WalledDetachedCompound.InteractionRequiresNative()) return false;
                actors.Add(camera.transform.position);
                foreach (var mover in Tracked.Movers)
                {
                    if (mover is Component actor)
                    {
                        if (actor && actor.gameObject.activeInHierarchy) actors.Add(actor.transform.position);
                    }
                    else if (earthquakeHazard != null) return false;
                }
                if (earthquakeHazard != null)
                {
                    foreach (var actor in actors)
                        if (!float.IsFinite(actor.sqrMagnitude)) return false;
                    return EarthquakeScopeIsCurrent();
                }
                foreach (var hazard in DisasterStates.Active)
                    if (hazard is IHazard { Active: true } &&
                        hazard.Capture()?.kind is not ("Tsunami" or "Tornado" or "Earthquake")) return false;
                return true;
            }

            bool TouchesActor(Bounds area)
            {
                foreach (var actor in actors)
                {
                    float dx = Mathf.Max(0, Mathf.Max(area.min.x - actor.x, actor.x - area.max.x));
                    float dz = Mathf.Max(0, Mathf.Max(area.min.z - actor.z, actor.z - area.max.z));
                    if (dx * dx + dz * dz <= GuardRadius * GuardRadius) return true;
                }
                return false;
            }

            bool ApproachesSupport(WalledDetachedCompound group, Bounds envelope)
            {
                int count = physics.OverlapBox(envelope.center, envelope.extents, supports, Quaternion.identity,
                    SupportLayers, QueryTriggerInteraction.Ignore);
                bool blocked = count == supports.Length;
                for (int i = 0; i < count; i++)
                {
                    var shape = supports[i];
                    supports[i] = null;
                    if (!shape) continue;
                    if (group != null && shape is BoxCollider box && group.Owns(box)) continue;
                    if (shape.gameObject.layer == Layers.Block &&
                        shape.TryGetComponent<CastleBlock>(out var block) &&
                        (block.HasDetachedCompound || group == null && candidates.Contains(block))) continue;
                    blocked = true;
                }
                return blocked;
            }

            public void Step(bool admit)
            {
                if (live.Count == 0 && (!admit || !HazardActive)) return;
                using var sample = Marker.Auto();
                if (!RefreshActors())
                {
                    Stop(keepKinematic: !owner.Authoritative && Services.Rewind?.Rewinding != true);
                    return;
                }

                bool sync = false;
                for (int i = live.Count - 1; i >= 0; i--)
                {
                    var item = live[i];
                    var group = item.compound;
                    if (!group.Body)
                    {
                        directOrHazard++;
                        Retire(i);
                        continue;
                    }
                    var envelope = group.Forecast(Lead);
                    peakMotion = Mathf.Max(peakMotion, (group.Body.position - item.origin).magnitude);
                    if (!group.MatchesOriginalQueries()) rightsFailed++;
                    else if (TouchesActor(envelope)) foreGuard++;
                    else if (envelope.min.y < world.WaterHeight(envelope.center) + .4f) shore++;
                    else if (ApproachesSupport(group, envelope)) support++;
                    else if (Time.fixedTime - item.started >= HoldLimit) expired++;
                    else if (group.SyncOrSplit(default, float.NegativeInfinity, Lead))
                    {
                        sync = true;
                        continue;
                    }
                    else stops++;
                    Retire(i);
                    sync = true;
                }
                if (sync) Physics.SyncTransforms();

                if (!admit || live.Count >= MaxGroups || !HazardActive || owner.blocks.Count < 2) return;
                if (renderFrame != Time.frameCount)
                {
                    renderFrame = Time.frameCount;
                    attemptsThisFrame = scannedThisFrame = queryThisFrame = 0;
                }
                while (scannedThisFrame < ScanPerFrame && queryThisFrame < QueriesPerFrame &&
                    attemptsThisFrame < AttemptsPerFrame && live.Count < MaxGroups)
                {
                    scanned++;
                    scannedThisFrame++;
                    var seed = owner.blocks[cursor];
                    cursor = (cursor + 1) % owner.blocks.Count;
                    if (!Candidate(seed)) continue;
                    fallers++;
                    var shape = (BoxCollider)seed.shape;
                    var bounds = shape.bounds;
                    if (TouchesActor(bounds) || bounds.min.y - world.WaterHeight(bounds.center) < 2) continue;
                    neighborQueries++;
                    queryThisFrame++;
                    int count = physics.OverlapBox(bounds.center, bounds.extents + Vector3.one * .03f,
                        neighbors, Quaternion.identity, 1 << Layers.Block, QueryTriggerInteraction.Ignore);
                    if (count < neighbors.Length) Consider(seed, shape, bounds, count);
                    else denseSeeds++;
                    for (int i = 0; i < count; i++) neighbors[i] = null;
                }
            }

            bool Candidate(Block item) => item.body && item.body.gameObject.activeInHierarchy &&
                item.shape is BoxCollider && item.shape.enabled && !item.shape.isTrigger &&
                !item.sinking && !item.visual && !item.body.isKinematic && !item.body.IsSleeping() &&
                (item.body.position - item.origin).sqrMagnitude >= .09f && item.body.linearVelocity.y < -.4f;

            void Consider(Block seed, BoxCollider shape, Bounds bounds, int count)
            {
                if (!seed.body.TryGetComponent<CastleBlock>(out var root)) return;
                candidates.Clear();
                candidates.Add(root);
                for (int i = 0; i < count && candidates.Count < 4; i++)
                {
                    var other = neighbors[i];
                    if (!other || other == shape || !other.attachedRigidbody ||
                        !owner.lookup.TryGetValue(other.attachedRigidbody, out var entry) || !Candidate(entry) ||
                        !WalledDetachedCompound.ShareFace(bounds, other.bounds) ||
                        !other.TryGetComponent<CastleBlock>(out var block)) continue;
                    candidates.Add(block);
                }
                if (candidates.Count < 2) return;
                attemptsThisFrame++;
                var area = AdmissionEnvelope(bounds);
                if (TouchesActor(area) || area.min.y < world.WaterHeight(area.center) + .4f ||
                    ApproachesSupport(null, area))
                {
                    rejected++;
                    return;
                }
                var group = WalledDetachedCompound.TryCreateLive(owner.gameObject.scene, candidates);
                if (group == null)
                {
                    rejected++;
                    return;
                }

                if (earthquakeHazard != null)
                    group.ArmLiveEarthquake(earthquake, ClearEarthquakeImpulse);
                int saved = group.MemberCount - 1;
                live.Add(new Live { compound = group, started = Time.fixedTime, origin = group.Body.position, saved = saved });
                currentSaved += saved;
                peakSaved = Mathf.Max(peakSaved, currentSaved);
                admitted++;
            }

            Bounds AdmissionEnvelope(Bounds area)
            {
                foreach (var block in candidates)
                {
                    var shape = block.GetComponent<BoxCollider>().bounds;
                    float radius = shape.extents.magnitude + (shape.center - block.Body.position).magnitude;
                    var current = new Bounds(block.Body.position, Vector3.one * (2 * radius));
                    area.Encapsulate(current);
                    current.center += block.Body.linearVelocity * Lead + Physics.gravity * (.5f * Lead * Lead);
                    area.Encapsulate(current);
                }
                return area;
            }

            void Retire(int index, bool keepKinematic = false)
            {
                var item = live[index];
                item.compound.Split(keepKinematic);
                acceptedEarthquake += item.compound.AcceptedEarthquakeImpulses;
                rejectedEarthquake += item.compound.RejectedEarthquakeImpulses;
                currentSaved -= item.saved;
                live.RemoveAt(index);
            }

            public void Stop(bool keepKinematic = false)
            {
                if (live.Count == 0) return;
                stops += live.Count;
                for (int i = live.Count - 1; i >= 0; i--) Retire(i, keepKinematic);
                Physics.SyncTransforms();
            }
        }

        WalledLiveCompounds walledLiveCompounds;
        internal bool EnableWalledLiveCompoundWitness(IWorldQuery world)
        {
            if (!Authoritative || groups || walledActivation != null || world == null ||
                WalledDetachedCompound.InteractionRequiresNative()) return false;
            walledLiveCompounds ??= new WalledLiveCompounds(this, world);
            return true;
        }

        internal bool EnableWalledEarthquakeImpulseWitness(IWorldQuery world, GameObject earthquake)
        {
            if (!Application.isEditor || !Authoritative || groups || walledActivation != null ||
                walledLiveCompounds != null || !ReferenceEquals(Services.World, world) ||
                !earthquake || !earthquake.TryGetComponent<IDisasterState>(out var state) ||
                state.Capture()?.kind != "Earthquake" || WalledDetachedCompound.InteractionRequiresNative())
                return false;
            walledLiveCompounds = new WalledLiveCompounds(this, world, earthquake);
            return true;
        }

        public int WalledEarthquakeImpulseCount => walledLiveCompounds?.EarthquakeImpulses(true) ?? 0;
        internal bool HasWalledLiveCompoundWitness => walledLiveCompounds != null;
        public string WalledLiveCompoundEvidence() => walledLiveCompounds?.Evidence() ?? "off";
        public bool WalledLiveCompoundWitnessed => walledLiveCompounds != null && walledLiveCompounds.Witnessed;
    }
}
