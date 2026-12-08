using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        const string ScheduledSurvival = "scheduled-survival";
        const int ScheduledRoundSeconds = 150;

        public static void RunScheduledSurvivalCastle() => Start("mode-walled-castle:survival:" + ScheduledSurvival);
        public static void RunScheduledSurvivalPileup() => Start("block-spires:survival:" + ScheduledSurvival);

        static string ScheduledHazardKey(string name) => string.IsNullOrEmpty(name)
            ? ""
            : new string(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        static bool ScheduledHazardIsHeavy(string id) => id != "" && id != "acidrain" && id != "poweroutage";

        static IEnumerator CheckScheduledSurvival(CastlePlaySession session, string map)
        {
            var runtime = session.Modes;
            var frame = runtime.Frame;
            if (!Check(session.HasWorldAuthority && frame.rules.mode == GameModeKind.Survival &&
                frame.rules.automaticDisasters && frame.rules.roundSeconds >= ScheduledRoundSeconds &&
                MapDisasterProfile.AutomaticTier == MapDisasterTier.Low && frame.elapsed < 5 &&
                MatchSetup.MapId == map && Services.World != null,
                "Real local Development lobby to Game Survival with automatic Low disasters and live map authority"))
                yield break;

            var warningTypes = DemoDisasters.Prefabs.Where(prefab => prefab)
                .ToDictionary(prefab => prefab.name, prefab => ScheduledHazardKey(DemoDisasters.Label(prefab)),
                    StringComparer.Ordinal);
            var activeHeavy = new HashSet<string>(StringComparer.Ordinal);
            var running = new HashSet<string>(StringComparer.Ordinal);
            int warnings = 0, silences = 0, started = 0, ended = 0, maxHeavy = 0;
            string previousWarning = "", pendingWarning = "";
            float previousNext = 0;
            float lastSlot = float.NegativeInfinity;

            void ObserveWarning()
            {
                var current = runtime.Frame;
                string warning = warningTypes.TryGetValue(current.disasterWarning ?? "", out string type)
                    ? type : ScheduledHazardKey(current.disasterWarning);
                if (warning != "" && warning != previousWarning)
                {
                    pendingWarning = warning;
                    warnings++;
                    lastSlot = current.elapsed;
                    Note($"SCHEDULE warning={warning} elapsed={lastSlot:F3}s remaining={current.disasterWarningRemaining:F3}s");
                }
                if (warning == "" && previousWarning == "" && previousNext < 3 && current.disasterNextIn > 45)
                {
                    silences++;
                    lastSlot = current.elapsed;
                    Note($"SCHEDULE silent slot elapsed={lastSlot:F3}s next={current.disasterNextIn:F3}s");
                }
                previousWarning = warning;
                previousNext = current.disasterNextIn;
            }

            void Started(HazardType type, Vector3 position)
            {
                string id = ScheduledHazardKey(type ? type.name : "");
                ObserveWarning();
                Check(id != "" && id == pendingWarning,
                    $"Scheduled start matches latest warning | hazard={id}, warning={pendingWarning}, elapsed={runtime.Frame.elapsed:F3}s");
                pendingWarning = "";
                Check(running.Add(id), $"No duplicate active instance of {id}");
                started++;
                if (ScheduledHazardIsHeavy(id)) activeHeavy.Add(id);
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
                $" tier={MapDisasterProfile.AutomaticTier} initialElapsed={frame.elapsed:F3}s");
            GameEvents.HazardStarted += Started;
            GameEvents.HazardEnded += Ended;
            try
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 540;
                while (runtime.Frame.phase == RoundPhase.Playing && runtime.Frame.elapsed < 145 &&
                    Time.realtimeSinceStartupAsDouble < deadline)
                {
                    ObserveWarning();
                    if (warnings + silences >= 2 && started > 0 && ended > 0 &&
                        runtime.Frame.elapsed >= Math.Max(85, lastSlot + 20))
                        break;
                    yield return null;
                }
                frame = runtime.Frame;
                Check(warnings + silences >= 2 && frame.elapsed >= 80,
                    $"Two natural slot attempts observed | warnings={warnings}, silence={silences}, elapsed={frame.elapsed:F3}s");
                Check(started > 0 && ended > 0, $"Observed actual disaster start and end | started={started}, ended={ended}");
                Check(maxHeavy <= 1, $"Automatic Survival never stacked heavy disasters (max={maxHeavy})");
            }
            finally
            {
                GameEvents.HazardStarted -= Started;
                GameEvents.HazardEnded -= Ended;
            }
        }
    }
}
