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
        static IEnumerator CheckWalledFarSolidContract(IWorldQuery world)
        {
            var original = world.Blocks.Select(body => body ? body.GetComponent<BoxCollider>() : null)
                .FirstOrDefault(shape => shape && shape.enabled && !shape.isTrigger);
            if (!Check(original, "selected the authored normal Castle box as the filter reference"))
                yield break;

            var scene = SceneManager.CreateScene("Walled far-contact contract",
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var physics = scene.GetPhysicsScene();
            var shell = WitnessBox(scene, Layers.Block, Vector3.zero, Vector3.one, kinematic: true);
            shell.includeLayers = original.includeLayers;
            shell.excludeLayers = original.excludeLayers;
            shell.layerOverridePriority = original.layerOverridePriority;
            var mover = WitnessBox(scene, Layers.Block, new Vector3(-2, 0, 0), Vector3.one * .35f, kinematic: false);
            var proxy = WitnessBox(scene, Layers.Surface, new Vector3(0, 0, 4), Vector3.one, kinematic: true);
            proxy.excludeLayers = ~(1 << Layers.Survivor);
            proxy.layerOverridePriority = 10;
            var originalExclude = shell.excludeLayers;
            int originalPriority = shell.layerOverridePriority;
            AsyncOperation unload = null;
            try
            {
                float NativeRun()
                {
                    var body = mover.attachedRigidbody;
                    body.position = new Vector3(-2, 0, 0);
                    body.linearVelocity = Vector3.right * 8;
                    body.angularVelocity = Vector3.zero;
                    body.WakeUp();
                    for (int i = 0; i < 25; i++) physics.Simulate(.02f);
                    return body.position.x;
                }

                var blockOrigin = new Vector3(0, 3, 0);
                var surfaceOrigin = new Vector3(0, 3, 4);
                float normalStop = NativeRun();
                var filter = new CastleDebris.WalledFarColliderOverride(shell);
                proxy.enabled = false;
                float filteredTravel = NativeRun();
                bool blockQuery = physics.Raycast(blockOrigin, Vector3.down, out var hit, 6, 1 << Layers.Block,
                    QueryTriggerInteraction.Ignore) && hit.collider == shell;
                bool blockSweep = physics.SphereCast(blockOrigin, .06f, Vector3.down, out var sweepHit, 6,
                    1 << Layers.Block, QueryTriggerInteraction.Ignore) && sweepHit.collider == shell;
                bool surfaceAbsent = !physics.Raycast(surfaceOrigin, Vector3.down, 6, 1 << Layers.Surface,
                    QueryTriggerInteraction.Ignore);
                Check(!shell.isTrigger && blockQuery && blockSweep && normalStop < 0 && filteredTravel > 1,
                    $"non-trigger Block ray and sweep survive while native contact is excluded ({normalStop:F2}->{filteredTravel:F2})");
                Check(surfaceAbsent, "suppressed survivor proxy leaves no Surface traversal query");

                filter.Restore(shell);
                proxy.enabled = true;
                float restoredStop = NativeRun();
                bool surfaceRestored = physics.Raycast(surfaceOrigin, Vector3.down, out var surfaceHit, 6,
                    1 << Layers.Surface, QueryTriggerInteraction.Ignore) && surfaceHit.collider == proxy;
                Check(restoredStop < 0 && shell.excludeLayers == originalExclude &&
                    shell.layerOverridePriority == originalPriority && !shell.isTrigger && surfaceRestored,
                    "native contacts and exact per-shape filters return and the Surface proxy is queryable");
            }
            finally
            {
                unload = SceneManager.UnloadSceneAsync(scene);
            }
            float deadline = Time.realtimeSinceStartup + 5;
            while (unload != null && !unload.isDone && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(unload != null && unload.isDone, "isolated PhysicsScene unloaded");
        }

        static BoxCollider WitnessBox(Scene scene, int layer, Vector3 position, Vector3 size, bool kinematic)
        {
            var go = new GameObject("Castle layer override witness") { layer = layer };
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = position;
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = kinematic;
            body.useGravity = false;
            body.collisionDetectionMode = kinematic ? CollisionDetectionMode.Discrete : CollisionDetectionMode.ContinuousDynamic;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }
    }
}
