using Unity.Profiling;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastleBots
{
    // Bounded, frame-sliced graph search. Shared geometry sampling is cheap; expensive
    // collision/trajectory checks are lazy and limited per bot per frame.
    public sealed class CastleBotJourneyPlanner
    {
        static readonly ProfilerMarker DJBotDestinationMarker = new ProfilerMarker("DJ.BotDestination");
        static readonly ProfilerMarker DJBotGeometryMarker = new ProfilerMarker("DJ.BotGeometry");
        static readonly ProfilerMarker NeighborsMarker = new("DJ.Bot.Neighbors");
        sealed class Snapshot
        {
            public IWorldQuery generator;
            public Rigidbody first;
            public int revision, staticVersion, staticCursor;
            public float at,minY=float.PositiveInfinity,maxY=float.NegativeInfinity;
            public readonly List<(Rigidbody body,int version,bool included)> bodies=new();
            public readonly List<CastleBotLanding> nodes=new List<CastleBotLanding>();
            public readonly List<SurfaceSpan> surfaces = new();
            public readonly Dictionary<Vector3Int,List<int>> cells=new Dictionary<Vector3Int,List<int>>();
        }
        struct SurfaceSpan
        {
            public Transform Anchor;
            public Vector3 Min, Max;
            public int First, End;
            bool finite;

            public SurfaceSpan(CastleBotLanding point, int first)
            {
                Anchor = point.surface;
                Min = Max = point.local;
                finite = IsFinite(point.local);
                First = first;
                End = first + 1;
            }

            static bool IsFinite(Vector3 point)
                => float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);

            public void Add(Vector3 local)
            {
                finite &= IsFinite(local);
                Min = Vector3.Min(Min, local);
                Max = Vector3.Max(Max, local);
                End++;
            }

            public bool TryWorldY(Matrix4x4 matrix, out float min, out float max)
            {
                min = max = 0;
                if (!finite) return false;
                // The pads cover rounding in both native TransformPoint and the managed matrix path.
                double x0 = (double)matrix.m10 * Min.x, x1 = (double)matrix.m10 * Max.x;
                double y0 = (double)matrix.m11 * Min.y, y1 = (double)matrix.m11 * Max.y;
                double z0 = (double)matrix.m12 * Min.z, z1 = (double)matrix.m12 * Max.z;
                double scale = System.Math.Abs(matrix.m13) +
                    System.Math.Max(System.Math.Abs(x0), System.Math.Abs(x1)) +
                    System.Math.Max(System.Math.Abs(y0), System.Math.Abs(y1)) +
                    System.Math.Max(System.Math.Abs(z0), System.Math.Abs(z1));
                if (!double.IsFinite(scale) || scale > 100000) return false;
                double pad = .005 + scale * .00001;
                min = (float)(matrix.m13 + System.Math.Min(x0,x1) +
                    System.Math.Min(y0,y1) + System.Math.Min(z0,z1) - pad);
                max = (float)(matrix.m13 + System.Math.Max(x0,x1) +
                    System.Math.Max(y0,y1) + System.Math.Max(z0,z1) + pad);
                return true;
            }
        }
        const int MinimumSurfacePruneSamples = 8;
        const int DenseGeometrySize = 256;
        const int GeometryBodiesPerFrame = 48;
        static Snapshot shared, pending;
        static int geometryCursor, lastGeometryFrame = -1;
        static bool checkingGeometry;
        static IWorldQuery staticWorld;
        static int staticRevision, staticVersion, lastStaticFrame = -1;
        static float nextStaticScan;
        static Bounds staticBounds;
        static int completedStaticFingerprint, currentStaticFingerprint;
        static bool scanningStatic;
        static readonly List<Collider> staticColliders = new(8);
        static int staticColliderCursor;
        static readonly Stack<(Transform node, int child)> staticScan = new();
        static readonly Dictionary<Collider, StaticSurface> staticSampleCache = new();
        static readonly List<Collider> retiredStatic = new();
        static List<CastleBotLanding> staticNodes = new(), buildingStaticNodes = new();
        sealed class StaticSurface
        {
            public int fingerprint;
            public readonly List<Vector3> localPoints = new();
        }
        static Vector3Int Cell(Vector3 p)=>new Vector3Int(Mathf.FloorToInt(p.x/3),Mathf.FloorToInt(p.y/3),Mathf.FloorToInt(p.z/3));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetGeometry()
        {
            shared = pending = null;
            geometryCursor = 0;
            lastGeometryFrame = lastStaticFrame = -1;
            staticWorld = null;
            nextStaticScan = 0;
            scanningStatic = false;
            staticVersion = completedStaticFingerprint = 0;
            staticScan.Clear();
            staticColliders.Clear();
            staticSampleCache.Clear();
            staticNodes.Clear();
            buildingStaticNodes.Clear();
        }

        static Snapshot Geometry(IWorldQuery generator)
        {
            var blocks = generator.Blocks;
            var first = blocks.Count > 0 ? blocks[0] : null;
            int revision = (generator as ISyncedWorld)?.Revision ?? 0;
            AdvanceStaticGeometry(generator, revision);
            if (shared == null || !ReferenceEquals(shared.generator, generator) || shared.first != first || shared.revision != revision)
            {
                shared = new Snapshot { generator = generator, first = first, revision = revision, at = float.NegativeInfinity };
                pending = null;
            }
            if (pending == null && (shared.staticVersion != staticVersion || Time.time - shared.at >= 1))
            {
                pending = new Snapshot { generator = generator, first = first, revision = revision, staticVersion = staticVersion };
                checkingGeometry = shared.bodies.Count == blocks.Count && shared.staticVersion == staticVersion;
                geometryCursor = 0;
            }
            AdvanceGeometry(generator);
            return shared;
        }

        // Continue even when no bot asks for a new route on this frame.
        internal static void AdvanceGeometry(IWorldQuery generator)
        {
            int revision = (generator as ISyncedWorld)?.Revision ?? 0;
            AdvanceStaticGeometry(generator, revision);
            if (pending == null || !ReferenceEquals(pending.generator, generator)) return;
            var bodies = generator.Blocks;
            if (revision != pending.revision || pending.staticVersion != staticVersion ||
                bodies.Count > 0 && pending.first != bodies[0] || geometryCursor > bodies.Count)
            {
                pending = null;
                return;
            }
            bool dense = bodies.Count >= DenseGeometrySize;
            if (lastGeometryFrame == Time.frameCount) return;
            lastGeometryFrame = Time.frameCount;
            using var measurement = DJBotGeometryMarker.Auto();
            int limit = dense ? GeometryBodiesPerFrame : int.MaxValue;
            for (int work = 0; work < limit && geometryCursor < bodies.Count; work++)
            {
                var body = bodies[geometryCursor];
                bool included = body && body.gameObject.activeInHierarchy &&
                    (body.isKinematic || body.linearVelocity.sqrMagnitude <= 1.44f);
                int version;
                if (included && checkingGeometry)
                    version = BotGeometrySamples.RefreshVersion(body);
                else
                {
                    if (included) BotGeometrySamples.Fill(body, geometryScratch);
                    version = body ? BotGeometrySamples.Version(body) : 0;
                }
                if (checkingGeometry)
                {
                    if (geometryCursor >= shared.bodies.Count ||
                        shared.bodies[geometryCursor] != (body, version, included))
                    {
                        checkingGeometry = false;
                        geometryCursor = 0;
                        continue;
                    }
                }
                else
                {
                    pending.bodies.Add((body, version, included));
                    if (included) AddBodyGeometry(pending, body);
                }
                geometryCursor++;
            }
            if (geometryCursor != bodies.Count) return;
            if (!checkingGeometry)
            {
                int end = Mathf.Min(staticNodes.Count, pending.staticCursor + 256);
                while (pending.staticCursor < end) AddNode(pending, staticNodes[pending.staticCursor++]);
                if (end < staticNodes.Count) return;
                shared = pending;
            }
            shared.at = Time.time;
            pending = null;
        }

        static void AdvanceStaticGeometry(IWorldQuery generator, int revision)
        {
            if (!ReferenceEquals(staticWorld, generator) || staticRevision != revision)
            {
                staticWorld = generator;
                staticRevision = revision;
                nextStaticScan = 0;
                scanningStatic = false;
                staticNodes.Clear();
                staticSampleCache.Clear();
                completedStaticFingerprint = 0;
                staticVersion++;
            }
            if (lastStaticFrame == Time.frameCount) return;
            lastStaticFrame = Time.frameCount;
            if (!scanningStatic)
            {
                if (Time.time < nextStaticScan) return;
                var root = (generator as ISyncedWorld)?.Root ?? (generator as Component)?.transform;
                if (!root) return;
                staticScan.Clear();
                staticColliders.Clear();
                buildingStaticNodes.Clear();
                staticBounds = generator.PlayableBounds;
                staticBounds.Expand(2);
                currentStaticFingerprint = 17;
                staticColliderCursor = 0;
                staticScan.Push((root, -1));
                scanningStatic = true;
            }
            BotPlanningBudget.BeginWork(int.MinValue, BotPlanningBudget.WorkKind.StaticGeometry);
            try { ScanStaticGeometry(); }
            finally { BotPlanningBudget.EndWork(); }
        }

        static void ScanStaticGeometry()
        {
            int colliderWork = 0;
            for (int work = 0; work < 48; work++)
            {
                if (staticColliderCursor < staticColliders.Count)
                {
                    if (colliderWork >= 2 || !BotPlanningBudget.TryEdge(int.MinValue)) return;
                    SampleStaticCollider(staticColliders[staticColliderCursor++]);
                    colliderWork++;
                    continue;
                }
                if (staticScan.Count == 0)
                {
                    if (currentStaticFingerprint != completedStaticFingerprint)
                    {
                        (staticNodes, buildingStaticNodes) = (buildingStaticNodes, staticNodes);
                        completedStaticFingerprint = currentStaticFingerprint;
                        staticVersion++;
                    }
                    retiredStatic.Clear();
                    foreach (var source in staticSampleCache)
                        if (!source.Key) retiredStatic.Add(source.Key);
                    foreach (var source in retiredStatic) staticSampleCache.Remove(source);
                    scanningStatic = false;
                    nextStaticScan = Time.time + 6;
                    return;
                }
                var (node, child) = staticScan.Pop();
                if (!node || !node.gameObject.activeInHierarchy) continue;
                if (child < 0)
                {
                    staticColliders.Clear();
                    staticColliderCursor = 0;
                    node.GetComponents(staticColliders);
                    // Never walk generated rigidbody subtrees twice.
                    var body = node.GetComponent<Rigidbody>();
                    if (!body) staticScan.Push((node, 0));
                }
                else if (child < node.childCount)
                {
                    staticScan.Push((node, child + 1));
                    staticScan.Push((node.GetChild(child), -1));
                }
            }
        }

        static void SampleStaticCollider(Collider shape)
        {
            if (!shape || !shape.enabled || shape.isTrigger || shape.attachedRigidbody ||
                (CastleBotNavigation.QueryMask & (1 << shape.gameObject.layer)) == 0 ||
                !staticBounds.Intersects(shape.bounds) || shape.GetComponentInParent<IPlayableCharacter>() != null ||
                shape.GetComponentInParent<IMovementState>() != null || shape.GetComponentInParent<IFlyingState>() != null) return;
            var anchor = shape.transform;
            var matrix = anchor.localToWorldMatrix;
            int signature = unchecked((shape.GetInstanceID() * 31 + matrix.GetHashCode()) * 31 + shape.bounds.GetHashCode());
            if (shape is MeshCollider mesh && mesh.sharedMesh)
                signature = unchecked(signature * 31 + mesh.sharedMesh.GetInstanceID());
            if (shape is BoxCollider box)
                signature = unchecked((signature * 31 + box.center.GetHashCode()) * 31 + box.size.GetHashCode());
            currentStaticFingerprint = unchecked(currentStaticFingerprint * 31 + signature);
            if (!staticSampleCache.TryGetValue(shape, out var surface))
                staticSampleCache.Add(shape, surface = new StaticSurface { fingerprint = ~signature });
            if (surface.fingerprint != signature)
            {
                surface.localPoints.Clear();
                BotGeometrySamples.SampleStatic(shape, surface.localPoints);
                surface.fingerprint = signature;
            }
            foreach (var local in surface.localPoints)
            {
                if (!staticBounds.Contains(matrix.MultiplyPoint3x4(local))) continue;
                buildingStaticNodes.Add(new CastleBotLanding { surface = anchor, local = local });
            }
        }

        static void AddBodyGeometry(Snapshot graph, Rigidbody body)
        {
            var anchor = body.transform;
            var inverse = anchor.worldToLocalMatrix;
            foreach (var point in geometryScratch)
                AddNode(graph, new CastleBotLanding { surface = anchor, body = body, local = inverse.MultiplyPoint3x4(point) });
        }

        static void AddNode(Snapshot graph, CastleBotLanding landing)
        {
            var point = landing.Point;
            int id = graph.nodes.Count;
            graph.nodes.Add(landing);
            int last = graph.surfaces.Count - 1;
            if (last >= 0 && ReferenceEquals(graph.surfaces[last].Anchor, landing.surface))
            {
                var span = graph.surfaces[last];
                span.Add(landing.local);
                graph.surfaces[last] = span;
            }
            else graph.surfaces.Add(new SurfaceSpan(landing, id));
            var cell = Cell(point);
            if (!graph.cells.TryGetValue(cell, out var list)) graph.cells[cell] = list = new List<int>();
            list.Add(id);
            graph.minY = Mathf.Min(graph.minY, point.y);
            graph.maxY = Mathf.Max(graph.maxY, point.y);
        }
        static readonly List<Vector3> geometryScratch=new(64);
        static readonly List<CastleBotLanding> destinationRanks=new(25);
        public static Vector3 ChooseDestination(CastleBotBrain bot,int trip)
        {
            using var measurement = DJBotDestinationMarker.Auto();
            var graph=Geometry(bot.Population.Session.world);var p=bot.Personality;var feet=bot.transform.position;
            Vector3 bearing=Quaternion.Euler(0,trip*137.508f,0)*bot.WanderDirection;
            if (graph.nodes.Count == 0) return feet + bearing * 5;
            float fraction=Mathf.Repeat(bot.Seed*.173f+trip*.618034f,1);
            float targetY=Mathf.Lerp(feet.y,Mathf.Lerp(graph.minY,graph.maxY,fraction),p.verticalVariety);
            var ranked=destinationRanks;
            ranked.Clear();
            float tripUpper = (Mathf.Abs(bearing.x) + Mathf.Abs(bearing.z)) * 2 +
                Mathf.Max(0,16 * .025f * p.exploration) + .01f;
            foreach (var span in graph.surfaces)
            {
                var surface = span.Anchor;
                if (!surface || !surface.gameObject.activeInHierarchy) continue;
                var matrix = surface.localToWorldMatrix;
                if (ranked.Count == 24 && span.End - span.First >= MinimumSurfacePruneSamples &&
                    span.TryWorldY(matrix, out float minY, out float maxY))
                {
                    float vertical = Mathf.Max(0, Mathf.Max(minY - targetY, targetY - maxY));
                    // If all samples fail the existing score prefilter, keep the full graph order without visiting them.
                    if (tripUpper - vertical * .45f < ranked[23].score - .0001f) continue;
                }
                for (int index = span.First; index < span.End; index++)
                {
                    var node = graph.nodes[index];
                    var point = matrix.MultiplyPoint3x4(node.local);
                    var offset = point - feet;
                    float distance = offset.magnitude;
                    if (distance < 3) continue;
                    offset.y = 0;
                    var candidate=node;
                    candidate.score=-Mathf.Abs(point.y-targetY)*.45f+Vector3.Dot(offset.normalized,bearing)*2;
                    float exploration=Mathf.Min(16,distance)*.025f*p.exploration;
                    if(ranked.Count==24&&candidate.score+exploration<ranked[23].score-.0001f)continue;
                    candidate.score-=bot.Population.ThreatCost(point)*(1+p.survivalPriority)+bot.RevisitCost(node.body);
                    candidate.score+=exploration;
                    if(ranked.Count==24&&candidate.score<=ranked[23].score)continue;
                    int insert=ranked.Count;
                    while(insert>0&&candidate.score>ranked[insert-1].score)insert--;
                    ranked.Insert(insert,candidate);
                    if(ranked.Count>24)ranked.RemoveAt(24);
                }
            }
            for(int i=0;i<Mathf.Min(24,ranked.Count);i++)if(CastleBotNavigation.Landing(bot.Motor,ranked[i].Point,out _))return ranked[i].Point;
            return feet+bearing*5;
        }
        public static bool RecoveryStage(CastleBotBrain bot,Vector3 destination,List<Vector3> recent,out Vector3 stage)
        {
            stage=default;if(!BotPlanningBudget.TrySense(bot.PlanningOwner,bot.Population.Bots.Count))return false;
            var graph=Geometry(bot.Population.Session.world);var feet=bot.transform.position;
            using var candidateLease = ListPool<CastleBotLanding>.Get(out var candidates);
            float maximumRise = bot.Motor.jumpHeight + bot.Motor.vaultMaxRise - .15f;
            float maximumDistance = Mathf.Clamp(bot.Population.Session.world.PlayableBounds.size.magnitude * .6f, 30, 80);
            foreach(var node in graph.nodes)
            {
                var p=node.Point;float rise=p.y-feet.y;float distance=Vector3.ProjectOnPlane(p-feet,Vector3.up).magnitude;
                if(rise<.6f||rise>maximumRise||distance<3||distance>maximumDistance)continue;
                bool visited=false;foreach(var old in recent)if((old-p).sqrMagnitude<9){visited=true;break;}if(visited)continue;
                var candidate=node;candidate.score=distance+Vector3.ProjectOnPlane(destination-p,Vector3.up).magnitude;candidates.Add(candidate);
            }
            candidates.Sort((a,b)=>a.score.CompareTo(b.score));
            int tested=0,inspected=0;
            foreach(var candidate in candidates)
            {
                if(inspected++>=2048||tested>=32)break;var p=candidate.Point;
                if(!BotTraversalCache.Landing(bot.Motor,p)||Physics.Raycast(p+Vector3.up*.15f,Vector3.up,8,CastleBotNavigation.QueryMask,QueryTriggerInteraction.Ignore))continue;
                tested++;
                // Open consecutive steps distinguish an ascending approach from another roof.
                var cell=Cell(p);bool ascending=false;
                for(int x=-1;x<=1&&!ascending;x++)for(int y=0;y<=1&&!ascending;y++)for(int z=-1;z<=1&&!ascending;z++)
                {
                    if(!graph.cells.TryGetValue(cell+new Vector3Int(x,y,z),out var indices))continue;
                    foreach(int index in indices)
                    {
                        var q=graph.nodes[index].Point;float rise=q.y-p.y;
                        if(rise<.8f||rise>2.5f||Vector3.ProjectOnPlane(q-p,Vector3.up).sqrMagnitude>12||!BotTraversalCache.Landing(bot.Motor,q))continue;
                        if(Physics.Raycast(q+Vector3.up*.15f,Vector3.up,6,CastleBotNavigation.QueryMask,QueryTriggerInteraction.Ignore))continue;
                        if(CastleBotNavigation.TryLink(bot.Motor,p,q,out _,out _)){ascending=true;break;}
                    }
                }
                if(ascending&&(!bot.Motor.CarryingFlag||AscendingCorridor(bot,graph,p,destination))){stage=p;bot.RecoveryDiagnostics="candidates="+candidates.Count+" inspected="+inspected+" open="+tested+" stage="+stage;return true;}
            }
            bot.RecoveryDiagnostics="candidates="+candidates.Count+" inspected="+inspected+" open="+tested+" no ascending stage";
            return false;
        }
        static bool AscendingCorridor(CastleBotBrain bot,Snapshot graph,Vector3 start,Vector3 destination)
        {
            var cursor=start;float required=Mathf.Min(destination.y-.2f,start.y+5.5f);
            using var optionLease = ListPool<CastleBotLanding>.Get(out var options);
            for(int step=0;step<3;step++)
            {
                options.Clear();var cell=Cell(cursor);
                float before=Vector3.ProjectOnPlane(destination-cursor,Vector3.up).magnitude;
                for(int x=-1;x<=1;x++)for(int y=0;y<=1;y++)for(int z=-1;z<=1;z++)
                {
                    if(!graph.cells.TryGetValue(cell+new Vector3Int(x,y,z),out var indices))continue;
                    foreach(int index in indices)
                    {
                        var node=graph.nodes[index];var q=node.Point;float rise=q.y-cursor.y;
                        if(rise<.8f||rise>2.5f||Vector3.ProjectOnPlane(q-cursor,Vector3.up).sqrMagnitude>12)continue;
                        float after=Vector3.ProjectOnPlane(destination-q,Vector3.up).magnitude;
                        if(before>12&&after>before+.5f)continue;
                        node.score=after+Vector3.Distance(cursor,q)*.1f;options.Add(node);
                    }
                }
                options.Sort((a,b)=>a.score.CompareTo(b.score));bool advanced=false;int inspected=0;
                foreach(var node in options)
                {
                    if(inspected++>=16)break;var q=node.Point;
                    if(!BotTraversalCache.Landing(bot.Motor,q)||Physics.Raycast(q+Vector3.up*.15f,Vector3.up,6,CastleBotNavigation.QueryMask,QueryTriggerInteraction.Ignore))continue;
                    if(!BotTraversalCache.TryLink(bot.Motor,cursor,q,out _,out _))continue;
                    cursor=q;advanced=true;break;
                }
                if(!advanced)return false;
                if(cursor.y>=required)return true;
            }
            return false;
        }
        struct DepartureLaunch
        {
            public Vector3 point;
            public float feetPenalty, landingDistanceSquared, score;

            public DepartureLaunch(Vector3 point, float feetDistanceSquared)
            {
                this.point = point;
                feetPenalty = feetDistanceSquared * .28f;
                landingDistanceSquared = 0;
                score = 0;
            }
        }
        static readonly System.Comparison<DepartureLaunch> byLaunchScore = (a,b) => a.score.CompareTo(b.score);
        public static bool DepartureStage(CastleBotBrain bot,Vector3 destination,out Vector3 stage)
            => DepartureStage(bot,destination,out stage,out _,out _);
        public static bool DepartureStage(CastleBotBrain bot,Vector3 destination,out Vector3 stage,out Vector3 approach,out CastleBotRoute traversal)
        {
            stage=default;approach=default;traversal=CastleBotRoute.Walk;
            var graph=Geometry(bot.Population.Session.world);var feet=bot.transform.position;
            var toward=Vector3.ProjectOnPlane(destination-feet,Vector3.up).normalized;
            if(toward.sqrMagnitude>.01f&&feet.y-destination.y<8)
            {
                for(int bearing=0;bearing<5;bearing++)for(int length=0;length<4;length++)
                {
                    float angle=bearing==0?0:(bearing%2==0?1:-1)*((bearing+1)/2)*40;
                    var direction=Quaternion.Euler(0,angle,0)*toward;
                    var probe=feet+direction*(3+length*2);
                    if(!CastleBotNavigation.Ground(probe+Vector3.up*.4f,CastleBotNavigation.MaximumDrop(bot.Motor)+.5f,out var floor))continue;
                    if(!bot.Motor.HasWalkableIsland&&floor.collider.gameObject.layer!=Layers.Block&&
                        !Climbables.TryGet(floor.collider,out _))continue;
                    float drop=feet.y-floor.point.y;
                    if(drop<.5f||drop>CastleBotNavigation.MaximumDrop(bot.Motor)||!CastleBotNavigation.Room(bot.Motor,floor.point+Vector3.up*.04f))continue;
                    for(int launch=0;launch<4;launch++)
                    {
                        var start=feet+direction*launch;
                        if(!CastleBotNavigation.Ground(start+Vector3.up*.3f,.6f,out var top)||Mathf.Abs(top.point.y-feet.y)>.2f||!CastleBotNavigation.Walkable(bot.Motor,feet,top.point))continue;
                        if(!CastleBotNavigation.TryLink(bot.Motor,top.point,floor.point,out var route,out _))continue;
                        stage=floor.point;approach=top.point;traversal=route;bot.RecoveryDiagnostics="departure terrain: "+approach+" -> "+stage;return true;
                    }
                }
            }
            using var lowerLease = ListPool<CastleBotLanding>.Get(out var lower);
            float maximumDrop=CastleBotNavigation.MaximumDrop(bot.Motor,true);
            foreach (var span in graph.surfaces)
            {
                // Invalid anchors still take the existing node-by-node path.
                if (span.End - span.First >= MinimumSurfacePruneSamples && span.Anchor &&
                    span.TryWorldY(span.Anchor.localToWorldMatrix, out float minY, out float maxY) &&
                    (feet.y - minY < .6f || feet.y - maxY > maximumDrop || maxY < destination.y - 8))
                    continue;
                for (int index = span.First; index < span.End; index++)
                {
                    var node = graph.nodes[index];
                    var p=node.Point;float drop=feet.y-p.y;
                    if(drop<.6f||drop>maximumDrop||p.y<destination.y-8||
                        Vector3.ProjectOnPlane(p-feet,Vector3.up).sqrMagnitude>20*20)continue;
                    var candidate=node;candidate.score=Vector3.Distance(p,destination)*.7f+Vector3.Distance(feet,p)*.1f;
                    lower.Add(candidate);
                }
            }
            lower.Sort((a,b)=>a.score.CompareTo(b.score));
            using var launchLease = ListPool<DepartureLaunch>.Get(out var launchPoints);
            launchPoints.Add(new DepartureLaunch(feet, 0));
            var feetCell=Cell(feet);
            for(int x=-3;x<=3;x++)for(int y=-1;y<=1;y++)for(int z=-3;z<=3;z++)
            {
                if(!graph.cells.TryGetValue(feetCell+new Vector3Int(x,y,z),out var nodes))continue;
                foreach(int index in nodes)
                {
                    var p=graph.nodes[index].Point;
                    float feetDistanceSquared=(p-feet).sqrMagnitude;
                    if(Mathf.Abs(p.y-feet.y)>.25f||feetDistanceSquared>64||feetDistanceSquared<.06f)continue;
                    launchPoints.Add(new DepartureLaunch(p, feetDistanceSquared));
                }
            }
            int links=0;
            using var inspectedLease = ListPool<Vector3>.Get(out var inspected);
            int candidatesChecked=0;
            foreach(var candidate in lower)
            {
                if(links>=48||inspected.Count>=24||candidatesChecked++>=384)break;
                var end=candidate.Point;
                if(inspected.Exists(point=>(point-end).sqrMagnitude<.8f)||
                    !BotTraversalCache.Landing(bot.Motor,end))continue;
                inspected.Add(end);
                float fall=feet.y-end.y;
                float range=Mathf.Min(14,bot.Motor.EffectiveWalkSpeed*(Mathf.Sqrt(2*fall/bot.Motor.gravity)+.48f));
                for(int i=0;i<launchPoints.Count;i++)
                {
                    var launch=launchPoints[i];
                    launch.landingDistanceSquared=Vector3.ProjectOnPlane(launch.point-end,Vector3.up).sqrMagnitude;
                    launch.score=launch.landingDistanceSquared+launch.feetPenalty;
                    launchPoints[i]=launch;
                }
                launchPoints.Sort(byLaunchScore);
                int forLanding=0;
                float rangeSquared=range*range;
                foreach(var launch in launchPoints)
                {
                    if(launch.landingDistanceSquared>rangeSquared)continue;
                    var start=launch.point;
                    if(start!=feet&&(!BotTraversalCache.Landing(bot.Motor,start)||
                        !CastleBotNavigation.Walkable(bot.Motor,feet,start)))continue;
                    links++;
                    if(BotTraversalCache.TryLink(bot.Motor,start,end,out var route,out _))
                    {
                        stage=end;approach=start;traversal=route;
                        bot.RecoveryDiagnostics="departure: "+start+" -> "+end+" via "+route;
                        return true;
                    }
                    if(++forLanding>=6||links>=48)break;
                }
            }
            bot.RecoveryDiagnostics="departure: no route; lower="+lower.Count+" inspected="+inspected.Count+" links="+links;
            return false;
        }
        struct SearchNode {public float cost;public int parent;public CastleBotRoute route;}
        struct Candidate {public int id;public float priority,distanceSquared;public bool extendedDescent;}
        readonly CastleBotBrain bot;
        Snapshot graph;
        Vector3 start,destination;
        readonly Dictionary<int,SearchNode> discovered=new Dictionary<int,SearchNode>();
        readonly Dictionary<int,bool> validity=new Dictionary<int,bool>();
        readonly List<int> open=new List<int>();
        readonly HashSet<int> closed=new HashSet<int>();
        readonly List<Candidate> neighbors=new List<Candidate>();
        readonly List<Candidate> localNeighbors=new List<Candidate>(12);
        readonly List<Candidate> descentNeighbors=new List<Candidate>(6);
        static readonly System.Comparison<Candidate> byPriority = (a,b) => a.priority.CompareTo(b.priority);
        static readonly IComparer<Candidate> byDistance = Comparer<Candidate>.Create((a,b) => a.distanceSquared.CompareTo(b.distanceSquared));
        int expanding,neighborCursor,best,escapeBest,descentBest,expanded,checkedEdges;
        float escapeScore;
        float bestDistance, descentProgress;
        public float StartedAt { get; private set; }
        public float Age => Time.time - StartedAt;
        bool haveExpansion;
        public bool Complete {get;private set;}
        internal bool PreserveSearchStart => searchingFloor || graph.staticCursor > 0 &&
            (graph.bodies.Count == 0 || bot.HasDirectedJourney);
        public string Diagnostics=>"floorProbes="+floorProbes+" expanded="+expanded+" checked="+checkedEdges+" best="+(best>=0?Point(best).ToString():"none")+" escape="+(escapeBest>=0?Point(escapeBest).ToString():"none")+" descent="+(descentBest>=0?Point(descentBest).ToString():"none")+" result="+Result.Count;
        public readonly List<CastleBotLanding> Result=new List<CastleBotLanding>();
        public CastleBotJourneyPlanner(CastleBotBrain bot,Vector3 destination) : this(bot) => Begin(destination);
        internal CastleBotJourneyPlanner(CastleBotBrain bot) => this.bot=bot;
        internal void Release()
        {
            // Drop the old world and its landing transforms as soon as a search ends.
            graph=null;
            floorNodes?.Clear();
            searchingFloor = false;
            Result.Clear();
        }
        internal void Begin(Vector3 destination, bool searchLevelFloor = false)
        {
            discovered.Clear();validity.Clear();open.Clear();closed.Clear();
            neighbors.Clear();localNeighbors.Clear();descentNeighbors.Clear();
            expanding=best=escapeBest=descentBest=-1;
            expanded=checkedEdges=neighborCursor=0;
            haveExpansion=Complete=false;
            escapeScore=float.PositiveInfinity;
            descentProgress=2.5f;
            StartedAt=Time.time;
            this.destination=destination;start=bot.transform.position;graph=Geometry(bot.Population.Session.world);
            BeginFloorSearch(searchLevelFloor);
            bestDistance=Heuristic(start);discovered[-1]=new SearchNode{parent=-1};open.Add(-1);
        }
        struct FloorNode
        {
            public Vector2Int cell;
            public CastleBotLanding landing;
            public int parent;
            public float distance;
        }

        static readonly Vector2Int[] floorSteps = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        List<FloorNode> floorNodes;
        List<int> floorOpen;
        HashSet<Vector2Int> floorReached;
        Vector3 floorRight, floorForward;
        int floorExpanding, floorStep, floorProbes;
        bool searchingFloor, steppingAcrossFloor;
        float nextFloorSearch, floorStartDistance;

        void BeginFloorSearch(bool requested)
        {
            floorProbes = 0;
            var surface = bot.Motor.StandingSurface;
            var offset = destination - start;
            searchingFloor = requested && surface && bot.Motor.Grounded && Time.time >= nextFloorSearch &&
                Mathf.Abs(offset.y) <= .15f && offset.sqrMagnitude >= 4;
            if (!searchingFloor) return;
            steppingAcrossFloor = offset.sqrMagnitude > 225;
            if (steppingAcrossFloor)
            {
                // A distant goal on the same broad support can be approached in local walking segments.
                // Bounds only admit the search. Each executed step still requires a walkable floor link.
                var bounds = surface.bounds;
                if (!bounds.Contains(new Vector3(destination.x, bounds.center.y, destination.z)))
                {
                    searchingFloor = false;
                    return;
                }
            }
            floorStartDistance = offset.magnitude;
            floorRight = Vector3.ProjectOnPlane(surface.transform.right, Vector3.up).normalized;
            if (floorRight.sqrMagnitude < .9f) floorRight = Vector3.right;
            floorForward = Vector3.Cross(floorRight, Vector3.up);
            floorNodes ??= new List<FloorNode>();
            floorOpen ??= new List<int>();
            floorReached ??= new HashSet<Vector2Int>();
            floorNodes.Clear(); floorOpen.Clear(); floorReached.Clear();
            floorNodes.Add(new FloorNode { parent = -1 });
            floorOpen.Add(0);
            floorReached.Add(Vector2Int.zero);
            floorExpanding = -1;
            nextFloorSearch = Time.time + 2;
        }

        static readonly ProfilerMarker FloorSearchMarker = new("DJ.Bot.FloorSearch");

        bool AdvanceFloorSearch(int budget)
        {
            using var measurement = FloorSearchMarker.Auto();
            const float spacing = 1.25f;
            for (int i = 0; i < budget; i++)
            {
                if (Age > 1.4f || floorProbes >= 220 ||
                    (floorExpanding < 0 && floorOpen.Count == 0))
                {
                    searchingFloor = false;
                    return false;
                }
                if (!BotPlanningBudget.TryEdge(bot.PlanningOwner, bot.Population.PlanningCount)) return true;
                if (floorExpanding < 0)
                {
                    int bestIndex = 0;
                    float bestCost = float.PositiveInfinity;
                    for (int j = 0; j < floorOpen.Count; j++)
                    {
                        var n = floorNodes[floorOpen[j]];
                        var feet = n.parent < 0 ? start : n.landing.Point;
                        float cost = n.distance + 1.5f * Vector3.Distance(feet, destination);
                        if (cost < bestCost) { bestCost = cost; bestIndex = j; }
                    }
                    floorExpanding = floorOpen[bestIndex];
                    floorOpen.RemoveAt(bestIndex);
                    floorStep = -1;
                }
                int parent = floorExpanding;
                var node = floorNodes[parent];
                var from = node.parent < 0 ? start : node.landing.Point;
                if (floorStep < 0)
                {
                    floorStep = 0;
                    if (parent == 0) continue;
                    float remaining = Vector3.Distance(from, destination);
                    if (remaining <= 6)
                    {
                        floorProbes++;
                        if (!FloorLink(from, destination, out var end)) continue;
                        Result.Add(end);
                    }
                    else if (!steppingAcrossFloor || remaining + 8 > floorStartDistance)
                        continue;
                    while (parent > 0)
                    {
                        node = floorNodes[parent];
                        Result.Add(node.landing);
                        parent = node.parent;
                    }
                    Result.Reverse();
                    Complete = true;
                    return true;
                }
                var cell = node.cell + floorSteps[floorStep++];
                if (floorStep == floorSteps.Length) floorExpanding = -1;
                if (floorReached.Contains(cell)) continue;
                floorProbes++;
                var point = start + spacing * (floorRight * cell.x + floorForward * cell.y);
                if (!FloorLink(from, point, out var next)) continue;
                floorReached.Add(cell);
                floorOpen.Add(floorNodes.Count);
                floorNodes.Add(new FloorNode { cell = cell, landing = next, parent = parent, distance = node.distance + spacing });
            }
            return true;
        }

        bool FloorLink(Vector3 from, Vector3 to, out CastleBotLanding landing)
        {
            landing = default;
            if (!CastleBotNavigation.Landing(bot.Motor, to, out var hit) ||
                !bot.RouteHazardAcceptable(from, hit.point) ||
                !CastleBotNavigation.Walkable(bot.Motor, from, hit.point)) return false;
            landing = CastleBotLanding.FromHit(hit);
            return true;
        }

        float Heuristic(Vector3 p)
        {var delta=p-destination;return Vector3.ProjectOnPlane(delta,Vector3.up).magnitude*.3f+Mathf.Abs(delta.y)*.5f;}
        float HorizontalRemaining(Vector3 p)
            => Vector3.ProjectOnPlane(destination-p,Vector3.up).magnitude;
        Vector3 Point(int id)=>id<0?start:graph.nodes[id].Point;
        bool Valid(int id)
        {
            if(validity.TryGetValue(id,out bool valid))return valid;
            var node=graph.nodes[id];valid=node.surface&&node.surface.gameObject.activeInHierarchy&&(!node.body||node.body.isKinematic||node.body.linearVelocity.sqrMagnitude<2.25f)&&BotTraversalCache.Landing(bot.Motor,node);
            validity[id]=valid;return valid;
        }
        void Neighbors(int id)
        {
            using var measurement=NeighborsMarker.Auto();
            neighbors.Clear();localNeighbors.Clear();descentNeighbors.Clear();neighborCursor=0;var p=Point(id);var cell=Cell(p);
            float v=Mathf.Sqrt(2*bot.Motor.gravity*bot.Motor.jumpHeight);
            float range=Mathf.Clamp(bot.Motor.EffectiveWalkSpeed*v*2/bot.Motor.gravity+bot.Motor.vaultReach,2,7);
            int ordinaryCells=Mathf.CeilToInt(range/3);
            bool searchDescents=false;
            if(bot.HasDirectedJourney && range<7)
            {
                float horizontalRemaining=HorizontalRemaining(p);
                searchDescents=horizontalRemaining>7 || destination.y-p.y>3 && horizontalRemaining>4.5f;
            }
            int cells=searchDescents?3:ordinaryCells;
            float maximumDrop=CastleBotNavigation.MaximumDrop(bot.Motor);
            float maximumRise=Mathf.Max(.1f+bot.Motor.jumpHeight+bot.Motor.vaultMaxRise,bot.Motor.climbSpeed*bot.Motor.climbGripSeconds*.65f);
            int downCells = Mathf.CeilToInt(maximumDrop / 3);
            int upCells = Mathf.CeilToInt(maximumRise / 3);
            for(int x=-cells;x<=cells;x++)for(int y=-downCells;y<=upCells;y++)for(int z=-cells;z<=cells;z++)
            {
                if (y>0 && (Mathf.Abs(x)>ordinaryCells || Mathf.Abs(z)>ordinaryCells))continue;
                if(!graph.cells.TryGetValue(cell+new Vector3Int(x,y,z),out var list))continue;
                foreach(int next in list)
                {
                    if(next==id||closed.Contains(next))continue;var point=graph.nodes[next].Point;var delta=point-p;
                    float horizontal=Vector3.ProjectOnPlane(delta,Vector3.up).sqrMagnitude;
                    if(delta.y>maximumRise||delta.y< -maximumDrop||delta.sqrMagnitude<.08f)continue;
                    if(horizontal>range*range)
                    {
                        // A walk-off can use approach runway before the fall, unlike a level jump.
                        if(!searchDescents || delta.y>-.6f || horizontal>49)continue;
                        float score=HorizontalRemaining(point)+delta.magnitude*.1f+bot.RevisitCost(graph.nodes[next].body);
                        int at=0;
                        while(at<descentNeighbors.Count && descentNeighbors[at].priority<score)at++;
                        if(at<6)
                        {
                            if(descentNeighbors.Count==6)descentNeighbors.RemoveAt(5);
                            descentNeighbors.Insert(at,new Candidate{id=next,priority=score,extendedDescent=true});
                        }
                        continue;
                    }
                    float priority=Heuristic(point)+delta.magnitude*.1f+bot.RevisitCost(graph.nodes[next].body)*.2f;
                    neighbors.Add(new Candidate{id=next,priority=priority,distanceSquared=delta.sqrMagnitude});
                }
            }
            neighbors.Sort(byPriority);
            // Keep several nearby stepping stones, not just nodes nearer the destination.
            // Otherwise a required sideways/backwards step would be pruned at every corner.
            int nearbyLimit=12-descentNeighbors.Count;
            if(neighbors.Count>36+nearbyLimit)
            {
                // The best-priority candidates are already retained. Reserve capacity
                // for nearby alternatives that fell outside that set.
                for (int i = 36; i < neighbors.Count; i++)
                {
                    var candidate = neighbors[i];
                    int at = localNeighbors.BinarySearch(candidate, byDistance);
                    if (at < 0) at = ~at;
                    if (at >= nearbyLimit) continue;
                    if (localNeighbors.Count == nearbyLimit) localNeighbors.RemoveAt(nearbyLimit-1);
                    localNeighbors.Insert(at, candidate);
                }
                neighbors.RemoveRange(36, neighbors.Count - 36);
                neighbors.AddRange(localNeighbors);
            }
            if(descentNeighbors.Count>0)neighbors.InsertRange(Mathf.Min(12,neighbors.Count),descentNeighbors);
        }
        public void Advance(int edgeBudget=12)
        {
            BotPlanningBudget.BeginWork(bot.PlanningOwner, BotPlanningBudget.WorkKind.SearchAdvance);
            try { AdvanceWork(edgeBudget); }
            finally { BotPlanningBudget.EndWork(); }
        }
        void AdvanceWork(int edgeBudget)
        {
            if(Complete)return;
            if (!ReferenceEquals(graph.generator, bot.Population.Session.world) ||
                ((graph.generator as ISyncedWorld)?.Revision ?? 0) != graph.revision)
            {
                Complete = true;
                return;
            }
            if (searchingFloor && AdvanceFloorSearch(edgeBudget)) return;
            if(Age>2){Finish();return;}
            int validations=0,operations=0;
            int owner = bot.PlanningOwner;
            int population = bot.Population.PlanningCount;
            while(validations<edgeBudget&&operations++<64)
            {
                if(!haveExpansion)
                {
                    if(open.Count==0||expanded>=48||checkedEdges>=256){Finish();return;}
                    // Ranking dense cells consumes frame time even before the
                    // first physics probe. Admit that work through the same queue.
                    if (!BotPlanningBudget.TryEdge(owner, population)) return;
                    validations++;
                    int selected=0;float score=float.PositiveInfinity;
                    for(int i=0;i<open.Count;i++){int key=open[i];float s=discovered[key].cost+Heuristic(Point(key));if(s<score){score=s;selected=i;}}
                    expanding=open[selected];open.RemoveAt(selected);if(closed.Contains(expanding))continue;closed.Add(expanding);expanded++;
                    float progressScore=Heuristic(Point(expanding));
                    if(expanding>=0&&progressScore<bestDistance-.2f){best=expanding;bestDistance=progressScore;}
                    if(expanding>=0&&Vector3.Distance(Point(expanding),destination)<1){Finish();return;}
                    Neighbors(expanding);haveExpansion=true;
                }
                if(neighborCursor>=neighbors.Count){haveExpansion=false;continue;}
                if (!BotPlanningBudget.TryEdge(owner, population)) return;
                var candidate=neighbors[neighborCursor++];
                int next=candidate.id;validations++;
                if(!Valid(next))continue;
                var from=Point(expanding);var to=Point(next);
                float drop=from.y-to.y;
                if(drop>CastleBotNavigation.MaximumDrop(bot.Motor))continue;
                // Blocked/covered surface samples must not consume the entire
                // route-search budget before real stepping stones are tested.
                checkedEdges++;
                CastleBotRoute kind;bool linked;
                // The bot may move on a local fallback while this search runs.
                // Every edge must use its recorded source, including the root.
                linked=BotTraversalCache.TryLink(bot.Motor,from,to,out kind,out _);
                if(!linked&&expanding<0&&Vector3.Distance(bot.transform.position,start)<.15f)
                    linked=CastleBotNavigation.Route(bot.Motor,to,bot.Abilities,out kind);
                if (!linked || kind == CastleBotRoute.Climb && bot.IsCoolingClimb(from, graph.nodes[next]) ||
                    !bot.RouteHazardAcceptable(from, to)) continue;
                float cost=discovered[expanding].cost+Vector3.Distance(from,to)*.15f+.15f;
                if(kind!=CastleBotRoute.Walk)cost+=.3f+(1-bot.Personality.bravery)*.3f;
                cost+=bot.Population.Crowding(to,bot)*.5f;
                cost+=bot.Population.ThreatCost(to)*(1+bot.Personality.survivalPriority)+bot.RevisitCost(graph.nodes[next].body)*.2f+bot.RecentStopCost(to)*.6f;
                if(discovered.TryGetValue(next,out var previous)&&previous.cost<=cost)continue;
                discovered[next]=new SearchNode{parent=expanding,cost=cost,route=kind};if(!open.Contains(next))open.Add(next);
                if(candidate.extendedDescent && kind==CastleBotRoute.Drop)
                {
                    float progress=HorizontalRemaining(start)-HorizontalRemaining(to)-bot.RecentStopCost(to);
                    if(progress>descentProgress){descentBest=next;descentProgress=progress;}
                }
                // A useful partial route is preferable to standing still waiting for a
                // full trip across many storeys to fit in one bounded search.
                float h=Heuristic(to);if(h<bestDistance-.2f){best=next;bestDistance=h;}
                // Some routes first descend or circle away to reach the next staircase.
                // Keep a real, safe alternative rather than demanding immediate height progress.
                if(!CurrentSupport(graph.nodes[next])&&Vector3.Distance(to,start)>1)
                {
                    float alternative=h+bot.RevisitCost(graph.nodes[next].body)*4+bot.RecentStopCost(to)*6;
                    if(alternative<escapeScore){escapeScore=alternative;escapeBest=next;}
                }
            }
            if(checkedEdges>=256)Finish();
        }
        bool CurrentSupport(CastleBotLanding landing) => landing.body
            ? landing.body == bot.Motor.StandingBody
            : bot.Motor.StandingSurface && landing.surface == bot.Motor.StandingSurface.transform;
        void Finish()
        {
            Complete=true;
            if(descentBest>=0)
            {
                float rise=destination.y-start.y;
                float previousDistance=HorizontalRemaining(start);
                float afterDrop=HorizontalRemaining(Point(descentBest));
                bool lateralApproach=Mathf.Abs(rise)<=3 || rise>0 && previousDistance>=Mathf.Max(12,rise*1.5f);
                // A checked drop to the foot of an ascent may be useful even close to the destination in plan.
                bool reachesAscent=rise>3 && previousDistance>4.5f && afterDrop<=3.2f;
                if((lateralApproach||reachesAscent) && (best<0 || afterDrop+.5f<HorizontalRemaining(Point(best))))
                    best=descentBest;
            }
            if(escapeBest>=0&&(best<0||CurrentSupport(graph.nodes[best])&&Vector3.Distance(Point(best),start)<2))best=escapeBest;
            if(best<0)return;
            int node=best,guard=0;
            while(node>=0&&guard++<64)
            {var landing=graph.nodes[node];var state=discovered[node];landing.route=state.route;Result.Add(landing);node=state.parent;}
            Result.Reverse();
        }
    }
}
