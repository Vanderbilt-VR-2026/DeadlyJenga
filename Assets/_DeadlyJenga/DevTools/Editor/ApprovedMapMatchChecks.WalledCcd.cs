using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        public static void RunMixedDisastersWalledSpeculative() => Start("mode-walled-castle::mixed-walled-speculative");
        public static void RunMixedDisastersWalledDiscrete() => Start("mode-walled-castle::mixed-walled-discrete");

        static CollisionDetectionMode? WalledCcdMode(string scope) => scope switch
        {
            "mixed-walled-speculative" => CollisionDetectionMode.ContinuousSpeculative,
            "mixed-walled-discrete" => CollisionDetectionMode.Discrete,
            _ => null
        };

        sealed class WalledCcdContrast : IDisposable
        {
            readonly List<(Rigidbody body, CollisionDetectionMode original, float halfDiagonal, float thickness)> blocks;
            readonly CollisionDetectionMode mode;

            public WalledCcdContrast(IWorldQuery world, CollisionDetectionMode mode)
            {
                this.mode = mode;
                blocks = new(world.Blocks.Count);
                foreach (var body in world.Blocks)
                {
                    if (!body || body.isKinematic || !body.gameObject.activeInHierarchy ||
                        !body.TryGetComponent<BoxCollider>(out var box) || !box.enabled || box.isTrigger) continue;
                    var scale = body.transform.lossyScale;
                    var size = Vector3.Scale(box.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                    float thickness = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
                    blocks.Add((body, body.collisionDetectionMode, size.magnitude * .5f, thickness));
                }
                int continuous = 0, sleeping = 0;
                foreach (var (body, original, _, _) in blocks)
                {
                    if (original == CollisionDetectionMode.ContinuousDynamic) continuous++;
                    bool wasSleeping = body.IsSleeping();
                    if (wasSleeping) sleeping++;
                    body.collisionDetectionMode = mode;
                    if (wasSleeping && !body.IsSleeping()) body.Sleep();
                }
                Check(blocks.Count == 4183 && continuous == blocks.Count,
                    $"Walled CCD arm starts from all authored ContinuousDynamic boxes ({continuous}/{blocks.Count})");
                Note($"WALLED CCD {mode} begin boxes={blocks.Count} sleeping={sleeping}; changes apply after the untouched phase");
                Observe("configured");
            }

            public void Observe(string phase)
            {
                int active = 0, alternate = 0, excessiveTravel = 0;
                float maximumSpeed = 0;
                foreach (var (body, _, radius, thickness) in blocks)
                {
                    if (!body || !body.gameObject.activeInHierarchy || body.isKinematic) continue;
                    active++;
                    if (body.collisionDetectionMode == mode) alternate++;
                    float speed = body.linearVelocity.magnitude;
                    maximumSpeed = Mathf.Max(maximumSpeed, speed);
                    // The surface can move more than the smallest box dimension by translation or rotation.
                    if ((speed + body.angularVelocity.magnitude * radius) * Time.fixedDeltaTime > thickness)
                        excessiveTravel++;
                }
                Note($"WALLED CCD {mode} {phase} applied={alternate}/{active} " +
                     $"speedMax={maximumSpeed:F2}m/s surfaceTravelOverSmallestDimension={excessiveTravel}");
                Check(active > 0 && alternate >= active * .9f,
                    $"Walled {mode} remains present on at least 90% of active native bodies at {phase}");
            }

            public void Dispose()
            {
                foreach (var (body, original, _, _) in blocks)
                    if (body && !body.isKinematic && body.collisionDetectionMode != original)
                        body.collisionDetectionMode = original;
            }
        }
    }
}
