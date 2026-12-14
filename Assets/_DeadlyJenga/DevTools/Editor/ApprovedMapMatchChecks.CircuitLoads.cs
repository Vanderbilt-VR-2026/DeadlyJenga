using System;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        sealed class CircuitLoadWitness : IDisposable
        {
            // TidalCircuitMap.Layout uses this same velocity change to unseat a member.
            const float ReleaseThreshold = 4f;
            const int MaximumSeconds = 72;

            sealed class Recipient
            {
                public Rigidbody body;
                public string name;
                public bool bearing;
                public bool seatedAtStart;
                public int pushes;
                public int atReleaseThreshold;
                public float largest;
                public double peakAt;
            }

            readonly Dictionary<GameObject, Recipient> recipients = new();
            readonly int[] pushesBySecond = new int[MaximumSeconds];
            readonly float[] peaksBySecond = new float[MaximumSeconds];
            string phase;
            double startedAt;

            public CircuitLoadWitness(TidalCircuitMap world)
            {
                foreach (var body in world.Blocks)
                {
                    if (!body || !body.TryGetComponent<TidalCircuitPiece>(out _)) continue;
                    string name = body.gameObject.name;
                    recipients.Add(body.gameObject,
                        new Recipient { body = body, name = name, bearing = NamedBearing(name) });
                }
                GameEvents.Pushed += OnPushed;
            }

            static bool NamedBearing(string name) =>
                name == "Right crossover pier post" || name == "Sweeper axle" ||
                name.StartsWith("Drum bearing ", StringComparison.Ordinal) ||
                name.StartsWith("Teeter cradle ", StringComparison.Ordinal) ||
                name.StartsWith("Tipping ramp cradle ", StringComparison.Ordinal);

            public void Begin(string label)
            {
                foreach (var recipient in recipients.Values)
                {
                    recipient.seatedAtStart = recipient.body && recipient.body.isKinematic;
                    recipient.pushes = recipient.atReleaseThreshold = 0;
                    recipient.largest = 0;
                    recipient.peakAt = 0;
                }
                Array.Clear(pushesBySecond, 0, pushesBySecond.Length);
                Array.Clear(peaksBySecond, 0, peaksBySecond.Length);
                startedAt = Time.fixedTimeAsDouble;
                phase = label;
            }

            void OnPushed(GameObject recipient, Vector3 force)
            {
                if (phase == null || !recipient || !recipients.TryGetValue(recipient, out var entry)) return;
                float magnitude = force.magnitude;
                if (!(magnitude > 0) || float.IsInfinity(magnitude)) return;

                double elapsed = Math.Max(0, Time.fixedTimeAsDouble - startedAt);
                int second = Mathf.Min((int)elapsed, MaximumSeconds - 1);
                pushesBySecond[second]++;
                peaksBySecond[second] = Mathf.Max(peaksBySecond[second], magnitude);
                entry.pushes++;
                if (magnitude >= ReleaseThreshold) entry.atReleaseThreshold++;
                if (magnitude <= entry.largest) return;
                entry.largest = magnitude;
                entry.peakAt = elapsed;
            }

            public void End()
            {
                if (phase == null) return;
                string label = phase;
                phase = null;
                double elapsed = Time.fixedTimeAsDouble - startedAt;
                int hit = 0, seatedThreshold = 0, released = 0, bearingCount = 0;
                foreach (var entry in recipients.Values)
                {
                    if (entry.pushes > 0) hit++;
                    if (entry.seatedAtStart && entry.atReleaseThreshold > 0) seatedThreshold++;
                    if (Released(entry)) released++;
                    if (entry.bearing) bearingCount++;
                }
                Note($"CIRCUIT LOAD {label} fixed={elapsed:F2}s recipients={hit}/{recipients.Count} " +
                    $"pushEvents={pushesBySecond.Sum()} peak={peaksBySecond.Max():F3}m/s " +
                    $"seatedAtStartWithThresholdPush={seatedThreshold} releasedSinceWindowStart={released} " +
                    $"namedBearingInventory={bearingCount}");
                foreach (var entry in recipients.Values.Where(entry => entry.bearing).OrderBy(entry => entry.name))
                    Note($"CIRCUIT BEARING {label} name=\"{entry.name}\" seatedAtStart={entry.seatedAtStart} " +
                        $"pushes={entry.pushes} peak={entry.largest:F3}m/s atFixedOffset={entry.peakAt:F2}s " +
                        $"thresholdPushes={entry.atReleaseThreshold} released={Released(entry)}");
                var timeline = string.Join(" ", Enumerable.Range(0, MaximumSeconds).Where(i => pushesBySecond[i] > 0)
                    .Select(i => $"{i}s={pushesBySecond[i]}/{peaksBySecond[i]:F3}m/s"));
                Note($"CIRCUIT LOAD BY FIXED SECOND {label} pushes/peak [{timeline}]");
            }

            public int ReleasedBearings => recipients.Values.Count(entry => entry.bearing && Released(entry));

            static bool Released(Recipient entry) =>
                entry.seatedAtStart && entry.body && !entry.body.isKinematic;

            public void Dispose()
            {
                GameEvents.Pushed -= OnPushed;
                End();
            }
        }
    }
}
