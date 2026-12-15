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
    public sealed class MainlandVisit : MonoBehaviour, ISessionInfo, IWorldQuery, IMainlandLayout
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
        public Vector3 SafeSpawnPoint() => Arrival;
        public IReadOnlyList<Rigidbody> Blocks => Array.Empty<Rigidbody>();
        public Vector3 Center => Vector3.zero;
        public float TopHeight => 65;
        public float Radius => 430;
        public float StepHeight => 1;
        public Bounds PlayableBounds => new Bounds(Vector3.up*30,new Vector3(580,100,620));

        public int Seed { get; private set; }
        public int Count => places.Length;
        public Vector3 Arrival { get; private set; }
        public bool Plotted { get; private set; }
        public Transform Building(int id) => places[id];
        public Rect Footprint(int id) => sizes[id];
        Transform[] places = Array.Empty<Transform>();
        Rect[] sizes;
        Quaternion facing;
        bool leaving, menuDown;

        internal void Begin(HomeSession home)
        {
            Services.World=this;
            Services.Session=this;
            StartCoroutine(Load(home));
        }

        static Vector3 Point(BinaryReader r) => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());

        IEnumerator Load(HomeSession home)
        {
            yield return null;
            var file=Resources.Load<TextAsset>("Mainland/Parcels");
            using var reader=new BinaryReader(new MemoryStream(file.bytes));
            Resources.UnloadAsset(file);
            int count=reader.ReadInt32();
            places=new Transform[count];
            sizes=new Rect[count];
            var offsets=new long[count];
            var floors=new int[count];
            for(int i=0;i<count;i++)
            {
                var lot=new GameObject(Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32())));
                lot.layer=Layers.Surface;
                places[i]=lot.transform;
                places[i].SetParent(transform,false);
                floors[i]=reader.ReadInt32();
                sizes[i]=Rect.MinMaxRect(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                offsets[i]=reader.BaseStream.Position;
                int boxes=reader.ReadInt32();
                reader.BaseStream.Position+=boxes*24;
            }
            Seed=PlayerPrefs.GetInt("MainlandSeed",Guid.NewGuid().GetHashCode());
            Debug.Log("Candy Mainland seed "+Seed);
            var lots=MainlandPlots.Streets(sizes,Seed);
            if(!MainlandPlots.Fit(sizes,lots,Seed,out var ids)) { Leave();yield break; }
            float best=float.MaxValue;
            for(int i=0;i<count;i++)
            {
                var t=places[i];
                var lot=lots[ids[i]];
                var pad=lot.pad;
                var center=new Vector3(pad.center.x,lot.elevation,pad.center.y);
                var rotation=lot.north?Quaternion.Euler(0,180,0):Quaternion.identity;
                t.SetPositionAndRotation(center-rotation*new Vector3(sizes[i].center.x,0,sizes[i].yMin+pad.height*.5f-1),rotation);
                var door=t.TransformPoint(0,.13f,sizes[i].yMin-5);
                if(door.sqrMagnitude<best)
                {
                    best=door.sqrMagnitude;
                    Arrival=door;
                    facing=rotation;
                }
            }
            Plotted=true;
            gameObject.layer=Layers.Surface;
            var ground=gameObject.AddComponent<BoxCollider>();
            ground.center=Vector3.down*.25f;
            ground.size=new Vector3(580,.5f,620);
            int budget=0;
            for(int i=0;i<count;i++)
            {
                var t=places[i];
                reader.BaseStream.Position=offsets[i];
                int n=reader.ReadInt32();
                for(int j=0;j<n;j++)
                {
                    var box=t.gameObject.AddComponent<BoxCollider>();
                    box.center=Point(reader);
                    box.size=Point(reader);
                    if(++budget>=180) { budget=0;yield return null; }
                }
                for(int k=1;k<floors[i];k++)
                {
                    var ramp=new GameObject("Stair slope");
                    ramp.layer=Layers.Surface;
                    ramp.transform.SetParent(t,false);
                    ramp.transform.localPosition=new Vector3(0,k*4.8f-2.44f,8.16f);
                    ramp.transform.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(4.8f,8.4f)*Mathf.Rad2Deg);
                    ramp.AddComponent<BoxCollider>().size=new Vector3(9.68f,.18f,2.52f);
                }
            }
            var warmup=GetComponent<IMainlandWarmup>();
            float until=Time.realtimeSinceStartup+30;
            while(warmup!=null && !warmup.Ready && Time.realtimeSinceStartup<until) yield return null;
            Physics.SyncTransforms();
            var prefab=IslandLobbyCatalog.Runtime(home.catalog).survivorPrefab;
            home.gameObject.SetActive(false);
            Player=Instantiate(prefab).GetComponent<IPlayableCharacter>();
            Player.PrepareForSession();
            Respawn();
            Player.ViewCamera.farClipPlane=1000;
            Cursor.lockState=CursorLockMode.Locked;
            Cursor.visible=false;
        }

        void Respawn()
        {
            if(Player==null)return;
            Player.InputSuspended=false;
            Player.Place(Arrival,facing);
        }

        void LateUpdate()
        {
            if(leaving)return;
            bool menu=IsVR && UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand)
                .TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton,out bool held) && held;
            if((menu&&!menuDown)||Keyboard.current?.escapeKey.wasPressedThisFrame==true||
               Gamepad.current?.startButton.wasPressedThisFrame==true||Player?.MenuPressed==true)
            { Leave();return; }
            menuDown=menu;
            if(Player!=null && Player.transform.position.y < -2)Respawn();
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
        }
    }
}
