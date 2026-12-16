using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    sealed partial class CloudView
    {
        struct Joint
        {
            public Vector3 point,scale;
            public Quaternion rotation;
            public Joint(BinaryReader r)
            {
                point=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                rotation=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                scale=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            }
        }
        readonly Dictionary<string,Joint[,]> actions=new Dictionary<string,Joint[,]>();
        readonly Dictionary<string,string> effects=new Dictionary<string,string>
        {
            {"wheel","Skywheel"},
            {"pony","Praline carousel"},
            {"boat","Honey gondolas"},
            {"cup","Tea dance"},
            {"tap","Lotus fountain"},
            {"bell","Quarter bell"},
            {"drink","Porcelain service"},
            {"tea","Porcelain service"},
            {"fondue","Porcelain service"},
            {"mix","Copper room"},
            {"toy","Roller belt"},
            {"water","Lotus fountain"},
            {"flower","Orchard birds"},
            {"prize","Sugar orbits"},
            {"scope","Sugar orbits"},
            {"eat","Bean tubes"},
            {"bake","Copper room"}
        };
        Transform guest;
        Transform[] joints;
        AudioSource effect;
        Transform lastAction;
        readonly List<Renderer> hidden=new List<Renderer>();
        Vector3 localEye;
        Quaternion localLook;
        bool cutaway;
        Vector3 framedOffset;
        void BeginActivity()
        {
            var player=DeadlyJenga.Core.Services.Session.Player;
            foreach(var part in player.gameObject.GetComponentsInChildren<Renderer>(true))
            {
                if(part.forceRenderingOff||part.transform.IsChildOf(eye.transform))continue;
                part.forceRenderingOff=true;
                hidden.Add(part);
            }
            cutaway=!player.IsVR;
            framedOffset=Vector3.zero;
            localEye=eye.transform.localPosition;
            localLook=eye.transform.localRotation;
        }
        void EndActivity()
        {
            foreach(var part in hidden)if(part)part.forceRenderingOff=false;
            hidden.Clear();
            if(cutaway&&eye)eye.transform.SetLocalPositionAndRotation(localEye,localLook);
            cutaway=false;
        }
        void Follow(Vector3 at,Vector3 offset)
        {
            if(!cutaway)return;
            Vector3 target=at+offset;
            if(Physics.SphereCast(at,.11f,offset.normalized,out var obstacle,offset.magnitude,
                1<<DeadlyJenga.Core.Layers.Surface,QueryTriggerInteraction.Ignore)&&obstacle.distance>.5f)
                target=at+offset.normalized*Mathf.Max(.45f,obstacle.distance-.09f);
            eye.transform.SetPositionAndRotation(target,Quaternion.LookRotation(at-target,Vector3.up));
        }
        int piano;
        float began;
        void LoadActions()
        {
            using var r=new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("CloudSocial/Actions").bytes));
            string Name()=>Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
            guest=new GameObject("Guest").transform;
            guest.SetParent(transform,false);
            guest.gameObject.SetActive(false);
            joints=new Transform[r.ReadInt32()];
            for(int i=0;i<joints.Length;i++)
            {
                string id=Name();
                bool square=id=="Gift"||id=="Pages"||id=="Cover"||id=="Bow";
                var part=GameObject.CreatePrimitive(square?PrimitiveType.Cube:PrimitiveType.Sphere);
                part.GetComponent<Collider>().enabled=false;
                Destroy(part.GetComponent<Collider>());
                part.name=id;
                joints[i]=part.transform;
                joints[i].SetParent(guest,false);
                var filter=part.GetComponent<MeshFilter>();
                var mesh=filter.mesh;
                var colors=new Color32[mesh.vertexCount];
                Color32 tint=id.StartsWith("Eye")?new Color32(43,16,46,191):
                    id=="Cup"||id=="Cover"||id=="Stream"?new Color32(64,216,255,178):
                    id=="Filling"||id=="Cookie"||id=="Tool"?new Color32(136,63,39,142):
                    id=="Gift"||id=="Nose"?new Color32(255,83,99,172):
                    id=="Pages"?new Color32(255,246,214,111):new Color32(255,186,56,176);
                for(int j=0;j<colors.Length;j++)colors[j]=tint;
                mesh.colors32=colors;parcels.Add(mesh);
                part.GetComponent<Renderer>().sharedMaterial=glaze;
            }
            while(r.BaseStream.Position<r.BaseStream.Length)
            {
                string id=Name();
                var clip=new Joint[16,joints.Length];
                for(int frame=0;frame<16;frame++)
                    for(int j=0;j<joints.Length;j++)clip[frame,j]=new Joint(r);
                actions.Add(id,clip);
            }
            effect=Speaker(Vector3.zero,3,.34f);
        }
        void LateUpdate()
        {
            TrackCars();
            TrackShoppers();
            TrackPedestrians();
            UpdateCamera();
            if(!activity||!guest)return;
            var anchor=activity.parent;
            if(anchor==transform||!anchor)
            {
                if(lastAction){EndActivity();effect.Stop();lastAction=null;guest.gameObject.SetActive(false);}
                return;
            }
            bool first=lastAction!=anchor;
            if(first)
            {
                BeginActivity();
                lastAction=anchor;
                began=Time.time;
                string kind=anchor.name.Split('|')[1];
                effect.transform.position=anchor.position;
                effect.Stop();
                if(effects.TryGetValue(kind,out var sound))
                {
                    effect.clip=Resources.Load<AudioClip>("CloudSocial/"+sound);
                    effect.Play();
                }
                if(kind=="piano")
                {
                    var note=Resources.Load<AudioClip>("CloudSocial/Piano"+piano);
                    piano=(piano+1)%8;
                    if(note)effect.PlayOneShot(note);
                }
                if(kind=="lamp")
                {
                    var lamp=anchor.GetComponent<Light>();
                    if(lamp)lamp.enabled=!lamp.enabled;
                    else
                    {
                        lamp=anchor.gameObject.AddComponent<Light>();
                        lamp.color=new Color(1,.66f,.28f);lamp.range=4;lamp.intensity=4;
                    }
                    var bulb=anchor.position+Vector3.up*1.25f;
                    glaze.SetVector("_ReadingLight",new Vector4(bulb.x,bulb.y,bulb.z,lamp.enabled?1:0));
                }
            }
            string action=anchor.name.Split('|')[1];
            if(action=="drive")
            {
                var car=anchor.parent;
                Follow(car.position+Vector3.up*1.65f,Vector3.up*2.75f-car.forward*5.6f);
                return;
            }
            float level=action=="sleep"?.4f:action=="sit"||action=="tea"||action=="boat"||action=="cup"?.66f:1.05f;
            var aim=anchor.position+Vector3.up*level+anchor.forward*.22f;
            if(cutaway&&framedOffset==Vector3.zero)
            {
                float best=-1;
                for(int j=0;j<10;j++)
                {
                    float yaw=(j%2==0?1:-1)*(83-(j/2)*17);
                    var offset=Quaternion.Euler(0,yaw,0)*Vector3.back*2.6f+Vector3.up*(j<4?.82f:1.08f);
                    float room=offset.magnitude;
                    if(Physics.SphereCast(aim,.14f,anchor.rotation*offset.normalized,out var hit,room,
                        1<<DeadlyJenga.Core.Layers.Surface,QueryTriggerInteraction.Ignore))room=hit.distance;
                    if(room-j*.04f<=best)continue;
                    best=room-j*.04f;
                    framedOffset=offset;
                }
            }
            Follow(aim,anchor.rotation*framedOffset);
            if(anchor.position.y>6.3f&&anchor.parent==transform)action+=" loft";
            if(!actions.TryGetValue(action,out var poses))return;
            guest.gameObject.SetActive(true);
            guest.SetPositionAndRotation(anchor.position,anchor.rotation);
            float phase=(Time.time-began)*8%16;
            int a=(int)phase,b=(a+1)%16;
            for(int j=0;j<joints.Length;j++)
            {
                var t=joints[j];
                var from=poses[a,j];var to=poses[b,j];
                t.SetLocalPositionAndRotation(Vector3.Lerp(from.point,to.point,phase-a),Quaternion.Slerp(from.rotation,to.rotation,phase-a));
                t.localScale=Vector3.Lerp(from.scale,to.scale,phase-a);
                bool close=!cutaway&&(t.position-eye.transform.position).sqrMagnitude<.2f;
                t.gameObject.SetActive(!close&&t.localScale.sqrMagnitude>.000001f);
            }
            if(effect.isPlaying&&Time.time-began>1.5f)effect.Stop();
        }
    }
}
