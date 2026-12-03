using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastleBots;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcScaleChecks
    {
        // Independently surveyed Walled Castle foundation paths, each five or six directed links.
        static readonly (Vector3 start, Vector3 end)[] FloorRoutes = {
            (new(-24.5417f,0,-37.375f), new(-29.7083f,0,-27.625f)),
            (new(19.375f,0,-37.375f), new(29.7083f,0,-30.875f)),
            (new(-16.7917f,0,-27.625f), new(-9.0417f,0,-21.125f)),
            (new(11.625f,0,-27.625f), new(19.375f,0,-21.125f)),
            (new(1.2917f,0,-21.125f), new(11.625f,0,-14.625f)),
            (new(-21.9583f,0,-17.875f), new(-11.625f,0,-11.375f)),
            (new(21.9583f,0,-11.375f), new(16.7917f,0,-1.625f)),
            (new(-21.9583f,0,-4.875f), new(-14.2083f,0,1.625f))
        };

        static IEnumerator CheckFloorCrowd()
        {
            UnityEngine.Random.InitState(Seed);
            session.SurvivorBots.AutoFill = false;
            session.SurvivorBots.Clear();
            foreach (var route in FloorRoutes) session.SurvivorBots.SpawnOne();
            MatchRuntime.Current.StartRound();
            yield return null;
            var actors = session.Bots().Bots.ToArray();
            if (actors.Length != FloorRoutes.Length) throw new InvalidOperationException("Missing floor route actors.");
            var ends = new Collider[actors.Length];
            var dwell = new float[actors.Length];
            var best = new float[actors.Length];
            var reached = new bool[actors.Length];
            var direct = new bool[actors.Length];
            for (int i = 0; i < actors.Length; i++)
            {
                var route = FloorRoutes[i];
                var motor = actors[i].Motor;
                if (!CastleBotNavigation.Landing(motor, route.start, out var start) ||
                    !CastleBotNavigation.Landing(motor, route.end, out var end) ||
                    start.collider.name != "Fixed Foundation" || end.collider != start.collider)
                    throw new InvalidOperationException("Survey geometry changed for route " + i);
                direct[i] = CastleBotNavigation.Walkable(motor, start.point, end.point);
                ends[i] = end.collider;
                motor.Place(start.point + Vector3.up * .06f, Quaternion.identity);
                actors[i].SetJourneyDestination(start.point, 30);
                best[i] = float.PositiveInfinity;
            }
            float settle = Time.time + 3;
            while (Time.time < settle) yield return null;
            var frames = new List<(int frame, bool traveling, double wall, long work, int edges)>(4096);
            using var work = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "DJ.Bot.FloorSearch", 4096,
                ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.StartImmediately);
            int samples = 0;
            for (int phase = 0; phase < 2; phase++)
            {
                bool traveling = phase == 1;
                for (int i = 0; i < actors.Length; i++)
                {
                    var position = actors[i].transform.position;
                    if (!actors[i].Motor.Grounded || actors[i].Motor.StandingSurface != ends[i] ||
                        Vector3.Distance(position, FloorRoutes[i].start) > .2f)
                        throw new InvalidOperationException($"Actor {i} missed its declared origin at {position:F3}.");
                    if (traveling) actors[i].SetJourneyDestination(FloorRoutes[i].end, 25);
                }
                float started = Time.time;
                double previous = Time.realtimeSinceStartupAsDouble;
                while (Time.time - started < (traveling ? 20 : 5))
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    int count = work.Valid ? work.Count : 0;
                    frames.Add((Time.frameCount, traveling, (now - previous) * 1000,
                        count > samples ? work.LastValue : -1, BotPlanningBudget.EdgesUsed));
                    samples = count;
                    previous = now;
                    if (!traveling) continue;
                    for (int i = 0; i < actors.Length; i++)
                    {
                        float distance = Vector3.Distance(actors[i].transform.position, FloorRoutes[i].end);
                        best[i] = Mathf.Min(best[i], distance);
                        if (!actors[i].Motor.Alive || !actors[i].Motor.Grounded ||
                            actors[i].Motor.StandingSurface != ends[i] || distance > .14f) dwell[i] = 0;
                        else if (dwell[i] == 0) dwell[i] = Time.time;
                        else if (Time.time - dwell[i] >= .2f) reached[i] = true;
                    }
                }
            }
            using (var file = new StreamWriter(NpcFixtureEvidence.Output(Evidence, "FloorRouteFrames.csv")))
            {
                file.WriteLine("frame,traveling,interval_ms,floor_search_ns,global_edges");
                foreach (var row in frames) file.WriteLine(FormattableString.Invariant(
                    $"{row.frame},{row.traveling},{row.wall:F3},{row.work},{row.edges}"));
            }
            for (int i = 0; i < actors.Length; i++)
                File.AppendAllText(Report, $"Floor route {i} from={FloorRoutes[i].start:F3} to={FloorRoutes[i].end:F3} direct={direct[i]} stableArrival={reached[i]} closest={best[i]:F3} final={actors[i].transform.position:F3} intention={actors[i].Intent}\n");
            if (reached.Any(ok => !ok) || !frames.Any(row => row.traveling && row.work > 0))
                throw new InvalidOperationException("Missing stable arrival or floor search CPU witness. See route and frame records.");
        }
    }
}
