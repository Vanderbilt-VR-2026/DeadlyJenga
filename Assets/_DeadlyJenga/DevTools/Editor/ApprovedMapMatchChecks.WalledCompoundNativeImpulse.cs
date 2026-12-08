using System.Collections;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.World.Hazards;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        const string WalledStockEarthquake = "walled-stock-earthquake";
        const string WalledDetachedEarthquake = "walled-detached-earthquake";

        public static void RunWalledStockEarthquake() => Start("mode-walled-castle::" + WalledStockEarthquake);
        public static void RunWalledDetachedEarthquake() => Start("mode-walled-castle::" + WalledDetachedEarthquake);

        static IEnumerator CheckWalledLiveEarthquake(CastlePlaySession session, IWorldQuery world, bool detached)
        {
            var castle = world as CastleGenerator;
            if (!Check(castle && castle.Debris && session.HasWorldAuthority && session.Multiplayer == null &&
                session.gameObject.scene.GetPhysicsScene() == Physics.defaultPhysicsScene,
                "live Walled authority is offline and uses the real Game PhysicsScene"))
                yield break;

            var bots = session.SurvivorBots;
            if (bots != null)
            {
                bots.AutoFill = false;
                bots.TargetPopulation = 0;
                bots.Clear();
            }
            session.HandBots?.Clear();

            const string mapId = "mode-walled-castle";
            var profile = new MixedBodyProfile(world);
            var authored = Snapshot(world);
            var untouched = new MixedPhase();
            yield return SampleMixedPhase(mapId, "earthquake-untouched", world, 3, 35, untouched, profile);
            Check(untouched.Completed && authored.Count == 4183 && MovedShare(authored, .25f) < .03f,
                "the complete authored Walled map stands untouched");

            var quakePrefab = DemoDisasters.Prefabs.FirstOrDefault(prefab => prefab && prefab.name == "Earthquake");
            if (!Check(quakePrefab, "authored Earthquake is offered on Walled Castle")) yield break;
            var parameters = DemoDisasters.Parameters(quakePrefab);
            var values = parameters.Select(parameter => parameter.id == "warning" ? parameter.min : parameter.initial).ToArray();
            MapDisasterProfile.ApplyMatchTier(quakePrefab, MapDisasterTier.Low, parameters, values);

            try
            {
                if (!Check(DemoDisasters.ExecuteForMode(session, quakePrefab.name, values),
                    "start the real Low Earthquake through the usual session path")) yield break;
                var quake = session.GetComponentsInChildren<BasicDisaster>()
                    .SingleOrDefault(hazard => hazard.Active && hazard.Capture()?.kind == "Earthquake");
                if (!Check(quake, "resolve the one active gameplay Earthquake instance")) yield break;
                if (detached && !Check(castle.EnableWalledEarthquakeImpulseWitness(quake.gameObject) &&
                    quake.ArmDetachedEarthquakeImpulseWitness(), "arm the offline witness before the first earthquake tick"))
                    yield break;

                var shake = new MixedPhase();
                yield return SampleMixedPhase(mapId, "earthquake-live", world, 12, 135, shake, profile);
                Check(shake.Completed && MovedShare(authored, 1) > 0,
                    $"real Earthquake completes its window and moves authored bodies (moved={MovedShare(authored, 1):P1})");
                Check(detached ? castle.Debris.WalledEarthquakeImpulseCount > 0 && castle.Debris.WalledLiveCompoundWitnessed
                    : castle.Debris.WalledEarthquakeImpulseCount == 0,
                    $"observed the intended Earthquake path (count={castle.Debris.WalledEarthquakeImpulseCount})");
            }
            finally
            {
                DemoDisasters.StopAll(session);
            }

            var recovery = new MixedPhase();
            yield return SampleMixedPhase(mapId, "earthquake-recovery", world, 6, 55, recovery, profile);
            Check(recovery.Completed && !DisasterStates.Active.Any(source => source is IHazard { Active: true }),
                "seismic recovery completed after the real hazard stopped");
        }

        static Vector3 InertiaTimes(Rigidbody body, Vector3 spin)
        {
            var rotation = body.rotation * body.inertiaTensorRotation;
            return rotation * Vector3.Scale(body.inertiaTensor, Quaternion.Inverse(rotation) * spin);
        }

        static IEnumerator CheckWalledDetachedCompoundNativeImpulse(IWorldQuery world)
        {
            var reference = world.Blocks.Select(body => body ? body.GetComponent<BoxCollider>() : null)
                .FirstOrDefault(box => box && box.enabled && !box.isTrigger);
            if (!Check(reference, "use the active Walled native contact-box material")) yield break;

            var scene = SceneManager.CreateScene("Walled detached impulse authority",
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var physics = scene.GetPhysicsScene();
            const float step = .02f;
            var protectedArea = new Bounds(new Vector3(30, 8, 30), Vector3.one);
            var crates = MakeFallingCubes(scene, reference, z: 0);
            var originalBoxes = crates.Select(crate => crate.GetComponent<BoxCollider>()).ToArray();
            var originalFilters = originalBoxes.Select(box => (box.excludeLayers, box.layerOverridePriority)).ToArray();
            var foreign = WitnessBox(scene, Layers.Block, new Vector3(0, 5, 35), Vector3.one, kinematic: false)
                .attachedRigidbody;
            foreign.useGravity = false;
            foreign.mass = crates[0].Body.mass;
            foreign.linearDamping = foreign.angularDamping = 0;
            Physics.SyncTransforms();
            WalledDetachedCompound group = null, rejected = null;
            AsyncOperation unload = null;
            try
            {
                group = WalledDetachedCompound.TryCreate(scene, crates, protectedArea);
                if (Check(group != null, "start the exact four-member local compound"))
                {
                    var linearInput = new Vector3(.08f, .13f, .09f);
                    var angularInput = new Vector3(.14f, .09f, .17f);
                    var nativeLinearBefore = foreign.linearVelocity;
                    var nativeSpinBefore = foreign.angularVelocity;
                    foreign.AddForce(linearInput, ForceMode.VelocityChange);
                    foreign.AddTorque(angularInput, ForceMode.VelocityChange);
                    physics.Simulate(step);
                    bool groupStayedClear = group.SyncOrSplit(protectedArea, -2, .1f);
                    Physics.SyncTransforms();

                    var observedLinear = foreign.linearVelocity - nativeLinearBefore;
                    var observedSpin = foreign.angularVelocity - nativeSpinBefore;
                    Check((observedLinear - linearInput).sqrMagnitude < .00001f &&
                        (observedSpin - angularInput).sqrMagnitude < .00001f,
                        $"ordinary native velocity-change deltas match request ({observedLinear:F4}, {observedSpin:F4})");

                    if (Check(groupStayedClear && group.Body, "compound remains clear through the native reference step"))
                    {
                        var original = crates[0].Body;
                        var proxy = group.Body;
                        var contacts = proxy.GetComponentsInChildren<BoxCollider>();
                        bool originalQueries = originalBoxes.All(box =>
                        {
                            var origin = box.bounds.center + Vector3.up * 2;
                            const int blockMask = 1 << Layers.Block;
                            return box.excludeLayers.value == ~0 &&
                                contacts.All(contact => box.layerOverridePriority >= contact.layerOverridePriority) &&
                                physics.Raycast(origin, Vector3.down, out var rayHit, 4, blockMask, QueryTriggerInteraction.Ignore) &&
                                physics.SphereCast(origin, .05f, Vector3.down, out var sweepHit, 4, blockMask, QueryTriggerInteraction.Ignore) &&
                                rayHit.collider == box && sweepHit.collider == box;
                        });
                        Check(contacts.Length == originalBoxes.Length && originalQueries,
                            $"grouped original rays and sweeps retain exact identity at effective priorities " +
                            $"{originalBoxes[0].layerOverridePriority}/{contacts.FirstOrDefault()?.layerOverridePriority}");
                        var beforeLinear = proxy.linearVelocity;
                        var beforeSpin = proxy.angularVelocity;
                        var expectedLinear = original.mass * observedLinear;
                        var expectedAngular = InertiaTimes(original, observedSpin) +
                            Vector3.Cross(original.worldCenterOfMass - proxy.worldCenterOfMass, expectedLinear);
                        Check(!group.TryApplyIsolatedDiagnosticDelta(foreign, linearInput, angularInput, protectedArea, -2, .1f, out var outsider)
                            && outsider.Detail.Contains("is not a member") && group.Body == proxy &&
                            proxy.linearVelocity == beforeLinear,
                            $"the local compound rejects an unrelated native body without altering momentum ({outsider.Detail})");

                        bool applied = group.TryApplyIsolatedDiagnosticDelta(original, linearInput, angularInput,
                            protectedArea, -2, .1f, out var acceptance);
                        if (Check(applied && group.Body == proxy,
                            $"local detached receiver accepts the full known native deltas ({acceptance.Detail ?? "accepted"})"))
                        {
                            var measuredLinear = (proxy.linearVelocity - beforeLinear) * proxy.mass;
                            var measuredAngular = InertiaTimes(proxy, proxy.angularVelocity - beforeSpin);
                            Check((measuredLinear - expectedLinear).sqrMagnitude < .0001f &&
                                (measuredAngular - expectedAngular).sqrMagnitude < .0001f,
                                "compound receives native linear and angular momentum including the member's offset");

                            var expectedVelocity = crates.Select(crate => proxy.GetPointVelocity(crate.Body.worldCenterOfMass)).ToArray();
                            var expectedSpin = proxy.angularVelocity;
                            var positions = crates.Select(crate => crate.Body.position).ToArray();
                            group.Split();
                            Check(!group.Body && crates.Select((crate, i) => !crate.Body.isKinematic && crate.CanClimb &&
                                (crate.Body.linearVelocity - expectedVelocity[i]).sqrMagnitude < .0001f &&
                                (crate.Body.angularVelocity - expectedSpin).sqrMagnitude < .0001f &&
                                (crate.Body.position - positions[i]).sqrMagnitude < .0001f &&
                                originalBoxes[i].excludeLayers == originalFilters[i].excludeLayers &&
                                originalBoxes[i].layerOverridePriority == originalFilters[i].layerOverridePriority).All(pass => pass),
                                "same-step split preserves the applied impulse, traversal and exact original contact overrides");
                        }
                    }
                }

                var blocked = MakeFallingCubes(scene, reference, z: 14);
                Physics.SyncTransforms();
                rejected = WalledDetachedCompound.TryCreate(scene, blocked, protectedArea);
                if (Check(rejected != null, "start independent local support-boundary probe"))
                {
                    var center = rejected.Body.position;
                    var sentry = WitnessBox(scene, 0, center + Vector3.forward * 2.05f,
                        new Vector3(6, 4, .3f), kinematic: true);
                    Physics.SyncTransforms();
                    var velocities = blocked.Select(crate =>
                        rejected.Body.GetPointVelocity(crate.Body.worldCenterOfMass)).ToArray();
                    bool retained = rejected.TryApplyIsolatedDiagnosticDelta(blocked[0].Body,
                        Vector3.forward * 12, Vector3.zero, protectedArea, -2, .23f, out var support);
                    Check(!retained && support.Support == sentry && !rejected.Body &&
                        blocked.Select((crate, i) => !crate.Body.isKinematic &&
                            (crate.Body.linearVelocity - velocities[i]).sqrMagnitude < .0001f).All(pass => pass),
                        $"the exact sentry support rejects the projected impulse and restores bodies without partial momentum " +
                        $"(sentry={sentry.GetInstanceID()} result={support.Detail ?? "accepted"})");
                }
                CheckCompoundContactOwnership(scene, physics, reference, protectedArea);
            }
            finally
            {
                group?.Dispose();
                rejected?.Dispose();
                unload = SceneManager.UnloadSceneAsync(scene);
            }
            float deadline = Time.realtimeSinceStartup + 5;
            while (unload != null && !unload.isDone && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(unload != null && unload.isDone, "local momentum witness unloaded");
        }

        static void CheckCompoundContactOwnership(Scene scene, PhysicsScene physics, BoxCollider reference, Bounds protectedArea)
        {
            const float z = 24;
            var originals = MakeFallingCubes(scene, reference, z);
            Physics.SyncTransforms();
            using var group = WalledDetachedCompound.TryCreate(scene, originals, protectedArea);
            if (!Check(group != null, "create an independent compound solver-pair witness")) return;

            var proxy = group.Body;
            proxy.useGravity = false;
            proxy.linearVelocity = Vector3.zero;
            var nativeShapes = proxy.GetComponentsInChildren<BoxCollider>();
            var start = new Vector3(.5f, 5, z - 2);
            var probe = WitnessBox(scene, Layers.Block, start, Vector3.one * .35f, kinematic: false);
            probe.sharedMaterial = reference.sharedMaterial;
            float Travel(bool enableNativeShapes)
            {
                foreach (var shape in nativeShapes) shape.enabled = enableNativeShapes;
                probe.attachedRigidbody.position = start;
                probe.attachedRigidbody.linearVelocity = Vector3.forward * 8;
                Physics.SyncTransforms();
                for (int i = 0; i < 20; i++) physics.Simulate(.02f);
                return probe.attachedRigidbody.position.z;
            }

            float queryOnlyEnd = Travel(false);
            float nativeEnd = Travel(true);
            Check(nativeShapes.Length == originals.Length && queryOnlyEnd > z + .6f && nativeEnd < z - .3f &&
                proxy.linearVelocity.z > .005f,
                $"same solver probe crosses query-only originals and transfers momentum when proxy contacts are enabled " +
                $"(endZ={queryOnlyEnd:F3}/{nativeEnd:F3}, proxyVz={proxy.linearVelocity.z:F3})");
        }
    }
}
