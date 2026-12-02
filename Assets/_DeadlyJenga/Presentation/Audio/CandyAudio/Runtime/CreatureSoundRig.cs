using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Audio follows the visible pose on hosts and replicas. The sound engine owns pooling and distance culling.
    public sealed class CreatureSoundRig
    {
        enum Cue
        {
            KhetriWingbeats = 38000,
            KhetriCry = 38001,
            KhetriWarn = 38002,
            KhetriFlyby = 38003,
            KhetriStrike = 38004,
            KhetriClimb = 38005,
            CalicoMoo = 38006,
            CalicoBellow = 38007,
            CalicoHuff = 38008,
            CalicoWalk = 38009,
            CalicoIdle = 38010,
            HorseGallop = 38011,
            HorseNeigh = 38012,
            HorseNicker = 38013,
            HorseSnort = 38014,
            CamelWalk = 38015,
            CamelPace = 38016,
            CamelCall = 38017,
            TumbleweedRoll = 38018,
            BearSwim = 38019,
            BearSurface = 38020,
            BearDive = 38021,
            BearBreath = 38022,
            BearScent = 38023,
            BearChuff = 38024,
            BearShake = 38025,
            RimebackApproach = 38026,
            RimebackBreach = 38027,
            RimebackBreath = 38028,
            RimebackRoar = 38029,
            RimebackDrum = 38030,
            RimebackPunch = 38031,
            RimebackStep = 38032,
            RimebackReturn = 38033,
            GullCall = 38034,
            GullFlock = 38035,
            GullFlyby = 38036,
            GullFlap = 38037
        }
        readonly Transform owner;
        readonly string species;
        readonly Dictionary<Cue,CandyAudioCue> cues;
        static readonly Dictionary<string,Dictionary<Cue,CandyAudioCue>> banks=new();
        string lastMotion;
        float lastPhase, nextCall, nextPass;
        CandyAudioEngine engine;
        bool entered, restarted;
        float phase;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetBanks()=>banks.Clear();

        public static CreatureSoundRig Create(string species,Transform owner)
        {
            if(!banks.TryGetValue(species,out var bank))
            {
                var resource=Resources.Load<CandyAudioBank>("CreatureSounds/"+species);
                if(resource)
                {
                    bank=new();
                    foreach(var cue in resource.cues)bank.Add((Cue)cue.sound,cue);
                }
                banks.Add(species,bank);
            }
            return bank==null?null:new CreatureSoundRig(species,owner,bank);
        }
        CreatureSoundRig(string species,Transform owner,Dictionary<Cue,CandyAudioCue> bank)
        {
            this.species=species;this.owner=owner;cues=bank;
            nextCall=Time.time+Random.Range(2f,16f);
            nextPass=Time.time+Random.Range(1f,8f);
        }
        public void ResetPose(){lastMotion=null;lastPhase=0;}
        void Play(Cue cue)=>engine.PlayCue(cues[cue],owner.position,owner:owner.GetInstanceID());
        void Loop(Cue cue)=>engine.LoopCue(cues[cue],owner,1);
        bool Crossed(float marker)=>phase>=marker && (entered || restarted || lastPhase<marker);
        bool CallDue()
        {
            if(Time.time<nextCall)return false;
            nextCall=Time.time+Random.Range(14f,29f);
            return true;
        }
        void Pass(Cue cue,float distance)
        {
            if(Time.time<nextPass || !engine.Listener || (engine.Listener.position-owner.position).sqrMagnitude>distance*distance)return;
            nextPass=Time.time+Random.Range(8f,14f);Play(cue);
        }
        public void Sample(string motion,float t,float contact,float surface,float voice)
        {
            engine=CandyAudioEngine.Instance;
            if(!engine || !engine.bank || !owner.gameObject.activeInHierarchy)return;
            entered=motion!=lastMotion;phase=Mathf.Clamp01(t);restarted=!entered && lastPhase>phase+.5f;
            switch(species)
            {
                case "Khetri":
                    if(motion.StartsWith("Divebomb"))
                    {
                        if(entered)Play(Cue.KhetriWarn);
                        if(Crossed(.27f))Play(Cue.KhetriFlyby);
                        if(Crossed(contact))Play(Cue.KhetriStrike);
                    }
                    else if(motion.StartsWith("Climb")){if(entered)Play(Cue.KhetriClimb);}
                    else if(motion=="Launch"){if(entered)Play(Cue.KhetriCry);}
                    else if(motion!="Land and fold"){Loop(Cue.KhetriWingbeats);if(CallDue())Play(Cue.KhetriCry);}
                    break;
                case "Calico":
                    if(motion.StartsWith("Walk"))Loop(Cue.CalicoWalk);
                    else if(motion=="Set off"){if(entered)Play(Cue.CalicoHuff);}
                    else Loop(Cue.CalicoIdle);
                    if(CallDue())Play(Random.value<.18f?Cue.CalicoBellow:Cue.CalicoMoo);
                    break;
                case "Rimeback":
                    if(motion.StartsWith("Emerge"))
                    {
                        if(entered)Play(Cue.RimebackApproach);
                        if(Crossed(surface))Play(Cue.RimebackBreach);
                    }
                    else if(motion.StartsWith("Return")){if(entered)Play(Cue.RimebackReturn);}
                    else if(motion=="Roar"){if(Crossed(voice))Play(Cue.RimebackRoar);}
                    else if(motion=="Chest drum"){if(entered)Play(Cue.RimebackDrum);}
                    else if(motion.StartsWith("Punch") || motion.StartsWith("Two-hand"))
                    {if(Crossed(contact))Play(Cue.RimebackPunch);}
                    else if(motion.StartsWith("Walk")){if(Crossed(.18f)||Crossed(.68f))Play(Cue.RimebackStep);}
                    else Loop(Cue.RimebackBreath);
                    break;
                case "Midnight Marshal":
                    if(motion=="Brisk trot")Loop(Cue.HorseGallop);
                    if(CallDue()){float roll=Random.value;Play(roll<.45f?Cue.HorseNicker:roll<.8f?Cue.HorseNeigh:Cue.HorseSnort);}
                    break;
                case "Sunwing Dromedary":
                    Loop(motion=="Brisk pace"?Cue.CamelPace:Cue.CamelWalk);
                    if(CallDue())Play(Cue.CamelCall);
                    break;
                case "Tumbleweed":
                    if(motion=="Gust and hop")Pass(Cue.TumbleweedRoll,72);
                    break;
                case "Polar Bear":
                    if(motion=="Resurface"){if(entered)Play(Cue.BearSurface);}
                    else if(motion=="Head dip"){if(entered)Play(Cue.BearDive);}
                    else if(motion.StartsWith("Swim") || motion=="Fast swim")Loop(Cue.BearSwim);
                    else
                    {
                        if(entered && lastMotion!=null && !lastMotion.StartsWith("Walk") && lastMotion!="Stand and breathe")Play(Cue.BearShake);
                        if(motion=="Stand and breathe")Loop(Cue.BearBreath);
                        if(CallDue())Play(Random.value<.7f?Cue.BearScent:Cue.BearChuff);
                    }
                    break;
                case "Harbor gull":
                    if(motion.StartsWith("Bank"))Pass(Cue.GullFlyby,48);
                    else if(motion=="Powered flight" && entered)Pass(Cue.GullFlap,48);
                    if(CallDue())Play(Random.value<.25f?Cue.GullFlock:Cue.GullCall);
                    break;
            }
            lastMotion=motion;lastPhase=phase;
        }
    }
}
