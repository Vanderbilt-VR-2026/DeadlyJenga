using System.Collections.Generic;
using DeadlyJenga.Core;
using Fusion;
using UnityEngine;
using P = DeadlyJenga.CastlePrototype.CastleLanProtocol;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleLanSession
    {
        struct BlockBlend
        {
            internal P.Pose from, to;
            internal float at, duration, cadence;
        }

        struct BlockVisualPlayback
        {
            internal Transform visual;
            internal Vector3 localPosition, positionCorrection;
            internal Quaternion localRotation, rotationCorrection;
            internal float radius, correctionAt;
            internal bool offset;
            internal P.Pose sample;
            internal BlockMotionForecast forecast;
        }

        BlockVisualPlayback[] visualPlayback;
        NetworkRunner blockMotionRunner;
        readonly HashSet<int> forecastBlocks = new();
        readonly List<int> finishedForecasts = new();
        internal int ForecastingBlocks { get; private set; }
        internal float OldestBlockForecastSeconds { get; private set; }
        const float VisualCorrectionTime = .12f;

        readonly Dictionary<string, P.Actor> liveBotActors = new();
        readonly HashSet<string> retiredBots = new();
        BlockBlend[] blockBlends;
        int[] blockSequences;
        float[] lastBlockSamples;
        bool[] lastBlockSettled;
        internal int SettledCheckpointCorrections { get; private set; }
        readonly HashSet<int> blendingBlocks = new();
        readonly List<int> completedBlocks = new();
        internal bool BlockMotionActive => targetWorld?.streamsMotion == true;
        internal bool HasWorldCheckpoint => targetWorld != null;

        static bool IsBotActor(string actorId) =>
            actorId.StartsWith("bot", System.StringComparison.OrdinalIgnoreCase) ||
            actorId.StartsWith("local:", System.StringComparison.Ordinal);

        internal void MarkBotPagePresent(string actorId) => retiredBots.Remove(actorId);
        internal void MarkBotPageRemoved(string actorId)
        {
            retiredBots.Add(actorId);
            FusionRemoveLiveBot(actorId);
        }

        void ResetMotionPlayback()
        {
            ClearBlockForecasts();
            visualPlayback = null;
            blockMotionRunner = null;
            blockBlends = null;
            blockSequences = null;
            lastBlockSamples = null;
            lastBlockSettled = null;
            SettledCheckpointCorrections = 0;
            blendingBlocks.Clear();
        }

        void ClearSettledMigrationMotion()
        {
            if (lastBlockSamples == null || migrationVelocity?.Length != lastBlockSamples.Length) return;
            float now = Time.unscaledTime;
            for (int i = 0; i < lastBlockSamples.Length; i++)
                if (now - lastBlockSamples[i] > .25f) migrationVelocity[i] = migrationAngular[i] = Vector3.zero;
        }

        void PrepareMotionPlayback(int count)
        {
            if (blockSequences?.Length == count) return;
            blockBlends = new BlockBlend[count];
            blockSequences = new int[count];
            lastBlockSamples = new float[count];
            lastBlockSettled = new bool[count];
        }

        void MergeLiveCheckpoint(P.Snapshot snapshot)
        {
            if (targetWorld == null || targetWorld.revision != snapshot.revision ||
                blockSequences == null || blockSequences.Length != snapshot.blocks.Length) return;
            SettledCheckpointCorrections = 0;
            for (int i = 0; i < blockSequences.Length; i++)
            {
                if (CastleFusionSession.LivePoseWindow.Newer(blockSequences[i], snapshot.motionSequence, snapshot.motionSequence != 0))
                {
                    snapshot.blocks[i] = targetWorld.blocks[i];
                    snapshot.active[i] = targetWorld.active[i];
                }
                else if (lastBlockSettled[i] && (snapshot.active[i] != targetWorld.active[i] ||
                    snapshot.active[i] && ((snapshot.blocks[i].position - targetWorld.blocks[i].position).sqrMagnitude > .05f * .05f ||
                    Quaternion.Angle(snapshot.blocks[i].rotation, targetWorld.blocks[i].rotation) > 5f)))
                {
                    SettledCheckpointCorrections++;
                    lastBlockSettled[i] = false;
                }
            }
        }

        internal void StopStreamedBlock(int index)
        {
            blendingBlocks.Remove(index);
            if (forecastBlocks.Remove(index)) RestoreBlockVisual(ref visualPlayback[index]);
        }

        internal bool CanApplyBlockPage(int revision) => !WaitingForWorld && targetWorld != null &&
            targetWorld.streamsMotion && targetWorld.revision == revision && blockSequences != null;

        internal bool ApplyLiveBlock(int index, int sequence, P.Pose pose, bool active, bool settled,
            BlockMotionForecast forecast, NetworkRunner source)
        {
            if (index < 0 || index >= blockSequences.Length ||
                !CastleFusionSession.LivePoseWindow.Newer(sequence, targetWorld.motionSequence, targetWorld.motionSequence != 0) ||
                !CastleFusionSession.LivePoseWindow.Newer(sequence, blockSequences[index], blockSequences[index] != 0)) return false;
            var body = World.Blocks[index];
            if (!body || active && index < CastleFusionSession.NativeColumnCount && body.TryGetComponent<NetworkTransform>(out _)) return false;
            blockSequences[index] = sequence;
            lastBlockSettled[index] = settled;
            var previous = targetWorld.blocks[index];
            bool poseChanged = previous.position != pose.position || previous.rotation != pose.rotation ||
                targetWorld.active[index] != active;
            float now = Time.unscaledTime;
            if (active && !settled && forecast.Valid)
            {
                blockMotionRunner = source;
                QueueBlockForecast(index, body, pose, forecast, now, source.RemoteRenderTime);
            }
            else if (active)
                EndBlockForecast(index, body, now);
            else if (forecastBlocks.Remove(index))
                RestoreBlockVisual(ref visualPlayback[index]);

            if (!poseChanged && !settled && !forecast.Valid) return false;
            if (migrationVelocity?.Length != blockSequences.Length)
            {
                migrationVelocity = new Vector3[blockSequences.Length];
                migrationAngular = new Vector3[blockSequences.Length];
            }
            if (active && !settled && forecast.Valid)
            {
                migrationVelocity[index] = forecast.Velocity;
                migrationAngular[index] = forecast.Spin;
            }
            else EstimateLiveBlockVelocity(index, previous, pose, now - lastBlockSamples[index], active && !settled);

            if (poseChanged || settled && blendingBlocks.Contains(index))
                QueueBlockMotion(index, body, pose, active, now, moving: active && !settled);
            else if (forecast.Valid)
                lastBlockSamples[index] = now;
            targetWorld.blocks[index] = pose;
            targetWorld.active[index] = active;
            return poseChanged || forecast.Valid;
        }

        void EstimateLiveBlockVelocity(int index, P.Pose previous, P.Pose pose, float elapsed, bool active)
        {
            if (!active || lastBlockSamples[index] == 0 || elapsed < .01f || elapsed > .4f)
            {
                migrationVelocity[index] = migrationAngular[index] = Vector3.zero;
                return;
            }
            migrationVelocity[index] = Vector3.ClampMagnitude((pose.position - previous.position) / elapsed, 60);
            var rotation = pose.rotation * Quaternion.Inverse(previous.rotation);
            rotation.ToAngleAxis(out float angle, out var axis);
            if (angle > 180) angle -= 360;
            migrationAngular[index] = !float.IsNaN(axis.x) && axis.sqrMagnitude > 0
                ? Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad / elapsed), 30) : Vector3.zero;
        }

        void QueueBlockMotion(int index, Rigidbody body, P.Pose pose, bool active, float now, bool moving = false)
        {
            // Far pages normally arrive every 200 ms. Pace playback to this block's stream.
            float cadence = 0;
            float duration = 1f / 15f;
            float gap = now - lastBlockSamples[index];
            float previous = blockBlends[index].cadence;
            if (moving)
            {
                cadence = lastBlockSamples[index] > 0 && gap > 0 && gap <= .4f
                    ? Mathf.Clamp(previous > 0 ? Mathf.Lerp(previous, gap, .6f) : gap, 1f / 60f, .25f)
                    : duration;
                duration = cadence;
            }
            lastBlockSamples[index] = now;
            bool wasActive = body.gameObject.activeSelf;
            if (active != wasActive) body.gameObject.SetActive(active);
            if (!active || !wasActive)
            {
                body.position = pose.position;
                body.rotation = pose.rotation;
                blockBlends[index] = default;
                blendingBlocks.Remove(index);
                return;
            }
            blockBlends[index] = new BlockBlend { from = new P.Pose(body.position, body.rotation), to = pose,
                at = now, duration = duration, cadence = cadence };
            blendingBlocks.Add(index);
        }

        void QueueBlockForecast(int index, Rigidbody body, P.Pose pose, BlockMotionForecast forecast, float now, float renderTime)
        {
            visualPlayback ??= new BlockVisualPlayback[blockSequences.Length];
            ref var playback = ref visualPlayback[index];
            if (!playback.visual)
            {
                var visual = BlockMotionForecast.FindVisual(body, out float radius);
                if (!visual) return;
                playback.visual = visual;
                playback.localPosition = visual.localPosition;
                playback.localRotation = visual.localRotation;
                playback.radius = radius;
            }

            playback.sample = pose;
            playback.forecast = forecast;
            var predicted = forecast.Predict(pose, renderTime - forecast.SampleTime);
            var visualPose = GetBlockVisualPose(body, playback, predicted);
            SaveVisualCorrection(ref playback, visualPose, now);
            forecastBlocks.Add(index);
        }

        void EndBlockForecast(int index, Rigidbody body, float now)
        {
            if (!forecastBlocks.Contains(index)) return;
            ref var playback = ref visualPlayback[index];
            if (!playback.forecast.Valid) return;
            playback.forecast = default;
            if (!body || !playback.visual || !playback.offset)
            {
                RestoreBlockVisual(ref playback);
                forecastBlocks.Remove(index);
                return;
            }
            SaveVisualCorrection(ref playback, GetBlockVisualPose(body, playback,
                new P.Pose(body.position, body.rotation)), now);
        }

        static void SaveVisualCorrection(ref BlockVisualPlayback playback, P.Pose target, float now)
        {
            playback.correctionAt = now;
            playback.positionCorrection = playback.visual.position - target.position;
            playback.rotationCorrection = playback.visual.rotation * Quaternion.Inverse(target.rotation);
        }

        static P.Pose GetBlockVisualPose(Rigidbody body, BlockVisualPlayback playback, P.Pose root)
        {
            var offset = Vector3.Scale(body.transform.lossyScale, playback.localPosition);
            return new P.Pose(root.position + root.rotation * offset, root.rotation * playback.localRotation);
        }

        static void RestoreBlockVisual(ref BlockVisualPlayback playback)
        {
            if (!playback.offset) return;
            if (playback.visual)
                playback.visual.SetLocalPositionAndRotation(playback.localPosition, playback.localRotation);
            playback.offset = false;
        }

        void ClearBlockForecasts()
        {
            foreach (int index in forecastBlocks) RestoreBlockVisual(ref visualPlayback[index]);
            forecastBlocks.Clear();
            ForecastingBlocks = 0;
            OldestBlockForecastSeconds = 0;
        }

        void RenderBlockForecasts(float now)
        {
            if (forecastBlocks.Count == 0)
            {
                ForecastingBlocks = 0;
                OldestBlockForecastSeconds = 0;
                return;
            }
            if (!blockMotionRunner || !blockMotionRunner.IsRunning)
            {
                ClearBlockForecasts();
                return;
            }

            var camera = session.ActiveCamera;
            if (!camera)
            {
                foreach (int index in forecastBlocks) RestoreBlockVisual(ref visualPlayback[index]);
                ForecastingBlocks = 0;
                OldestBlockForecastSeconds = 0;
                return;
            }

            var observer = camera.transform.position;
            float renderTime = blockMotionRunner.RemoteRenderTime;
            finishedForecasts.Clear();
            ForecastingBlocks = 0;
            OldestBlockForecastSeconds = 0;
            foreach (int index in forecastBlocks)
            {
                var body = World.Blocks[index];
                ref var playback = ref visualPlayback[index];
                float blend = Mathf.Clamp01((now - playback.correctionAt) / VisualCorrectionTime);
                if (!body || !body.gameObject.activeSelf || !playback.visual || (!playback.forecast.Valid && blend >= 1))
                {
                    RestoreBlockVisual(ref playback);
                    finishedForecasts.Add(index);
                    continue;
                }

                float age = renderTime - playback.forecast.SampleTime;
                var root = playback.forecast.Valid ? playback.forecast.Predict(playback.sample, age) :
                    new P.Pose(body.position, body.rotation);
                var target = GetBlockVisualPose(body, playback, root);
                var drawnPosition = target.position + playback.positionCorrection * (1 - blend);
                float safeRange = playback.radius + BlockMotionForecast.NearDistance;
                if (BlockMotionForecast.SquaredDistanceToPath(observer, body.position, root.position) < safeRange * safeRange ||
                    (observer - drawnPosition).sqrMagnitude < safeRange * safeRange)
                {
                    RestoreBlockVisual(ref playback);
                    continue;
                }

                playback.visual.SetPositionAndRotation(drawnPosition,
                    Quaternion.Slerp(playback.rotationCorrection, Quaternion.identity, blend) * target.rotation);
                playback.offset = true;
                if (playback.forecast.Valid)
                {
                    if (age < BlockMotionForecast.MaxPrediction) ForecastingBlocks++;
                    OldestBlockForecastSeconds = Mathf.Max(OldestBlockForecastSeconds, age);
                }
            }
            foreach (int index in finishedForecasts) forecastBlocks.Remove(index);
        }

        void RenderBlockMotion()
        {
            completedBlocks.Clear();
            float now = Time.unscaledTime;
            foreach (int index in blendingBlocks)
            {
                var body = World.Blocks[index];
                var blend = blockBlends[index];
                float t = Mathf.Clamp01((now - blend.at) / blend.duration);
                if (body && body.gameObject.activeSelf)
                {
                    body.position = Vector3.Lerp(blend.from.position, blend.to.position, t);
                    body.rotation = Quaternion.Slerp(blend.from.rotation, blend.to.rotation, t);
                }
                if (!body || t >= 1) completedBlocks.Add(index);
            }
            foreach (int index in completedBlocks) blendingBlocks.Remove(index);
            RenderBlockForecasts(now);
        }
    }
}
