using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEngine;

namespace DeadlyJenga.World.Hazards
{
    public abstract partial class BasicDisaster
    {
        const int MeteorPlanVersion = 3, MaxMeteorSites = 1536, MaxPreparedRays = 680;
        const int BytesPerRay = 7 * sizeof(float), MaxEncodedRays = (MaxPreparedRays * BytesPerRay + 2) / 3 * 4;
        const int MaxMeteorPayloadLength = 768 + MaxEncodedRays;
        static readonly ProfilerMarker MeteorPreparation = new("DJ.Meteor.PreparePaths");

        [Serializable]
        sealed class MeteorPlan
        {
            public int version, seed, revision;
            public string map, kind, paths;
            public Vector3 center, size;
            public float[] settings;
        }

        DisasterPoint[] preparedMeteors;
        int preparedAttempt;
        bool exhaustedPreparedPaths;

        protected bool PrepareMeteorLaunch(IWorldQuery map, int seed, float[] settings, out string payload)
        {
            using var measure = MeteorPreparation.Auto();
            payload = null;
            if (Active || !SupportsPreparedMeteors() || !TryValidate(map, out _) ||
                !ValidPreparedBounds(map.PlayableBounds) ||
                settings == null || settings.Length != Parameters.Count)
                return false;

            long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 125;
            var bounds = map.PlayableBounds;
            var normalized = new float[settings.Length];
            for (int i = 0; i < settings.Length; i++)
            {
                if (!float.IsFinite(settings[i])) return false;
                normalized[i] = Parameters[i].Clamp(settings[i]);
            }

            bool planet = Kind == "PlanetKillerMeteor";
            int count = RequiredPreparedRays(planet, normalized);
            if (count > MaxPreparedRays) return false;
            List<Vector3>[] sectors = null;
            if (!planet && IsExtinction && !TryCaptureMeteorSites(map, bounds, deadline, out sectors))
                return false;

            var plan = new MeteorPlan
            {
                version = MeteorPlanVersion, seed = seed, revision = RevisionOf(map),
                map = MatchChoices.MapId, kind = Kind, center = bounds.center, size = bounds.size,
                settings = normalized
            };

            using var bytes = new MemoryStream(count * BytesPerRay);
            using var writer = new BinaryWriter(bytes);
            float span = bounds.size.magnitude;
            for (int attempt = 0; attempt < count; attempt++)
            {
                if ((attempt & 15) == 0 && Stopwatch.GetTimestamp() >= deadline) return false;
                var path = CreateMeteorPath(plan, sectors, planet, attempt, span);
                if (!ValidPath(path, planet)) return false;
                WriteVector(writer, path.position);
                WriteVector(writer, path.velocity);
                writer.Write(path.size);
            }

            if (Stopwatch.GetTimestamp() >= deadline) return false;
            plan.paths = Convert.ToBase64String(bytes.GetBuffer(), 0, (int)bytes.Length);
            string encoded = JsonUtility.ToJson(plan);
            if (encoded.Length > MaxMeteorPayloadLength || Stopwatch.GetTimestamp() >= deadline) return false;
            payload = encoded;
            return true;
        }

        protected bool ApplyMeteorLaunch(int seed, string payload)
        {
            if (Active) return false;
            ClearPreparedMeteors();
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

            bool planet = Kind == "PlanetKillerMeteor";
            int count = RequiredPreparedRays(planet, plan.settings);
            if (count > MaxPreparedRays || string.IsNullOrEmpty(plan.paths) || plan.paths.Length > MaxEncodedRays)
                return false;

            byte[] bytes;
            try { bytes = Convert.FromBase64String(plan.paths); }
            catch (FormatException) { return false; }
            if (bytes.Length != count * BytesPerRay) return false;

            float span = plan.size.magnitude;
            var paths = new DisasterPoint[count];
            using var stream = new MemoryStream(bytes);
            using var reader = new BinaryReader(stream);
            for (int i = 0; i < paths.Length; i++)
            {
                var path = new DisasterPoint { position = ReadVector(reader), velocity = ReadVector(reader), size = reader.ReadSingle() };
                path.life = PathLife(span, path.size, planet);
                if (!ValidPath(path, planet) || !PathInsideEnvelope(plan, path, planet, span)) return false;
                paths[i] = path;
            }

            preparedMeteors = paths;
            return true;
        }

        static int RevisionOf(IWorldQuery map) => map is ISyncedWorld synced ? synced.Revision : -1;

        static bool ValidPreparedBounds(Bounds bounds) => ValidBounds(bounds) &&
            float.IsFinite(bounds.center.sqrMagnitude) && float.IsFinite(bounds.size.sqrMagnitude);

        bool SupportsPreparedMeteors() => !FallingOrnaments &&
            (Kind == "PlanetKillerMeteor" || Kind == "MeteorShower" && !roundLongMeteor);

        static int RequiredPreparedRays(bool planet, float[] settings)
        {
            // Shower schema: size, deviation, frequency, force, warning, duration.
            // Keep headroom for the initial emission and float-clock boundary steps.
            return planet ? 1 : Mathf.CeilToInt(settings[2] * settings[5]) + 8;
        }

        static bool TryCaptureMeteorSites(IWorldQuery map, Bounds bounds, long deadline, out List<Vector3>[] sectors)
        {
            sectors = null;
            var bodies = map.Blocks;
            if (bodies.Count > MaxMeteorSites) return false;
            var snapshot = new[] { new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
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
                // Preserve the stock candidate order and retry slots as of preparation.
                snapshot[sector].Add(valid ? aim : new Vector3(float.NaN, 0, 0));
            }
            sectors = snapshot;
            return true;
        }

        static bool TryGetPreparedSite(List<Vector3>[] sectors, int attempt, ref uint random, out Vector3 aim)
        {
            aim = default;
            if (sectors == null || attempt % 4 == 3) return false;
            var candidates = sectors[(attempt - attempt / 4) % 3];
            for (int retry = 0; retry < 8 && candidates.Count > 0; retry++)
            {
                int index = (int)(NextMeteorRandom(ref random) * candidates.Count);
                aim = candidates[index];
                if (!float.IsNaN(aim.x)) return true;
            }
            return false;
        }

        static float NextMeteorRandom(ref uint state)
        {
            // The high 24 bits are exactly representable in a float.
            state = unchecked(state * 1664525u + 1013904223u);
            return (state >> 8) * (1f / 16777216f);
        }

        static DisasterPoint CreateMeteorPath(MeteorPlan plan, List<Vector3>[] sectors, bool planet, int attempt, float span)
        {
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

            bool targeted = TryGetPreparedSite(sectors, attempt, ref random, out var aim);
            if (targeted) target = aim;
            float azimuth = 360 * NextMeteorRandom(ref random);
            float slope = targeted ? 3.5f + 2.5f * NextMeteorRandom(ref random) : .8f + 1.7f * NextMeteorRandom(ref random);
            var from = Quaternion.Euler(0, azimuth, 0) * new Vector3(1, slope, 0).normalized;
            var start = target + from * PathDistance(span, diameter);
            return new DisasterPoint
            {
                position = start, velocity = (target - start).normalized * (planet ? 28 : 45),
                size = diameter, life = PathLife(span, diameter, planet)
            };
        }

        static bool ValidPath(DisasterPoint path, bool planet)
        {
            float expectedSpeed = planet ? 28 : 45;
            return float.IsFinite(path.position.sqrMagnitude) && float.IsFinite(path.velocity.sqrMagnitude) &&
                Mathf.Abs(path.velocity.sqrMagnitude - expectedSpeed * expectedSpeed) < .05f &&
                path.velocity.y < 0 && path.size >= (planet ? 10 : .3f) &&
                path.size <= (planet ? 150 : 25) && float.IsFinite(path.life);
        }

        static bool PathInsideEnvelope(MeteorPlan plan, DisasterPoint path, bool planet, float span)
        {
            if (planet && path.size != plan.settings[0]) return false;
            float speed = planet ? 28 : 45;
            var target = path.position + path.velocity * (PathDistance(span, path.size) / speed);
            // The original launch can lie on a bounds edge. Allow only float roundoff.
            float tolerance = .001f + (span + plan.center.magnitude) * .000001f;
            return planet
                ? (target - plan.center).sqrMagnitude <= tolerance * tolerance
                : new Bounds(plan.center, plan.size + Vector3.one * (2 * tolerance)).Contains(target);
        }

        static float PathDistance(float span, float diameter) => span + diameter * 2 + 45;
        static float PathLife(float span, float diameter, bool planet) => PathDistance(span, diameter) / (planet ? 28 : 45) + 4;

        static void WriteVector(BinaryWriter writer, Vector3 value)
        {
            writer.Write(value.x);
            writer.Write(value.y);
            writer.Write(value.z);
        }

        static Vector3 ReadVector(BinaryReader reader) => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        void ClearPreparedMeteors()
        {
            preparedMeteors = null;
            preparedAttempt = 0;
            exhaustedPreparedPaths = false;
        }

        void SpawnPreparedMeteor(int attempt)
        {
            if (attempt >= preparedMeteors.Length)
            {
                if (!exhaustedPreparedPaths)
                    UnityEngine.Debug.LogError($"Prepared {Kind} exceeded its launch plan at attempt {attempt}.", this);
                exhaustedPreparedPaths = true;
                return;
            }

            var path = preparedMeteors[attempt];
            path.id = ++meteorId;
            meteors.Add(path);
        }
    }
}
