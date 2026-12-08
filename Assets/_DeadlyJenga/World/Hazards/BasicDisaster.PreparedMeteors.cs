using System;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.World.Hazards
{
    public abstract partial class BasicDisaster
    {
        const int MeteorPlanVersion = 1, MaxMeteorPayloadLength = 768;

        [Serializable]
        sealed class MeteorPlan
        {
            public int version, seed, revision;
            public string map, kind;
            public Vector3 center, size;
            public float[] settings;
        }

        MeteorPlan preparedMeteors;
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
            string encoded = JsonUtility.ToJson(plan);
            if (encoded.Length > MaxMeteorPayloadLength) return false;
            payload = encoded;
            return true;
        }

        protected bool ApplyMeteorLaunch(int seed, string payload)
        {
            if (Active) return false;
            preparedMeteors = null;
            preparedAttempt = 0;
            var map = Services.World;
            if (!SupportsPreparedMeteors() || !TryValidate(map, out _) || string.IsNullOrEmpty(payload) ||
                payload.Length > MaxMeteorPayloadLength)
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

            preparedMeteors = plan;
            return true;
        }

        static int RevisionOf(IWorldQuery map) => map is ISyncedWorld synced ? synced.Revision : -1;

        static bool ValidPreparedBounds(Bounds bounds) => ValidBounds(bounds) &&
            float.IsFinite(bounds.center.sqrMagnitude) && float.IsFinite(bounds.size.sqrMagnitude);

        bool SupportsPreparedMeteors() => !FallingOrnaments &&
            (Kind == "PlanetKillerMeteor" || Kind == "MeteorShower" && !IsExtinction && !roundLongMeteor);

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

            float azimuth = 360 * NextMeteorRandom(ref random);
            float slope = .8f + 1.7f * NextMeteorRandom(ref random);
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
