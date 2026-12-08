using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DeadlyJenga.Core;
using UnityEngine;
using Unity.Profiling;

namespace DeadlyJenga.World.Hazards
{
    public abstract partial class BasicDisaster
    {
        const int MeteorPlanVersion = 2, MaxOrdinaryMeteorPayloadLength = 768, MaxMeteorSites = 1536;
        const int MaxMeteorPayloadLength = MaxOrdinaryMeteorPayloadLength + (MaxMeteorSites * 12 + 6 + 2) / 3 * 4;

        [Serializable]
        sealed class MeteorPlan
        {
            public int version, seed, revision;
            public string map, kind, sites;
            public Vector3 center, size;
            public float[] settings;
        }

        MeteorPlan preparedMeteors;
        Vector3[][] preparedMeteorSites;
        int preparedAttempt;

        protected bool PrepareMeteorLaunch(IWorldQuery map, int seed, float[] settings, out string payload)
        {
            payload = null;
            if (Active || !SupportsPreparedMeteors() || !TryValidate(map, out _) ||
                !ValidPreparedBounds(map.PlayableBounds) ||
                settings == null || settings.Length != Parameters.Count)
                return false;

            var bounds = map.PlayableBounds;
            var normalized = new float[settings.Length];
            for (int i = 0; i < settings.Length; i++)
            {
                if (!float.IsFinite(settings[i])) return false;
                normalized[i] = Parameters[i].Clamp(settings[i]);
            }

            var plan = new MeteorPlan
            {
                version = MeteorPlanVersion, seed = seed, revision = RevisionOf(map),
                map = MatchChoices.MapId, kind = Kind, center = bounds.center, size = bounds.size,
                settings = normalized
            };
            if (UsesPreparedSites && !TryCaptureMeteorSites(map, bounds, out plan.sites)) return false;
            string encoded = JsonUtility.ToJson(plan);
            if (encoded.Length > MeteorPayloadLimit) return false;
            payload = encoded;
            return true;
        }

        protected bool ApplyMeteorLaunch(int seed, string payload)
        {
            if (Active) return false;
            preparedMeteors = null;
            preparedMeteorSites = null;
            preparedAttempt = 0;
            var map = Services.World;
            if (!SupportsPreparedMeteors() || !TryValidate(map, out _) || string.IsNullOrEmpty(payload) ||
                payload.Length > MeteorPayloadLimit)
                return false;

            MeteorPlan plan;
            try { plan = JsonUtility.FromJson<MeteorPlan>(payload); }
            catch (ArgumentException) { return false; }
            if (plan == null || plan.version != MeteorPlanVersion || plan.seed != seed ||
                plan.kind != Kind || plan.map != MatchChoices.MapId || plan.revision != RevisionOf(map) ||
                !ValidPreparedBounds(new Bounds(plan.center, plan.size)) ||
                !plan.center.Equals(map.PlayableBounds.center) || !plan.size.Equals(map.PlayableBounds.size) ||
                plan.settings == null || plan.settings.Length != Parameters.Count)
                return false;

            EnsureValues();
            for (int i = 0; i < plan.settings.Length; i++)
                if (!float.IsFinite(plan.settings[i]) || plan.settings[i] != values[i])
                    return false;

            if (UsesPreparedSites && !TryReadMeteorSites(plan.sites, new Bounds(plan.center, plan.size), out preparedMeteorSites))
                return false;
            if (!UsesPreparedSites && !string.IsNullOrEmpty(plan.sites)) return false;
            preparedMeteors = plan;
            return true;
        }

        static int RevisionOf(IWorldQuery map) => map is ISyncedWorld synced ? synced.Revision : -1;

        static bool ValidPreparedBounds(Bounds bounds) => ValidBounds(bounds) &&
            float.IsFinite(bounds.center.sqrMagnitude) && float.IsFinite(bounds.size.sqrMagnitude);

        bool SupportsPreparedMeteors() => !FallingOrnaments &&
            (Kind == "PlanetKillerMeteor" || Kind == "MeteorShower" && !roundLongMeteor);

        bool UsesPreparedSites => Kind == "MeteorShower" && IsExtinction;
        int MeteorPayloadLimit => UsesPreparedSites ? MaxMeteorPayloadLength : MaxOrdinaryMeteorPayloadLength;

        static readonly ProfilerMarker MeteorSitePreparation = new("DJ.Meteor.PrepareSites");
        static bool TryCaptureMeteorSites(IWorldQuery map, Bounds bounds, out string encoded)
        {
            using var measure = MeteorSitePreparation.Auto();
            encoded = null;
            var bodies = map.Blocks;
            // Keep the original candidate order and invalid slots so the retry rule is preserved.
            if (bodies.Count > MaxMeteorSites) return false;
            var sectors = new[] { new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
            long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 125;
            for (int i = 0; i < bodies.Count; i++)
            {
                if ((i & 31) == 0 && Stopwatch.GetTimestamp() >= deadline) return false;
                var body = bodies[i];
                if (!body) continue;
                var position = body.position;
                if (!bounds.Contains(position) || position.y <= map.WaterHeight(position) + 1) continue;
                int sector = Mathf.Clamp((int)(((position.x - bounds.min.x) / bounds.size.x) * 3), 0, 2);
                var aim = body.worldCenterOfMass;
                bool valid = body.gameObject.activeInHierarchy && bounds.Contains(aim) && aim.y > map.WaterHeight(aim) + 1;
                sectors[sector].Add(valid ? aim : new Vector3(float.NaN, 0, 0));
            }

            if (Stopwatch.GetTimestamp() >= deadline) return false;
            using var bytes = new MemoryStream(bodies.Count * 12 + 6);
            using var writer = new BinaryWriter(bytes);
            foreach (var sector in sectors)
            {
                writer.Write((ushort)sector.Count);
                foreach (var aim in sector)
                {
                    writer.Write(aim.x);
                    writer.Write(aim.y);
                    writer.Write(aim.z);
                }
            }
            encoded = Convert.ToBase64String(bytes.GetBuffer(), 0, (int)bytes.Length);
            return true;
        }

        static bool TryReadMeteorSites(string encoded, Bounds bounds, out Vector3[][] sites)
        {
            sites = null;
            if (string.IsNullOrEmpty(encoded) || encoded.Length > (MaxMeteorSites * 12 + 6 + 2) / 3 * 4)
                return false;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(encoded); }
            catch (FormatException) { return false; }

            var decoded = new Vector3[3][];
            using var stream = new MemoryStream(bytes);
            using var reader = new BinaryReader(stream);
            int total = 0;
            for (int sector = 0; sector < decoded.Length; sector++)
            {
                if (stream.Length - stream.Position < 2) return false;
                int count = reader.ReadUInt16();
                total += count;
                if (total > MaxMeteorSites || stream.Length - stream.Position < count * 12) return false;
                var positions = new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    var aim = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    bool absent = float.IsNaN(aim.x) && aim.y == 0 && aim.z == 0;
                    if (!absent && (!float.IsFinite(aim.sqrMagnitude) || !bounds.Contains(aim))) return false;
                    positions[i] = aim;
                }
                decoded[sector] = positions;
            }
            if (stream.Position != stream.Length) return false;
            sites = decoded;
            return true;
        }

        bool TryGetPreparedSite(int attempt, ref uint random, out Vector3 aim)
        {
            aim = default;
            if (preparedMeteorSites == null || attempt % 4 == 3) return false;
            var candidates = preparedMeteorSites[(attempt - attempt / 4) % 3];
            for (int retry = 0; retry < 8 && candidates.Length > 0; retry++)
            {
                int index = (int)(NextMeteorRandom(ref random) * candidates.Length);
                aim = candidates[index];
                if (!float.IsNaN(aim.x)) return true;
            }
            return false;
        }
        static float NextMeteorRandom(ref uint state)
        {
            // Local stream. The high 24 bits are exactly representable in a float.
            unchecked
            {
                state = state * 1664525u + 1013904223u;
                return (state >> 8) * (1f / 16777216f);
            }
        }

        void SpawnPreparedMeteor(bool planet, int attempt)
        {
            var plan = preparedMeteors;
            uint random = unchecked((uint)plan.seed + 2654435761u * (uint)(attempt + 1));
            float u = Mathf.Max(.0001f, NextMeteorRandom(ref random));
            float normal = Mathf.Sqrt(-2 * Mathf.Log(u)) * Mathf.Cos(2 * Mathf.PI * NextMeteorRandom(ref random));
            float diameter = planet ? plan.settings[0] : Mathf.Clamp(plan.settings[0] + normal * plan.settings[1], .3f, 25);

            var target = plan.center;
            if (!planet)
            {
                var unit = new Vector3(NextMeteorRandom(ref random), NextMeteorRandom(ref random), NextMeteorRandom(ref random));
                target += Vector3.Scale(unit - Vector3.one * .5f, plan.size);
            }

            bool targeted = TryGetPreparedSite(attempt, ref random, out var aim);
            if (targeted) target = aim;
            float azimuth = 360 * NextMeteorRandom(ref random);
            float slope = targeted ? 3.5f + 2.5f * NextMeteorRandom(ref random) : .8f + 1.7f * NextMeteorRandom(ref random);
            var from = Quaternion.Euler(0, azimuth, 0) * new Vector3(1, slope, 0).normalized;
            float distance = plan.size.magnitude + diameter * 2 + 45;
            var start = target + from * distance;
            float speed = planet ? 28 : 45;
            meteors.Add(new DisasterPoint
            {
                id = ++meteorId, position = start, velocity = (target - start).normalized * speed,
                size = diameter, life = distance / speed + 4
            });
        }
    }
}
