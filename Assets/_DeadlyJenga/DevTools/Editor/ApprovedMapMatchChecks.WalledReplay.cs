using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        const string WalledReplayScope = "walled-presimulation-replay";
        const float WalledReplayStep = .02f;
        const int WalledReplayFrames = 151;
        static readonly int[] WalledReplayIndices = { 0, 1, 2, 3, 5, 6 };

        public static void RunWalledPresimulationReplay() => Start("mode-walled-castle::" + WalledReplayScope);

        readonly struct ReplayBlockSample
        {
            public readonly Pose pose;
            public readonly Vector3 linear, angular;
            public readonly bool active;

            public ReplayBlockSample(Pose pose, Vector3 linear, Vector3 angular, bool active)
            {
                this.pose = pose;
                this.linear = linear;
                this.angular = angular;
                this.active = active;
            }

            public static ReplayBlockSample Capture(Rigidbody body) => new(new Pose(body.position, body.rotation),
                body.linearVelocity, body.angularVelocity, body.gameObject.activeSelf);
        }

        static IEnumerator CheckWalledPresimulationReplay(IWorldQuery world)
        {
            var authored = world.Blocks;
            if (!Check(authored.Count == 4183 && WalledReplayIndices.All(index => authored[index] &&
                authored[index].gameObject.activeInHierarchy && authored[index].TryGetComponent<BoxCollider>(out var box) &&
                box.enabled && !box.isTrigger && box.attachedRigidbody == authored[index]),
                "select six authored Walled Castle blocks by stable world index"))
                yield break;

            var sources = WalledReplayIndices.Select(index => authored[index]).ToArray();
            var ground = sources.Min(body => body.GetComponent<BoxCollider>().bounds.min.y);
            var bounds = sources[0].GetComponent<BoxCollider>().bounds;
            foreach (var source in sources) bounds.Encapsulate(source.GetComponent<BoxCollider>().bounds);
            var support = new Bounds(new Vector3(bounds.center.x, ground - .5f, bounds.center.z),
                new Vector3(bounds.size.x + .6f, 1, bounds.size.z + .6f));

            var prepareScene = SceneManager.CreateScene("Walled authored replay preparation",
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var replayScene = SceneManager.CreateScene("Walled authored replay originals",
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            AsyncOperation prepareUnload = null, replayUnload = null;
            try
            {
                var preparationPhysics = prepareScene.GetPhysicsScene();
                var replayPhysics = replayScene.GetPhysicsScene();
                if (!Check(preparationPhysics.IsValid() && replayPhysics.IsValid() && preparationPhysics != replayPhysics &&
                    preparationPhysics != Physics.defaultPhysicsScene && replayPhysics != Physics.defaultPhysicsScene,
                    "source and playback use separate native physics scenes beside the ordinary Game"))
                    yield break;
                var prepare = MakeReplayBodies(prepareScene, sources);
                var targets = MakeReplayBodies(replayScene, sources);
                MakeReplayBox(prepareScene, "Preparation deck", support.center, support.size);
                MakeReplayBox(replayScene, "Replay deck", support.center, support.size);
                Physics.SyncTransforms();

                var saved = targets.Select(ReplayBlockSample.Capture).ToArray();
                var frames = RecordWalledReplay(preparationPhysics, prepare, ground - 2, out var preparation);
                var blob = EncodeWalledReplay(frames);
                File.WriteAllBytes(ProjectPath.Report("WalledPresimulationReplay.bin"), blob);
                using var sha = SHA256.Create();
                var sealedHash = sha.ComputeHash(blob);
                var corrupted = (byte[])blob.Clone();
                corrupted[^1] ^= 1;
                Check(DecodeWalledReplay(corrupted, sealedHash) == null,
                    "a modified recording is rejected before applying any pose");

                var tape = DecodeWalledReplay(blob, sealedHash);
                if (!Check(tape != null, "accept the sealed ordered replay with validated finite pose and velocity data"))
                    yield break;

                bool exactVelocities = true;
                for (int tick = 0; tick < WalledReplayFrames; tick++)
                for (int index = 0; index < targets.Length; index++)
                    exactVelocities &= tape[tick, index].linear.Equals(frames[tick, index].linear) &&
                        tape[tick, index].angular.Equals(frames[tick, index].angular);
                Check(exactVelocities, "recorded linear and angular velocities round-trip exactly as data");

                int last = WalledReplayFrames - 1;
                int retired = 0, displaced = 0;
                for (int index = 0; index < targets.Length; index++)
                {
                    if (!tape[last, index].active) retired++;
                    if ((tape[last, index].pose.position - tape[0, index].pose.position).sqrMagnitude > 1) displaced++;
                }
                Note($"WALLED REPLAY bodies={targets.Length} fixedFrames={WalledReplayFrames} " +
                    $"sourceIndices={string.Join(",", WalledReplayIndices)} bytes={blob.Length} " +
                    $"hash={BitConverter.ToString(sealedHash).Replace("-", "").ToLowerInvariant()} " +
                    $"preparationPhysicsP95Ms={ReplayPercentile(preparation):F3} retired={retired} displaced={displaced} " +
                    $"fixture_mvid={typeof(ApprovedMapMatchChecks).Assembly.ManifestModule.ModuleVersionId}");
                Check(retired > 0 && displaced > 0 && retired < targets.Length,
                    "real recorded forces move authored shapes and retire at least one while others stay playable");

                PlayWalledReplay(replayScene, targets, tape, saved);
            }
            finally
            {
                prepareUnload = SceneManager.UnloadSceneAsync(prepareScene);
                replayUnload = SceneManager.UnloadSceneAsync(replayScene);
            }

            float deadline = Time.realtimeSinceStartup + 5;
            while ((prepareUnload?.isDone == false || replayUnload?.isDone == false) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(prepareUnload?.isDone == true && replayUnload?.isDone == true,
                "both isolated physics scenes and all scratch collider proxies unload");
        }

        static Rigidbody[] MakeReplayBodies(Scene scene, Rigidbody[] sources)
        {
            return sources.Select((source, index) =>
            {
                var template = source.GetComponent<BoxCollider>();
                var body = MakeReplayBox(scene, $"Walled replay block {WalledReplayIndices[index]}",
                    source.position, template.size);
                body.transform.SetPositionAndRotation(source.position, source.rotation);
                body.transform.localScale = source.transform.lossyScale;
                var box = body.GetComponent<BoxCollider>();
                box.center = template.center;
                box.sharedMaterial = template.sharedMaterial;
                box.contactOffset = template.contactOffset;
                body.isKinematic = false;
                body.useGravity = source.useGravity;
                body.mass = source.mass;
                body.constraints = source.constraints;
                body.maxLinearVelocity = source.maxLinearVelocity;
                body.linearDamping = source.linearDamping;
                body.angularDamping = source.angularDamping;
                body.solverIterations = source.solverIterations;
                body.solverVelocityIterations = source.solverVelocityIterations;
                body.maxAngularVelocity = source.maxAngularVelocity;
                body.collisionDetectionMode = source.collisionDetectionMode;
                body.interpolation = source.interpolation;
                if (!source.automaticCenterOfMass) body.centerOfMass = source.centerOfMass;
                if (!source.automaticInertiaTensor)
                {
                    body.inertiaTensor = source.inertiaTensor;
                    body.inertiaTensorRotation = source.inertiaTensorRotation;
                }
                body.gameObject.AddComponent<CastleBlock>();
                box.excludeLayers = template.excludeLayers;
                box.layerOverridePriority = template.layerOverridePriority;
                return body;
            }).ToArray();
        }

        static Rigidbody MakeReplayBox(Scene scene, string name, Vector3 center, Vector3 size)
        {
            var root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = center;
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            root.AddComponent<BoxCollider>().size = size;
            return body;
        }

        static ReplayBlockSample[,] RecordWalledReplay(PhysicsScene physics, Rigidbody[] bodies, float retireHeight,
            out double[] physicsTimings)
        {
            var frames = new ReplayBlockSample[WalledReplayFrames, bodies.Length];
            var boxes = bodies.Select(body => body.GetComponent<BoxCollider>()).ToArray();
            physicsTimings = new double[WalledReplayFrames - 1];
            for (int tick = 0; tick < WalledReplayFrames; tick++)
            {
                if (tick == 12)
                {
                    bodies[1].AddForce(new Vector3(12, 2, 0), ForceMode.VelocityChange);
                    bodies[3].AddForce(new Vector3(10, 1, 0), ForceMode.VelocityChange);
                }

                if (tick > 0)
                {
                    long before = Stopwatch.GetTimestamp();
                    physics.Simulate(WalledReplayStep);
                    physicsTimings[tick - 1] = ReplayMilliseconds(before);
                }
                for (int index = 0; index < bodies.Length; index++)
                {
                    var body = bodies[index];
                    if (!body.gameObject.activeSelf)
                    {
                        frames[tick, index] = frames[tick - 1, index];
                        continue;
                    }
                    var sample = ReplayBlockSample.Capture(body);
                    if (boxes[index].bounds.max.y < retireHeight)
                    {
                        body.gameObject.SetActive(false);
                        sample = new ReplayBlockSample(sample.pose, sample.linear, sample.angular, false);
                    }
                    frames[tick, index] = sample;
                }
            }
            return frames;
        }

        static byte[] EncodeWalledReplay(ReplayBlockSample[,] samples)
        {
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            writer.Write(1);
            writer.Write(WalledReplayStep);
            writer.Write(WalledReplayFrames);
            writer.Write(WalledReplayIndices.Length);
            foreach (var index in WalledReplayIndices) writer.Write(index);

            foreach (var sample in samples)
            {
                NetWire.Write(writer, sample.pose);
                NetWire.Write(writer, sample.linear);
                NetWire.Write(writer, sample.angular);
                writer.Write(sample.active);
            }
            return buffer.ToArray();
        }

        static ReplayBlockSample[,] DecodeWalledReplay(byte[] bytes, byte[] expectedHash)
        {
            const int sampleBytes = 53;
            int expectedLength = 16 + WalledReplayIndices.Length * (4 + WalledReplayFrames * sampleBytes);
            if (bytes.Length != expectedLength) return null;
            using var sha = SHA256.Create();
            if (!sha.ComputeHash(bytes).SequenceEqual(expectedHash)) return null;
            using var reader = new BinaryReader(new MemoryStream(bytes, false));
            if (reader.ReadInt32() != 1 || reader.ReadSingle() != WalledReplayStep ||
                reader.ReadInt32() != WalledReplayFrames || reader.ReadInt32() != WalledReplayIndices.Length)
                return null;
            foreach (var index in WalledReplayIndices)
                if (reader.ReadInt32() != index) return null;

            var frames = new ReplayBlockSample[WalledReplayFrames, WalledReplayIndices.Length];
            try
            {
                for (int tick = 0; tick < WalledReplayFrames; tick++)
                for (int index = 0; index < WalledReplayIndices.Length; index++)
                {
                    var pose = NetWire.ReadPose(reader);
                    var linear = NetWire.ReadVector(reader);
                    var angular = NetWire.ReadVector(reader);
                    byte active = reader.ReadByte();
                    if (active > 1 || (tick == 0 && active != 1) ||
                        (tick > 0 && !frames[tick - 1, index].active && active == 1))
                        return null;
                    frames[tick, index] = new ReplayBlockSample(pose, linear, angular, active == 1);
                }
            }
            catch (InvalidDataException) { return null; }

            return frames;
        }

        static void PlayWalledReplay(Scene scene, Rigidbody[] bodies, ReplayBlockSample[,] tape, ReplayBlockSample[] saved)
        {
            var physics = scene.GetPhysicsScene();
            var blocks = bodies.Select(body => body.GetComponent<CastleBlock>()).ToArray();
            var boxes = bodies.Select(body => body.GetComponent<BoxCollider>()).ToArray();
            var filters = boxes.Select(box => (box.excludeLayers, box.layerOverridePriority)).ToArray();
            var detection = bodies.Select(body => body.collisionDetectionMode).ToArray();
            var sleeping = bodies.Select(body => body.IsSleeping()).ToArray();
            var interpolation = bodies.Select(body => body.interpolation).ToArray();
            float nonContactEnd = 0;
            Vector3 probeStart = default;
            try
            {
                for (int i = 0; i < bodies.Length; i++)
                {
                    boxes[i].layerOverridePriority = int.MaxValue;
                    boxes[i].excludeLayers = ~0;
                    bodies[i].collisionDetectionMode = CollisionDetectionMode.Discrete;
                    bodies[i].interpolation = RigidbodyInterpolation.None;
                    bodies[i].isKinematic = true;
                }

                bool exact = true;
                var playback = new double[WalledReplayFrames];
                var native = new double[WalledReplayFrames];
                for (int tick = 0; tick < WalledReplayFrames; tick++)
                {
                    long before = Stopwatch.GetTimestamp();
                    for (int index = 0; index < bodies.Length; index++)
                        ApplyReplaySample(bodies[index], blocks[index], tape[tick, index]);
                    Physics.SyncTransforms();
                    long beforePhysics = Stopwatch.GetTimestamp();
                    physics.Simulate(WalledReplayStep);
                    native[tick] = ReplayMilliseconds(beforePhysics);
                    playback[tick] = ReplayMilliseconds(before);

                    for (int index = 0; index < bodies.Length; index++)
                        exact &= bodies[index].isKinematic && boxes[index].excludeLayers.value == ~0 &&
                            ReplaySampleMatches(bodies[index], tape[tick, index]);

                    if (tick == 0)
                        Check(WalledReplaySupport(physics, blocks[2]), "kinematic replay geometry preserves Block identity, " +
                            "the actual Surface climb owner and vertical landing-capsule clearance");
                }
                Check(exact, "actual kinematic originals match every sealed pose and retirement after native steps");

                var expected = tape[0, 0];
                for (int index = 0; index < bodies.Length; index++)
                    ApplyReplaySample(bodies[index], blocks[index], tape[0, index]);
                bodies[0].position += new Vector3(0, 0, .05f);
                Check(!ReplaySampleMatches(bodies[0], expected),
                    "independent pose verification rejects a five-centimetre runtime divergence");
                ApplyReplaySample(bodies[0], blocks[0], expected);
                Physics.SyncTransforms();
                probeStart = boxes[0].bounds.center - Vector3.right * (boxes[0].bounds.extents.x + 1);
                nonContactEnd = ReplayContactProbe(scene, probeStart);
                Note($"WALLED REPLAY playbackApplySyncAndPhysicsP95Ms={ReplayPercentile(playback):F3} " +
                     $"playbackPhysicsP95Ms={ReplayPercentile(native):F3}");
            }
            finally
            {
                for (int index = 0; index < bodies.Length; index++)
                {
                    var body = bodies[index];
                    ApplyReplaySample(body, blocks[index], saved[index]);
                    boxes[index].excludeLayers = filters[index].excludeLayers;
                    boxes[index].layerOverridePriority = filters[index].layerOverridePriority;
                    body.isKinematic = false;
                    body.collisionDetectionMode = detection[index];
                    body.interpolation = interpolation[index];
                    body.linearVelocity = saved[index].linear;
                    body.angularVelocity = saved[index].angular;
                    if (sleeping[index]) body.Sleep();
                    else body.WakeUp();
                }
                Physics.SyncTransforms();
            }

            Check(bodies.Select((body, i) => !body.isKinematic && ReplaySampleMatches(body, saved[i]) &&
                body.linearVelocity == saved[i].linear && body.angularVelocity == saved[i].angular &&
                boxes[i].excludeLayers == filters[i].excludeLayers &&
                boxes[i].layerOverridePriority == filters[i].layerOverridePriority &&
                body.collisionDetectionMode == detection[i] && body.interpolation == interpolation[i] &&
                body.IsSleeping() == sleeping[i]).All(value => value),
                "restore every original pose, active state, native contact override and dynamic setting");
            float nativeEnd = ReplayContactProbe(scene, probeStart);
            Check(nonContactEnd - probeStart.x > 1.9f && nativeEnd - probeStart.x < 1.3f,
                $"independent probe crosses replay originals but contacts restored native blocks " +
                $"(travel={nonContactEnd - probeStart.x:F2}/{nativeEnd - probeStart.x:F2}m)");
        }

        static void ApplyReplaySample(Rigidbody body, CastleBlock block, ReplayBlockSample sample)
        {
            if (body.gameObject.activeSelf != sample.active)
                body.gameObject.SetActive(sample.active);
            body.transform.SetPositionAndRotation(sample.pose.position, sample.pose.rotation);
            if (!sample.active) return;
            body.position = sample.pose.position;
            body.rotation = sample.pose.rotation;
            block.SyncSurface();
        }

        static bool ReplaySampleMatches(Rigidbody body, ReplayBlockSample expected) =>
            body.gameObject.activeSelf == expected.active &&
            ((expected.active ? body.position : body.transform.position) - expected.pose.position).sqrMagnitude < .000001f &&
            Quaternion.Angle(expected.active ? body.rotation : body.transform.rotation, expected.pose.rotation) < .03f;

        static bool WalledReplaySupport(PhysicsScene physics, CastleBlock target)
        {
            var box = target.GetComponent<BoxCollider>();
            var origin = box.bounds.center + Vector3.up * (box.bounds.extents.y + 2);
            return physics.Raycast(origin, Vector3.down, out var hit, 3, 1 << Layers.Block, QueryTriggerInteraction.Ignore) &&
                hit.collider == box &&
                physics.Raycast(origin, Vector3.down, out var surface, 3, 1 << Layers.Surface, QueryTriggerInteraction.Ignore) &&
                Climbables.TryGet(surface.collider, out var owner) && ReferenceEquals(owner, target) && owner.CanClimb &&
                physics.OverlapCapsule(surface.point + Vector3.up * .30f, surface.point + Vector3.up * 1.5f,
                    .22f, new Collider[8], 1 << Layers.Surface, QueryTriggerInteraction.Ignore) == 0;
        }

        static float ReplayContactProbe(Scene scene, Vector3 start)
        {
            var probe = MakeReplayBox(scene, "Independent contact probe", start, Vector3.one * .12f);
            probe.isKinematic = false;
            probe.linearVelocity = Vector3.right * 6;
            Physics.SyncTransforms();
            var physics = scene.GetPhysicsScene();
            for (int i = 0; i < 20; i++) physics.Simulate(WalledReplayStep);
            float end = probe.position.x;
            probe.gameObject.SetActive(false);
            Object.Destroy(probe.gameObject);
            return end;
        }

        static double ReplayMilliseconds(long before) => (Stopwatch.GetTimestamp() - before) * 1000.0 / Stopwatch.Frequency;

        static double ReplayPercentile(double[] values)
        {
            Array.Sort(values);
            return values[(int)Math.Ceiling(values.Length * .95) - 1];
        }
    }
}
