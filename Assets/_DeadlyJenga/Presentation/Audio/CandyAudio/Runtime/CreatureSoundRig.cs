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
            GullFlap = 38037,
            SurtrForgeBreath = 38038,
            SurtrSwordWindup = 38039,
            SurtrSwordSlash = 38040,
            SurtrOverheadImpact = 38041,
            CrumbquakeSnowEmergence = 38042,
            CrumbquakeIcingCreak = 38043,
            CrumbquakeFistHit = 38044,
            CrumbquakeFootstep = 38045,
            CrumbquakeRetreat = 38046,
            CopperwingBatFlapFlyby = 38047,
            CopperwingBatChatter = 38048,
            SnowyOwlWingPass = 38049,
            SnowyOwlHoot = 38050,
            LemonPeepWingFlutter = 38051,
            LemonPeepChirp = 38052,
            CrowWingPass = 38053,
            CrowCaw = 38054,
            PebbleCall = 38055,
            PebbleBreach = 38056,
            PebbleReentrySplash = 38057,
            SkipperCall = 38058,
            SkipperBreach = 38059,
            SkipperReentrySplash = 38060,
            SilkfinCall = 38061,
            SilkfinBreach = 38062,
            SilkfinReentrySplash = 38063,
            RiptideCall = 38064,
            RiptideBreach = 38065,
            RiptideReentrySplash = 38066,
            SunveilBlow = 38067,
            SunveilSurfacing = 38068,
            SunveilFlukeSlap = 38069,
            SunveilSubmerge = 38070,
            PolarisBlow = 38071,
            PolarisSurfacing = 38072,
            PolarisFlukeSlap = 38073,
            PolarisSubmerge = 38074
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
        float MixIntensity => species is "Polar Bear" or "Rimeback" ? 1.28f : 1;
        void Play(Cue cue)=>engine.PlayCue(cues[cue],owner.position,MixIntensity,owner.GetInstanceID());
        void Loop(Cue cue)=>engine.LoopCue(cues[cue],owner,MixIntensity);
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
        // Start early enough for the recording's transient to land on the Blender marker.
        void AtMarker(Cue cue,float marker,float leadSeconds,float duration)
        {
            float begin=marker-leadSeconds/duration;
            if(Crossed(Mathf.Max(0,begin)))
                engine.PlayCueFrom(cues[cue],owner.position,MixIntensity,owner.GetInstanceID(),1,false,
                    Mathf.Max(0,(phase-begin)*duration));
        }
        void Bird(string motion,Cue wings,Cue call)
        {
            if(motion=="Powered flight" || motion.StartsWith("Bank"))
                Pass(wings,cues[wings].maxDistance);
            if(CallDue())Play(call);
        }
        public enum WaterSound { Call, Breach, Splash, Blow, Rise, Slap, Dive }
        public void Water(WaterSound action,Vector3 at)
        {
            engine=CandyAudioEngine.Instance;
            if(!engine)return;
            Cue cue=(species,action) switch
            {
                ("Pebble",WaterSound.Call)=>Cue.PebbleCall,
                ("Pebble",WaterSound.Breach)=>Cue.PebbleBreach,
                ("Pebble",WaterSound.Splash)=>Cue.PebbleReentrySplash,
                ("Skipper",WaterSound.Call)=>Cue.SkipperCall,
                ("Skipper",WaterSound.Breach)=>Cue.SkipperBreach,
                ("Skipper",WaterSound.Splash)=>Cue.SkipperReentrySplash,
                ("Silkfin",WaterSound.Call)=>Cue.SilkfinCall,
                ("Silkfin",WaterSound.Breach)=>Cue.SilkfinBreach,
                ("Silkfin",WaterSound.Splash)=>Cue.SilkfinReentrySplash,
                ("Riptide",WaterSound.Call)=>Cue.RiptideCall,
                ("Riptide",WaterSound.Breach)=>Cue.RiptideBreach,
                ("Riptide",WaterSound.Splash)=>Cue.RiptideReentrySplash,
                ("Sunveil",WaterSound.Blow)=>Cue.SunveilBlow,
                ("Sunveil",WaterSound.Rise)=>Cue.SunveilSurfacing,
                ("Sunveil",WaterSound.Slap)=>Cue.SunveilFlukeSlap,
                ("Sunveil",WaterSound.Dive)=>Cue.SunveilSubmerge,
                ("Polaris",WaterSound.Blow)=>Cue.PolarisBlow,
                ("Polaris",WaterSound.Rise)=>Cue.PolarisSurfacing,
                ("Polaris",WaterSound.Slap)=>Cue.PolarisFlukeSlap,
                ("Polaris",WaterSound.Dive)=>Cue.PolarisSubmerge,
                _=>0
            };
            if(cue!=0)engine.PlayCue(cues[cue],at,owner:owner.GetInstanceID());
        }
        public void Sample(string motion,float t,float contact,float surface,float voice,float duration)
        {
            engine=CandyAudioEngine.Instance;
            if(!engine || !engine.bank || !owner.gameObject.activeInHierarchy)return;
            entered=motion!=lastMotion;phase=Mathf.Clamp01(t);restarted=!entered && lastPhase>phase+.5f;
            switch(species)
            {
                case "Surtr":
                    if(motion.StartsWith("Sword"))
                    {
                        AtMarker(Cue.SurtrSwordWindup,contact,1.7f,duration);
                        AtMarker(Cue.SurtrSwordSlash,contact,.2f,duration);
                        if(motion=="Sword overhead cleave")AtMarker(Cue.SurtrOverheadImpact,contact,.18f,duration);
                    }
                    else if(entered && (motion=="Ready breathing" || motion=="Roar"))Play(Cue.SurtrForgeBreath);
                    break;
                case "Crumbquake":
                    if(motion=="Emerge from snow")AtMarker(Cue.CrumbquakeSnowEmergence,surface,2.3f,duration);
                    else if(motion=="Return beneath snow")AtMarker(Cue.CrumbquakeRetreat,surface,2.45f,duration);
                    else if(motion.StartsWith("Punch") || motion.StartsWith("Two-hand"))
                    {
                        if(entered)Play(Cue.CrumbquakeIcingCreak);
                        AtMarker(Cue.CrumbquakeFistHit,contact,.05f,duration);
                    }
                    else if(motion.StartsWith("Walk"))
                    {
                        AtMarker(Cue.CrumbquakeFootstep,.18f,.03f,duration);
                        AtMarker(Cue.CrumbquakeFootstep,.68f,.03f,duration);
                    }
                    break;
                case "Copperwing Bat": Bird(motion,Cue.CopperwingBatFlapFlyby,Cue.CopperwingBatChatter);break;
                case "Snowy Owl": Bird(motion,Cue.SnowyOwlWingPass,Cue.SnowyOwlHoot);break;
                case "Lemon Peep": Bird(motion,Cue.LemonPeepWingFlutter,Cue.LemonPeepChirp);break;
                case "Crow": Bird(motion,Cue.CrowWingPass,Cue.CrowCaw);break;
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
