using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        const string WalledReplayConsumerScope = "walled-replay-consumer";
        const string WalledReplayOptimizedScope = "walled-replay-optimized";
        const string ReplayProducerCommit = "fa019c828922cd94e13469de57d914a9d9950cb4";
        const int ReplayWorldBlocks = 4183;
        const int ReplayFileCap = 32 * 1024 * 1024;
        const float ReplayPositionTolerance = .001f;

        public static void RunWalledWholeMapReplayConsumer() => Start("mode-walled-castle::" + WalledReplayConsumerScope);

        public static void RunWalledWholeMapReplayConsumerOptimized() => Start("mode-walled-castle::" + WalledReplayOptimizedScope);

        static IEnumerator CheckWalledWholeMapReplay(CastlePlaySession session, CastleSurvivor player, IWorldQuery world, bool optimized)
        {
            var castle = world as CastleGenerator;
            if (!Check(castle && session.HasWorldAuthority && session.Multiplayer == null && world.Blocks.Count == ReplayWorldBlocks,
                "consumer starts in the offline 4,183-block Walled game"))
                yield break;

            if (session.SurvivorBots is { } bots)
            {
                bots.AutoFill = false;
                bots.TargetPopulation = 0;
                bots.Clear();
            }
            session.HandBots?.Clear();

            var profile = new MixedBodyProfile(world);
            var untouched = new MixedPhase();
            yield return SampleMixedPhase("mode-walled-castle", "replay-consumer-untouched", world, 3, 35, untouched, profile);
            if (!Check(untouched.Completed, "consumer settled for the same initial interval as the producer")) yield break;

            if (!TryReadWholeMapReplay(castle, out var clip)) yield break;

            using var replay = new WholeMapPlayback(session, castle, clip, optimized);
            Rigidbody probe = null;
            try
            {
                var reference = replay.FindProbe();
                if (!Check(reference.body, "choose an exterior original with a clear Block probe corridor"))
                    yield break;

                replay.HoldOriginals();
                probe = CreateReplayContactProbe(reference.start);
                yield return WaitForReplayProbe(probe, WorldReplayProbeSeconds);
                float filteredTravel = probe.position.x - reference.start.x;
                DestroyReplayProbe(probe);
                probe = null;

                float anchorShift = replay.ApplyContactAnchor();
                Note($"WALLED REPLAY test stages the recorded first-contact anchor; maximum pristine-to-anchor shift={anchorShift:F3}m");
                Check(replay.VerifyOriginalQueries(), "the live scene still casts to exact original Block and Surface owners");
                if (Check(player && player.Alive, "actual survivor is available for anchor-time motor checks"))
                {
                    int motor = TryTraversal(player, world);
                    Check(motor != 0, $"real survivor motor finds a supported climb or vault on the staged anchor (bits={motor})");
                }

                var playback = new MixedPhase();
                yield return SampleMixedPhase("mode-walled-castle", "replay-consumer-live", world, 3.5f, 135, playback, profile,
                    () => replay.Finished, afterPhysics: replay.Readback, beforePhysics: replay.Advance);
                Check(replay.Completed, $"verified actual fixed replay steps={replay.VerifiedTicks}/{clip.FinalTick + 1} " +
                    $"reason={replay.Failure ?? "complete"}");

                if (!replay.Completed) yield break;
                Check(replay.InjectDivergence(), "a five-centimetre original-body divergence invalidates the active replay");
                replay.RestoreOriginals();
                Check(replay.NativeStateRestored(), "invalidation restores all native originals to the exact pristine checkpoint");

                probe = CreateReplayContactProbe(reference.start);
                yield return WaitForReplayProbe(probe, WorldReplayProbeSeconds);
                float nativeTravel = probe.position.x - reference.start.x;
                Check(filteredTravel > 1.7f && nativeTravel < 1.1f,
                    $"actual dynamic probe crosses replay-filtered originals and contacts restored native originals " +
                    $"(travel={filteredTravel:F3}/{nativeTravel:F3}m)");
                DestroyReplayProbe(probe);
                probe = null;
                replay.RestoreOriginals(finish: true);
                Check(replay.NativeStateRestored(), "post-control cleanup leaves the original native game state intact");
                replay.Report();
            }
            finally
            {
                DestroyReplayProbe(probe);
                replay.RestoreOriginals(finish: true);
            }
        }

        const float WorldReplayProbeSeconds = .40f;

        static Rigidbody CreateReplayContactProbe(Vector3 start)
        {
            var witness = new GameObject("Whole-map replay contact proof") { layer = Layers.Block };
            witness.transform.position = start;
            var probe = witness.AddComponent<Rigidbody>();
            probe.useGravity = false;
            probe.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            witness.AddComponent<SphereCollider>().radius = .08f;
            probe.linearVelocity = Vector3.right * 5;
            Physics.SyncTransforms();
            return probe;
        }

        static void DestroyReplayProbe(Rigidbody probe)
        {
            if (!probe) return;
            probe.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(probe.gameObject);
        }

        static IEnumerator WaitForReplayProbe(Rigidbody probe, float seconds)
        {
            double start = Time.fixedTimeAsDouble;
            double wall = Time.realtimeSinceStartupAsDouble;
            while (probe && Time.fixedTimeAsDouble - start < seconds - .00001 &&
                Time.realtimeSinceStartupAsDouble - wall < 20)
                yield return new WaitForFixedUpdate();
            Check(probe && Time.fixedTimeAsDouble - start >= seconds - .00001, "native contact probe completed its fixed-step window");
        }

        struct ReplayWorldPose
        {
            public Pose pose;
            public Vector3 linear, spin;
            public byte flags;
            public bool Active => (flags & 1) != 0;
            public bool Kinematic => (flags & 2) != 0;
            public bool Asleep => (flags & 4) != 0;
            public bool Sinking => (flags & 8) != 0;
            public bool ColliderEnabled => (flags & 16) != 0;
        }

        sealed class WholeMapReplayClip
        {
            public float fixedStep;
            public int[] ticks;
            public ReplayWorldPose[] poses;
            public int FinalTick => ticks[^1];
            public ReplayWorldPose PoseAt(int frame, int body) => poses[frame * ReplayWorldBlocks + body];
        }

        static bool TryReadWholeMapReplay(CastleGenerator castle, out WholeMapReplayClip clip)
        {
            clip = null;
            try
            {
                var request = new FileInfo(ProjectPath.Report("WalledReplayConsumer.request"));
                RequireReplay(request.Exists && request.Length <= 512, "explicit per-slot replay request is required");
                string[] lines = File.ReadAllLines(request.FullName);
                Guid producerMvid = default;
                RequireReplay(lines.Length == 4 && lines[0] == ReplayProducerCommit &&
                    Guid.TryParse(lines[3], out producerMvid), "request producer revision or fixture MVID is invalid");
                string clipName = lines[1];
                const string prefix = "WalledWholeMapReplay-";
                RequireReplay(clipName.Length == prefix.Length + 32 + 4 && clipName.StartsWith(prefix, StringComparison.Ordinal) &&
                    clipName.EndsWith(".bin", StringComparison.Ordinal) &&
                    Guid.TryParseExact(clipName.Substring(prefix.Length, 32), "N", out _),
                    "request must name one producer artifact basename");

                var digest = lines[2];
                var file = new FileInfo(ProjectPath.Report(clipName));
                var checksum = new FileInfo(ProjectPath.Report(Path.GetFileNameWithoutExtension(clipName) + ".sha256"));
                RequireReplay(file.Exists && file.Length is > 0 and <= ReplayFileCap &&
                    checksum.Exists && checksum.Length <= 160 && digest.Length == 64,
                    "exact clip or checksum is absent or outside its local cap");
                RequireReplay(File.ReadAllText(checksum.FullName).TrimEnd() == $"{digest}  {clipName}",
                    "companion checksum disagrees with the explicit request");

                byte[] bytes = File.ReadAllBytes(file.FullName);
                using var hash = SHA256.Create();
                string actual = BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                RequireReplay(actual == digest, "producer clip SHA-256 disagrees with the explicit request");

                using var reader = new BinaryReader(new MemoryStream(bytes, false));
                RequireReplay(reader.ReadUInt32() == 0x31505257 && reader.ReadInt32() == 1, "unrecognized Walled clip version");
                float step = reader.ReadSingle();
                int overlap = reader.ReadInt32(), after = reader.ReadInt32();
                RequireReplay(step == Time.fixedDeltaTime && overlap == 101 && after == 26 &&
                    reader.ReadInt32() == (int)MapDisasterTier.Low, "clip timing, tier or frame count does not match the witness");
                int signatureBytes = reader.ReadInt32();
                RequireReplay(signatureBytes is > 0 and <= 2 * 1024 * 1024, "initial source signature is outside its bound");
                var signature = reader.ReadBytes(signatureBytes);
                RequireReplay(signature.Length == signatureBytes, "truncated source signature");
                using (var signatures = new BinaryReader(new MemoryStream(signature, false)))
                    VerifyReplaySource(signatures, castle, producerMvid);

                RequireReplay(reader.ReadInt32() == MixedHazardIds.Length, "bad hazard count");
                for (int i = 0; i < MixedHazardIds.Length; i++)
                {
                    RequireReplay(reader.ReadString() == MixedHazardIds[i] && reader.ReadInt32() == 61429 + i,
                        "clip hazard or seed does not match the mixed witness");
                    int parameters = reader.ReadInt32();
                    RequireReplay(parameters is > 0 and <= 64, "bad hazard parameter count");
                    for (int parameter = 0; parameter < parameters; parameter++)
                    {
                        RequireReplay(reader.ReadString().Length is > 0 and <= 48, "invalid hazard parameter id");
                        NetWire.ReadNumber(reader);
                    }
                }

                int frames = overlap + after;
                var ticks = new int[frames];
                var poses = new ReplayWorldPose[frames * ReplayWorldBlocks];
                double origin = 0;
                for (int frame = 0; frame < frames; frame++)
                {
                    double stamp = reader.ReadDouble();
                    if (frame == 0) origin = stamp;
                    int expectedTick = frame < overlap ? frame : frame == overlap ? 101 : 100 + (frame - overlap) * 2;
                    double nativeMs = reader.ReadDouble(), recordingMs = reader.ReadDouble();
                    int wet = reader.ReadInt32(), authoredWet = reader.ReadInt32();
                    RequireReplay(double.IsFinite(stamp) && Math.Abs(stamp - origin - expectedTick * (double)step) < .00001 &&
                        double.IsFinite(nativeMs) && nativeMs >= 0 && double.IsFinite(recordingMs) && recordingMs >= 0 &&
                        (frame < overlap ? authoredWet > 0 && wet >= authoredWet : authoredWet == 0 && wet == 0),
                        "noncontiguous phase or invalid recorded native contact");
                    ticks[frame] = expectedTick;
                    NetWire.ReadVector(reader);
                    NetWire.ReadNumber(reader);
                    NetWire.ReadVector(reader);
                    for (int body = 0; body < ReplayWorldBlocks; body++)
                    {
                        var sample = ReadReplayPose(reader);
                        RequireReplay(frame == 0 || !sample.Active || poses[(frame - 1) * ReplayWorldBlocks + body].Active,
                            "an original reappears after a recorded retirement");
                        poses[frame * ReplayWorldBlocks + body] = sample;
                    }
                }
                RequireReplay(reader.BaseStream.Position == reader.BaseStream.Length, "unexpected trailing replay bytes");
                Note($"WALLED REPLAY accepted exact producer={lines[0]} file={clipName} sha256={actual} producerMvid={lines[3]} " +
                    $"consumerMvid={typeof(ApprovedMapMatchChecks).Assembly.ManifestModule.ModuleVersionId}");
                clip = new WholeMapReplayClip { fixedStep = step, ticks = ticks, poses = poses };
                return true;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException)
            {
                return Check(false, $"replay input rejected before changing the world ({error.Message})");
            }
        }

        static void VerifyReplaySource(BinaryReader reader, CastleGenerator castle, Guid producerMvid)
        {
            var layout = Resources.Load<TextAsset>("WalledCastleBlender");
            RequireReplay(layout && reader.ReadString() == "mode-walled-castle" &&
                reader.ReadString() == Application.unityVersion && reader.ReadString() == Application.version &&
                new Guid(reader.ReadBytes(16)) == producerMvid &&
                new Guid(reader.ReadBytes(16)) == typeof(CastleBlock).Assembly.ManifestModule.ModuleVersionId,
                "named map, loaded version or exact World/producer assembly signature differs");
            using var hash = SHA256.Create();
            RequireReplay(reader.ReadBytes(32).SequenceEqual(hash.ComputeHash(layout.bytes)) &&
                reader.ReadInt32() == castle.Revision && reader.ReadInt32() == (int)Physics.simulationMode &&
                NetWire.ReadVector(reader).Equals(Physics.gravity) && reader.ReadInt32() == Physics.defaultSolverIterations &&
                reader.ReadInt32() == Physics.defaultSolverVelocityIterations && reader.ReadString() == castle.SaveLayout() &&
                ReplayPoseMatches(new Pose(castle.Root.position, castle.Root.rotation), NetWire.ReadPose(reader)) &&
                castle.Root.lossyScale.Equals(NetWire.ReadVector(reader)) && reader.ReadInt32() == ReplayWorldBlocks,
                "layout, world revision, root pose or native physics configuration differs");

            for (int i = 0; i < ReplayWorldBlocks; i++)
            {
                var body = castle.Blocks[i];
                RequireReplay(body && body.TryGetComponent<BoxCollider>(out _), $"missing original solid body {i}");
                var box = body.GetComponent<BoxCollider>();
                RequireReplay(reader.ReadInt32() == i && reader.ReadString() == body.name &&
                    reader.ReadInt32() == box.gameObject.layer && reader.ReadInt32() == box.excludeLayers.value &&
                    reader.ReadInt32() == box.layerOverridePriority && NetWire.ReadVector(reader).Equals(box.center) &&
                    NetWire.ReadVector(reader).Equals(box.size) && NetWire.ReadVector(reader).Equals(box.transform.lossyScale) &&
                    reader.ReadSingle() == box.contactOffset && box.enabled && !box.isTrigger && box.attachedRigidbody == body,
                    $"authored identity or solid shape differs at ordered world block {i}");
                var material = box.sharedMaterial;
                string named = reader.ReadString();
                RequireReplay(named == (material ? material.name : ""), $"material mismatch at block {i}");
                if (material)
                    RequireReplay(reader.ReadSingle() == material.staticFriction && reader.ReadSingle() == material.dynamicFriction &&
                        reader.ReadSingle() == material.bounciness && reader.ReadInt32() == (int)material.frictionCombine &&
                        reader.ReadInt32() == (int)material.bounceCombine, $"native material properties differ at block {i}");
                RequireReplay(reader.ReadSingle() == body.mass && reader.ReadSingle() == body.linearDamping &&
                    reader.ReadSingle() == body.angularDamping && reader.ReadBoolean() == body.useGravity &&
                    reader.ReadInt32() == body.solverIterations && reader.ReadInt32() == body.solverVelocityIterations &&
                    reader.ReadInt32() == (int)body.constraints && reader.ReadInt32() == (int)body.collisionDetectionMode,
                    $"native dynamics differ at block {i}");

                var initial = ReadReplayPose(reader);
                RequireReplay(initial.Active && body.gameObject.activeInHierarchy && !initial.Sinking &&
                    !(castle.Debris && castle.Debris.IsSinking(body)) && initial.ColliderEnabled &&
                    initial.Kinematic == body.isKinematic &&
                    ReplayPoseMatches(new Pose(body.position, body.rotation), initial.pose) &&
                    (body.linearVelocity - initial.linear).sqrMagnitude < .0009f &&
                    (body.angularVelocity - initial.spin).sqrMagnitude < .0009f,
                    $"pristine captured start does not match actual native pose and motion at block {i}");
            }
            RequireReplay(reader.BaseStream.Position == reader.BaseStream.Length, "unexpected source signature bytes");
        }

        static ReplayWorldPose ReadReplayPose(BinaryReader reader)
        {
            byte flags = reader.ReadByte();
            RequireReplay((flags & ~31) == 0, "unknown replay body flags");
            return new ReplayWorldPose
            {
                flags = flags,
                pose = NetWire.ReadPose(reader),
                linear = NetWire.ReadVector(reader),
                spin = NetWire.ReadVector(reader)
            };
        }

        static void RequireReplay(bool condition, string detail)
        {
            if (!condition) throw new InvalidDataException(detail);
        }

        static bool ReplayPoseMatches(Pose observed, Pose expected) =>
            (observed.position - expected.position).sqrMagnitude <= ReplayPositionTolerance * ReplayPositionTolerance &&
            Quaternion.Angle(observed.rotation, expected.rotation) < .03f;

        sealed class WholeMapPlayback : IDisposable
        {
            readonly CastlePlaySession session;
            readonly CastleGenerator world;
            readonly WholeMapReplayClip clip;
            readonly Rigidbody[] bodies;
            readonly CastleBlock[] blocks;
            readonly BoxCollider[] boxes;
            readonly Transform[] transforms;
            readonly GameObject[] originals;
            readonly bool optimized;
            readonly ReplayBlockSample[] saved;
            readonly (LayerMask exclude, int priority, bool enabled)[] filters;
            readonly (CollisionDetectionMode detection, RigidbodyInterpolation interpolation, bool kinematic, bool sleeping)[] dynamics;
            readonly ReplayWorldPose[] expected = new ReplayWorldPose[ReplayWorldBlocks];
            readonly Pose[] observedBeforeApply = new Pose[ReplayWorldBlocks];
            readonly List<double> beforeMs = new(), preVerifyMs = new(), poseApplyMs = new(),
                surfaceMs = new(), syncMs = new(), physicsMs = new(), verifyMs = new();
            long poseWrites, poseSkips, colliderWrites, surfaceChecks;
            readonly HashSet<GameObject> owners;
            readonly int worldRevision;
            BlockTimeline timeline;
            double previousFixed, startFixed;
            int tick = -1, frame;
            bool held, restoreAtExit;

            public int VerifiedTicks { get; private set; }
            public string Failure { get; private set; }
            public bool Completed => VerifiedTicks == clip.FinalTick + 1 && Failure == null;
            public bool Finished => Completed || Failure != null;

            public WholeMapPlayback(CastlePlaySession session, CastleGenerator world, WholeMapReplayClip clip, bool optimized)
            {
                this.session = session;
                this.world = world;
                this.clip = clip;
                this.optimized = optimized;
                worldRevision = world.Revision;
                bodies = world.Blocks.ToArray();
                transforms = bodies.Select(body => body.transform).ToArray();
                originals = bodies.Select(body => body.gameObject).ToArray();
                blocks = bodies.Select(body => body.GetComponent<CastleBlock>()).ToArray();
                boxes = bodies.Select(body => body.GetComponent<BoxCollider>()).ToArray();
                saved = bodies.Select(ReplayBlockSample.Capture).ToArray();
                filters = boxes.Select(box => (box.excludeLayers, box.layerOverridePriority, box.enabled)).ToArray();
                dynamics = bodies.Select(body => (body.collisionDetectionMode, body.interpolation,
                    body.isKinematic, body.IsSleeping())).ToArray();
                owners = new HashSet<GameObject>(originals);
            }

            public (Rigidbody body, Vector3 start) FindProbe()
            {
                foreach (var i in Enumerable.Range(0, bodies.Length).OrderBy(index => boxes[index].bounds.min.x).Take(128))
                {
                    var bounds = boxes[i].bounds;
                    var start = new Vector3(bounds.min.x - .8f, bounds.center.y, bounds.center.z);
                    if (Physics.SphereCast(start, .08f, Vector3.right, out var hit, 1.4f,
                        (1 << Layers.Block) | 1, QueryTriggerInteraction.Ignore) && hit.collider == boxes[i])
                        return (bodies[i], start);
                }
                return default;
            }

            public void HoldOriginals()
            {
                held = restoreAtExit = true;
                if (Services.Rewind is BlockTimeline activeTimeline && activeTimeline.enabled)
                {
                    timeline = activeTimeline;
                    timeline.enabled = false;
                }
                GameEvents.Pushed += OnPushed;
                GameEvents.HazardStarted += OnHazard;
                for (int i = 0; i < bodies.Length; i++)
                {
                    bodies[i].collisionDetectionMode = CollisionDetectionMode.Discrete;
                    bodies[i].interpolation = RigidbodyInterpolation.None;
                    bodies[i].isKinematic = true;
                    boxes[i].layerOverridePriority = int.MaxValue;
                    boxes[i].excludeLayers = ~0;
                }
                Physics.SyncTransforms();
            }

            void OnPushed(GameObject actor, Vector3 force)
            {
                if (actor && owners.Contains(actor)) Failure ??= "ordinary gameplay push reached a replay-owned block";
            }

            void OnHazard(HazardType type, Vector3 position) => Failure ??= "another real hazard started";

            public float ApplyContactAnchor()
            {
                Apply(0, measured: false, checkedPrevious: false);
                float largest = 0;
                for (int i = 0; i < bodies.Length; i++)
                    largest = Mathf.Max(largest, (saved[i].pose.position - expected[i].pose.position).magnitude);
                return largest;
            }

            void Apply(int targetTick, bool measured, bool checkedPrevious)
            {
                while (frame + 1 < clip.ticks.Length && clip.ticks[frame + 1] <= targetTick) frame++;
                float blend = frame + 1 < clip.ticks.Length
                    ? (targetTick - clip.ticks[frame]) / (float)(clip.ticks[frame + 1] - clip.ticks[frame]) : 0;
                long step = Stopwatch.GetTimestamp();
                int written = 0, filterChanges = 0, checkedSurfaces = 0;
                for (int i = 0; i < bodies.Length; i++)
                {
                    var target = clip.PoseAt(frame, i);
                    if (blend > 0 && target.Active)
                    {
                        var next = clip.PoseAt(frame + 1, i);
                        if (next.Active)
                            target.pose = new Pose(Vector3.Lerp(target.pose.position, next.pose.position, blend),
                                Quaternion.Slerp(target.pose.rotation, next.pose.rotation, blend));
                    }
                    var previous = expected[i];
                    expected[i] = target;
                    if (!checkedPrevious || target.Active != previous.Active ||
                        !SameReplayPose(target.pose, previous.pose) || !SameReplayPose(target.pose, observedBeforeApply[i]))
                    {
                        bool active = checkedPrevious ? previous.Active : originals[i].activeSelf;
                        if (active != target.Active)
                            originals[i].SetActive(target.Active);
                        transforms[i].SetPositionAndRotation(target.pose.position, target.pose.rotation);
                        if (target.Active)
                        {
                            bodies[i].position = target.pose.position;
                            bodies[i].rotation = target.pose.rotation;
                        }
                        written++;
                    }

                    bool enabled = checkedPrevious ? previous.ColliderEnabled : boxes[i].enabled;
                    if (enabled != target.ColliderEnabled)
                    {
                        boxes[i].enabled = target.ColliderEnabled;
                        filterChanges++;
                    }
                }
                double poseTime = ReplayMilliseconds(step);

                // SyncSurface owns its pose and shape dirty checks, including edits outside playback.
                step = Stopwatch.GetTimestamp();
                for (int i = 0; i < bodies.Length; i++)
                {
                    if (!expected[i].Active) continue;
                    blocks[i].SyncSurface();
                    checkedSurfaces++;
                }
                double surfaceTime = ReplayMilliseconds(step);

                step = Stopwatch.GetTimestamp();
                Physics.SyncTransforms();
                double syncTime = ReplayMilliseconds(step);
                if (!measured) return;
                poseApplyMs.Add(poseTime);
                surfaceMs.Add(surfaceTime);
                syncMs.Add(syncTime);
                poseWrites += written;
                poseSkips += bodies.Length - written;
                colliderWrites += filterChanges;
                surfaceChecks += checkedSurfaces;
            }

            static bool SameReplayPose(Pose first, Pose second) =>
                first.position.Equals(second.position) && first.rotation.Equals(second.rotation);

            public bool VerifyOriginalQueries()
            {
                foreach (var i in Enumerable.Range(0, bodies.Length).Where(i => expected[i].Active).Take(128))
                {
                    var origin = boxes[i].bounds.center + Vector3.up * (boxes[i].bounds.extents.y + .25f);
                    if (!Physics.Raycast(origin, Vector3.down, out var block, 1, 1 << Layers.Block, QueryTriggerInteraction.Ignore) ||
                        block.collider != boxes[i]) continue;
                    if (Physics.Raycast(origin, Vector3.down, out var surface, 1, 1 << Layers.Surface, QueryTriggerInteraction.Ignore) &&
                        Climbables.TryGet(surface.collider, out var owner) && owner.Body == bodies[i] && owner.CanClimb)
                        return true;
                }
                return false;
            }

            public void Advance()
            {
                if (Finished) return;
                long before = Stopwatch.GetTimestamp();
                var now = Time.fixedTimeAsDouble;
                if (!held || !ReferenceEquals(Services.World, world) || world.Revision != worldRevision ||
                    world.Blocks.Count != bodies.Length || !session || !session.HasWorldAuthority || session.Multiplayer != null ||
                    session.Modes.Frame.phase != RoundPhase.Playing || Time.fixedDeltaTime != clip.fixedStep ||
                    (tick >= 0 && Math.Abs(now - previousFixed - clip.fixedStep) > .000002))
                {
                    Failure = "world, authority, phase or fixed clock changed";
                    return;
                }
                long verifyStart = Stopwatch.GetTimestamp();
                bool checkedPrevious = optimized && tick >= 0;
                if (tick >= 0 && !ReadExpected(rememberPose: checkedPrevious)) return;
                if (tick >= 0) preVerifyMs.Add(ReplayMilliseconds(verifyStart));
                if (tick < 0) startFixed = now;
                previousFixed = now;
                Apply(++tick, measured: true, checkedPrevious: checkedPrevious);
                beforeMs.Add(ReplayMilliseconds(before));
            }

            public void Readback(double native)
            {
                if (Finished || tick < 0) return;
                long before = Stopwatch.GetTimestamp();
                if (!ReadExpected()) return;
                verifyMs.Add(ReplayMilliseconds(before));
                physicsMs.Add(native);
                VerifiedTicks++;
            }

            bool ReadExpected(bool rememberPose = false)
            {
                var current = world.Blocks;
                if (current.Count != bodies.Length)
                {
                    Failure = $"world block count changed at tick {tick}";
                    return false;
                }
                for (int i = 0; i < bodies.Length; i++)
                {
                    var body = bodies[i];
                    var desired = expected[i];
                    if (current[i] != body || !body || !boxes[i] || !body.isKinematic ||
                        boxes[i].excludeLayers.value != ~0 || boxes[i].enabled != desired.ColliderEnabled ||
                        originals[i].activeSelf != desired.Active)
                        return FailOutput(i);

                    var observed = desired.Active
                        ? new Pose(body.position, body.rotation)
                        : new Pose(transforms[i].position, transforms[i].rotation);
                    bool matches = (observed.position - desired.pose.position).sqrMagnitude < .000001f &&
                        Quaternion.Angle(observed.rotation, desired.pose.rotation) < .03f;
                    if (!matches) return FailOutput(i);
                    if (rememberPose) observedBeforeApply[i] = observed;
                }
                return true;
            }

            bool FailOutput(int index)
            {
                Failure = $"original output diverged at tick {tick}, world block {index}";
                return false;
            }

            public bool InjectDivergence()
            {
                int index = Array.FindIndex(expected, sample => sample.Active);
                if (index < 0) return false;
                bodies[index].position += Vector3.forward * .05f;
                Physics.SyncTransforms();
                return !ReadExpected() && Failure != null;
            }

            public void RestoreOriginals(bool finish = false)
            {
                if (!held && !(finish && restoreAtExit)) return;
                GameEvents.Pushed -= OnPushed;
                GameEvents.HazardStarted -= OnHazard;
                for (int i = 0; i < bodies.Length; i++)
                {
                    var body = bodies[i];
                    if (!body || !boxes[i]) continue;
                    body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    body.isKinematic = true;
                    ApplyReplaySample(body, blocks[i], saved[i]);
                    boxes[i].excludeLayers = filters[i].exclude;
                    boxes[i].layerOverridePriority = filters[i].priority;
                    boxes[i].enabled = filters[i].enabled;
                    body.isKinematic = dynamics[i].kinematic;
                    body.collisionDetectionMode = dynamics[i].detection;
                    body.interpolation = dynamics[i].interpolation;
                    if (!body.isKinematic)
                    {
                        body.linearVelocity = saved[i].linear;
                        body.angularVelocity = saved[i].angular;
                        if (dynamics[i].sleeping) body.Sleep();
                        else body.WakeUp();
                    }
                }
                Physics.SyncTransforms();
                if (finish)
                {
                    if (timeline) timeline.enabled = true;
                    restoreAtExit = false;
                }
                held = false;
            }

            public bool NativeStateRestored() => Enumerable.Range(0, bodies.Length).All(i =>
                ReplaySampleMatches(bodies[i], saved[i]) && bodies[i].isKinematic == dynamics[i].kinematic &&
                bodies[i].collisionDetectionMode == dynamics[i].detection && bodies[i].interpolation == dynamics[i].interpolation &&
                boxes[i].excludeLayers == filters[i].exclude && boxes[i].layerOverridePriority == filters[i].priority &&
                boxes[i].enabled == filters[i].enabled &&
                (bodies[i].isKinematic || bodies[i].linearVelocity.Equals(saved[i].linear) &&
                    bodies[i].angularVelocity.Equals(saved[i].angular) && bodies[i].IsSleeping() == dynamics[i].sleeping));

            public void Report()
            {
                Note($"WALLED REPLAY variant={(optimized ? "exact-skip" : "write-all")} " +
                    $"livedFixed={previousFixed - startFixed:F3}s bodies={bodies.Length} " +
                    $"beforeStepVerifyApplySyncP95Ms={ReplayPercentile(beforeMs.ToArray()):F3} " +
                    $"preVerifyP95Ms={ReplayPercentile(preVerifyMs.ToArray()):F3} " +
                    $"poseApplyP95Ms={ReplayPercentile(poseApplyMs.ToArray()):F3} " +
                    $"surfaceP95Ms={ReplayPercentile(surfaceMs.ToArray()):F3} " +
                    $"syncTransformsP95Ms={ReplayPercentile(syncMs.ToArray()):F3} " +
                    $"nativePhysicsP95Ms={ReplayPercentile(physicsMs.ToArray()):F3} " +
                    $"afterStepReadbackP95Ms={ReplayPercentile(verifyMs.ToArray()):F3} " +
                    $"poseWrites={poseWrites} poseSkips={poseSkips} colliderWrites={colliderWrites} " +
                    $"surfaceChecks={surfaceChecks} finalInvalidation={Failure}");
            }

            public void Dispose() => RestoreOriginals(finish: true);
        }
    }
}
