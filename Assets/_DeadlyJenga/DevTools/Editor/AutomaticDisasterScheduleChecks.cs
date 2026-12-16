using System;
using System.Collections.Generic;
using System.IO;
using DeadlyJenga.Modes;

namespace DeadlyJenga.DevTools.Editor
{
    public static class AutomaticDisasterScheduleChecks
    {
        public static void Run()
        {
            var report = new List<string>();
            Check(report, "repeatable warning and dispatch identity", RepeatableTimeline);
            Check(report, "substitution and silence preserve the queued heavy", SubstitutionAndSilence);
            Check(report, "failed launch retains the announced heavy", FailedLaunch);
            Check(report, "clear and reset remove all previous state", ClearAndReset);
            Check(report, "configured cadence survives a saved authority handoff", ConfiguredCadence);
            Check(report, "migration guards against replay and preserves the queued heavy", ConservativeRestore);
            File.WriteAllLines(ProjectPath.Report("AutomaticDisasterSchedule.txt"), report);
            foreach (string result in report)
                UnityEngine.Debug.Log(result);
            bool failed = report.Exists(result => result.StartsWith("FAIL", StringComparison.Ordinal));
#if UNITY_EDITOR
            int code = failed ? 2 : 0;
            if (UnityEditor.SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return;
            }
            if (UnityEngine.Application.isBatchMode)
            {
                UnityEditor.EditorApplication.Exit(code);
                return;
            }
#endif
            if (failed) throw new InvalidOperationException("Automatic disaster scheduler checks failed.");
        }

        static void ConfiguredCadence()
        {
            var schedule = new AutomaticDisasterSchedule();
            var head = Entry("Earthquake", 13, 10);
            schedule.Reset(7, new[] { head }, 10, 40);
            Need(!schedule.Tick(10, 5, _ => false, Silent, UnexpectedLaunch), "Busy slot should defer.");
            Need(schedule.Head == head && schedule.NextIn(10) == 40, "The configured retry cadence must keep the head.");
            var restored = new AutomaticDisasterSchedule();
            Need(restored.Restore(schedule.Capture(), 12), "Custom cadence checkpoint must restore.");
            Need(restored.NextIn(12) == 40, "Restore must use the captured cadence for the safety delay.");
            Need(!restored.Tick(51, 5, Ready, Silent, UnexpectedLaunch), "Restored slot opened early.");
            Need(restored.Tick(52, 5, Ready, Silent, UnexpectedLaunch), "Configured slot did not open on time.");
            Need(AutomaticDisasterSchedule.NormalizeCadence(30) == 30 &&
                AutomaticDisasterSchedule.NormalizeCadence(float.NaN) == 60 &&
                AutomaticDisasterSchedule.NormalizeCadence(1) == 35 &&
                AutomaticDisasterSchedule.NormalizeCadence(400) == 180, "Cadence bounds must reject unsafe settings.");
        }

        static void Check(List<string> report, string title, Action run)
        {
            try
            {
                run();
                report.Add("PASS " + title);
            }
            catch (Exception exception)
            {
                report.Add("FAIL " + title + " (" + exception.Message + ")");
            }
        }

        static AutomaticDisasterSchedule.Entry Entry(string id, int seed, float earliest, params float[] parameters)
        {
            return new AutomaticDisasterSchedule.Entry
            {
                id = id,
                seed = seed,
                earliest = earliest,
                parameters = parameters
            };
        }

        static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static bool Ready(AutomaticDisasterSchedule.Entry entry) => true;
        static AutomaticDisasterSchedule.Entry Silent(int seed) => null;
        static bool UnexpectedLaunch(AutomaticDisasterSchedule.Entry entry, bool heavy)
        {
            throw new InvalidOperationException("Unexpected launch " + entry.id);
        }

        static void Same(AutomaticDisasterSchedule.Entry actual, AutomaticDisasterSchedule.Entry expected)
        {
            Need(actual != null && actual.id == expected.id && actual.seed == expected.seed &&
                actual.earliest == expected.earliest, "Entry identity or timing changed.");
            Need(actual.parameters != null && actual.parameters.Length == expected.parameters.Length,
                "Entry parameters were lost.");
            for (int i = 0; i < expected.parameters.Length; i++)
                Need(actual.parameters[i] == expected.parameters[i], "Entry parameters changed.");
        }

        static void RepeatableTimeline()
        {
            var head = Entry("Earthquake", 17, 12, 0.8f, 12);
            var tail = Entry("Tornado", 58, 70, 3, 7);
            int firstSubstituteSeed = 0;
            var schedule = new AutomaticDisasterSchedule();
            for (int replay = 0; replay < 2; replay++)
            {
                int substitutes = 0;
                int launches = 0;
                schedule.Reset(1043, new[] { head, tail }, 12);
                var fallback = Entry("Icey", 0, 0, 5);
                bool warned = schedule.Tick(12, 5, _ => false, seed =>
                {
                    if (replay == 0) firstSubstituteSeed = seed;
                    Need(seed == firstSubstituteSeed, "Same match seed chose a different substitute seed.");
                    fallback.seed = seed;
                    substitutes++;
                    return fallback;
                }, UnexpectedLaunch);
                Need(warned && substitutes == 1, "One substitute warning was expected.");
                Same(schedule.Warning, fallback);
                Need(schedule.WarningIn(13) == 4, "Countdown differed from announced due time.");
                Need(!schedule.Tick(16, 5, Ready, Silent, UnexpectedLaunch), "Warning repeated before launch.");
                Need(!schedule.Tick(17, 5, Ready, Silent, (actual, heavy) =>
                {
                    Same(actual, fallback);
                    Need(!heavy, "Warned substitute was promoted to a heavy.");
                    launches++;
                    return true;
                }), "Launch emitted a second warning.");
                Same(schedule.Head, head);
                Need(schedule.Warning == null && launches == 1, "Warning lingered or launched more than once.");
                Need(schedule.Tick(72, 5, Ready, Silent, UnexpectedLaunch), "Retained head did not warn next.");
                Same(schedule.Warning, head);
                Need(!schedule.Tick(77, 5, _ => false, Silent, (actual, heavy) =>
                {
                    Same(actual, head);
                    Need(heavy, "Warned heavy lost its identity.");
                    return true;
                }), "Heavy launch emitted a second warning.");
                Same(schedule.Head, tail);
            }
        }

        static void SubstitutionAndSilence()
        {
            var head = Entry("Tsunami", 4, 100, 5);
            var schedule = new AutomaticDisasterSchedule();
            schedule.Reset(52, new[] { head }, 10);
            Need(!schedule.Tick(9, 4, Ready, _ => throw new InvalidOperationException("Early slot"), UnexpectedLaunch),
                "Slot opened too early.");
            Need(!schedule.Tick(10, 4, _ => throw new InvalidOperationException("Head earliest was bypassed"),
                Silent, UnexpectedLaunch), "A silent slot announced a warning.");
            Same(schedule.Head, head);
            Need(schedule.Warning == null && schedule.NextIn(10) == 60, "Silence did not advance the cadence.");
            Need(!schedule.Tick(69, 4, Ready, Silent, UnexpectedLaunch), "Cadence opened early.");
            Need(schedule.Tick(205, 4, Ready, Silent, UnexpectedLaunch), "Eligible retained head did not warn.");
            Same(schedule.Warning, head);
            Need(!schedule.Tick(205, 4, Ready, Silent, UnexpectedLaunch), "Skipped slots emitted catch-up warnings.");
            schedule.Tick(209, 4, Ready, Silent, (_, heavy) => heavy);
            Need(schedule.Head == null && schedule.Warning == null, "Completed plan left live scheduler state.");
        }

        static void FailedLaunch()
        {
            var head = Entry("Tornado", 8, 0, 4);
            var schedule = new AutomaticDisasterSchedule();
            schedule.Reset(331, new[] { head }, 12);
            Need(schedule.Tick(12, 5, Ready, Silent, UnexpectedLaunch), "Heavy did not warn.");
            int attempts = 0;
            Need(!schedule.Tick(17, 5, Ready, Silent, (actual, heavy) =>
            {
                Same(actual, head);
                Need(heavy, "Failed launch callback received a substitute.");
                attempts++;
                return false;
            }), "Failed launch emitted a second warning.");
            Same(schedule.Head, head);
            Need(attempts == 1 && schedule.Warning == null, "Failed launch looped or kept a stale warning.");
            Need(!schedule.Tick(18, 5, Ready, Silent, UnexpectedLaunch), "Failed launch retried immediately.");
            Need(schedule.Tick(72, 5, Ready, Silent, UnexpectedLaunch), "Failed heavy did not get a later slot.");
            Same(schedule.Warning, head);
        }

        static void ClearAndReset()
        {
            var old = Entry("Tsunami", 4, 0, 5);
            var next = Entry("Earthquake", 5, 0, 7);
            var schedule = new AutomaticDisasterSchedule();
            schedule.Reset(72, new[] { old }, 20);
            schedule.Tick(20, 4, Ready, Silent, UnexpectedLaunch);
            schedule.Clear();
            Need(!schedule.Started && schedule.Head == null && schedule.Warning == null && schedule.Capture() == "",
                "Clear retained a match's state.");
            Need(!schedule.Tick(200, 4, Ready, Silent, UnexpectedLaunch), "Cleared plan still advanced.");
            schedule.Reset(73, new[] { next }, 2);
            Same(schedule.Head, next);
            Need(schedule.Warning == null && schedule.NextIn(0) == 2, "Reset inherited the previous warning or clock.");
            Need(schedule.Tick(2, 2, Ready, Silent, UnexpectedLaunch), "Reset plan did not warn at its own time.");
            Same(schedule.Warning, next);
        }

        static void ConservativeRestore()
        {
            var head = Entry("Tornado", 8, 0, 4, 2);
            var tail = Entry("Earthquake", 5, 0, 0.5f, 6);
            var oldHost = new AutomaticDisasterSchedule();
            var newHost = new AutomaticDisasterSchedule();
            oldHost.Reset(6, new[] { head, tail }, 12);
            oldHost.Tick(12, 5, _ => false, seed => Entry("Icey", seed, 0, 4), UnexpectedLaunch);
            Need(newHost.Restore(oldHost.Capture(), 20), "Substitute snapshot could not restore.");
            Same(newHost.Head, head);
            Need(newHost.Warning == null && newHost.NextIn(20) == 60, "Restored substitute warning may replay.");
            Need(!newHost.Tick(79, 5, Ready, Silent, UnexpectedLaunch), "Restoration guard allowed an early slot.");
            Need(newHost.Tick(80, 5, Ready, Silent, UnexpectedLaunch), "Original queued heavy was lost on migration.");
            Same(newHost.Warning, head);

            Need(oldHost.Restore(newHost.Capture(), 82), "Heavy snapshot could not restore.");
            Same(oldHost.Head, tail);
            Need(oldHost.Warning == null && oldHost.NextIn(82) == 60,
                "Might replay a heavy whose launch acknowledgement was lost.");
            Need(!oldHost.Restore("{invalid", 90) && !oldHost.Started,
                "Invalid snapshots must fail closed.");
        }
    }
}
