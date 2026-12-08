using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.Core.Testing;
using DeadlyJenga.CastlePrototype;

namespace DeadlyJenga.World.Hazards.Editor
{
    public static class HazardContractChecks
    {
        [MenuItem("Tools/Deadly Jenga/Test Disaster Map Contract")]
        public static void Run()
        {
            HazardValidation.ValidateCatalog();
            var previous = Services.World;
            var mapObject = new GameObject("Temporary hazard test map");
            var castleObject = new GameObject("Temporary castle bounds test");
            GameObject instance = null;
            int begins = 0, ends = 0;
            Vector3 eventPosition = Vector3.zero;
            Action<HazardType, Vector3> onBegin = (_, position) => { begins++; eventPosition = position; };
            Action<HazardType, Vector3> onEnd = (_, __) => ends++;
            GameEvents.HazardStarted += onBegin;
            GameEvents.HazardEnded += onEnd;
            try
            {
                var world = mapObject.AddComponent<FakeWorldQuery>();
                Services.World = world;
                mapObject.transform.position = new Vector3(100, 20, -70);
                foreach (var prefab in Resources.Load<HazardCatalog>("DisasterCatalog").prefabs)
                {
                    instance = UnityEngine.Object.Instantiate(prefab);
                    var hazard = instance.GetComponent<MapHazard>();
                    float intensity = hazard.Intensity, duration = hazard.Duration;
                    Require(!hazard.TryValidate(null, out _), "Missing map was accepted.");
                    foreach (float size in new[] { 12f, 200f })
                    {
                        world.playableBounds = new Bounds(new Vector3(3, 8, 5), new Vector3(size, 16, size * .5f));
                        Require(hazard.TryValidate(world, out _), "Valid translated bounds were rejected.");
                        hazard.Begin();
                        if (hazard is IWaveState wave)
                        {
                            Require(hazard.Active && wave.Wave.active && wave.Wave.width >= size * .5f, "Wave did not initialize from the map area.");
                            hazard.End();
                            Require(!wave.Wave.active && !Tracked.Waves.Contains(wave), "Wave did not clean up.");
                        }
                        else { Require(hazard.Active && instance.transform.position == world.PlayableBounds.center &&
                            eventPosition == world.PlayableBounds.center, "Disaster ignored the map area or failed to start."); hazard.End(); }
                        Require(hazard.Intensity == intensity && hazard.Duration == duration, "Map size changed authored settings.");
                    }
                    world.playableBounds = new Bounds(Vector3.zero, new Vector3(0, 10, 10));
                    Require(!hazard.TryValidate(world, out _), "Zero-size bounds were accepted.");
                    world.playableBounds = new Bounds(new Vector3(float.NaN, 0, 0), Vector3.one);
                    Require(!hazard.TryValidate(world, out _), "Nonfinite bounds were accepted.");
                    instance.transform.localScale = Vector3.one * 2;
                    Require(!hazard.TryValidatePrefab(out _), "Scaled disaster root was accepted.");
                    UnityEngine.Object.DestroyImmediate(instance);
                    instance = null;
                }
                Require(begins == ends && begins == Resources.Load<HazardCatalog>("DisasterCatalog").prefabs.Length * 2,
                    "Placeholder lifecycle events were unbalanced.");
                var castle = castleObject.AddComponent<CastleGenerator>();
                castle.generateOnStart = false;
                castleObject.transform.SetPositionAndRotation(new Vector3(-80, 15, 60), Quaternion.Euler(0, 35, 0));
                castleObject.transform.localScale = new Vector3(2, 1.5f, .75f);
                var bounds = castle.PlayableBounds;
                Require(MapHazard.ValidBounds(bounds), "Transformed castle area is invalid.");
                var origin = castleObject.transform.TransformPoint(Vector3.zero);
                Require(bounds.min.x <= origin.x && bounds.max.x >= origin.x && bounds.min.z <= origin.z &&
                    bounds.max.z >= origin.z, "Castle bounds ignored its transform.");
                var box = castleObject.AddComponent<BoxCollider>();
                box.isTrigger = true; box.center = new Vector3(4, 6, 2); box.size = new Vector3(30, 12, 20);
                castle.playableArea = box;
                Physics.SyncTransforms();
                Require(castle.PlayableBounds == box.bounds, "Authored area override was ignored.");
                box.isTrigger = false;
                Require(!MapHazard.ValidBounds(castle.PlayableBounds), "Non-trigger override was accepted.");
                var sample = new WaveFrame { center = new Vector3(40, 0, -30), direction = Vector3.forward, width = 80, depth = 20, height = 15, waterHeight = .08f };
                float crestAlong = TsunamiProfile.Available ? TsunamiProfile.CrestAlong * sample.depth : 4.4f;
                float expected = sample.waterHeight + sample.height * (TsunamiProfile.Available ? TsunamiProfile.Envelope(TsunamiProfile.CrestAlong, 0) : 1);
                Require(Mathf.Abs(TsunamiHazard.SurfaceHeight(sample, sample.center + Vector3.forward * crestAlong) - expected) < .001f, "Crest height does not match the profile.");
                Require(!TsunamiProfile.Available || TsunamiProfile.Envelope(TsunamiProfile.CrestAlong, 0) <= 1.0001f, "Profile exceeds the wave height used by the push query.");
                Require(float.IsNegativeInfinity(TsunamiHazard.SurfaceHeight(sample, sample.center + Vector3.right * 50)), "Outside-width target was submerged.");
                Require(float.IsNegativeInfinity(TsunamiHazard.SurfaceHeight(sample, sample.center + Vector3.forward * 11)), "Outside-depth target was submerged.");
                Debug.Log("Disaster map contract checks passed: map bounds, lifecycle, translated wave profile and collider override.");
                // Batch runs (-executeMethod) must quit on success; a thrown check already exits with code 1.
                if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(0);
            }
            finally
            {
                GameEvents.HazardStarted -= onBegin; GameEvents.HazardEnded -= onEnd;
                if (instance) UnityEngine.Object.DestroyImmediate(instance);
                UnityEngine.Object.DestroyImmediate(castleObject);
                UnityEngine.Object.DestroyImmediate(mapObject);
                Services.World = previous;
            }
        }

        public static void RunPreparedMeteorChecks()
        {
            var previous = Services.World;
            var random = UnityEngine.Random.state;
            string previousMap = MatchChoices.MapId;
            var mapObject = new GameObject("Temporary prepared meteor map");
            try
            {
                var map = mapObject.AddComponent<FakeWorldQuery>();
                map.playableBounds = new Bounds(new Vector3(9200, 155, 3840), new Vector3(150, 50, 175));
                Services.World = map;
                const int seed = 214553;
                MatchChoices.MapId = "castle";
                foreach (string id in new[] { "MeteorShower", "PlanetKillerMeteor" })
                {
                    var prefab = Resources.Load<GameObject>("DemoDisasters/" + id);
                    Require(prefab, $"Missing {id} resource");
                    var tuning = prefab.GetComponent<IDemoHazard>();
                    var settings = tuning.Parameters.Select(parameter => parameter.initial).ToArray();
                    var preparation = prefab.GetComponent<IScheduledHazardPreparation>();
                    Require(preparation.TryPrepareLaunch(map, seed, settings, out string payload), $"Could not prepare {id}");
                    Require(preparation.TryPrepareLaunch(map, seed + 1, settings, out string other), $"Could not prepare second {id}");
                    Require(!preparation.TryPrepareLaunch(map, seed, new[] { float.NaN }, out _), "Invalid settings accepted");
                    var first = SamplePreparedMeteor(prefab, seed, settings, payload, map);
                    _ = UnityEngine.Random.value;
                    var repeated = SamplePreparedMeteor(prefab, seed, settings, payload, map);
                    var different = SamplePreparedMeteor(prefab, seed + 1, settings, other, map);
                    Require(first.position.Equals(repeated.position) && first.velocity.Equals(repeated.velocity) &&
                        first.size == repeated.size && first.life == repeated.life, $"{id} changed after delay/recreation");
                    Require(!first.velocity.Equals(different.velocity), $"{id} did not vary with seed");
                }
                CheckPreparedExtinction(map, seed);
                Debug.Log("Prepared meteor checks passed: payload bounds, seed identity, independent RNG and exact repeated paths.");
                if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(0);
            }
            finally
            {
                Services.World = previous;
                UnityEngine.Random.state = random;
                MatchChoices.MapId = previousMap;
                UnityEngine.Object.DestroyImmediate(mapObject);
            }
        }

        static void CheckPreparedExtinction(FakeWorldQuery map, int seed)
        {
            MatchChoices.MapId = "fossil-basin";
            var prefab = Resources.Load<GameObject>("DemoDisasters/MeteorShower");
            var preparation = prefab.GetComponent<IScheduledHazardPreparation>();
            var settings = prefab.GetComponent<IDemoHazard>().Parameters.Select(parameter => parameter.initial).ToArray();
            var center = map.PlayableBounds.center;
            var targetObject = new GameObject("Prepared meteor aim");
            targetObject.transform.SetParent(map.transform, false);
            targetObject.transform.position = center - Vector3.right * 60;
            var target = targetObject.AddComponent<Rigidbody>();
            target.isKinematic = true;
            var original = target.worldCenterOfMass;
            map.blocks.Add(target);
            Require(preparation.TryPrepareLaunch(map, seed, settings, out string payload), "Finite Extinction aim did not prepare");
            var before = SamplePreparedMeteor(prefab, seed, settings, payload, map);
            float heightTime = (original.y - before.position.y) / before.velocity.y;
            Require(Vector3.Distance(before.position + before.velocity * heightTime, original) < .02f,
                "First Extinction projectile did not aim at the original west-sector site");
            target.position += Vector3.right * 25;
            var delayed = SamplePreparedMeteor(prefab, seed, settings, payload, map);
            Require(before.position.Equals(delayed.position) && before.velocity.Equals(delayed.velocity),
                "Delayed Extinction launch changed its prepared aim");
            map.blocks.AddRange(Enumerable.Repeat(target, 1536));
            Require(!preparation.TryPrepareLaunch(map, seed, settings, out _), "Oversize Extinction site inventory accepted");
            map.blocks.Clear();
            settings[2] = 40; settings[5] = 120;
            Require(!preparation.TryPrepareLaunch(map, seed, settings, out _), "Oversize finite path plan accepted");
        }

        static DisasterPoint SamplePreparedMeteor(GameObject prefab, int seed, float[] settings, string payload, FakeWorldQuery map)
        {
            var instance = UnityEngine.Object.Instantiate(prefab);
            var hazard = instance.GetComponent<BasicDisaster>();
            var preparation = (IScheduledHazardPreparation)hazard;
            try
            {
                hazard.Configure(settings);
                var bounds = map.playableBounds;
                map.playableBounds = new Bounds(bounds.center + Vector3.right, bounds.size);
                Require(!preparation.ApplyPreparedLaunch(seed, payload), "Prepared launch accepted changed map bounds");
                map.playableBounds = bounds;
                Require(!preparation.ApplyPreparedLaunch(seed, new string('x', 26 * 1024 + 1)), "Oversize payload accepted");
                Require(!preparation.ApplyPreparedLaunch(seed + 1, payload), "Wrong seed accepted");
                Require(preparation.ApplyPreparedLaunch(seed, payload), "Prepared payload failed to apply");
                hazard.Begin();
                Require(hazard.Active, "Prepared hazard did not enter the normal lifecycle");
                var tick = typeof(BasicDisaster).GetMethod("TickMeteors",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Require(tick != null, "Missing meteor step");
                tick.Invoke(hazard, new object[] { .02f });
                var points = hazard.Capture().points;
                Require(points.Length == 1, "Prepared meteor did not produce a single first launch");
                return points[0];
            }
            finally
            {
                hazard.End();
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
