using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // The cast exposes its authored motion through the ordinary Unity Animation
    // component. Sound stays in Presentation and follows the visible performer.
    public sealed class MarinaResidentAudio : MonoBehaviour
    {
        static readonly string[] Roles={"Cashier","Guitar","Trumpet","Violin","Drifter","Worker","Janitor"};
        static readonly string[] Sounds={"DisapprovingHuff","CounterKnock","CharroLeather","MariachiSet","SleepyBreath","BottleSlosh","StoreHeel","CoatRustle","WetMop","CartRoll"};
        readonly AudioClip[] clips=new AudioClip[Sounds.Length];
        readonly Animation[] players=new Animation[Roles.Length];
        readonly AudioSource[] sources=new AudioSource[Roles.Length];
        readonly int[] pulse=new int[Roles.Length];
        readonly string[] previous=new string[Roles.Length];
        float nextBind;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => GameEvents.LobbyStarted+=Attach;
        static void Attach(GameObject root)
        {
            if(root && !root.GetComponent<MarinaResidentAudio>())root.AddComponent<MarinaResidentAudio>();
        }
        void Start()
        {
            for(int i=0;i<clips.Length;i++)clips[i]=Resources.Load<AudioClip>("MarinaFoley/"+Sounds[i]);
        }
        void Bind(int i)
        {
            var resident=transform.Find("Marina resident "+Roles[i]);
            if(!resident)return;
            players[i]=resident.GetComponentInChildren<Animation>(true);
            if(!players[i])return;
            var s=sources[i]=resident.gameObject.AddComponent<AudioSource>();
            s.playOnAwake=false; s.spatialBlend=1; s.dopplerLevel=0;
            // Q26: the band was only audible right next to it. The set now carries across the plaza.
            s.minDistance=i==2?7:1.5f; s.maxDistance=i==2?36:10;
            s.rolloffMode=AudioRolloffMode.Linear;
        }
        void Update()
        {
            bool bind=Time.time>=nextBind;
            if(bind)nextBind=Time.time+1;
            var bank=CandyAudioEngine.Instance?CandyAudioEngine.Instance.bank:null;
            for(int i=0;i<players.Length;i++)
            {
                if(!players[i]) { if(bind)Bind(i); if(!players[i])continue; }
                var p=players[i];var s=sources[i];
                if(!p.gameObject.activeInHierarchy){previous[i]=null;continue;}
                string state=p.IsPlaying("Perform")?"Perform":p.IsPlaying("Accent")?"Accent":p.IsPlaying("Carry")?"Carry":p.IsPlaying("Idle")?"Idle":"Ready";
                bool music=i==2 && state=="Perform";
                s.volume=(bank?bank.master*(music?bank.music:bank.ambience):.36f)*(music?1:.64f);
                int sound=-1;
                float normalized=p[state]?.normalizedTime??0;
                // Contact points are keyed in the source take. One sound per beat,
                // even when the render loop samples the same animation frame twice.
                int beat=Mathf.FloorToInt(normalized+(i==0?.5f:0));
                bool changed=state!=previous[i];
                if(changed || beat!=pulse[i])
                {
                    if(music && changed)sound=3;
                    else if(i==0)sound=state=="Perform"?1:beat%3==0?0:-1;
                    else if(i<=3 && state=="Carry" && beat%3==0)sound=2;
                    else if(i==4)sound=state=="Accent"&&changed?5:state=="Idle"&&beat%4==0?4:-1;
                    else if(i==5)sound=state=="Carry"?6:beat%4==0?7:-1;
                    else if(i==6)sound=state=="Carry"?9:state=="Perform"?8:-1;
                    if(sound>=0 && clips[sound])
                    {
                        if(music){s.Stop();s.pitch=1;s.clip=clips[sound];s.Play();}
                        else s.PlayOneShot(clips[sound]);
                    }
                    if(i==2 && previous[i]=="Perform" && !music)s.Stop();
                }
                pulse[i]=beat;previous[i]=state;
            }
        }
    }
}
