using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    // Cleans up displaced debris, never the untouched bottom course of a tower.
    [DefaultExecutionOrder(-200)]
    public sealed partial class CastleDebris : MonoBehaviour
    {
        sealed class Block
        {
            public Rigidbody body;
            public Collider shape;
            public Collider[] compound;
            public Vector3 origin;
            public Quaternion rotation;
            public CollisionDetectionMode detection;
            public float height, ground, began;
            public bool sinking;
            public bool visual;
            public Vector3 velocity, spin, halfSize, shapeCenter;
            public RigidbodyInterpolation interpolation;
            public bool trigger;
        }
        readonly List<Block> blocks=new List<Block>(), sinking=new List<Block>();
        readonly Dictionary<Rigidbody,Block> lookup=new Dictionary<Rigidbody,Block>();
        CastlePhysicsGroups groups;
        Collider sandFloor;
        System.Predicate<Rigidbody> canSink;
        bool replica;
        int cursor;
        float nextScan, born;
        public bool SinkDebris = true, ShatterOnImpact = true;
        public float SinkSpeed = 2, ImpactSpeed = 18;
        // Sand swallows debris at a fraction of SinkSpeed (about 0.4 m/s), with time for tall blocks to go fully under.
        const float QuicksandPace = .2f, QuicksandSeconds = 20f;
        public int SunkCount { get; private set; }
        public int ShatteredCount { get; private set; }
        public int SinkingCount => sinking.Count;
        public bool IsSinking(Rigidbody body) => body && body.gameObject.activeInHierarchy &&
            lookup.TryGetValue(body, out var entry) && entry.sinking;

        public void Initialize(IReadOnlyList<Rigidbody> bodies, CastlePhysicsGroups physicsGroups,
            Collider sandFloor = null, System.Predicate<Rigidbody> canSink = null)
        {
            groups=physicsGroups;born=Time.time;
            this.sandFloor = sandFloor;
            this.canSink = canSink;
            foreach(var body in bodies)
            {
                if(!body)continue;
                var shape=body.GetComponent<Collider>();if(!shape)continue;
                var box=shape as BoxCollider;
                var scale=body.transform.lossyScale;scale=new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
                var block=new Block{body=body,shape=shape,origin=body.position,rotation=body.rotation,detection=body.collisionDetectionMode,height=shape.bounds.size.y,interpolation=body.interpolation,trigger=shape.isTrigger,halfSize=box?Vector3.Scale(box.size,scale)*.5f:shape.bounds.extents,shapeCenter=box?Vector3.Scale(box.center,scale):Vector3.zero};
                if (sandFloor)
                {
                    block.compound = body.GetComponentsInChildren<Collider>();
                    block.height = BlockBounds(block).size.y;
                }
                blocks.Add(block);lookup.Add(body,block);body.GetComponent<CastleBlock>()?.RegisterDebris(this);
            }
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
            var ray = new Ray(bounds.center + Vector3.up * .5f, Vector3.down);
            float distance = bounds.extents.y + 1;
            if (sandFloor)
            {
                // Circuit's beach mesh includes the submerged channels. They are not dry sand.
                if (!sandFloor.Raycast(ray, out hit, distance)) return false;
                var world = Services.World;
                return world == null || hit.point.y > world.WaterHeight(hit.point);
            }
            return Physics.Raycast(ray, out hit, distance, 1 << 0, QueryTriggerInteraction.Ignore) && !hit.rigidbody;
        }
        public void SetReplica(bool value)
        {
            for(int i=visual.Count-1;i>=0;i--)Restore(visual[i],value);
            visual.Clear();
            replica=value;
            if(!value)foreach(var block in sinking)if(block.body && block.body.gameObject.activeSelf)
            {block.body.collisionDetectionMode=CollisionDetectionMode.Discrete;block.body.isKinematic=true;}
        }
        public void Impact(Rigidbody body, Collision collision)
        {
            if(!Authoritative || !ShatterOnImpact || Time.time-born<2 || collision.contactCount==0 || !lookup.TryGetValue(body,out var block) || block.sinking || !body.gameObject.activeSelf)return;
            var contact=collision.GetContact(0);
            float speed=Mathf.Abs(Vector3.Dot(collision.relativeVelocity,contact.normal));
            float impulse=collision.impulse.magnitude/Mathf.Max(1,body.mass);
            if(speed<Mathf.Max(8,ImpactSpeed) || impulse<6)return;
            groups?.Disturb(body);
            GameEvents.RaiseBlockHit(contact.point,speed);
            ShatteredCount++;
            body.gameObject.SetActive(false);
        }
        void FixedUpdate()
        {
            if(!Authoritative)return;
            if(HazardActive)
            {
                RestoreVisuals();
                foreach(var block in sinking)
                {
                    block.sinking=false;
                    if(!block.body || !block.body.gameObject.activeSelf)continue;
                    block.body.isKinematic=false;
                    block.body.collisionDetectionMode=block.detection;
                }
                sinking.Clear();
                return;
            }
            for(int i=sinking.Count-1;i>=0;i--)
            {
                var block=sinking[i];
                if(!block.body || !block.body.gameObject.activeSelf){sinking.RemoveAt(i);continue;}
                // Quicksand: a slow, slightly uneven sink with a gentle rocking tilt as the sand gives way.
                float age=Time.time-block.began;
                float pace=Mathf.Max(.1f,SinkSpeed)*QuicksandPace*(.75f+.25f*Mathf.Sin(age*2.3f+block.ground*7));
                var rock=Quaternion.Euler(Mathf.Sin(age*1.7f)*.35f,0,Mathf.Cos(age*1.3f)*.35f);
                block.body.MoveRotation(rock*block.body.rotation);
                block.body.MovePosition(block.body.position+Vector3.down*pace*Time.fixedDeltaTime);
                if(BlockBounds(block).max.y<block.ground-.2f || age>QuicksandSeconds)
                {block.body.gameObject.SetActive(false);sinking.RemoveAt(i);SunkCount++;}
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
                if(TryConvert(block,body.linearVelocity))continue;
                if(!SinkDebris || canSink?.Invoke(body) == false || body.linearVelocity.y > 1)continue;
                var bounds = BlockBounds(block);
                if (!FindSand(bounds, out var hit) || bounds.min.y > hit.point.y + .35f) continue;
                groups?.Disturb(body);
                block.ground=hit.point.y;block.began=Time.time;block.sinking=true;
                body.collisionDetectionMode=CollisionDetectionMode.Discrete;body.isKinematic=true;
                sinking.Add(block);
            }
            if(cursor>100000000)cursor=0;
        }
        void OnDisable()
        {
            RestoreVisuals();
            if(replica)return;
            foreach(var block in sinking)if(block.body)
            {block.body.isKinematic=false;block.body.collisionDetectionMode=block.detection;}
            sinking.Clear();
        }
    }
}
