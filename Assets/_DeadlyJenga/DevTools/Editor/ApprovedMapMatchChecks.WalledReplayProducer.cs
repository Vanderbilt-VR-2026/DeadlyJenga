using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.World.Hazards;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        const string WalledReplayProducerScope = "walled-replay-producer";

        public static void RunWalledWholeMapReplayProducer() => Start("mode-walled-castle::" + WalledReplayProducerScope);

        sealed class WalledReplayProducer
        {
            const int BodyCount = 4183, OverlapCount = 101, AftermathCount = 26, AftermathTicks = 50;
            const int FileLimit = 32 * 1024 * 1024, Version = 1;
            const uint Magic = 0x31505257;
            const double RecorderLimitMs = 2500;
            static readonly FieldInfo WetTargets = typeof(TsunamiHazard).GetField("wetTargets",
                BindingFlags.Instance | BindingFlags.NonPublic);

            readonly CastlePlaySession session;
            readonly CastleGenerator world;
            readonly IReadOnlyList<Rigidbody> currentBodies;
            readonly Rigidbody[] bodies;
            readonly BoxCollider[] boxes;
            readonly HashSet<CastleBlock> authoredReceivers;
            readonly MixedHazards hazards;
            readonly MapDisasterTier tier;
            readonly int worldRevision;
            readonly float fixedStep;
            readonly byte[] signature;
            readonly BodySample[] samples = new BodySample[BodyCount * (OverlapCount + AftermathCount)];
            readonly StepSample[] steps = new StepSample[OverlapCount + AftermathCount];
            string failure;
            double lastFixed, captureTotalMs;
            int overlap, aftermath, aftermathTicks, restarts;
            bool sampled;

            public bool Finished => failure != null || aftermath == AftermathCount;

            struct BodySample
            {
                public Pose pose;
                public Vector3 linear, spin;
                public byte flags;

                public bool Active => (flags & 1) != 0;
                public bool Sinking => (flags & 8) != 0;
            }

            struct StepSample
            {
                public double time, physicsMs, recorderMs;
                public int wetReceivers, wetAuthored;
                public Vector3 waveCenter, tornadoCenter;
                public float waveHeight;
            }

            public static WalledReplayProducer TryCreate(CastlePlaySession session, IWorldQuery world, string mapId,
                MapDisasterTier tier, MixedHazards hazards)
            {
                if (!Check(mapId == "mode-walled-castle" && world is CastleGenerator && hazards.HasFullCatalog &&
                    Application.isEditor && session.HasWorldAuthority && session.Multiplayer == null &&
                    session.gameObject.scene.GetPhysicsScene() == Physics.defaultPhysicsScene &&
                    world.Blocks.Count == BodyCount && Math.Abs(Time.fixedDeltaTime - .02f) < .000001f && WetTargets != null,
                    "Walled producer uses the full authored offline Game, fixed step and real triple hazard catalog"))
                    return null;

                var originals = world.Blocks.ToArray();
                var boxes = new BoxCollider[originals.Length];
                var authored = new HashSet<CastleBlock>();
                for (int i = 0; i < originals.Length; i++)
                {
                    var body = originals[i];
                    if (!body || !body.TryGetComponent<CastleBlock>(out var block) || !authored.Add(block) ||
                        !body.TryGetComponent(out boxes[i]) || !boxes[i].enabled || boxes[i].isTrigger ||
                        boxes[i].attachedRigidbody != body || !body.gameObject.activeInHierarchy)
                    {
                        Check(false, $"stable authored block {i} does not own its expected solid BoxCollider");
                        return null;
                    }
                }

                var layoutAsset = Resources.Load<TextAsset>("WalledCastleBlender");
                if (!Check(layoutAsset, "read the actual Walled layout asset to bind the replay"))
                    return null;
                return new WalledReplayProducer(session, (CastleGenerator)world, originals, boxes, authored,
                    tier, hazards, layoutAsset.bytes);
            }

            WalledReplayProducer(CastlePlaySession session, CastleGenerator world, Rigidbody[] originals,
                BoxCollider[] boxes, HashSet<CastleBlock> authored, MapDisasterTier tier, MixedHazards hazards, byte[] layout)
            {
                this.session = session;
                this.world = world;
                this.boxes = boxes;
                this.hazards = hazards;
                this.tier = tier;
                currentBodies = world.Blocks;
                bodies = originals;
                authoredReceivers = authored;
                fixedStep = Time.fixedDeltaTime;
                worldRevision = world.Revision;
                signature = CaptureSourceSignature(layout);
            }

            byte[] CaptureSourceSignature(byte[] layout)
            {
                using var hash = SHA256.Create();
                using var memory = new MemoryStream();
                using var writer = new BinaryWriter(memory);
                writer.Write("mode-walled-castle");
                writer.Write(Application.unityVersion);
                writer.Write(Application.version);
                writer.Write(typeof(ApprovedMapMatchChecks).Assembly.ManifestModule.ModuleVersionId.ToByteArray());
                writer.Write(typeof(CastleBlock).Assembly.ManifestModule.ModuleVersionId.ToByteArray());
                writer.Write(hash.ComputeHash(layout));
                writer.Write(worldRevision);
                writer.Write((int)Physics.simulationMode);
                NetWire.Write(writer, Physics.gravity);
                writer.Write(Physics.defaultSolverIterations);
                writer.Write(Physics.defaultSolverVelocityIterations);
                writer.Write(world.SaveLayout());
                NetWire.Write(writer, new Pose(world.Root.position, world.Root.rotation));
                NetWire.Write(writer, world.Root.lossyScale);
                writer.Write(BodyCount);

                for (int i = 0; i < BodyCount; i++)
                {
                    var body = bodies[i];
                    var box = boxes[i];
                    writer.Write(i);
                    writer.Write(body.name);
                    writer.Write(box.gameObject.layer);
                    writer.Write(box.excludeLayers.value);
                    writer.Write(box.layerOverridePriority);
                    NetWire.Write(writer, box.center);
                    NetWire.Write(writer, box.size);
                    NetWire.Write(writer, box.transform.lossyScale);
                    writer.Write(box.contactOffset);
                    var material = box.sharedMaterial;
                    writer.Write(material ? material.name : "");
                    if (material)
                    {
                        writer.Write(material.staticFriction);
                        writer.Write(material.dynamicFriction);
                        writer.Write(material.bounciness);
                        writer.Write((int)material.frictionCombine);
                        writer.Write((int)material.bounceCombine);
                    }
                    writer.Write(body.mass);
                    writer.Write(body.linearDamping);
                    writer.Write(body.angularDamping);
                    writer.Write(body.useGravity);
                    writer.Write(body.solverIterations);
                    writer.Write(body.solverVelocityIterations);
                    writer.Write((int)body.constraints);
                    writer.Write((int)body.collisionDetectionMode);
                    WriteBody(writer, ReadBody(i));
                }
                writer.Flush();
                return memory.ToArray();
            }

            public void Record(double physicsMs)
            {
                if (Finished) return;
                long start = Stopwatch.GetTimestamp();
                try
                {
                    double now = Time.fixedTimeAsDouble;
                    if (!ReferenceEquals(Services.World, world) || !world || world.Revision != worldRevision ||
                        !ReferenceEquals(world.Blocks, currentBodies) || currentBodies.Count != BodyCount ||
                        !session || !session.HasWorldAuthority || session.Multiplayer != null ||
                        session.Modes.Frame.phase != RoundPhase.Playing || Services.Rewind?.Rewinding == true ||
                        Time.fixedDeltaTime != fixedStep || !double.IsFinite(physicsMs) ||
                        (sampled && Math.Abs(now - lastFixed - fixedStep) > .000002))
                    {
                        failure = "world, authority, round, rewind or fixed cadence changed during capture";
                        return;
                    }

                    lastFixed = now;
                    sampled = true;
                    if (overlap < OverlapCount)
                    {
                        var wave = hazards.WaveHazard;
                        if (!wave || wave.LastTargetCount == 0 ||
                            !hazards.IsEffectiveOverlap(out var tornadoCenter))
                        {
                            BreakContact();
                            return;
                        }
                        if (WetTargets.GetValue(wave) is not IDictionary wet || wet.Count != wave.LastTargetCount)
                        {
                            failure = "the actual wave target collection or count could not be verified";
                            return;
                        }

                        int authored = 0;
                        foreach (DictionaryEntry receiver in wet)
                            if (receiver.Key is CastleBlock block && authoredReceivers.Contains(block)) authored++;
                        if (authored == 0)
                        {
                            BreakContact();
                            return;
                        }

                        var waveFrame = wave.Wave;
                        if (!Capture(overlap++, now, physicsMs, start, wet.Count, authored, waveFrame, tornadoCenter))
                            return;
                        // Stop only in this diagnostic, at this exact native boundary before the next fixed step.
                        if (overlap == OverlapCount)
                            DemoDisasters.StopAll(session);
                    }
                    else
                    {
                        if (!hazards.AllEnded)
                        {
                            failure = "a hazard remained active after the recorded stop boundary";
                            return;
                        }
                        aftermathTicks++;
                        if (aftermathTicks == 1 || aftermathTicks % 2 == 0)
                            Capture(OverlapCount + aftermath++, now, physicsMs, start, 0, 0, default, default);
                    }
                }
                catch (Exception error)
                {
                    failure = $"fixed-step producer failed: {error.Message}";
                }
                finally
                {
                    captureTotalMs += ReplayMilliseconds(start);
                    if (captureTotalMs > RecorderLimitMs)
                        failure ??= $"recording overhead exceeded {RecorderLimitMs:F0} ms";
                }
            }

            void BreakContact()
            {
                if (overlap > 0) restarts++;
                overlap = 0;
            }

            bool Capture(int frame, double now, double physicsMs, long start, int wet, int wetAuthored,
                WaveFrame wave, Vector3 tornadoCenter)
            {
                for (int index = 0; index < BodyCount; index++)
                {
                    if (currentBodies[index] != bodies[index] || !bodies[index] || !boxes[index])
                    {
                        failure = $"authored block {index} was replaced instead of retired";
                        return false;
                    }
                    var sample = ReadBody(index);
                    if (!float.IsFinite(sample.pose.position.sqrMagnitude) ||
                        !float.IsFinite(Quaternion.Dot(sample.pose.rotation, sample.pose.rotation)) ||
                        !float.IsFinite(sample.linear.sqrMagnitude) || !float.IsFinite(sample.spin.sqrMagnitude))
                    {
                        failure = $"authored block {index} has a non-finite native sample";
                        return false;
                    }
                    samples[frame * BodyCount + index] = sample;
                }

                steps[frame] = new StepSample
                {
                    time = now,
                    physicsMs = physicsMs,
                    recorderMs = ReplayMilliseconds(start),
                    wetReceivers = wet,
                    wetAuthored = wetAuthored,
                    waveCenter = wave.center,
                    waveHeight = wave.height,
                    tornadoCenter = tornadoCenter
                };
                return true;
            }

            BodySample ReadBody(int index)
            {
                var body = bodies[index];
                bool active = body.gameObject.activeInHierarchy;
                bool kinematic = body.isKinematic;
                bool asleep = !kinematic && body.IsSleeping();
                bool sinking = world.Debris && world.Debris.IsSinking(body);
                return new BodySample
                {
                    pose = new Pose(body.position, body.rotation),
                    linear = kinematic ? Vector3.zero : body.linearVelocity,
                    spin = kinematic ? Vector3.zero : body.angularVelocity,
                    flags = (byte)((active ? 1 : 0) | (kinematic ? 2 : 0) | (asleep ? 4 : 0) |
                        (sinking ? 8 : 0) | (boxes[index].enabled ? 16 : 0))
                };
            }

            public void Complete()
            {
                if (!Check(failure == null && overlap == OverlapCount && aftermath == AftermathCount &&
                    aftermathTicks == AftermathTicks && hazards.AllEnded,
                    $"producer contiguous contact={overlap}/{OverlapCount} aftermath={aftermath}/{AftermathCount} " +
                    $"fixedTicksAfterStop={aftermathTicks} restarted={restarts} recorderMs={captureTotalMs:F1} " +
                    $"reason={failure ?? (Finished ? "complete" : "cap before complete clip")}"))
                    return;

                int end = (OverlapCount + AftermathCount - 1) * BodyCount;
                int departed = 0, retired = 0, sinking = 0;
                for (int i = 0; i < BodyCount; i++)
                {
                    if ((samples[end + i].pose.position - samples[i].pose.position).sqrMagnitude > 1) departed++;
                    if (samples[i].Active && !samples[end + i].Active) retired++;
                    if (samples[end + i].Sinking) sinking++;
                }
                if (!Check(departed > 0, "authored originals moved over a metre during the captured real run"))
                    return;

                string prefix = "WalledWholeMapReplay-" + Guid.NewGuid().ToString("N");
                string path = ProjectPath.Report(prefix + ".bin");
                string temporary = path + ".pending";
                long bytes;
                string digest;
                long writeStarted = Stopwatch.GetTimestamp();
                try
                {
                    using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (var writer = new BinaryWriter(file))
                    {
                        WriteArtifact(writer);
                        writer.Flush();
                        bytes = file.Length;
                        if (bytes > FileLimit) throw new InvalidDataException("replay exceeded its local artifact limit");
                    }
                    using var hash = SHA256.Create();
                    using (var saved = File.OpenRead(temporary)) digest = Hex(hash.ComputeHash(saved));
                    File.Move(temporary, path);
                    File.WriteAllText(ProjectPath.Report(prefix + ".sha256"), $"{digest}  {Path.GetFileName(path)}\n");
                }
                finally
                {
                    if (File.Exists(temporary)) File.Delete(temporary);
                }

                Check(true, $"sealed native Walled clip file={Path.GetFileName(path)} sha256={digest} bytes={bytes} " +
                    $"overlapSim={steps[OverlapCount - 1].time - steps[0].time:F3}s " +
                    $"afterStopSim={steps[^1].time - steps[OverlapCount - 1].time:F3}s departed={departed} retired={retired} sinking={sinking}");
                Note($"WALLED REPLAY wetAuthoredMin/Max={steps.Take(OverlapCount).Min(frame => frame.wetAuthored)}/" +
                    $"{steps.Take(OverlapCount).Max(frame => frame.wetAuthored)} " +
                    $"sourceSignature={HashSignature()} serializationAndSealMs={ReplayMilliseconds(writeStarted):F1} " +
                    $"nativeP95Ms={ReplayPercentile(steps.Select(frame => frame.physicsMs).ToArray()):F3} " +
                    $"recorderP95Ms={ReplayPercentile(steps.Select(frame => frame.recorderMs).ToArray()):F3}");
            }

            string HashSignature()
            {
                using var hash = SHA256.Create();
                return Hex(hash.ComputeHash(signature));
            }

            void WriteArtifact(BinaryWriter writer)
            {
                writer.Write(Magic);
                writer.Write(Version);
                writer.Write(fixedStep);
                writer.Write(OverlapCount);
                writer.Write(AftermathCount);
                writer.Write((int)tier);
                writer.Write(signature.Length);
                writer.Write(signature);
                writer.Write(MixedHazardIds.Length);
                for (int i = 0; i < MixedHazardIds.Length; i++)
                {
                    writer.Write(MixedHazardIds[i]);
                    writer.Write(61429 + i);
                    var values = hazards.ConfiguredValues[i];
                    writer.Write(values.Length);
                    for (int parameter = 0; parameter < values.Length; parameter++)
                    {
                        writer.Write(hazards.ParameterId(i, parameter));
                        writer.Write(values[parameter]);
                    }
                }

                for (int frame = 0; frame < steps.Length; frame++)
                {
                    var step = steps[frame];
                    writer.Write(step.time);
                    writer.Write(step.physicsMs);
                    writer.Write(step.recorderMs);
                    writer.Write(step.wetReceivers);
                    writer.Write(step.wetAuthored);
                    NetWire.Write(writer, step.waveCenter);
                    writer.Write(step.waveHeight);
                    NetWire.Write(writer, step.tornadoCenter);
                    for (int index = 0; index < BodyCount; index++)
                        WriteBody(writer, samples[frame * BodyCount + index]);
                }
            }

            static void WriteBody(BinaryWriter writer, BodySample body)
            {
                writer.Write(body.flags);
                NetWire.Write(writer, body.pose);
                NetWire.Write(writer, body.linear);
                NetWire.Write(writer, body.spin);
            }

            static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }
    }
}
