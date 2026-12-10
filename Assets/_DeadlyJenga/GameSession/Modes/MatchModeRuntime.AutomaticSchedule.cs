using System;
using System.Collections.Generic;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        const double PreparedLeadSeconds = 5;
        readonly AutomaticDisasterSchedule automaticSchedule = new();
        GameObject preloadedHazard;
        AutomaticDisasterSchedule.Entry preloadedEntry;
        Bounds preloadedBounds;
        double preloadedAt;
        readonly Dictionary<string, GameObject> automaticCatalog = new(StringComparer.Ordinal);
        readonly Dictionary<string, float> automaticWeights = new(StringComparer.Ordinal);
        readonly HashSet<HazardType> substitutesByType = new();
        readonly List<MonoBehaviour> automaticHazards = new();
        IWorldQuery scheduledWorld;
        bool scheduleRestoredWithoutPlan;
        bool checkDebris;
        bool debrisSweepComplete;
        int debrisIndex;
        float debrisBusyUntil;
        float automaticCadence = AutomaticDisasterSchedule.SlotSeconds;
        float debrisQuietSeconds = 3;

        bool UseAutomaticSchedule => Rules.automaticDisasters && Rules.mode != GameModeKind.Demo &&
            Rules.mode != GameModeKind.MurderMystery;

        static bool IsSubstitute(string id) => id == "PowerOutage" || id == "AcidRain";

        bool PublicDisasterSurvival => InPlayPlaylist && Rules.mode == GameModeKind.Survival;

        static bool FeaturedDisaster(string id) =>
            id is "MeteorShower" or "Tornado" or "Tsunami" or "Kraken";

        bool ExcludedFromPlayRotation(string id) =>
            (PublicDisasterSurvival && id is ("PowerOutage" or "AcidRain" or "AntiGravity")) ||
            (InPlayPlaylist && MatchChoices.MapId == PlayMenuRules.OpenerMap && id == "Tornado");

        bool EligibleAt(string id, float elapsed)
        {
            if (PausedRotationDisaster(id) || ExcludedFromPlayRotation(id)) return false;
            if (!InPlayPlaylist) return true;
            string key = id.ToLowerInvariant();
            if (PublicPvpDisasters)
                return id is "PowerOutage" or "AntiGravity" || FeaturedDisaster(id) ||
                    elapsed >= 60 && (elapsed >= 180 || !(key.Contains("fire") || key.Contains("ornament") || key.Contains("acid")));
            if (elapsed < 60 && !StructuralDisaster(key) &&
                !(PublicDisasterSurvival && FeaturedDisaster(id))) return false;
            return !ModeSimulation.TeamMode(Rules.mode) || elapsed >= 180 ||
                !(key.Contains("fire") || key.Contains("meteor") || key.Contains("ornament") ||
                  key.Contains("acid") || key.Contains("antigravity"));
        }

        void ResetAutomaticSchedule()
        {
            ClearPreloadedHazard();
            automaticSchedule.Clear();
            automaticCatalog.Clear();
            substitutesByType.Clear();
            automaticWeights.Clear();
            scheduleRestoredWithoutPlan = false;
            scheduledWorld = null;
            checkDebris = debrisSweepComplete = false;
            debrisIndex = 0;
            debrisBusyUntil = 0;
            nextPreparationAttempt = 0;
        }

        void ReadAutomaticCatalog(IWorldQuery world)
        {
            automaticCatalog.Clear();
            substitutesByType.Clear();
            automaticWeights.Clear();
            var profile = MapDisasterProfile.AutomaticScheduleProfile();
            automaticCadence = AutomaticDisasterSchedule.NormalizeCadence(profile ? profile.automaticCadenceSeconds : 0);
            if (CircuitOpenerDisasters) automaticCadence = PlayMenuRules.OpenerDisasterCadence;
            float quiet = profile ? profile.automaticDebrisQuietSeconds : 3;
            debrisQuietSeconds = float.IsFinite(quiet) ? Mathf.Clamp(quiet, 3, 15) : 3;
            foreach (var prefab in DemoDisasters.Prefabs)
            {
                if (!prefab || PausedRotationDisaster(prefab.name) || ExcludedFromPlayRotation(prefab.name) ||
                    prefab.GetComponent<IHazard>() is not IMapHazard hazard || !hazard.TryValidate(world, out _))
                    continue;
                automaticCatalog.Add(prefab.name, prefab);
                float weight = profile ? profile.WeightFor(prefab) : 1;
                automaticWeights[prefab.name] = (PublicDisasterSurvival || PublicPvpDisasters) && FeaturedDisaster(prefab.name)
                    ? weight * 3 : weight;
                if (IsSubstitute(prefab.name)) substitutesByType.Add(hazard.Type);
            }
        }

        void StartAutomaticSchedule(float elapsed)
        {
            scheduledWorld = Services.World;
            ReadAutomaticCatalog(scheduledWorld);
            int seed = BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0);

            var random = new System.Random(seed);
            var queue = new List<AutomaticDisasterSchedule.Entry>();
            var legal = new List<string>();
            var used = new HashSet<string>(StringComparer.Ordinal);
            float first = CircuitOpenerDisasters ? PlayMenuRules.OpenerDisasterCadence :
                elapsed + (Rules.mode == GameModeKind.Survival ? 20 : automaticCadence);
            float end = Rules.roundSeconds > 0 ? Rules.roundSeconds : elapsed + 600;
            if (survivalSchedule.Length > 0)
            {
                first = BuildAuthoredAutomaticQueue(queue, random, elapsed, end);
                automaticSchedule.Reset(seed, queue.ToArray(), first - ScheduledWarningLead(), automaticCadence);
                return;
            }
            string previous = null;
            for (float launch = first; launch < end && queue.Count < AutomaticDisasterSchedule.MaximumEntries;
                launch += automaticCadence)
            {
                legal.Clear();
                foreach (string id in automaticCatalog.Keys)
                    if ((!IsSubstitute(id) || PublicPvpDisasters && id == "PowerOutage") && automaticWeights[id] > 0 && EligibleAt(id, launch)) legal.Add(id);
                if (legal.Count == 0) continue;
                if (!PublicPvpDisasters)
                {
                    if (!legal.Exists(id => !used.Contains(id))) used.Clear();
                    legal.RemoveAll(used.Contains);
                }
                if (legal.Count > 1) legal.Remove(previous);
                legal.Sort(StringComparer.Ordinal);
                string selected = DrawAutomaticWeighted(legal, random);
                queue.Add(new AutomaticDisasterSchedule.Entry { id = selected, seed = random.Next(), earliest = launch });
                used.Add(selected);
                previous = selected;
            }
            automaticSchedule.Reset(seed, queue.ToArray(), first - ScheduledWarningLead(), automaticCadence);
        }

        string DrawAutomaticWeighted(List<string> choices, System.Random random)
        {
            double total = 0;
            foreach (string id in choices) total += automaticWeights[id];
            double draw = random.NextDouble() * total;
            foreach (string id in choices)
            {
                draw -= automaticWeights[id];
                if (draw < 0) return id;
            }
            return choices[^1];
        }

        float BuildAuthoredAutomaticQueue(List<AutomaticDisasterSchedule.Entry> queue, System.Random random,
            float elapsed, float end)
        {
            var due = new float[survivalSchedule.Length];
            float first = float.PositiveInfinity;
            for (int i = 0; i < due.Length; i++)
            {
                var item = survivalSchedule[i];
                due[i] = item.prefab && automaticCatalog.ContainsKey(item.prefab.name)
                    ? item.firstSeconds : float.PositiveInfinity;
                first = Mathf.Min(first, due[i]);
            }

            for (float launch = Mathf.Max(elapsed, first); launch < end &&
                queue.Count < AutomaticDisasterSchedule.MaximumEntries; launch += automaticCadence)
            {
                int selected = -1;
                for (int i = 0; i < due.Length; i++)
                    if (due[i] <= launch && (selected < 0 || due[i] < due[selected])) selected = i;
                if (selected < 0) continue;
                var item = survivalSchedule[selected];
                queue.Add(new AutomaticDisasterSchedule.Entry
                {
                    id = item.prefab.name,
                    seed = random.Next(),
                    earliest = launch,
                    finiteWindow = item.continuous,
                    authored = true
                });
                due[selected] = item.continuous ? launch + automaticCadence :
                    item.repeatSeconds > 0 ? launch + item.repeatSeconds : float.PositiveInfinity;
            }
            return float.IsPositiveInfinity(first) ? end : Mathf.Max(elapsed, first);
        }

        float ScheduledWarningLead() => Mathf.Clamp(Rules.disasterWarningSeconds, 2,
            Rules.mode == GameModeKind.Survival ? 20 : 30);

        void OnAutomaticPhysicsChanged(HazardType type, Vector3 _)
        {
            if (scheduledWorld == null || scheduledWorld != Services.World ||
                !automaticSchedule.Started || !Authority || substitutesByType.Contains(type))
                return;

            // Live hazards can move the structure without changing its layout revision.
            ClearPreloadedHazard();
            if (automaticSchedule.Head is { payload: not null } head)
            {
                head.payload = null;
                automaticSchedule.PreparedHeadChanged();
            }
            WaitForQuietStructure(simulation.Elapsed);
        }

        void WaitForQuietStructure(float elapsed)
        {
            checkDebris = true;
            debrisIndex = 0;
            debrisSweepComplete = false;
            debrisBusyUntil = elapsed + debrisQuietSeconds;
        }

        void ObserveDebris(float elapsed)
        {
            if (!checkDebris || scheduledWorld?.Blocks == null) return;
            var bodies = scheduledWorld.Blocks;
            double deadline = Time.realtimeSinceStartupAsDouble + .00025;
            for (int inspected = 0; inspected < 96 && Time.realtimeSinceStartupAsDouble < deadline; inspected++)
            {
                if (debrisIndex >= bodies.Count)
                {
                    debrisIndex = 0;
                    debrisSweepComplete = true;
                    return;
                }
                var body = bodies[debrisIndex++];
                if (!body || !body.gameObject.activeInHierarchy || body.isKinematic || body.IsSleeping()) continue;
                if (body.linearVelocity.sqrMagnitude > 1 || body.angularVelocity.sqrMagnitude > 4)
                    debrisBusyUntil = elapsed + debrisQuietSeconds;
            }
        }

        bool CanStartAutomatic(AutomaticDisasterSchedule.Entry entry, bool heavy, float elapsed, float launchAt)
        {
            if (entry == null || !entry.authored && !EligibleAt(entry.id, launchAt) ||
                !automaticCatalog.TryGetValue(entry.id, out var prefab) || !prefab ||
                prefab.GetComponent<IHazard>() is not IMapHazard expected || !expected.TryValidate(scheduledWorld, out _))
                return false;
            if (heavy && (entry.parameters == null || entry.earliest > launchAt ||
                checkDebris && (!debrisSweepComplete || elapsed < debrisBusyUntil)))
                return false;
            if (heavy && prefab.GetComponent<IScheduledHazardPreparation>() != null &&
                (!PreloadedFor(entry) || Time.realtimeSinceStartupAsDouble - preloadedAt < PreparedLeadSeconds))
                return false;
            ReadActiveAutomaticHazards();
            int active = 0;
            foreach (var component in automaticHazards)
            {
                if (component is not IHazard hazard || !hazard.Active) continue;
                active++;
                if (hazard.Type == expected.Type || heavy && !substitutesByType.Contains(hazard.Type)) return false;
            }
            return active < Mathf.Clamp(Rules.maxConcurrentDisasters, 1, 4);
        }

        void ReadActiveAutomaticHazards()
        {
            automaticHazards.Clear();
            session.GetComponentsInChildren(false, automaticHazards);
        }

        bool AnyActivePhysicsHazard()
        {
            ReadActiveAutomaticHazards();
            foreach (var component in automaticHazards)
                if (component is IHazard hazard && hazard.Active && !substitutesByType.Contains(hazard.Type))
                    return true;
            return false;
        }

        bool PreloadedFor(AutomaticDisasterSchedule.Entry entry)
            => preloadedHazard && ReferenceEquals(preloadedEntry, entry) && entry.payload != null &&
                entry.payloadRevision == ((scheduledWorld as ISyncedWorld)?.Revision ?? 0) &&
                scheduledWorld != null && preloadedBounds.Equals(scheduledWorld.PlayableBounds);

        void ClearPreloadedHazard()
        {
            if (preloadedHazard) Destroy(preloadedHazard);
            preloadedHazard = null;
            preloadedEntry = null;
        }

        void PrepareAutomaticHead(float elapsed)
        {
            var head = automaticSchedule.Head;
            if (preloadedHazard && (head == null || !PreloadedFor(head))) ClearPreloadedHazard();
            if (head == null || automaticSchedule.Warning != null || !automaticCatalog.TryGetValue(head.id, out var prefab))
                return;
            if (head.parameters == null)
            {
                head.parameters = BuildModeDisasterValues(prefab);
                automaticSchedule.PreparedHeadChanged();
                if (head.finiteWindow)
                {
                    var parameters = DemoDisasters.Parameters(prefab);
                    for (int i = 0; i < parameters.Count; i++)
                        if (parameters[i].id == "duration")
                            head.parameters[i] = parameters[i].Clamp(30);
                }
            }
            if (prefab.GetComponent<IScheduledHazardPreparation>() is not { } plan) return;
            int revision = (scheduledWorld as ISyncedWorld)?.Revision ?? 0;
            if (PreloadedFor(head) || elapsed < nextPreparationAttempt) return;
            nextPreparationAttempt = elapsed + .5f;
            if (checkDebris && (!debrisSweepComplete || elapsed < debrisBusyUntil) || AnyActivePhysicsHazard()) return;
            if (head.payload != null)
            {
                head.payload = null;
                automaticSchedule.PreparedHeadChanged();
            }
            if (plan.TryPrepareLaunch(scheduledWorld, head.seed, head.parameters, out var payload) &&
                payload != null && payload.Length <= AutomaticDisasterSchedule.MaximumPayloadLength &&
                DemoDisasters.TryPreloadForMode(session, prefab, head.parameters, head.seed, payload, out var instance))
            {
                head.payload = payload;
                head.payloadRevision = revision;
                preloadedHazard = instance;
                preloadedEntry = head;
                preloadedBounds = scheduledWorld.PlayableBounds;
                preloadedAt = Time.realtimeSinceStartupAsDouble;
                automaticSchedule.PreparedHeadChanged();
            }
        }

        float nextPreparationAttempt;

        AutomaticDisasterSchedule.Entry ChooseAutomaticSubstitute(int seed, float elapsed, float launchAt)
        {
            if (MatchChoices.MapId == "mode-shrine-city") return null;
            var random = new System.Random(seed);
            AutomaticDisasterSchedule.Entry selected = null;
            double total = 0;
            foreach (var item in automaticCatalog)
            {
                if (!IsSubstitute(item.Key) || automaticWeights[item.Key] <= 0) continue;
                var entry = new AutomaticDisasterSchedule.Entry { id = item.Key, seed = seed, earliest = elapsed };
                if (!CanStartAutomatic(entry, false, elapsed, launchAt)) continue;
                float weight = automaticWeights[item.Key];
                total += weight;
                if (random.NextDouble() * total < weight) selected = entry;
            }
            if (selected != null) selected.parameters = BuildModeDisasterValues(automaticCatalog[selected.id]);
            return selected;
        }

        bool SendAutomaticHazard(AutomaticDisasterSchedule.Entry entry, bool heavy, float elapsed)
        {
            if (!CanStartAutomatic(entry, heavy, elapsed, elapsed)) return false;
            GameObject prepared = null;
            if (heavy && PreloadedFor(entry))
            {
                prepared = preloadedHazard;
                preloadedHazard = null;
                preloadedEntry = null;
            }
            if (!LaunchScheduled(entry.id, entry.parameters, entry.seed, entry.payload, prepared)) return false;
            if (heavy) WaitForQuietStructure(elapsed);
            return true;
        }

        void TickAutomaticSchedule(float elapsed)
        {
            if (scheduleRestoredWithoutPlan || Services.World == null) return;
            if (!automaticSchedule.Started) StartAutomaticSchedule(elapsed);
            if (scheduledWorld == null)
            {
                scheduledWorld = Services.World;
                ReadAutomaticCatalog(scheduledWorld);
            }
            if (scheduledWorld != Services.World)
            {
                ResetAutomaticSchedule();
                return;
            }
            if (automaticSchedule.Head == null && automaticSchedule.Warning == null) return;
            ObserveDebris(elapsed);
            PrepareAutomaticHead(elapsed);
            if (automaticSchedule.WarningIn(elapsed) > 0 || automaticSchedule.NextIn(elapsed) > 0) return;
            float lead = ScheduledWarningLead();
            if (automaticSchedule.Tick(elapsed, lead,
                entry => CanStartAutomatic(entry, true, elapsed, elapsed + lead),
                seed => ChooseAutomaticSubstitute(seed, elapsed, elapsed + lead),
                (entry, heavy) => SendAutomaticHazard(entry, heavy, elapsed)))
                GameEvents.RaiseEmoted(gameObject, "DisasterWarning");
        }

        internal string CaptureAutomaticDisasterSchedule() => UseAutomaticSchedule ? automaticSchedule.Capture() : "";

        internal void RestoreAutomaticDisasterSchedule(string state)
        {
            ResetAutomaticSchedule();
            if (!UseAutomaticSchedule) return;
            if (!automaticSchedule.Restore(state, simulation.Elapsed))
            {
                scheduleRestoredWithoutPlan = true;
                return;
            }
            scheduledWorld = Services.World;
            if (scheduledWorld != null) ReadAutomaticCatalog(scheduledWorld);
            WaitForQuietStructure(simulation.Elapsed);
        }
    }
}
