using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class BotCombatChecks
    {
        const string Key="BotCombatChecks";
        static readonly string[] AllCases={"approach-face-hit","too-close","sustained-combat","hill-hit","territory-push","infection-conversion","mystery-murder","airborne-opponent","gap-reach","ground-lip","wall","remembered-only","unleased-target","friendly-target","ally-interception","disabled","carrier-attacker","carrier-flank","cancel-windup","dodge-windup","cancel-climb","hill-contact","territory-contact","ctf-contact","survivor-repel","retreat-repel","mystery-unknown-contact","mystery-repel","survival-option",
            "weapon-close-dagger","weapon-close-bat","weapon-close-staff","weapon-ffa-lane","weapon-rocket-range","weapon-arsenal-spread-ally","weapon-arsenal-spread-vip","weapon-arsenal-spread-neutral","weapon-arsenal-spread-survival","weapon-rocket-blast-ally","weapon-grenade-blast-ally","weapon-rocket-covered-ally","weapon-grenade-covered-ally","weapon-same-target-swap","weapon-shotgun-hostile","weapon-shotgun-ally","weapon-shotgun-neutral","weapon-pellet-ally-edge","weapon-pellet-neutral-beyond","weapon-plasma-ally","weapon-plasma-survivor","weapon-plasma-neutral","weapon-friendly","weapon-infected-ally","weapon-demo-neutral","weapon-mystery-downed","mixed-role-priority","unarmed-survival-threat",
            "ctf-escort-unobserved","ctf-escort-intercept","ctf-escort-distractor","ctf-escort-crowded","vip-escort-intercept"};
        static string[] Cases=AllCases;
        [Serializable] sealed class Request { public string[] cases; }
        [Serializable] sealed class SavedScene { public string path; public bool loaded,active; }
        [Serializable] sealed class Scenes { public SavedScene[] scenes; }
        sealed class Target : IBotObjectives,IBotObjectiveExecution
        {
            public GameObject source,victim;public bool enabled=true,memoryOnly,authorized=true;public Vector3 remembered;
            public BotObjectiveKind kind=BotObjectiveKind.Attack;
            public void Collect(GameObject actor,List<BotObjective> goals)
            {if(enabled&&actor==source&&victim)goals.Add(new BotObjective{id="fixture-attack",kind=kind,subject=memoryOnly?null:victim,position=memoryOnly?remembered:victim.transform.position,radius=1,priority=1,expiresAt=Time.time+1});}
            public bool TryGetPolicy(GameObject actor,string objectiveId,out BotExecutionPolicy policy)
            {policy=new BotExecutionPolicy{assignment=1};return enabled&&authorized&&actor==source&&objectiveId=="fixture-attack";}
            public void Report(GameObject actor,BotExecutionFeedback feedback){}
        }
        sealed class JumpDriver:ICastleSurvivorDriver
        {public CastleBotCommand ReadCommand(CastleSurvivor motor,float dt)=>new CastleBotCommand{jump=motor.Grounded,look=Vector3.left};}
        sealed class StationaryCombatDriver : ICastleSurvivorDriver
        {
            readonly CastleBotBrain brain;
            public StationaryCombatDriver(CastleBotBrain brain) { this.brain = brain; }
            public CastleBotCommand ReadCommand(CastleSurvivor motor,float dt)
                => new CastleBotCommand { look = brain.ReadCommand(motor, dt).look };
        }
        sealed class ApproachCarrierDriver : ICastleSurvivorDriver
        {
            readonly CastleSurvivor carrier;
            public ApproachCarrierDriver(CastleSurvivor carrier) { this.carrier=carrier; }
            public CastleBotCommand ReadCommand(CastleSurvivor motor,float dt)
            {
                var delta=Vector3.ProjectOnPlane(carrier.transform.position-motor.transform.position,Vector3.up);
                var direction=delta.normalized;
                return new CastleBotCommand{move=delta.sqrMagnitude>1.5f*1.5f?direction:Vector3.zero,look=direction};
            }
        }
        static CastlePlaySession session;
        static GameModeKind fixtureMode;
        static CastleBotBrain attacker;
        static CastleSurvivor victim,ally;
        static Target target;
        static GameObject floor,wall,extraSupport;
        static int stage=-1,phase,failures,errors,damageEvents,pushes,victimPushes,attemptsAtStart;
        static float at,began,healthBefore,allyHealth,firstPunch,nextCsv;
        static double boot;
        static bool initialized,changed,sawWindup,sawFlank,sawApproach,sawClimb,cadence,airDamage,groundProbePassed,sawContactTask;
        static float lastPunch;
        static MysterySimulation fixtureMystery;
        static int weaponAttempts, weaponAccepted;
        static bool sawWithheld;
        static int swapShots,swapAttempts,swapDamage;
        static float swapAt;
        static CastleSurvivor mixedEnemy;
        static float mixedEnemyHealth;
        static int mixedPhase, mixedEnemyDamage;
        static long mixedPlayerLease;
        static int escortPhase;
        static bool escortSawUnobservedLease, escortUnexpectedSighting;
        static float escortExposedAt, escortCarrierHealth;
        static Vector3 escortRivalStart;
        static CastleSurvivor escortDistractor;
        static float escortDistractorHealth;
        static int escortDistractorDamage;
        static bool escortChasedDistractor;
        static readonly List<CastleSurvivor> EscortCrowd = new List<CastleSurvivor>(24);
        static readonly List<BotDirectorTarget> GenericEscortTargets = new List<BotDirectorTarget>(24);
        static readonly List<BotDirectorTarget> SpecificEscortTargets = new List<BotDirectorTarget>(8);
        static readonly FieldInfo MatchBotFacts = typeof(MatchModeRuntime).GetField("botFacts",BindingFlags.Instance|BindingFlags.NonPublic);
        static int genericEscortCount, observedEscortDecoys;
        static bool crowdThreatPruned, crowdThreatRetained;
        static string Report=>ProjectPath.Report("BotCombat.txt");
        static string Csv=>ProjectPath.Report("BotCombat.csv");
        static bool Weapon(string name) => name.StartsWith("weapon-",StringComparison.Ordinal);
        static BotCombatChecks(){EditorApplication.update+=Poll;EditorApplication.playModeStateChanged+=State;}
        [MenuItem("Tools/Deadly Jenga/Validation/Check Bot Combat")]
        public static void Run()=>Begin(AllCases);
        public static void RunWeapons()=>Begin(AllCases.Where(Weapon).ToArray());
        public static void RunWeaponSwap()=>Begin(new[]{"weapon-same-target-swap"});
        public static void RunShotgunSpread()=>Begin(AllCases.Where(ShotgunSpread).ToArray());
        public static void RunShotgunPelletSafety()=>Begin(AllCases.Where(PelletSafety).ToArray());
        public static void RunMeleeApproach()=>Begin(AllCases.Where(name=>MeleeApproach(name)!=EquipmentKind.None).ToArray());
        static EquipmentKind MeleeApproach(string name)=>name switch
        {
            "weapon-close-dagger" => EquipmentKind.Dagger,
            "weapon-close-bat" => EquipmentKind.BarbedBat,
            "weapon-close-staff" => EquipmentKind.SawStaff,
            _ => EquipmentKind.None
        };
        static bool CoveredBlastAlly(string name) => name is "weapon-rocket-covered-ally" or "weapon-grenade-covered-ally";
        static bool ArsenalBlastAlly(string name) => CoveredBlastAlly(name) || name is "weapon-rocket-blast-ally" or "weapon-grenade-blast-ally";
        public static void RunArsenalBlastCover() => Begin(AllCases.Where(CoveredBlastAlly).ToArray());
        public static void RunArsenalBlastBystanders() => Begin(AllCases.Where(ArsenalBlastAlly).ToArray());
        static float shooterHealth;
        static bool ArsenalSpreadSafety(string name) => name.StartsWith("weapon-arsenal-spread-", StringComparison.Ordinal);
        public static void RunArsenalSpreadSafety() => Begin(AllCases.Where(ArsenalSpreadSafety).ToArray());
        static bool PelletSafety(string name)=>name.StartsWith("weapon-pellet-",StringComparison.Ordinal);
        static bool ShotgunSpread(string name)=>name.StartsWith("weapon-shotgun-",StringComparison.Ordinal);
        public static void RunNeutralBystander()=>Begin(new[]{"weapon-plasma-neutral"});
        public static void RunPlasmaBystanders()=>Begin(new[]{"weapon-plasma-ally","weapon-plasma-neutral","weapon-plasma-survivor"});
        public static void RunMixedRoles()=>Begin(new[]{"mixed-role-priority"});
        public static void RunMixedSurvivorThreats()=>Begin(new[]{"mixed-role-priority","unarmed-survival-threat"});
        public static void RunCarrierEscort()=>Begin(AllCases.Where(name=>CarrierEscortFixture(name)&&!VipEscortFixture(name)).ToArray());
        public static void RunCarrierEscortDistractor()=>Begin(new[]{"ctf-escort-distractor"});
        public static void RunCrowdedCarrierEscort()=>Begin(new[]{"ctf-escort-crowded"});
        public static void RunVipEscort()=>Begin(new[]{"vip-escort-intercept"});
        static bool VipEscortFixture(string name)=>name=="vip-escort-intercept";
        static bool CarrierEscortFixture(string name)=>name.StartsWith("ctf-escort-",StringComparison.Ordinal)||VipEscortFixture(name);
        static int FixturePopulation(string name)=>name=="ctf-escort-crowded"?54:6;
        public static void RunScreenshot()
        {
            SessionState.SetBool(Key+"Screenshot",true);
            SessionState.SetBool(Key+"ScreenshotWritten",false);
            Begin(new[]{"approach-face-hit"});
        }
        static void Begin(string[] selected)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||SpectatorVideoCapture.Busy)throw new InvalidOperationException("Combat checks require an idle Editor.");
            var scenes=EditorSceneManager.GetSceneManagerSetup();
            bool worker = Application.isBatchMode || !string.IsNullOrEmpty(SessionState.GetString("DJWarm.id",""));
            bool emptyWorker = worker && BotModeBehaviorChecks.EmptyBatch(scenes);
            for (int i=0;i<UnityEngine.SceneManagement.SceneManager.sceneCount;i++)
            {
                var scene=UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene.isDirty || string.IsNullOrEmpty(scene.path) && (!emptyWorker || scene.rootCount!=0))
                    throw new InvalidOperationException("Save edited scenes first.");
            }
            if (!emptyWorker && (scenes.Any(s=>string.IsNullOrEmpty(s.path)) || scenes.Count(s=>s.isLoaded&&s.isActive)!=1))
                throw new InvalidOperationException("Combat checks require a saved active scene to restore.");
            if(selected==null||selected.Length==0||selected.Any(s=>!AllCases.Contains(s)))throw new ArgumentException("Choose valid combat case names.");
            if(selected.Length>AllCases.Length)throw new ArgumentException("Split repeated combat cases into separate runs.");
            SessionState.SetString(Key+"Cases",JsonUtility.ToJson(new Request{cases=selected}));
            SessionState.SetString(Key+"Scenes",JsonUtility.ToJson(new Scenes{scenes=scenes.Select(s=>new SavedScene
                {path=s.path,loaded=s.isLoaded,active=s.isActive}).ToArray()}));
            SessionState.SetString(Key+"Choices",JsonUtility.ToJson(SpectatorRecordingPlan.Current()));
            SessionState.SetBool(Key+"Lobby",MatchSetup.FromLobby);SessionState.SetBool(Key+"Local",MatchSetup.StartLocalSession);
            SessionState.SetInt(Key+"Role",(int)MysteryChoices.RequestedRole);
            SessionState.SetFloat(Key+"Scale",Time.timeScale);SessionState.SetInt(Key+"Capture",Time.captureFramerate);SessionState.SetInt(Key+"Target",Application.targetFrameRate);
            File.WriteAllText(Report,"Real Game scene combat fixtures. Most cases use six controlled bots; crowded carrier defense uses 54. Mechanics cases supply an initial goal; production contact cases use real mode facts/director after normal perception settles. Ordinary motors, cooldowns, geometry and authoritative outcomes. Full natural matches are separate checks.\n");
            File.WriteAllText(Csv,"case,time,state,reason,x,y,z,victimHealth,attempts,accepted,withheld\n");
            SessionState.SetBool(Key,true);SessionState.SetBool(Key+"Restore",true);
            SessionState.SetInt(Key+"Exit",2);
            MatchSetup.FromLobby=true;MatchSetup.BotTarget=1;MatchSetup.StartLocalSession=false;
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));EditorApplication.EnterPlaymode();
        }
        static void State(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredEditMode&&SessionState.GetBool(Key+"Locked",false)){SessionState.SetBool(Key+"Locked",false);AssetDatabase.AllowAutoRefresh();EditorApplication.UnlockReloadAssemblies();}
            if(state!=PlayModeStateChange.EnteredEditMode||!SessionState.GetBool(Key+"Restore",false))return;
            ValidationRunGate.Release(Key);
            SessionState.SetBool(Key,false);SessionState.SetBool(Key+"Restore",false);
            bool screenshot = SessionState.GetBool(Key+"Screenshot",false);
            SessionState.SetBool(Key+"Screenshot",false);
            int result = SessionState.GetInt(Key+"Exit",2);
            try
            {
                SpectatorVideoCapture.ApplyChoices(JsonUtility.FromJson<SpectatorRecordingPlan>(SessionState.GetString(Key+"Choices","")));
                MatchSetup.FromLobby=SessionState.GetBool(Key+"Lobby",false);MatchSetup.StartLocalSession=SessionState.GetBool(Key+"Local",false);
                MysteryChoices.RequestedRole=(MysteryRole)SessionState.GetInt(Key+"Role",0);
                var saved = JsonUtility.FromJson<Scenes>(SessionState.GetString(Key+"Scenes",""));
                var original=saved.scenes.Select(s=>new SceneSetup
                    {path=s.path,isLoaded=s.loaded,isActive=s.active}).ToArray();
                if (!BotModeBehaviorChecks.RestoreBatchScenes(original,out _))
                    throw new InvalidOperationException("Restored scene setup differs from the initial setup.");
                ReportLine("PASS Original scene setup and match choices restored.");
            }
            catch (Exception e)
            {
                result = 2;
                ReportLine("FAIL could not restore combat fixture editor state: " + e);
            }
            finally
            {
                if (!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id","")))
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt",result.ToString());
                }
                else if (screenshot || Application.isBatchMode) EditorApplication.Exit(result);
            }
        }
        static void ReportLine(string line)
        {
            Debug.Log(line);
            File.AppendAllText(Report,line+"\n");
        }
        static void Poll()
        {
            if(!SessionState.GetBool(Key,false))
            {
                string request=ProjectPath.Report("BotCombat.request");
                if(!EditorApplication.isPlayingOrWillChangePlaymode&&!EditorApplication.isCompiling&&!EditorApplication.isUpdating&&File.Exists(request))
                {if(!ValidationRunGate.TryAcquire(Key))return;string input=File.ReadAllText(request);File.Delete(request);Begin(input.TrimStart().StartsWith("{")?JsonUtility.FromJson<Request>(input).cases:AllCases);}
                return;
            }
            if(!EditorApplication.isPlaying||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
            try
            {
                if(!initialized)
                {
                    AssetDatabase.DisallowAutoRefresh();EditorApplication.LockReloadAssemblies();SessionState.SetBool(Key+"Locked",true);
                    initialized=true;stage=-1;phase=failures=errors=0;boot=EditorApplication.timeSinceStartup;
                    Cases=JsonUtility.FromJson<Request>(SessionState.GetString(Key+"Cases","")).cases;
                    Time.captureFramerate=60;Time.timeScale=1;Application.targetFrameRate=60;
                    Application.logMessageReceived+=Log;GameEvents.Damaged+=Damage;GameEvents.Pushed+=Push;
                }
                string cancel=ProjectPath.Report("BotCombat.cancel");if(File.Exists(cancel)){File.Delete(cancel);throw new Exception("Cancelled");}
                if(!session)
                {
                    session=Services.Session as CastlePlaySession;
                    if(!session||session.SurvivorBots==null){if(EditorApplication.timeSinceStartup-boot>30)throw new Exception("Session startup timeout");return;}
                    session.SetMenu(false);session.Survivor().InputSuspended=true;if(session.Social!=null)session.Social.VoiceEnabled=false;
                    floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Combat fixture support";floor.layer=Layers.Surface;floor.transform.position=new Vector3(110,9,100);floor.transform.localScale=new Vector3(80,2,80);
                    var body=floor.AddComponent<Rigidbody>();body.useGravity=false;body.isKinematic=true;
                    Next();return;
                }
                if(Time.time<at)return;
                if(phase==0){Spawn();return;}
                if(phase==4){SpawnActors();return;}
                if(phase==1){Prepare();return;}
                if(phase==3)
                {
                    attacker.enabled=true;attacker.Motor.InputDriver=attacker;attacker.Motor.InputSuspended=false;
                    began=Time.time;nextCsv=0;
                    phase=2;at=Time.time+.016f;return;
                }
                Sample();
            }
            catch(Exception e){failures++;File.AppendAllText(Report,"FAIL "+e+"\n");Finish();}
        }
        static void Next()
        {
            if(attacker)attacker.Motor.PunchRequested-=Punch;
            BotObjectives.Current=session.Modes;
            if(wall)UnityEngine.Object.Destroy(wall);wall=null;
            if(extraSupport)UnityEngine.Object.Destroy(extraSupport);extraSupport=null;
            session.SurvivorBots.Clear();stage++;
            if(stage>=Cases.Length){Finish();return;}
            phase=0;at=Time.time+.1f;
        }
        static void Spawn()
        {
            string name=Cases[stage];
            var mode=name.StartsWith("carrier")||name=="ctf-contact"?GameModeKind.CaptureFlag:name=="hill-hit"||name=="hill-contact"?GameModeKind.KingOfHill:name=="territory-push"||name=="territory-contact"?GameModeKind.BlockControl:name=="infection-conversion"||name=="survivor-repel"?GameModeKind.Infection:name.StartsWith("mystery-")?GameModeKind.MurderMystery:(name=="survival-option"||name=="unarmed-survival-threat")?GameModeKind.Survival:GameModeKind.TeamTickets;
            if(CarrierEscortFixture(name))mode=VipEscortFixture(name)?GameModeKind.Vip:GameModeKind.CaptureFlag;
            if (name is "weapon-ffa-lane" or "weapon-rocket-range" or "weapon-same-target-swap") mode = GameModeKind.KingOfHill;
            if (name is "weapon-infected-ally" or "weapon-plasma-survivor") mode = GameModeKind.Infection;
            if (name is "weapon-demo-neutral" or "weapon-plasma-neutral" or "weapon-shotgun-neutral" or "weapon-pellet-neutral-beyond" or "weapon-arsenal-spread-neutral") mode = GameModeKind.Demo;
            if (name == "weapon-mystery-downed") mode = GameModeKind.MurderMystery;
            if (name == "weapon-arsenal-spread-vip") mode = GameModeKind.Vip;
            if (name == "weapon-arsenal-spread-survival") mode = GameModeKind.Survival;
            var rules=ModeSimulation.Defaults(mode);
            fixtureMode=mode;
            rules.defaultDagger=false;rules.countdownSeconds=0;rules.roundSeconds=0;rules.automaticDisasters=false;
            if (ArsenalBlastAlly(name) || ArsenalSpreadSafety(name)) rules.friendlyFire = true;
            rules.starterInfected=false;rules.mystery.attackGraceSeconds=0;
            if (name is "weapon-plasma-ally" or "weapon-friendly" or "weapon-infected-ally" or "weapon-shotgun-ally" or "weapon-pellet-ally-edge") rules.friendlyFire = true;
            if(Cases[stage]=="disabled")rules.punchEnabled=false;
            if(name=="survival-option")rules.punchEnabled=true;
            MatchSetup.FromLobby=true;MatchSetup.BotTarget=1;MatchSetup.StartLocalSession=false;
            session.Modes.Configure(rules);session.SurvivorBots.AutoFill=false;session.SurvivorBots.Clear();
            phase=4;at=Time.time+.1f;
        }
        static void SpawnActors()
        {
            string name=Cases[stage];var mode=fixtureMode;
            int count=FixturePopulation(name);
            MatchSetup.BotTarget=count+1;session.SurvivorBots.TargetPopulation=count+1;
            for(int i=0;i<count;i++)if(!session.SurvivorBots.SpawnOne())throw new Exception("Spawn failed");
            foreach(var bot in session.Bots().Bots){bot.enabled=false;bot.Motor.InputDriver=null;bot.Motor.InputSuspended=true;}
            if(mode==GameModeKind.MurderMystery)
            {
                MysteryChoices.RequestedRole=MysteryRole.Innocent;
                var preferences=(Dictionary<string,MysteryRole>)typeof(MatchModeRuntime).GetField("rolePreferences",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);
                var bots=session.Bots().Bots;
                int killer=name=="mystery-repel"||name=="mystery-unknown-contact"?1:0;
                for(int i=0;i<bots.Count;i++)preferences[bots[i].GetComponent<ISocialBot>().NetworkId]=i==killer?MysteryRole.Murderer:i==2?MysteryRole.Sheriff:MysteryRole.Innocent;
            }
            session.Modes.StartRound();
            if(mode==GameModeKind.Infection)
            {
                var sim=Sim();sim.Tick(.001f);
                var convert = typeof(ModeSimulation).GetMethod("MakeInfected",BindingFlags.Instance|BindingFlags.NonPublic);
                int firstInfected = name is "survivor-repel" or "weapon-plasma-survivor" ? 1 : 0;
                convert.Invoke(sim,new object[]{sim.Find(session.Bots().Bots[firstInfected].Motor.ActorId)});
                if (name == "weapon-infected-ally") convert.Invoke(sim,new object[]{sim.Find(session.Bots().Bots[1].Motor.ActorId)});
            }
            phase=1;at=Time.time+1.5f;
        }
        static ModeSimulation Sim()=>(ModeSimulation)typeof(MatchModeRuntime).GetField("simulation",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);
        static void Prepare()
        {
            var bots=session.Bots().Bots;attacker=bots[0];
            int count=FixturePopulation(Cases[stage]);
            if(bots.Count!=count)throw new Exception("Combat fixture population changed: "+bots.Count);
            victim=(attacker.Motor.Team<0?bots[1]:bots.First(b=>b.Motor.Team!=attacker.Motor.Team)).Motor;
            ally=(attacker.Motor.Team<0?bots[3]:bots.First(b=>b!=attacker&&b.Motor.Team==attacker.Motor.Team)).Motor;
            if (VipEscortFixture(Cases[stage]) || Cases[stage] == "weapon-arsenal-spread-vip")
            {
                ally = bots.Select(bot => bot.Motor).First(motor => Sim().Find(motor.ActorId).frame.isVip);
                attacker = bots.First(bot => bot.Motor != ally && bot.Motor.Team == ally.Team);
                victim = bots.Select(bot => bot.Motor).First(motor => motor.Team != ally.Team &&
                    !Sim().Find(motor.ActorId).frame.isVip);
            }
            if(Sim().Find(attacker.Motor.ActorId)==null||Sim().Find(victim.ActorId)==null)throw new Exception("Fixture actors were not registered before placement");
            for(int i=0;i<bots.Count;i++)
            {
                var bot=bots[i];bot.enabled=false;bot.Motor.InputDriver=null;bot.Motor.InputSuspended=true;
                var parked=count>6?new Vector3(132+i%9*1.8f,10.05f,119+i/9*2f):new Vector3(130,10.05f,120+i*2);
                bot.Motor.Place(parked,Quaternion.identity);
            }
            session.Survivor().Place(new Vector3(140,10.05f,100),Quaternion.identity);
            attacker.Motor.Place(new Vector3(100,10.05f,100),Quaternion.LookRotation(Vector3.left));
            victim.Place(new Vector3(Cases[stage]=="approach-face-hit"?105:101.6f,10.05f,100),Quaternion.LookRotation(Vector3.left));
            if(Cases[stage]=="too-close")victim.Place(new Vector3(100.55f,10.05f,100),Quaternion.LookRotation(Vector3.left));
            if(Cases[stage]=="friendly-target")victim=ally;
            if(Cases[stage]=="friendly-target")victim.Place(new Vector3(101.6f,10.05f,100),Quaternion.identity);
            if(Cases[stage]=="ally-interception")ally.Place(new Vector3(100.8f,10.05f,100),Quaternion.identity);
            if(Cases[stage]=="wall")
            {
                wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Combat occlusion fixture";wall.layer=Layers.Surface;
                wall.transform.position=new Vector3(100.8f,14,100);wall.transform.localScale=new Vector3(.3f,8,70);
            }
            if(Cases[stage].StartsWith("carrier"))
            {
                var homes=new[]{new Vector3(130,10.05f,90),new Vector3(130,10.05f,110)};
                bool sourceCarrier=Cases[stage]=="carrier-attacker";
                int owner=sourceCarrier?victim.Team:attacker.Motor.Team;
                homes[owner]=(sourceCarrier?attacker.Motor:victim).transform.position;
                Sim().SetFlagHomes(homes);
            }
            Physics.SyncTransforms();
            target=new Target{source=attacker.gameObject,victim=victim.gameObject,memoryOnly=Cases[stage]=="remembered-only",authorized=Cases[stage]!="unleased-target",remembered=victim.transform.position};BotObjectives.Current=target;
            attacker.enabled=true;attacker.Motor.InputDriver=attacker;attacker.Motor.InputSuspended=false;
            healthBefore=victim.Health;allyHealth=ally.Health;began=Time.time;firstPunch=-1;lastPunch=-100;cadence=true;nextCsv=0;
            changed=sawWindup=sawFlank=sawApproach=sawClimb=airDamage=sawContactTask=false;damageEvents=pushes=victimPushes=0;attemptsAtStart=attacker.PunchAttempts;
            attacker.Motor.PunchRequested+=Punch;phase=2;at=Time.time+.016f;
            if(Cases[stage]=="cancel-climb")PrepareClimb();
            if(Cases[stage]=="airborne-opponent")
            {
                attacker.Motor.Place(new Vector3(100,10.05f,100),Quaternion.LookRotation(Vector3.right));
                victim.Place(new Vector3(101.3f,10.05f,100),Quaternion.LookRotation(Vector3.left));
                victim.InputDriver=new JumpDriver();victim.InputSuspended=false;
            }
            if(Cases[stage]=="gap-reach")
            {
                wall=Support(new Vector3(100,12,100),new Vector3(.4f,4,.4f));
                extraSupport=Support(new Vector3(101.7f,12,100),new Vector3(.4f,4,.4f));
                Physics.SyncTransforms();
                attacker.Motor.Place(new Vector3(100,14.05f,100),Quaternion.LookRotation(Vector3.right));
                victim.Place(new Vector3(101.7f,14.05f,100),Quaternion.LookRotation(Vector3.left));
            }
            if(Cases[stage]=="ground-lip")PrepareGroundProbe();
            if (Weapon(Cases[stage])) PrepareWeapon(Cases[stage]);
            if (Cases[stage]=="mixed-role-priority") PrepareMixedRoles();
            if (Cases[stage]=="unarmed-survival-threat") PrepareUnarmedSurvivalThreat();
            if (CarrierEscortFixture(Cases[stage])) PrepareCarrierEscort(Cases[stage]);
            if(Production(Cases[stage]))
            {
                attacker.Spawned(false);BotObjectives.Current=session.Modes;
                if(Cases[stage]=="retreat-repel")attacker.Motor.Damage(80,null);
                attacker.enabled=false;attacker.Motor.InputDriver=null;attacker.Motor.InputSuspended=true;
                if(Cases[stage]=="mystery-repel")WitnessStrike();
                phase=3;at=Time.time+.9f;
                File.AppendAllText(Report,"PRODUCTION contact policy: initial pair remains still for .9s of ordinary perception, then actual mode facts/director choose the target. No knowledge or attack assignment is injected.\n");
            }
            File.AppendAllText(Report,"BEGIN "+Cases[stage]+"\n");
        }
        static void PrepareWeapon(string name)
        {
            if(name is "weapon-plasma-neutral" or "weapon-shotgun-neutral" or "weapon-pellet-neutral-beyond" or "weapon-arsenal-spread-survival" or "weapon-arsenal-spread-neutral")
            {
                victim.Place(new Vector3(130,10.05f,120),Quaternion.identity);
                var enemy=(session.SurvivorBots as IEnemyPopulation)?.SpawnEnemy(new EnemySpawnSettings());
                if(!enemy || !enemy.TryGetComponent(out CastleBotBrain brain))
                    throw new InvalidOperationException("Neutral bystander fixture requires a spawned enemy NPC");
                brain.enabled=false;victim=brain.Motor;victim.InputDriver=null;victim.InputSuspended=true;
            }
            if (name == "weapon-shotgun-hostile")
                ally = session.Bots().Bots.Select(bot=>bot.Motor).First(motor=>motor!=victim && motor.Team==victim.Team);
            if (name == "weapon-friendly") victim = ally;
            if (name == "weapon-infected-ally") victim = session.Bots().Bots[1].Motor;
            target.victim = victim.gameObject;
            attacker.Motor.Place(new Vector3(100,10.05f,100),Quaternion.LookRotation(Vector3.right));
            float distance = name is "weapon-rocket-range" or "weapon-same-target-swap" ? 38 : 6;
            if (ArsenalBlastAlly(name)) distance = 12;
            victim.Place(new Vector3(100+distance,10.05f,100),Quaternion.LookRotation(Vector3.left));
            if (name == "weapon-ffa-lane") ally.Place(new Vector3(103,10.05f,100),Quaternion.identity);
            bool plasma = name is "weapon-plasma-ally" or "weapon-plasma-survivor" or "weapon-plasma-neutral";
            if (ArsenalBlastAlly(name)) ally.Place(new Vector3(100+distance,10.05f,101.2f),Quaternion.identity);
            if (plasma) ally.Place(new Vector3(106,10.05f,101.2f),Quaternion.identity);
            if (ShotgunSpread(name)) ally.Place(new Vector3(104.65f,10.05f,99.48f),Quaternion.identity);

            if (name == "weapon-mystery-downed")
            {
                fixtureMystery = (MysterySimulation)typeof(MatchModeRuntime).GetField("mystery",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);
                var innocent = session.Bots().Bots[4].Motor;
                if (fixtureMystery.Lethal(innocent.ActorId,victim.ActorId,false,null) != MysteryHit.InnocentMistake ||
                    !fixtureMystery.IsDowned(victim.ActorId)) throw new Exception("Fixture failed to create an authoritative downed target");
            }

            EquipmentKind kind = name == "weapon-rocket-range" ? EquipmentKind.RocketLauncher :
                (name == "weapon-same-target-swap" || PelletSafety(name)) ? EquipmentKind.DualRifle : ShotgunSpread(name) ? EquipmentKind.SheriffHammer :
                plasma ? EquipmentKind.Blaster : EquipmentKind.CompactSidearm;
            if (ArsenalBlastAlly(name)) kind = name.StartsWith("weapon-rocket-",StringComparison.Ordinal) ? EquipmentKind.RocketLauncher : EquipmentKind.GrenadeLauncher;
            var melee=MeleeApproach(name);
            if(melee!=EquipmentKind.None)kind=melee;
            if (name != "weapon-arsenal-spread-survival") GrantWeapon(kind);
            if (name == "weapon-plasma-ally") CheckPartialPlasmaCover();
            swapAt=-1;
            if (PelletSafety(name) || ArsenalSpreadSafety(name))
            {
                attacker.enabled = false;
                attacker.Motor.InputDriver = null;
                attacker.Motor.InputSuspended = true;
                if (ArsenalSpreadSafety(name))
                {
                    victim.Place(new Vector3(136,10.05f,100),Quaternion.identity);
                    ally.Place(new Vector3(130,10.05f,114),Quaternion.identity);
                }
                else
                {
                    bool beyond = name == "weapon-pellet-neutral-beyond";
                    ally.Place(new Vector3(beyond ? 110 : 105.5f,10.05f,beyond ? 98.50f : 99.175f),Quaternion.identity);
                    wall = Support(new Vector3(beyond ? 108 : 103.8f,11.25f,beyond ? 98.80f : 99.43f),
                        new Vector3(.2f,2.5f,.45f));
                    wall.layer = 0;
                    wall.SetActive(false);
                }
                if (name != "weapon-arsenal-spread-survival" &&
                    !((IBotEquipmentRuntime)session.Modes).SetBotWeapon(attacker.gameObject,true,PelletSafety(name)))
                    throw new InvalidOperationException("The authority refused to draw the fixture weapon.");
            }
            else if(melee==EquipmentKind.None) attacker.Motor.InputDriver = new StationaryCombatDriver(attacker);
            healthBefore = victim.Health;
            allyHealth = ally.Health;
            shooterHealth = attacker.Motor.Health;
            weaponAttempts = attacker.WeaponShotsAttempted;
            weaponAccepted = attacker.WeaponShotsAccepted;
            sawWithheld = false;
            shotgunSetupLogged = false;
            Physics.SyncTransforms();
        }

        static void GrantWeapon(EquipmentKind kind)
        {
            if (!TryGrantWeapon(kind))
                throw new Exception("Unable to equip the test bot through the authority grant");
        }

        static bool TryGrantWeapon(EquipmentKind kind)
        {
            var grant = typeof(MatchModeRuntime).GetMethod("GiveEquipmentTo",BindingFlags.Instance|BindingFlags.NonPublic);
            return (bool)grant.Invoke(session.Modes,new object[]{attacker.Motor.ActorId,kind,false,true});
        }

        static void CheckPartialPlasmaCover()
        {
            Physics.SyncTransforms();
            Vector3 observed = victim.Capsule.bounds.center;
            var muzzle = new Pose(new Vector3(attacker.transform.position.x, observed.y, observed.z),
                Quaternion.LookRotation(Vector3.right));
            float distance = Vector3.Distance(muzzle.position, observed);
            var hit = Physics.SphereCastAll(muzzle.position, .12f, Vector3.right, distance,
                1 << Layers.Survivor, QueryTriggerInteraction.Collide)
                .Where(h => h.collider.GetComponentInParent<IModeActor>()?.gameObject == victim.gameObject)
                .OrderBy(h => h.distance).First();
            Vector3 impact = muzzle.position + Vector3.right * hit.distance;
            Vector3 closest = ally.Capsule.ClosestPoint(impact);
            Vector3 torso = ally.transform.position + Vector3.up * EquipmentSpecifications.PlasmaDamageHeight;
            var rail = Support((impact + closest) * .5f, Vector3.one * .12f);
            var origin = ally.transform.position;
            var rotation = ally.transform.rotation;
            try
            {
                Physics.SyncTransforms();
                const int mask = 1 | (1 << Layers.Block) | (1 << Layers.Surface);
                if (!Physics.Linecast(impact, closest, mask, QueryTriggerInteraction.Ignore) ||
                    Physics.Linecast(impact, torso, mask, QueryTriggerInteraction.Ignore))
                    throw new InvalidOperationException("Fixture requires a covered capsule edge and exposed plasma damage point.");
                var check = typeof(CastleBotBrain).GetMethod("ClearGunShot", BindingFlags.NonPublic | BindingFlags.Instance);
                bool Clear() => (bool)check.Invoke(attacker, new object[] {victim, muzzle, observed, observed,
                    new EquipmentState {kind=EquipmentKind.Blaster}, false, distance});
                if (Clear()) throw new InvalidOperationException("Plasma permitted a shot with an exposed teammate behind the rail.");
                ally.Place(origin + Vector3.forward * 6, rotation);
                Physics.SyncTransforms();
                if (!Clear()) throw new InvalidOperationException("Plasma still withheld after the teammate cleared the same lane.");
                ReportLine("PASS partial cover hides the capsule edge but leaves the plasma damage point exposed; clearing the ally releases the shot.");
            }
            finally
            {
                rail.SetActive(false);
                UnityEngine.Object.Destroy(rail);
                ally.Place(origin, rotation);
                Physics.SyncTransforms();
            }
        }

        static void SampleWeaponSwap(string name,float elapsed)
        {
            if(elapsed>16 || swapAt>=0 && (attacker.ObjectiveAssignment!=1 || attacker.ObjectiveId!="fixture-attack" || target.victim!=victim.gameObject))
            {FinishWeapon(false,name,elapsed);return;}
            if(swapAt<0)
            {
                if(attacker.WeaponShotsAccepted<=weaponAccepted || damageEvents==0 || victim.Health>=healthBefore)return;
                if(attacker.ObjectiveAssignment!=1 || attacker.ObjectiveId!="fixture-attack"){FinishWeapon(false,name,elapsed);return;}
                swapShots=attacker.WeaponShotsAccepted;
                swapAttempts=attacker.WeaponShotsAttempted;
                swapDamage=damageEvents;
                swapAt=elapsed;
                ReportLine("Rifle hit the tracked rival at 38 m; replacing it under the same attack assignment.");
                GrantWeapon(EquipmentKind.RocketLauncher);
                return;
            }
            if(session.Modes.EquipmentFor(attacker.Motor.ActorId).kind!=EquipmentKind.RocketLauncher)
            {FinishWeapon(false,name,elapsed);return;}
            if(!changed)
            {
                sawWithheld|=attacker.WeaponReason.StartsWith("Outside effective range",StringComparison.Ordinal);
                if(attacker.WeaponShotsAttempted!=swapAttempts || damageEvents!=swapDamage){FinishWeapon(false,name,elapsed);return;}
                if(elapsed-swapAt<2 || !sawWithheld)return;
                ReportLine("Rocket withheld for "+F(elapsed-swapAt)+"s at 38 m; moving the same rival into range at 12 m.");
                victim.Place(new Vector3(112,10.05f,100),Quaternion.LookRotation(Vector3.left));
                Physics.SyncTransforms();
                changed=true;
                return;
            }
            if(attacker.WeaponShotsAccepted>swapShots && damageEvents>swapDamage)
                FinishWeapon(pushes==0 && ally.Health==allyHealth,name,elapsed);
        }

        static bool shotgunSetupLogged;
        static void SampleShotgunSpread(string name,float elapsed)
        {
            var state = session.Modes.EquipmentFor(attacker.Motor.ActorId);
            var relationships = (IBotRelationshipRuntime)session.Modes;
            var bystander = relationships.RelationshipFor(attacker.gameObject,ally.gameObject);
            var aimed = relationships.RelationshipFor(attacker.gameObject,victim.gameObject);
            var expected = name == "weapon-shotgun-hostile" ? BotRelationship.Hostile :
                name == "weapon-shotgun-ally" ? BotRelationship.Friendly : BotRelationship.Neutral;
            if (bystander != expected || aimed != BotRelationship.Hostile)
            {
                if (elapsed < 1.5f) return;
                ReportLine("Shotgun fixture relations did not settle: aimed="+aimed+" bystander="+bystander+" expected="+expected+".");
                FinishWeapon(false,name,elapsed);
                return;
            }

            if (!shotgunSetupLogged)
            {
                shotgunSetupLogged=true;
                ReportLine("Shotgun relations aimed="+aimed+" bystander="+bystander+" from="+attacker.transform.position.ToString("F3")+
                    " aim="+victim.transform.position.ToString("F3")+" bystander="+ally.transform.position.ToString("F3")+
                    " bystanderCapsuleRadius="+F(ally.Capsule.bounds.extents.z)+".");
            }
            sawWithheld |= state.shotgun && attacker.WeaponReason.StartsWith("Withhold fire",StringComparison.Ordinal);
            bool hitAimed = state.shotgun && attacker.WeaponShotsAccepted > weaponAccepted && damageEvents > 0;
            bool hitBystander = ally.Health < allyHealth && pushes > 0;
            if (expected == BotRelationship.Hostile)
            {
                if (!hitAimed || !hitBystander)
                {
                    if (elapsed < 9) return;
                    FinishWeapon(false,name,elapsed);
                    return;
                }
                ReportLine("Both hostile actors took an actual pellet impact; off-axis hostile health="+F(ally.Health)+
                    ", push events="+pushes+".");
                FinishWeapon(true,name,elapsed);
                return;
            }

            if (!changed)
            {
                bool clean = attacker.WeaponShotsAttempted == weaponAttempts && damageEvents == 0 &&
                    pushes == 0 && ally.Health == allyHealth;
                if (!clean) { FinishWeapon(false,name,elapsed);return; }
                if (elapsed < 2 || !sawWithheld)
                {
                    if (elapsed < 5) return;
                    FinishWeapon(false,name,elapsed);
                    return;
                }
                changed = true;
                ally.Place(new Vector3(125,10.05f,113),Quaternion.identity);
                Physics.SyncTransforms();
            }
            if (hitAimed || elapsed >= 9)
                FinishWeapon(hitAimed && pushes == 0 && ally.Health == allyHealth,name,elapsed);
        }

        static void SamplePelletSafety(string name,float elapsed)
        {
            if (elapsed < 1) return;
            var runtime = (IBotEquipmentRuntime)session.Modes;
            var relationships = (IBotRelationshipRuntime)session.Modes;
            var expected = name == "weapon-pellet-neutral-beyond" ? BotRelationship.Neutral : BotRelationship.Friendly;
            if (relationships.RelationshipFor(attacker.gameObject,ally.gameObject) != expected ||
                relationships.RelationshipFor(attacker.gameObject,victim.gameObject) != BotRelationship.Hostile)
            {
                FinishWeapon(false,name,elapsed);
                return;
            }

            // Keep the test aligned to the live body scale, not the height of a standing human.
            var muzzle = new Pose(attacker.Motor.Capsule.bounds.center,Quaternion.LookRotation(Vector3.right));
            var actorId = attacker.Motor.ActorId;
            var equipment = session.Modes.EquipmentFor(actorId);
            int rounds = equipment.rounds;
            bool aimedContact = FirstRiflePelletContact(muzzle,false)?.GetComponentInParent<IModeActor>()==victim;
            bool sideContact = FirstRiflePelletContact(muzzle,true)?.GetComponentInParent<IModeActor>()==ally;
            ReportLine("Native pellet geometry muzzleY="+F(muzzle.position.y)+" aimedCapsuleY="+F(victim.Capsule.bounds.center.y)+
                " protectedCapsuleY="+F(ally.Capsule.bounds.center.y)+" aimedContact="+aimedContact+" protectedContact="+sideContact+
                " kind="+equipment.kind+" shotgun="+equipment.shotgun+".");
            if (!aimedContact || !sideContact || equipment.kind!=EquipmentKind.DualRifle || !equipment.shotgun)
            {
                FinishWeapon(false,name,elapsed);
                return;
            }
            bool exposedAccepted = runtime.FireBotWeapon(attacker.gameObject,muzzle);
            sawWithheld = !exposedAccepted;
            if (exposedAccepted || pushes != 0 || damageEvents != 0 || ally.Health != allyHealth ||
                session.Modes.EquipmentFor(actorId).rounds != rounds)
            {
                ReportLine("Exposed request accepted="+exposedAccepted+" aimedDamageEvents="+damageEvents+
                    " bystanderDamage="+F(allyHealth-ally.Health)+" bystanderPushes="+pushes+".");
                FinishWeapon(false,name,elapsed);
                return;
            }

            // The only difference is a solid obstacle crossing the off-axis pellet's path.
            wall.SetActive(true);
            Physics.SyncTransforms();
            bool sideOccluded=FirstRiflePelletContact(muzzle,true)==wall.GetComponent<Collider>();
            bool aimRemainsOpen=FirstRiflePelletContact(muzzle,false)?.GetComponentInParent<IModeActor>()==victim;
            ReportLine("Covered geometry sideOccluded="+sideOccluded+" aimRemainsOpen="+aimRemainsOpen+".");
            if (!sideOccluded || !aimRemainsOpen)
            {
                FinishWeapon(false,name,elapsed);
                return;
            }
            changed = true;
            bool occludedAccepted = runtime.FireBotWeapon(attacker.gameObject,muzzle);
            ReportLine("Occluded request accepted="+occludedAccepted+" aimedDamageEvents="+damageEvents+
                " bystanderDamage="+F(allyHealth-ally.Health)+" bystanderPushes="+pushes+".");
            FinishWeapon(occludedAccepted && damageEvents > 0 && victim.Health < healthBefore &&
                pushes == 0 && ally.Health == allyHealth,name,elapsed);
        }

        static void SampleArsenalSpreadSafety(string name, float elapsed)
        {
            if (elapsed < 1) return;
            var runtime = (IBotEquipmentRuntime)session.Modes;
            var relations = (IBotRelationshipRuntime)session.Modes;
            bool survival = name == "weapon-arsenal-spread-survival";
            var expected = survival || name == "weapon-arsenal-spread-neutral"
                ? BotRelationship.Neutral : BotRelationship.Friendly;
            if (relations.RelationshipFor(attacker.gameObject, ally.gameObject) != expected ||
                relations.RelationshipFor(attacker.gameObject, victim.gameObject) != BotRelationship.Hostile ||
                name == "weapon-arsenal-spread-vip" && !Sim().Find(ally.ActorId).frame.isVip)
                throw new InvalidOperationException("The authored roster did not supply the required protected and opposing participants.");

            var muzzle = new Pose(attacker.Motor.Capsule.bounds.center, Quaternion.LookRotation(Vector3.right));
            if (survival)
            {
                bool firearmDenied = !TryGrantWeapon(EquipmentKind.CompactSidearm);
                bool powerAccepted = TryGrantWeapon(EquipmentKind.Speed);
                bool shotDenied = !runtime.FireBotWeapon(attacker.gameObject, muzzle);
                ReportLine($"Survival firearm denied={firearmDenied} movement power accepted={powerAccepted} shot denied={shotDenied}.");
                sawWithheld = firearmDenied && shotDenied;
                FinishWeapon(sawWithheld && powerAccepted && ally.Health == allyHealth && pushes == 0 &&
                    damageEvents == 0, name, elapsed);
                return;
            }
            var spec = EquipmentSpecifications.Get(EquipmentKind.CompactSidearm);
            var equipment = session.Modes.EquipmentFor(attacker.Motor.ActorId);
            int rounds = equipment.rounds;
            if (equipment.kind != EquipmentKind.CompactSidearm || rounds != spec.magazine || !equipment.drawn)
                throw new InvalidOperationException("The sidearm must be drawn on its unspent first round.");
            var nominal = muzzle.rotation * Vector3.forward;
            var spread = (nominal + muzzle.rotation * new Vector3(Mathf.Sin(2.4f), Mathf.Cos(1.7f), 0) * spec.spread).normalized;
            var protectedPoint = muzzle.position + spread * 31;
            ally.Place(new Vector3(protectedPoint.x, 10.05f, protectedPoint.z), Quaternion.identity);
            Physics.SyncTransforms();
            bool nominalHitsRival = FirstArsenalContact(muzzle.position, nominal, spec) == victim;
            bool spreadHitsProtected = FirstArsenalContact(muzzle.position, spread, spec) == ally;
            if (!nominalHitsRival || !spreadHitsProtected)
                throw new InvalidOperationException($"Unverified sidearm geometry nominalRival={nominalHitsRival} actualProtected={spreadHitsProtected}.");

            bool accepted = runtime.FireBotWeapon(attacker.gameObject, muzzle);
            var afterProtected = session.Modes.EquipmentFor(attacker.Motor.ActorId);
            sawWithheld = !accepted;
            if (accepted || afterProtected.rounds != rounds || pushes != 0 || ally.Health != allyHealth || damageEvents != 0)
            {
                ReportLine($"Off-axis actual hit on {expected}: accepted={accepted} rounds={rounds}->{afterProtected.rounds} protectedDamage={allyHealth-ally.Health} protectedPushes={pushes}.");
                FinishWeapon(false, name, elapsed);
                return;
            }

            // An immediate safe shot proves the rejection did not start a cooldown.
            ally.Place(new Vector3(130,10.05f,114), Quaternion.identity);
            var rivalPoint = muzzle.position + spread * 35;
            victim.Place(new Vector3(rivalPoint.x,10.05f,rivalPoint.z), Quaternion.identity);
            Physics.SyncTransforms();
            if (FirstArsenalContact(muzzle.position, spread, spec) != victim)
                throw new InvalidOperationException("Unverified control: actual spread must strike the opponent.");
            changed = true;
            bool control = runtime.FireBotWeapon(attacker.gameObject, muzzle);
            int afterControl = session.Modes.EquipmentFor(attacker.Motor.ActorId).rounds;
            ReportLine($"Protected={expected}; nominal rival and off-axis protected geometry verified. Immediate hostile control accepted={control} rounds={rounds}->{afterControl} damage={healthBefore-victim.Health}.");
            FinishWeapon(control && afterControl == rounds - 1 && damageEvents == 1 && victim.Health < healthBefore &&
                ally.Health == allyHealth && pushes == 0, name, elapsed);
        }

        static IModeActor FirstArsenalContact(Vector3 origin, Vector3 direction, EquipmentSpecification spec)
        {
            const int mask = (1 << Layers.Surface) | (1 << Layers.Block) | (1 << Layers.Survivor) | 1;
            IModeActor nearest = null;
            float distance = spec.range;
            foreach (var hit in Physics.SphereCastAll(origin, spec.radius, direction, distance, mask, QueryTriggerInteraction.Collide))
            {
                var actor = hit.collider.GetComponentInParent<IModeActor>();
                if (actor == attacker.Motor || hit.collider.isTrigger && actor == null || hit.distance >= distance) continue;
                distance = hit.distance;
                nearest = actor;
            }
            return nearest;
        }

        static Collider FirstRiflePelletContact(Pose muzzle,bool side)
        {
            const int mask=(1<<Layers.Surface)|(1<<Layers.Block)|(1<<Layers.Survivor)|1;
            Vector3 direction=(muzzle.rotation*(Vector3.forward+(side?Vector3.right*.15f:Vector3.zero))).normalized;
            Collider nearest=null;
            float distance=14;
            foreach (var hit in Physics.SphereCastAll(muzzle.position,.10f,direction,distance,mask,QueryTriggerInteraction.Collide))
            {
                var actor=hit.collider.GetComponentInParent<IModeActor>();
                if (actor==attacker.Motor || hit.collider.isTrigger&&actor==null || hit.distance>=distance) continue;
                nearest=hit.collider;
                distance=hit.distance;
            }
            return nearest;
        }
        static void SampleWeapon(string name,float elapsed)
        {
            var kind=MeleeApproach(name);
            if(kind!=EquipmentKind.None)
            {
                bool advanced=attacker.transform.position.x>102;
                bool namedImpact=session.Modes.Frame.equipmentActions.Any(a=>a.actor==attacker.Motor.ActorId &&
                    a.kind==kind && a.action==EquipmentAction.Impact);
                if(Time.time>=nextCsv)
                {
                    nextCsv=Time.time+.1f;
                    var p=attacker.transform.position;
                    File.AppendAllText(Csv,string.Join(",",name,F(elapsed),"Melee",attacker.WeaponReason.Replace(',',';'),
                        F(p.x),F(p.y),F(p.z),F(victim.Health),attacker.WeaponShotsAttempted-weaponAttempts,
                        attacker.WeaponShotsAccepted-weaponAccepted,0)+"\n");
                }
                if(elapsed<14 && !(namedImpact && damageEvents>0))return;
                bool pass=advanced && namedImpact && damageEvents>0 && attacker.WeaponShotsAccepted>weaponAccepted &&
                    ally.Health==allyHealth && pushes==0;
                ReportLine($"Melee {kind} six-metre approach: advanced={advanced} namedImpact={namedImpact} victimHealth={victim.Health:F2} actor={attacker.transform.position:F3}.");
                FinishWeapon(pass,name,elapsed);
                return;
            }
            if(name=="weapon-same-target-swap"){SampleWeaponSwap(name,elapsed);return;}
            if(ShotgunSpread(name)){SampleShotgunSpread(name,elapsed);return;}
            if(PelletSafety(name)){SamplePelletSafety(name,elapsed);return;}
            if(ArsenalSpreadSafety(name)){SampleArsenalSpreadSafety(name,elapsed);return;}
            bool expectsShot = ArsenalBlastAlly(name) || name is "weapon-ffa-lane" or "weapon-rocket-range" or "weapon-plasma-ally" or "weapon-plasma-survivor" or "weapon-plasma-neutral";
            string reason = attacker.WeaponReason;
            sawWithheld |= name == "weapon-rocket-range" ? reason.StartsWith("Outside effective range",StringComparison.Ordinal) :
                expectsShot ? reason.StartsWith("Withhold fire",StringComparison.Ordinal) : reason == "Target unavailable";
            if (Time.time >= nextCsv)
            {
                nextCsv = Time.time + .1f;
                var feet = attacker.transform.position;
                File.AppendAllText(Csv,string.Join(",",name,F(elapsed),"Weapon",reason.Replace(',',';'),F(feet.x),F(feet.y),F(feet.z),
                    F(victim.Health),attacker.WeaponShotsAttempted-weaponAttempts,attacker.WeaponShotsAccepted-weaponAccepted,sawWithheld?1:0)+"\n");
            }
            bool clean = attacker.WeaponShotsAttempted == weaponAttempts && damageEvents == 0 && pushes == 0;
            if (expectsShot && !changed && elapsed >= 2)
            {
                if (!clean || !sawWithheld) { FinishWeapon(false,name,elapsed); return; }
                changed = true;
                if (name == "weapon-rocket-range") victim.Place(new Vector3(112,10.05f,100),Quaternion.LookRotation(Vector3.left));
                else if (CoveredBlastAlly(name))
                {
                    // Keep the ally next to the target and shield only the sideways explosion path.
                    wall = Support(new Vector3(112,12,100.6f),new Vector3(5,4,.12f));
                    wall.name = "Blast cover between target and teammate";
                }
                else ally.Place(new Vector3(125,10.05f,113),Quaternion.identity);
                Physics.SyncTransforms();
            }
            bool hit = damageEvents > 0 && attacker.WeaponShotsAccepted > weaponAccepted;
            if (expectsShot && elapsed < 9 && !hit || !expectsShot && elapsed < 2) return;

            bool correctFaction = name switch
            {
                "weapon-ffa-lane" or "weapon-rocket-range" => attacker.Motor.Team == -1 && victim.Team == -1,
                _ when ArsenalBlastAlly(name) || name=="weapon-plasma-ally" => attacker.Motor.Team >= 0 && ally.Team == attacker.Motor.Team && victim.Team != attacker.Motor.Team,
                "weapon-plasma-survivor" => attacker.Motor.Team == -1 && ally.Team == -1 && victim.Team == -2,
                "weapon-plasma-neutral" => victim.GetComponent<IEnemyActor>()?.IsEnemy==true &&
                    ((IBotRelationshipRuntime)session.Modes).RelationshipFor(attacker.gameObject,victim.gameObject)==BotRelationship.Hostile &&
                    ((IBotRelationshipRuntime)session.Modes).RelationshipFor(attacker.gameObject,ally.gameObject)==BotRelationship.Neutral,
                "weapon-friendly" => attacker.Motor.Team >= 0 && victim.Team == attacker.Motor.Team,
                "weapon-infected-ally" => attacker.Motor.Team == -2 && victim.Team == -2,
                "weapon-demo-neutral" => attacker.Motor.Team == -1 && victim.Team == -1 &&
                    ((IBotRelationshipRuntime)session.Modes).RelationshipFor(attacker.gameObject,victim.gameObject)==BotRelationship.Neutral,
                _ => fixtureMystery != null && fixtureMystery.IsDowned(victim.ActorId) && session.Modes.RulesFor(victim.gameObject).downed
            };
            if (ArsenalBlastAlly(name))
                correctFaction &= session.Modes.Rules.friendlyFire && attacker.Motor.Health == shooterHealth;
            if (CoveredBlastAlly(name))
            {
                var from = victim.transform.position + Vector3.up * .6f;
                var to = ally.transform.position + Vector3.up * .6f;
                correctFaction &= wall && Vector3.Distance(from,to) < 1.5f &&
                    Physics.Linecast(from,to,out var coverHit,1<<Layers.Surface,QueryTriggerInteraction.Ignore) &&
                    coverHit.collider.gameObject == wall;
            }
            FinishWeapon(correctFaction && sawWithheld && (expectsShot ? changed && hit && pushes == 0 && ally.Health == allyHealth : clean),name,elapsed);
        }

        static void FinishWeapon(bool pass,string name,float elapsed)
        {
            if (!pass) failures++;
            ReportLine((pass?"PASS ":"FAIL ")+name+" seconds="+F(elapsed)+" held="+sawWithheld+
                " changed="+changed+" attempts="+(attacker.WeaponShotsAttempted-weaponAttempts)+" accepted="+
                (attacker.WeaponShotsAccepted-weaponAccepted)+" damageEvents="+damageEvents+" allyPushes="+pushes+
                " sourceTeam="+attacker.Motor.Team+" targetTeam="+victim.Team+" reason="+attacker.WeaponReason);
            fixtureMystery = null;
            Next();
        }
        static CastleSurvivor survivalPredator;
        static int survivalThreatPhase;
        static float initialPredatorRange;
        static Vector3 survivalRetreatStart;
        static bool OrdinarySurvivalGoal(BotObjective goal) =>
            goal.id!=null && (goal.id.StartsWith("high-ground/",StringComparison.Ordinal) ||
                goal.id.StartsWith("explore-crossings/",StringComparison.Ordinal));

        static void PrepareUnarmedSurvivalThreat()
        {
            attacker.enabled=false;
            attacker.Motor.InputDriver=null;
            attacker.Motor.InputSuspended=true;
            attacker.Motor.Place(new Vector3(100,10.05f,100),Quaternion.LookRotation(Vector3.right));
            victim.Place(new Vector3(100.6f,10.05f,101.3f),Quaternion.LookRotation(Vector3.left));
            var spawned=(session.SurvivorBots as IEnemyPopulation)?.SpawnEnemy(new EnemySpawnSettings());
            if (!spawned || !spawned.TryGetComponent<CastleBotBrain>(out var predator))
                throw new InvalidOperationException("Ordinary Survival authority did not spawn a predator.");
            predator.enabled=false;
            survivalPredator=predator.Motor;
            survivalPredator.InputDriver=null;
            survivalPredator.InputSuspended=true;
            survivalPredator.Place(new Vector3(107,10.05f,100),Quaternion.LookRotation(Vector3.left));
            wall=Support(new Vector3(104,12,100),new Vector3(.25f,4,7));
            wall.layer=0;
            Physics.SyncTransforms();
            attacker.Spawned(false);
            attacker.Motor.InputSuspended=true;
            const BindingFlags modeMethods=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(MatchModeRuntime).GetMethod("ResetBotPerception",modeMethods).Invoke(session.Modes,null);
            typeof(MatchModeRuntime).GetMethod("ResetObjectiveDirector",modeMethods).Invoke(session.Modes,new object[]{"Survival predator fixture placement"});
            BotObjectives.Current=session.Modes;
            survivalThreatPhase=0;
            healthBefore=victim.Health;
            attemptsAtStart=attacker.PunchAttempts;
        }

        static void SampleUnarmedSurvivalThreat(float elapsed)
        {
            string source=attacker.Motor.ActorId;
            var modes=session.Modes;
            var relationship=(IBotRelationshipRuntime)modes;
            BotObjective goal=default;
            bool assigned=modes.ObjectiveDirector!=null && modes.ObjectiveDirector.TryGet(source,out goal,out _);
            bool neutral=relationship.RelationshipFor(attacker.gameObject,victim.gameObject)==BotRelationship.Neutral;
            bool armed=modes.RulesFor(attacker.gameObject).punchEnabled;
            if (survivalThreatPhase==0 && elapsed>=1 && neutral && !armed &&
                relationship.RelationshipFor(attacker.gameObject,survivalPredator.gameObject)==BotRelationship.Hostile)
            {
                if (HasObserved(source,survivalPredator.ActorId) || goal.kind==BotObjectiveKind.Attack)
                    throw new InvalidOperationException("Survival targeted a protected actor or used information through cover.");
                if (assigned && OrdinarySurvivalGoal(goal))
                {
                    ReportLine("PASS The unarmed survivor kept its ordinary "+goal.id+" lease near a neutral actor and could not see the real predator through cover.");
                    survivalThreatPhase=1;
                    wall.SetActive(false);
                    survivalPredator.Place(new Vector3(102.30f,10.05f,100),Quaternion.LookRotation(Vector3.left));
                    Physics.SyncTransforms();
                    survivalRetreatStart=attacker.transform.position;
                    initialPredatorRange=Vector3.Distance(survivalRetreatStart,survivalPredator.transform.position);
                }
            }
            else if (survivalThreatPhase==1 && assigned && goal.kind==BotObjectiveKind.Travel && !goal.subject &&
                goal.id.StartsWith("evade-predator/",StringComparison.Ordinal) && HasObserved(source,survivalPredator.ActorId))
            {
                survivalThreatPhase=2;
                attacker.enabled=true;
                attacker.Motor.InputDriver=attacker;
                attacker.Motor.InputSuspended=false;
                ReportLine("PASS Real perception displaced the terrain objective with a supported retreat from the observed hostile.");
            }
            else if (survivalThreatPhase==2 && (attacker.transform.position-survivalRetreatStart).sqrMagnitude>=2.25f &&
                Vector3.Distance(attacker.transform.position,survivalPredator.transform.position)>initialPredatorRange+1)
            {
                survivalThreatPhase=3;
                ReportLine("PASS The real motor retreated from the stationary predator by more than one metre.");
                (session.SurvivorBots as IEnemyPopulation).ClearEnemies();
            }
            else if (survivalThreatPhase==3 && assigned && OrdinarySurvivalGoal(goal) && neutral && !armed &&
                damageEvents==0 && victim.Health==healthBefore && attacker.PunchAttempts==attemptsAtStart)
            {
                ReportLine("PASS Unarmed Survival resumed its ordinary objective with the neutral unharmed and no punch attempts.");
                Next();
                return;
            }
            if (elapsed<18) return;
            failures++;
            ReportLine("FAIL unarmed-survival-threat phase="+survivalThreatPhase+" objective="+goal.id+
                " neutral="+neutral+" armed="+armed+" attempts="+(attacker.PunchAttempts-attemptsAtStart)+
                " neutralDamageEvents="+damageEvents+" seconds="+F(elapsed));
            Next();
        }

        static void PrepareMixedRoles()
        {
            if (!session.Modes.Authority || victim.Team<0 || victim.Team==attacker.Motor.Team)
                throw new InvalidOperationException("Mixed-role check needs host authority and a real opposing participant");
            var spawned = (session.SurvivorBots as IEnemyPopulation)?.SpawnEnemy(new EnemySpawnSettings());
            if (!spawned || !spawned.TryGetComponent(out CastleBotBrain enemyBrain)) throw new InvalidOperationException("Could not spawn actual enemy NPC");
            mixedEnemy=enemyBrain.Motor;enemyBrain.enabled=false;
            mixedEnemy.InputDriver=null;mixedEnemy.InputSuspended=true;
            attacker.enabled=false;attacker.Motor.InputDriver=null;attacker.Motor.InputSuspended=true;
            attacker.Motor.Place(new Vector3(100,10.05f,100),Quaternion.LookRotation(Vector3.right));
            victim.Place(new Vector3(102.65f,10.05f,101.25f),Quaternion.LookRotation(Vector3.left));
            mixedEnemy.Place(new Vector3(102.65f,10.05f,98.75f),Quaternion.LookRotation(Vector3.left));
            ally.Place(new Vector3(100.75f,10.05f,101.45f),Quaternion.LookRotation(Vector3.left));
            Physics.SyncTransforms();
            mixedEnemyHealth=mixedEnemy.Health;mixedEnemyDamage=mixedPhase=0;mixedPlayerLease=0;
            attacker.Spawned(false);
            BotObjectives.Current=session.Modes;
            healthBefore=victim.Health;
            allyHealth=ally.Health;
            ReportLine("FIXTURE Both Team Tickets opponents start equally distant and within view, with a closer teammate outside the attack lane. Only the enemy moves before combat.");
        }

        static bool HasObserved(string observer,string actor) => session.Modes.RecentlyRecognized(observer, actor);

        static void SampleMixedRoles(float elapsed)
        {
            var director=session.Modes.ObjectiveDirector;
            string source=attacker.Motor.ActorId;
            BotObjective objective=default;BotExecutionPolicy lease=default;
            bool assigned=director!=null&&director.TryGet(source,out objective,out lease);
            if (mixedPhase==0 && assigned && elapsed>.9f && objective.kind==BotObjectiveKind.Attack &&
                objective.subject==victim.gameObject && objective.id.StartsWith("enemy/",StringComparison.Ordinal) &&
                HasObserved(source,victim.ActorId)&&HasObserved(source,mixedEnemy.ActorId))
            {
                var role=Sim().Find(mixedEnemy.ActorId);
                if(role==null||role.frame.team!=-2||role.frame.role!="infected"||!mixedEnemy.GetComponent<IEnemyActor>().IsEnemy)
                    throw new InvalidOperationException("Spawned threat did not register in the live enemy faction");
                if (((IBotRelationshipRuntime)session.Modes).RelationshipFor(attacker.gameObject,ally.gameObject)!=BotRelationship.Friendly)
                    throw new InvalidOperationException("The closer mixed-role bystander was not registered as friendly.");
                mixedPlayerLease=lease.assignment;mixedPhase=1;
                ReportLine("PASS Mixed roles preferred the opposing participant while both targets were observed and equally distant.");
                mixedEnemy.Place(new Vector3(101.32f,10.05f,100),Quaternion.LookRotation(Vector3.left));Physics.SyncTransforms();
            }
            else if (mixedPhase==1 && objective.subject==mixedEnemy.gameObject && objective.id.StartsWith("repel/",StringComparison.Ordinal) &&
                lease.assignment!=mixedPlayerLease && HasObserved(source,victim.ActorId))
            {
                mixedPhase=2;attacker.enabled=true;attacker.Motor.InputSuspended=false;
                attacker.Motor.InputDriver=new StationaryCombatDriver(attacker);
                ReportLine("PASS Mixed roles reassigned to the immediate spawned threat while the competing participant remained observed.");
            }
            bool passed=mixedPhase==2&&mixedEnemyDamage>0&&mixedEnemy.Health<mixedEnemyHealth&&victim.Health==healthBefore&&
                session.Modes.Authority&&attacker.PunchesAccepted>0&&ally.Health==allyHealth&&pushes==0;
            if (!passed && elapsed<7) return;
            if (!passed) failures++;
            ReportLine((passed?"PASS ":"FAIL ")+"mixed-role-priority authority="+session.Modes.Authority+" phase="+mixedPhase+
                " finalObjective="+objective.id+" acceptedPunches="+attacker.PunchesAccepted+" enemyDamageEvents="+mixedEnemyDamage+
                " opposingParticipantDamage="+damageEvents+" friendlyDamage="+F(allyHealth-ally.Health)+" friendlyPushes="+pushes+" seconds="+F(elapsed));
            mixedEnemy=null;
            Next();
        }

        static void PrepareCarrierEscort(string name)
        {
            if (!session.Modes.Authority || ally.Team != attacker.Motor.Team || victim.Team < 0 || victim.Team == ally.Team)
                throw new InvalidOperationException("Carrier escort fixture needs a teammate and a rival on the host");
            attacker.enabled=false;attacker.Motor.InputDriver=null;attacker.Motor.InputSuspended=true;
            attacker.Motor.Place(new Vector3(100,10.05f,100),Quaternion.LookRotation(Vector3.right));
            bool crowded=name=="ctf-escort-crowded";
            ally.Place(new Vector3(crowded?107.6f:103.4f,10.05f,100),Quaternion.LookRotation(Vector3.left));
            escortRivalStart=crowded?new Vector3(114,10.05f,100):new Vector3(107,10.05f,102.25f);
            victim.Place(escortRivalStart,Quaternion.LookRotation(Vector3.left));
            wall=Support(new Vector3(105.3f,12,100),new Vector3(.25f,4,8));
            wall.layer=0;
            var homes=new[]{new Vector3(131,10.05f,115),new Vector3(131,10.05f,115)};
            homes[victim.Team]=ally.transform.position;
            if (!VipEscortFixture(name)) Sim().SetFlagHomes(homes);
            Physics.SyncTransforms();
            escortPhase=0;escortSawUnobservedLease=escortUnexpectedSighting=false;
            escortExposedAt=0;
            escortCarrierHealth=ally.Health;
            escortDistractor=null;
            escortDistractorHealth=0;
            escortDistractorDamage=0;
            escortChasedDistractor=false;
            EscortCrowd.Clear();
            genericEscortCount=observedEscortDecoys=0;
            crowdThreatPruned=crowdThreatRetained=false;
            if (crowded)
            {
                EscortCrowd.AddRange(session.Bots().Bots.Select(bot=>bot.Motor).Where(motor=>motor!=victim&&motor.Team==victim.Team).Take(24));
                if (EscortCrowd.Count!=24) throw new InvalidOperationException("Crowded escort needs 24 real opposing decoys.");
            }
            if (name=="ctf-escort-distractor")
            {
                escortDistractor=session.Bots().Bots.Select(bot=>bot.Motor).First(motor=>motor!=victim&&motor.Team==victim.Team);
                WeakenEscortDecoy(escortDistractor);
                escortDistractorDamage=0;
                escortDistractorHealth=escortDistractor.Health;
            }
            attacker.Spawned(false);
            // Remove pre-placement perceptions, then allow only the real director to observe the staged actors.
            const BindingFlags modeMethods=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(MatchModeRuntime).GetMethod("ResetBotPerception",modeMethods).Invoke(session.Modes,null);
            typeof(MatchModeRuntime).GetMethod("ResetObjectiveDirector",modeMethods).Invoke(session.Modes,new object[]{"Carrier escort fixture placement"});
            BotObjectives.Current=session.Modes;
            if (VipEscortFixture(name))
                ReportLine("FIXTURE The ally was designated by the ordinary VIP round. The approaching rival is not the opposing VIP.");
            else ReportLine("FIXTURE The ally must collect the live enemy flag. The rival begins behind solid cover and keeps ordinary controller collision when moving.");
        }

        static void WeakenEscortDecoy(CastleSurvivor decoy)
        {
            decoy.Damage(decoy.MaxHealth*.9f,null);
            if (decoy.Health<=0||decoy.Health>decoy.MaxHealth*.2f)
                throw new InvalidOperationException("The competing target needs to be alive and one hit from defeat.");
        }

        static bool CrowdedEscortSelection(string source,BotObjective objective)
        {
            if (MatchBotFacts?.GetValue(session.Modes) is not IBotModeFacts facts) return false;
            var observer=new BotDirectorActor { id=source, team=attacker.Motor.Team, body=attacker.gameObject, position=attacker.transform.position };
            GenericEscortTargets.Clear();
            SpecificEscortTargets.Clear();
            facts.Query("hostiles",observer,GenericEscortTargets);
            facts.Query("escort-threats",observer,SpecificEscortTargets);
            genericEscortCount=GenericEscortTargets.Count;
            observedEscortDecoys=EscortCrowd.Count(decoy=>HasObserved(source,decoy.ActorId)&&
                Vector3.Distance(decoy.transform.position,ally.transform.position)>7);
            crowdThreatPruned=genericEscortCount==24&&!GenericEscortTargets.Any(item=>item.subject==victim.gameObject||item.id==victim.ActorId);
            crowdThreatRetained=SpecificEscortTargets.Any(item=>item.subject==victim.gameObject);
            return observedEscortDecoys==24&&crowdThreatPruned&&crowdThreatRetained&&
                objective.kind==BotObjectiveKind.Attack&&objective.subject==victim.gameObject&&
                objective.id.StartsWith("protect-carrier/",StringComparison.Ordinal);
        }

        static void SampleCarrierEscort(string name,float elapsed)
        {
            var modes=session.Modes;
            string source=attacker.Motor.ActorId;
            BotObjective objective=default;
            var director=modes.ObjectiveDirector;
            bool assigned=director!=null&&director.TryGet(source,out objective,out _);
            bool vipMode = VipEscortFixture(name);
            bool carrying = vipMode ? Array.Exists(modes.Frame.players, player=>player.id==ally.ActorId&&player.isVip&&player.alive) :
                modes.RulesFor(ally.gameObject).carryingFlag;
            bool escorting=assigned&&objective.kind==BotObjectiveKind.Escort&&objective.subject==ally.gameObject;
            bool rivalObserved=HasObserved(source,victim.ActorId);
            bool distractorObserved=escortDistractor&&HasObserved(source,escortDistractor.ActorId);
            escortChasedDistractor|=escortDistractor&&assigned&&objective.kind==BotObjectiveKind.Attack&&objective.subject==escortDistractor.gameObject;
            if(escortPhase==0)
            {
                escortSawUnobservedLease|=assigned&&objective.kind==BotObjectiveKind.Attack&&objective.subject==victim.gameObject;
                escortUnexpectedSighting|=rivalObserved;
                if(carrying&&escorting&&elapsed>=1.25f&&!escortSawUnobservedLease&&!escortUnexpectedSighting)
                {
                    if(name=="ctf-escort-unobserved") { FinishCarrierEscort(true,name,elapsed,objective,carrying);return; }
                    ReportLine(vipMode ? "PASS The actual VIP was escorted without information on the hidden rival." :
                        "PASS Carrier collected the flag through normal gameplay and the defender stayed assigned to escort while the rival was unobserved.");
                    escortPhase=1;escortExposedAt=Time.time;
                    if (escortDistractor)
                        escortDistractor.Place(new Vector3(103,10.05f,90),Quaternion.LookRotation(Vector3.forward));
                    for (int i=0;i<EscortCrowd.Count;i++)
                    {
                        var decoy=EscortCrowd[i];
                        decoy.Place(new Vector3(100.5f+i%8*.85f,10.05f,108.5f+i/8*.85f),Quaternion.LookRotation(Vector3.back));
                        WeakenEscortDecoy(decoy);
                    }
                    wall.SetActive(false);Physics.SyncTransforms();
                    if (EscortCrowd.Count==0)
                    {
                        victim.InputDriver=new ApproachCarrierDriver(ally);victim.InputSuspended=false;
                    }
                }
            }
            else if(EscortCrowd.Count>0&&escortPhase==1&&carrying&&rivalObserved&&CrowdedEscortSelection(source,objective))
            {
                escortPhase=2;
                victim.InputDriver=new ApproachCarrierDriver(ally);victim.InputSuspended=false;
                attacker.enabled=true;attacker.Motor.InputDriver=attacker;attacker.Motor.InputSuspended=false;
                ReportLine("PASS Twenty-four visible decoys filled the generic list. The separate carrier-threat ranking retained the rival and assigned the defender to intercept.");
            }
            else if(EscortCrowd.Count==0&&escortPhase==1&&rivalObserved&&assigned&&objective.kind==BotObjectiveKind.Attack&&
                objective.subject==victim.gameObject&&objective.id.StartsWith(vipMode?"protect-vip/":"protect-carrier/",StringComparison.Ordinal)&&
                victim.transform.position.x<escortRivalStart.x-.15f&&carrying&&(!escortDistractor||
                    distractorObserved&&Vector3.Distance(ally.transform.position,escortDistractor.transform.position)>8))
            {
                escortPhase=2;
                attacker.enabled=true;attacker.Motor.InputDriver=attacker;attacker.Motor.InputSuspended=false;
                ReportLine("PASS Escort changed to the real protect-carrier attack lease when the visible rival moved toward the carrier.");
                if (escortDistractor)
                    ReportLine("PASS The escort ignored the simultaneously observed rival at "+F(escortDistractorHealth)+
                        " health while responding to the direct carrier threat.");
            }
            else if(escortPhase==2&&damageEvents>0&&attacker.PunchesAccepted>0&&carrying)
            {
                escortPhase=3;
                victim.InputSuspended=true;
                victim.Place(new Vector3(136,10.05f,127),Quaternion.identity);
                ally.Place(new Vector3(98.7f,10.05f,100),Quaternion.LookRotation(Vector3.right));
                Physics.SyncTransforms();
                ReportLine("PASS Ordinary escort combat damaged the rival. The rival left and the carrier changed position for the coverage check.");
            }
            else if(escortPhase==3&&escorting&&carrying&&attacker.ObjectiveId==objective.id&&
                Vector3.Distance(attacker.transform.position,ally.transform.position)<=2.75f&&ally.Health==escortCarrierHealth&&
                (!escortDistractor||!escortChasedDistractor&&escortDistractorDamage==0))
            {
                if (vipMode)
                {
                    var snapshot = JsonUtility.FromJson<MatchFrame>(JsonUtility.ToJson(modes.Frame));
                    var migrated = new ModeSimulation(snapshot.rules);
                    migrated.Restore(snapshot);
                    if (!migrated.Find(ally.ActorId).frame.isVip)
                        throw new InvalidOperationException("VIP designation failed the match snapshot round-trip.");
                    var rivalVip = snapshot.players.Single(player=>player.isVip&&player.team!=ally.Team);
                    var rivalRoot = modes.FindParticipantRoot(rivalVip.id);
                    if (!rivalRoot || rivalRoot.GetComponent<IDamageable>() is not IDamageable rivalDamageable)
                        throw new InvalidOperationException("The opposing VIP needs an authoritative damageable actor.");
                    rivalDamageable.Damage(rivalDamageable.MaxHealth, attacker.gameObject);
                    ReportLine("PASS VIP ally coverage resumed after interception. Lethal damage applied to the opposing VIP.");
                    escortPhase = 4;
                }
                else { FinishCarrierEscort(true,name,elapsed,objective,carrying);return; }
            }
            else if (escortPhase == 4 && modes.Frame.phase is RoundPhase.Victory or RoundPhase.Results)
            {
                FinishCarrierEscort(modes.Frame.winnerTeam == ally.Team,name,elapsed,objective,carrying);
                return;
            }
            float exposureLimit=EscortCrowd.Count==0?17f:escortPhase==1?4f:20f;
            if(escortPhase==0&&elapsed<6 || escortPhase>0&&Time.time-escortExposedAt<exposureLimit) return;
            FinishCarrierEscort(false,name,elapsed,objective,carrying);
        }

        static void FinishCarrierEscort(bool pass,string name,float elapsed,BotObjective objective,bool carrying)
        {
            if(!pass)failures++;
            ReportLine((pass?"PASS ":"FAIL ")+name+" phase="+escortPhase+" seconds="+F(elapsed)+" carrierHolding="+carrying+
                " objective="+objective.id+" unobservedAttack="+escortSawUnobservedLease+" leakedSight="+escortUnexpectedSighting+
                " rivalDamage="+damageEvents+" acceptedPunches="+attacker.PunchesAccepted+
                " coverageDistance="+F(Vector3.Distance(attacker.transform.position,ally.transform.position))+
                " carrierHealth="+F(ally.Health)+(escortDistractor?
                    " distractorHealth="+F(escortDistractor.Health)+" distractorChased="+escortChasedDistractor+
                    " distractorDamage="+escortDistractorDamage:"")+(EscortCrowd.Count>0?
                    " observedDecoys="+observedEscortDecoys+" genericCount="+genericEscortCount+
                    " genericPrunedRival="+crowdThreatPruned+" escortRetainedRival="+crowdThreatRetained+
                    " rivalHealth="+F(victim.Health)+" highestDecoyFrameHealth="+F(EscortCrowd.Max(decoy=>Sim().Find(decoy.ActorId)?.frame.health??-1))+
                    " rivalGenericUtility="+string.Join(",",GenericEscortTargets.Where(item=>item.id==victim.ActorId).Select(item=>F(item.utility)))+
                    " lowestGenericUtility="+(GenericEscortTargets.Count>0?F(GenericEscortTargets[^1].utility):"none"):""));
            Next();
        }
        static GameObject Support(Vector3 position,Vector3 scale)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name="Combat supported footing fixture";go.layer=Layers.Surface;
            go.transform.position=position;go.transform.localScale=scale;var body=go.AddComponent<Rigidbody>();body.isKinematic=true;body.useGravity=false;return go;
        }
        static bool Production(string name)=>name.EndsWith("-contact",StringComparison.Ordinal)||name=="survivor-repel"||name=="retreat-repel"||name=="mystery-repel"||name=="survival-option";
        static void WitnessStrike()
        {
            var mystery=(MysterySimulation)typeof(MatchModeRuntime).GetField("mystery",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);
            if(mystery.Role(victim.ActorId)!=MysteryRole.Murderer)throw new Exception("Witness fixture requires the initial murderer role");
            mystery.SetSpecial(victim.ActorId,true);victim.InputSuspended=false;
            bool accepted=victim.RequestPunch(victim.ViewPose.position,Vector3.forward,2);victim.InputSuspended=true;
            var strikes=(Dictionary<string,float>)typeof(MatchModeRuntime).GetField("mysteryStrikes",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);
            if(!accepted||!strikes.TryGetValue(victim.ActorId,out var until)||until<=Time.time)throw new Exception("Initial special strike was not announced through the actual punch action");
            File.AppendAllText(Report,"Murderer made a real visible special strike into empty space during initial observation; observer knowledge must come from normal witness processing.\n");
        }
        static void PrepareGroundProbe()
        {
            wall=Support(new Vector3(100,13,100),new Vector3(4,2,2));Physics.SyncTransforms();
            var motor=attacker.Motor;motor.InputSuspended=true;target.enabled=false;
            var probe=typeof(CastleSurvivor).GetMethod("ProbeGround",BindingFlags.Instance|BindingFlags.NonPublic);
            bool Ground(Vector3 feet){motor.Teleport(feet,Quaternion.identity);probe.Invoke(motor,null);return motor.Grounded;}
            float radius=motor.Capsule.radius,scale=motor.playerScale;
            float y=14-(radius*.8f+motor.Capsule.skinWidth);
            bool lip=Ground(new Vector3(100,y,101+radius*.925f));
            bool corner=Ground(new Vector3(102+radius*.65f,y,101+radius*.65f));
            bool air=!Ground(new Vector3(100,14,103));
            bool side=!Ground(new Vector3(100,13,101+radius*.6f));
            bool ordinary=Ground(new Vector3(100,14-(.1f*scale+motor.Capsule.skinWidth),101+radius*.35f));
            groundProbePassed=lip&&corner&&air&&side&&ordinary;
            File.AppendAllText(Report,"Ground probe: rounded lip="+lip+" diagonal corner="+corner+" unsupported-air rejected="+air+" vertical-wall rejected="+side+" ordinary lip="+ordinary+" radius="+radius+" scale="+scale+"\n");
        }
        static void Field(string name,object value)=>typeof(CastleBotBrain).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(attacker,value);
        static void PrepareClimb()
        {
            wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Climb cancellation fixture";wall.layer=Layers.Surface;
            wall.transform.position=new Vector3(104,12,100);wall.transform.localScale=new Vector3(4,4,4);
            var body=wall.AddComponent<Rigidbody>();body.isKinematic=true;body.useGravity=false;wall.AddComponent<BotCombatClimbSurface>();
            Physics.SyncTransforms();
            var end=new Vector3(102.8f,14,100);
            attacker.Motor.Place(new Vector3(101.5f,10.05f,100),Quaternion.LookRotation(Vector3.right));
            victim.Place(new Vector3(130,10.05f,100),Quaternion.identity);
            target.kind=BotObjectiveKind.Travel;target.memoryOnly=true;target.remembered=end;
            attacker.SetJourneyDestination(end,30);
            var objective=new BotObjective{id="fixture-attack",kind=BotObjectiveKind.Travel,position=end,radius=.5f,expiresAt=Time.time+30};
            if(!(bool)typeof(CastleBotBrain).GetMethod("BindExecution",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(attacker,new object[]{objective,false}))throw new Exception("Climb fixture could not bind its initial travel assignment");
            Field("selectedObjective",objective);Field("hasObjective",true);Field("nextObjective",Time.time+30);
            Field("goal",new CastleBotLanding{surface=wall.transform,body=body,local=wall.transform.InverseTransformPoint(end),route=CastleBotRoute.Climb});
            Field("hasGoal",true);Field("goalSince",Time.time);Field("nextPlan",Time.time+30);sawClimb=false;
            File.AppendAllText(Report,"FIXTURE cancel-climb: one initial physical Climb goal on a supported 4m test surface. Once the normal motor grips, revoke its strategic lease. Only ordinary movement may finish the mantle.\n");
        }
        static void Sample()
        {
            string name=Cases[stage];float elapsed=Time.time-began;
            if (Weapon(name)) { SampleWeapon(name,elapsed); return; }
            if (name=="mixed-role-priority") { SampleMixedRoles(elapsed); return; }
            if (name=="unarmed-survival-threat") { SampleUnarmedSurvivalThreat(elapsed); return; }
            if (CarrierEscortFixture(name)) { SampleCarrierEscort(name,elapsed); return; }
            if(Production(name)&&session.Modes.ObjectiveDirector!=null&&session.Modes.ObjectiveDirector.TryGet(attacker.Motor.ActorId,out var contact,out _)&&contact.kind==BotObjectiveKind.Attack&&contact.id.StartsWith("repel/",StringComparison.Ordinal))sawContactTask=true;
            sawWindup|=attacker.CombatState==BotCombatState.Windup;sawFlank|=attacker.CombatState==BotCombatState.Flank;sawApproach|=attacker.CombatState==BotCombatState.Approach;
            if((name=="cancel-windup"||name=="dodge-windup")&&!changed&&attacker.CombatState==BotCombatState.Windup)
            {changed=true;if(name=="cancel-windup")target.enabled=false;else victim.Place(new Vector3(125,10.05f,100),Quaternion.identity);}
            if(name=="cancel-climb"&&!changed&&attacker.Motor.Climbing){sawClimb=true;changed=true;target.enabled=false;File.AppendAllText(Report,"Climb lease revoked after real grip at "+attacker.transform.position+"\n");}
            var p=attacker.transform.position;
            if(Time.time>=nextCsv)
            {nextCsv=Time.time+.1f;File.AppendAllText(Csv,string.Join(",",name,F(elapsed),attacker.CombatState,attacker.CombatReason.Replace(',',';'),F(p.x),F(p.y),F(p.z),F(victim.Health),attacker.PunchAttempts,attacker.PunchesAccepted,attacker.PunchesWithheld)+"\n");}
            bool positive=name=="approach-face-hit"||name=="too-close"||name=="carrier-flank"||name=="ally-interception"||name=="sustained-combat"||name=="hill-hit"||name=="territory-push"||name=="infection-conversion"||name=="mystery-murder"||name=="cancel-climb"||name=="airborne-opponent"||name=="gap-reach";
            positive|=Production(name)&&name!="mystery-unknown-contact";
            float limit=positive?16:4;
            if(name=="ground-lip")limit=.05f;
            bool hit=name=="territory-push"?victimPushes>0:name=="infection-conversion"?Sim().Find(victim.ActorId).frame.role=="infected":name=="mystery-murder"?session.Modes.Frame.mystery.bodies.Any(b=>b.id==victim.ActorId):victim.Health<healthBefore;
            if(name=="sustained-combat")hit=damageEvents>=3;
            if(name=="territory-contact"||name=="survival-option")hit=victimPushes>0;
            if(name=="airborne-opponent")hit=airDamage;
            if(name=="cancel-climb")hit=changed&&sawClimb&&attacker.Motor.Grounded&&!attacker.Motor.Climbing&&!attacker.Motor.Vaulting&&attacker.transform.position.y>13.8f;
            if(SessionState.GetBool(Key+"Screenshot",false)&&damageEvents>0&&victim.Health<healthBefore&&
                !SessionState.GetBool(Key+"ScreenshotWritten",false))
            {
                var target=(attacker.transform.position+victim.transform.position)*.5f+Vector3.up*.95f;
                var attackLine=(victim.transform.position-attacker.transform.position).normalized;
                var eye=target+Vector3.Cross(Vector3.up,attackLine).normalized*3.5f-attackLine*.7f+Vector3.up*.7f;
                ScreenshotThroughputFixture.Capture("bots-punch",session.ActiveCamera,eye,target,58,
                    "GameEvents.Damaged observed on victim; actual ordinary bot punch resolved in " + fixtureMode +
                    "; case=" + name + "; damage events=" + damageEvents + "; victim health=" + F(healthBefore) +
                    " -> " + F(victim.Health) + "; attacker=" + attacker.Motor.ActorId + "; victim=" + victim.ActorId +
                    "; production motors and damage; fixture support, actor placement and objective.");
                SessionState.SetBool(Key+"ScreenshotWritten",true);
            }
            if(positive&&elapsed<limit&&!hit)return;
            if(!positive&&elapsed<limit)return;
            bool pass=positive?hit&&cadence&&firstPunch>=.25f:attacker.PunchAttempts==attemptsAtStart&&!hit;
            if(name=="cancel-climb")pass=hit&&attacker.PunchAttempts==attemptsAtStart;
            if(name=="ground-lip")pass=groundProbePassed;
            if(name=="gap-reach")pass&=attacker.Motor.Grounded&&Vector3.ProjectOnPlane(attacker.transform.position-new Vector3(100,0,100),Vector3.up).sqrMagnitude<.04f;
            if(Production(name))pass&=name=="mystery-unknown-contact"?!sawContactTask:sawContactTask;
            if(name=="survivor-repel")pass&=Sim().Find(attacker.Motor.ActorId).frame.role=="survivor"&&Sim().Find(victim.ActorId).frame.role=="infected";
            if(name=="retreat-repel")pass&=attacker.Motor.Health<attacker.Motor.MaxHealth*.35f;
            if(name=="mystery-repel"||name=="mystery-unknown-contact")
            {var mystery=(MysterySimulation)typeof(MatchModeRuntime).GetField("mystery",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);pass&=mystery.Role(attacker.Motor.ActorId)==MysteryRole.Innocent&&mystery.Role(victim.ActorId)==MysteryRole.Murderer;}
            if(name=="approach-face-hit")pass&=sawWindup&&sawApproach;
            if(name=="carrier-flank")pass&=sawFlank&&session.Modes.RulesFor(victim.gameObject).carryingFlag;
            if(name=="ally-interception")pass&=ally.Health==allyHealth&&pushes==0&&attacker.PunchesWithheld>0;
            if(name=="cancel-windup"||name=="dodge-windup")pass&=changed;
            if(name=="carrier-attacker")pass&=session.Modes.RulesFor(attacker.gameObject).carryingFlag;
            if(!pass)failures++;
            if(!pass&&Production(name))DiagnoseContact();
            File.AppendAllText(Report,(pass?"PASS ":"FAIL ")+name+" seconds="+elapsed.ToString("F3")+" health="+victim.Health+" attempts="+(attacker.PunchAttempts-attemptsAtStart)+" damageEvents="+damageEvents+" victimPushes="+victimPushes+" withheld="+attacker.PunchesWithheld+" windup="+sawWindup+" flank="+sawFlank+" changed="+changed+" climbed="+sawClimb+" productionContact="+sawContactTask+" position="+attacker.transform.position+" allyPushes="+pushes+" reason="+attacker.CombatReason+"\n");
            Next();
        }
        static void DiagnoseContact()
        {
            var modes=session.Modes;var sim=Sim();var self=sim.Find(attacker.Motor.ActorId);var other=sim.Find(victim.ActorId);
            File.AppendAllText(Report,"CONTACT DEBUG mode="+modes.Rules.mode+" phase="+modes.Frame.phase+" authority="+modes.Authority+" provider="+BotObjectives.Current?.GetType().Name+" source="+attacker.Motor.ActorId+" victim="+victim.ActorId+"\n");
            foreach(var p in new[]{self,other})if(p!=null)File.AppendAllText(Report,"  participant="+p.frame.id+" present="+p.present+" alive="+p.frame.alive+" dying="+p.frame.dying+" bot="+p.frame.bot+" role="+p.frame.role+" team="+p.frame.team+" framePos="+p.frame.position+"\n");else File.AppendAllText(Report,"  MISSING participant\n");
            File.AppendAllText(Report,"  body source="+attacker.transform.position+" victim="+victim.transform.position+" sourceAlive="+attacker.Motor.Alive+" victimAlive="+victim.Alive+" punchEnabled="+modes.RulesFor(attacker.gameObject).punchEnabled+"\n");
            if(modes.ObjectiveDirector!=null)foreach(var e in modes.ObjectiveDirector.History.TakeLast(12))File.AppendAllText(Report,"  assignment="+e.actor+" "+e.objective+" "+e.outcome+" "+e.reason+"\n");
        }
        static void Punch(CastleSurvivor actor,Vector3 origin,Vector3 direction,float speed)
        {float t=Time.time-began;if(firstPunch<0)firstPunch=t;if(Time.time-lastPunch<actor.punchCooldown-.01f)cadence=false;lastPunch=Time.time;}
        static void Damage(GameObject actor,float amount)
        {if(victim&&actor==victim.gameObject){damageEvents++;if(attacker&&victim.transform.position.y-attacker.transform.position.y>.65f)airDamage=true;}if(mixedEnemy&&actor==mixedEnemy.gameObject)mixedEnemyDamage++;if(escortDistractor&&actor==escortDistractor.gameObject)escortDistractorDamage++;}
        static void Push(GameObject actor,Vector3 force){if(ally&&actor==ally.gameObject)pushes++;if(victim&&actor==victim.gameObject)victimPushes++;}
        static string F(float value)=>value.ToString("F3",System.Globalization.CultureInfo.InvariantCulture);
        static void Log(string message,string trace,LogType type)
        {if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert){errors++;File.AppendAllText(Report,"ERROR "+message+"\n"+trace+"\n");}}
        static void Finish()
        {
            SessionState.SetBool(Key,false);Application.logMessageReceived-=Log;GameEvents.Damaged-=Damage;GameEvents.Pushed-=Push;
            if(attacker)attacker.Motor.PunchRequested-=Punch;
            BotObjectives.Current=session?session.Modes:null;
            bool captureReady = !SessionState.GetBool(Key+"Screenshot",false) ||
                SessionState.GetBool(Key+"ScreenshotWritten",false);
            SessionState.SetInt(Key+"Exit",failures+errors==0&&captureReady?0:2);
            Time.timeScale=SessionState.GetFloat(Key+"Scale",1);Time.captureFramerate=SessionState.GetInt(Key+"Capture",0);Application.targetFrameRate=SessionState.GetInt(Key+"Target",-1);
            try{File.AppendAllText(Report,"COMPLETE failures="+failures+" runtimeErrors="+errors+". Desktop fixtures only; no headset or second peer.\n");}
            finally{EditorApplication.ExitPlaymode();}
        }
    }
    public sealed class BotCombatClimbSurface:MonoBehaviour,IClimbable
    {
        public bool CanClimb=>true;
        public float Grip=>1;
        public Transform Anchor=>transform;
        public Rigidbody Body=>GetComponent<Rigidbody>();
        public Transform Visual=>transform;
    }
}
