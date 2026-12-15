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
            if(!activity||!guest)return;
            var anchor=activity.parent;
            if(anchor==transform||!anchor)
            {
                if(lastAction){effect.Stop();lastAction=null;guest.gameObject.SetActive(false);}
                return;
            }
            bool first=lastAction!=anchor;
            if(first)
            {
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
            if(action=="drive")return;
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
                bool close=(t.position-eye.transform.position).sqrMagnitude<.2f;
                t.gameObject.SetActive(!close&&t.localScale.sqrMagnitude>.000001f);
            }
            if(effect.isPlaying&&Time.time-began>1.5f)effect.Stop();
        }
    }
}
