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
            public Vector3 destination,position;
        }
        readonly List<Resident> residents=new List<Resident>();
        readonly Candy[,] species=new Candy[18,2];
        Vector3[] cells;
        ushort[] paths;
        int destinations;
        readonly List<Transform> stations=new List<Transform>();
        Transform focus,station;
        bool engaged;
        Transform shown;
        bool wasEngaged;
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
                c.position=c.body.position;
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
        readonly List<Transform> fleet=new List<Transform>();
        byte[] roads;
        float speed;
        Transform car;
        void LoadFleet()
        {
            using var road=Open("Lanes");
            roads=road.ReadBytes(2048*2048*2);
            using var r=Open("Fleet");
            for(int j=0;j<3;j++)
            {
                BuildPiece(r,-1);
                var t=transform.GetChild(transform.childCount-1);
                fleet.Add(t);
                var box=t.gameObject.AddComponent<BoxCollider>();
                box.center=Vector3.up*.7f;
                box.size=new Vector3(j==0?2.5f:1.9f,1.4f,j==1?4.6f:3.2f);
                t.gameObject.layer=Layers.Surface;
                foreach(float side in new[]{-1f,1f})
                {
                    var door=new GameObject("Drive "+t.name+"|drive").transform;
                    door.SetParent(t,false);
                    door.localPosition=new Vector3(side*1.65f,.15f,0);
                    stations.Add(door);
                }
            }
        }
        static int RoadIndex(Vector3 pos)
        {
            int x=Mathf.RoundToInt(pos.x*10)+1024,z=Mathf.RoundToInt(pos.z*10)+1024;
            return x<0||z<0||x>=2048||z>=2048?-1:z*2048+x;
        }
        void Drive()
        {
            var keyboard=Keyboard.current;
            var stick=Gamepad.current?.leftStick.ReadValue()??Vector2.zero;
            if(keyboard!=null)
            {
                if(keyboard.wKey.isPressed)stick.y=1;
                if(keyboard.sKey.isPressed)stick.y=-1;
                if(keyboard.aKey.isPressed)stick.x=-1;
                if(keyboard.dKey.isPressed)stick.x=1;
            }
            if(IsVR&&UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand)
                .TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis,out var axis))stick=axis;
            int type=fleet.IndexOf(car);
            float dt=Mathf.Min(Time.deltaTime,.06f);
            speed=Mathf.MoveTowards(speed,Mathf.Clamp(stick.y,-.35f,1)*(11+type*2),dt*(stick.y==0?10:7));
            var yaw=car.rotation*Quaternion.Euler(0,stick.x*Mathf.Clamp(speed*22,-100,100)*dt,0);
            var pos=car.position+yaw*Vector3.forward*(speed*dt);
            int i=RoadIndex(pos);
            var front=yaw*Vector3.forward*(type==1?1.4f:.8f);
            int a=RoadIndex(pos+front),b=RoadIndex(pos-front);
            bool clear=i>=0&&a>=0&&b>=0&&roads[i]>=95&&roads[a]>=95&&roads[b]>=95;
            foreach(var t in fleet)if(t!=car&&(pos-t.position).sqrMagnitude<15)clear=false;
            foreach(var c in residents)
                if((pos-c.body.position).sqrMagnitude<4.6f&&(pos-c.body.position).sqrMagnitude<(car.position-c.body.position).sqrMagnitude)clear=false;
            if(clear)
            {
                pos.y=2+roads[i+4194304]*.01f;
                car.SetPositionAndRotation(pos,yaw);
            }
            else speed=0;
            Player.transform.SetPositionAndRotation(car.position+Vector3.up*.58f,car.rotation);
        }
        InputAction use;
        bool pendingUse,useHeld;
        void OnEnable()
        {
            use=new InputAction("Use city station",InputActionType.Button);
            use.AddBinding("<Keyboard>/e");
            use.AddBinding("<Gamepad>/buttonWest");
            use.performed+=OnUse;
            use.Enable();
        }
        void OnUse(InputAction.CallbackContext context)
        {
            if(Player!=null)pendingUse=true;
        }
        void OnDisable()
        {
            pendingUse=false;
            if(use==null)return;
            use.performed-=OnUse;
            use.Dispose();
            use=null;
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
                    if(d<best && Vector3.Dot(delta,ActiveCamera.transform.forward)>-.1f &&
                        !Physics.Linecast(ActiveCamera.transform.position,socket.position+Vector3.up*.52f,1<<Layers.Surface,QueryTriggerInteraction.Ignore))
                    {best=d;station=socket;}
                }
            }
            bool held=Gamepad.current?.buttonWest.isPressed==true;
            foreach(var device in InputSystem.devices)
                if(device is Keyboard keyboard&&keyboard.eKey.isPressed)held=true;
            bool pressed=xrSelect||(!useHeld&&(pendingUse||held))||(IsVR&&Player.SelectPressed);
            useHeld=held;
            pendingUse=false;
            if(station && pressed)
            {
                engaged=!engaged;
                if(engaged)
                {
                    focus.SetParent(station,false);
                    if(station.name.EndsWith("|drive"))car=station.parent;
                    returnPoint=player.position;returnFacing=player.rotation;
                    Player.InputSuspended=true;
                }
                else
                {
                    focus.SetParent(transform,false);
                    if(car)
                    {
                        returnPoint=station.position;
                        returnFacing=car.rotation;
                        car=null;speed=0;
                    }
                    Player.InputSuspended=false;
                    Player.Place(returnPoint,returnFacing);
                }
            }
            if(engaged&&car)Drive();
            else if(engaged)
            {
                string k=station.name.Split('|')[1];
                float down=k=="sit"||k=="sleep"||k=="tea"||k=="piano"||k=="fondue"||k=="boat"||k=="cup"||k=="wheel"||k=="pony"?.69f:0;
                player.SetPositionAndRotation(station.position-Vector3.up*down,station.rotation);
            }
            if(shown==station&&wasEngaged==engaged)return;
            shown=station;wasEngaged=engaged;
            focus.name=car?"Activity • Exit car":engaged?"Activity • Leave":station?"Activity • "+station.name.Split('|')[0]:"Activity";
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
            foreach(var t in fleet)if((point-t.position).sqrMagnitude<4.6f&&(point-t.position).sqrMagnitude<(from-t.position).sqrMagnitude)blocked=true;
            foreach(var other in residents)
            {
                if(c==other)continue;
                float r=c.radius+other.radius;
                var pos=other.position;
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
            c.position=point;c.body.position=point;
            return true;
        }
    }
}
