using System.Collections.Generic;
using DeadlyJenga.Core;
using DeadlyJenga.CandyArt;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed class MapCreatureAmbience : MonoBehaviour
    {
        sealed class Actor
        {
            public CreaturePose pose;
            public float angle, radius, phase, speed, offset;
            public bool flying, bear, weed, afloat;
            public SeaLifeDisplacement waves;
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
            Release();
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
        void Release()
        {
            foreach (var actor in actors) actor.waves?.Dispose();
            actors.Clear();
            if (group) Destroy(group);
        }

        void OnDestroy() => Release();

        Vector3 RoutePoint(float radius, float angle) =>
            world.Center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;

        bool BearWater(Vector3 position)
        {
            float water = world.WaterHeight(position);
            var start = new Vector3(position.x, Mathf.Max(water + 2, world.PlayableBounds.max.y + 3), position.z);
            int terrain = 1 | (1 << Layers.Surface) | (1 << Layers.Block);
            return !Physics.Raycast(start, Vector3.down, start.y - water + .72f, terrain, QueryTriggerInteraction.Ignore);
        }

        bool ChooseBearOrbit(ref float radius, float phase)
        {
            for (int attempt = 0; attempt < 5; attempt++, radius += 6)
            {
                bool clear = true;
                // Test a complete ring before creating a swimmer, with extra room for lateral drift.
                for (int i = 0; i < 16 && clear; i++)
                    clear = BearWater(RoutePoint(radius - 2.4f, phase + i * (Mathf.PI * 2 / 16)));
                if (clear && BearWater(RoutePoint(radius, phase))) return true;
            }
            return false;
        }

        void Add(string name,int count,float size,bool flying=false)
        {
            bool bear = name == "Polar Bear";
            for(int i=0;i<count;i++)
            {
                float phase = actors.Count * 2.39996f;
                float radius = world.Radius * (flying ? .56f + .045f * (i % 7) : 1.05f + .055f * (i % 7));
                if (bear)
                {
                    var extents = world.PlayableBounds.extents;
                    radius = Mathf.Max(world.Radius, extents.x, extents.z) * (1.08f + .037f * i) + 3f;
                    if (!ChooseBearOrbit(ref radius, phase)) continue;
                }
                float length = size * (.88f + .08f * (i % 4));
                var p = CreaturePose.Create(name, group.transform, length);
                if (!p) return;
                var actor = new Actor { pose=p, angle=phase, phase=phase, offset=i%4, radius=radius,
                    speed=(flying?6f:name=="Tumbleweed"?3.3f:1.35f)*(i%3==1?-1:1),
                    flying=flying, bear=bear, afloat=bear, weed=name=="Tumbleweed" };
                if (bear)
                {
                    Vector3 spawn = RoutePoint(radius, phase);
                    spawn.y = world.WaterHeight(spawn) - .85f;
                    p.transform.position = spawn;
                    actor.waves = new SeaLifeDisplacement(group.transform, p.name, length, length * .34f,
                        new Color(.71f, .92f, .99f));
                }
                actors.Add(actor);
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
                float bearPhase = Mathf.Repeat(t, 23);
                float swimSpeed = a.bear && bearPhase >= 12 && bearPhase < 17 ? 1.42f : 1;
                a.angle += Time.deltaTime * a.speed * (brisk ? 2.8f : swimSpeed) / radius;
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
                    float water = world.WaterHeight(pos);
                    if (probe) a.afloat = BearWater(pos);
                    float wake = bearPhase < 12 ? .76f : bearPhase < 17 ? .98f : bearPhase < 20 ? .22f : .85f;
                    clip = bearPhase < 12 ? "Swim in place · route cycle" : bearPhase < 17 ? "Fast swim" :
                        bearPhase < 20 ? "Head dip" : "Resurface";
                    pos.y = water - .85f + .12f * Mathf.Sin(t * 1.6f);
                    if (a.pose.gameObject.activeSelf != a.afloat) a.pose.gameObject.SetActive(a.afloat);
                    if (a.afloat) a.waves.Show(pos, heading, water, wake);
                    else a.waves.Hide();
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
                        brisk?(a.pose.name=="Midnight Marshal"?"Brisk trot":"Brisk pace"):heading.y>.15f?"Climb incline":heading.y<-.15f?"Descend incline":"Walk in place Â· route cycle";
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
