using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CastleBots;
using DeadlyJenga.World.Hazards;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class BotModeBehaviorChecks
    {
        const string Key="BotModeBehaviorChecks";
        [Serializable] public sealed class Request
        {
            public int bots=10,maxSeconds=300,waveSeed,fireReplayBlock;
            public bool enemyVisuals, ascentFixture, mysteryInteractions, liveWave, waveAtSpawnHeight, liveFire, concurrentRain, deathFrameProbe, deathAllocationTrace, sandDeathCpu, combatDeath, waveSupportTrace, fireRecoveryWitness;
            public GameModeKind[] modes={GameModeKind.Demo,GameModeKind.Survival,GameModeKind.KingOfHill,GameModeKind.BlockControl,GameModeKind.TeamTickets,GameModeKind.Infection,GameModeKind.MurderMystery,GameModeKind.CaptureFlag};
        }
        [Serializable] sealed class SavedScene { public string path; public bool loaded,active; }
        [Serializable] sealed class Scenes { public SavedScene[] scenes; }
        static Request request;
        static CastlePlaySession session;
        static GameObject previousWorld,interactionFloor;
        static string interactionTarget;
        static Vector3 initialBodyPosition;
        static int stage=-1,failures,runtimeErrors,initialInfected,peakInfected,owned,captures,botKills,damage;
        static float began,nextSample,maxHill,pendingInteractionAt,pendingMurderAt;
        static double boot;
        static bool ready,restoring,pendingStage,pendingRound;
        static int setupFrame;
        static readonly HashSet<int> damaged=new HashSet<int>();
        static readonly HashSet<string> actionNames=new HashSet<string>();
        static string Report=>ProjectPath.Report("BotModeBehaviors.txt");
        static string Csv=>ProjectPath.Report("BotModeBehaviors.csv");
        static BotModeBehaviorChecks()
        {
            EditorApplication.update+=Tick;
            EditorApplication.playModeStateChanged+=state=>{if(state==PlayModeStateChange.EnteredEditMode&&SessionState.GetBool(Key+"Restore",false))Restore();};
        }
        [MenuItem("Tools/Deadly Jenga/Validation/Check All Mode Bot Behaviors")]
        public static void Run()=>Begin(new Request());
        public static void RunInfectionBatch() => RunModeBatch(GameModeKind.Infection);
        public static void RunCaptureFlagBatch() => RunModeBatch(GameModeKind.CaptureFlag);
        public static void RunHillBatch() => RunModeBatch(GameModeKind.KingOfHill);
        public static void RunBlockControlBatch() => RunModeBatch(GameModeKind.BlockControl);
        public static void RunSurvivalWaveBatch() => RunModeBatch(GameModeKind.Survival,true);
        public static void RunSurvivalHighWaveBatch() => RunModeBatch(GameModeKind.Survival,true,true);

        public static void RunSeededSurvivalWaveBatch() => RunModeBatch(GameModeKind.Survival,true,true,waveSeed:20261202);
        public static void RunSurvivalWaveSupportTraceBatch() => RunModeBatch(GameModeKind.Survival,true,true,waveSeed:20261202,waveSupportTrace:true);
        public static void RunSurvivalRainWaveBatch() => RunModeBatch(GameModeKind.Survival,true,true,waveSeed:20261202,concurrentRain:true);
        public static void RunEnemyVisualDiscoveryBatch() => Begin(new Request{bots=2,enemyVisuals=true,modes=new[]{GameModeKind.TeamTickets}},true);
        public static void RunSandDeathFramesBatch() => Begin(new Request{bots=1,deathFrameProbe=true,modes=new[]{GameModeKind.TeamTickets}},true);
        public static void RunSandDeathAllocationBatch() => Begin(new Request{bots=1,deathFrameProbe=true,deathAllocationTrace=true,modes=new[]{GameModeKind.TeamTickets}},true);
        public static void RunSandDeathCpuBatch() => Begin(new Request{bots=1,deathFrameProbe=true,sandDeathCpu=true,modes=new[]{GameModeKind.TeamTickets}},true);
        public static void RunSolidCombatDeathBatch() => Begin(new Request{bots=1,deathFrameProbe=true,combatDeath=true,modes=new[]{GameModeKind.TeamTickets}},true);
        static System.Collections.IEnumerator deathFrames;
        static int deathFrameNumber;
        public static void RunSurvivalFireBatch() => RunModeBatch(GameModeKind.Survival,liveFire:true);
        public static void RunFireSupport92Batch() => RunModeBatch(GameModeKind.Survival,liveFire:true,fireReplayBlock:92);
        public static void RunFireSupport93Batch() => RunModeBatch(GameModeKind.Survival,liveFire:true,fireReplayBlock:93);

        public static void RunFireSupport93RecoveryBatch() =>
            RunModeBatch(GameModeKind.Survival,liveFire:true,fireReplayBlock:93,fireRecoveryWitness:true);

        static void RunModeBatch(GameModeKind mode,bool liveWave=false,bool waveAtSpawnHeight=false,bool liveFire=false,int waveSeed=0,bool concurrentRain=false,bool waveSupportTrace=false,int fireReplayBlock=0,bool fireRecoveryWitness=false)
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use an idle batch editor for a single-mode acceptance run.");
            Begin(new Request { bots = 6, maxSeconds = 100, modes = new[] { mode }, liveWave=liveWave, waveAtSpawnHeight=waveAtSpawnHeight, liveFire=liveFire, waveSeed=waveSeed, concurrentRain=concurrentRain, waveSupportTrace=waveSupportTrace,fireReplayBlock=fireReplayBlock,fireRecoveryWitness=fireRecoveryWitness },true);
        }

        static void Begin(Request input,bool singleModeBatch=false)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||SpectatorVideoCapture.Busy)throw new InvalidOperationException("Bot mode checks require an idle Editor.");
            var scenes=EditorSceneManager.GetSceneManagerSetup();
            bool emptyWorker=singleModeBatch && EmptyBatch(scenes);
            foreach(int i in Enumerable.Range(0,UnityEngine.SceneManagement.SceneManager.sceneCount))
            {
                var scene=UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if(scene.isDirty || string.IsNullOrEmpty(scene.path) && (!emptyWorker || scene.rootCount!=0))
                    throw new InvalidOperationException("Save edited scenes first.");
            }
            if(input.modes==null||input.modes.Length==0||input.modes.Any(m=>!Enum.IsDefined(typeof(GameModeKind),m)))
                throw new ArgumentException("Choose valid modes.");
            if(input.fireReplayBlock!=0 && (!input.liveFire || input.fireReplayBlock is not (92 or 93)))
                throw new ArgumentException("Select a recorded fire support in a live fire trial.");
            if(input.fireRecoveryWitness && (!singleModeBatch || input.fireReplayBlock!=93 || input.bots<2 ||
                input.modes.Length!=1 || input.modes[0]!=GameModeKind.Survival))
                throw new ArgumentException("Fire recovery observation requires the pinned block 93 Survival batch.");
            if(input.waveSupportTrace && (!singleModeBatch || !input.liveWave))
                throw new ArgumentException("Wave support tracing requires a single-mode live wave batch.");
            if(input.deathFrameProbe)
            {
                if(input.bots!=1||input.modes.Length!=1||input.modes[0]!=GameModeKind.TeamTickets)
                    throw new ArgumentException("The death-frame probe requires one bot in a Team Tickets match.");
            }
            else if(input.bots<2||input.bots>50)throw new ArgumentException("Choose 2..50 bots.");
            if(input.mysteryInteractions&&(input.bots<4||!input.modes.Contains(GameModeKind.MurderMystery)))throw new ArgumentException("Mystery interaction fixtures require at least four bots and a Mystery stage.");
            input.maxSeconds=Mathf.Clamp(input.maxSeconds,20,300);
            SessionState.SetBool(Key+"SingleModeBatch",singleModeBatch);
            if(singleModeBatch)
            {
                NpcFixtureEvidence.Begin(Key+"Evidence","NpcMode"+input.modes[0]);
                Debug.Log("NPC mode batch starting scenes "+DescribeScenes(scenes));
            }
            SessionState.SetString(Key+"Scenes",JsonUtility.ToJson(new Scenes{scenes=scenes.Select(s=>
                new SavedScene{path=s.path,loaded=s.isLoaded,active=s.isActive}).ToArray()}));
            SessionState.SetString(Key+"Choices",JsonUtility.ToJson(SpectatorRecordingPlan.Current()));
            SessionState.SetBool(Key+"Lobby",MatchSetup.FromLobby);SessionState.SetBool(Key+"Local",MatchSetup.StartLocalSession);
            SessionState.SetInt(Key+"Role",(int)MysteryChoices.RequestedRole);
            SessionState.SetFloat(Key+"Scale",Time.timeScale);SessionState.SetInt(Key+"Capture",Time.captureFramerate);SessionState.SetInt(Key+"Target",Application.targetFrameRate);
            SessionState.SetString(Key+"Request",JsonUtility.ToJson(input));SessionState.SetBool(Key,true);
            File.WriteAllText(Report,"Actual Game scene, ordinary bot motors and authoritative outcomes. Per-mode maps; Mystery uses the KOTH map because no dedicated Mystery map is shipped. Controlled initial setups are described per fixture below. Subsequent movement, interactions, damage, claims, infection conversions and scoring use ordinary gameplay. Disasters disabled to isolate objectives.\n");
            File.WriteAllText(Csv,"mode,time,id,objective,action,state,x,y,z,health,role,travel,idle,tripX,tripY,tripZ,goalX,goalY,goalZ,debug,routeChange,combat,combatReason,punchAttempts,punchAccepted,punchWithheld,grounded,standingBlock,supportVx,supportVy,supportVz,motorVx,motorVy,motorVz,submersion,pushObserved\n");
            if(input.waveSupportTrace)File.WriteAllText(WaveSupportTrace,"time,actor,action,support,centerDepth,shapeDepth,forecast8s,supportSpeed,underlyingBody,underlyingShapeDepth,underlyingSpeed,survivorSubmersion,bearingContact,bearingForecast8s\n");
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));EditorApplication.EnterPlaymode();
        }
        static void Tick()
        {
            if(!SessionState.GetBool(Key,false))
            {
                var path=ProjectPath.Report("BotModeBehaviors.request.json");
                if(!File.Exists(path)||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode||SpectatorVideoCapture.Busy)return;
                try{var json=File.ReadAllText(path);File.Delete(path);Begin(JsonUtility.FromJson<Request>(json));}catch(Exception e){File.WriteAllText(Report,"FAIL "+e);}
                return;
            }
            var cancel=ProjectPath.Report("BotModeBehaviors.cancel");
            if(File.Exists(cancel)){File.Delete(cancel);failures++;File.AppendAllText(Report,"Cancelled.\n");Finish();return;}
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||!EditorApplication.isPlaying)return;
            try
            {
                if(request==null)
                {
                    request=JsonUtility.FromJson<Request>(SessionState.GetString(Key+"Request",""));stage=-1;failures=runtimeErrors=0;ready=false;pendingRound=pendingStage=false;pendingInteractionAt=0;boot=EditorApplication.timeSinceStartup;
                    Time.captureFramerate=request.deathFrameProbe?0:60;Time.timeScale=1;Application.targetFrameRate=60;
                    Application.logMessageReceived+=OnLog;GameEvents.Damaged+=OnDamage;GameEvents.Eliminated+=OnEliminated;
                    if(request.liveWave)GameEvents.Pushed+=OnWavePush;
                    if(request.liveFire)GameEvents.Pushed+=OnFirePush;
                }
                if(!ready)
                {
                    if(EditorApplication.timeSinceStartup-boot<3)return;
                    session=UnityEngine.Object.FindFirstObjectByType<CastlePlaySession>();
                    if(!session||session.SurvivorBots==null){if(EditorApplication.timeSinceStartup-boot>30)throw new Exception("Session startup timeout");return;}
                    if(session.Social!=null)session.Social.VoiceEnabled=false;
                    session.SetMenu(false);session.Survivor().InputSuspended=true;ready=true;Next();return;
                }
                if(pendingRound){if(Time.frameCount<setupFrame)return;pendingRound=false;StartStage();return;}
                if(pendingStage){if(Time.frameCount<setupFrame)return;pendingStage=false;SetupStage();return;}
                if(pendingInteractionAt>0){if(Time.time<pendingInteractionAt)return;pendingInteractionAt=0;SetupMysteryInteraction();began=nextSample=Time.time;return;}
                if(pendingMurderAt>0){if(Time.time<pendingMurderAt)return;pendingMurderAt=0;PrepareSheriffBody();began=nextSample=Time.time;return;}
                var frame=session.Modes.Frame;var mode=request.modes[stage];
                if(request.deathFrameProbe || request.enemyVisuals)
                {
                    if(deathFrameNumber==Time.frameCount)return;
                    deathFrameNumber=Time.frameCount;
                    deathFrames??=request.enemyVisuals ? LonghandBruteChecks.CheckEnemyVisualDiscovery(session,Report) : request.combatDeath
                        ? NpcDeathFrameChecks.RunCombat(session,Report,NpcFixtureEvidence.Output(Key+"Evidence",""))
                        : NpcDeathFrameChecks.Run(session,Report,NpcFixtureEvidence.Output(Key+"Evidence",""),request.deathAllocationTrace,request.sandDeathCpu);
                    if(!deathFrames.MoveNext())Finish();
                    return;
                }
                if(request.liveWave) ObserveWave();
                if(request.liveFire) ObserveFire();
                peakInfected=Mathf.Max(peakInfected,frame.players.Count(p=>p.bot&&p.role=="infected"));
                owned=Mathf.Max(owned,frame.teams.Sum(t=>t.ownedBlocks));captures=Mathf.Max(captures,frame.teams.Sum(t=>t.captures));
                if(mode==GameModeKind.KingOfHill)maxHill=Mathf.Max(maxHill,frame.players.Where(p=>p.bot).Select(p=>p.metric).DefaultIfEmpty().Max());
                if(Time.time>=nextSample)
                {
                    nextSample=Time.time+1;
                    if(request.mysteryInteractions&&mode==GameModeKind.MurderMystery)foreach(var body in Mystery().Public().bodies)File.AppendAllText(Report,"Body t="+F(Time.time-began)+" at="+body.position+" reported="+body.reported+" lost="+body.lost+" sheriff="+body.sheriff+" finder="+body.finder+"\n");
                    foreach(var bot in session.Bots().Bots)
                    {
                        var actor=bot.GetComponent<IModeActor>();var p=frame.players.FirstOrDefault(p=>p.id==actor.ActorId);var pos=bot.transform.position;
                        actionNames.Add(string.IsNullOrEmpty(bot.ObjectiveId)?"free-explore":bot.ObjectiveId.Split('/')[0]);
                        File.AppendAllText(Csv,string.Join(",",mode,F(Time.time-began),actor.ActorId,bot.ObjectiveId,bot.CurrentAction,bot.MovementState,F(pos.x),F(pos.y),F(pos.z),F(p?.health??1),p?.role,F(bot.TravelDistance),F(bot.UnexplainedIdleSeconds),F(bot.TripDestination.x),F(bot.TripDestination.y),F(bot.TripDestination.z),F(bot.Goal.x),F(bot.Goal.y),F(bot.Goal.z),bot.DebugState?.Replace(',',';'),bot.LastRouteChange?.Replace(',',';'),bot.CombatState,bot.CombatReason?.Replace(',',';'),bot.PunchAttempts,bot.PunchesAccepted,bot.PunchesWithheld)+WaveMotionCsv(bot,p)+"\n");
                    }
                }
                float elapsed=Time.time-began;
                if(elapsed<20)return;
                bool outcome=Outcome(mode);
                float deadline=request.mysteryInteractions&&mode==GameModeKind.MurderMystery?45:request.maxSeconds;
                if(!outcome&&elapsed<deadline&&frame.phase==RoundPhase.Playing)return;
                int moved=session.Bots().Bots.Count(b=>b.TravelDistance>2);
                bool pass=outcome&&(request.mysteryInteractions&&mode==GameModeKind.MurderMystery||moved>=Mathf.Max(1,request.bots/2))&&session.Bots().Bots.All(b=>b.UnexplainedIdleSeconds<Mathf.Max(10,elapsed*.6f));
                if(!pass)failures++;
                if(request.liveFire && fireActor)
                {
                    File.AppendAllText(Report,$"FIRE VERDICT original={fireActor.GetComponent<IModeActor>().ActorId} phase={frame.phase} winner={frame.winner} winnerActor={SurvivalWinner(frame)?.id} fireActive={fireSource&&fireSource.Active} escaped={fireEscaped} recovered={fireRecovered} health={fireActor.Motor.Health:F2} worstStationaryEvadeLoss={worstFireLoss:P1}\n");
                    if(fireWitness)
                        File.AppendAllText(Report,$"FIRE witness final actor={fireWitness.GetComponent<IModeActor>().ActorId} health={fireWitness.Motor.Health:F2} grounded={fireWitness.Motor.Grounded} survivors={frame.survivorsLeft}\n");
                }
                if(request.liveWave)
                {
                    File.AppendAllText(Report,$"WAVE VERDICT phase={frame.phase} outcome={outcome} waveEnded={waveEnded} survival20={frame.players.Count(p=>p.bot&&p.alive&&p.survivalSeconds>=20)}\n");
                    foreach(var pair in waveTrials)
                    {
                        var bot=pair.Key;
                        var player=frame.players.FirstOrDefault(p=>p.id==pair.Value.actorId);
                        File.AppendAllText(Report,$"WAVE ACTOR {pair.Value.actorId} escaped={escapedWave.Contains(bot)} reducedPeak={pair.Value.ReducedPeak} motorAlive={bot&&bot.Motor.Alive} respawns={(bot?bot.Respawns:-1)} modeAlive={player?.alive} role={player?.role} survivalSeconds={player?.survivalSeconds:F3}\n");
                    }
                }
                File.AppendAllText(Report,(pass?"PASS ":"FAIL ")+mode+" seconds="+F(elapsed)+" bots="+session.SurvivorBots.Count+" moved="+moved+" hillSeconds="+F(maxHill)+" owned="+owned+" captures="+captures+" infected="+initialInfected+"->"+peakInfected+" botKills="+botKills+" damageEvents="+damage+" damagedBots="+damaged.Count+" actions="+string.Join("|",actionNames.OrderBy(s=>s))+"\n");
                var director=session.Modes.ObjectiveDirector;
                if(director!=null)foreach(var e in director.History)File.AppendAllText(Report,"  "+e.actor+" "+e.objective+" "+e.outcome+" "+e.reason+"\n");
                if(stage+1<request.modes.Length)Next();else Finish();
            }
            catch(Exception e){failures++;File.AppendAllText(Report,"FAIL "+e+"\n");Finish();}
        }
        static bool Outcome(GameModeKind mode)
        {
            var frame=session.Modes.Frame;
            switch(mode)
            {
                case GameModeKind.Demo:return session.Bots().Bots.Any(b=>b.TravelDistance>4);
                case GameModeKind.Survival:
                    if (!frame.players.Any(IsSurvivingBot)) return false;
                    if (request.liveFire)
                    {
                        if (!fireEscaped || worstFireLoss>=.25f || !fireActor || !fireActor.Motor.Alive || fireActor.Respawns!=0)
                            return false;
                        string original=fireActor.GetComponent<IModeActor>().ActorId;
                        if (!frame.players.Any(p=>p.id==original && IsSurvivingBot(p))) return false;
                        bool recoveredAfterFire=fireRecovered && (!fireSource || !fireSource.Active);
                        bool wonRound=!request.fireRecoveryWitness && SurvivalWinner(frame)?.id==original;
                        if (!recoveredAfterFire && !wonRound) return false;
                    }
                    return !request.liveWave || WaveSurvived(frame.players);
                case GameModeKind.KingOfHill:return maxHill>=1;
                case GameModeKind.BlockControl:return owned>=2&&frame.teams.Any(t=>t.points>1);
                case GameModeKind.TeamTickets:return frame.players.Any(p=>p.bot&&p.kills>0)&&damage>0;
                case GameModeKind.Infection:return peakInfected>initialInfected&&frame.players.Any(p=>p.bot&&p.kills>0);
                case GameModeKind.MurderMystery:return request.mysteryInteractions?InteractionOutcome():frame.players.Any(p=>p.bot&&p.kills>0)&&frame.mystery.bodies.Length>0;
                case GameModeKind.CaptureFlag:return captures>0;
                default:return false;
            }
        }
        static MatchPlayerFrame SurvivalWinner(MatchFrame frame)
        {
            if (frame.phase!=RoundPhase.Victory || frame.survivorsLeft!=1) return null;
            var survivors=frame.players.Where(p=>p.alive && !p.dying && p.role!="spectator" && p.role!="infected").ToArray();
            return survivors.Length==1 && survivors[0].name==frame.winner ? survivors[0] : null;
        }

        static bool IsSurvivingBot(MatchPlayerFrame player) =>
            player.bot && player.alive && !player.dying && player.role!="spectator" && player.survivalSeconds>=20;

        static bool WaveSurvived(MatchPlayerFrame[] players)
        {
            if (!waveEnded || request.waveAtSpawnHeight && waveCohort.Values.Any(member=>member.LeftDryGround)) return false;
            foreach (var bot in escapedWave)
            {
                if (!bot || !bot.Motor.Alive || bot.Respawns!=0 || !waveTrials.TryGetValue(bot,out var trial)) continue;
                if (request.concurrentRain && !rainWaveActors.Contains(bot)) continue;
                if (request.waveAtSpawnHeight && !trial.ReducedPeak) continue;
                var actor=Array.Find(players,p=>p.id==trial.actorId);
                var motor=bot.Motor;
                bool stable=actor!=null && actor.deaths==0 && IsSurvivingBot(actor) && !actor.sinking &&
                    motor.Grounded && motor.Capsule.bounds.min.y>Services.World.WaterHeight(bot.transform.position) &&
                    (!motor.StandingBody || motor.StandingBody.GetPointVelocity(bot.transform.position).sqrMagnitude<=9);
                if (!stable) trial.stableSince=-1;
                else if (trial.stableSince<0) trial.stableSince=Time.time;
                if (stable && Time.time-waveEndTime>=5 && Time.time-trial.stableSince>=1)
                {
                    File.AppendAllText(Report,$"RECOVERED after wave actor={trial.actorId} elapsedSinceWave={Time.time-waveEndTime:F2} stableSeconds={Time.time-trial.stableSince:F2} health={actor.health:F3}\n");
                    return true;
                }
            }
            return false;
        }

        static void Next()
        {
            session.SurvivorBots.AutoFill=false;session.SurvivorBots.Clear();session.HandBots.Clear();
            if(interactionFloor){UnityEngine.Object.Destroy(interactionFloor);interactionFloor=null;}
            previousWorld=(Services.World as Component)?.gameObject;
            stage++;pendingStage=true;setupFrame=Time.frameCount+2;
        }
        static void SetupStage()
        {
            var mode=request.modes[stage];
            string map=mode==GameModeKind.CaptureFlag?"ctf":mode==GameModeKind.BlockControl?"territory":mode==GameModeKind.TeamTickets?"tickets":mode==GameModeKind.Infection?"infection":mode==GameModeKind.KingOfHill||mode==GameModeKind.MurderMystery?"koth":"survival";
            var prefab=Resources.Load<GameObject>("ModeMaps/Mode_"+map);if(!prefab)throw new Exception("Missing mode map "+map);
            var root=UnityEngine.Object.Instantiate(prefab);
            if(previousWorld){previousWorld.SetActive(false);UnityEngine.Object.Destroy(previousWorld);previousWorld=null;}foreach(var c in root.GetComponentsInChildren<MonoBehaviour>())if(c is IRebuildable builder){builder.Rebuild();break;}
            pendingRound=true;setupFrame=Time.frameCount+2;
        }
        static void StartStage()
        {
            var mode=request.modes[stage];
            var rules=ModeSimulation.Defaults(mode);rules.countdownSeconds=0;rules.roundSeconds=0;rules.automaticDisasters=false;rules.starterInfected=false;
            if(request.deathFrameProbe)
            {
                rules.island=IslandRule.Sink;rules.sinkGraceSeconds=5;rules.tickets=30;
                rules.healthEnabled=true;rules.deathEnabled=true;
                if(request.combatDeath)
                {
                    rules.punchEnabled=true;rules.punchDamage=100;rules.punchDistance=0;rules.friendlyFire=true;
                    rules.defaultDagger=false;
                }
            }
            rules.mystery.firstDisasterSeconds=3600;
            if(request.mysteryInteractions)rules.mystery.attackGraceSeconds=0;
            MatchSetup.FromLobby=true;MatchSetup.BotTarget=request.bots+1;MatchSetup.StartLocalSession=false;
            session.Modes.Configure(rules);session.SurvivorBots.AutoFill=false;session.SurvivorBots.Clear();
            if(request.fireReplayBlock!=0)UnityEngine.Random.InitState(20261203);
            for(int i=0;i<request.bots;i++)if(!session.SurvivorBots.SpawnOne())throw new Exception("Bot spawn failed");
            foreach(var bot in session.Bots().Bots){SocialBots.Attach(bot.gameObject);bot.diagnostics=true;}
            if(mode==GameModeKind.MurderMystery)
            {
                MysteryChoices.RequestedRole=request.mysteryInteractions?MysteryRole.Murderer:MysteryRole.Innocent;
                var preferences=(Dictionary<string,MysteryRole>)typeof(MatchModeRuntime).GetField("rolePreferences",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);
                preferences.Clear();
                if(request.mysteryInteractions)
                {
                    foreach(var bot in session.Bots().Bots)preferences[bot.GetComponent<ISocialBot>().NetworkId]=MysteryRole.Innocent;
                    preferences[session.Bots().Bots[stage%2==0?2:1].GetComponent<ISocialBot>().NetworkId]=MysteryRole.Sheriff;
                }
                else {preferences[session.Bots().Bots[0].GetComponent<ISocialBot>().NetworkId]=MysteryRole.Murderer;preferences[session.Bots().Bots[1].GetComponent<ISocialBot>().NetworkId]=MysteryRole.Sheriff;}
            }
            session.Modes.StartRound();session.Survivor().InputSuspended=true;
            if(mode==GameModeKind.Infection)
            {
                var sim=(ModeSimulation)typeof(MatchModeRuntime).GetField("simulation",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);
                sim.Tick(.001f);
                typeof(ModeSimulation).GetMethod("MakeInfected",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(sim,new object[]{sim.Find(session.Bots().Bots[0].GetComponent<IModeActor>().ActorId)});
            }
            if(request.mysteryInteractions&&mode==GameModeKind.MurderMystery)pendingInteractionAt=Time.time+2;
            if(request.ascentFixture)
            {
                for(int i=0;i<session.Bots().Bots.Count;i++)
                {
                    var bot=session.Bots().Bots[i];var probe=new Vector3(i%2==0?2:-2,53,0);
                    if(Physics.Raycast(probe,Vector3.down,out var hit,3,CastleBotNavigation.Mask,QueryTriggerInteraction.Ignore))
                        bot.Motor.Place(hit.point+Vector3.up*.04f,Quaternion.LookRotation(Vector3.ProjectOnPlane(-probe,Vector3.up)));
                }
                File.AppendAllText(Report,"Initial ascent fixture places bots on the central tower at 52m; all subsequent climbing is ordinary motor execution.\n");
            }
            began=Time.time;nextSample=began;owned=captures=botKills=damage=0;maxHill=0;initialInfected=mode==GameModeKind.Infection?1:0;peakInfected=initialInfected;
            damaged.Clear();actionNames.Clear();
            if(request.liveFire)
            {
                fireActor=null;fireSource=null;fireIndex=-1;fireCommand=fireEscaped=fireRecovered=firePushed=false;
                fireClearSince=-1;lastFireDamageAt=-1;nextFireSample=0;fireExitProbe=0;
                fireExposureBand=-1;lastFireRouteDiagnostic=null;fireRaisedProbeCount=fireFootholdWitnesses=0;
                nextFireRaisedProbe=nextFireFootholdWitness=0;
                fireStillSince=-1;worstFireLoss=0;
                if(!session.Modes.Rules.deathEnabled)throw new InvalidOperationException("Fire trial requires ordinary death rules.");
                fireWitness=null;fireWitnessSupport=null;fireWitnessBody=null;fireWitnessUnconfirmedSince=-1;
                if(request.fireRecoveryWitness)PlaceFireRecoveryWitness();
            }
            if(request.liveWave)
            {
                waveLaunched=waveObserved=waveEnded=false;rainWaveActors.Clear();overlapRain=null;nextRainObservation=0;rainActive=false;
                nextWaveSupportSample=0;
                waveTrials.Clear();waveCohort.Clear();escapedWave.Clear();
                waveExposed.Clear();wavePushed.Clear();peakWaveSurface=float.NegativeInfinity;
                if(!session.Modes.Rules.deathEnabled)throw new InvalidOperationException("Survival wave requires normal death rules.");
            }
            File.AppendAllText(Report,"BEGIN "+mode+" bots="+request.bots+"\n");
        }

        static CastleBotBrain fireActor,fireWitness;
        static Collider fireWitnessSupport;
        static Rigidbody fireWitnessBody;
        static Vector3 fireWitnessFeet;
        static float fireWitnessUnconfirmedSince;

        static void PlaceFireRecoveryWitness()
        {
            var world=Services.World;
            var witness=session.Bots().Bots[session.Bots().Bots.Count-1];
            var area=world.PlayableBounds;
            var feet=new Vector3(area.max.x+15,area.min.y+2,area.center.z);
            // The Survival foundation is below the waterline. Give the stationary control a
            // real non-fuel platform beyond the board, where it cannot change escape routes.
            var platform=new GameObject("Fire recovery witness footing");
            platform.layer=Layers.Surface;
            platform.transform.position=feet-Vector3.up*.2f;
            // Survival treats static ground without a supporting body as sinking sand.
            var body=platform.AddComponent<Rigidbody>();
            body.isKinematic=true;
            var footing=platform.AddComponent<BoxCollider>();
            footing.size=new Vector3(2,.4f,2);
            Physics.SyncTransforms();
            if(world.Blocks.Contains(body) ||
                world.Blocks.Any(block=>block && Vector3.ProjectOnPlane(block.position-feet,Vector3.up).sqrMagnitude<144) ||
                !CastleBotNavigation.Ground(feet+Vector3.up*.5f,1,out var ground) || ground.collider!=footing ||
                feet.y<world.WaterHeight(feet)+.5f || !CastleBotNavigation.Room(witness.Motor,feet+Vector3.up*.04f))
                throw new InvalidOperationException("The second participant's footing is not dry, clear and separate from the block layout.");

            fireWitness=witness;
            fireWitnessFeet=ground.point;
            fireWitnessSupport=footing;
            fireWitnessBody=body;
            witness.Motor.Place(ground.point+Vector3.up*.04f,Quaternion.identity);
            witness.Motor.InputSuspended=true;
            File.AppendAllText(Report,$"FIRE recovery witness actor={witness.GetComponent<IModeActor>().ActorId} support={footing.name} feet={ground.point:F3} minimumBlockClearance=12m.\n");
        }

        static void VerifyFireRecoveryWitness()
        {
            if(!request.fireRecoveryWitness)return;
            if(!fireWitness)throw new InvalidOperationException("The fire recovery witness disappeared.");
            var motor=fireWitness.Motor;
            var feet=fireWitness.transform.position;
            var frame=session.Modes.Frame;
            var row=frame.players.FirstOrDefault(p=>p.id==motor.ActorId);
            bool eligible=row!=null && row.alive && !row.dying && !row.sinking && row.role!="spectator" && row.role!="infected";
            float drift=Vector3.Distance(feet,fireWitnessFeet);
            float risk=BotHazardRisk.Cost(feet);
            bool physicalSupport=CastleBotNavigation.Ground(feet+Vector3.up*.15f,.45f,out var floor) &&
                floor.collider==fireWitnessSupport && floor.rigidbody==fireWitnessBody;
            bool grounded=motor.Grounded && motor.StandingSurface==fireWitnessSupport && motor.StandingBody==fireWitnessBody;
            if(grounded)fireWitnessUnconfirmedSince=-1;
            else if(fireWitnessUnconfirmedSince<0)fireWitnessUnconfirmedSince=Time.time;
            bool support=physicalSupport && (grounded || Time.time-fireWitnessUnconfirmedSince<.35f);
            if(!motor.Alive || motor.Health<motor.MaxHealth-.01f || !eligible || drift>.5f || risk>=1 || !support)
                throw new InvalidOperationException($"Fire witness t={Time.time-began:F3} position={feet:F3} drift={drift:F3} health={motor.Health:F3}/{motor.MaxHealth:F3} motorAlive={motor.Alive} phase={frame.phase} role={row?.role} modeAlive={row?.alive} dying={row?.dying} sinking={row?.sinking} grounded={motor.Grounded} supportingBody={motor.StandingBody?.name} standingOn={motor.StandingSurface?.name} raySupport={floor.collider?.name} risk={risk:F3}.");
        }
        static FireHazard fireSource;
        static int fireIndex;
        static Vector3 fireStart,firePinnedFeet;
        static int fireExposureBand;
        static string lastFireRouteDiagnostic;
        static bool fireCommand,fireEscaped,fireRecovered,firePushed;
        static float fireClearSince,lastFireDamageAt,nextFireSample;
        static int fireExitProbe,fireRaisedProbeCount;
        static float nextFireRaisedProbe;
        static int fireFootholdWitnesses;
        static float nextFireFootholdWitness;
        static Vector3 fireStillPosition;
        static float fireStillSince,fireStillPeak,worstFireLoss;

        // One geometric observation per 0.1s sample, only while a stalled original actor is taking damage.
        static void InspectFireExit(int probe,Vector3 feet)
        {
            var motor=fireActor.Motor;
            float radius=probe<8 ? .85f : 1.7f;
            var bearing=Quaternion.Euler(0,(probe%8)*45,0)*Vector3.forward;
            var scan=feet+bearing*radius;
            var verdict="no standing surface";
            if(CastleBotNavigation.Ground(scan+Vector3.up*.7f,1.4f,out var ground) &&
                ground.point.y>Services.World.WaterHeight(ground.point) &&
                CastleBotNavigation.Landing(motor,ground.point,out _))
            {
                float departure=BotHazardRisk.Cost(feet), arrival=BotHazardRisk.Cost(ground.point);
                bool corridor=BotHazardRisk.EscapeCorridorSafe(feet,ground.point);
                bool linked=CastleBotNavigation.TryLink(motor,feet,ground.point,out var route,out _);
                verdict=$"point={ground.point:F2} departure={departure:F3} arrival={arrival:F3} corridor={corridor} linked={linked} route={route}";
                if(linked && corridor)
                {
                    // Inspect exactly the refuges that the running planner retained this tick.
                    int inspected=0;
                    for(int i=0;fireActor.TryGetDiagnosticRefuge(i,out var refuge);i++)
                    {
                        inspected++;
                        if(!refuge.surface || !CastleBotNavigation.Landing(motor,refuge.Point,out _) ||
                            BotHazardRisk.Cost(refuge.Point)>=departure-.15f ||
                            !BotHazardRisk.EscapeCorridorSafe(ground.point,refuge.Point) ||
                            !CastleBotNavigation.TryLink(motor,ground.point,refuge.Point,out var next,out _))continue;
                        verdict+=$" secondLeg={next} to={refuge.Point:F2} finalRisk={BotHazardRisk.Cost(refuge.Point):F3}";
                        break;
                    }
                    verdict+=" refugesChecked="+inspected;
                }
            }
            File.AppendAllText(Report,$"FIRE EXIT PROBE elapsed={Time.time-began:F2} actor={fireActor.GetComponent<IModeActor>().ActorId} feet={feet:F2} bearing={probe%8*45} radius={radius:F2} {verdict}\n");
        }

        static void OnFirePush(GameObject who,Vector3 force)
        {
            if(fireActor && who==fireActor.gameObject && force.sqrMagnitude>0 && !fireEscaped)firePushed=true;
        }

        static void SampleFireRoute()
        {
            var point=fireActor.transform.position;
            float exposure=BotHazardRisk.Cost(point);
            int band=exposure>=1 ? 1 : 0;
            string route=fireActor.LastRouteChange;
            bool newRefuge=route!=lastFireRouteDiagnostic && route!=null && route.StartsWith("Fire refuge",StringComparison.Ordinal);
            if(newRefuge || (fireActor.Motor.Grounded && band!=fireExposureBand))
            {
                fireExposureBand=band;
                if(newRefuge)lastFireRouteDiagnostic=route;
                File.AppendAllText(Report,$"FIRE exposure t={Time.time-began:F3} feet={point:F3} risk={exposure:F3} hp={fireActor.Motor.Health:F2} grounded={fireActor.Motor.Grounded} \n"+
                    (newRefuge ? route+"\n" : ""));
            }
        }

        static void InspectLowFireAscent(Vector3 feet)
        {
            var trapped=new Vector3(-14.513f,2.006f,3.897f);
            var neighboringPocket=new Vector3(-14.402f,2.007f,6.154f);
            if(request.fireReplayBlock!=93 || (feet-trapped).sqrMagnitude>9 ||
                Mathf.Abs(feet.y-trapped.y)>.4f || fireRaisedProbeCount>=24 || Time.time<nextFireRaisedProbe)return;
            nextFireRaisedProbe=Time.time+.35f;
            int probe=fireRaisedProbeCount++;

            var motor=fireActor.Motor;
            var middle=new Vector3(-13.823f,4.001f,4.293f);
            var exit=new Vector3(-14.339f,5.997f,3.740f);
            bool fixedRoute=(feet-trapped).sqrMagnitude<=.36f && probe%2==0;
            bool neighboringRoute=(feet-neighboringPocket).sqrMagnitude<=.36f && probe%2==0;
            if (neighboringRoute)
            {
                middle=new Vector3(-13.740f,4.001f,5.660f);
                exit=middle; // The late grounded tread was itself clear in the neighboring pocket.
            }
            if (!fixedRoute && !neighboringRoute)
            {
                int localProbe=probe/2;
                var bearing=Quaternion.Euler(0,localProbe*45,0)*Vector3.forward;
                float distance=localProbe<8 ? .85f : 1.7f;
                if (CastleBotNavigation.Ground(feet+bearing*distance+Vector3.up*3.1f,2.25f,out var rise))
                {
                    middle=rise.point;
                    exit=fireActor.TryGetDiagnosticRefuge(probe%4,out var refuge) && refuge.surface ? refuge.Point : middle;
                }
                else
                {
                    File.AppendAllText(Report,$"FIRE LOCAL WITNESS t={Time.time-began:F3} feet={feet:F3} bearing={localProbe%8*45} radius={distance:F2} noRaisedSupport planner={fireActor.FireAscentDiagnostic}\n");
                    return;
                }
            }
            bool middleRoom=CastleBotNavigation.Landing(motor,middle,out var middleHit);
            bool exitRoom=CastleBotNavigation.Landing(motor,exit,out var exitHit);
            CastleBotRoute first=default,second=default;
            bool firstLink=middleRoom && CastleBotNavigation.TryLink(motor,feet,middleHit.point,out first,out _);
            bool secondLink=middleRoom && exitRoom && CastleBotNavigation.TryLink(motor,middleHit.point,exitHit.point,out second,out _);
            bool firstSafe=firstLink && BotHazardRisk.EscapeCorridorSafe(feet,middleHit.point);
            bool secondSafe=secondLink && BotHazardRisk.EscapeCorridorSafe(middleHit.point,exitHit.point);
            string middleContact=$"{middleHit.collider?.name}/{middleRoom}/{firstLink}/{first}/{firstSafe}";
            string exitContact=$"{exitHit.collider?.name}/{exitRoom}/{secondLink}/{second}/{secondSafe}";
            File.AppendAllText(Report,FormattableString.Invariant(
                $"FIRE RAISED WITNESS t={Time.time-began:F3} feet={feet:F3} hp={motor.Health:F2} anchor={(fixedRoute||neighboringRoute?"recorded":"live")} middle={middle:F3} {middleContact} exit={exit:F3} {exitContact} risk={BotHazardRisk.Cost(feet):F3}->{BotHazardRisk.Cost(middle):F3}->{BotHazardRisk.Cost(exit):F3} planner(probes,support,clearance,link,exit,budgetWaits)={fireActor.FireAscentDiagnostic}\n"));
        }

        static void InspectLateFireFoothold(Vector3 feet)
        {
            var pocket=new Vector3(-14.354f,2.005f,7.681f);
            if(request.fireReplayBlock!=93 || (feet-pocket).sqrMagnitude>.81f ||
                fireFootholdWitnesses>=8 || Time.time<nextFireFootholdWitness)return;
            nextFireFootholdWitness=Time.time+.55f;
            var middle=fireFootholdWitnesses++%2==0
                ? new Vector3(-14.35f,2.00f,6.83f) : new Vector3(-14.402f,2.007f,6.154f);
            var exit=new Vector3(-13.740f,4.001f,5.660f);
            var motor=fireActor.Motor;
            CastleBotRoute first=default,second=default;
            bool landing=CastleBotNavigation.Landing(motor,middle,out var floor);
            bool refuge=CastleBotNavigation.Landing(motor,exit,out var top);
            bool walk=landing && CastleBotNavigation.TryLink(motor,feet,floor.point,out first,out _) &&
                BotHazardRisk.EscapeCorridorSafe(feet,floor.point);
            bool onward=walk && refuge && CastleBotNavigation.TryLink(motor,floor.point,top.point,out second,out _) &&
                BotHazardRisk.EscapeCorridorSafe(floor.point,top.point);
            File.AppendAllText(Report,FormattableString.Invariant(
                $"FIRE FOOTHOLD WITNESS t={Time.time-began:F3} feet={feet:F3} middle={middle:F3} exit={exit:F3} standing={landing}/{refuge} links={walk}/{onward} routes={first}/{second} risk={BotHazardRisk.Cost(feet):F3}->{BotHazardRisk.Cost(middle):F3}->{BotHazardRisk.Cost(exit):F3}\n"));
        }

        static void ObserveFire()
        {
            if(Time.time-began<3 || Time.time<nextFireSample)return;
            nextFireSample=Time.time+.1f;
            VerifyFireRecoveryWitness();
            if(fireIndex<0)
            {
                var blocks=Services.World.Blocks;
                int pinned=request.fireReplayBlock;
                if(pinned!=0 && !fireActor)
                {
                    // These are the two occupied feet positions recorded at ordinary ignition.
                    var expected=pinned==92?new Vector3(-15.73f,37.97f,3.81f):new Vector3(-15.72f,37.98f,6.04f);
                    fireActor=session.Bots().Bots[0];
                    if(pinned>=blocks.Count || !blocks[pinned] || !CastleBotNavigation.Ground(expected+Vector3.up*.35f,.7f,out var floor) ||
                        (Climbables.TryGet(floor.collider,out var support)?support.Body:floor.rigidbody)!=blocks[pinned] || !CastleBotNavigation.Room(fireActor.Motor,floor.point+Vector3.up*.04f))
                        throw new InvalidOperationException("The historical fire support or capsule clearance changed at "+expected);
                    firePinnedFeet=floor.point;
                    fireActor.Motor.Place(firePinnedFeet+Vector3.up*.04f,Quaternion.identity);
                    fireActor.Motor.InputSuspended=true;
                    File.AppendAllText(Report,$"PINNED FIRE actor={fireActor.GetComponent<IModeActor>().ActorId} seed=20261203 block={pinned} placed={firePinnedFeet:F3}. Input waits for the motor to confirm the original support.\n");
                    return;
                }
                foreach(var bot in session.Bots().Bots)
                {
                    var body=bot.Motor.StandingBody;
                    if(pinned!=0 && (bot!=fireActor || body!=blocks[pinned]))continue;
                    if(!body || !bot.Motor.Alive || bot.Respawns!=0)continue;
                    for(int i=0;i<blocks.Count;i++)
                        if(blocks[i]==body){fireIndex=i;break;}
                    if(fireIndex<0)continue;
                    fireActor=bot;fireStart=bot.transform.position;
                    if(pinned!=0)
                    {
                        if(pinned==93)VerifyPinnedFireDropControls(fireActor.Motor,fireStart);
                        float drift=Vector3.ProjectOnPlane(fireStart-firePinnedFeet,Vector3.up).magnitude;
                        if(drift>.12f)throw new InvalidOperationException($"Pinned ignition drifted {drift:F3}m before the support resolved.");
                        bot.Motor.InputSuspended=false;
                    }
                    var prefab=DemoDisasters.Prefabs.First(p=>p && p.GetComponent<FireHazard>());
                    fireSource=UnityEngine.Object.Instantiate(prefab).GetComponent<FireHazard>();
                    // This is the normal ignition entry point used by the flying dragon on impact.
                    typeof(FireHazard).GetMethod("StartAt",BindingFlags.Instance|BindingFlags.NonPublic)
                        .Invoke(fireSource,new object[]{body});
                    File.AppendAllText(Report,$"FIRE ignited support {fireIndex} actor={bot.GetComponent<IModeActor>().ActorId} start={fireStart:F2}\n");
                    break;
                }
                if(fireIndex<0 && Time.time-began>15)throw new InvalidOperationException("No surviving grounded bot on an indexed block.");
                return;
            }
            if(!fireActor || !fireActor.Motor.Alive || fireActor.Respawns!=0)
                throw new InvalidOperationException("Original actor died during the spreading fire.");
            if(request.fireReplayBlock!=0)SampleFireRoute();
            if(fireEscaped)
            {
                var position=fireActor.transform.position;
                float health=fireActor.Motor.Health / Mathf.Max(1,fireActor.Motor.MaxHealth);
                if(!fireSource || !fireSource.Active || fireActor.CurrentAction!=BotActionKind.Evade)
                    fireStillSince=-1;
                else if(fireStillSince<0 || (position-fireStillPosition).sqrMagnitude>.25f)
                {
                    fireStillSince=Time.time;fireStillPosition=position;fireStillPeak=health;
                }
                else
                {
                    fireStillPeak=Mathf.Max(fireStillPeak,health);
                    if(fireActor.Motor.Grounded && Time.time-fireStillSince>=1)InspectLowFireAscent(position);
                    if(fireActor.Motor.Grounded && Time.time-fireStillSince>=1 && fireStillPeak-health>=.07f)
                        InspectLateFireFoothold(position);
                    if(Time.time-fireStillSince>=5)
                    {
                        worstFireLoss=Mathf.Max(worstFireLoss,fireStillPeak-health);
                        if(fireStillPeak-health>=.15f && fireExitProbe<16 && fireActor.Motor.Grounded)
                            InspectFireExit(fireExitProbe++,position);
                    }
                }
                // A safe landing can ignite after the first escape. Observe continuing damage and footing.
                bool safe=BotHazardRisk.Cost(fireActor.transform.position)<1;
                if(!safe)fireClearSince=-1;
                else if(fireClearSince<0)fireClearSince=Time.time;
                fireRecovered=safe && fireActor.Motor.Grounded && Time.time-Mathf.Max(fireClearSince,lastFireDamageAt)>=5;
                return;
            }
            var frame=fireSource ? fireSource.Capture() : null;
            if(frame?.blocks==null || Array.IndexOf(frame.blocks,fireIndex)<0)
                throw new InvalidOperationException("Original support stopped burning before witnessed escape.");
            var feet=fireActor.transform.position;
            if(fireActor.CurrentAction==BotActionKind.Evade && fireActor.DesiredSpeed>.1f && BotHazardRisk.Cost(feet)>=1)
                fireCommand=true;
            bool clear=fireCommand && !firePushed && fireActor.Motor.Alive && fireActor.Respawns==0 &&
                fireActor.Motor.Grounded && fireActor.Motor.StandingBody!=Services.World.Blocks[fireIndex] &&
                (feet-fireStart).sqrMagnitude>1 && BotHazardRisk.Cost(feet)<1;
            if(!clear){fireClearSince=-1;return;}
            if(fireClearSince<0)fireClearSince=Time.time;
            if(Time.time-fireClearSince<1)return;
            fireEscaped=true;fireClearSince=Time.time;
            File.AppendAllText(Report,$"FIRE escaped under motor control; start={fireStart:F2} grounded={feet:F2} elapsed={Time.time-began:F2} original block still burning.\n");
        }

        static void VerifyPinnedFireDropControls(CastleSurvivor motor,Vector3 feet)
        {
            var incumbent=feet+new Vector3(0,-10,1.5f);
            var higher=feet+new Vector3(0,-6,1.5f);
            if(!CastleBotBrain.PreferFireDrop(feet,incumbent,3,0,higher,3,0) ||
                CastleBotBrain.PreferFireDrop(feet,incumbent,3,0,higher,3,1) ||
                CastleBotBrain.PreferFireDrop(feet,incumbent,3,0,higher,.6f,0))
                throw new InvalidOperationException("Fire drop preference must retain a cooler or faster incumbent.");

            bool benignWalk=false;
            for(int direction=0;direction<4&&!benignWalk;direction++)
            {
                var step=Quaternion.Euler(0,direction*90,0)*Vector3.forward*.35f;
                benignWalk=CastleBotNavigation.Ground(feet+step+Vector3.up*.25f,.55f,out var ground) &&
                    Mathf.Abs(ground.point.y-feet.y)<.18f &&
                    CastleBotNavigation.Walkable(motor,feet,ground.point);
            }
            bool unreachable=CastleBotNavigation.Landing(motor,feet+Vector3.up*30,out _);
            if(!benignWalk || unreachable)
                throw new InvalidOperationException($"Pinned fire geometry controls: ordinary walk={benignWalk}, unsupported high route={unreachable}.");
            File.AppendAllText(Report,"FIRE DROP CONTROLS shallower equal-risk estimate wins; hotter or slower alternative rejected; ordinary floor walk remains valid; unsupported alternative has no landing.\n");
        }

        static bool waveLaunched,waveObserved,waveEnded;
        static float waveEndTime;
        static AcidRainHazard overlapRain;
        static float nextRainObservation;
        static bool rainActive;
        static readonly HashSet<CastleBotBrain> rainWaveActors=new();
        sealed class WaveTrial
        {
            public string actorId;
            public Vector3 origin;
            public Bounds originalBody;
            public float originalPeak,actualPeak;
            public bool witnessedBeforePush;
            public float stableSince=-1;
            public bool ReducedPeak => witnessedBeforePush && originalPeak-actualPeak>=.25f;
        }
        sealed class WaveMember
        {
            public Bounds launchBody;
            public float stationaryPeak,actualPeak,beforePushPeak;
            public bool commanded;
            public bool LeftDryGround => commanded && stationaryPeak<=.01f && beforePushPeak>=.25f;
        }
        static readonly Dictionary<CastleBotBrain,WaveMember> waveCohort=new();
        static readonly Dictionary<CastleBotBrain,WaveTrial> waveTrials=new();
        static readonly HashSet<CastleBotBrain> escapedWave=new();
        static readonly HashSet<CastleBotBrain> waveExposed=new(),wavePushed=new();
        static float peakWaveSurface;
        static float Submersion(Bounds body)
        {
            float depth=0;
            foreach(var source in Tracked.Waves)
            {
                var wave=source.Wave;
                if(!wave.active)continue;
                float surface=DeadlyJenga.World.Hazards.TsunamiHazard.SurfaceHeight(wave,body.center);
                depth=Mathf.Max(depth,Mathf.Clamp01((surface-body.min.y)/Mathf.Max(.1f,body.size.y)));
            }
            return depth;
        }
        static string WaveMotionCsv(CastleBotBrain bot,MatchPlayerFrame player)
        {
            if(!request.liveWave)return ",,,,,,,,,,";
            var motor=bot.Motor;
            var body=motor.StandingBody;
            var support=body?body.GetPointVelocity(bot.transform.position):Vector3.zero;
            var motion=motor.HazardVelocity;
            return ","+string.Join(",",motor.Grounded,player?.standingBlock??-1,F(support.x),F(support.y),F(support.z),
                F(motion.x),F(motion.y),F(motion.z),F(Submersion(motor.Capsule.bounds)),wavePushed.Contains(bot));
        }
        static string WaveSupportTrace => NpcFixtureEvidence.Output(Key+"Evidence","NpcWaveSupportContacts.csv");
        static float nextWaveSupportSample;
        static readonly RaycastHit[] waveContactHits=new RaycastHit[12];
        static void ObserveWaveSupports()
        {
            if(!request.waveSupportTrace || Time.time<nextWaveSupportSample)return;
            nextWaveSupportSample=Time.time+.25f;
            var source=Tracked.Waves.FirstOrDefault(candidate=>candidate.Wave.active && candidate is IWaveSupportForecast);
            if(!(source is IWaveSupportForecast forecast))return;
            var wave=source.Wave;
            using var writer=File.AppendText(WaveSupportTrace);
            foreach(var bot in session.Bots().Bots)
            {
                var body=bot.Motor.StandingBody;
                if(!body || !body.TryGetComponent<Collider>(out var collider))continue;
                var bounds=collider.bounds;
                var bottom=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                float center=Mathf.Max(0,TsunamiHazard.SurfaceHeight(wave,bottom)-bottom.y);
                float depth=forecast.SupportContactDepth(collider,wave,0);
                float horizon=forecast.SupportContactDepth(collider,wave,8);
                var under=FindWetSupportBelow(body,bounds,wave,forecast,out float underDepth);
                var bearing=forecast as IWaveBearingSupportForecast;
                writer.WriteLine(string.Join(",",F(Time.time-began),bot.GetComponent<IModeActor>().ActorId,bot.CurrentAction,
                    BlockOrdinal(body),F(center),F(depth),F(horizon),F(body.GetPointVelocity(bot.transform.position).magnitude),
                    BlockOrdinal(under),F(underDepth),F(under?under.linearVelocity.magnitude:0),F(Submersion(bot.Motor.Capsule.bounds)),
                    F(bearing?.BearingContactDepth(collider,wave,0)??0),F(bearing?.BearingContactDepth(collider,wave,8)??0)));
            }
        }

        static int BlockOrdinal(Rigidbody body)
        {
            if(body)
            {
                var blocks=Services.World.Blocks;
                for(int i=0;i<blocks.Count;i++)if(blocks[i]==body)return i;
            }
            return -1;
        }

        static Rigidbody FindWetSupportBelow(Rigidbody body,Bounds bounds,WaveFrame wave,IWaveSupportForecast forecast,out float depth)
        {
            depth=0;
            Rigidbody strongest=null;
            for(int i=0;i<4;i++)
            {
                var point=new Vector3(bounds.center.x+(i<2?-.65f:.65f)*bounds.extents.x,bounds.min.y+.08f,
                    bounds.center.z+(i%2==0?-.65f:.65f)*bounds.extents.z);
                int count=Physics.RaycastNonAlloc(point,Vector3.down,waveContactHits,.45f,1<<Layers.Block,QueryTriggerInteraction.Ignore);
                Collider nearest=null;
                float distance=float.PositiveInfinity;
                for(int j=0;j<count;j++)
                {
                    var hit=waveContactHits[j];
                    if(!hit.rigidbody || hit.rigidbody==body || hit.normal.y<.6f || hit.distance>=distance)continue;
                    nearest=hit.collider;
                    distance=hit.distance;
                }
                if(!nearest)continue;
                float wet=forecast.SupportContactDepth(nearest,wave,0);
                if(!strongest || wet>depth){depth=wet;strongest=nearest.attachedRigidbody;}
            }
            return strongest;
        }
        static void OnWavePush(GameObject who,Vector3 force)
        {
            if(waveLaunched && !waveEnded && force.sqrMagnitude>0 && who && who.TryGetComponent<CastleBotBrain>(out var bot))
                wavePushed.Add(bot);
        }
        static string LaunchWave(IDemoControls demo,int index)
        {
            if(!request.waveAtSpawnHeight)return demo.LaunchDisaster(index);
            var parameters=demo.DisasterParameters(index);
            int height=0;
            while(height<parameters.Count && parameters[height].id!="height")height++;
            if(height==parameters.Count)throw new InvalidOperationException("Tsunami height setting unavailable.");
            float original=demo.DisasterValues(index)[height];
            var world=Services.World;
            float high=session.Bots().Bots.Max(bot=>bot.transform.position.y);
            float requested=parameters[height].Clamp(high-world.WaterHeight(world.Center)+5);
            var randomState=UnityEngine.Random.state;
            try
            {
                if(request.waveSeed!=0)UnityEngine.Random.InitState(request.waveSeed);
                demo.SetDisasterValue(index,height,requested);
                File.AppendAllText(Report,$"CHALLENGE normal spawn high Y={high:F2}, chosen wave height={requested:F2}, original setting={original:F2}.\n");
                return demo.LaunchDisaster(index);
            }
            finally
            {
                if(request.waveSeed!=0)UnityEngine.Random.state=randomState;
                demo.SetDisasterValue(index,height,original);
            }
        }
        static void LaunchConcurrentRain(IDemoControls demo)
        {
            int index=Array.FindIndex(DemoDisasters.Prefabs,p=>p && p.GetComponent<AcidRainHazard>());
            if(index<0 || index>=demo.DisasterCount)throw new InvalidOperationException("Missing acid rain prefab.");
            var parameters=demo.DisasterParameters(index);
            int duration=0;
            while(duration<parameters.Count && parameters[duration].id!="duration")duration++;
            if(duration==parameters.Count)throw new InvalidOperationException("Missing acid rain duration.");
            float original=demo.DisasterValues(index)[duration];
            try
            {
                demo.SetDisasterValue(index,duration,parameters[duration].Clamp(60));
                File.AppendAllText(Report,"CONCURRENT ACID RAIN "+demo.LaunchDisaster(index)+"\n");
            }
            finally {demo.SetDisasterValue(index,duration,original);}
        }
        static void ObserveWave()
        {
            if(!waveLaunched)
            {
                if(Time.time-began<3)return;
                var demo=session.Demo;
                int index=0;
                while(index<demo.DisasterCount && !string.Equals(demo.DisasterLabel(index),"Tsunami",StringComparison.OrdinalIgnoreCase))index++;
                if(index==demo.DisasterCount)throw new InvalidOperationException("Live tsunami unavailable on Survival map.");
                waveLaunched=true;
                foreach(var bot in session.Bots().Bots)
                    if(bot && bot.Motor.Alive && bot.Respawns==0)
                        waveCohort.Add(bot,new WaveMember{launchBody=bot.Motor.Capsule.bounds});
                File.AppendAllText(Report,"LIVE WAVE "+LaunchWave(demo,index)+"; death enabled; ordinary spawns and motor input.\n");
                if(request.concurrentRain)LaunchConcurrentRain(demo);
            }
            if(request.concurrentRain && Time.time>=nextRainObservation)
            {
                nextRainObservation=Time.time+.25f;
                if(!overlapRain)overlapRain=UnityEngine.Object.FindFirstObjectByType<AcidRainHazard>();
                rainActive=overlapRain && overlapRain.Active && overlapRain.Capture()?.warning<=0;
            }
            bool active=false;
            foreach(var source in Tracked.Waves)
            {
                var wave=source.Wave;
                if(!wave.active)continue;
                if(!waveObserved)File.AppendAllText(Report,$"WAVE direction={wave.direction:F4} width={wave.width:F2} depth={wave.depth:F2} heading seed={request.waveSeed} (0 uses ordinary random heading).\n");
                active=true;
                peakWaveSurface=Mathf.Max(peakWaveSurface,wave.waterHeight+wave.height);
            }
            if(!active)
            {
                if(waveObserved&&!waveEnded)
                {
                    waveEnded=true;
                    waveEndTime=Time.time;
                    File.AppendAllText(Report,$"WAVE ENDED peak surface Y={peakWaveSurface:F2}, exposed actors={waveExposed.Count}, exposed actors commanding escape={waveTrials.Count}, actors pushed={wavePushed.Count}, actors reaching lower risk before a push={escapedWave.Count}\n");
                    foreach(var entry in waveCohort)
                    {
                        var member=entry.Value;
                        File.AppendAllText(Report,$"COHORT launch={member.launchBody.center:F2} stationary peak={member.stationaryPeak:F3} actual peak={member.actualPeak:F3} commanded={member.commanded} pre-push peak after command={member.beforePushPeak:F3} left dry ground={member.LeftDryGround}\n");
                    }
                    foreach(var trial in waveTrials.Values)
                        File.AppendAllText(Report,$"WATER actor={trial.actorId} stationary peak={trial.originalPeak:F3} actual peak={trial.actualPeak:F3} reduced before push={trial.witnessedBeforePush} reduced peak={trial.ReducedPeak}\n");
                }
                return;
            }
            waveObserved=true;
            ObserveWaveSupports();
            foreach(var entry in waveCohort)
            {
                var member=entry.Value;
                member.stationaryPeak=Mathf.Max(member.stationaryPeak,Submersion(member.launchBody));
                var bot=entry.Key;
                if(!bot || !bot.Motor.Alive || bot.Respawns!=0)continue;
                float actual=Submersion(bot.Motor.Capsule.bounds);
                member.actualPeak=Mathf.Max(member.actualPeak,actual);
                if(wavePushed.Contains(bot))continue;
                if(bot.CurrentAction==BotActionKind.Evade && bot.DesiredSpeed>.1f)member.commanded=true;
                if(member.commanded)member.beforePushPeak=Mathf.Max(member.beforePushPeak,actual);
            }
            foreach(var bot in session.Bots().Bots)
            {
                if(!bot || !bot.Motor.Alive || bot.Respawns!=0)continue;
                Vector3 feet=bot.transform.position;
                float risk=BotHazardRisk.Cost(feet);
                if(risk>=1 && waveExposed.Add(bot))
                    File.AppendAllText(Report,$"EXPOSED actor={bot.GetComponent<IModeActor>().ActorId} elapsed={Time.time-began:F2} feet={feet:F2} risk={risk:F2} grounded={bot.Motor.Grounded} action={bot.CurrentAction}\n");
                if(request.concurrentRain && rainActive && risk>=1 && !wavePushed.Contains(bot) &&
                    bot.CurrentAction==BotActionKind.Evade && bot.DesiredSpeed>.1f && rainWaveActors.Add(bot))
                    File.AppendAllText(Report,$"RAIN AND WAVE actor={bot.GetComponent<IModeActor>().ActorId} elapsed={Time.time-began:F2} sheltered={Services.World.IsSheltered(bot.Motor.ViewPose.position)} waveRisk={risk:F2}\n");
                if(!waveTrials.TryGetValue(bot,out var trial))
                {
                    if(risk<1 || !bot.Motor.Grounded || wavePushed.Contains(bot) || bot.CurrentAction!=BotActionKind.Evade || bot.DesiredSpeed<.1f)continue;
                    trial=new WaveTrial{actorId=bot.GetComponent<IModeActor>().ActorId,origin=feet,originalBody=bot.Motor.Capsule.bounds};
                    waveTrials.Add(bot,trial);
                }
                float stationary=Submersion(trial.originalBody),actual=Submersion(bot.Motor.Capsule.bounds);
                trial.originalPeak=Mathf.Max(trial.originalPeak,stationary);
                trial.actualPeak=Mathf.Max(trial.actualPeak,actual);
                var start=trial.origin;
                if(!bot.Motor.Grounded || wavePushed.Contains(bot) || (feet-start).sqrMagnitude<1)continue;
                if(stationary-actual>=.25f)trial.witnessedBeforePush=true;
                if(!escapedWave.Contains(bot) && BotHazardRisk.Cost(start)-risk>.15f)
                {
                    escapedWave.Add(bot);
                    File.AppendAllText(Report,$"ESCAPE actor={bot.GetComponent<IModeActor>().ActorId} elapsed={Time.time-began:F2} start={start:F2} feet={feet:F2} risk at stationary start={BotHazardRisk.Cost(start):F2} current risk={risk:F2}\n");
                }
            }
        }
        static ModeSimulation Simulation()=>(ModeSimulation)typeof(MatchModeRuntime).GetField("simulation",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);
        static MysterySimulation Mystery()=>(MysterySimulation)typeof(MatchModeRuntime).GetField("mystery",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes);
        static void SetupMysteryInteraction()
        {
            var sim=Simulation();sim.Tick(.001f);var mystery=Mystery();var bots=session.Bots().Bots;
            var floor=interactionFloor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Mystery interaction fixture floor";
            floor.transform.position=new Vector3(100,9,100);floor.transform.localScale=new Vector3(100,2,16);
            var support=floor.AddComponent<Rigidbody>();support.isKinematic=true;support.useGravity=false;
            Physics.SyncTransforms();
            bots[0].Motor.Place(new Vector3(95,10.05f,100),Quaternion.LookRotation(Vector3.right));
            bots[1].Motor.Place(new Vector3(100,10.05f,100),Quaternion.identity);
            bots[2].Motor.Place(new Vector3(104,10.05f,103),Quaternion.LookRotation(Vector3.left));
            bots[3].Motor.Place(new Vector3(104,10.05f,97),Quaternion.LookRotation(Vector3.left));
            session.Survivor().Place(new Vector3(140,10.05f,100),Quaternion.identity);
            interactionTarget=bots[1].GetComponent<IModeActor>().ActorId;
            if(stage%2==0)
            {
                string offender=bots[3].GetComponent<IModeActor>().ActorId;
                if(mystery.Lethal(offender,interactionTarget,false,null)!=MysteryHit.InnocentMistake)throw new Exception("Downed fixture could not be prepared");
                sim.Find(interactionTarget).frame.role="downed";sim.Kill(offender,null);
                bots[3].GetComponent<IDamageable>().Eliminate(null);
                if(!mystery.IsDowned(interactionTarget))throw new Exception("Missing initial downed victim");
                File.AppendAllText(Report,"FIXTURE revive: initial innocent mistake downs one bot. Helpers must approach and sustain a real revive command. No revival is injected.\n");
            }
            else {pendingMurderAt=Time.time+.6f;}
        }
        static void PrepareSheriffBody()
        {
                var sim=Simulation();var mystery=Mystery();var bots=session.Bots().Bots;
                string killer=session.Modes.LocalActorId;mystery.SetSpecial(killer,true);var p=sim.Find(interactionTarget).frame;initialBodyPosition=bots[1].transform.position;
                if(mystery.Lethal(killer,interactionTarget,true,new MysteryBodyFrame{id=interactionTarget,name=p.name,color=p.color,position=bots[1].transform.position,supportBlock=-1})!=MysteryHit.Murder)throw new Exception("Badge fixture could not be prepared");
                ((HashSet<string>)typeof(MatchModeRuntime).GetField("corpseDeaths",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Modes)).Add(interactionTarget);
                sim.Kill(interactionTarget,killer);bots[1].GetComponent<IDamageable>().Eliminate(session.Player.gameObject);
                File.AppendAllText(Report,"FIXTURE report-badge: initial murdered sheriff body. Innocent bots must approach, report and recover the badge through validated commands. No report or promotion is injected.\n");
                foreach(var b in mystery.Public().bodies)File.AppendAllText(Report,"Initial body "+b.id+" sheriff="+b.sheriff+" at="+b.position+" actorRole="+mystery.Role(interactionTarget)+"\n");
        }
        static bool InteractionOutcome()
        {
            var mystery=Mystery();if(mystery==null)return false;
            if(stage%2==0)return mystery.Alive(interactionTarget)&&!mystery.IsDowned(interactionTarget)&&Simulation().Find(interactionTarget)?.frame.role=="survivor";
            return mystery.Public().bodies.Any(b=>b.id==interactionTarget&&b.reported&&!b.lost&&Vector3.Distance(b.position,initialBodyPosition)<4)&&session.Bots().Bots.Any(b=>b.GetComponent<IModeActor>().ActorId!=interactionTarget&&mystery.Role(b.GetComponent<IModeActor>().ActorId)==MysteryRole.Sheriff);
        }
        static void OnLog(string message,string stack,LogType type)
        {
            if((type==LogType.Error||type==LogType.Exception||type==LogType.Assert)&&(message.StartsWith("Bot objective contract failed")||stack.Contains("Assets/_DeadlyJenga")||stack.Contains("Assets\\_DeadlyJenga")))
            {runtimeErrors++;File.AppendAllText(Report,"RUNTIME ERROR "+message+"\n");}
        }
        static void OnDamage(GameObject who,float amount)
        {
            if(!who || who.GetComponent<IModeActor>()?.IsBot!=true)return;
            damage++;damaged.Add(who.GetInstanceID());
            if(request.liveFire && fireActor && who==fireActor.gameObject && amount>0)
            {
                lastFireDamageAt=Time.time;
                fireRecovered=false;
            }
        }
        static void OnEliminated(GameObject who,GameObject source){if(who&&who.GetComponent<IModeActor>()?.IsBot==true&&source&&source.GetComponent<IModeActor>()?.IsBot==true)botKills++;}
        static string F(float value)=>value.ToString("F3",CultureInfo.InvariantCulture);
        static void Finish()
        {
            (deathFrames as IDisposable)?.Dispose();deathFrames=null;
            if(restoring)return;restoring=true;
            Application.logMessageReceived-=OnLog;GameEvents.Damaged-=OnDamage;GameEvents.Eliminated-=OnEliminated;
            GameEvents.Pushed-=OnWavePush;GameEvents.Pushed-=OnFirePush;
            Time.timeScale=SessionState.GetFloat(Key+"Scale",1);Time.captureFramerate=SessionState.GetInt(Key+"Capture",0);Application.targetFrameRate=SessionState.GetInt(Key+"Target",-1);
            failures+=runtimeErrors;
            SessionState.SetInt(Key + "Failures", failures);
            SessionState.SetBool(Key,false);SessionState.SetBool(Key+"Restore",true);try{File.AppendAllText(Report,"Finished failures="+failures+" runtimeErrors="+runtimeErrors+". Desktop only.\n");}
            finally{request=null;EditorApplication.ExitPlaymode();}
        }
        static void Restore()
        {
            SessionState.SetBool(Key+"Restore",false);restoring=false;
            var saved=JsonUtility.FromJson<Scenes>(SessionState.GetString(Key+"Scenes",""));
            var scenes=saved.scenes.Select(s=>new SceneSetup{path=s.path,isLoaded=s.loaded,isActive=s.active}).ToArray();
            bool same=false;
            try
            {
                same=RestoreBatchScenes(scenes,out var observed);
                File.AppendAllText(Report,(same?"PASS ":"FAIL ")+"Original scenes. Expected "+
                    DescribeScenes(scenes)+"; observed "+DescribeScenes(observed)+".\n");
            }
            catch(Exception error){File.AppendAllText(Report,"FAIL Restoring editor scenes: "+error+"\n");}
            SpectatorVideoCapture.ApplyChoices(JsonUtility.FromJson<SpectatorRecordingPlan>(SessionState.GetString(Key+"Choices","")));
            MatchSetup.FromLobby=SessionState.GetBool(Key+"Lobby",false);MatchSetup.StartLocalSession=SessionState.GetBool(Key+"Local",false);MysteryChoices.RequestedRole=(MysteryRole)SessionState.GetInt(Key+"Role",0);
            if (SessionState.GetBool(Key + "SingleModeBatch", false))
            {
                SessionState.EraseBool(Key + "SingleModeBatch");
                int code = same && SessionState.GetInt(Key + "Failures", 1) == 0 ? 0 : 1;
                File.Copy(Report,NpcFixtureEvidence.Output(Key+"Evidence","BotModeBehaviors.txt"),true);
                if(File.Exists(Csv))File.Copy(Csv,NpcFixtureEvidence.Output(Key+"Evidence","BotModeBehaviors.csv"),true);
                NpcFixtureEvidence.Announce(Key+"Evidence","end code="+code);
                if (string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", ""))) EditorApplication.Exit(code);
                else
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", code.ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        internal static bool EmptyBatch(SceneSetup[] scenes) => scenes.Length==0 ||
            scenes.Length==1 && string.IsNullOrEmpty(scenes[0].path);

        static string DescribeScenes(SceneSetup[] scenes) => "["+string.Join(", ",scenes.Select(s=>
            (string.IsNullOrEmpty(s.path)?"<untitled>":s.path)+" loaded="+s.isLoaded+" active="+s.isActive))+"]";

        internal static bool RestoreBatchScenes(SceneSetup[] original,out SceneSetup[] observed)
        {
            if(EmptyBatch(original))
            {
                // A cold worker can report no scene setup until its first scene opens.
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                observed=EditorSceneManager.GetSceneManagerSetup();
                var active=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                return EmptyBatch(observed) && string.IsNullOrEmpty(active.path) && active.rootCount==0;
            }
            EditorSceneManager.RestoreSceneManagerSetup(original);
            observed=EditorSceneManager.GetSceneManagerSetup();
            return observed.Length==original.Length && original.Zip(observed,(a,b)=>
                string.Equals(a.path,b.path,StringComparison.Ordinal) && a.isLoaded==b.isLoaded && a.isActive==b.isActive).All(match=>match);
        }
    }
}
