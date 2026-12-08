using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.World.Hazards
{
    public abstract partial class BasicDisaster
    {
        static readonly ProfilerMarker MeteorImpactMarker = new("DJ.MeteorImpact");
#if UNITY_EDITOR
        public static event System.Action<int, int, double> MeteorImpactForTrial;
#endif
        readonly List<DisasterPoint> meteors=new List<DisasterPoint>();
        readonly RaycastHit[] rayHits=new RaycastHit[64];
        float meteorClock;int meteorId;bool launched;
        List<Rigidbody>[] basinMeteorSites;
        bool IsExtinction => MatchChoices.MapId=="fossil-basin";

        bool TryExtinctionMeteorSite(out Vector3 target)
        {
            target=default;
            if(!IsExtinction||meteorId%4==3)return false;
            if(basinMeteorSites==null)
            {
                basinMeteorSites=new[] { new List<Rigidbody>(),new List<Rigidbody>(),new List<Rigidbody>() };
                foreach(var body in world.Blocks)
                {
                    if(!body||!area.Contains(body.position)||body.position.y<=world.WaterHeight(body.position)+1)continue;
                    float fraction=(body.position.x-area.min.x)/area.size.x;
                    basinMeteorSites[Mathf.Clamp((int)(fraction*3),0,2)].Add(body);
                }
            }
            int sector=(meteorId-meteorId/4)%3;
            var sites=basinMeteorSites[sector];
            for(int attempt=0;attempt<8&&sites.Count>0;attempt++)
            {
                var body=sites[Random.Range(0,sites.Count)];
                if(!body||!body.gameObject.activeInHierarchy)continue;
                var point=body.worldCenterOfMass;
                if(!area.Contains(point)||point.y<=world.WaterHeight(point)+1)continue;
                target=point;return true;
            }
            return false;
        }
        void TickMeteors(float dt)
        {
            meteorClock-=dt;
            if (preparedMeteors == null)
            {
                if(Kind=="PlanetKillerMeteor")
                {if(!launched){launched=true;SpawnMeteor(true);}}
                else while(meteorClock<=0){meteorClock+=1/Mathf.Max(.5f,V("frequency"));if(meteors.Count<128)SpawnMeteor(false);}
            }
            else if (Kind == "PlanetKillerMeteor")
            {
                if (!launched) { launched = true; SpawnPreparedMeteor(0); }
            }
            else while (meteorClock <= 0)
            {
                meteorClock += 1 / Mathf.Max(.5f, V("frequency"));
                int attempt = preparedAttempt++;
                if (meteors.Count < 128) SpawnPreparedMeteor(attempt);
            }
            for(int i=meteors.Count-1;i>=0;i--)
            {
                var p=meteors[i];float distance=p.velocity.magnitude*dt;
                int n=Physics.SphereCastNonAlloc(p.position,p.size*.5f,p.velocity.normalized,rayHits,distance,(1<<Layers.Block)|(1<<Layers.Surface)|(1<<Layers.Survivor),QueryTriggerInteraction.Collide);
                float nearest=float.PositiveInfinity;Vector3 point=p.position;
                for(int j=0;j<n;j++)if(rayHits[j].distance<nearest){nearest=rayHits[j].distance;point=rayHits[j].point;}
                bool planet=Kind=="PlanetKillerMeteor";
                if(n>0)
                {
                    MeteorImpact(point,p);
                    MeteorContactState.Publish(world,p,point,planet,false);
                    meteors.RemoveAt(i);
                    continue;
                }
                var previous=p.position;
                p.position+=p.velocity*dt;p.life-=dt;
                float water=world.WaterHeight(p.position);
                if(p.position.y<water-p.size)
                {
                    float depth=Mathf.Max(.001f,previous.y-p.position.y);
                    var contact=Vector3.Lerp(previous,p.position,Mathf.Clamp01((previous.y-(water-p.size))/depth));
                    contact.y=water;
                    MeteorContactState.Publish(world,p,contact,planet,true);
                    meteors.RemoveAt(i);
                    continue;
                }
                if(p.life<=0){meteors.RemoveAt(i);continue;}
                meteors[i]=p;
            }
            if(Kind=="PlanetKillerMeteor"&&launched&&meteors.Count==0)End();
        }
        void SpawnMeteor(bool planet)
        {
            float u=Mathf.Max(.0001f,Random.value),normal=Mathf.Sqrt(-2*Mathf.Log(u))*Mathf.Cos(2*Mathf.PI*Random.value);
            float diameter=planet?V("size"):Mathf.Clamp(V("size")+normal*V("deviation"),.3f,25);
            Vector3 target=area.center+new Vector3(Random.Range(-area.extents.x,area.extents.x),Random.Range(-area.extents.y,area.extents.y),Random.Range(-area.extents.z,area.extents.z));
            if(planet)target=area.center;
            Vector3 occupied=default;
            bool structureTarget=!planet&&!FallingOrnaments&&TryExtinctionMeteorSite(out occupied);
            if(structureTarget)target=occupied;
            var from=Quaternion.Euler(0,Random.Range(0f,360f),0)*
                new Vector3(1,structureTarget?Random.Range(3.5f,6f):Random.Range(.8f,2.5f),0).normalized;
            float distance=area.size.magnitude+diameter*2+45;
            var start=target+from*distance;
            if(FallingOrnaments)
            {
                // Falling decorations start inside the room, above an actual present.
                var candidates=new List<Rigidbody>();
                foreach(var body in world.Blocks)if(body&&body.gameObject.activeInHierarchy&&body.isKinematic)candidates.Add(body);
                if(candidates.Count>0)target=candidates[Random.Range(0,candidates.Count)].worldCenterOfMass;
                float ceiling=area.max.y+diameter+12;
                start=new Vector3(target.x,ceiling,target.z);
                distance=Vector3.Distance(start,target);
            }
            meteors.Add(new DisasterPoint{id=++meteorId,position=start,velocity=(target-start).normalized*(planet?28:45),size=diameter,life=distance/(planet?28:45)+4});
        }
        void MeteorImpact(Vector3 point,DisasterPoint meteor)
        {
            using var sample = MeteorImpactMarker.Auto();
#if UNITY_EDITOR
            var observe = MeteorImpactForTrial;
            long startedAt = observe != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
#endif
            float radius=Mathf.Max(2,meteor.size*.8f);int n=Query(point,radius);receivers.Clear();
            float force=Kind=="PlanetKillerMeteor"?28:V("force");
            var blastDirection = meteor.velocity.normalized * .7f;
            for(int i=0;i<n;i++)
            {
                var collider = hits[i];
                // Compound blocks can contribute many shapes. The first shape still supplies the force point.
                if (!TryClaimReceiver(collider, out var push, out var health, out var body)) continue;
                var delta=collider.bounds.center-point;float falloff=1-Mathf.Clamp01(delta.magnitude/radius);
                AffectReceiver(push,health,body,(blastDirection+delta.normalized*.6f+Vector3.up*.25f)*force*falloff,force*falloff*.7f);
            }
            GameEvents.RaiseBlockHit(point,force);
#if UNITY_EDITOR
            if (observe != null)
            {
                double milliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - startedAt) *
                    1000d / System.Diagnostics.Stopwatch.Frequency;
                observe(n, receivers.Count, milliseconds);
            }
#endif
        }
    }
}
