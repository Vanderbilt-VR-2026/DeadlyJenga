using System;
using System.IO;
using System.IO.Compression;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CloudVisit : MonoBehaviour, ISessionInfo, IWorldQuery
    {
        public IPlayableCharacter Player {get; private set;}
        public IPlayableCharacter Hand => null;
        public bool IsVR => Player?.IsVR ?? false;
        public Camera ActiveCamera => Player?.ViewCamera;
        public bool MenuOpen => false;
        public bool PlayingHand => false;
        public bool MenuSelectPressed => Player?.SelectPressed ?? false;
        public bool MenuSelectHeld => Player?.SelectHeld ?? false;
        public bool CanEditWorld => false;
        public ISurvivorBotPopulation SurvivorBots => null;
        public IBotPopulation HandBots => null;
        public IMultiplayerControls Multiplayer => null;
        public IDemoControls Demo => null;
        public ISocialControls Social => null;
        public void SetMenu(bool open) { if(open) Leave(); }
        public void SetRole(bool hand) {}
        public void ResetMap() => Respawn();
        public float WaterHeight(Vector3 p) => -3;
        public bool IsSheltered(Vector3 p) => Physics.Raycast(p,Vector3.up,15,1<<Layers.Surface);
        public Vector3 SafeSpawnPoint() => spawn;
        public IReadOnlyList<Rigidbody> Blocks => Array.Empty<Rigidbody>();
        public Vector3 Center => Vector3.zero;
        public float TopHeight => 65;
        public float Radius => 180;
        public float StepHeight => 1;
        public Bounds PlayableBounds => new Bounds(Vector3.up*30,new Vector3(340,100,340));
        Vector3 spawn = new Vector3(-18.65f,3.1f,-31);
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly Dictionary<string,Transform> mounts = new Dictionary<string,Transform>();
        readonly Dictionary<int,Transform> animated = new Dictionary<int,Transform>();
        bool leaving;
        float started;
        struct PoseKey
        {
            public Vector3 p,s;
            public Quaternion q;
            public PoseKey(BinaryReader r)
            {
                p=Point(r);
                q=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                s=Point(r);
            }
            public void Apply(Transform t, PoseKey b, float blend)
            {
                t.SetPositionAndRotation(Vector3.Lerp(p,b.p,blend),Quaternion.Slerp(q,b.q,blend));
                t.localScale=Vector3.Lerp(s,b.s,blend);
            }
        }
        PoseKey[,] keys;
        static Vector3 Point(BinaryReader r) => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static string Label(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
        static BinaryReader Open(string file,bool zipped=true)
        {
            var asset=Resources.Load<TextAsset>("CloudSocial/"+file);
            if(!asset) throw new InvalidDataException(file);
            var bytes=asset.bytes;
            Resources.UnloadAsset(asset);
            Stream stream=new MemoryStream(bytes);
            if(zipped)
            {
                using var zip=new GZipStream(stream,CompressionMode.Decompress);
                var raw=new MemoryStream();
                zip.CopyTo(raw);
                raw.Position=0;
                stream=raw;
            }
            return new BinaryReader(stream);
        }
        internal void Begin(HomeSession home)
        {
            Services.World=this;
            Services.Session=this;
            StartCoroutine(Load(home));
        }
        IEnumerator Load(HomeSession home)
        {
            yield return null;
            using(var r=Open("Motion",false))
            {
                int count=r.ReadInt32(), frames=r.ReadInt32();
                keys=new PoseKey[frames,count];
                for(int i=0;i<frames;i++)
                    for(int j=0;j<count;j++)keys[i,j]=new PoseKey(r);
            }
            int ordinal=0;
            for(int section=0;section<13;section++)
            {
                using var r=Open("Part"+section.ToString("000"));
                double until=Time.realtimeSinceStartupAsDouble+.035;
                while(r.BaseStream.Position<r.BaseStream.Length)
                {
                    BuildPiece(r,ordinal++);
                    if(Time.realtimeSinceStartupAsDouble>until)
                    {
                        yield return null;
                        until=Time.realtimeSinceStartupAsDouble+.035;
                    }
                }
                yield return null;
            }
            // Foil parcels at the south entrance double as traversal steps.
            Parcel(-12,-26,2.35f);
            Parcel(-12,-23.8f,5.6f);
            LoadTown();
            LoadFleet();
            yield return null;
            Physics.SyncTransforms();
            if(Physics.Raycast(spawn+Vector3.up,Vector3.down,out var hit,3,1<<Layers.Surface))
                spawn=hit.point+Vector3.up*.14f;
            started=Time.time;
            var prefab=IslandLobbyCatalog.Runtime(home.catalog).survivorPrefab;
            home.gameObject.SetActive(false);
            Player=Instantiate(prefab).GetComponent<IPlayableCharacter>();
            Player.PrepareForSession();
            Respawn();
            Player.ViewCamera.farClipPlane=650;
            Cursor.lockState=CursorLockMode.Locked;
            Cursor.visible=false;
        }
        void Parcel(float x,float z,float height)
        {
            var parcel=new GameObject("Sugar parcel");
            parcel.layer=Layers.Surface;
            parcel.transform.SetParent(transform);
            parcel.transform.position=new Vector3(x,2.74f+height*.5f,z);
            parcel.AddComponent<BoxCollider>().size=new Vector3(2.4f,height,2.2f);
            parcel.AddComponent<CloudGrip>();
        }
        void BuildPiece(BinaryReader r,int ordinal)
        {
            string label=Label(r);
            int n=r.ReadInt32(),tri=r.ReadInt32(),key=r.ReadInt32();
            var pose=new PoseKey(r);
            var min=Point(r);
            var scale=Point(r)/65535;
            var obj=new GameObject(label);
            var t=obj.transform;
            t.SetParent(transform,false);
            pose.Apply(t,pose,0);
            mounts[label.Split('|')[0]]=t;
            if(key>=0)animated.Add(key,t);
            if(n==0)return;
            var vertices=new Vector3[n];
            for(int j=0;j<n;j++)
                vertices[j]=min+new Vector3(r.ReadUInt16()*scale.x,r.ReadUInt16()*scale.y,r.ReadUInt16()*scale.z);
            var mesh=new Mesh{name=label,indexFormat=n>65534?IndexFormat.UInt32:IndexFormat.UInt16};
            meshes.Add(mesh);
            mesh.vertices=vertices;
            mesh.SetColors(Colours(r,n));
            mesh.triangles=Indices(r,tri);
            mesh.RecalculateNormals();
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            if(ordinal<61||key>=0||label.Contains("glints")||label.Contains("Steam"))return;
            var extent=Vector3.Scale(mesh.bounds.size,pose.s);
            if(extent.sqrMagnitude<.09f)return;
            obj.layer=Layers.Surface;
            obj.AddComponent<MeshCollider>().sharedMesh=mesh;
            obj.AddComponent<CloudGrip>();
        }
        static Color32[] Colours(BinaryReader r,int n)
        {
            var c=new Color32[n];
            for(int i=0;i<n;i++) c[i]=new Color32(r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte());
            return c;
        }
        static int[] Indices(BinaryReader r,int n)
        {
            var a=new int[n*3];
            Buffer.BlockCopy(r.ReadBytes(n*12),0,a,0,n*12);
            return a;
        }
        void Respawn()
        {
            Player.InputSuspended=false;
            Player.Place(spawn,Quaternion.identity);
        }
        bool triggerDown,menuDown;
        bool xrSelect;
        static bool Button(UnityEngine.XR.XRNode hand,UnityEngine.XR.InputFeatureUsage<bool> usage)
            => UnityEngine.XR.InputDevices.GetDeviceAtXRNode(hand).TryGetFeatureValue(usage,out bool held)&&held;
        void LateUpdate()
        {
            if(leaving)return;
            bool trigger=IsVR&&(Button(UnityEngine.XR.XRNode.LeftHand,UnityEngine.XR.CommonUsages.triggerButton)||
                Button(UnityEngine.XR.XRNode.RightHand,UnityEngine.XR.CommonUsages.triggerButton));
            bool menu=IsVR&&Button(UnityEngine.XR.XRNode.LeftHand,UnityEngine.XR.CommonUsages.menuButton);
            xrSelect=trigger&&!triggerDown;
            bool close=menu&&!menuDown;
            triggerDown=trigger;menuDown=menu;
            if(close||Keyboard.current?.escapeKey.wasPressedThisFrame==true||Gamepad.current?.startButton.wasPressedThisFrame==true||Player?.MenuPressed==true)
            { Leave();return; }
            if(Player==null)return;
            float frame=(Time.time-started)%24*4;
            int i=(int)frame;
            foreach(var pair in animated)keys[i,pair.Key].Apply(pair.Value,keys[i+1,pair.Key],frame-i);
            if(Player.transform.position.y<.6f && !engaged)Respawn();
            TickTown();
        }
        void Leave()
        {
            if(leaving)return;
            leaving=true;
            SceneManager.LoadScene("Home");
        }
        void OnDestroy()
        {
            if(ReferenceEquals(Services.Session,this))Services.Session=null;
            if(ReferenceEquals(Services.World,this))Services.World=null;
            foreach(var mesh in meshes)if(mesh)Destroy(mesh);
        }
    }

    sealed class CloudGrip : MonoBehaviour,IClimbable
    {
        public bool CanClimb => true;
        public float Grip => 1;
        public Transform Anchor => transform;
        public Rigidbody Body => null;
        public Transform Visual => transform;
    }
}
