using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    [DefaultExecutionOrder(310)]
    sealed partial class CloudView : MonoBehaviour
    {
        readonly List<Mesh> parcels=new List<Mesh>();
        Material glaze,sky;
        Text hint;
        Transform activity;
        Camera eye;
        Canvas visitorHint;
        readonly CastlePrototype.SocialFollow follow = new CastlePrototype.SocialFollow();

        void OnDisable() => follow.Release();

        void UpdateCamera()
        {
            var session = Services.Session;
            if (!eye || !ReferenceEquals(session?.ActiveCamera, eye) || cutaway)
                follow.Release();
            else
                follow.Draw(session, transform, Application.isFocused || Application.isBatchMode, "Cloud follow camera");
            var camera = follow.Active ? follow.View : eye;
            if (visitorHint && camera && visitorHint.worldCamera != camera)
            {
                visitorHint.transform.SetParent(camera.transform, false);
                visitorHint.worldCamera = camera;
            }
        }
        sealed class Voice
        {
            public Transform actor;
            public Vector3 last;
            public float next;
            public int type;
            public MeshRenderer visual;
        }
        readonly List<Voice> voices=new List<Voice>();
        readonly AudioSource[] pool=new AudioSource[12];
        readonly Dictionary<string,AudioClip> clips=new Dictionary<string,AudioClip>();
        static readonly string[] steps={"Jelly","Shell","Jelly","Shell","Jelly","Shell","Shell","Powder","Crumb","Jelly","Crumb","Shell","Jelly","Crumb","Jelly","Jelly","Crumb","Shell"};
        AudioSource Speaker(Vector3 pos,float radius,float gain)
        {
            var source=new GameObject("City ambience").AddComponent<AudioSource>();
            source.transform.SetParent(transform);
            source.transform.position=pos;
            source.spatialBlend=1;
            source.rolloffMode=AudioRolloffMode.Linear;
            source.minDistance=radius*.45f;
            source.maxDistance=radius*3;
            source.volume=gain;
            source.playOnAwake=false;
            return source;
        }
        IEnumerator Start()
        {
            while(Services.Session?.Player==null)yield return null;
            eye=Services.Session.ActiveCamera;
            eye.clearFlags=CameraClearFlags.Skybox;
            sky=new Material(Resources.Load<Shader>("CloudSocial/Daylight"));
            sky.SetTexture("_SkyTex",Resources.Load<Texture2D>("CloudSocial/Apricot"));
            RenderSettings.skybox=sky;
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.71f,.83f,1);
            RenderSettings.ambientEquatorColor=new Color(.74f,.63f,.58f);
            RenderSettings.ambientGroundColor=new Color(.39f,.26f,.31f);
            var light=new GameObject("Apricot sunlight").AddComponent<Light>();
            light.transform.SetParent(transform);
            light.type=LightType.Directional;
            light.transform.rotation=Quaternion.LookRotation(new Vector3(.5f,-.7f,.35f));
            light.color=new Color(1,.92f,.81f);
            light.intensity=1.35f;
            light.shadows=LightShadows.Soft;
            light.shadowBias=.025f;
            RenderSettings.sun=light;
            BuildKingdom();
            glaze=new Material(Resources.Load<Shader>("CloudSocial/Confection"));
            glaze.SetTexture("_SkyTex",sky.GetTexture("_SkyTex"));
            var filters=GetComponentsInChildren<MeshFilter>();
            FinishCity(filters);
            foreach(var f in filters)
            {
                if(f.GetComponent<MeshRenderer>())continue;
                // The new shore covers the coarse fringe. The panorama supplies the distant cloud floor.
                if(ReplacedCloud(f.name))continue;
                var renderer=f.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=glaze;
                FinishShop(renderer);
                StreetFinish(renderer);
                if(f.name.Contains("Interior")||f.name.Contains(" | Near")||f.name.Contains("Ground floor")||f.name.Contains("Upper floor"))rooms.Add(renderer);
                if(f.name.StartsWith("Resident "))
                {
                    voices.Add(new Voice{actor=f.transform,last=f.transform.position,visual=renderer,
                        type=int.Parse(f.name.Split(' ')[1]),next=Time.time+Random.value*3});
                }
                else if(f.name=="Hole Shot"||f.name=="Split Decision"||f.name=="Roller Bonbon")
                {
                    if(f.TryGetComponent<BoxCollider>(out var body))cars.Add(body);
                    var motor=Speaker(f.transform.position,4,.24f);
                    motor.transform.SetParent(f.transform,true);
                    motor.clip=Resources.Load<AudioClip>("CloudSocial/"+f.name);
                    motor.loop=true;
                    StartCoroutine(Engine(motor));
                }
                else if(renderer.bounds.size.sqrMagnitude>9000)renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            foreach(var box in GetComponentsInChildren<BoxCollider>())
            {
                if(box.name!="Sugar parcel")continue;
                for(int i=0;i<3;i++)
                {
                    var foil=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(foil.GetComponent<Collider>());
                    foil.transform.SetParent(box.transform,false);
                    foil.transform.localScale=i==0?box.size:i==1?
                        new Vector3(.24f,box.size.y+.015f,2.22f):new Vector3(2.42f,.24f,2.23f);
                    var filter=foil.GetComponent<MeshFilter>();
                    var mesh=filter.mesh;
                    var colors=new Color32[mesh.vertexCount];
                    for(int j=0;j<colors.Length;j++)colors[j]=i>0?new Color32(255,197,65,231):
                        box.size.y<3?new Color32(15,213,196,155):new Color32(245,60,119,160);
                    mesh.colors32=colors;
                    mesh.uv2=null;
                    foil.GetComponent<Renderer>().sharedMaterial=glaze;
                    parcels.Add(mesh);
                }
            }
            activity=transform.Find("Activity");
            if(!activity)foreach(Transform t in transform)if(t.name.StartsWith("Activity •"))activity=t;
            LoadActions();
            var canvas=new GameObject("Visitor hint",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;
            visitorHint=canvas;
            canvas.worldCamera=eye;
            canvas.transform.SetParent(eye.transform,false);
            canvas.transform.localPosition=new Vector3(0,-.16f,.54f);
            canvas.transform.localScale=Vector3.one*.00037f;
            hint=new GameObject("Prompt",typeof(RectTransform),typeof(Text),typeof(Shadow)).GetComponent<Text>();
            hint.transform.SetParent(canvas.transform,false);
            hint.rectTransform.sizeDelta=new Vector2(900,70);
            hint.alignment=TextAnchor.MiddleCenter;
            hint.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hint.fontStyle=FontStyle.Bold;
            hint.fontSize=32;
            hint.raycastTarget=false;
            using var r=new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("CloudSocial/Sounds").bytes));
            while(r.BaseStream.Position<r.BaseStream.Length)
            {
                string key=Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
                var point=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                float gain=r.ReadSingle(),radius=r.ReadSingle();
                var emitter=Speaker(point,radius,gain);
                emitter.clip=Resources.Load<AudioClip>("CloudSocial/"+key);
                emitter.loop=true;
                emitter.Play();
            }
            for(int i=0;i<pool.Length;i++)pool[i]=Speaker(Vector3.zero,3,.26f);
            InvokeRepeating(nameof(Refresh),0,.15f);
        }
        IEnumerator Engine(AudioSource speaker)
        {
            Vector3 previous=speaker.transform.position;
            while(speaker)
            {
                yield return null;
                float speed=(speaker.transform.position-previous).magnitude/Mathf.Max(.001f,Time.deltaTime);
                previous=speaker.transform.position;
                speaker.pitch=.75f+Mathf.Clamp01(speed/14)*1.2f;
                if(speed>.1f&&!speaker.isPlaying)speaker.Play();
                else if(speed<=.1f&&speaker.isPlaying)speaker.Stop();
            }
        }
        readonly List<MeshRenderer> rooms=new List<MeshRenderer>();
        void Refresh()
        {
            if(!eye)return;
            var pos=eye.transform.position;
            GardenDistance(pos);
            foreach(var room in rooms)
                room.enabled=room.bounds.SqrDistance(pos)<(room.enabled?45*45:40*40);
            hint.text=activity&&activity.name.Length>8?(Services.Session.IsVR?"Select":"E / X")+"   "+activity.name.Substring(11):
                Time.timeSinceLevelLoad<28?"Cloud City    •    Esc / Menu to return":"";
            foreach(var v in voices)
            {
                float d=(v.actor.position-pos).sqrMagnitude;
                v.visual.enabled=d<4900;
                if(d>81||Time.time<v.next)continue;
                bool walking=(v.actor.position-v.last).sqrMagnitude>.02f;
                v.last=v.actor.position;
                v.next=Time.time+(walking?.39f:Random.Range(3f,8f));
                string key=walking?steps[v.type]+Random.Range(0,5):(Random.value<.72f?"Breath":"Murmur")+Random.Range(0,4);
                foreach(var emitter in pool)
                {
                    if(emitter.isPlaying)continue;
                    if(!clips.TryGetValue(key,out var cue))clips[key]=cue=Resources.Load<AudioClip>("CloudSocial/"+key);
                    emitter.transform.position=v.last;
                    emitter.pitch=Random.Range(.91f,1.08f);
                    if(cue)emitter.PlayOneShot(cue);
                    break;
                }
            }
        }
        void OnDestroy()
        {
            ClearStudioLight();
            EndActivity();
            foreach(var m in parcels)Destroy(m);
            foreach(var mat in skylineMaterials)Destroy(mat);
            if(glaze)Destroy(glaze);
            if(sky)Destroy(sky);
        }
    }
}
