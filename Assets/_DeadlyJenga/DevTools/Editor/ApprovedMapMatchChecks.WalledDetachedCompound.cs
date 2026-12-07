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
        static IEnumerator CheckWalledDetachedCompoundContract(IWorldQuery world)
        {
            var reference = world.Blocks.Select(body => body ? body.GetComponent<BoxCollider>() : null)
                .FirstOrDefault(box => box && box.enabled && !box.isTrigger);
            if (!Check(reference, "detached compound uses the normal block contact material"))
                yield break;

            var scene = SceneManager.CreateScene("Walled detached compound contact", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var physics = scene.GetPhysicsScene();
            var distant = new Bounds(new Vector3(30, 10, 30), Vector3.one);
            var floor = WitnessBox(scene, 0, new Vector3(0, -.5f, 8), new Vector3(12, 1, 36), kinematic: true);
            var original = MakeFallingCubes(scene, reference, z: 0);
            var control = MakeFallingCubes(scene, reference, z: 8);
            var overrideReference = original[0].GetComponent<BoxCollider>();
            var exclude = overrideReference.excludeLayers;
            int priority = overrideReference.layerOverridePriority;
            Physics.SyncTransforms();
            WalledDetachedCompound group = null, guardGroup = null;
            AsyncOperation unload = null;
            try
            {
                group = WalledDetachedCompound.TryCreate(scene, original, distant);
                if (Check(group != null && floor, "four detached original bodies enter a native compound"))
                {
                    var aggregate = group.Body;
                    bool hasOneDynamic = original.All(block => block.Body.isKinematic) && !aggregate.isKinematic;
                    int exactContactBoxes = aggregate.GetComponentsInChildren<BoxCollider>().Length;
                    float mass = original.Sum(block => block.Body.mass);
                    Check(hasOneDynamic && exactContactBoxes == 4 && Mathf.Approximately(aggregate.mass, mass),
                        "four independent dynamic bodies become one with the same mass and four distinct native shapes");
                    bool stayedCompound = true;
                    for (int i = 0; i < 18; i++)
                    {
                        physics.Simulate(.02f);
                        stayedCompound &= group.SyncOrSplit(distant, -2, .02f);
                    }
                    Physics.SyncTransforms();
                    Check(stayedCompound && aggregate.position.y < 4.1f &&
                        Mathf.Abs(aggregate.position.y - control[0].Body.position.y) <= .04f,
                        "compound falls under native gravity before contact at the same rate as four independent crates");
                    bool exactQueries = original.All(block =>
                        physics.Raycast(block.Body.position + Vector3.up * 2, Vector3.down, out var ray, 4, 1 << Layers.Block,
                            QueryTriggerInteraction.Ignore) && HitAbilities.Get<Rigidbody>(ray.collider) == block.Body &&
                        physics.SphereCast(block.Body.position + Vector3.up * 2, .05f, Vector3.down, out var sweep, 4,
                            1 << Layers.Block, QueryTriggerInteraction.Ignore) && HitAbilities.Get<Rigidbody>(sweep.collider) == block.Body);
                    Check(exactQueries && original.All(block => !block.CanClimb),
                        "ordinary Block ray and spherecasts retain every original body identity and dormant traversal is disabled");

                    group.ApplyDistantImpulse(original[0], Vector3.forward * .8f);
                    physics.Simulate(.02f);
                    Check(group.SyncOrSplit(distant, -2, .02f) && aggregate.linearVelocity.z > .1f &&
                        Mathf.Abs(aggregate.angularVelocity.y) > .03f,
                        "one member impulse transfers net velocity and torque to the native aggregate");

                    for (int i = 0; i < 38; i++)
                    {
                        physics.Simulate(.02f);
                        stayedCompound &= group.SyncOrSplit(distant, -2, .02f);
                    }
                    Check(stayedCompound && aggregate.position.y > .4f && aggregate.position.y < .85f,
                        "native aggregate collides with the floor and settles without sinking through");
                    var target = original[0];
                    var farPose = target.Body.position;
                    var farVelocity = aggregate.GetPointVelocity(farPose);
                    bool pushed = false;
                    void Observe(GameObject actor, Vector3 force) => pushed |= actor == target.gameObject && force == Vector3.left;
                    GameEvents.Pushed += Observe;
                    try { target.Push(Vector3.left, null); }
                    finally { GameEvents.Pushed -= Observe; }
                    Check(pushed && !group.Body && original.All(block => !block.Body.isKinematic && block.CanClimb) &&
                        overrideReference.excludeLayers == exclude && overrideReference.layerOverridePriority == priority &&
                        (target.Body.position - farPose).sqrMagnitude < .0001f &&
                        (target.Body.linearVelocity - farVelocity).sqrMagnitude < .01f,
                        "real CastleBlock.Push restores every member, native contact filters and momentary position/velocity");
                    physics.Simulate(.02f);
                    Check(target.Body.linearVelocity.x < farVelocity.x - .4f,
                        "direct impulse still acts on the independent block when the next native step runs");
                }

                var guardBlocks = MakeFallingCubes(scene, reference, z: 16);
                Physics.SyncTransforms();
                guardGroup = WalledDetachedCompound.TryCreate(scene, guardBlocks, distant);
                if (Check(guardGroup != null, "start a separate actor/support guard witness"))
                {
                    physics.Simulate(.02f);
                    var contactAhead = new Bounds(new Vector3(0, 3.8f, 16), new Vector3(4, .2f, 2));
                    bool retained = guardGroup.SyncOrSplit(contactAhead, -2, .15f);
                    Check(!retained && guardBlocks.All(block => !block.Body.isKinematic && block.CanClimb),
                        "forecast actor or live-support boundary restores native block and traversal before contact");
                }
            }
            finally
            {
                group?.Dispose();
                guardGroup?.Dispose();
                unload = SceneManager.UnloadSceneAsync(scene);
            }
            float deadline = Time.realtimeSinceStartup + 5;
            while (unload != null && !unload.isDone && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(unload != null && unload.isDone, "isolated compound scene unloaded");
        }

        static CastleBlock[] MakeFallingCubes(Scene scene, BoxCollider reference, float z)
        {
            var cubes = new CastleBlock[4];
            for (int i = 0; i < cubes.Length; i++)
            {
                var box = WitnessBox(scene, Layers.Block, new Vector3(i - 1.5f, 5, z), Vector3.one, kinematic: false);
                box.sharedMaterial = reference.sharedMaterial;
                var body = box.attachedRigidbody;
                body.useGravity = true;
                body.mass = 40;
                body.linearDamping = .05f;
                body.angularDamping = .1f;
                body.linearVelocity = Vector3.down;
                cubes[i] = box.gameObject.AddComponent<CastleBlock>();
            }
            return cubes;
        }
    }
}
