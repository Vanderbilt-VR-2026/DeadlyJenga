using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using DeadlyJenga.Core;
using Random=UnityEngine.Random;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CloudVisit
    {
        sealed class Candy
        {
            public int[] faces;
            public Color32[][] coats=new Color32[8][];
            public Vector3[][] poses=new Vector3[35][];
            public Candy(BinaryReader r)
            {
                int n=r.ReadInt32();
                faces=Indices(r,r.ReadInt32());
                for(int i=0;i<8;i++)coats[i]=Colours(r,n);
                for(int frame=0;frame<35;frame++)
                {
                    var v=poses[frame]=new Vector3[n];
                    for(int j=0;j<n;j++)v[j]=new Vector3(r.ReadInt16(),r.ReadInt16(),r.ReadInt16())*.00025f;
                }
            }
        }
        sealed class Resident
        {
            public int species,tint,node,next=-1,goal=-1,frame=-1,lod=-1;
            public float radius,speed,stride,wait,step,blocked;
            public bool sitting;
            public Mesh mesh;
            public Transform body;
            public Vector3[] track;
            public float[] yaw;
            public Vector3 destination;
        }
        readonly List<Resident> residents=new List<Resident>();
        readonly Candy[,] species=new Candy[18,2];
        Vector3[] cells;
        ushort[] paths;
        int destinations;
        readonly List<Transform> stations=new List<Transform>();
        Transform focus,station;
        bool engaged;
        Vector3 returnPoint;
        Quaternion returnFacing;
        float nextTick;
        void LoadTown()
        {
            using(var data=Open("Candy"))
                for(int i=0;i<18;i++)
                    for(int l=0;l<2;l++)species[i,l]=new Candy(data);
            using var r=Open("People");
            cells=new Vector3[r.ReadInt32()];
            destinations=r.ReadInt32();
            for(int j=0;j<cells.Length;j++)cells[j]=Point(r);
            paths=new ushort[destinations*cells.Length];
            Buffer.BlockCopy(r.ReadBytes(paths.Length*2),0,paths,0,paths.Length*2);
            var occupied=new HashSet<string>();
            int people=r.ReadInt32();
            for(int j=0;j<people;j++)
            {
                var job=Label(r);
                var seat=Label(r);
                occupied.Add(seat);
                var c=new Resident{species=r.ReadInt32(),tint=r.ReadInt32(),node=r.ReadInt32(),sitting=seat!=""};
                var obj=new GameObject("Resident "+c.species+" "+job);
                c.body=obj.transform;
                c.body.SetParent(transform,false);
                c.body.SetPositionAndRotation(Point(r),Quaternion.Euler(0,r.ReadSingle(),0));
                c.radius=r.ReadSingle(); c.speed=r.ReadSingle();
                c.body.localScale=Vector3.one*r.ReadSingle();
                c.stride=r.ReadSingle();
                c.track=new Vector3[r.ReadInt32()];
                c.yaw=new float[c.track.Length];
                for(int t=0;t<c.track.Length;t++)
                {
                    c.track[t]=Point(r);
                    c.yaw[t]=r.ReadSingle();
                    Label(r);
                }
                var center=Point(r);
                float angle=r.ReadSingle(),width=r.ReadSingle();
                if(width>0)
                {
                    var baseObject=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    baseObject.name="Service step";
                    baseObject.transform.SetParent(transform);
                    baseObject.transform.SetPositionAndRotation(center+Vector3.up*.33f,Quaternion.Euler(0,angle,0));
                    baseObject.transform.localScale=new Vector3(width*2,.66f,.96f);
                    baseObject.layer=Layers.Surface;
                    baseObject.AddComponent<CloudGrip>();
                }
                var capsule=obj.AddComponent<CapsuleCollider>();
                capsule.radius=c.radius/c.body.localScale.x;
                capsule.height=c.sitting?1:1.38f;
                capsule.center=Vector3.up*capsule.height*.5f;
                obj.layer=Layers.Surface;
                c.mesh=new Mesh{name=job};
                c.mesh.MarkDynamic();meshes.Add(c.mesh);
                obj.AddComponent<MeshFilter>().sharedMesh=c.mesh;
                c.wait=Random.Range(.3f,6f);
                c.step=Random.value;
                residents.Add(c);
            }
            focus=new GameObject("Activity").transform;
            focus.SetParent(transform);
            int sites=r.ReadInt32();
            for(int j=0;j<sites;j++)
            {
                string id=Label(r),label=Label(r),kind=Label(r),parent=Label(r);
                var pos=Point(r);
                var rotation=Quaternion.Euler(0,r.ReadSingle(),0);
                if(occupied.Contains(id))continue;
                var socket=new GameObject(label+"|"+kind).transform;
                socket.SetParent(parent==""?transform:mounts[parent],false);
                socket.SetLocalPositionAndRotation(pos,rotation);
                stations.Add(socket);
            }
        }
        void TickTown()
        {
            var player=Player.transform;
            if(Time.time>=nextTick)
            {
                float dt=Mathf.Clamp(Time.time-nextTick+.08f,.08f,.2f);
                nextTick=Time.time+.08f;
                foreach(var c in residents)
                {
                    float distance=(c.body.position-player.position).sqrMagnitude;
                    bool walking=Advance(c,dt);
                    if(distance>75*75)continue;
                    int lod=distance<100?1:0;
                    int frame=c.sitting?34:walking?(int)(c.step*12)%12:
                        (int)(Time.time+c.step*31)%15<3?26+(int)((Time.time+c.step)*5)%8:
                        (int)(Time.time+c.step*23)%19<2?18+(int)((Time.time+c.step)*6)%8:
                        12+(int)((Time.time+c.step)*3)%6;
                    if(distance>900)frame=34==frame?34:12;
                    if(c.frame==frame&&c.lod==lod)continue;
                    var art=species[c.species,lod];
                    if(c.lod!=lod)c.mesh.Clear();
                    c.mesh.vertices=art.poses[frame];
                    if(c.lod!=lod)
                    {
                        c.mesh.triangles=art.faces;
                        c.mesh.colors32=art.coats[c.tint];
                    }
                    c.mesh.RecalculateNormals();
                    c.frame=frame;c.lod=lod;
                }
            }
            if(!engaged)
            {
                float best=3.24f;
                station=null;
                foreach(var socket in stations)
                {
                    var delta=socket.position-player.position;
                    float d=delta.sqrMagnitude;
                    if(d<best && Vector3.Dot(delta,ActiveCamera.transform.forward)>-.1f)
                    {best=d;station=socket;}
                }
            }
            bool pressed=Keyboard.current?.eKey.wasPressedThisFrame==true||
                Gamepad.current?.buttonWest.wasPressedThisFrame==true||Player.SelectPressed;
            if(station && pressed)
            {
                engaged=!engaged;
                if(engaged)
                {
                    returnPoint=player.position;returnFacing=player.rotation;
                    Player.InputSuspended=true;
                }
                else
                {
                    Player.InputSuspended=false;
                    Player.Place(returnPoint,returnFacing);
                }
            }
            if(engaged)
            {
                string k=station.name.Split('|')[1];
                float down=k=="sit"||k=="bed"||k=="boat"||k=="cup"||k=="wheel"||k=="pony"?.55f:0;
                player.SetPositionAndRotation(station.position-Vector3.up*down,station.rotation);
            }
            focus.name=engaged?"Activity • Leave":station?"Activity • "+station.name.Split('|')[0]:"Activity";
        }
        bool Advance(Resident c,float dt)
        {
            if(c.sitting||(c.wait-=dt)>0)return false;
            if(c.next<0)
            {
                if(c.node>=0)
                {
                    if(c.goal<0)c.goal=Random.Range(0,destinations);
                    int cell=paths[c.goal*cells.Length+c.node];
                    if(cell==65535){c.goal=-1;c.wait=Random.Range(3,17);return false;}
                    c.next=cell;
                    c.destination=cells[cell];
                }
                else if(c.track.Length>0)
                {
                    c.next=Random.Range(0,c.track.Length);
                    c.destination=c.track[c.next];
                }
                else return false;
            }
            var from=c.body.position;
            var delta=c.destination-from;
            if(delta.sqrMagnitude<.008f)
            {
                if(c.node>=0)c.node=c.next;
                else
                {
                    c.body.rotation=Quaternion.Euler(0,c.yaw[c.next],0);
                    c.wait=Random.Range(4,17);
                }
                c.next=-1;return false;
            }
            var aim=Vector3.ProjectOnPlane(delta,Vector3.up);
            if(aim.sqrMagnitude>.0001f)c.body.rotation=Quaternion.Slerp(c.body.rotation,Quaternion.LookRotation(-aim),dt*6);
            var point=Vector3.MoveTowards(from,c.destination,c.speed*dt);
            bool blocked=(point-Player.transform.position).sqrMagnitude<.64f;
            foreach(var other in residents)
            {
                if(c==other)continue;
                float r=c.radius+other.radius;
                var pos=other.body.position;
                if((point-pos).sqrMagnitude<r*r&&(point-pos).sqrMagnitude<(from-pos).sqrMagnitude)
                {blocked=true;break;}
            }
            if(blocked)
            {
                if((c.blocked+=dt)>1.7f){c.next=c.goal=-1;c.blocked=0;c.wait=Random.Range(.4f,1.8f);}
                return false;
            }
            c.blocked=0;
            c.step+=(point-from).magnitude/Mathf.Max(.12f,c.stride);
            c.body.position=point;
            return true;
        }
    }
}
