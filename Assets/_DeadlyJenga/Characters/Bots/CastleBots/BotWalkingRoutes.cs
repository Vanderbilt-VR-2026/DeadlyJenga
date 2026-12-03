using Unity.Profiling;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.AI;

namespace DeadlyJenga.CastleBots
{
    // Shared walking corridors. The character motor, not NavMeshAgent, moves the body.
    public sealed class BotWalkingRoutes : System.IDisposable
    {
        static readonly ProfilerMarker DJWalkingSourcesMarker = new ProfilerMarker("DJ.WalkingSources");
        static readonly ProfilerMarker CorridorQueryMarker = new("DJ.Bot.WalkingCorridor");
        readonly List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
        readonly List<NavMeshBuildMarkup> markup = new List<NavMeshBuildMarkup>();
        readonly bool localRoutesOnly;
        NavMeshPath path;
        Vector3[] corners = new Vector3[32];

        public BotWalkingRoutes() : this(Application.isMobilePlatform) { }

        internal BotWalkingRoutes(bool localRoutesOnly)
        {
            this.localRoutesOnly=localRoutesOnly;
            if(localRoutesOnly)Status="Using local traversal";
        }
        NavMeshData data;
        NavMeshDataInstance instance;
        AsyncOperation building;
        IWorldQuery world;
        NavMeshBuildSettings settings;
        const int DenseBlockLimit = 700;
        float nextScan;
        int signature, mapRevision;
        public int Revision { get; private set; }
        internal bool CanReuseQueryMiss => building == null;
        public string Status { get; private set; } = "Waiting for geometry";

        public void Refresh(CastleBotBrain bot)
        {
            // CollectSources runs synchronously even when the subsequent bake is asynchronous.
            if(localRoutesOnly)return;
            using var measurement = DJWalkingSourcesMarker.Auto();
            var activeWorld=bot?.Population.Session.world;
            if (activeWorld == null) return;
            int revision = (activeWorld as ISyncedWorld)?.Revision ?? 0;
            if (!ReferenceEquals(world, activeWorld) || mapRevision != revision)
            {
                Dispose();
                world = activeWorld;
                mapRevision = revision;
                signature = 0;
                nextScan = 0;
            }
            if (Time.time < nextScan) return;
            nextScan = Time.time + 1;
            if (activeWorld.Blocks.Count >= DenseBlockLimit)
            {
                if (data) { Dispose(); world = activeWorld; }
                Status = "Using local traversal on dense structures";
                return;
            }
            if (building != null && !building.isDone) return;
            if (building != null) { building = null; Revision++; Status = "Walking corridors ready"; }
            if (NavMesh.GetSettingsCount() == 0) { Status = "No navigation agent settings"; return; }
            settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = bot.Motor.Capsule.radius + .025f;
            settings.agentHeight = bot.Motor.StandingHeight;
            settings.agentClimb = .12f; settings.agentSlope = 45; settings.minRegionArea = .1f;
            settings.overrideVoxelSize = true; settings.voxelSize = Mathf.Max(.06f, settings.agentRadius / 2);
            settings.overrideTileSize = true; settings.tileSize = 128;
            var bounds = world.PlayableBounds; bounds.Expand(8);
            sources.Clear();
            NavMeshBuilder.CollectSources(bounds, CastleBotNavigation.QueryMask, NavMeshCollectGeometry.PhysicsColliders, 0, markup, sources);
            int hash = Mathf.RoundToInt(settings.agentRadius*1000)*31+Mathf.RoundToInt(settings.agentHeight*1000)^BotGeometrySamples.MeshRevision;
            int kept = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                var source = sources[i]; var collider = source.component as Collider;
                if (!collider || collider.isTrigger) continue;
                bool surface = Climbables.TryGet(collider, out var climbable);
                // Characters obstruct one another locally; they are not walking geometry to bake.
                if (!surface && (collider is CharacterController || collider.GetComponentInParent<IPlayableCharacter>()!=null || collider.GetComponentInParent<IMovementState>()!=null || collider.GetComponentInParent<IFlyingState>()!=null || collider.GetComponentInParent<IModeActor>()!=null || collider.GetComponentInParent<DeadlyJenga.CandyPhysicsHands.CandyPhysicalHand>())) continue;
                var body = surface ? climbable.Body : collider.attachedRigidbody;
                if (body && !body.isKinematic && (body.linearVelocity.sqrMagnitude > .16f || body.angularVelocity.sqrMagnitude > .16f)) continue;
                if (kept != i) sources[kept] = source;
                kept++;
                unchecked
                {
                    int item=collider.GetInstanceID();
                    var p = collider.bounds.center;var angles=collider.transform.eulerAngles;
                    item = item * 31 + Mathf.RoundToInt(p.x * 5); item = item * 31 + Mathf.RoundToInt(p.y * 5); item = item * 31 + Mathf.RoundToInt(p.z * 5);
                    item = item * 31 + Mathf.RoundToInt(angles.x);
                    item = item * 31 + Mathf.RoundToInt(angles.y);
                    item = item * 31 + Mathf.RoundToInt(angles.z);
                    item=item*31+(int)source.shape;item=item*31+source.size.GetHashCode();
                    var scale=collider.transform.lossyScale;
                    item=item*31+Mathf.RoundToInt(scale.x*1000);item=item*31+Mathf.RoundToInt(scale.y*1000);item=item*31+Mathf.RoundToInt(scale.z*1000);
                    item=item*31+(source.sourceObject?source.sourceObject.GetInstanceID():0);
                    if(source.sourceObject is Mesh mesh){item=item*31+mesh.bounds.GetHashCode();item=item*31+mesh.vertexCount;}
                    hash ^= item;
                }
            }
            if (kept < sources.Count) sources.RemoveRange(kept, sources.Count - kept);
            if (sources.Count == 0)
            {
                if (data)
                {
                    Dispose();
                    world = activeWorld;
                }
                Status = "No stable walking geometry";
                return;
            }
            if (data && hash == signature)
            {
                nextScan = Time.time + 2;
                return;
            }
            sources.Sort((a,b)=>a.component.GetInstanceID().CompareTo(b.component.GetInstanceID()));
            signature = hash;
            if (!data) { data = new NavMeshData(settings.agentTypeID); instance = NavMesh.AddNavMeshData(data); }
            building = NavMeshBuilder.UpdateNavMeshDataAsync(data, settings, sources, bounds);
            Status = "Updating walking corridors";
        }

        public bool TryWaypoint(CastleBotBrain bot, Vector3 destination, out CastleBotLanding landing)
        {
            landing = default;
            if (!data || Revision == 0 || !bot.Motor.Grounded) return false;
            using var measurement = CorridorQueryMarker.Auto();
            path ??= new NavMeshPath();
            var filter = new NavMeshQueryFilter { agentTypeID = settings.agentTypeID, areaMask = NavMesh.AllAreas };
            var start = bot.transform.position;
            if (!NavMesh.SamplePosition(start, out var from, .5f, filter) || Mathf.Abs(from.position.y - start.y) > .3f) return false;
            if (!NavMesh.SamplePosition(destination, out var to, 2, filter)) return false;
            if (!NavMesh.CalculatePath(from.position, to.position, filter, path) || path.status == NavMeshPathStatus.PathInvalid) return false;
            int cornerCount = path.GetCornersNonAlloc(corners);
            while (cornerCount == corners.Length)
            {
                if (corners.Length >= 1024) return false;
                System.Array.Resize(ref corners, corners.Length * 2);
                cornerCount = path.GetCornersNonAlloc(corners);
            }
            if(path.status==NavMeshPathStatus.PathPartial)
            {
                if(!bot.Motor.HasWalkableIsland||!bot.Motor.StandingSurface||bot.Motor.StandingSurface.gameObject.layer!=0||cornerCount<2)return false;
                float before=Vector3.ProjectOnPlane(destination-start,Vector3.up).magnitude;
                float after=Vector3.ProjectOnPlane(destination-corners[cornerCount-1],Vector3.up).magnitude;
                if(after>=before-.5f)return false;
            }
            for (int i = cornerCount - 1; i >= 1; i--)
            {
                var point = corners[i];
                var delta = point - start;
                if (delta.magnitude > 4) point = start + delta.normalized * 4;
                if (Vector3.Distance(point, start) < .18f) continue;
                if (!bot.RouteHazardAcceptable(start, point) || !CastleBotNavigation.Landing(bot.Motor, point, out var top) || !CastleBotNavigation.Walkable(bot.Motor, start, top.point)) continue;
                landing = CastleBotLanding.FromHit(top);
                return true;
            }
            return false;
        }
        public void Dispose()
        {
            if (data) NavMeshBuilder.Cancel(data);
            if (instance.valid) instance.Remove();
            if (data) Object.Destroy(data);
            data = null; building = null; Revision = 0; world = null;
        }
    }
}
