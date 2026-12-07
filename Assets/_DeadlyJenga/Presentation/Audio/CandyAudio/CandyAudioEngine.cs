using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Presentation only: never writes gameplay, transforms of actors, or physics.
    public sealed class CandyAudioEngine : MonoBehaviour
    {
        public static CandyAudioEngine Instance {get;private set;}
#if UNITY_EDITOR
        public static event System.Action<CandySound,AudioClip> SoundPlayed;
        public static event System.Action<int,CandySound,AudioClip> OneShotPlayed;
#endif
        public static float WaveImmersion {get;set;}
        public CandyAudioBank bank;
        [Range(0,1)] public float auditionDucking=1;
        public int Played {get;private set;}
        public int Culled {get;private set;}
        public int ActiveVoices {get;private set;}
        public Transform Listener {get;private set;}
        const float FeedbackReserve = 5;
        const float FeedbackReserveRefill = 12;
        float feedbackTokens, duckUntil, backgroundGain=1;
        float pushImpactBudgetExhaustedAt = float.NegativeInfinity;
        sealed class Voice
        {
            public AudioSource source;public AudioLowPassFilter filter;public CandyAudioCue cue;
            public Transform follow;public bool looping,reserved;public float gain,target,requestedAt,muffling,lastFilter;public int owner,requestedFrame;
            // Q111: heard through the remote ear and played at the live-map miniature.
            public bool remote,bed;public float distanceGain=1;
        }
        // Q111: a second, virtual ear inside a running match (the lobby's live-map miniature).
        // Match sounds the lobby listener is too far to hear are heard from Ear instead, and play at
        // Project(position) with the ear's own short rolloff. No extra sources: the pool is shared.
        public ICandyRemoteEar RemoteEar {get;set;}
        public bool RemoteLive=>RemoteEar!=null&&RemoteEar.Live;
        public int RemoteVoices {get;private set;}
        public int RemoteHighlights {get;private set;}
        public Vector3 EarPosition=>RemoteLive?RemoteEar.Ear:Listener?Listener.position:Vector3.zero;
        float remoteTokens,remoteTokenAt;
        readonly Dictionary<CandySound,CandyAudioCue> cues=new Dictionary<CandySound,CandyAudioCue>();
        readonly Dictionary<CandySound,int> previousClip=new Dictionary<CandySound,int>();
        readonly Dictionary<long,float> cooldowns=new Dictionary<long,float>();
        readonly List<Voice> voices=new List<Voice>();
        CandyAudioBank current;float nextListener,tokenAt;float tokens;bool focus=true;float focusGain=1;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics(){Instance=null;WaveImmersion=0;
#if UNITY_EDITOR
            SoundPlayed=null; OneShotPlayed=null;
#endif
        }
        public void Configure(CandyAudioBank value){bank=value;Rebuild();}
        void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }
        void OnEnable()
        {
            if (Instance != this) return;
            StartCoroutine(CandyWeaponSuite.WarmHurt("hurt-heavy"));
            StartCoroutine(CandyWeaponSuite.WarmHurt("hurt-light"));
        }
        void Rebuild()
        {
            foreach(var voice in voices)if(voice.source)Destroy(voice.source.gameObject);voices.Clear();cues.Clear();cooldowns.Clear();previousClip.Clear();
            current=bank;
            bool bound=bank&&bank.bindings!=null&&System.Array.Exists(bank.bindings,b=>b!=null&&b.enabled&&b.trigger!=CandyAudioTrigger.Manual);
            var dispatcher=GetComponent<CandyAudioTriggers>();
            if(bound&&!dispatcher)dispatcher=gameObject.AddComponent<CandyAudioTriggers>();
            if(dispatcher)dispatcher.enabled=bound;
            if(!bank)return;
            foreach(var cue in bank.cues??System.Array.Empty<CandyAudioCue>())if(cue!=null)cues[cue.sound]=cue;
            CandyAudioDefaults.AddMissing(cues);
            WarmDeathCue(CandySound.NearbyDeath);
            WarmDeathCue(CandySound.IslandDeath);
            WarmDeathCue(CandySound.DrowningDeath);
            WarmDeathCue(CandySound.PlayerKilled);
            WarmDeathCue(CandySound.KillConfirm);
            for(int i=0;i<bank.oneShotVoices+bank.loopVoices;i++)
            {
                var go=new GameObject("Pooled candy voice "+i);go.transform.SetParent(transform,false);
                var source=go.AddComponent<AudioSource>();source.playOnAwake=false;source.dopplerLevel=0;source.rolloffMode=AudioRolloffMode.Linear;
                var filter=go.AddComponent<AudioLowPassFilter>();filter.enabled=false;
                voices.Add(new Voice{source=source,filter=filter,looping=i>=bank.oneShotVoices,reserved=i>=bank.oneShotVoices&&i<bank.oneShotVoices+4});
            }
            tokens=bank.eventsPerSecond;tokenAt=Time.unscaledTime;
            feedbackTokens=FeedbackReserve;
            pushImpactBudgetExhaustedAt=float.NegativeInfinity;
            duckUntil=0;backgroundGain=1;
        }
        public bool TryGetCue(CandySound sound,out CandyAudioCue cue)=>cues.TryGetValue(sound,out cue);
        void WarmDeathCue(CandySound sound)
        {
            if (!FindCue(sound, out var cue)) return;
            foreach (var clip in cue.variants)
                if (clip && clip.loadInBackground && clip.loadState == AudioDataLoadState.Unloaded)
                    clip.LoadAudioData();
        }
        bool FindCue(CandySound sound,out CandyAudioCue cue)=>cues.TryGetValue(sound,out cue)&&cue.enabled&&cue.variants!=null&&cue.variants.Length>0;
        AudioClip Pick(CandyAudioCue cue)
        {
            int count=cue.variants.Length,index=Random.Range(0,count);
            if(count>1&&previousClip.TryGetValue(cue.sound,out int last)&&index==last)index=(index+1+Random.Range(0,count-1))%count;
            previousClip[cue.sound]=index;return cue.variants[index];
        }
        bool Audible(CandyAudioCue cue,Vector3 position,bool local)=>local||NearListener(cue.maxDistance,position)||HeardRemotely(cue.maxDistance,position);
        bool NearListener(float range,Vector3 position)=>Listener&&(position-Listener.position).sqrMagnitude<range*range;
        bool HeardRemotely(float range,Vector3 position)=>RemoteLive&&RemoteEar.Covers(position)&&(position-RemoteEar.Ear).sqrMagnitude<range*range;
        // True when a sound at this point can be heard by the lobby listener or the remote ear.
        public bool Hears(Vector3 position,float range)=>NearListener(range,position)||HeardRemotely(range,position);
        // Match-space loudness as if standing at the ear: full inside minDistance, silent at maxDistance.
        float RemoteDistanceGain(CandyAudioCue cue,Vector3 position)
        {
            float distance=Vector3.Distance(position,RemoteEar.Ear),near=Mathf.Max(.1f,cue.minDistance),far=Mathf.Max(near+1,cue.maxDistance);
            return 1-Mathf.Clamp01((distance-near)/(far-near));
        }
        bool RemoteRoomFor(bool bed)
        {
            if(bed)return true;
            return RemoteHighlights<Mathf.Max(0,RemoteEar.MaxVoices-RemoteEar.BedVoices);
        }
        void MakeRemote(Voice voice,Vector3 position,bool bed)
        {
            voice.remote=true;voice.bed=bed;voice.distanceGain=bed?1:RemoteDistanceGain(voice.cue,position);
            voice.source.transform.position=RemoteEar.Project(position);voice.source.spatialBlend=1;
            voice.source.minDistance=RemoteEar.MinDistance;voice.source.maxDistance=RemoteEar.MaxDistance;
            if(!bed)RemoteHighlights++;RemoteVoices++;
        }
        public bool Play(CandySound sound,Vector3 position,float intensity=1,int owner=0,float pitch=1,bool local=false)
        {
            if(!bank||!cues.TryGetValue(sound,out var cue)){Culled++;return false;}
            using var measurement = FeedbackMarker.Auto();
            return PlayResolvedCue(cue,position,intensity,owner,pitch,local,0);
        }
        internal void PlayPushImpact(GameObject target, Vector3 force)
        {
            // Tokens cannot refill within the same clock tick. Remote listening has its own
            // admission and voice-stealing side effects, so it still takes the normal path.
            if (Time.unscaledTime == pushImpactBudgetExhaustedAt && !RemoteLive)
            {
                Culled++;
                return;
            }
            Play(CandySound.PushImpact, target.transform.position, Mathf.Clamp01(force.magnitude/8), target.GetInstanceID());
        }

        static readonly Unity.Profiling.ProfilerMarker FeedbackMarker = new("DJ.Feedback.PlayCue");
        public bool PlayCue(CandyAudioCue cue,Vector3 position,float intensity=1,int owner=0,float pitch=1,bool local=false)
            =>PlayCueFrom(cue,position,intensity,owner,pitch,local,0);
        public bool PlayCueFrom(CandyAudioCue cue,Vector3 position,float intensity,int owner,float pitch,bool local,float startSeconds)
        {
            using var measurement = FeedbackMarker.Auto();
            if(cue!=null&&cues.TryGetValue(cue.sound,out var authored))cue=authored;
            return PlayResolvedCue(cue,position,intensity,owner,pitch,local,startSeconds);
        }
        bool PlayResolvedCue(CandyAudioCue cue,Vector3 position,float intensity,int owner,float pitch,bool local,float startSeconds)
        {
            if(!bank||cue==null||!cue.enabled||cue.variants==null||cue.variants.Length==0){Culled++;return false;}
            bool remote=!local&&!NearListener(cue.maxDistance,position);
            if(remote&&!HeardRemotely(cue.maxDistance,position)){Culled++;return false;}
            if(remote&&(RemoteDistanceGain(cue,position)<.03f||!RemoteRoomFor(false)&&!StealRemote(cue,intensity)||!TakeRemoteToken())){Culled++;return false;}
            long key=((long)owner<<32)^(uint)cue.sound;float now=Time.unscaledTime;
            if(cooldowns.TryGetValue(key,out float until)&&now<until){Culled++;return false;}
            float elapsed=now-tokenAt;
            if(elapsed!=0)pushImpactBudgetExhaustedAt=float.NegativeInfinity;
            tokens=Mathf.Min(bank.eventsPerSecond,tokens+elapsed*bank.eventsPerSecond);
            feedbackTokens=Mathf.Min(FeedbackReserve,feedbackTokens+elapsed*FeedbackReserveRefill);
            tokenAt=now;
            bool feedback=CandySoundSuite.Contains(cue.sound);
            bool useReserve=tokens<1&&feedback&&feedbackTokens>=(local?1:2);
            if(!useReserve&&(tokens<1||cue.bus==CandyBus.World&&tokens<4))
            {
                if (cue.sound == CandySound.PushImpact && !remote) pushImpactBudgetExhaustedAt = now;
                Culled++;
                return false;
            }
            int same=0;Voice free=null,steal=null;float weakest=float.PositiveInfinity;
            foreach(var voice in voices)
            {
                if(voice.looping)continue;
                if(!voice.source)continue;
                if(voice.cue==null||!voice.source.isPlaying){if(free==null)free=voice;continue;}
                if(voice.cue==cue && ++same>=cue.maxVoices){Culled++;return false;}
                if(free!=null)continue;
                float importance=Importance(voice.gain,voice.cue,voice.source.priority);
                if(importance<weakest){weakest=importance;steal=voice;}
            }
            if(same>=cue.maxVoices){Culled++;return false;}
            float gain=Mathf.Clamp(intensity,.03f,1.3f);
            if(free==null)
            {
                if(steal==null||Importance(gain,cue,cue.priority)<=weakest){Culled++;return false;}
                free=steal;
            }
            if(!Prepare(free,cue,position,local,pitch))return false;
            if(remote)MakeRemote(free,position,false);
            free.gain=gain;free.follow=null;free.source.loop=false;
            if(startSeconds>0)free.source.time=Mathf.Min(startSeconds,Mathf.Max(0,free.source.clip.length-.02f));
            free.source.volume=Volume(free);free.source.Play();
            cooldowns[key]=now+cue.cooldown;
            if(useReserve)feedbackTokens--;else tokens--;
            if(feedback&&local&&free.source.volume>0)MakeRoomForFeedback();
#if UNITY_EDITOR
            SoundPlayed?.Invoke(cue.sound,free.source.clip);
            OneShotPlayed?.Invoke(owner,cue.sound,free.source.clip);
#endif
            Played++;
            return true;
        }
        bool Prepare(Voice voice,CandyAudioCue cue,Vector3 position,bool local,float pitch)
        {
            var clip=Pick(cue);if(!clip)return false;
            voice.source.Stop();voice.cue=cue;voice.source.clip=clip;voice.source.transform.position=position;
            voice.source.spatialBlend=local?0:1;voice.source.minDistance=Mathf.Max(.1f,cue.minDistance);voice.source.maxDistance=Mathf.Max(cue.minDistance+1,cue.maxDistance);
            voice.source.priority=Mathf.Clamp(cue.priority,0,256);voice.source.outputAudioMixerGroup=cue.output;
            voice.source.pitch=Mathf.Clamp(Random.Range(cue.pitch.x,cue.pitch.y)*pitch,.5f,1.8f);voice.muffling=voice.lastFilter=0;voice.filter.enabled=false;
            voice.remote=voice.bed=false;voice.distanceGain=1;return true;
        }
        // Repeated requests are smoothed into one bounded voice. Silence releases it.
        public void Loop(CandySound sound,Transform owner,float intensity,bool local=false,float pitch=1,float muffling=0)
        {
            if(FindCue(sound,out var cue))LoopCue(cue,owner,intensity,local,pitch,muffling);
        }
        // Same as Loop, for cues built at runtime (such as the approved weapon suite).
        public void LoopCue(CandyAudioCue cue,Transform owner,float intensity,bool local=false,float pitch=1,float muffling=0,bool startAtBeginning=false)
        {
            if(cue!=null&&cues.TryGetValue(cue.sound,out var authored))cue=authored;
            if(!bank||!owner||intensity<.005f||cue==null||!cue.enabled||cue.variants==null||cue.variants.Length==0||!Audible(cue,owner.position,local))return;
            var sound=cue.sound;
            int id=owner.GetInstanceID();Voice selected=null;
            foreach(var v in voices)if(v.looping&&v.cue==cue&&v.owner==id){selected=v;break;}
            bool remote=!local&&!NearListener(cue.maxDistance,owner.position);
            bool bed=remote&&owner==RemoteEar.BedAnchor;
            // A loop that crosses between the lobby and the remote ear restarts with the other settings.
            if(selected!=null&&selected.remote!=remote){selected.source.Stop();selected.cue=null;selected.remote=false;selected=null;}
            if(selected==null&&remote&&!RemoteRoomFor(bed)&&!StealRemote(cue,intensity))return;
            if(selected==null)
            {
                // One breath voice per player. Fade the old state before replacing it,
                // rather than competing with surf/music or overlapping three breaths.
                if(CandyBreathing.IsBreath(sound))foreach(var v in voices)
                {
                    if(!v.looping||v.owner!=id||v.cue==null||!CandyBreathing.IsBreath(v.cue.sound))continue;
                    if(v.source.isPlaying&&v.gain>.02f){v.target=0;v.requestedAt=Time.unscaledTime;return;}
                    v.source.Stop();v.cue=null;
                }
                if (IsMatchMusic(sound))
                    foreach (var v in voices)
                        if (v.looping && v.owner == id && v.cue != null && IsMatchMusic(v.cue.sound))
                        {
                            selected = v;
                            break;
                        }
                if (selected == null)
                    foreach(var v in voices)if(v.looping&&v.reserved==local&&!v.source.isPlaying){selected=v;break;}
                if(selected==null)
                {
                    // Contact friction is more informative than another distant
                    // hand's flight wind. Never steal a more important loop.
                    foreach(var v in voices)if(v.looping&&v.reserved==local&&v.cue!=null&&v.cue.priority>cue.priority&&
                        (selected==null||v.cue.priority>selected.cue.priority))selected=v;
                    if(selected==null)return;
                }
                if(!Prepare(selected,cue,owner.position,local,pitch))return;
                if(remote)MakeRemote(selected,owner.position,bed);
                selected.owner=id;selected.follow=owner;selected.gain=0;selected.source.volume=0;selected.source.loop=true;
                bool mapScore = startAtBeginning || sound == CandySound.GingerbreadMusic || sound == CandySound.LastLightOverTheBasin || (IsMatchMusic(sound) && sound != CandySound.Music);
                selected.source.time = mapScore ? 0 : Random.Range(0, Mathf.Max(0, selected.source.clip.length - .05f));
                selected.source.Play();
#if UNITY_EDITOR
                SoundPlayed?.Invoke(cue.sound,selected.source.clip);
#endif
            }
            selected.target=Mathf.Clamp01(intensity);selected.requestedAt=Time.unscaledTime;selected.requestedFrame=Time.frameCount;
            selected.source.pitch=Mathf.Clamp(pitch,.65f,1.5f);selected.muffling=Mathf.Clamp01(muffling);
        }
        static bool IsMatchMusic(CandySound sound) => sound is CandySound.Music or CandySound.WaterparkMusic or CandySound.WalledCastleMusic or CandySound.CargoMusic or CandySound.ObstacleCircuitMusic or CandySound.PileupMusic;
        internal void MakeRoomForFeedback()=>duckUntil=Time.unscaledTime+.22f;
        // For checks and the Sound Studio: the voices currently playing through the remote ear.
        public void CollectRemote(List<(CandySound sound,AudioSource source,bool bed)> into)
        {
            into.Clear();
            foreach(var voice in voices)
                if(voice.remote&&voice.cue!=null&&voice.source&&voice.source.isPlaying)into.Add((voice.cue.sound,voice.source,voice.bed));
        }
        // A full remote budget only gives way to a more important one-shot: the weakest remote one-shot stops.
        bool StealRemote(CandyAudioCue cue,float intensity)
        {
            Voice weakest=null;float least=float.PositiveInfinity;
            foreach(var voice in voices)
            {
                if(!voice.remote||voice.bed||voice.looping||voice.cue==null||!voice.source.isPlaying)continue;
                float importance=Importance(voice.gain*voice.distanceGain,voice.cue,voice.source.priority);
                if(importance<least){least=importance;weakest=voice;}
            }
            if(weakest==null||Importance(Mathf.Clamp(intensity,.03f,1.3f),cue,cue.priority)<=least)return false;
            weakest.source.Stop();weakest.cue=null;weakest.remote=false;RemoteHighlights--;RemoteVoices--;return true;
        }
        // Remote one-shots are rate-limited on their own so a firefight cannot flood the miniature.
        bool TakeRemoteToken()
        {
            float now=Time.unscaledTime,rate=RemoteEar.EventsPerSecond;
            remoteTokens=Mathf.Min(rate,remoteTokens+(now-remoteTokenAt)*rate);remoteTokenAt=now;
            if(remoteTokens<1)return false;
            remoteTokens--;return true;
        }

        float Importance(float gain,CandyAudioCue cue,int priority)
            => gain*cue.volume*bank.Gain(cue.bus)*CandySoundSuite.MixGain(cue.sound)*(257-Mathf.Clamp(priority,0,256));

        float Volume(Voice voice)
        {
            var cue=voice.cue;
            bool background=cue.bus==CandyBus.Ambience||cue.bus==CandyBus.Music||voice.looping&&cue.bus==CandyBus.World;
            float mix=background?backgroundGain:1;
            float remote=voice.remote?voice.distanceGain*(RemoteLive?RemoteEar.Gain:0):1;
            return Mathf.Clamp01(voice.gain*cue.volume*bank.master*bank.Gain(cue.bus)*
                CandySoundSuite.MixGain(cue.sound)*focusGain*auditionDucking*mix*remote);
        }
        void Update()
        {
            if(bank!=current)Rebuild();if(!bank)return;
            var activeView=DeadlyJenga.Core.Services.Session?.ActiveCamera;if(activeView)Listener=activeView.transform;
            if(Time.unscaledTime>=nextListener)
            {
                nextListener=Time.unscaledTime+.5f;
                if(!activeView){Listener=null;foreach(var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))if(listener.isActiveAndEnabled){Listener=listener.transform;break;}}
                if(cooldowns.Count>4096)cooldowns.Clear();
            }
            bool ducking=Time.unscaledTime<duckUntil;
            backgroundGain=Mathf.MoveTowards(backgroundGain,ducking?.58f:1,
                Time.unscaledDeltaTime*(ducking?24:1.4f));
            focusGain=Mathf.MoveTowards(focusGain,focus?1:0,Time.unscaledDeltaTime*4);ActiveVoices=0;
            RemoteVoices=RemoteHighlights=0;
            float waveCutoff=WaveImmersion>0?18000*Mathf.Pow(.045f,WaveImmersion):18000;
            foreach(var voice in voices)
            {
                // Stop can reach the audio thread after this frame; a released
                // voice must not be mixed using the cue that was just cleared.
                if(voice.cue==null){if(voice.source.isPlaying)voice.source.Stop();continue;}
                if(!voice.remote&&(CandyHomeMusic.Active||CandyLobbyMusic.Active)&&voice.cue.bus==CandyBus.Music){voice.source.Stop();voice.cue=null;continue;}
                if(voice.remote&&!RemoteLive){voice.source.Stop();voice.cue=null;continue;}
                if(!voice.source.isPlaying)continue;
                if(voice.remote){RemoteVoices++;if(!voice.bed)RemoteHighlights++;}
                if(voice.looping)
                {
                    if(!voice.follow||!voice.follow.gameObject.activeInHierarchy||(Time.frameCount - voice.requestedFrame > 1 && Time.unscaledTime-voice.requestedAt>.25f))voice.target=0;
                    if(voice.remote&&voice.follow)
                    {
                        var at=voice.follow.position;
                        if(!voice.bed&&!HeardRemotely(voice.cue.maxDistance,at))voice.target=0;
                        if(!voice.bed)voice.distanceGain=Mathf.MoveTowards(voice.distanceGain,RemoteDistanceGain(voice.cue,at),Time.unscaledDeltaTime*2);
                        voice.source.transform.position=RemoteEar.Project(at);
                    }
                    else if(voice.follow&&voice.source.spatialBlend>.5f)voice.source.transform.position=voice.follow.position;
                    voice.gain=Mathf.MoveTowards(voice.gain,voice.target,Time.unscaledDeltaTime*2);
                    if(voice.target==0&&voice.gain<.001f){voice.source.Stop();voice.cue=null;continue;}
                }
                float water=voice.cue.bus==CandyBus.UI||voice.cue.bus==CandyBus.Music?0:WaveImmersion;
                bool underwaterCue=voice.cue.sound==CandySound.WaveSubmerged||voice.cue.sound==CandySound.WaveSurfaceBreath;
                if(underwaterCue)water=0;
                float cutoff=Mathf.Min(Mathf.Lerp(18000,1800,voice.muffling),water>0?waveCutoff:18000);
                if(Mathf.Abs(voice.lastFilter-cutoff)>25)
                {
                    voice.lastFilter=cutoff;
                    voice.filter.enabled=cutoff<17500;
                    if(cutoff<17500)voice.filter.cutoffFrequency=cutoff;
                }
                voice.source.volume=Volume(voice)*(1-.43f*water);ActiveVoices++;
            }
        }
        void OnApplicationFocus(bool value){focus=value;}
        void OnDestroy(){if(Instance==this)Instance=null;}
    }
}
