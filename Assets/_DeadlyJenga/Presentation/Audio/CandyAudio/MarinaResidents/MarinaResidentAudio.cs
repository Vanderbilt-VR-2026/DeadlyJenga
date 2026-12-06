using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // The cast exposes its authored motion through the ordinary Unity Animation
    // component. Sound stays in Presentation and follows the visible performer.
    public sealed class MarinaResidentAudio : MonoBehaviour
    {
        static readonly string[] Roles={"Cashier","Guitar","Trumpet","Violin","Drifter","Worker","Janitor","DockJanitor"};
        static readonly string[] Sounds={"DisapprovingHuff","CounterKnock","CharroLeather","MariachiSet","SleepyBreath","BottleSlosh","StoreHeel","CoatRustle","WetMop","CartRoll"};

        // Q103: the band was still near-silent on Quest (quiet recording, music bus at 0.18 and a
        // linear fade that reached zero at 36 m, under the 2D lobby music). Now the band is full
        // volume at the stand, still leads the plaza, and stays faintly audible at the map's edge.
        public const float BandMaxDistance=160;
        public const int BandPriority=8;
        // Distance in metres -> loudness. Past the last point the loudness stays at the last value.
        public static readonly Vector2[] BandFalloff={
            new(0,1), new(8,1), new(15,.86f), new(28,.64f), new(45,.44f),
            new(70,.28f), new(100,.18f), new(125,.13f), new(160,.09f)};

        readonly AudioClip[] clips=new AudioClip[Sounds.Length];
        readonly Animation[] players=new Animation[Roles.Length];
        readonly AudioSource[] sources=new AudioSource[Roles.Length];
        readonly int[] pulse=new int[Roles.Length];
        readonly string[] previous=new string[Roles.Length];
        float nextBind;
        AudioListener listener;
        readonly System.Random bandRandom=new();
        // Songs the band picks from at random, besides MariachiSet (all mono, about -16 LUFS, in MarinaFoley).
        public static readonly string[] ExtraBandTracks={"MariachiAlternate","MariachiSonFiesta","MariachiPasodoble"};
        readonly List<AudioClip> bandTracks=new(), bandQueue=new();
        AudioClip lastTrack;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => GameEvents.LobbyStarted+=Attach;
        static void Attach(GameObject root)
        {
            if(root && !root.GetComponent<MarinaResidentAudio>())root.AddComponent<MarinaResidentAudio>();
        }

        // Straight lines between the points above (each key's tangents match its two neighbours).
        public static AnimationCurve BandCurve()
        {
            var keys=new Keyframe[BandFalloff.Length];
            for(int i=0;i<keys.Length;i++)
            {
                var p=BandFalloff[i];
                float before=i>0?Slope(BandFalloff[i-1],p):0;
                float after=i<keys.Length-1?Slope(p,BandFalloff[i+1]):0;
                keys[i]=new Keyframe(p.x/BandMaxDistance,p.y,before,after);
            }
            return new AnimationCurve(keys);
        }
        static float Slope(Vector2 a,Vector2 b)=>(b.y-a.y)/((b.x-a.x)/BandMaxDistance);

        // Full volume at the default mix; the player's master and music sliders still scale it.
        public static float BandVolume(CandyAudioBank bank)
        {
            float mix=bank?Mathf.Clamp01(bank.master*bank.music/(.8f*.22f)):1;
            return mix*CandyDirectAudio.Gain(CandyDirectAudio.Mariachi);
        }

        void Start()
        {
            for(int i=0;i<clips.Length;i++)clips[i]=Resources.Load<AudioClip>("MarinaFoley/"+Sounds[i]);
            clips[3]=CandyDirectAudio.Clip(CandyDirectAudio.Mariachi,clips[3]);
            if(clips[3])clips[3].LoadAudioData();
            if(clips[3])bandTracks.Add(clips[3]);
            foreach(var name in ExtraBandTracks)
            {
                var clip=Resources.Load<AudioClip>("MarinaFoley/"+name);
                if(!clip)continue;
                clip.LoadAudioData();
                bandTracks.Add(clip);
            }
        }
        // Shuffle all band songs, play each once, then reshuffle. A song never plays twice in a row.
        AudioClip PickBandTrack()
        {
            if(bandTracks.Count==0)return null;
            if(bandQueue.Count==0)
            {
                var order=new List<AudioClip>(bandTracks);
                for(int i=order.Count-1;i>0;i--){int j=bandRandom.Next(i+1);(order[i],order[j])=(order[j],order[i]);}
                if(order.Count>1 && order[0]==lastTrack)(order[0],order[1])=(order[1],order[0]);
                bandQueue.AddRange(order);
            }
            lastTrack=bandQueue[0];
            bandQueue.RemoveAt(0);
            return lastTrack;
        }
        void Bind(int i)
        {
            var resident=transform.Find("Marina resident "+Roles[i]);
            if(!resident)return;
            players[i]=resident.GetComponentInChildren<Animation>(true);
            if(!players[i])return;
            var s=sources[i]=resident.gameObject.AddComponent<AudioSource>();
            s.playOnAwake=false; s.spatialBlend=1; s.dopplerLevel=0;
            if(i==2)
            {
                // The band: 3D so it comes from the stand, with a custom fade and a high voice priority.
                s.minDistance=7; s.maxDistance=BandMaxDistance;
                s.rolloffMode=AudioRolloffMode.Custom;
                s.SetCustomCurve(AudioSourceCurveType.CustomRolloff,BandCurve());
                s.priority=BandPriority;
            }
            else
            {
                s.minDistance=1.5f; s.maxDistance=10;
                s.rolloffMode=AudioRolloffMode.Linear;
            }
        }
        void Update()
        {
            bool bind=Time.time>=nextBind;
            if(bind){nextBind=Time.time+1; if(!listener || !listener.isActiveAndEnabled)listener=FindFirstObjectByType<AudioListener>();}
            var bank=CandyAudioEngine.Instance?CandyAudioEngine.Instance.bank:null;
            for(int i=0;i<players.Length;i++)
            {
                if(!players[i]) { if(bind)Bind(i); if(!players[i])continue; }
                var p=players[i];var s=sources[i];
                if(!p.gameObject.activeInHierarchy){previous[i]=null;continue;}
                string state=p.IsPlaying("Perform")?"Perform":p.IsPlaying("Accent")?"Accent":p.IsPlaying("Carry")?"Carry":p.IsPlaying("Idle")?"Idle":"Ready";
                bool music=i==2 && state=="Perform";
                s.volume=music?BandVolume(bank):(bank?bank.master*bank.ambience:.36f)*.64f;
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
                    else if(i==6 || i==7)sound=state=="Carry"?9:state=="Perform"?8:-1;
                    if(sound>=0)
                    {
                        var clip=music?PickBandTrack():clips[sound];
                        if(clip && music){s.Stop();s.pitch=1;s.clip=clip;s.Play();}
                        else if(clip)s.PlayOneShot(clip);
                    }
                    if(i==2 && previous[i]=="Perform" && !music)s.Stop();
                }
                pulse[i]=beat;previous[i]=state;
            }
            DuckLobbyMusic();
        }

        // While the band plays, the 2D lobby music steps back near the plaza so the band leads there.
        void DuckLobbyMusic()
        {
            var band=sources[2];
            float target=1;
            if(band && band.isPlaying && bandTracks.Contains(band.clip) && listener)
                target=Mathf.Lerp(.35f,1,Mathf.InverseLerp(30,70,Vector3.Distance(listener.transform.position,band.transform.position)));
            CandyLobbyMusic.Duck=Mathf.MoveTowards(CandyLobbyMusic.Duck,target,Time.deltaTime*.8f);
        }
        void OnDisable()=>CandyLobbyMusic.Duck=1;
    }
}
