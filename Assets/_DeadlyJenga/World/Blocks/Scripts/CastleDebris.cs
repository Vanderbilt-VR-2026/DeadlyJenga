using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace DeadlyJenga.CastlePrototype
{
    // Cleans up displaced debris, never the untouched bottom course of a tower.
    [DefaultExecutionOrder(-200)]
    public sealed partial class CastleDebris : MonoBehaviour
    {
        internal sealed class Block
        {
            public Rigidbody body;
            public Collider shape, sand;
            public Collider[] compound;
            public Vector3 origin;
            public Quaternion rotation;
            public CollisionDetectionMode detection;
            public float height, ground, began;
            public bool sinking, dynamicSink;
            public bool visual;
            public Vector3 velocity, spin, halfSize, shapeCenter;
            public RigidbodyInterpolation interpolation;
            public bool trigger;
            public ActivationEntry activation;
        }
        readonly List<Block> blocks=new List<Block>(), sinking=new List<Block>();
        readonly Dictionary<Rigidbody,Block> lookup=new Dictionary<Rigidbody,Block>();
        CastlePhysicsGroups groups;
        Collider sandFloor;
        System.Predicate<Rigidbody> canSink;
        bool replica, drySandOnly;
        int cursor;
        float nextScan, born;
        public bool SinkDebris = true;
        [SerializeField, FormerlySerializedAs("ShatterOnImpact")] bool shatterOnImpact = true;
        bool impactListenersAttached;
        public bool ShatterOnImpact
        {
            get => shatterOnImpact;
            set
            {
                shatterOnImpact = value;
                if (value) EnsureImpactListeners();
            }
        }
        public float SinkSpeed = 2, ImpactSpeed = 18;
        // Sand swallows debris at a fraction of SinkSpeed (about 0.4 m/s), with time for tall blocks to go fully under.
        const float QuicksandPace = .2f, QuicksandSeconds = 20f;
        public int SunkCount { get; private set; }
        public int ShatteredCount { get; private set; }
        public int SinkingCount => sinking.Count;
        public bool IsSinking(Rigidbody body) => body && body.gameObject.activeInHierarchy &&
            lookup.TryGetValue(body, out var entry) && entry.sinking;

        public void Initialize(IReadOnlyList<Rigidbody> bodies, CastlePhysicsGroups physicsGroups,
            Collider sandFloor = null, System.Predicate<Rigidbody> canSink = null, bool drySandOnly = true)
        {
            groups=physicsGroups;born=Time.time;
            this.sandFloor = sandFloor;
            this.canSink = canSink;
            this.drySandOnly = drySandOnly;
            foreach(var body in bodies)
            {
                if(!body)continue;
                var shape=body.GetComponent<Collider>();if(!shape)continue;
                var box=shape as BoxCollider;
                var scale=body.transform.lossyScale;scale=new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
                var block=new Block{body=body,shape=shape,origin=body.position,rotation=body.rotation,detection=body.collisionDetectionMode,height=shape.bounds.size.y,interpolation=body.interpolation,trigger=shape.isTrigger,halfSize=box?Vector3.Scale(box.size,scale)*.5f:shape.bounds.extents,shapeCenter=box?Vector3.Scale(box.center,scale):Vector3.zero};
                if (canSink != null)
                {
                    block.compound = body.GetComponentsInChildren<Collider>();
                    block.height = BlockBounds(block).size.y;
                }
                blocks.Add(block);lookup.Add(body,block);body.GetComponent<CastleBlock>()?.RegisterDebris(this, block);
            }
            if (ShatterOnImpact) EnsureImpactListeners();
        }

        void EnsureImpactListeners()
        {
            if (impactListenersAttached || blocks.Count == 0) return;
            foreach (var block in blocks)
                if (block.body && block.body.TryGetComponent<CastleBlock>(out var castleBlock))
                    castleBlock.EnsureCollisionListener();
            impactListenersAttached = true;
        }
        bool Authoritative => !replica && Services.Rewind?.Rewinding != true &&
            !(Services.Session is IWorldAuthority authority && !authority.HasWorldAuthority);

        static bool HazardActive
        {
            get
            {
                foreach (var wave in Tracked.Waves)
                    if (wave.Wave.active) return true;
                foreach (var state in DisasterStates.Active)
                    if (state is IHazard { Active: true }) return true;
                return false;
            }
        }

        static Bounds BlockBounds(Block block)
        {
            var bounds = block.shape.bounds;
            if (block.compound != null)
                foreach (var part in block.compound)
                    if (part && part.enabled && !part.isTrigger) bounds.Encapsulate(part.bounds);
            return bounds;
        }

        bool FindSand(Bounds bounds, out RaycastHit hit)
        {
            var ray = new Ray(new Vector3(bounds.center.x, bounds.max.y + .5f, bounds.center.z), Vector3.down);
            float distance = bounds.size.y + 1;
            if (sandFloor)
            {
                if (!sandFloor.Raycast(ray, out hit, distance)) return false;
                var world = Services.World;
                // Circuit's mesh includes channels. Waterpark's authored sand collider
                // deliberately sits a few centimeters below its nominal water plane.
                return !drySandOnly || world == null || hit.point.y > world.WaterHeight(hit.point);
            }
            return Physics.Raycast(ray, out hit, distance, 1 << 0, QueryTriggerInteraction.Ignore) && !hit.rigidbody;
        }
        public void SetReplica(bool value)
        {
            if (value)
            {
                walledActivation?.Stop("replica", keepKinematic: true);
                walledLiveCompounds?.Stop(keepKinematic: true);
            }
            for(int i=visual.Count-1;i>=0;i--)Restore(visual[i],value);
            visual.Clear();
            if(value)
            {
                foreach(var block in sinking) ReleaseSand(block, true);
                sinking.Clear();
            }
            replica=value;
        }
        public void Impact(Rigidbody body, Collision collision)
        {
            if (!ShatterOnImpact) return;
            var relativeVelocity = collision.relativeVelocity;
            float minimumSpeed = Mathf.Max(8, ImpactSpeed);
            // Normal speed cannot exceed the total relative speed. Keep the exact
            // contact test at the threshold and skip quiet contacts before map lookups.
            if (relativeVelocity.sqrMagnitude < minimumSpeed * minimumSpeed * .9999f) return;
            if(!Authoritative || Time.time-born<2 || collision.contactCount==0 || !lookup.TryGetValue(body,out var block) || block.sinking || !body.gameObject.activeSelf)return;
            var contact=collision.GetContact(0);
            float speed=Mathf.Abs(Vector3.Dot(relativeVelocity,contact.normal));
            if (speed < minimumSpeed || collision.impulse.magnitude / Mathf.Max(1, body.mass) < 6) return;
            groups?.Disturb(body);
            GameEvents.RaiseBlockHit(contact.point,speed);
            ShatteredCount++;
            body.gameObject.SetActive(false);
        }
        static readonly Unity.Profiling.ProfilerMarker StepMarker = new("DJ.CastleDebris.Step");

        void FixedUpdate()
        {
            if (Services.Rewind?.Rewinding == true) return;
            if (!Authoritative)
            {
                walledActivation?.Stop("authority lost", keepKinematic: true);
                walledLiveCompounds?.Stop(keepKinematic: true);
                return;
            }
            walledActivation?.Step();
            walledLiveCompounds?.Step(admit: true);
            using var sample = StepMarker.Auto();
            // The inspector can change the serialized field without going through its property.
            if (ShatterOnImpact && !impactListenersAttached) EnsureImpactListeners();
            bool hazard = HazardActive;
            if(hazard && visual.Count != 0) RestoreVisuals();
            for(int i=sinking.Count-1;i>=0;i--)
            {
                var block=sinking[i];
                if(!block.body || !block.body.gameObject.activeInHierarchy)
                {
                    ReleaseSand(block, false);
                    sinking.RemoveAt(i);
                    continue;
                }
                var bounds = BlockBounds(block);
                float age = Time.time - block.began;
                if (bounds.max.y < block.ground - .2f || age > QuicksandSeconds)
                {
                    ReleaseSand(block, false);
                    block.body.gameObject.SetActive(false);
                    sinking.RemoveAt(i);
                    SunkCount++;
                    continue;
                }
                float pace = Mathf.Max(.1f, SinkSpeed) * QuicksandPace *
                    (.75f + .25f * Mathf.Sin(age * 2.3f + block.ground * 7));
                if (!block.sand)
                {
                    ReleaseSand(block, false);
                    sinking.RemoveAt(i);
                    continue;
                }
                if (hazard || block.dynamicSink)
                {
                    EnableDynamicSand(block);
                    var velocity = block.body.linearVelocity;
                    // The sand only limits downward speed. Upward and sideways
                    // hazard impulses still act on a real rigidbody.
                    var sandBounds = block.sand.bounds;
                    if (bounds.min.y > block.ground + .45f ||
                        !sandBounds.Contains(new Vector3(bounds.center.x, sandBounds.center.y, bounds.center.z)))
                    {
                        ReleaseSand(block, false);
                        sinking.RemoveAt(i);
                        continue;
                    }
                    if (velocity.y <= 0) velocity.y = -pace;
                    block.body.linearVelocity = velocity;
                }
                else
                {
                    var rock = Quaternion.Euler(Mathf.Sin(age*1.7f)*.35f, 0, Mathf.Cos(age*1.3f)*.35f);
                    block.body.MoveRotation(rock * block.body.rotation);
                    block.body.MovePosition(block.body.position + Vector3.down * pace * Time.fixedDeltaTime);
                }
            }
            if((!SinkDebris && !VisualFastDebris) || Time.time-born<2 || Time.time<nextScan || blocks.Count==0)return;
            nextScan=Time.time+.1f;
            int budget=Mathf.Min(blocks.Count,Mathf.Max(32,Mathf.CeilToInt(blocks.Count/8f)));
            for(int n=0;n<budget;n++)
            {
                var block=blocks[cursor++%blocks.Count];var body=block.body;
                if(!body || !body.gameObject.activeInHierarchy || block.sinking || body.isKinematic)continue;
                var delta=body.position-block.origin;
                float displaced=Mathf.Max(.75f,block.height*.5f);
                if(delta.x*delta.x+delta.z*delta.z<displaced*displaced && delta.y>-block.height*.75f && Quaternion.Angle(body.rotation,block.rotation)<30)continue;
                var velocity = body.linearVelocity;
                if(TryConvert(block, velocity, hazardActive: hazard))continue;
                if(!SinkDebris || canSink?.Invoke(body) == false || velocity.y > 1)continue;
                var bounds = BlockBounds(block);
                if (!FindSand(bounds, out var hit) || bounds.min.y > hit.point.y + .35f) continue;
                groups?.Disturb(body);
                block.ground=hit.point.y;block.sand=hit.collider;block.began=Time.time;block.sinking=true;
                if (hazard) EnableDynamicSand(block);
                else {body.collisionDetectionMode=CollisionDetectionMode.Discrete;body.isKinematic=true;}
                sinking.Add(block);
                GameEvents.RaiseBlockEnteredSand(body, block.shape, hit.point, bounds);
            }
            if(cursor>100000000)cursor=0;
        }
        static void SetSandCollision(Block block, bool ignore)
        {
            if (!block.sand || !block.sand.gameObject.activeInHierarchy) return;
            if (block.compound == null) Physics.IgnoreCollision(block.shape, block.sand, ignore);
            else foreach (var part in block.compound)
                if (part && part.enabled && !part.isTrigger && part.attachedRigidbody == block.body)
                    Physics.IgnoreCollision(part, block.sand, ignore);
        }

        static void EnableDynamicSand(Block block)
        {
            if (block.dynamicSink) return;
            block.body.isKinematic = false;
            block.body.collisionDetectionMode = block.detection;
            SetSandCollision(block, true);
            block.dynamicSink = true;
        }

        static void ReleaseSand(Block block, bool keepKinematic)
        {
            if (block.body && block.body.gameObject.activeInHierarchy)
            {
                if (block.dynamicSink) SetSandCollision(block, false);
                block.body.isKinematic = keepKinematic;
                block.body.collisionDetectionMode = keepKinematic ? CollisionDetectionMode.Discrete : block.detection;
            }
            if (block.body) GameEvents.RaiseBlockLeftSand(block.body);
            block.sinking = block.dynamicSink = false;
            block.sand = null;
        }

        void OnDisable()
        {
            walledLiveCompounds?.Stop(keepKinematic: replica);
            walledActivation?.Stop("disabled", keepKinematic: replica);
            RestoreVisuals();
            foreach(var block in sinking) ReleaseSand(block, replica);
            sinking.Clear();
        }
    }
}
