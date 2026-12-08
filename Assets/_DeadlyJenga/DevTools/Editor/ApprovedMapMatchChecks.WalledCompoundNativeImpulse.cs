using System.Collections;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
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
                                (crate.Body.position - positions[i]).sqrMagnitude < .0001f).All(pass => pass),
                                "same-step split before PhysX keeps the entire applied impulse");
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
    }
}
