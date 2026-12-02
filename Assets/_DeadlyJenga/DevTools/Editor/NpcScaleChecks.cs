using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class NpcScaleChecks
    {
        const string Pending = "NpcScaleChecks.Pending";
        const int Seed = 20261202;
        const int WarmupSeconds = 5;
        const int SampleSeconds = 15;
        static readonly int[] Populations = { 0, 1, 10, 50, 100 };
        static readonly List<FrameSample> Samples = new List<FrameSample>(4096);
        static readonly int[] CollectionCounts = new int[GC.MaxGeneration + 1];
        static string Report => ProjectPath.Report("NpcScale.txt");
        static string Csv => ProjectPath.Report("NpcScaleFrames.csv");
        static CastlePlaySession session;
        static ProfilerRecorder mainThread, physics, fixedScripts, allocated;
        static double started, lastAt;
        static int stage, lastFrame, minimumPopulation, minimumAlive;
        static bool valid;

        struct FrameSample
        {
            public int Frame, Skipped, Alive;
            public double Age, Interval;
            public long MainThread, Physics, FixedScripts, Allocated;
        }

        static NpcScaleChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                session = null;
                stage = -1;
                valid = true;
                started = EditorApplication.timeSinceStartup;
                EditorApplication.update += Tick;
            };
        }

        public static void RunBatch()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use an idle batch editor.");
            File.WriteAllText(Report, "Desktop Game.unity, Territory geometry, Demo rules, normal survivor bots. Voice, hands and disasters off. Uncapped unless platform settings override.\n");
            File.WriteAllText(Csv, "population,frame,elapsedSeconds,skippedObservationFrames,alive,intervalMs,mainThreadNs,physicsNs,fixedScriptsNs,allocatedBytes\n");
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
                if (age >= WarmupSeconds)
                {
                    if (Samples.Count == 0)
                        for (int i = 0; i < CollectionCounts.Length; i++) CollectionCounts[i] = GC.CollectionCount(i);
                    Samples.Add(new FrameSample
                    {
                        Frame = frame, Skipped = Math.Max(0, frame - lastFrame - 1), Alive = alive,
                        Age = age, Interval = (now - lastAt) * 1000,
                        MainThread = Read(mainThread), Physics = Read(physics),
                        FixedScripts = Read(fixedScripts), Allocated = Read(allocated)
                    });
                }
                lastAt = now;
                lastFrame = frame;
                if (age < WarmupSeconds + SampleSeconds) return;

                SaveStage();
                if (stage + 1 < Populations.Length) NextPopulation();
                else Finish();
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
            Time.timeScale = 1;
            Time.captureFramerate = 0;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            session.HandBots.Clear();
            if (session.Social != null) session.Social.VoiceEnabled = false;

            var prefab = Resources.Load<GameObject>("ModeMaps/Mode_territory");
            if (!prefab) throw new InvalidOperationException("Territory map prefab missing.");
            if (Services.World is Component previous && previous)
            {
                previous.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(previous.gameObject);
            }
            var map = UnityEngine.Object.Instantiate(prefab);
            map.GetComponentsInChildren<MonoBehaviour>().OfType<IRebuildable>().First().Rebuild();
            var rules = ModeDefaults.Create(GameModeKind.Demo);
            rules.automaticDisasters = false;
            rules.countdownSeconds = 0;
            rules.roundSeconds = 0;
            rules.deathEnabled = false;
            rules.island = IslandRule.Walkable;
            MatchRuntime.Current.Configure(rules);

            mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            physics = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Simulate", 1);
            fixedScripts = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "BehaviourFixedUpdate", 1);
            allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            File.AppendAllText(Report, $"Unity={Application.unityVersion} CPU={SystemInfo.processorType} graphics={SystemInfo.graphicsDeviceType} blocks={Services.World.Blocks.Count} seed={Seed}+population fixedDelta={Time.fixedDeltaTime} warmup={WarmupSeconds}s sample={SampleSeconds}s\n");
        }

        static void NextPopulation()
        {
            int population = Populations[++stage];
            UnityEngine.Random.InitState(Seed + population);
            var bots = session.SurvivorBots;
            bots.AutoFill = false;
            bots.Clear();
            for (int i = 0; i < population; i++) bots.SpawnOne();
            MatchRuntime.Current.StartRound();
            Samples.Clear();
            minimumPopulation = minimumAlive = population;
            lastFrame = Time.frameCount;
            started = lastAt = EditorApplication.timeSinceStartup;
        }

        static long Read(ProfilerRecorder recorder) => recorder.Valid && recorder.Count > 0 ? recorder.LastValue : -1;

        static void SaveStage()
        {
            int population = Populations[stage];
            int skipped = Samples.Sum(sample => sample.Skipped);
            bool complete = Samples.Count > 1 && skipped == 0 && minimumPopulation == population && minimumAlive == population;
            valid &= complete;
            string collections = string.Join("/", CollectionCounts.Select((start, generation) => GC.CollectionCount(generation) - start));
            var bots = session.Bots().Bots;
            File.AppendAllText(Report, $"\n{(complete ? "VALID" : "INCOMPLETE")} population={population} minPopulation={minimumPopulation} minAlive={minimumAlive} samples={Samples.Count} skippedObservations={skipped} GCCollectionsByGeneration={collections} routeFailures={bots.Sum(bot => bot.RouteFailures)} objectivesReached={bots.Sum(bot => bot.ObjectivesReached)}\n");
            Describe("Editor observed frame interval ms", Samples.Where(sample => sample.Skipped == 0).Select(sample => sample.Interval));
            Describe("Main Thread ms", Samples.Where(sample => sample.MainThread >= 0).Select(sample => sample.MainThread / 1e6));
            Describe("Physics.Simulate ms", Samples.Where(sample => sample.Physics >= 0).Select(sample => sample.Physics / 1e6));
            Describe("BehaviourFixedUpdate ms", Samples.Where(sample => sample.FixedScripts >= 0).Select(sample => sample.FixedScripts / 1e6));
            Describe("GC allocated bytes/frame", Samples.Where(sample => sample.Allocated >= 0).Select(sample => (double)sample.Allocated));
            using var writer = File.AppendText(Csv);
            foreach (var sample in Samples)
                writer.WriteLine(FormattableString.Invariant($"{population},{sample.Frame},{sample.Age:F6},{sample.Skipped},{sample.Alive},{sample.Interval:F6},{sample.MainThread},{sample.Physics},{sample.FixedScripts},{sample.Allocated}"));
        }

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

        static void Finish()
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Pending, false);
            if (mainThread.Valid) mainThread.Dispose();
            if (physics.Valid) physics.Dispose();
            if (fixedScripts.Valid) fixedScripts.Dispose();
            if (allocated.Valid) allocated.Dispose();
            File.AppendAllText(Report, "\nSingle steady desktop trial. Marker values cover the whole frame and -1 in CSV means unavailable. GPU, device refresh deadlines, sustained load, navigation service age and multiplayer need their own measurements.\n");
            EditorApplication.ExitPlaymode();
            EditorApplication.delayCall += () => EditorApplication.Exit(valid ? 0 : 1);
        }
    }
}
