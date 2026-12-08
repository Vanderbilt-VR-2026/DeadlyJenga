#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CrossProcessSmoke
    {
        const string ScheduledObservationOption = "--dj-scheduled-observation-map=";

        static string ScheduledObservationMap => Environment.GetCommandLineArgs()
            .FirstOrDefault(arg => arg.StartsWith(ScheduledObservationOption, StringComparison.Ordinal))
            ?.Substring(ScheduledObservationOption.Length);

        sealed class ScheduledDisasterObserver : IDisposable
        {
            readonly CrossProcessSmoke test;
            readonly CastlePlaySession game;
            readonly string path;
            readonly bool host;
            readonly Dictionary<string, string> hazardTypes = new(StringComparer.Ordinal);
            readonly HashSet<string> active = new(StringComparer.Ordinal);
            readonly HashSet<string> hostHeavy = new(StringComparer.Ordinal);
            readonly HashSet<string> warned = new(StringComparer.Ordinal);
            readonly HashSet<string> observed = new(StringComparer.Ordinal);
            readonly HashSet<string> missingWarning = new(StringComparer.Ordinal);
            string previousWarning;
            string pendingWarning;
            double sampleAfter;
            int warningCount;
            int silentSlots;
            float previousNext;
            int maxHeavy;
            readonly float admittedAt;

            internal ScheduledDisasterObserver(CrossProcessSmoke test, CastlePlaySession game, bool host)
            {
                this.test = test;
                this.game = game;
                this.host = host;
                foreach (var prefab in DemoDisasters.Prefabs)
                    if (prefab) hazardTypes[Key(prefab.name)] = Key(DemoDisasters.Label(prefab));
                var frame = game.Modes.Frame;
                admittedAt = frame.elapsed;
                test.Require(MatchSetup.MapId == ScheduledObservationMap && MatchSetup.ModeId == "survival" &&
                    frame.rules.mode == GameModeKind.Survival && frame.rules.automaticDisasters &&
                    MapDisasterProfile.AutomaticTier == MapDisasterTier.Low && Services.World != null,
                    "Scheduled qualifier: exact managed map, Survival, automatic disasters, Low tier and loaded map");
                path = test.Mark(test.role + "-scheduled-disasters.csv");
                File.WriteAllText(path, "elapsed_s,event,id,warning_s,next_s,active_ids\n");
                File.AppendAllText(test.Report, $"SCHEDULE MAP {MatchSetup.MapId} {Services.World.GetType().FullName}" +
                    $" tier={MapDisasterProfile.AutomaticTier} observerElapsed={admittedAt:F2}\n");
                if (host)
                {
                    GameEvents.HazardStarted += Started;
                    GameEvents.HazardEnded += Ended;
                }
                Sample();
            }

            static string Key(string label) => string.IsNullOrEmpty(label)
                ? ""
                : new string(label.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

            string ObservedKey(string source)
            {
                string key = Key(source);
                return hazardTypes.TryGetValue(key, out string type) ? type : key;
            }

            static bool IsStructural(string id) => id != "" && id != "acidrain" && id != "poweroutage";

            string RememberWarning(MatchFrame frame)
            {
                string warning = ObservedKey(frame.disasterWarning);
                if (warning == "" && previousWarning == "" && previousNext < 3 && frame.disasterNextIn > 45)
                {
                    silentSlots++;
                    Record("silent-slot", "", frame);
                }
                previousNext = frame.disasterNextIn;
                if (warning != previousWarning)
                {
                    previousWarning = warning;
                    if (warning != "")
                    {
                        warningCount++;
                        warned.Add(warning);
                        pendingWarning = warning;
                        Record("warning", warning, frame);
                    }
                }
                return warning;
            }

            void Started(HazardType type, Vector3 position)
            {
                string id = Key(type ? type.name : "");
                var frame = game.Modes.Frame;
                RememberWarning(frame);
                if (pendingWarning != id) missingWarning.Add(id);
                pendingWarning = null;
                if (IsStructural(id)) hostHeavy.Add(id);
                maxHeavy = Math.Max(maxHeavy, hostHeavy.Count);
                observed.Add(id);
                Record("host-start", id, frame);
            }

            void Ended(HazardType type, Vector3 position)
            {
                string id = Key(type ? type.name : "");
                hostHeavy.Remove(id);
                Record("host-end", id, game.Modes.Frame);
            }

            internal void Sample()
            {
                var frame = game.Modes.Frame;
                if (frame.phase != RoundPhase.Playing) return;
                RememberWarning(frame);
                double now = Time.realtimeSinceStartupAsDouble;
                if (now < sampleAfter) return;
                sampleAfter = now + .25;
                var current = new HashSet<string>(StringComparer.Ordinal);
                foreach (var source in DisasterStates.Active)
                {
                    var hazard = source.Capture();
                    if (hazard != null && !hazard.residualOnly && hazard.warning <= 0)
                        current.Add(ObservedKey(hazard.kind));
                }
                foreach (var wave in Tracked.Waves)
                    if (wave.Wave.active && wave.Wave.warningRemaining <= 0)
                        current.Add(ObservedKey("Tsunami"));
                if (current.SetEquals(active)) return;
                foreach (string id in current)
                {
                    if (active.Contains(id)) continue;
                    if (!host) observed.Add(id);
                    Record("state-start", id, frame);
                }
                foreach (string id in active)
                    if (!current.Contains(id)) Record("state-end", id, frame);
                active.Clear();
                active.UnionWith(current);
                Record("active-set", "", frame);
            }

            void Record(string action, string id, MatchFrame frame)
            {
                string elapsed = frame.elapsed.ToString("F3", CultureInfo.InvariantCulture);
                string warning = frame.disasterWarningRemaining.ToString("F3", CultureInfo.InvariantCulture);
                string next = frame.disasterNextIn.ToString("F3", CultureInfo.InvariantCulture);
                File.AppendAllText(path, $"{elapsed},{action},{id},{warning},{next}," +
                    string.Join("|", active.OrderBy(value => value, StringComparer.Ordinal)) + "\n");
            }

            internal void CheckCoverage()
            {
                int matched = observed.Count(warned.Contains);
                test.Require(warningCount + silentSlots >= 2 && matched >= 1,
                    $"Scheduled cadence observation: warnings={warningCount}, silent={silentSlots}, matched live={matched}, observer entry={admittedAt:F2}s");
                if (host)
                {
                    test.Require(maxHeavy <= 1, $"Host never had stacked structural disaster starts (max={maxHeavy})");
                    test.Require(missingWarning.Count == 0,
                        "Host disaster starts matched observed warning identities | missing=" + string.Join("|", missingWarning));
                }
                Record("results", "", game.Modes.Frame);
            }

            public void Dispose()
            {
                if (!host) return;
                GameEvents.HazardStarted -= Started;
                GameEvents.HazardEnded -= Ended;
            }
        }
    }
}
#endif
