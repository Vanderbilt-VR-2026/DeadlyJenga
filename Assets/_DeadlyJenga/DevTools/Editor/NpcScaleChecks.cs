using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static partial class NpcScaleChecks
    {
        const string Pending = "NpcScaleChecks.Pending";
        const string Evidence = "NpcScaleChecks.Evidence";
        const string FinishKey = "NpcScaleChecks.ExitCode";
        const string WaveKey = "NpcScaleChecks.Tsunami";
        const string BearingKey = "NpcScaleChecks.TsunamiBearing";
        const string AllocationKey = "NpcScaleChecks.Allocation";
        const string FloorCheckKey = "NpcScaleChecks.WalledFloorCrowd";
        const string DetailCheckKey = "NpcScaleChecks.DetailCheck";
        static System.Collections.IEnumerator detailCheck;
        static NpcAllocationTrace allocationTrace;
        static int allocationStarted, allocationMarked;
        const string AvatarKey = "NpcScaleChecks.Avatar";
        const string PursuitKey = "NpcScaleChecks.Pursuit";
        static bool WaveRun, AvatarRun, PursuitRun, BearingRun;
        static readonly int[] WavePopulation = { 100 };
        static int[] Workloads => WaveRun || AvatarRun ? WavePopulation : Populations;
        const int Seed = 20261202;
        const int WarmupSeconds = 5;
        const int WarmupFrames = 12;
        const int SampleSeconds = 15;
        const int MinimumSampleFrames = 60;
        const int StageLimitSeconds = 70;
        const int WaveLimitSeconds = 105;
        const int RunLimitSeconds = 420;
        const int BearingMarkerIndex = 20;
        static readonly int[] Populations = { 0, 1, 10, 50, 100 };
        static readonly string[] AiMarkers =
        {
            "DJ.BotGeometry", "DJ.Bot.Nearby", "DJ.Bot.Neighbors", "DJ.Avatar.Pose",
            "DJ.BotThreat", "DeadlyJenga.Bots.Combat", "DJ.Survivor.Update", "DJ.Survivor.SyncTransforms", "DJ.Bot.Command",
            "DJ.Avatar.Feet", "DJ.Avatar.Fingers", "DJ.Avatar.Palette",
            "DJ.Bot.MovementCommand", "DJ.Bot.Steering", "DJ.Bot.WalkQueries", "DJ.Bot.LinkQueries", "DJ.Bot.GroundRecovery",
            "DJ.Survivor.ProbeGround", "DJ.Survivor.MoveCapsule", "DJ.Bot.WalkingCorridor", "DJ.Tsunami.BearingForecast",
            "DJ.Mode.BotDirectorTick", "DJ.Mode.DirectorCandidates", "DJ.Mode.DirectorQueries",
            "DJ.Mode.DirectorAuction", "DJ.Mode.DirectorPublish", "DJ.Mode.HostilesUncached",
            "DJ.Mode.PickupQuery", "DJ.Mode.PickupContext", "DJ.Bot.InitialPlan",
            "DJ.Bot.Plan.DirectDestination", "DJ.Bot.Plan.Departure", "DJ.Bot.Plan.SearchStart",
            "DJ.Bot.Plan.LocalFallback",
            "DJ.Mode.Query.Midfield", "DJ.Mode.Query.Regroup", "DJ.Mode.Query.CloseThreats", "DJ.Mode.Query.HazardRefuge", "DJ.Mode.Query.Hostiles", "DJ.Mode.Query.Other"
        };
        static readonly ProfilerRecorder[] AiRecorders = new ProfilerRecorder[AiMarkers.Length];
        static readonly List<ProfilerRecorderHandle> AvailableMarkers = new List<ProfilerRecorderHandle>(512);
        static readonly List<FrameSample> Samples = new List<FrameSample>(4096);
        static readonly int[] CollectionCounts = new int[GC.MaxGeneration + 1];
        static string Report => NpcFixtureEvidence.Output(Evidence, WaveRun ? "NpcTsunamiScale.txt" : PursuitRun ? "NpcPursuitScale.txt" : AvatarRun ? "NpcAvatarScale.txt" : "NpcScale.txt");
        static string Csv => NpcFixtureEvidence.Output(Evidence, WaveRun ? "NpcTsunamiFrames.csv" : PursuitRun ? "NpcPursuitFrames.csv" : AvatarRun ? "NpcAvatarFrames.csv" : "NpcScaleFrames.csv");
        static CastlePlaySession session;
        static ProfilerRecorder mainThread, physics, fixedScripts, allocated;
        static double started, lastAt, runStarted, warmupFinishedAt, preparationSeconds;
        static int stage, lastFrame, minimumPopulation, minimumAlive;
        static bool valid, waveRequested;
        static int waveFrames, warmupObserved, steadyObserved, steadySkipped;
        static int previousCaptureRate, previousTargetRate, previousVsync;
        static float previousTimeScale;
        static bool settingsCaptured;
        static float firstActiveWave;
        static float firstBearingFrame, nextBearingRegistration;
        static int bearingFrames;
        static string launchResult;
        static int launchFrame;


        struct FrameSample
        {
            public int Frame, Skipped, Alive, ActiveWave;
            public bool Steady;
            public double Age, Interval;
            public long MainThread, Physics, FixedScripts, Allocated;
            public long BotGeometry, BotNearby, BotNeighbors, AvatarPose, BotThreat, Combat;
            public long MotorUpdate, MotorSync, BotCommand, AvatarFeet, AvatarFingers, AvatarPalette;
            public long MovementCommand, Steering, WalkQueries, LinkQueries, GroundRecovery, ProbeGround, MoveCapsule, WalkingCorridor;
            public long WaveBearingForecast;
            public long DirectorTick, DirectorCandidates, DirectorQueries, DirectorAuction, DirectorPublish;
            public long HostilesUncached, PickupQuery, PickupContext, InitialPlan, DirectDestination;
            public long Departure, SearchStart, LocalFallback;
            public long QueryMidfield, QueryRegroup, QueryCloseThreats, QueryHazardRefuge, QueryHostiles, QueryOther;
        }

        static NpcScaleChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode) allocationTrace?.Stop();
                if (state == PlayModeStateChange.EnteredEditMode &&
                    (SessionState.GetInt(FinishKey, -1) >= 0 || SessionState.GetBool(Pending, false)))
                {
                    int code = SessionState.GetInt(FinishKey, 1);
                    if (SessionState.GetBool(Pending, false))
                    {
                        WaveRun = SessionState.GetBool(WaveKey, false);
                        AvatarRun = SessionState.GetBool(AvatarKey, false);
                        PursuitRun = SessionState.GetBool(PursuitKey, false);
                        File.AppendAllText(Report, "INCOMPLETE: Play Mode stopped before measurement finished.\n");
                        NpcFixtureEvidence.Announce(Evidence, "end code=1");
                    }
                    EditorApplication.update -= Tick;
                    SessionState.SetBool(Pending, false);
                    SessionState.EraseInt(FinishKey);
                    if (string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", ""))) EditorApplication.Exit(code);
                    else
                    {
                        Directory.CreateDirectory("Logs/Warm");
                        File.WriteAllText("Logs/Warm/exit.txt", code.ToString(CultureInfo.InvariantCulture));
                    }
                    return;
                }
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                WaveRun = SessionState.GetBool(WaveKey, false);
                BearingRun = SessionState.GetBool(BearingKey, false);
                allocationTrace = SessionState.GetBool(AllocationKey, false)
                    ? new NpcAllocationTrace("DJ.Scale.AllocationReference." + Guid.NewGuid().ToString("N"), "100-bot active wave") : null;
                allocationStarted = allocationMarked = -1;
                AvatarRun = SessionState.GetBool(AvatarKey, false);
                PursuitRun = SessionState.GetBool(PursuitKey, false);
                session = null;
                stage = -1;
                valid = true;
                settingsCaptured = false;
                runStarted = started = EditorApplication.timeSinceStartup;
                EditorApplication.update += Tick;
            };
        }

        public static void RunBatch() => Begin(false);
        public static void RunTsunamiBatch() => Begin(true);
        public static void RunTsunamiBearingBatch() => Begin(true, bearing: true);
        public static void RunTsunamiAllocationBatch() => Begin(true, bearing: true, traceAllocations: true);

        public static void RunAvatarBatch() => Begin(false, true);
        public static void RunAvatarDetailChangesBatch() => Begin(false, avatar: true, checkDetail: true);
        public static void RunPursuitBatch() => Begin(false, true, true);

        public static void RunWalledFloorCrowdBatch() => Begin(false, floorCrowd: true);

        static void Begin(bool tsunami, bool avatar = false, bool pursuit = false, bool bearing = false, bool traceAllocations = false, bool checkDetail = false, bool floorCrowd = false)
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use an idle batch editor.");
            WaveRun = tsunami;
            AvatarRun = avatar;
            PursuitRun = pursuit;
            BearingRun = bearing;
            SessionState.SetBool(AvatarKey, avatar);
            SessionState.SetBool(PursuitKey, pursuit);
            SessionState.SetBool(WaveKey, tsunami);
            SessionState.SetBool(BearingKey, bearing);
            SessionState.SetBool(AllocationKey, traceAllocations);
            SessionState.SetBool(DetailCheckKey, checkDetail);
            SessionState.SetBool(FloorCheckKey, floorCrowd);
            SessionState.EraseInt(FinishKey);
            NpcFixtureEvidence.Begin(Evidence, floorCrowd ? "NpcWalledFloorCrowd" : tsunami ? "NpcTsunamiScale" : pursuit ? "NpcPursuitScale" : avatar ? "NpcAvatarScale" : "NpcScale");
            File.WriteAllText(Report, $"Desktop Game.unity, {(floorCrowd ? "Walled Castle" : "Territory")}, normal survivor controllers, voice and hand bots off. Death disabled to hold the requested workload. Tsunami stress={tsunami}, require bearing work={bearing}, team pursuit={pursuit}. Started UTC {DateTime.UtcNow:O}.\n");
            File.WriteAllText(Csv, "population,frame,elapsedSeconds,skippedObservationFrames,alive,intervalMs,mainThreadNs,physicsNs,fixedScriptsNs,allocatedBytes,activeWave,phase,preparationSeconds,case,seed,scene,map,mode,botGeometryNs,botNearbyNs,botNeighborsNs,avatarPoseNs,botThreatNs,combatNs,motorUpdateNs,motorSyncNs,botCommandNs" +
                (AvatarRun ? ",avatarFeetNs,avatarFingersNs,avatarPaletteNs,movementCommandNs,steeringNs,walkQueriesNs,linkQueriesNs,groundRecoveryNs,probeGroundNs,moveCapsuleNs,walkingCorridorNs" : "") +
                (WaveRun ? ",waveBearingForecastNs" : "") +
                (PursuitRun ? ",directorTickNs,directorCandidatesNs,directorQueriesNs,directorAuctionNs,directorPublishNs,hostilesUncachedNs,pickupQueryNs,pickupContextNs,initialPlanNs,directDestinationNs,departureNs,searchStartNs,localFallbackNs,queryMidfieldNs,queryRegroupNs,queryCloseThreatsNs,queryHazardRefugeNs,queryHostilesNs,queryOtherNs" : "") + "\n");
            StartFairnessOutput();
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            try
            {
                double now = EditorApplication.timeSinceStartup;
                if (stage < 0)
                {
                    if (now - started < 8) return;
                    bool floorCrowd = SessionState.GetBool(FloorCheckKey, false);
                    if (floorCrowd || SessionState.GetBool(DetailCheckKey, false))
                    {
                        if (detailCheck == null)
                        {
                            Configure();
                            detailCheck = floorCrowd ? CheckFloorCrowd() : CheckDetailChanges();
                            lastFrame = -1;
                        }
                        if (lastFrame == Time.frameCount) return;
                        lastFrame = Time.frameCount;
                        if (!detailCheck.MoveNext()) Finish();
                        return;
                    }
                    Configure();
                    NextPopulation();
                    return;
                }

                int frame = Time.frameCount;
                if (frame == lastFrame) return;
                var bots = session.Bots().Bots;
                int alive = 0;
                for (int i = 0; i < bots.Count; i++)
                    if (bots[i] && bots[i].Motor && bots[i].Motor.Alive) alive++;
                minimumPopulation = Math.Min(minimumPopulation, bots.Count);
                minimumAlive = Math.Min(minimumAlive, alive);

                double age = now - started;
                int skipped = Math.Max(0, frame - lastFrame - 1);
                bool steady = !double.IsNaN(warmupFinishedAt);
                bool activeWave = false;
                if (WaveRun && steady)
                {
                    foreach (var source in Tracked.Waves)
                    {
                        var wave = source.Wave;
                        if (wave.active && wave.warningRemaining <= 0) { activeWave = true; break; }
                    }
                    if (activeWave && waveFrames++ == 0) firstActiveWave = Time.time;
                }
                if (BearingRun && activeWave && !AiRecorders[BearingMarkerIndex].Valid && Time.time >= nextBearingRegistration)
                {
                    RegisterAiRecorders();
                    nextBearingRegistration = Time.time + .5f;
                }
                long bearingTime = WaveRun ? Read(AiRecorders[BearingMarkerIndex]) : -1;
                if (activeWave && bearingTime > 0 && bearingFrames++ == 0) firstBearingFrame = Time.time;
                if (allocationTrace != null && ObserveWaveAllocation(frame, activeWave, bots.Count, alive)) return;
                Samples.Add(new FrameSample
                {
                    Frame = frame, Skipped = skipped, Alive = alive, Steady = steady,
                    ActiveWave = activeWave ? 1 : 0, Age = age, Interval = (now - lastAt) * 1000,
                    MainThread = Read(mainThread), Physics = Read(physics),
                    FixedScripts = Read(fixedScripts), Allocated = Read(allocated),
                    BotGeometry = Read(AiRecorders[0]), BotNearby = Read(AiRecorders[1]), BotNeighbors = Read(AiRecorders[2]),
                    AvatarPose = Read(AiRecorders[3]), BotThreat = Read(AiRecorders[4]), Combat = Read(AiRecorders[5]),
                    MotorUpdate = Read(AiRecorders[6]), MotorSync = Read(AiRecorders[7]), BotCommand = Read(AiRecorders[8]),
                    AvatarFeet = Read(AiRecorders[9]), AvatarFingers = Read(AiRecorders[10]), AvatarPalette = Read(AiRecorders[11]),
                    MovementCommand = Read(AiRecorders[12]), Steering = Read(AiRecorders[13]),
                    WalkQueries = Read(AiRecorders[14]), LinkQueries = Read(AiRecorders[15]), GroundRecovery = Read(AiRecorders[16]),
                    ProbeGround = Read(AiRecorders[17]), MoveCapsule = Read(AiRecorders[18]),
                    WalkingCorridor = Read(AiRecorders[19]), WaveBearingForecast = bearingTime,
                    DirectorTick = PursuitRun ? Read(AiRecorders[21]) : -1,
                    DirectorCandidates = PursuitRun ? Read(AiRecorders[22]) : -1,
                    DirectorQueries = PursuitRun ? Read(AiRecorders[23]) : -1,
                    DirectorAuction = PursuitRun ? Read(AiRecorders[24]) : -1,
                    DirectorPublish = PursuitRun ? Read(AiRecorders[25]) : -1,
                    HostilesUncached = PursuitRun ? Read(AiRecorders[26]) : -1,
                    PickupQuery = PursuitRun ? Read(AiRecorders[27]) : -1,
                    PickupContext = PursuitRun ? Read(AiRecorders[28]) : -1,
                    InitialPlan = PursuitRun ? Read(AiRecorders[29]) : -1,
                    DirectDestination = PursuitRun ? Read(AiRecorders[30]) : -1,
                    Departure = PursuitRun ? Read(AiRecorders[31]) : -1,
                    SearchStart = PursuitRun ? Read(AiRecorders[32]) : -1,
                    LocalFallback = PursuitRun ? Read(AiRecorders[33]) : -1,
                    QueryMidfield = PursuitRun ? Read(AiRecorders[34]) : -1,
                    QueryRegroup = PursuitRun ? Read(AiRecorders[35]) : -1,
                    QueryCloseThreats = PursuitRun ? Read(AiRecorders[36]) : -1,
                    QueryHazardRefuge = PursuitRun ? Read(AiRecorders[37]) : -1,
                    QueryHostiles = PursuitRun ? Read(AiRecorders[38]) : -1,
                    QueryOther = PursuitRun ? Read(AiRecorders[39]) : -1
                });
                if (steady)
                {
                    steadyObserved++;
                    steadySkipped += skipped;
                    SampleFairness(bots);
                    if (PursuitRun) SamplePursuit(bots);
                }
                else
                {
                    if (skipped == 0) warmupObserved++;
                    if (age >= WarmupSeconds && warmupObserved >= WarmupFrames)
                    {
                        warmupFinishedAt = now;
                        RegisterAiRecorders();
                        for (int i = 0; i < CollectionCounts.Length; i++) CollectionCounts[i] = GC.CollectionCount(i);
                        if (WaveRun && !waveRequested) LaunchWave();
                    }
                }
                lastAt = now;
                lastFrame = frame;
                bool enoughSteady = steady && now - warmupFinishedAt >= SampleSeconds && steadyObserved >= MinimumSampleFrames;
                bool enoughWave = !WaveRun || waveFrames >= 2 && Time.time - firstActiveWave >= 6;
                if (BearingRun) enoughWave &= bearingFrames >= 12 && Time.time - firstBearingFrame >= 1;
                bool enoughPursuit = !PursuitRun || PursuitContactObserved;
                bool runLimit = now - runStarted >= RunLimitSeconds;
                bool stageLimit = now - started + preparationSeconds >= (WaveRun || PursuitRun ? WaveLimitSeconds : StageLimitSeconds);
                if ((allocationTrace != null || !enoughSteady || !enoughWave || !enoughPursuit) && !stageLimit && !runLimit) return;
                if (WaveRun)
                    File.AppendAllText(Report, $"Launch frame={launchFrame} result={launchResult}. Observed active tsunami frames={waveFrames}, first active simulation time={firstActiveWave:F3}. Active forecast frames={bearingFrames}, first forecast simulation time={firstBearingFrame:F3}.\n");

                if (allocationTrace != null)
                {
                    valid = false;
                    File.AppendAllText(Report, "INCOMPLETE: wave ended or reached the deadline before an allocation capture.\n");
                }
                SaveStage(enoughSteady && enoughWave && !stageLimit && !runLimit);
                if (PursuitRun && enoughSteady && enoughPursuit && !stageLimit && !runLimit)
                    CheckMidfieldSelection();
                if (!runLimit && stage + 1 < Workloads.Length) NextPopulation();
                else
                {
                    if (stage + 1 < Workloads.Length)
                    {
                        valid = false;
                        File.AppendAllText(Report, "INCOMPLETE: run deadline reached before all requested populations.\n");
                    }
                    Finish();
                }
            }
            catch (Exception error)
            {
                valid = false;
                File.AppendAllText(Report, "FAIL " + error + "\n");
                Finish();
            }
        }

        static void Configure()
        {
            session = Services.Session as CastlePlaySession;
            if (!session || !session.Bots() || MatchRuntime.Current == null)
                throw new InvalidOperationException("Game runtime did not initialize.");
            previousTimeScale = Time.timeScale;
            previousCaptureRate = Time.captureFramerate;
            previousTargetRate = Application.targetFrameRate;
            previousVsync = QualitySettings.vSyncCount;
            settingsCaptured = true;
            Time.timeScale = 1;
            Time.captureFramerate = 0;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            session.HandBots.Clear();
            if (session.Social != null) session.Social.VoiceEnabled = false;

            var mapName = SessionState.GetBool(FloorCheckKey, false) ? "Mode_walled-castle" : "Mode_territory";
            var prefab = Resources.Load<GameObject>("ModeMaps/" + mapName);
            if (!prefab) throw new InvalidOperationException(mapName + " map prefab missing.");
            if (Services.World is Component previous && previous)
            {
                previous.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(previous.gameObject);
            }
            var map = UnityEngine.Object.Instantiate(prefab);
            map.GetComponentsInChildren<MonoBehaviour>().OfType<IRebuildable>().First().Rebuild();
            var rules = ModeDefaults.Create(PursuitRun ? GameModeKind.TeamTickets : GameModeKind.Demo);
            rules.automaticDisasters = false;
            rules.countdownSeconds = 0;
            rules.roundSeconds = 0;
            rules.deathEnabled = false;
            rules.island = IslandRule.Walkable;
            MatchRuntime.Current.Configure(rules);
            if (AvatarRun) CheckAvatarPose();
            if (AvatarRun && !PursuitRun) CheckCommandRoutes();

            mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            physics = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Simulate", 1);
            fixedScripts = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "BehaviourFixedUpdate", 1);
            allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            RegisterAiRecorders();
            File.AppendAllText(Report, $"Unity={Application.unityVersion} CPU={SystemInfo.processorType} graphics={SystemInfo.graphicsDeviceType} blocks={Services.World.Blocks.Count} seed={Seed}+population fixedDelta={Time.fixedDeltaTime} warmupMinimum={WarmupSeconds}s/{WarmupFrames} frames sampleMinimum={SampleSeconds}s/{MinimumSampleFrames} frames stageLimit={(WaveRun || PursuitRun ? WaveLimitSeconds : StageLimitSeconds)}s\n");
        }

        static void LaunchWave()
        {
            var demo = session.Demo;
            for (int i = 0; i < demo.DisasterCount; i++)
            {
                if (!string.Equals(demo.DisasterLabel(i), "Tsunami", StringComparison.OrdinalIgnoreCase)) continue;
                waveRequested = true;
                launchFrame = Time.frameCount;
                launchResult = demo.LaunchDisaster(i);
                return;
            }
            throw new InvalidOperationException("Tsunami is unavailable in the loaded match.");
        }

        static void NextPopulation()
        {
            double preparingAt = EditorApplication.timeSinceStartup;
            int population = Workloads[++stage];
            UnityEngine.Random.InitState(Seed + population);
            var bots = session.SurvivorBots;
            bots.AutoFill = false;
            bots.Clear();
            for (int i = 0; i < population; i++) bots.SpawnOne();
            MatchRuntime.Current.StartRound();
            Samples.Clear();
            ResetFairness();
            if (PursuitRun) BeginPursuit();
            waveRequested = false; waveFrames = 0; firstActiveWave = 0;
            bearingFrames = 0; firstBearingFrame = nextBearingRegistration = 0;
            launchFrame = -1; launchResult = "not launched";
            warmupFinishedAt = double.NaN;
            warmupObserved = steadyObserved = steadySkipped = 0;
            minimumPopulation = minimumAlive = population;
            lastFrame = Time.frameCount;
            started = lastAt = EditorApplication.timeSinceStartup;
            preparationSeconds = started - preparingAt;
        }

        static long Read(ProfilerRecorder recorder) => recorder.Valid && recorder.Count > 0 ? recorder.LastValue : -1;

        static void RegisterAiRecorders()
        {
            AvailableMarkers.Clear();
            ProfilerRecorderHandle.GetAvailable(AvailableMarkers);
            foreach (var handle in AvailableMarkers)
            {
                var description = ProfilerRecorderHandle.GetDescription(handle);
                int index = Array.IndexOf(AiMarkers, description.Name);
                if (index >= 0 && (index < 9 || index == BearingMarkerIndex && WaveRun ||
                    AvatarRun && index < BearingMarkerIndex || PursuitRun && index > BearingMarkerIndex) && !AiRecorders[index].Valid)
                    AiRecorders[index] = ProfilerRecorder.StartNew(description.Category, description.Name, 1);
            }
        }

        static void CheckMidfieldSelection()
        {
            var runtime = MatchRuntime.Current;
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var runtimeType = runtime.GetType();
            var supports = (List<Vector3>)runtimeType.GetField("supportCandidates", fields).GetValue(runtime);
            var prepared = runtimeType.GetField("midfieldSupports", fields).GetValue(runtime);
            if (supports.Count == 0)
                throw new InvalidOperationException("Missing real support snapshot for midfield parity.");
            var select = prepared.GetType().GetMethod("Select");
            var original = new List<Vector3>(8);
            var actual = new List<Vector3>(8);
            var center = Services.World.Center;
            int checkedActors = 0, checkedGoals = 0;
            foreach (var bot in session.Bots().Bots)
            {
                if (!bot || !bot.Motor || !bot.Motor.Alive) continue;
                var feet = bot.transform.position;
                ModeSearchGeometry.Midfield(feet, center, supports, false, original);
                select.Invoke(prepared, new object[] { feet, center, supports, actual });
                if (!original.SequenceEqual(actual))
                    throw new InvalidOperationException($"Midfield target order differed at {feet}.");
                checkedActors++;
                checkedGoals += original.Count;
            }
            if (checkedActors != Workloads[stage] || checkedGoals == 0)
                throw new InvalidOperationException("Midfield parity did not cover all live actors and nonempty goals.");
            File.AppendAllText(Report, $"PASS after-capture midfield parity actors={checkedActors} supports={supports.Count} orderedGoals={checkedGoals}.\n");
        }

        static void SaveStage(bool enoughData)
        {
            int population = Workloads[stage];
            bool complete = enoughData && steadySkipped == 0 && minimumPopulation == population && minimumAlive == population;
            valid &= complete;
            string collections = double.IsNaN(warmupFinishedAt) ? "unavailable" :
                string.Join("/", CollectionCounts.Select((start, generation) => GC.CollectionCount(generation) - start));
            double steadySeconds = double.IsNaN(warmupFinishedAt) ? 0 : lastAt - warmupFinishedAt;
            double maxWarmupInterval = Samples.Where(sample => !sample.Steady).Max(sample => sample.Interval);
            var bots = session.Bots().Bots;
            File.AppendAllText(Report, FormattableString.Invariant($"\n{(complete ? "VALID" : "INCOMPLETE")} population={population} minPopulation={minimumPopulation} minAlive={minimumAlive} samples={steadyObserved} sampledSeconds={steadySeconds:F3} skippedObservations={steadySkipped} preparationSeconds={preparationSeconds:F3} warmupFrames={warmupObserved} maxWarmupIntervalMs={maxWarmupInterval:F3} GCCollectionsByGeneration={collections} routeFailures={bots.Sum(bot => bot.RouteFailures)} objectivesReached={bots.Sum(bot => bot.ObjectivesReached)}\n"));
            if (complete)
            {
                var steady = Samples.Where(sample => sample.Steady);
                Describe("Editor observed frame interval ms", steady.Select(sample => sample.Interval));
                Describe("Main Thread ms", steady.Where(sample => sample.MainThread >= 0).Select(sample => sample.MainThread / 1e6));
                Describe("Physics.Simulate ms", steady.Where(sample => sample.Physics >= 0).Select(sample => sample.Physics / 1e6));
                Describe("BehaviourFixedUpdate ms", steady.Where(sample => sample.FixedScripts >= 0).Select(sample => sample.FixedScripts / 1e6));
                Describe("GC allocated bytes/frame", steady.Where(sample => sample.Allocated >= 0).Select(sample => (double)sample.Allocated));
                DescribeMarker("DJ.BotGeometry", steady.Select(sample => sample.BotGeometry));
                DescribeMarker("DJ.Bot.Nearby", steady.Select(sample => sample.BotNearby));
                DescribeMarker("DJ.Bot.Neighbors", steady.Select(sample => sample.BotNeighbors));
                DescribeMarker("DJ.Avatar.Pose", steady.Select(sample => sample.AvatarPose));
                DescribeMarker("DJ.BotThreat", steady.Select(sample => sample.BotThreat));
                DescribeMarker("DeadlyJenga.Bots.Combat", steady.Select(sample => sample.Combat));
                DescribeMarker("DJ.Survivor.Update (includes command and motor sync)", steady.Select(sample => sample.MotorUpdate));
                DescribeMarker("DJ.Survivor.SyncTransforms", steady.Select(sample => sample.MotorSync));
                DescribeMarker("DJ.Bot.Command", steady.Select(sample => sample.BotCommand));
                if (WaveRun)
                    DescribeMarker("DJ.Tsunami.BearingForecast during active wave",
                        steady.Where(sample => sample.ActiveWave != 0).Select(sample => sample.WaveBearingForecast));
                if (BearingRun)
                    DescribeMarker("DJ.Tsunami.BearingForecast positive active samples",
                        steady.Where(sample => sample.ActiveWave != 0 && sample.WaveBearingForecast > 0).Select(sample => sample.WaveBearingForecast));
                if (AvatarRun)
                {
                    DescribeMarker("DJ.Avatar.Feet", steady.Select(sample => sample.AvatarFeet));
                    DescribeMarker("DJ.Avatar.Fingers", steady.Select(sample => sample.AvatarFingers));
                    DescribeMarker("DJ.Avatar.Palette", steady.Select(sample => sample.AvatarPalette));
                    DescribeMarker("DJ.Bot.MovementCommand", steady.Select(sample => sample.MovementCommand));
                    DescribeMarker("DJ.Bot.Steering", steady.Select(sample => sample.Steering));
                    DescribeMarker("DJ.Bot.WalkQueries", steady.Select(sample => sample.WalkQueries));
                    DescribeMarker("DJ.Bot.LinkQueries", steady.Select(sample => sample.LinkQueries));
                    DescribeMarker("DJ.Bot.GroundRecovery", steady.Select(sample => sample.GroundRecovery));
                    DescribeMarker("DJ.Survivor.ProbeGround", steady.Select(sample => sample.ProbeGround));
                    DescribeMarker("DJ.Survivor.MoveCapsule", steady.Select(sample => sample.MoveCapsule));
                    DescribeMarker("DJ.Bot.WalkingCorridor", steady.Select(sample => sample.WalkingCorridor));
                }
            }
            Debug.Log(FormattableString.Invariant($"NPC SCALE {(complete ? "VALID" : "INCOMPLETE")} population={population} alive={minimumAlive} steadyFrames={steadyObserved} steadySeconds={steadySeconds:F3}"));
            string scenario = $"{(WaveRun ? "territory-tsunami" : PursuitRun ? "territory-pursuit" : "territory-steady")},{Seed + population},{session.gameObject.scene.name},mode-territory,{MatchRuntime.Current.Rules.mode}";
            SaveFairness(population, scenario);
            if (PursuitRun) SavePursuit(bots);
            using var writer = File.AppendText(Csv);
            foreach (var sample in Samples)
                writer.WriteLine(FormattableString.Invariant($"{population},{sample.Frame},{sample.Age:F6},{sample.Skipped},{sample.Alive},{sample.Interval:F6},{sample.MainThread},{sample.Physics},{sample.FixedScripts},{sample.Allocated},{sample.ActiveWave},{(sample.Steady ? "steady" : "warmup")},{preparationSeconds:F6},{scenario},{sample.BotGeometry},{sample.BotNearby},{sample.BotNeighbors},{sample.AvatarPose},{sample.BotThreat},{sample.Combat},{sample.MotorUpdate},{sample.MotorSync},{sample.BotCommand}") +
                    (AvatarRun ? $",{sample.AvatarFeet},{sample.AvatarFingers},{sample.AvatarPalette},{sample.MovementCommand},{sample.Steering},{sample.WalkQueries},{sample.LinkQueries},{sample.GroundRecovery},{sample.ProbeGround},{sample.MoveCapsule},{sample.WalkingCorridor}" : "") +
                    (WaveRun ? $",{sample.WaveBearingForecast}" : "") +
                    (PursuitRun ? $",{sample.DirectorTick},{sample.DirectorCandidates},{sample.DirectorQueries},{sample.DirectorAuction},{sample.DirectorPublish},{sample.HostilesUncached},{sample.PickupQuery},{sample.PickupContext},{sample.InitialPlan},{sample.DirectDestination},{sample.Departure},{sample.SearchStart},{sample.LocalFallback},{sample.QueryMidfield},{sample.QueryRegroup},{sample.QueryCloseThreats},{sample.QueryHazardRefuge},{sample.QueryHostiles},{sample.QueryOther}" : ""));
        }

        static void DescribeMarker(string name, IEnumerable<long> durations) =>
            Describe(name + " ms", durations.Where(duration => duration >= 0).Select(duration => duration / 1e6));

        static void Describe(string name, IEnumerable<double> samples)
        {
            var sorted = samples.OrderBy(sample => sample).ToArray();
            if (sorted.Length == 0)
            {
                File.AppendAllText(Report, name + " unavailable\n");
                return;
            }
            double Percentile(double fraction) => sorted[(int)Math.Ceiling(sorted.Length * fraction) - 1];
            File.AppendAllText(Report, string.Format(CultureInfo.InvariantCulture,
                "{0} samples={1} p50={2:F3} p95={3:F3} p99={4:F3} p99.9={5:F3} max={6:F3}\n",
                name, sorted.Length, Percentile(.5), Percentile(.95), Percentile(.99), Percentile(.999), sorted[sorted.Length - 1]));
        }

        static bool ObserveWaveAllocation(int frame, bool activeWave, int population, int alive)
        {
            if (allocationStarted < 0)
            {
                if (!activeWave || bearingFrames == 0) return false;
                allocationTrace.Start();
                allocationStarted = frame;
            }
            else if (allocationMarked < 0 && frame - allocationStarted >= 4)
            {
                session.StartCoroutine(allocationTrace.MarkPeakWindow());
                allocationMarked = frame;
            }
            if (allocationMarked >= 0) valid &= activeWave && alive == 100 && population == 100;
            if (allocationMarked >= 0 && frame - allocationMarked >= 12 && allocationTrace.HasPeakWindow(12))
            {
                allocationTrace.WritePeak(NpcFixtureEvidence.Output(Evidence, "NpcWaveAllocationTree.txt"), 12);
                File.AppendAllText(Report, $"Allocation diagnostic Unity frames {allocationMarked} through {frame}. Verified 100 live bots with active wave={valid}. Capture includes adjacent frames and profiler overhead.\n");
                var runtime = MatchRuntime.Current;
                var sinkState = (IActorSinkState)runtime;
                var observer = (IModeActorRuleReader)runtime;
                const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public;
                var observedFields = typeof(ModeActorRuleView).GetFields(fields);
                if (observedFields.Length != 24) throw new InvalidOperationException($"Expected 24 observer fields, saw {observedFields.Length}.");
                var effectiveFields = observedFields.Select(field => typeof(ModeRules).GetField(field.Name, fields)
                    ?? throw new InvalidOperationException($"No effective rule field for {field.Name}.")).ToArray();
                int checkedActors = 0;
                foreach (var bot in session.Bots().Bots)
                {
                    if (!bot || !bot.Motor || !bot.Motor.Alive || !observer.TryReadActorRules(bot.gameObject, out var view))
                        throw new InvalidOperationException($"Missing live bot rule observation at index {checkedActors}.");
                    sinkState.GetSinkState(bot.gameObject, out bool sinking, out float progress);
                    var rules = runtime.RulesFor(bot.gameObject);
                    for (int i = 0; i < observedFields.Length; i++)
                    {
                        var observed = observedFields[i].GetValue(view);
                        var effective = effectiveFields[i].GetValue(rules);
                        bool equal = observed is float left && effective is float right
                            ? BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right)
                            : Equals(observed, effective);
                        if (!equal)
                            throw new InvalidOperationException($"Rule observer differs for {bot.name}, {observedFields[i].Name}: {observed} versus {effective}.");
                    }
                    if (sinking != rules.sinking || !progress.Equals(rules.sinkProgress))
                        throw new InvalidOperationException($"Sink display differs from movement rules for {bot.name}.");
                    checkedActors++;
                }
                if (checkedActors != 100) throw new InvalidOperationException($"Expected 100 sink checks, saw {checkedActors}.");
                File.AppendAllText(Report, $"PASS Sink display matched effective rules for {checkedActors} live bots after the allocation capture.\n");
                File.AppendAllText(Report, $"PASS Read-only observer matched all {observedFields.Length} effective-rule fields for {checkedActors} live bots after the allocation capture.\n");
                DenseWaveChecks.CheckReducedSkinWeights();
                File.AppendAllText(Report, "PASS Both reduced levels of the candy body and head preserve every bone influence and bind pose.\n");
                DenseWaveChecks.CheckSpiritDiscovery();
                File.AppendAllText(Report, "PASS Nested sea spirit discovery, deactivation and rediscovery in the persistent scene.\n");
                DenseWaveChecks.CheckLandingCache(session.Bots().Bots[0].Motor);
                File.AppendAllText(Report, "PASS Repeated landing probes match direct physics at 64 points before and after relocating their support and resetting the cache.\n");
                Finish();
                return true;
            }
            return false;
        }

        static void Finish()
        {
            (detailCheck as IDisposable)?.Dispose();
            detailCheck = null;
            allocationTrace?.Stop();
            allocationTrace = null;
            EditorApplication.update -= Tick;
            if (PursuitRun) GameEvents.Damaged -= ObservePursuitDamage;
            SessionState.SetBool(Pending, false);
            if (mainThread.Valid) mainThread.Dispose();
            if (physics.Valid) physics.Dispose();
            if (fixedScripts.Valid) fixedScripts.Dispose();
            if (allocated.Valid) allocated.Dispose();
            for (int i = 0; i < AiRecorders.Length; i++)
            {
                if (AiRecorders[i].Valid) AiRecorders[i].Dispose();
                AiRecorders[i] = default;
            }
            if (settingsCaptured)
            {
                Time.timeScale = previousTimeScale;
                Time.captureFramerate = previousCaptureRate;
                Application.targetFrameRate = previousTargetRate;
                QualitySettings.vSyncCount = previousVsync;
            }
            File.AppendAllText(Report, "\nSingle desktop trial. Steady statistics exclude intervals that began during warmup. The raw file retains preparation duration and all warmup and steady intervals. Marker values cover the whole frame and -1 means unavailable. GPU, device refresh deadlines, sustained load, navigation service age and multiplayer need their own measurements.\n");
            File.AppendAllText(Report, "Fairness samples the game’s planner eligibility and service timestamp every 0.5 simulated seconds. An unchanged service timestamp across disjoint observations measures sampled pending age; the sampler cannot attribute it to a particular budget denial or observe transitions between samples. -1 means the state was unavailable.\n");
            NpcFixtureEvidence.Announce(Evidence, $"end code={(valid ? 0 : 1)}");
            SessionState.SetInt(FinishKey, valid ? 0 : 1);
            EditorApplication.ExitPlaymode();
        }
    }
}
