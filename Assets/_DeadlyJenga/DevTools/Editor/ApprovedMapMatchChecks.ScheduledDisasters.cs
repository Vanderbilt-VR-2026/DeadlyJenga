using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeadlyJenga.Modes;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using DeadlyJenga.World.Hazards;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        const string ScheduledSurvival = "scheduled-survival";
        const int ScheduledRoundSeconds = 150;
        const string CustomCadenceSurvival = "custom-cadence-survival";
        const float TrialCadence = 75;

        public static void RunScheduledSurvivalCastle() => Start("mode-walled-castle:survival:" + ScheduledSurvival);
        public static void RunScheduledSurvivalPileup() => Start("block-spires:survival:" + ScheduledSurvival);
        public static void RunScheduledSurvivalIslandMaps() => Start(
            "castle:survival:" + ScheduledSurvival, "tidal-circuit:survival:" + ScheduledSurvival,
            "mode-tycoon:survival:" + ScheduledSurvival);
        public static void RunScheduledSurvivalCustomEast() => Start(
            "mode-sphinx-junction:survival:" + ScheduledSurvival, "mode-needlefrost-keep:survival:" + ScheduledSurvival);
        public static void RunScheduledSurvivalExtinction() => Start("fossil-basin:survival:" + ScheduledSurvival);
        public static void RunCustomCadenceSurvivalExtinction() =>
            Start("fossil-basin:survival:" + CustomCadenceSurvival);

        sealed class CadenceTrial : IDisposable
        {
            readonly MapDisasterProfile[] profiles;
            readonly float[] originalCadences;
            readonly float[] originalQuiet;

            public CadenceTrial(string map)
            {
                profiles = Resources.LoadAll<MapDisasterProfile>("MapDisasterProfiles")
                    .Where(profile => profile.mapId == map).ToArray();
                originalCadences = profiles.Select(profile => profile.automaticCadenceSeconds).ToArray();
                originalQuiet = profiles.Select(profile => profile.automaticDebrisQuietSeconds).ToArray();
                foreach (var profile in profiles)
                {
                    profile.automaticCadenceSeconds = TrialCadence;
                    profile.automaticDebrisQuietSeconds = 5;
                }
                Check(profiles.Length > 0, $"in-memory map profile for {TrialCadence:F0}s cadence and 5s quiet");
            }

            public void Dispose()
            {
                for (int i = 0; i < profiles.Length; i++)
                {
                    profiles[i].automaticCadenceSeconds = originalCadences[i];
                    profiles[i].automaticDebrisQuietSeconds = originalQuiet[i];
                }
            }
        }

        public static void RunScheduledSurvivalRagnarok() => Start("mode-twin-caldera:survival:" + ScheduledSurvival);

        static string ScheduledHazardKey(string name) => string.IsNullOrEmpty(name)
            ? ""
            : new string(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        static bool ScheduledHazardIsHeavy(string id) => id != "" && id != "acidrain" && id != "poweroutage";

        static IEnumerator CheckScheduledSurvival(CastlePlaySession session, string map, bool customCadence)
        {
            var runtime = session.Modes;
            var frame = runtime.Frame;
            if (!Check(session.HasWorldAuthority && frame.rules.mode == GameModeKind.Survival &&
                frame.rules.automaticDisasters && !frame.rules.deathEnabled && frame.rules.roundSeconds >= ScheduledRoundSeconds &&
                MapDisasterProfile.AutomaticTier == MapDisasterTier.Low && frame.elapsed < 5 &&
                MatchSetup.MapId == map && Services.World != null && frame.players.Length == 1,
                "Real local Development lobby to Game Survival with automatic Low disasters, observation-only no death, and live map authority"))
                yield break;

            var warningTypes = DemoDisasters.Prefabs.Where(prefab => prefab)
                .ToDictionary(prefab => prefab.name, prefab => ScheduledHazardKey(DemoDisasters.Label(prefab)),
                    StringComparer.Ordinal);
            var preparedKinds = DemoDisasters.Prefabs.Where(prefab => prefab &&
                prefab.GetComponent<IScheduledHazardPreparation>() != null)
                .Select(prefab => ScheduledHazardKey(prefab.GetComponent<IHazard>().Type.name))
                .ToHashSet(StringComparer.Ordinal);
            var activeHeavy = new HashSet<string>(StringComparer.Ordinal);
            var running = new HashSet<string>(StringComparer.Ordinal);
            var idleFrames = new List<double>(8192);
            var heavyFrames = new List<double>(8192);
            var postHeavyFrames = new List<double>(8192);
            var activationFrames = new List<double>(256);
            var impactCpu = new List<double>();
            int overlapShapes = 0, receiverApplications = 0;
            void OnImpact(int shapes, int receivers, double milliseconds)
            {
                overlapShapes += shapes;
                receiverApplications += receivers;
                impactCpu.Add(milliseconds);
            }
            double beforeFrame = Time.realtimeSinceStartupAsDouble;
            double measureActivationUntil = double.NegativeInfinity;
            bool heavySeen = false;
            int warnings = 0, silences = 0, started = 0, ended = 0, maxHeavy = 0;
            string previousWarning = "", pendingWarning = "";
            bool checkStaging = map == "fossil-basin";
            var stagedField = typeof(MatchModeRuntime).GetField("preloadedHazard", BindingFlags.Instance | BindingFlags.NonPublic);
            var stageTimeField = typeof(MatchModeRuntime).GetField("preloadedAt", BindingFlags.Instance | BindingFlags.NonPublic);
            var stagedMeteors = new Dictionary<HazardType, (GameObject instance, double time)>();
            int stagedStarts = 0;

            void ObserveStagedMeteor()
            {
                if (!checkStaging || stagedField?.GetValue(runtime) is not GameObject instance || !instance) return;
                var hazard = instance.GetComponent<IHazard>();
                if (hazard == null || stagedMeteors.TryGetValue(hazard.Type, out var previous) && previous.instance == instance)
                    return;
                Check(!instance.activeSelf && !hazard.Active, "Prepared meteor is inactive before its warning");
                double stagedAt = (double)stageTimeField.GetValue(runtime);
                stagedMeteors[hazard.Type] = (instance, stagedAt);
                Note($"SCHEDULE staged hazard={hazard.Type.name} elapsed={runtime.Frame.elapsed:F3}s wall={stagedAt:F3}s");
            }
            float previousNext = 0;
            float lastSlot = float.NegativeInfinity;
            float shortestSlotGap = float.PositiveInfinity;

            void RecordSlot(float elapsed)
            {
                shortestSlotGap = Mathf.Min(shortestSlotGap, elapsed - lastSlot);
                lastSlot = elapsed;
            }

            void ObserveWarning()
            {
                var current = runtime.Frame;
                string warning = warningTypes.TryGetValue(current.disasterWarning ?? "", out string type)
                    ? type : ScheduledHazardKey(current.disasterWarning);
                if (warning != "" && warning != previousWarning)
                {
                    pendingWarning = warning;
                    warnings++;
                    RecordSlot(current.elapsed);
                    Note($"SCHEDULE warning={warning} elapsed={lastSlot:F3}s remaining={current.disasterWarningRemaining:F3}s");
                }
                if (warning == "" && previousWarning == "" && previousNext < 3 && current.disasterNextIn > 25)
                {
                    silences++;
                    RecordSlot(current.elapsed);
                    Note($"SCHEDULE silent slot elapsed={lastSlot:F3}s next={current.disasterNextIn:F3}s");
                }
                previousWarning = warning;
                previousNext = current.disasterNextIn;
            }

            void Started(HazardType type, Vector3 position)
            {
                string id = ScheduledHazardKey(type ? type.name : "");
                ObserveWarning();
                if (checkStaging && preparedKinds.Contains(id))
                {
                    bool reused = stagedMeteors.TryGetValue(type, out var stage) && stage.instance &&
                        stage.instance.activeInHierarchy && stage.instance.GetComponent<IHazard>().Active;
                    double age = reused ? Time.realtimeSinceStartupAsDouble - stage.time : 0;
                    Check(reused && age >= 5, $"Same preloaded meteor instance launched after {age:F3}s real time");
                    if (reused && age >= 5) stagedStarts++;
                    measureActivationUntil = Time.realtimeSinceStartupAsDouble + 1;
                }
                Check(id != "" && id == pendingWarning,
                    $"Scheduled start matches latest warning | hazard={id}, warning={pendingWarning}, elapsed={runtime.Frame.elapsed:F3}s");
                pendingWarning = "";
                Check(running.Add(id), $"No duplicate active instance of {id}");
                started++;
                if (ScheduledHazardIsHeavy(id))
                {
                    activeHeavy.Add(id);
                    heavySeen = true;
                }
                maxHeavy = Math.Max(maxHeavy, activeHeavy.Count);
            }

            void Ended(HazardType type, Vector3 position)
            {
                string id = ScheduledHazardKey(type ? type.name : "");
                if (running.Remove(id)) ended++;
                activeHeavy.Remove(id);
                Note($"SCHEDULE end={id} elapsed={runtime.Frame.elapsed:F3}s");
            }

            Note($"SCHEDULE map={map} world={Services.World.GetType().FullName} scene={session.gameObject.scene.path}" +
                $" tier={MapDisasterProfile.AutomaticTier} initialElapsed={frame.elapsed:F3}s participants={frame.players.Length}");
            GameEvents.HazardStarted += Started;
            GameEvents.HazardEnded += Ended;
            if (checkStaging) BasicDisaster.MeteorImpactForTrial += OnImpact;
            try
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 540;
                while (runtime.Frame.phase == RoundPhase.Playing && runtime.Frame.elapsed < 145 &&
                    Time.realtimeSinceStartupAsDouble < deadline)
                {
                    ObserveStagedMeteor();
                    ObserveWarning();
                    double now = Time.realtimeSinceStartupAsDouble;
                    var phaseFrames = activeHeavy.Count > 0 ? heavyFrames : heavySeen ? postHeavyFrames : idleFrames;
                    double wallMs = (now - beforeFrame) * 1000;
                    if (phaseFrames.Count < 32768) phaseFrames.Add(wallMs);
                    if (now <= measureActivationUntil && activationFrames.Count < 256) activationFrames.Add(wallMs);
                    beforeFrame = now;
                    if (warnings + silences >= 2 && started > 0 && ended > 0 &&
                        runtime.Frame.elapsed >= Math.Max(85, lastSlot + 20))
                        break;
                    yield return null;
                }
                frame = runtime.Frame;
                Check(warnings + silences >= 2 && frame.elapsed >= 80,
                    $"Two natural slot attempts observed | warnings={warnings}, silence={silences}, elapsed={frame.elapsed:F3}s, phase={frame.phase}, survivors={frame.survivorsLeft}");
                Check(started > 0 && ended > 0, $"Observed actual disaster start and end | started={started}, ended={ended}");
                if (customCadence)
                    Check(float.IsFinite(shortestSlotGap) && Mathf.Abs(shortestSlotGap - TrialCadence) <= 1,
                        $"real automatic opportunities follow the authored cadence ({shortestSlotGap:F2}s)");
                Check(maxHeavy <= 1, $"Automatic Survival never stacked heavy disasters (max={maxHeavy})");
                if (checkStaging) Check(stagedStarts >= 2, $"Observed both actual planned meteor families reuse staged instances ({stagedStarts})");
                ReportScheduledFrames("before-heavy", idleFrames);
                ReportScheduledFrames("active-heavy", heavyFrames);
                ReportScheduledFrames("post-heavy", postHeavyFrames);
                if (checkStaging) ReportScheduledFrames("activation-first-second", activationFrames);
                if (checkStaging)
                {
                    Check(impactCpu.Count > 0 && receiverApplications > 0,
                        $"real meteor collisions resolved {receiverApplications} receiver applications across {impactCpu.Count} impacts");
                    if (impactCpu.Count > 0)
                    {
                        impactCpu.Sort();
                        Note($"SCHEDULE impact CPU per resolved hit: hits={impactCpu.Count} shapes={overlapShapes} " +
                            $"receivers={receiverApplications} p95={impactCpu[(int)Math.Ceiling(impactCpu.Count * .95) - 1]:F2}ms " +
                            $"max={impactCpu[^1]:F2}ms");
                    }
                }
            }
            finally
            {
                GameEvents.HazardStarted -= Started;
                if (checkStaging) BasicDisaster.MeteorImpactForTrial -= OnImpact;
                GameEvents.HazardEnded -= Ended;
            }
        }

        static void ReportScheduledFrames(string phase, List<double> frames)
        {
            if (frames.Count == 0)
            {
                Note($"SCHEDULE WINDOW phase={phase} no observed frame samples");
                return;
            }
            frames.Sort();
            double p95 = frames[(int)Math.Ceiling(frames.Count * .95) - 1];
            int stalls = frames.Count(value => value >= 100);
            Note($"SCHEDULE WINDOW phase={phase} editor samples={frames.Count} frame_wall_p95={p95:F2}ms " +
                $"max={frames[^1]:F2}ms frames_at_least_100ms={stalls}; no rendered-player performance claim");
        }
    }
}
