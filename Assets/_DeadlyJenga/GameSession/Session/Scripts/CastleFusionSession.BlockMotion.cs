using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using Fusion;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleFusionSession
    {
        internal const int NativeColumnCount = PileupForecastColumn.Count;
        internal const uint NativeColumnPrefab = 100100;
        readonly NetworkObject[] nativeColumn = new NetworkObject[NativeColumnCount];
        internal bool IsNativeBlock(int index) => (uint)index < NativeColumnCount &&
            nativeColumn[index] && nativeColumn[index].IsValid;

        public int NativeForecastBlockCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < nativeColumn.Length; i++) if (IsNativeBlock(i)) count++;
                return count;
            }
        }

        internal Rigidbody NativeBody(int index)
        {
            if (!runner || !castle || !IsCurrentScene || MotionMapId != "block-spires" ||
                (!runner.IsServer && (!welcomed || castle.WaitingForWorld))) return null;
            var blocks = castle.MatchWorld?.Blocks;
            return blocks != null && index < blocks.Count ? blocks[index] : null;
        }

        internal void BindNativeBlock(int index, NetworkObject obj)
        {
            nativeColumn[index] = obj;
            if (!runner.IsServer) castle.StopStreamedBlock(index);
        }

        void PumpNativeColumn(IReadOnlyList<Rigidbody> blocks)
        {
            if (PoseOnlyBlockMotion || MotionMapId != "block-spires") return;
            for (int i = 0; i < Mathf.Min(NativeColumnCount, blocks.Count); i++)
            {
                var body = blocks[i];
                if (!body || !body.gameObject.activeSelf)
                {
                    if (IsNativeBlock(i)) runner.Despawn(nativeColumn[i]);
                    continue;
                }
                if (!IsNativeBlock(i) && !body.GetComponent<NetworkObject>())
                    runner.Spawn(NetworkPrefabId.FromRaw(NativeColumnPrefab + (uint)i), body.position, body.rotation);
            }
        }

        const int MotionPagesPerSample = 12;
        const float MotionPageMaxWait = .4f;
        const float CheckpointInterval = 3;
        const int BlocksPerPage = CastleBlockMotionPage.BlockCount;
        const float PositionThresholdSquared = .002f * .002f;
        const float RotationThresholdDot = .9999965f;

        readonly Dictionary<int, CastleBlockMotionPage> motionPages = new();
        readonly List<(int page, int mask, float score, float age)> dirtyMotionPages = new();
        readonly List<Vector3> motionObservers = new();
        readonly HashSet<(NetworkId page, PlayerRef player)> deprioritized = new();
        readonly int[] packedMotion = new int[BlocksPerPage * CastleBlockMotionPage.PoseWords];
        struct BlockSample
        {
            internal CastleLanProtocol.Pose pose;
            internal BlockMotionForecast forecast;
            internal bool active, settled;
        }

        readonly BlockMotionForecast[] packedForecasts = new BlockMotionForecast[BlocksPerPage];
        BlockSample[] sentBlocks, sampledBlocks;
        float[] forecastRadius;
        float[] lastMotionPageAt, motionDirtySince;
        Transform motionRoot;
        int motionRevision, motionSequence;
        double nextMotionSample;
        bool? motionOverride;
        bool forecastBlockMotion;
        public bool PoseOnlyBlockMotion => BlockForecastMap && !forecastBlockMotion;
        public bool CanToggleBlockForecast => CanToggleBlockStreaming && MotionStreamOn && BlockForecastMap;
        public void ToggleBlockForecast()
        {
            if (!CanToggleBlockForecast) return;
            forecastBlockMotion = !forecastBlockMotion;
            ClearMotionPages(true);
        }

        public int BlockSampleHz { get; private set; } = 15;
        public void CycleBlockSampleHz()
        {
            if (!CanToggleBlockStreaming || !MotionStreamOn) return;
            BlockSampleHz = BlockSampleHz == 15 ? 30 : BlockSampleHz == 30 ? 60 : 15;
            nextMotionSample = 0;
        }
        float lastLiveBlockAt = float.NegativeInfinity;
        bool MotionStreamOn => latestProvider && castle && castle.MatchWorld is ISyncedWorld &&
            motionOverride != false;

        public bool BlockForecastMap => MotionMapId is "block-spires" or "city-tower-exhibition" or "tower-lab-island";
        public int ForecastingBlocks => castle ? castle.ForecastingBlocks : 0;
        public float OldestBlockForecastSeconds => castle ? castle.OldestBlockForecastSeconds : 0;

        NetworkUpdateCounter motionPageTraffic, motionBlockTraffic, blockForecastTraffic;
        public NetworkUpdateCounter BlockForecastSamples => blockForecastTraffic;
        public NetworkUpdateCounter MotionPages => motionPageTraffic;
        public NetworkUpdateCounter MotionBlocks => motionBlockTraffic;
        public int PendingMotionPages { get; private set; }
        public float OldestDeferredMotionPageSeconds { get; private set; }
        public int SettledCheckpointCorrections => castle ? castle.SettledCheckpointCorrections : 0;
        public string MotionMapId => MatchSetup.MapId;
        public bool BlockStreaming => IsHost ? MotionStreamOn : castle && castle.BlockMotionActive;
        public bool CanToggleBlockStreaming => IsHost && CanUseDemoControls && latestProvider && castle.MatchWorld is ISyncedWorld;

        public void ToggleBlockStreaming()
        {
            if (!CanToggleBlockStreaming) return;
            motionOverride = !MotionStreamOn;
            if (!MotionStreamOn) ClearMotionPages(true);
        }

        internal bool AcceptBlockMotionPage(NetworkRunner source, int scene, int revision) =>
            AcceptLatestPage(source, scene) && castle.CanApplyBlockPage(revision);

        internal bool ApplyBlockMotion(int index, int sequence, CastleLanProtocol.Pose pose, bool active, bool settled, BlockMotionForecast forecast) =>
            castle.ApplyLiveBlock(index, sequence, pose, active, settled, forecast, runner);

        internal void RecordBlockPage(int slots, int changed, int forecasts)
        {
            int forecastBytes = forecasts * BlockMotionForecast.Words * sizeof(int);
            if (!IsHost && slots > 0) lastLiveBlockAt = Time.unscaledTime;
            motionPageTraffic.Record(slots * CastleBlockMotionPage.PoseBytes + forecastBytes);
            if (forecasts > 0) blockForecastTraffic.Record(forecastBytes, forecasts);
            if (changed > 0) motionBlockTraffic.Record(0, changed);
        }

        void ClearMotionPages(bool despawn)
        {
            if (despawn && runner && runner.IsRunning && runner.IsServer)
                foreach (var page in motionPages.Values)
                    if (page && page.Object && page.Object.IsValid)
                    {
                        ForgetRecipientPriorities(page.Object);
                        runner.Despawn(page.Object);
                    }
            if (despawn && runner && runner.IsRunning && runner.IsServer)
                foreach (var obj in nativeColumn)
                    if (obj && obj.IsValid) runner.Despawn(obj);
            Array.Clear(nativeColumn, 0, nativeColumn.Length);
            motionPages.Clear();
            dirtyMotionPages.Clear();
            lastLiveBlockAt = float.NegativeInfinity;
            motionRoot = null;
            nextMotionSample = 0;
            PendingMotionPages = 0;
            OldestDeferredMotionPageSeconds = 0;
        }

        void PumpBlockMotion()
        {
            if (!MotionStreamOn || !runner.IsServer) return;
            var world = castle.MatchWorld;
            var synced = (ISyncedWorld)world;
            var blocks = world.Blocks;
            if (motionRoot != synced.Root || motionRevision != synced.Revision || sentBlocks?.Length != blocks.Count)
            {
                ClearMotionPages(true);
                motionRoot = synced.Root;
                motionRevision = synced.Revision;
                SeedBlockMotion(blocks);
            }
            if (!HasAdmittedPeer()) return;
            double now = Time.unscaledTimeAsDouble;
            if (now < nextMotionSample) return;
            nextMotionSample = AdvanceNetworkDeadline(nextMotionSample, now, 1d / BlockSampleHz);

            motionObservers.Clear();
            foreach (var actor in castle.HumanPositions()) motionObservers.Add(actor.Value);
            castle.AddInteractiveBlockPositions(motionObservers);
            dirtyMotionPages.Clear();
            int deferred = 0;
            float oldestDeferred = 0;
            PumpNativeColumn(blocks);
            float sampleTime = runner.SimulationTime;
            float nearRange = BlockForecastMap ? BlockMotionForecast.NearDistance : 18;
            for (int page = 0; page < lastMotionPageAt.Length; page++)
            {
                int start = page * BlocksPerPage;
                int end = Mathf.Min(start + BlocksPerPage, blocks.Count);
                float closest = float.PositiveInfinity;
                int changedMask = 0;
                bool bypassFarDelay = PoseOnlyBlockMotion, finalPosePending = false;
                for (int index = start; index < end; index++)
                {
                    if (IsNativeBlock(index) && blocks[index] && blocks[index].gameObject.activeSelf) continue;
                    var last = sentBlocks[index];
                    var block = blocks[index];
                    var sample = ReadBlock(block, last.pose);
                    bool stateChanged = sample.active != last.active || sample.settled != last.settled;
                    if (!stateChanged && !sample.active) continue;
                    bool poseChanged = (sample.pose.position - last.pose.position).sqrMagnitude > PositionThresholdSquared ||
                        Mathf.Abs(Quaternion.Dot(sample.pose.rotation, last.pose.rotation)) < RotationThresholdDot;

                    float distance = float.PositiveInfinity;
                    if (forecastRadius[index] > 0 && sample.active && !sample.settled && !block.isKinematic)
                    {
                        sample.forecast = BlockMotionForecast.Capture(block, sampleTime);
                        if (sample.forecast.Valid)
                        {
                            var endPosition = sample.forecast.Predict(sample.pose, BlockMotionForecast.MaxPrediction).position;
                            distance = MotionObserverDistance(sample.pose.position, endPosition) - forecastRadius[index];
                            float nearDistance = BlockMotionForecast.NearDistance + (last.forecast.Valid ? 0 : 3);
                            if (distance < nearDistance) sample.forecast = default;
                        }
                    }

                    bool forecastChanged = sample.forecast.Valid != last.forecast.Valid;
                    if (!stateChanged && !poseChanged && !forecastChanged && !sample.forecast.Valid) continue;
                    bool finalPose = !sample.active || sample.settled;
                    if (sample.forecast.Valid && last.forecast.Valid && !stateChanged &&
                        !ForecastNeedsUpdate(last, sample, sampleTime)) continue;

                    sampledBlocks[index] = sample;
                    changedMask |= 1 << (index - start);
                    finalPosePending |= finalPose;
                    bypassFarDelay |= finalPose || forecastChanged || sample.forecast.Valid;
                    if (float.IsPositiveInfinity(distance))
                        distance = MotionObserverDistance(sample.pose.position, sample.pose.position);
                    closest = Mathf.Min(closest, Mathf.Max(0, distance));
                }
                if (changedMask == 0)
                {
                    motionDirtySince[page] = -1;
                    continue;
                }
                if (motionDirtySince[page] < 0) motionDirtySince[page] = (float)now;
                float age = (float)now - motionDirtySince[page];
                if (!bypassFarDelay && closest > nearRange && (float)now - lastMotionPageAt[page] < .2f)
                {
                    deferred++;
                    oldestDeferred = Mathf.Max(oldestDeferred, age);
                    continue;
                }
                float score = Mathf.Min(80, closest) - (finalPosePending ? 20 : 0);
                dirtyMotionPages.Add((page, changedMask, score, age));
            }

            dirtyMotionPages.Sort((a, b) =>
            {
                if (a.age >= MotionPageMaxWait || b.age >= MotionPageMaxWait) return b.age.CompareTo(a.age);
                return a.score.CompareTo(b.score);
            });
            int limit = Mathf.Min(MotionPagesPerSample, dirtyMotionPages.Count);
            int sequence = limit > 0 ? LivePoseWindow.NextSequence(ref motionSequence) : 0;
            for (int i = 0; i < dirtyMotionPages.Count; i++)
            {
                var item = dirtyMotionPages[i];
                if (i < limit && PublishBlockMotionPage(item.page, item.mask, sequence, (float)now))
                {
                    motionDirtySince[item.page] = -1;
                    continue;
                }
                deferred++;
                oldestDeferred = Mathf.Max(oldestDeferred, item.age);
            }
            PendingMotionPages = deferred;
            OldestDeferredMotionPageSeconds = oldestDeferred;
        }

        bool HasAdmittedPeer()
        {
            foreach (var peer in peers.Values) if (peer.ready && peer.worldAcknowledged) return true;
            return false;
        }

        void SeedBlockMotion(IReadOnlyList<Rigidbody> blocks)
        {
            sentBlocks = new BlockSample[blocks.Count];
            sampledBlocks = new BlockSample[blocks.Count];
            forecastRadius = new float[blocks.Count];
            lastMotionPageAt = new float[(blocks.Count + BlocksPerPage - 1) / BlocksPerPage];
            motionDirtySince = new float[lastMotionPageAt.Length];
            Array.Fill(motionDirtySince, -1f);
            bool forecastMap = BlockForecastMap && !PoseOnlyBlockMotion;
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                sentBlocks[i] = ReadBlock(block, new CastleLanProtocol.Pose(Vector3.zero, Quaternion.identity));
                if (forecastMap && block) BlockMotionForecast.FindVisual(block, out forecastRadius[i]);
            }
        }

        static BlockSample ReadBlock(Rigidbody body, CastleLanProtocol.Pose fallback)
        {
            bool active = body && body.gameObject.activeSelf;
            return new BlockSample
            {
                pose = body ? new CastleLanProtocol.Pose(body.position, body.rotation) : fallback,
                active = active,
                settled = active && IsAsleep(body)
            };
        }

        float MotionObserverDistance(Vector3 start, Vector3 end)
        {
            float closest = float.PositiveInfinity;
            foreach (var observer in motionObservers)
                closest = Mathf.Min(closest, BlockMotionForecast.SquaredDistanceToPath(observer, start, end));
            return Mathf.Sqrt(closest);
        }

        static bool ForecastNeedsUpdate(BlockSample last, BlockSample current, float sampleTime)
        {
            float elapsed = sampleTime - last.forecast.SampleTime;
            if (elapsed >= BlockMotionForecast.RefreshInterval) return true;
            // Limit repeated corrections when debris hits something or a disaster changes its velocity.
            if (elapsed < .3f) return false;
            var predicted = last.forecast.Predict(last.pose, elapsed);
            var expectedVelocity = last.forecast.Velocity + last.forecast.Acceleration * elapsed;
            return (current.pose.position - predicted.position).sqrMagnitude > .6f * .6f ||
                Quaternion.Angle(current.pose.rotation, predicted.rotation) > 20f ||
                (current.forecast.Velocity - expectedVelocity).sqrMagnitude > 3f * 3f;
        }

        bool PublishBlockMotionPage(int pageIndex, int changedMask, int sequence, float now)
        {
            if (!motionPages.TryGetValue(pageIndex, out var page) || !page)
            {
                var instance = runner.Spawn(NetworkPrefabId.FromRaw(CastleBlockMotionPage.PrefabNumber));
                if (!instance) return false;
                page = motionPages[pageIndex] = instance.GetComponent<CastleBlockMotionPage>();
            }
            int start = pageIndex * BlocksPerPage;
            int count = Mathf.Min(BlocksPerPage, sentBlocks.Length - start);
            int mask = 0, settledMask = 0, changed = 0, forecasts = 0;
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int i = 0; i < count; i++)
            {
                int index = start + i;
                if ((changedMask & (1 << i)) != 0)
                {
                    var sample = sampledBlocks[index];
                    sentBlocks[index] = sample;
                    changed++;
                    if (sample.forecast.Valid) forecasts++;
                    packedForecasts[i] = sample.forecast;
                    int at = i * CastleBlockMotionPage.PoseWords;
                    packedMotion[at] = BitConverter.SingleToInt32Bits(sample.pose.position.x);
                    packedMotion[at + 1] = BitConverter.SingleToInt32Bits(sample.pose.position.y);
                    packedMotion[at + 2] = BitConverter.SingleToInt32Bits(sample.pose.position.z);
                    packedMotion[at + 3] = CastleBlockMotionPage.PackRotation(sample.pose.rotation);
                }

                var last = sentBlocks[index];
                if (!last.active) continue;
                mask |= 1 << i;
                if (last.settled) settledMask |= 1 << i;
                min = Vector3.Min(min, last.pose.position);
                max = Vector3.Max(max, last.pose.position);
            }
            page.Publish(sceneTag, motionRevision, start, count, mask, settledMask, sequence, changedMask, packedMotion, packedForecasts);
            float nearRange = BlockForecastMap ? BlockMotionForecast.NearDistance : 18;
            if (mask != 0) UpdateRecipientPriority(page.Object, (min + max) * .5f, nearRange + (max - min).magnitude * .5f);
            lastMotionPageAt[pageIndex] = now;
            RecordBlockPage(changed, changed, forecasts);
            return true;
        }

        static bool IsAsleep(Rigidbody body) => !body.isKinematic && body.IsSleeping();

        void UpdateRecipientPriority(NetworkObject page, Vector3 position, float radius)
        {
            foreach (var pair in peers)
            {
                if (!pair.Value.ready || !pair.Value.worldAcknowledged ||
                    !castle.TryParticipantPosition(pair.Key.ToString(), out var observer)) continue;
                var key = (page.Id, pair.Key);
                float limit = deprioritized.Contains(key) ? radius - 2 : radius + 2;
                if ((observer - position).sqrMagnitude > limit * limit)
                {
                    if (deprioritized.Add(key)) page.SetPriority(pair.Key, 2);
                }
                else if (deprioritized.Remove(key)) page.ClearPriority(pair.Key);
            }
        }

        void ForgetRecipientPriorities(NetworkObject page)
        {
            var id = page.Id;
            deprioritized.RemoveWhere(pair => pair.page == id);
        }

        internal static double AdvanceNetworkDeadline(double deadline, double now, double period) =>
            deadline <= 0 || now - deadline >= period ? now + period : deadline + period;
    }
}
