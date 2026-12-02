using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.World.Hazards
{
    public sealed class MapCreatureBoss : MapHazard, IDisasterState, IDemoHazard
    {
        [Serializable] public struct Move
        {
            public string clip;
            public int index;
            public float seconds, contact;
            public Vector3 reach;
        }
        public string species;
        public float length=22;
        public Move entrance, exit;
        public Move[] sequence;
        static readonly DisasterParameter[] Schema={
            new("warning","Warning time",0,12,3,"s"),new("duration","Encounter duration",12,150,48,"s"),
            new("force","Impact force",0,24,10,"m/s"),new("damage","Contact damage",0,75,25)
        };
        public IReadOnlyList<DisasterParameter> Parameters=>Schema;
        public bool Toggle=>false;
        float warning=3, encounter=48, force=10, damage=25;
        public void Configure(float[] v)
        {
            if(Active || v==null || v.Length!=4)throw new ArgumentException("Invalid creature tuning");
            warning=Schema[0].Clamp(v[0]);encounter=Schema[1].Clamp(v[1]);force=Schema[2].Clamp(v[2]);damage=Schema[3].Clamp(v[3]);
        }
        IWorldQuery map;
        Bounds area;
        Vector3 pos, from, to, facing, target, home;
        public Vector3 ContactPosition => target;
        float age, elapsed, power;
        int step;
        bool leaving, struck;
        Move move;
        readonly Collider[] hits=new Collider[96];
        readonly HashSet<IPushable> pushed=new();
        readonly HashSet<IDamageable> damaged=new();
        readonly HashSet<Rigidbody> kicked=new();
        readonly DisasterFrame frame=new(){values=new float[3],points=new DisasterPoint[1]};
        bool Flying=>species=="Khetri";
        float Ground(Vector3 p)
        {
            if(species=="Rimeback" || species=="Calico")return map.WaterHeight(p);
            var top=new Vector3(p.x,area.max.y+length,p.z);
            return Physics.Raycast(top,Vector3.down,out var hit,area.size.y+length*3,1<<Layers.Surface,QueryTriggerInteraction.Ignore)
                ? hit.point.y:map.Center.y;
        }
        protected override void BeginHazard(IWorldQuery world,Bounds bounds,float strength,float seconds)
        {
            map=world;area=bounds;power=strength;age=0;step=0;leaving=false;
            home=world.Center+Vector3.forward*(world.Radius*(species=="Calico"?1.05f:.76f));
            home.y=Ground(home);pos=home;facing=Vector3.back;

            BeginMove(entrance);
            DisasterStates.Active.Add(this);
        }
        protected override void EndHazard(){DisasterStates.Active.Remove(this);map=null;}
        void BeginMove(Move next)
        {
            move=next;elapsed=0;struck=false;from=pos;to=pos;
            if(move.contact>=0)
            {
                Rigidbody best=null;
                float score=float.MaxValue;
                float groundHeight=Ground(pos);
                foreach(var block in map.Blocks)
                {
                    if(!block || !block.gameObject.activeInHierarchy || !area.Contains(block.worldCenterOfMass))continue;
                    var p=block.worldCenterOfMass;
                    float d=(pos-p).sqrMagnitude;
                    if(!Flying)
                    {
                        float error=p.y-(groundHeight+move.reach.y*length);
                        d+=error*error*32;
                    }
                    if(d<score){score=d;best=block;}
                }
                target=best?best.worldCenterOfMass:map.Center;
                facing=Horizontal(target-pos,facing);
                to=target-Quaternion.LookRotation(facing)*(move.reach*length);
                if(!Flying)to.y=Ground(to);
                target=to+Quaternion.LookRotation(facing)*(move.reach*length);
            }
            else if(Flying)
            {
                var radial=Horizontal(pos-map.Center,Vector3.forward);
                to=map.Center+Quaternion.Euler(0,38,0)*radial*(map.Radius*.8f);
                to.y=Mathf.Max(area.max.y,home.y+length)+length*.3f;
                facing=Horizontal(to-pos,facing);
            }
            else if(move.clip.StartsWith("Walk") || move.clip=="Brisk trot")
            {
                var radial=Horizontal(pos-map.Center,Vector3.forward);
                to=map.Center+Quaternion.Euler(0,18,0)*radial*(map.Radius*(species=="Calico"?1.05f:.7f));
                to.y=Ground(to);facing=Horizontal(to-pos,facing);
            }
            if(Flying && leaving){to=home;facing=Horizontal(to-pos,facing);}
            if(move.clip.StartsWith("Emerge")){to=home;from=home-Vector3.up*length;pos=from;}
            if(move.clip.StartsWith("Return beneath"))to=from-Vector3.up*length;
        }
        static Vector3 Horizontal(Vector3 d,Vector3 fallback)
        {d.y=0;return d.sqrMagnitude>.001f?d.normalized:fallback;}
        void FixedUpdate()
        {
            if(!Active)return;
            if(Services.Session is IWorldAuthority a && !a.HasWorldAuthority){End();return;}
            age+=Time.fixedDeltaTime;
            if(age<warning)return;
            elapsed+=Time.fixedDeltaTime;
            float t=Mathf.Clamp01(elapsed/Mathf.Max(.01f,move.seconds));
            if(move.contact>=0)
            {
                float inTime=Mathf.Clamp01(t/Mathf.Max(.01f,move.contact));
                pos=Vector3.Lerp(from,to,Mathf.SmoothStep(0,1,inTime));
                if(Flying && t>move.contact)pos=Vector3.Lerp(to,from,Mathf.SmoothStep(0,1,(t-move.contact)/(1-move.contact)));
                if(!struck && t>=move.contact){struck=true;Impact();}
            }
            else
            {
                pos=Vector3.Lerp(from,to,Mathf.SmoothStep(0,1,t));
                if(move.clip.StartsWith("Walk"))pos.y=Ground(pos);
            }
            if(t<1)return;
            if(leaving){End();return;}
            if(age>=warning+encounter){leaving=true;BeginMove(exit);return;}
            BeginMove(sequence[step++%sequence.Length]);
        }
        void Impact()
        {
            var impulse=(facing+Vector3.up*.45f).normalized*force*power;
            int count=Physics.OverlapSphereNonAlloc(target,Mathf.Clamp(length*.15f,2,5),hits,
                (1<<Layers.Block)|(1<<Layers.Survivor),QueryTriggerInteraction.Collide);
            pushed.Clear();damaged.Clear();kicked.Clear();
            for(int i=0;i<count;i++)
            {
                var c=hits[i];var push=c.GetComponentInParent<IPushable>();
                var hp=c.GetComponentInParent<IDamageable>();
                if(hp!=null && damaged.Add(hp))hp.Damage(damage*power,gameObject);
                if(push!=null){if(pushed.Add(push))push.Push(impulse,gameObject);}
                else if(c.attachedRigidbody is Rigidbody rb && !rb.isKinematic && kicked.Add(rb))rb.AddForce(impulse,ForceMode.VelocityChange);
            }
        }
        public DisasterFrame Capture()
        {
            if(!Active)return null;
            frame.kind=species;frame.label=Type.name;frame.age=age;frame.warning=Mathf.Max(0,warning-age);
            frame.remaining=Mathf.Max(0,encounter+warning-age);frame.center=pos;
            frame.values[0]=move.index;frame.values[1]=Mathf.Clamp01(elapsed/Mathf.Max(.01f,move.seconds));frame.values[2]=move.seconds;
            frame.points[0]=new DisasterPoint{position=pos,velocity=facing,size=length};return frame;
        }
    }
}
