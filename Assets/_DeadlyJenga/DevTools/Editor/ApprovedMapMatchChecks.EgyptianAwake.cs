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
        const string EgyptianAwake = "egyptian-awake";
        public static void RunEgyptianUntouchedAwake() => Start("mode-sphinx-junction::" + EgyptianAwake);

        static IEnumerator ObserveEgyptianAwake(CastlePlaySession session, IslandRoomConnection room)
        {
            if (!Check(Services.World is SphinxJunctionMap && session.HasWorldAuthority && !room.Connected &&
                       session.SurvivorBots.Count == 0 && !session.Modes.Rules.automaticDisasters,
                       "local Egyptian Cowboy Demo has no bots or automatic hazards")) yield break;
            var map = (SphinxJunctionMap)Services.World;
            var bodies = map.Blocks.Where(body => body).ToArray();
            var indices = new Dictionary<Rigidbody, int>();
            var roots = new int[bodies.Length];
            for (int i = 0; i < bodies.Length; i++)
            {
                indices.Add(bodies[i], i);
                roots[i] = i;
            }

            int Root(int index)
            {
                while (roots[index] != index)
                {
                    roots[index] = roots[roots[index]];
                    index = roots[index];
                }
                return index;
            }

            // Group by initial authored dynamic joint links. This is not the engine contact graph.
            var joints = map.GetComponentsInChildren<Joint>();
            foreach (var joint in joints)
                if (joint.connectedBody && !joint.connectedBody.isKinematic &&
                    joint.TryGetComponent<Rigidbody>(out var body) && !body.isKinematic &&
                    indices.TryGetValue(body, out int from) && indices.TryGetValue(joint.connectedBody, out int to))
                    roots[Root(to)] = Root(from);
            var groups = Enumerable.Range(0, bodies.Length).GroupBy(Root)
                .OrderByDescending(group => group.Count()).Select(group => group.ToArray()).ToArray();
            int large = Array.FindIndex(groups, group => group.Length == 1);
            if (large < 0) large = groups.Length;
            var reported = groups.Take(large).Append(groups.Skip(large).SelectMany(group => group).ToArray()).ToArray();
            var train = bodies.FirstOrDefault(body => body.name == "Copper Canyon locomotive");
            if (!Check(train && train.isKinematic && joints.Length > 0, "stock locomotive and authored joints are present")) yield break;
            Note($"AWAKE inventory bodies={bodies.Length} joints={joints.Length} groups={groups.Length} linkedGroups={large}");
            for (int i = 0; i < large; i++)
                Note($"AWAKE group={i} bodies={reported[i].Length} first={bodies[reported[i][0]].name}");
            Note($"AWAKE group={large} singletonBodies={reported[large].Length}");

            float start = Time.fixedTime, nextSample = start;
            double deadline = Time.realtimeSinceStartupAsDouble + 240;
            var fixedStep = new WaitForFixedUpdate();
            var previous = new bool[bodies.Length];
            Vector3 previousTrain = train.position;
            float previousSample = start, still = 0, longestStill = 0;
            bool moved = false;
            var summaries = new List<string>(reported.Length);
            while (session && session.Modes.Frame?.phase == RoundPhase.Playing && train &&
                   Time.realtimeSinceStartupAsDouble < deadline)
            {
                float now = Time.fixedTime;
                if (now >= nextSample)
                {
                    float railTravel = Vector3.Distance(previousTrain, train.position);
                    moved |= railTravel > .01f;
                    still = railTravel <= .01f ? still + now - previousSample : 0f;
                    longestStill = Mathf.Max(longestStill, still);
                    previousTrain = train.position;
                    previousSample = now;
                    nextSample = now + .5f;
                    summaries.Clear();
                    for (int g = 0; g < reported.Length; g++)
                    {
                        int awake = 0, woke = 0, slept = 0, moving = 0;
                        float maxSpeed = 0, maxSpin = 0;
                        foreach (int i in reported[g])
                        {
                            var body = bodies[i];
                            bool active = body && body.gameObject.activeInHierarchy && !body.isKinematic;
                            bool isAwake = active && !body.IsSleeping();
                            if (isAwake)
                            {
                                awake++;
                                float speed = body.linearVelocity.magnitude, spin = body.angularVelocity.magnitude;
                                if (speed > .02f || spin > .05f) moving++;
                                maxSpeed = Mathf.Max(maxSpeed, speed);
                                maxSpin = Mathf.Max(maxSpin, spin);
                            }
                            if (now > start && isAwake != previous[i])
                            {
                                if (isAwake) woke++;
                                else slept++;
                            }
                            previous[i] = isAwake;
                        }
                        summaries.Add($"{g}:{awake}/{woke}/{slept}/{moving}/{maxSpeed:F3}/{maxSpin:F3}");
                    }
                    Note($"AWAKE t={now-start:F2} railTravel={railTravel:F3} railStill={still:F2} " +
                         $"rail={train.position.ToString("F2")} joints={joints.Count(joint => joint)} " +
                         $"groups(awake/woke/ceasedAwake/moving/maxMps/maxRadPerSec)={string.Join(" ", summaries)}");
                    if (now - start >= 45f) break;
                }
                yield return fixedStep;
            }
            Check(Time.fixedTime - start >= 45f && moved, $"45 simulated seconds observed with rail departure and longest observed stop {longestStill:F2}s");
        }
    }
}
