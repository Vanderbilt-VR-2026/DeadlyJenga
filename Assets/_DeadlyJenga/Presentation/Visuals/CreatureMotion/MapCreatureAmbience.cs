using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed class MapCreatureAmbience : MonoBehaviour
    {
        sealed class Actor
        {
            public CreaturePose pose;
            public float angle, radius, phase, speed, offset;
            public bool flying, bear, weed, shore, onLand;
            public Vector3 groundNormal=Vector3.up;
        }
        readonly List<Actor> actors=new();
        IWorldQuery world;
        GameObject group;
        float nextProbe;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            GameEvents.SessionStarted-=Attach;GameEvents.SessionStarted+=Attach;
        }
        static void Attach(GameObject session)
        {
            if(!session.GetComponent<MapCreatureAmbience>())session.AddComponent<MapCreatureAmbience>();
        }
        void Populate(string id)
        {
            if(group)Destroy(group);
            actors.Clear();
            group=new GameObject("Map wildlife");group.transform.SetParent(transform,false);
            if(id=="mode-needlefrost-keep"){Add("Snowy Owl",5,2.0f,true);Add("Polar Bear",8,3.6f);}
            if(id=="mode-sphinx-junction")
            {
                Add("Crow",8,1.4f,true);Add("Midnight Marshal",12,3.4f);
                Add("Sunwing Dromedary",10,3.8f);Add("Tumbleweed",9,1.3f);
            }
            if(id=="mode-twin-caldera")Add("Copperwing Bat",12,1.4f,true);
            if(id=="mode-gingerbread-kingdom")Add("Lemon Peep",8,1.5f,true);
        }
        void Add(string name,int count,float size,bool flying=false)
        {
            for(int i=0;i<count;i++)
            {
                var p=CreaturePose.Create(name,group.transform,size*(.88f+.08f*(i%4)));
                if(!p)return;
                float phase=actors.Count*2.39996f;
                actors.Add(new Actor{pose=p,angle=phase,phase=phase,offset=i%4,
                    radius=world.Radius*(name=="Polar Bear" && i<6?1.12f+.055f*i:flying || name=="Polar Bear"?.56f+.045f*(i%7):1.05f+.055f*(i%7)),
                    speed=(flying?6f:name=="Tumbleweed"?3.3f:1.35f)*(i%3==1?-1:1),
                    flying=flying,bear=name=="Polar Bear",shore=name=="Polar Bear" && i>=6,weed=name=="Tumbleweed"});
            }
        }
        void Update()
        {
            if(!ReferenceEquals(world,Services.World))
            {
                world=Services.World;Populate(world!=null?MatchChoices.MapId:"");
            }
            if(world==null)return;
            bool probe=Time.time>=nextProbe;
            if(probe)nextProbe=Time.time+.16f;
            foreach(var a in actors)
            {
                float t=Time.time+a.phase, radius=Mathf.Max(3,a.radius);
                bool brisk=!a.bear && !a.flying && !a.weed && Mathf.Repeat(t,24)<7;
                bool rest=a.bear && a.onLand && Mathf.Repeat(t,18)<6;
                if(!rest)a.angle+=Time.deltaTime*a.speed*(brisk?2.8f:1f)/radius;
                var flat=new Vector3(Mathf.Cos(a.angle),0,Mathf.Sin(a.angle));
                var heading=new Vector3(-flat.z,0,flat.x)*Mathf.Sign(a.speed);
                var pos=world.Center+flat*(radius+1.6f*Mathf.Sin(t*.16f));
                string clip;
                if(a.flying)
                {
                    pos.y=world.Center.y+10+a.offset*2+3*Mathf.Sin(t*.3f);
                    float beat=Mathf.Repeat(t,15);
                    clip=beat<7?"Powered flight":beat<12?"Glide":a.speed>0?"Bank left":"Bank right";
                }
                else if(a.bear)
                {
                    float water=world.WaterHeight(pos);
                    if(probe && a.shore)
                    {
                        var origin=new Vector3(pos.x,world.PlayableBounds.max.y+5,pos.z);
                        a.onLand=Physics.Raycast(origin,Vector3.down,out var hit,world.PlayableBounds.size.y+30,1<<Layers.Surface,QueryTriggerInteraction.Ignore) && hit.point.y>water && hit.normal.y>.72f;
                        a.offset=a.onLand?hit.point.y:water;a.groundNormal=a.onLand?hit.normal:Vector3.up;
                    }
                    float phase=Mathf.Repeat(t,23);
                    clip=phase<12?"Swim in place · route cycle":phase<17?"Fast swim":phase<20?"Head dip":"Resurface";
                    pos.y=water-.85f+.12f*Mathf.Sin(t*1.6f);
                    if(a.onLand){pos.y=a.offset;heading=Vector3.ProjectOnPlane(heading,a.groundNormal);clip=rest?"Stand and breathe":"Walk in place · route cycle";}
                }
                else
                {
                    if(probe)
                    {
                        float sand=world.WaterHeight(pos);
                        var origin=pos;origin.y=sand+2.5f;
                        bool found=Physics.Raycast(origin,Vector3.down,out var hit,3f,
                            (1<<Layers.Surface)|(1<<Layers.Block),QueryTriggerInteraction.Ignore);
                        a.offset=found && hit.normal.y>.73f?Mathf.Max(sand,hit.point.y):sand;
                        a.groundNormal=found && hit.normal.y>.73f?hit.normal:Vector3.up;
                    }
                    pos.y=a.offset;
                    heading=Vector3.ProjectOnPlane(heading,a.groundNormal).normalized;
                    clip=a.weed?(Mathf.Sin(t*.55f)>.82f?"Gust and hop":"Steady roll"):
                        brisk?(a.pose.name=="Midnight Marshal"?"Brisk trot":"Brisk pace"):heading.y>.15f?"Climb incline":heading.y<-.15f?"Descend incline":"Walk in place · route cycle";
                }
                a.pose.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(heading,a.groundNormal));
                if(a.pose.gameObject.activeSelf)
                {
                    if(a.pose.Current.name!=clip)a.pose.Sample(clip,0);
                    a.pose.Sample(clip,Mathf.Repeat(t/a.pose.Current.duration,1));
                }
            }
        }
    }
}
