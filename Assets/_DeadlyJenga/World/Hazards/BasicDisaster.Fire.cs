using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.World.Hazards
{
    public abstract partial class BasicDisaster
    {
        readonly List<int> burning=new List<int>();
        readonly Dictionary<int,float> heat=new Dictionary<int,float>();
        readonly Dictionary<int,float> lastContact=new Dictionary<int,float>();
        readonly Dictionary<Rigidbody,int> blockIds=new Dictionary<Rigidbody,int>();
        readonly HashSet<int> ignited=new HashSet<int>();
        readonly Dictionary<IDamageable,float> lastFireDamage=new Dictionary<IDamageable,float>();
        int fireCursor;
        void SeedFire()
        {
            burning.Clear();ignited.Clear();heat.Clear();lastContact.Clear();blockIds.Clear();fireCursor=0;
            var candidates=new List<int>();
            for(int i=0;i<world.Blocks.Count;i++)if(world.Blocks[i]&&world.Blocks[i].gameObject.activeInHierarchy){candidates.Add(i);blockIds[world.Blocks[i]]=i;}
            int count=Mathf.Min((int)V("seeds"),candidates.Count);
            for(int i=0;i<count;i++){int pick=Random.Range(i,candidates.Count);int id=candidates[pick];candidates[pick]=candidates[i];candidates[i]=id;Ignite(id);}
        }
        void Ignite(int id){if(ignited.Add(id))burning.Add(id);}
        void TickFire(float dt)
        {
            int count=Mathf.Min(32,burning.Count);if(count==0)return;
            float visitInterval=Mathf.Max(dt,Mathf.Ceil(burning.Count/32f)*dt);
            receivers.Clear();
            for(int step=0;step<count;step++)
            {
                int index=burning[fireCursor++%burning.Count];if(index>=world.Blocks.Count)continue;
                var body=world.Blocks[index];if(!body||!body.gameObject.activeInHierarchy)continue;
                var shapes=BlockShapes(body);
                if(!TryFireBounds(shapes,body,out var bounds))continue;
                int n=Query(bounds.center,bounds.extents.magnitude+.3f);
                for(int i=0;i<n;i++)
                {
                    var other=hits[i];
                    if(!other||other.attachedRigidbody==body||!TouchesFire(shapes,body,other))continue;
                    var health=other.GetComponentInParent<IDamageable>();
                    if(health!=null&&!receivers.Contains(health))
                    {
                        float elapsed=lastFireDamage.TryGetValue(health,out float when)&&age-when<visitInterval*2.5f?Mathf.Min(visitInterval,age-when):dt;
                        if(elapsed>.001f){Affect(other,Vector3.zero,V("damage")*elapsed);lastFireDamage[health]=age;}
                    }
                    if(!other.attachedRigidbody||!blockIds.TryGetValue(other.attachedRigidbody,out int id)||ignited.Contains(id))continue;
                    if(lastContact.TryGetValue(id,out float previous)&&age-previous<dt*.5f)continue;
                    float accumulated=lastContact.TryGetValue(id,out previous)&&age-previous<=visitInterval*2.5f&&heat.TryGetValue(id,out float h)?h:0;
                    heat[id]=accumulated+visitInterval;lastContact[id]=age;
                    if(heat[id]>=V("contact"))Ignite(id);
                }
            }
        }

        static bool TryFireBounds(Collider[] shapes,Rigidbody body,out Bounds bounds)
        {
            bounds=default;
            bool found=false;
            foreach(var shape in shapes)
            {
                if(!IsSolidBlockShape(shape,body))continue;
                if(found)bounds.Encapsulate(shape.bounds);
                else
                {
                    bounds=shape.bounds;
                    found=true;
                }
            }
            return found;
        }

        static bool TouchesFire(Collider[] shapes,Rigidbody body,Collider other)
        {
            var otherBounds=other.bounds;
            foreach(var shape in shapes)
            {
                if(!IsSolidBlockShape(shape,body))continue;
                var reach=shape.bounds;
                reach.Expand(.6f);
                if(!reach.Intersects(otherBounds))continue;
                Vector3 onFire=shape.ClosestPoint(otherBounds.center);
                if((onFire-other.ClosestPoint(onFire)).sqrMagnitude<=.09f)return true;
            }
            return false;
        }
    }
}
