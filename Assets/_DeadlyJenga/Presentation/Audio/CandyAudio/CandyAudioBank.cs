using System;
using UnityEngine;
using UnityEngine.Audio;

namespace DeadlyJenga.CandyAudio
{
    public enum CandySound
    {
        WaterparkRiver=490, WaterparkWheel=491, WaterparkBucket=492,
        WaterparkTipBell=493, WaterparkLatch=494, WaterparkWheelStop=495, WaterparkBreach=496, WaterparkMusic=497,
        WaterparkFlumeRun=498, WaterparkDeckStep=499, WaterparkStairStep=500, WaterparkCoast=501, WaterparkCut=502,
        BlockTap=0,BlockHit,BlockSmash,BlockScrape,StructureLean,BlockSplash,PlayerSplash,
        RubberSlide,RubberTouch,FootstepCandy,FootstepSand,Jump,LandSoft,LandHard,VaultGrunt,ClimbGrunt,ClimbPlant,ClimbRelease,
        FallWind,BeachWind,HandFlight,Surf,Music,Spawn,Respawn,UiClick,GripWarning,
        FriendlyWave,TotallyMeantThat,Phew,WhatWasThat,GolfClap,JustChilling,NopeNopeNope,TinyVictoryDance,
        BreathExertion,BreathRecovery,BreathExhausted,
        DisasterHorn,DisasterTension,WaveImpact,WaveSpray,PuddleDrain,AcidSizzle,AcidBurn,
        CycloneWind,EarthRumble,FireCrackle,MeteorWhistle,MeteorImpact,PowerDown,PowerUp,
        FingerFlex,HandSwirl,PushImpact,ClaimWin,IslandSink,VampireSizzle,LobbyLaunch,SpawnSlam,
        WeaponRifle,WeaponShotgun,WeaponBlaster,WeaponTransform,WeaponDraw,WeaponHolster,WeaponPickup,
        WeaponSwap,WeaponDrop,WeaponSword,WeaponHammer,WeaponBoxing,WeaponPlasmaImpact,
        JaguarIdle,JaguarChuff,JaguarGrowl,JaguarAlert,JaguarAttack,JaguarHurt,JaguarDeath,JaguarFootfall,JaguarLand,
        PlayerPain,PlayerDeath,
        SuitThruster,SuitIgnition,SuitShutdown,PlayerHeal,
        KrakenRise,KrakenIdle,KrakenSurface,KrakenReach,KrakenGrip,KrakenDrag,KrakenWindup,KrakenSlam,KrakenSubmerge,KrakenRetreat,
        WaveSubmerged,WaveSurfaceBreath,WaveRoar=100,CycloneDebris=101,FrostCreak=102,LowGravityHum=103,OutageHum=104,
        ScoreboardOpen, PointScored, RoundResults, BeamFlyout, BeamArrival, HitConfirm, KillConfirm, PersonalHit, PersonalShot, NearbyHit, NearbyShot, PlayerKilled, NearbyDeath, IslandSinking, IslandDeath, DrowningDeath, StaminaLow, StaminaEmpty, StaminaUsable, HealthRegenerating,
        AcidRoofRain, DisasterWarningTone, EarthJolt, MeteorFlyby, MeteorWaterImpact, PlanetApproach,
        PlanetImpact, TornadoPass, TornadoPressure, RewindStart, RewindRelease, VampireShade, RewindBed,
        WaveDrawback, WaveCrest, WaveLipCrash, WaveSprayRain, WaveSweptBlocks, WaveBarrel,
        AcidSplat, AcidThunder, EarthCrack, EarthGroan, EarthRattle, EarthAftershock,
        FireRoar, FireIgnite, FireSugarPop, FireCollapse, FireSmoulder, TornadoBlockRip, TornadoThunder,
        FrostOnset, FrostFracture, FrostBlockImpact, FrostSkid, FrostThaw,
        LowGravityWarning, LowGravityOnset, LowGravityBlockLift, LowGravityJump,
        LowGravityBlockPass, LowGravityBlockBump, LowGravityRestore, LowGravityLanding,
        OutageWarning, OutageFailedRestart, OutageNeon,
        LastLightOverTheBasin = 718,
        WalledCastleMusic = 740, CargoMusic = 741, ObstacleCircuitMusic = 742, PileupMusic = 743,
        GingerbreadMusic = 730,
        GingerPineWind = 731, GingerTavernHearth = 732, GingerClockToll = 733, GingerEaveSlip = 734,
        VipDesignationChanged = 750, VipRivalEliminated = 751, VipTeamEliminatedRival = 752, VipOwnEliminated = 753,
        MarinaNavigate = 760, MarinaBack = 761, MarinaChoose = 762, MarinaConfirm = 763,
        MarinaCancel = 764, MarinaKey = 765, MarinaSwordClash = 766, MarinaDisasterSelect = 767,
        MatchCountdownTick = 768, MatchCountdownStart = 769,
        HomeHover = 770, HomeUnhover = 771, HomeClick = 772,
        MarinaCandyLift = 773, MarinaCandySnap = 774, MarinaCandyChew = 775
    }
    public enum CandyBus { World,Character,Ambience,Music,UI }
    [Serializable]
    public sealed class CandyAudioCue
    {
        public CandySound sound;
        public string displayName = "", category = "";
        [TextArea(2,5)] public string triggerNotes = "";
        public bool enabled=true;
        public AudioClip[] variants=Array.Empty<AudioClip>();
        public CandyBus bus;
        [Range(0,1)] public float volume=.6f;
        public Vector2 pitch=new Vector2(.94f,1.06f);
        [Min(0)] public float cooldown=.08f;
        [Range(1,12)] public int maxVoices=4;
        [Range(0,256)] public int priority=128;
        public float minDistance=2,maxDistance=65;
        public bool loop;
        public AudioMixerGroup output;
    }
    [CreateAssetMenu(menuName="Candy/Audio Bank")]
    public sealed class CandyAudioBank : ScriptableObject
    {
        public CandyAudioCue[] cues=Array.Empty<CandyAudioCue>();
        public CandyAudioBinding[] bindings = Array.Empty<CandyAudioBinding>();
        [Range(8,48)] public int oneShotVoices=28;
        [Range(4,24)] public int loopVoices=12;
        [Range(4,40)] public int eventsPerSecond=22;
        [Header("Mix (live swappable)")]
        [Range(0,1)] public float master=.8f,world=.8f,characters=.8f,ambience=.32f,music=.22f,ui=.55f;
        public float Gain(CandyBus bus)=>bus switch {CandyBus.World=>world,CandyBus.Character=>characters,CandyBus.Ambience=>ambience,CandyBus.Music=>music,_=>ui};
    }
    public enum CandySurface { Candy, Sand, Stone, Rubber }
}
