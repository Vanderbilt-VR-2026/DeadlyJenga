using System.Collections.Generic;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    public class CastleGenerator : MonoBehaviour, IWorldQuery, ISyncedWorld, IMapFootprint, IRebuildable, ITraversalCollisionWorld
    {
        public CastleSettings settings = new CastleSettings();
        public GameObject blockPrefab;
        public Material cornerMaterial, wallMaterial, keepMaterial;
        [SerializeField] Material shrineMudMaterial;
        [SerializeField] Material goldMaterial, aquaMaterial;
        [SerializeField] Material timberMaterial, terracottaMaterial;
        public Transform foundation;
        public bool generateOnStart = true;
        [Tooltip("Keep this map empty when rebuilding or synchronizing its layout.")]
        public bool environmentOnly;
        [Tooltip("Optional magnetic draft layout. Leave empty for the existing castle.")]
        public MagneticDraftMap magneticMap;
        public float mass = 40;
        [Tooltip("Experimental shared groups for naturally sleeping blocks. Disabled by default: current Editor measurements regress overall frame time.")]
        public bool groupRestingBlocks;
        [Min(1)] public int physicsGroupThreshold = 1500;
        // Measurement switch: false restores the old awake start on Walled Castle.
        public static bool RestWalledCastleAtSpawn = true;
        // Walled Castle profile contrast. Keep off until moving traversal and peer checks pass.
        public static bool ProbeWalledOriginalTraversal;
        bool walledOriginalTraversal, ownsWalledCollision, previousWalledCollisionIgnore;
        MagneticStructure breakawaySupports;
        public CastlePhysicsGroups PhysicsGroups { get; private set; }
        [Header("Debris cleanup")]
        public bool sinkDisplacedDebris = true, shatterHeavyImpacts = true;
        public bool visualFastDebris = true;
        [Min(.1f)] public float debrisSinkSpeed = 2;
        [Min(8)] public float shatterImpactSpeed = 18;
        [Min(12)] public float visualDebrisSpeed = 20;
        [Min(20)] public float visualDebrisAcceleration = 180;
        public CastleDebris Debris { get; private set; }
        public readonly List<Rigidbody> Bodies = new List<Rigidbody>();
        [SerializeField, HideInInspector] Transform generatedRoot;
        public float LastBuildMilliseconds { get; private set; }
        public int Revision { get; private set; }
        // Set when the Blender Needlefrost castle was imported instead of the live layout (validation only).
        public NeedlefrostBlenderCastle BlenderCastle { get; private set; }
        public bool UsesOriginalColliders => BlenderCastle != null || walledOriginalTraversal;
        bool UseBlenderCastle => NeedlefrostBlenderCastle.Enabled && !environmentOnly && !magneticMap && settings.layoutPreset == NeedlefrostLayout.Preset;

        [Header("World")]
        public float waterHeight = .08f;
        [Tooltip("Anything that can be eliminated is eliminated below this height.")]
        public float oceanKillHeight = -6;
        [Tooltip("Optional playable area. Use an enabled trigger BoxCollider. Otherwise the castle layout supplies the area.")]
        public BoxCollider playableArea;
        static readonly ProfilerMarker WaterContactMarker = new("DJ.CastleWaterContact");
        static readonly ProfilerMarker OceanEliminationMarker = new("DJ.CastleOceanElimination");
        readonly Collider[] fallen = new Collider[256];
        readonly Collider[] curatedSpawnClearance = new Collider[24];
        static readonly Vector3[] CuratedSpawns = {
            new(-36,.48f,-12),new(36,.48f,12),new(-36,.48f,12),new(36,.48f,-12),
            new(-36,.48f,-26),new(36,.48f,26),new(0,.48f,-28),new(0,.48f,28)
        };
        int curatedSpawnCursor;
        // Twin Caldera spawn spreading: ranked clear landings, the spaced ones, and whose turn is next.
        const float CalderaSpawnSpacing = 9f;
        readonly List<(float score, Vector3 feet)> calderaLandings = new();
        readonly List<Vector3> calderaSpread = new();
        int calderaSpawnCursor;
        bool CuratedCtf => !magneticMap && !environmentOnly && settings.layoutPreset == "ctf";
        float nextKillCheck;
        int debrisCursor;
        readonly Dictionary<Rigidbody, (float linear, float angular)> dryDamping = new();
        const float WaterLinearDrag = 3.2f, WaterAngularDrag = 2.2f;
        const float EntrySpeed = .85f, EntryDepth = .025f, RetireDepth = 3f;
        const int WaterGroundMask = ~((1 << Layers.Block) | (1 << Layers.Survivor) | (1 << Layers.Surface));
        public static bool ProbeWalledWaterBatch, VerifyWalledWaterBatch;
        public int WaterShieldBatchRaycasts { get; private set; }
        public int WaterShieldProbeComparisons { get; private set; }
        public int WaterShieldProbeMismatches { get; private set; }
        public int WaterShieldProbeClearRays { get; private set; }
        public int WaterShieldProbeGroundRays { get; private set; }
        static readonly ProfilerMarker WaterShieldBatchMarker = new("DJ.CastleWaterShieldBatch");
        readonly List<WaterContact> pendingWater = new();
        NativeArray<RaycastCommand> waterCommands;
        NativeArray<RaycastHit> waterResults;
        int waterRayCount, waterProbeOffset;

        struct WaterContact
        {
            public Rigidbody body;
            public Vector3 velocity;
            public float water, gap, top;
            public int ray;
            public bool wet, restoreOnly;
        }

        void UpdateBlockWaterContact()
        {
            if (Services.Session is IWorldAuthority authority && !authority.HasWorldAuthority) return;
            float step = Time.fixedDeltaTime;
            float gravityY = Physics.gravity.y;
            // Water writes affect only the Block layer here; the shield query excludes it.
            // Keep grouped bodies and other maps on the serial query.
            bool batch = ProbeWalledWaterBatch && settings.layoutPreset == WalledCastleLayout.Preset &&
                !PhysicsGroups && !BlenderCastle && Bodies.Count > 0;
            if (batch) EnsureWaterBuffers();
            var parameters = batch ? new QueryParameters(WaterGroundMask, false,
                QueryTriggerInteraction.Ignore, Physics.queriesHitBackfaces) : default;

            foreach (var body in Bodies)
            {
                if (!body) continue;
                bool wet = dryDamping.Count != 0 && dryDamping.ContainsKey(body);
                Collider shape = null;
                if (body.IsSleeping())
                {
                    if (!wet) continue;
                    // A resting wet block keeps its water drag until it wakes. Twin Caldera has ~900 of these,
                    // and re-testing them (bounds and a raycast each) cost ~30 ms a frame. Only blocks that may
                    // be deep enough to retire still go through the full test.
                    if (!BlenderCastle && !body.isKinematic && body.gameObject.activeInHierarchy &&
                        TryWaterGeometry(body, out shape, out float reach) && body.position.y - reach > waterHeight - RetireDepth)
                        continue;
                    // A resting block that already passed the full test at this spot and water level stays as it is.
                    var position = body.position;
                    var restingAt = new Vector4(position.x, position.y, position.z, waterHeight);
                    if (!body.isKinematic && body.gameObject.activeInHierarchy &&
                        restingWaterChecks.TryGetValue(body, out var checkedAt) && checkedAt == restingAt) continue;
                    restingWaterChecks[body] = restingAt;
                }
                // Cheap early out for dry blocks far above the water: same test as below, without reading bounds.
                bool sampledMotion = false;
                Vector3 velocity = default;
                float fall = 0;
                if (!wet && !BlenderCastle && TryWaterGeometry(body, out shape, out float dryReach))
                {
                    sampledMotion = true;
                    fall = PredictWaterFall(body, step, gravityY, out velocity);
                    if (body.position.y - dryReach - waterHeight > fall) continue;
                }
                if (!body.gameObject.activeInHierarchy || body.isKinematic)
                {
                    if (wet) ScheduleWaterRestore(body, batch);
                    continue;
                }

                if (!TryBlockWaterBounds(body, wet, shape, out var bounds))
                {
                    if (wet) ScheduleWaterRestore(body, batch);
                    continue;
                }
                float water = WaterHeight(bounds.center);
                float gap = bounds.min.y - water;
                if (!sampledMotion) fall = PredictWaterFall(body, step, gravityY, out velocity);
                if (gap > fall)
                {
                    if (wet) ScheduleWaterRestore(body, batch);
                    continue;
                }

                var contact = new WaterContact
                {
                    body = body, velocity = velocity, water = water, gap = gap, top = bounds.max.y, wet = wet, ray = -1
                };
                if (gap >= -.35f || wet)
                {
                    // Solid ground at the water line takes the impact instead of water.
                    float rayStart = Mathf.Max(water + .05f, bounds.min.y + .05f);
                    var aboveSurface = new Vector3(bounds.center.x, rayStart, bounds.center.z);
                    float distance = rayStart - water + .3f;
                    if (batch)
                    {
                        contact.ray = waterRayCount++;
                        waterCommands[contact.ray] = new RaycastCommand(aboveSurface, Vector3.down, parameters, distance);
                    }
                    else if (WaterShielded(aboveSurface, distance))
                    {
                        if (wet) RestoreDryDamping(body);
                        continue;
                    }
                }
                if (batch) pendingWater.Add(contact);
                else ApplyWaterContact(contact, step);
            }
            if (batch) CompleteWaterBatch(step);
        }

        static bool WaterShielded(Vector3 origin, float distance) =>
            Physics.Raycast(origin, Vector3.down, out var hit, distance, WaterGroundMask,
                QueryTriggerInteraction.Ignore) && !hit.rigidbody;

        void ScheduleWaterRestore(Rigidbody body, bool batch)
        {
            if (batch) pendingWater.Add(new WaterContact { body = body, restoreOnly = true, ray = -1 });
            else RestoreDryDamping(body);
        }

        void ApplyWaterContact(WaterContact contact, float step)
        {
            var body = contact.body;
            var velocity = contact.velocity;
            if (!contact.wet)
            {
                if (contact.gap > 0)
                {
                    // Resolve the surface crossing next step, even for a thin, fast block.
                    float crossingSpeed = -(contact.gap + EntryDepth) / step;
                    if (velocity.y < crossingSpeed)
                    {
                        velocity.y = crossingSpeed;
                        body.linearVelocity = velocity;
                    }
                    return;
                }

                dryDamping.Add(body, (body.linearDamping, body.angularDamping));
                body.linearDamping = WaterLinearDrag;
                body.angularDamping = WaterAngularDrag;
                if (velocity.y < -EntrySpeed)
                {
                    velocity.y = -EntrySpeed;
                    body.linearVelocity = velocity;
                }
            }
            if (contact.top <= contact.water - RetireDepth)
            {
                RestoreDryDamping(body);
                body.gameObject.SetActive(false);
            }
        }

        void EnsureWaterBuffers()
        {
            int capacity = Bodies.Count;
            if (waterCommands.IsCreated)
            {
                if (waterCommands.Length >= capacity) return;
                waterCommands.Dispose();
                waterResults.Dispose();
            }
            pendingWater.Capacity = Mathf.Max(pendingWater.Capacity, capacity);
            waterCommands = new NativeArray<RaycastCommand>(capacity, Allocator.Persistent);
            waterResults = new NativeArray<RaycastHit>(capacity, Allocator.Persistent);
        }

        void CompleteWaterBatch(float step)
        {
            if (waterRayCount > 0)
            {
                using var sample = WaterShieldBatchMarker.Auto();
                var commands = waterCommands.GetSubArray(0, waterRayCount);
                var results = waterResults.GetSubArray(0, waterRayCount);
                RaycastCommand.ScheduleBatch(commands, results, 32, 1).Complete();
                WaterShieldBatchRaycasts += waterRayCount;
            }
            waterProbeOffset = (waterProbeOffset + 17) & 63;
            foreach (var contact in pendingWater)
            {
                bool shielded = false;
                if (contact.ray >= 0)
                {
                    var hit = waterResults[contact.ray];
                    shielded = hit.colliderInstanceID != 0 && !hit.rigidbody;
                    if (VerifyWalledWaterBatch && (contact.ray & 63) == waterProbeOffset)
                    {
                        var command = waterCommands[contact.ray];
                        bool hasHit = Physics.Raycast(command.from, Vector3.down, out var serialHit,
                            command.distance, WaterGroundMask, QueryTriggerInteraction.Ignore);
                        bool serial = hasHit && !serialHit.rigidbody;
                        WaterShieldProbeComparisons++;
                        if (!hasHit) WaterShieldProbeClearRays++;
                        if (serial) WaterShieldProbeGroundRays++;
                        if (shielded != serial) WaterShieldProbeMismatches++;
                        shielded = serial;
                    }
                }
                if (contact.restoreOnly || shielded)
                {
                    if (contact.restoreOnly || contact.wet) RestoreDryDamping(contact.body);
                }
                else ApplyWaterContact(contact, step);
            }
            pendingWater.Clear();
            waterRayCount = 0;
        }

        bool TryBlockWaterBounds(Rigidbody body, bool wet, Collider shape, out Bounds bounds)
        {
            bounds = default;
            if (BlenderCastle && body.TryGetComponent<NeedlefrostPiece>(out var imported))
            {
                // The original submerged bearings already have water contact. Only apply this
                // response to dry imported pieces entering the sea after the map settles.
                if (!BlenderCastle.Settled || !wet && (imported.AuthoredBottomY <= waterHeight ||
                    BlenderCastle.transform.TransformPoint(imported.AuthoredLocalPosition).y - body.position.y <= .45f))
                    return false;
                bool found = false;
                foreach (var child in imported.Shapes)
                {
                    if (!child || !child.enabled || child.isTrigger) continue;
                    if (found) bounds.Encapsulate(child.bounds);
                    else { bounds = child.bounds; found = true; }
                }
                return found;
            }
            if (!shape)
            {
                if (BlenderCastle) shape = body.GetComponent<Collider>();
                else if (!TryWaterGeometry(body, out shape, out _)) return false;
            }
            if (!shape || !shape.enabled || shape.isTrigger) return false;
            bounds = shape.bounds;
            return true;
        }

        // How far any part of a block's collider can reach from its body position (measured once).
        readonly Dictionary<Rigidbody, (Collider shape, float reach)> waterGeometry = new();
        readonly Dictionary<Rigidbody, Vector4> restingWaterChecks = new();

        bool TryWaterGeometry(Rigidbody body, out Collider shape, out float reach)
        {
            if (waterGeometry.TryGetValue(body, out var geometry) && geometry.shape)
            {
                shape = geometry.shape;
                reach = geometry.reach;
                return true;
            }
            shape = body.GetComponent<Collider>();
            reach = 0;
            if (!shape) return false;
            var bounds = shape.bounds;
            reach = (bounds.center - body.position).magnitude + bounds.extents.magnitude;
            waterGeometry[body] = (shape, reach);
            return true;
        }

        static float PredictWaterFall(Rigidbody body, float step, float gravityY, out Vector3 velocity)
        {
            velocity = body.linearVelocity;
            float gravity = body.useGravity ? gravityY : 0;
            return Mathf.Max(0, -(velocity.y + gravity * step) * step);
        }

        void RestoreDryDamping(Rigidbody body)
        {
            if (!dryDamping.Remove(body, out var dry)) return;
            body.linearDamping = dry.linear;
            body.angularDamping = dry.angular;
        }

        void ResetBlockWaterContact()
        {
            foreach (var entry in dryDamping)
            {
                if (!entry.Key) continue;
                entry.Key.linearDamping = entry.Value.linear;
                entry.Key.angularDamping = entry.Value.angular;
            }
            dryDamping.Clear();
            waterGeometry.Clear();
            restingWaterChecks.Clear();
            pendingWater.Clear();
            waterRayCount = waterProbeOffset = 0;
            WaterShieldBatchRaycasts = WaterShieldProbeComparisons = WaterShieldProbeMismatches = 0;
            WaterShieldProbeClearRays = WaterShieldProbeGroundRays = 0;
            if (waterCommands.IsCreated) waterCommands.Dispose();
            if (waterResults.IsCreated) waterResults.Dispose();
        }

        void Start() { if (generateOnStart) Rebuild(); }
        void OnEnable()
        {
            if (foundation && foundation.gameObject != gameObject) foundation.gameObject.SetActive(true);
            Services.World = this;
            if (walledOriginalTraversal) ClaimWalledTraversalCollision();
        }

        void ClaimWalledTraversalCollision()
        {
            if (ownsWalledCollision) return;
            previousWalledCollisionIgnore = Physics.GetIgnoreLayerCollision(Layers.Survivor, Layers.Block);
            Physics.IgnoreLayerCollision(Layers.Survivor, Layers.Block, false);
            ownsWalledCollision = true;
        }

        void ReleaseWalledTraversalCollision()
        {
            if (!ownsWalledCollision) return;
            Physics.IgnoreLayerCollision(Layers.Survivor, Layers.Block, previousWalledCollisionIgnore);
            ownsWalledCollision = false;
        }

        void OnDisable()
        {
            ReleaseWalledTraversalCollision();
            ResetBlockWaterContact();
            if (foundation && foundation.gameObject != gameObject) foundation.gameObject.SetActive(false);
            if (ReferenceEquals(Services.World, this)) Services.World = null;
        }

        // IWorldQuery
        public float WaterHeight(Vector3 position) => waterHeight;
        public bool IsSheltered(Vector3 position) =>
            Physics.Raycast(position + Vector3.up * .1f, Vector3.up, 500, 1 << Layers.Block, QueryTriggerInteraction.Ignore);

        public IReadOnlyList<Rigidbody> Blocks => Bodies;
        Vector3 LocalCenter => settings.layoutPreset == BlockSpiresTwinLayout.Preset
            ? Vector3.right * BlockSpiresTwinLayout.CenterX : Vector3.zero;
        public Vector3 Center => transform.TransformPoint(LocalCenter);
        public float TopHeight => BlenderCastle ? transform.TransformPoint(BlenderCastle.LocalBounds.max).y : magneticMap ? transform.TransformPoint(new Vector3(0, 28, 0)).y : environmentOnly ? SafeSpawnPoint().y : CuratedCtf ? transform.TransformPoint(Vector3.up * ModeMapLayout.CuratedCtfTop).y : transform.position.y + CastleLayout.HeightCourses(settings) * settings.blockSize.y;
        public float Radius => BlenderCastle ? new Vector2(BlenderCastle.LocalBounds.extents.x, BlenderCastle.LocalBounds.extents.z).magnitude * Mathf.Abs(transform.lossyScale.x) : magneticMap ? 18 * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z)) : CuratedCtf ? ModeMapLayout.Size(settings).magnitude * .5f * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z)) : CastleLayout.Footprint(settings) * .5f;
        public float StepHeight => CuratedCtf ? ModeMapLayout.CuratedCtfGroundY : settings.blockSize.y;
        public Bounds PlayableBounds
        {
            get
            {
                if (playableArea)
                    return playableArea.isTrigger ? playableArea.bounds : new Bounds();
                if (BlenderCastle)
                {
                    var local = BlenderCastle.LocalBounds; local.Expand(4);
                    var world = new Bounds(transform.TransformPoint(local.center), Vector3.zero);
                    world.Encapsulate(transform.TransformPoint(local.min)); world.Encapsulate(transform.TransformPoint(local.max));
                    return world;
                }
                var footprint = magneticMap ? Vector2.one*40 : CastleLayout.FootprintSize(settings)+Vector2.one*4;
                float height = magneticMap ? 30 : CuratedCtf ? ModeMapLayout.CuratedCtfTop : CastleLayout.HeightCourses(settings) * settings.blockSize.y;
                var bounds = new Bounds(Center, Vector3.zero);
                for (int x = -1; x <= 1; x += 2)
                for (int y = 0; y <= 1; y++)
                for (int z = -1; z <= 1; z += 2)
                    bounds.Encapsulate(transform.TransformPoint(LocalCenter + new Vector3(x * footprint.x * .5f, y * height, z * footprint.y * .5f)));
                return bounds;
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            var area = PlayableBounds;
            Gizmos.DrawWireCube(area.center, area.size);
        }

        // ISyncedWorld (Revision is declared above)
        public Transform Root => transform;
        const string CuratedCtfPrefix = "castle-ctf-v2:";
        public string SaveLayout()
        {
            if (magneticMap) return magneticMap.Save();
            string json = JsonUtility.ToJson(settings);
            return settings.layoutPreset == "ctf" ? CuratedCtfPrefix + json : json;
        }
        public bool LoadLayout(string layout, int expectedBlocks, Pose origin, Vector3 scale)
        {
            if (magneticMap)
            {
                if (!MagneticDraftMap.TryRead(layout, expectedBlocks, out var state)) return false;
                transform.SetPositionAndRotation(origin.position, origin.rotation);
                transform.localScale = scale;
                Rebuild(); magneticMap.Structure.Restore(state.broken);
                return true;
            }
            bool curated = layout != null && layout.StartsWith(CuratedCtfPrefix, System.StringComparison.Ordinal);
            CastleSettings incoming;
            try
            {
                incoming = JsonUtility.FromJson<CastleSettings>(curated ? layout.Substring(CuratedCtfPrefix.Length) : layout);
                if (incoming != null) CastleLayout.Validate(incoming);
            }
            catch (System.ArgumentException) { return false; }
            if (incoming == null || (incoming.layoutPreset == "ctf") != curated ||
                (environmentOnly ? 0 : CastleLayout.Build(incoming).Count) != expectedBlocks) return false;
            settings = incoming;
            transform.SetPositionAndRotation(origin.position, origin.rotation);
            transform.localScale = scale;
            Rebuild();
            return true;
        }
        public void SetReplica(bool replica)
        {
            if (replica) ResetBlockWaterContact();
            if (magneticMap && magneticMap.Structure) { magneticMap.Structure.SetReplica(replica); return; }
            if (PhysicsGroups) PhysicsGroups.SetReplica(replica);
            foreach (var body in Bodies)
            {
                if (!body) continue;
                if (replica) body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = replica;
                if (!replica && blockPrefab) body.collisionDetectionMode = blockPrefab.GetComponent<Rigidbody>().collisionDetectionMode;
                body.interpolation = replica ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
            }
            if (Debris) Debris.SetReplica(replica);
            if (breakawaySupports) breakawaySupports.SetReplica(replica);
        }

        // IMapFootprint: the bottom course of the castle, for the sand around it
        public int FootprintVersion
        {
            get
            {
                if (settings == null) return 0;
                int hash = 17;
                void Hash(float value) { hash = hash * 31 + value.GetHashCode(); }
                Hash(settings.blockSize.x); Hash(settings.blockSize.z); Hash(settings.modulesPerSide);
                Hash((int)settings.structureVariant); Hash(settings.moduleGap); Hash(settings.singleTower ? 1 : 0); Hash(CastleLayout.Footprint(settings));
                hash=hash*31+(settings.layoutPreset??"").GetHashCode();
                return hash;
            }
        }
        public float FootprintHalfSize => settings != null ? CastleLayout.Footprint(settings) * .5f : 0;
        public void GetGroundFootprints(List<Footprint> into)
        {
            if (settings == null) return;
            foreach (var placement in CastleLayout.Build(settings))
                if (Mathf.Abs(placement.Position.y-placement.BlockSize(settings).y*.5f)<.01f)
                    into.Add(new Footprint
                    {
                        center = new Vector2(placement.Position.x, placement.Position.z),
                        halfSize = new Vector2(placement.BlockSize(settings).x, placement.BlockSize(settings).z) * .5f,
                        rotation = placement.Rotation
                    });
        }

        // Top of the highest upright block, or the foundation if none are left.
        public Vector3 SafeSpawnPoint()
        {
            Physics.SyncTransforms();
            if (BlenderCastle)
                return BlenderCastle.TrySpawn(waterHeight, out var landing) ? landing : transform.TransformPoint(BlenderCastle.LocalBounds.center + Vector3.up * BlenderCastle.LocalBounds.extents.y);
            bool frozen=settings.layoutPreset==NeedlefrostLayout.Preset;
            if (CuratedCtf || frozen)
            {
                var landings = CuratedCtf ? CuratedSpawns : NeedlefrostLayout.Landings;
                var physics = gameObject.scene.GetPhysicsScene();
                bool ClearLanding(Vector3 start,out Vector3 feet)
                {
                    feet=default;
                    if (!physics.Raycast(start + Vector3.up, Vector3.down, out var hit, 3,
                        (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore) || hit.normal.y < .8f) return false;
                    if(frozen && (hit.point.y<=waterHeight+.15f || !Climbables.TryGet(hit.collider,out var floor)
                        || !floor.Body || !floor.Body.transform.IsChildOf(generatedRoot)))return false;
                    feet = hit.point + Vector3.up * .08f;
                    return physics.OverlapCapsule(feet + Vector3.up * .2f, feet + Vector3.up * .95f, .18f,
                        curatedSpawnClearance, (1 << Layers.Block) | (1 << Layers.Surface) | (1 << Layers.Survivor) | 1,
                        QueryTriggerInteraction.Ignore) == 0;
                }
                for (int n = 0; n < landings.Length; n++)
                {
                    var start = transform.TransformPoint(landings[curatedSpawnCursor++ % landings.Length]);
                    if(ClearLanding(start,out var feet))return feet;
                }
                if (CuratedCtf) throw new System.InvalidOperationException("No supported clear courtyard spawn remains.");
                foreach(var body in Bodies)
                {
                    if(!body || !body.gameObject.activeInHierarchy || body.transform.up.y<.94f)continue;
                    var box=body.GetComponent<BoxCollider>();
                    if(!box || !box.enabled)continue;
                    var bounds=box.bounds;
                    if(bounds.size.x<2.5f || bounds.size.z<2.5f || bounds.max.y>transform.position.y+10)continue;
                    if(ClearLanding(new Vector3(bounds.center.x,bounds.max.y,bounds.center.z),out var feet))return feet;
                }
            }
            if (settings.layoutPreset == TycoonLayout.Preset && Bodies.Count > 0)
            {
                var scene = gameObject.scene.GetPhysicsScene();
                var ray = transform.TransformPoint(new Vector3(6, 65, 0));
                if (scene.Raycast(ray, Vector3.down, out var deck, 8f, 1 << Layers.Block, QueryTriggerInteraction.Ignore))
                    return deck.point + Vector3.up * .08f;
            }
            if (settings.layoutPreset == TwinCalderaLayout.Preset)
            {
                var scene = gameObject.scene.GetPhysicsScene();
                bool Free(Vector3 feet, int mask) => scene.OverlapCapsule(feet+Vector3.up*.2f,feet+Vector3.up*1.15f,.18f,
                    curatedSpawnClearance,mask,QueryTriggerInteraction.Ignore) == 0;
                calderaLandings.Clear();
                foreach (var block in Bodies)
                {
                    if (!block || !block.gameObject.activeInHierarchy) continue;
                    var p = block.worldCenterOfMass;
                    var shape = block.GetComponent<MeshCollider>();
                    if (!shape || !shape.Raycast(new Ray(new Vector3(p.x,shape.bounds.max.y+1,p.z),Vector3.down),out var hit,40)
                        || hit.normal.y < .88f || hit.point.y <= waterHeight+.35f) continue;
                    var feet = hit.point + Vector3.up*.08f;
                    if (!Free(feet, 1<<Layers.Block)) continue;
                    float score = hit.point.y + (block.name.Contains("landing") && !block.name.Contains("bearing") ? 64 : 0);
                    calderaLandings.Add((score, feet));
                }
                if (calderaLandings.Count == 0) return transform.position + Vector3.up*(waterHeight+.1f);
                // Keep the best landings that are well apart, then hand them out in turn so a
                // full lobby spreads over the cones instead of stacking on the single top landing.
                calderaLandings.Sort((a,b) => b.score.CompareTo(a.score));
                calderaSpread.Clear();
                foreach (var (_, feet) in calderaLandings)
                {
                    bool apart = true;
                    foreach (var other in calderaSpread)
                        if (new Vector2(feet.x-other.x, feet.z-other.z).sqrMagnitude < CalderaSpawnSpacing*CalderaSpawnSpacing) { apart = false; break; }
                    if (apart) calderaSpread.Add(feet);
                }
                for (int n = 0; n < calderaSpread.Count; n++)
                {
                    var feet = calderaSpread[calderaSpawnCursor++ % calderaSpread.Count];
                    if (Free(feet, 1<<Layers.Survivor)) return feet;
                }
                foreach (var (_, feet) in calderaLandings)
                    if (Free(feet, 1<<Layers.Survivor)) return feet;
                return calderaLandings[0].feet;
            }
            Collider best = null; float highest = float.NegativeInfinity;
            foreach (var body in Bodies)
            {
                if (!body || !body.gameObject.activeInHierarchy || Vector3.Dot(body.transform.up, Vector3.up) < .95f) continue;
                var col = body.GetComponent<Collider>();
                if (!col) col = body.GetComponentInChildren<Collider>();
                if (!col || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
                if (col.bounds.max.y > highest) { highest = col.bounds.max.y; best = col; }
            }
            if (best && settings.layoutPreset == ShrineTownLayout.Preset)
            {
                // The block box ends at the deck. Find the exposed roof under the spawn,
                // including its pitch, without placing the survivor on the narrow spire.
                var bounds = best.bounds;
                float ceiling = bounds.max.y;
                foreach (var part in best.GetComponentsInChildren<Collider>())
                    if (part.enabled && !part.isTrigger) ceiling = Mathf.Max(ceiling, part.bounds.max.y);
                var start = new Vector3(bounds.center.x + bounds.extents.x*.25f, ceiling+1,
                    bounds.center.z + bounds.extents.z*.25f);
                if (gameObject.scene.GetPhysicsScene().Raycast(start,Vector3.down,out var roofHit,
                    ceiling-bounds.min.y+2,(1<<Layers.Block)|(1<<Layers.Surface),QueryTriggerInteraction.Ignore))
                    return roofHit.point + Vector3.up*.12f;
            }
            if (!best && settings.layoutPreset == ShrineTownLayout.Preset)
                return transform.TransformPoint(new Vector3(0,4.15f,12));
            return best ? new Vector3(best.bounds.center.x, best.bounds.max.y + .08f, best.bounds.center.z)
                : (foundation ? foundation.position : transform.position) + Vector3.up * .6f;
        }

        // The ocean: eliminate anything that falls below the kill height.
        void FixedUpdate()
        {
            if (!Application.isPlaying) return;
            using (WaterContactMarker.Auto()) UpdateBlockWaterContact();
            if (Time.time < nextKillCheck) return;
            using var measureElimination = OceanEliminationMarker.Auto();
            nextKillCheck = Time.time + .1f;
            var center = new Vector3(transform.position.x, oceanKillHeight - 500, transform.position.z);
            int mask = ~((1 << Layers.Block) | (1 << Layers.Surface));
            int count = Physics.OverlapBoxNonAlloc(center, new Vector3(2000, 500, 2000), fallen, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var target = fallen[i].GetComponentInParent<IDamageable>();
                if (target != null && target.Health > 0) target.Eliminate(gameObject);
            }
        }

        public void Rebuild()
        {
            Revision++;
            curatedSpawnCursor = 0;
            calderaSpawnCursor = 0;
            CastleLayout.Validate(settings);
            var caldera = !environmentOnly && settings.layoutPreset == TwinCalderaLayout.Preset ? TwinCalderaLayout.Create() : null;
            var layout = environmentOnly || magneticMap || UseBlenderCastle ? new List<CastlePlacement>() : caldera != null ? caldera.Pieces.ConvertAll(p => p.placement) : CastleLayout.Build(settings);
            if (!environmentOnly && !magneticMap && (!blockPrefab || !blockPrefab.GetComponent<Rigidbody>() || !blockPrefab.GetComponent<BoxCollider>()))
                throw new System.InvalidOperationException("Assign a unit cube prefab with Rigidbody and BoxCollider.");
            float started = Time.realtimeSinceStartup;
            ResetBlockWaterContact();
            ReleaseWalledTraversalCollision();
            walledOriginalTraversal = false;
            if (generatedRoot)
            {
                generatedRoot.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(generatedRoot.gameObject); else DestroyImmediate(generatedRoot.gameObject);
            }
            PhysicsGroups=null;Debris=null;breakawaySupports=null;BlenderCastle=null;
            Bodies.Clear();debrisCursor=0;
            generatedRoot = new GameObject("Generated Castle Blocks").transform;
            generatedRoot.SetParent(transform, false);
            if (magneticMap)
            {
                magneticMap.Build(generatedRoot, Bodies, () => Revision++);
                Physics.SyncTransforms();
                LastBuildMilliseconds = (Time.realtimeSinceStartup - started) * 1000;
                return;
            }
            if (foundation)
            {
                var size = CastleLayout.FootprintSize(settings)+Vector2.one*4;
                if (!BlockSpiresLayout.IsBlockSpires(settings.layoutPreset) || !foundation.TryGetComponent<MeshCollider>(out _))
                    foundation.localScale = new Vector3(size.x, 1, size.y);
                if (settings.layoutPreset == ShrineTownLayout.Preset)
                {
                    foundation.GetComponent<BoxCollider>().enabled = false;
                    ShrineTownLayout.BuildStreetColliders(generatedRoot,transform.InverseTransformPoint(Vector3.up*waterHeight).y,shrineMudMaterial ? shrineMudMaterial : keepMaterial);
                }
                else if (settings.layoutPreset == ShrineCityLayout.Preset)
                {
                    // The authored mud islands replace the flat foundation.
                    foundation.GetComponent<BoxCollider>().enabled = false;
                    ShrineCityLayout.BuildGround(generatedRoot, shrineMudMaterial ? shrineMudMaterial : keepMaterial);
                }
            }
            foreach (var p in layout)
            {
                var go = Instantiate(blockPrefab, generatedRoot);
                go.name = $"{p.Section}_Course{p.Course:00}_Block{Bodies.Count:000}";
                go.transform.localPosition = p.Position;
                go.transform.localRotation = p.Rotation;
                go.transform.localScale = p.BlockSize(settings);
                var body = go.GetComponent<Rigidbody>();
                // Teleport the physics pose too: interpolated bodies otherwise retain the
                // prefab's origin until the first physics step, including during top spawn.
                body.position = go.transform.position; body.rotation = go.transform.rotation;
                var block = go.GetComponent<CastleBlock>();
                if (block)
                {
                    block.sectionMaterial = p.Section switch
                    {
                        CastleSection.Corner => cornerMaterial,
                        CastleSection.Keep => keepMaterial,
                        CastleSection.Gold => goldMaterial ? goldMaterial : wallMaterial,
                        CastleSection.Aqua => aquaMaterial ? aquaMaterial : cornerMaterial,
                        CastleSection.Timber => timberMaterial ? timberMaterial : wallMaterial,
                        CastleSection.Terracotta => terracottaMaterial ? terracottaMaterial : wallMaterial,
                        _ => wallMaterial
                    };
                    if (caldera != null)
                        TwinCalderaRock.Fit(block,caldera.Pieces[Bodies.Count],Bodies.Count,wallMaterial);
                    else if(settings.layoutPreset == NeedlefrostLayout.Preset) NeedlefrostStone.Dress(block,p);
                    else if(p.DeckProfile.Finish == TycoonDeckFinish.Plain || !block.visualRoot)
                    {
                        block.RefreshAppearance();
                    }
                    else
                    {
                        foreach(Transform child in block.visualRoot) child.gameObject.SetActive(false);
                        block.appearance=null;
                        var mesh=new GameObject("Molded deck");
                        mesh.transform.SetParent(block.visualRoot,false);
                        mesh.AddComponent<TycoonDeckVisual>().Build(p.DeckProfile,block.sectionMaterial,aquaMaterial,p.BlockSize(settings));
                    }
                    var profile = p.DeckProfile;
                    if(profile.Finish is TycoonDeckFinish.Flume or TycoonDeckFinish.Tube or TycoonDeckFinish.DryChute or TycoonDeckFinish.OpenDeck or TycoonDeckFinish.Walk or TycoonDeckFinish.Bridge
                        or TycoonDeckFinish.River or TycoonDeckFinish.RiverPump)
                        block.FitTraversalPanel(profile.StartLeft,profile.StartRight,profile.EndLeft,profile.EndRight);
                    if(Application.isPlaying && profile.Finish is TycoonDeckFinish.River or TycoonDeckFinish.RiverPump)
                        TycoonDeckVisual.AddRiverWalls(block,profile,p.BlockSize(settings));
                    block.SyncSurface();
                }
                var size=p.BlockSize(settings);
                if (settings.layoutPreset == ShrineTownLayout.Preset)
                {
                    if (Bodies.Count < ShrineReviewedStructure.BodyCount)
                        ShrineReviewedStructure.Configure(Bodies.Count, body, block, p.Position);
                    else
                    {
                        ShrineTownLayout.AddRoofColliders(body,size);
                        if (block) ShrineTownLayout.AddRoofTraversal(block,size);
                    }
                }
                float volumeRatio=size.x*size.y*size.z/(settings.blockSize.x*settings.blockSize.y*settings.blockSize.z);
                // Temple decks represent timber framing with a hollow tiled roof.
                if (settings.layoutPreset == ShrineTownLayout.Preset && p.Section == CastleSection.Corner) volumeRatio *= .24f;
                // Twin Caldera's Blender pieces (hex columns, wedges) fill only part of their box.
                if (caldera != null && caldera.Pieces[Bodies.Count].hull != null) volumeRatio *= caldera.Pieces[Bodies.Count].fill;
                body.mass = Mathf.Max(1, mass*volumeRatio);
                // Ninety loose courses need more contact iterations than the standard castle.
                bool tallKeep=settings.structureVariant==CastleStructure.FourKeeps&&p.Section==CastleSection.Keep;
                body.solverIterations = settings.cathedral ? 80 : tallKeep ? 60 : 20;
                body.solverVelocityIterations = settings.cathedral ? 20 : tallKeep ? 16 : 8;
                body.sleepThreshold = .005f;
                if (settings.layoutPreset == ShrineCityLayout.Preset) ShrineCityLayout.Configure(Bodies.Count, body, block);
                Bodies.Add(body);
            }
            if (Application.isPlaying && settings.layoutPreset == ShrineTownLayout.Preset)
            {
                ShrineReviewedStructure.JoinFrames(Bodies);
                ShrineTownLayout.JoinTimberFrames(layout, Bodies);
            }
            if (UseBlenderCastle)
            {
                // Validation import: the whole Blender castle, its colliders, joints and art, instead of the live layout.
                if (foundation) foundation.gameObject.SetActive(false);
                BlenderCastle = NeedlefrostBlenderCastle.Build(generatedRoot, Bodies, wallMaterial ? wallMaterial : aquaMaterial, null, false);
                LastBuildMilliseconds = (Time.realtimeSinceStartup - started) * 1000;
                return;
            }
            if (Application.isPlaying && settings.layoutPreset == NeedlefrostLayout.Preset)
            {
                var engaged = NeedlefrostLayout.ReleaseEngagedMembers(Bodies);
                NeedlefrostLayout.JoinSculptedSeats(layout, Bodies);
                NeedlefrostLayout.TieEngagedMembers(layout, Bodies, engaged);
            }
            if (Application.isPlaying && settings.layoutPreset == ShrineCityLayout.Preset)
                ShrineCityLayout.Join(Bodies);
            if (Application.isPlaying && ProbeWalledOriginalTraversal &&
                settings.layoutPreset == WalledCastleLayout.Preset && !groupRestingBlocks)
            {
                foreach (var body in Bodies)
                    if (body && body.TryGetComponent<CastleBlock>(out var block)) block.UseOriginalTraversal();
                walledOriginalTraversal = true;
                if (isActiveAndEnabled) ClaimWalledTraversalCollision();
            }
            Physics.SyncTransforms();
            if (Application.isPlaying && settings.layoutPreset == TycoonLayout.Preset)
            {
                breakawaySupports = TycoonSupports.Build(generatedRoot, Bodies, layout);
                TycoonWater.Build(generatedRoot, Bodies, layout);
            }
            if (Application.isPlaying && BlockSpiresLayout.IsBlockSpires(settings.layoutPreset))
                breakawaySupports = BlockSpiresLayout.BuildSupports(generatedRoot, layout, Bodies);
            // Ragnarok's stones are held and wear down under disasters (Q96).
            if (Application.isPlaying && caldera != null)
                breakawaySupports = TwinCalderaSupports.Build(generatedRoot, Bodies);
            if (Application.isPlaying && !breakawaySupports && groupRestingBlocks && Bodies.Count>=physicsGroupThreshold)
            {
                PhysicsGroups=generatedRoot.gameObject.AddComponent<CastlePhysicsGroups>();
                PhysicsGroups.Initialize(Bodies);
            }
            if(Application.isPlaying && Bodies.Count>0 && sinkDisplacedDebris)
            {
                Debris=generatedRoot.gameObject.AddComponent<CastleDebris>();
                Debris.SinkDebris=sinkDisplacedDebris;Debris.ShatterOnImpact=false;
                Debris.SinkSpeed=debrisSinkSpeed;Debris.ImpactSpeed=shatterImpactSpeed;
                Debris.VisualFastDebris=visualFastDebris;Debris.VisualSpeed=visualDebrisSpeed;Debris.AccelerationThreshold=visualDebrisAcceleration;
                bool authoredIsland = settings.layoutPreset == TycoonLayout.Preset ||
                    BlockSpiresLayout.IsBlockSpires(settings.layoutPreset);
                var sand = authoredIsland && foundation ? foundation.GetComponent<Collider>() : null;
                Debris.Initialize(Bodies, PhysicsGroups, sand, drySandOnly: false);
            }
            // Other maps let gravity settle the tower naturally, so instability is not hidden.
            // Walled Castle's 4183 blocks were measured stable (nothing moved over 0.5 m while settling),
            // but they stayed awake for 40+ seconds, costing about 50x the physics time of the resting
            // castle. It starts at rest instead; any push, hit or disaster wakes the blocks as usual.
            if (Application.isPlaying && RestWalledCastleAtSpawn && settings.layoutPreset == WalledCastleLayout.Preset)
                foreach (var body in Bodies)
                    if (body && !body.isKinematic) body.Sleep();
            LastBuildMilliseconds = (Time.realtimeSinceStartup - started) * 1000;
        }
    }
}
