using System.Collections.Generic;
using DeadlyJenga.Core;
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

        internal bool CanApplyBlockPage(int revision) => !WaitingForWorld && targetWorld != null &&
            targetWorld.streamsMotion && targetWorld.revision == revision && blockSequences != null;

        internal bool ApplyLiveBlock(int index, int sequence, P.Pose pose, bool active, bool settled)
        {
            if (index < 0 || index >= blockSequences.Length ||
                !CastleFusionSession.LivePoseWindow.Newer(sequence, targetWorld.motionSequence, targetWorld.motionSequence != 0) ||
                !CastleFusionSession.LivePoseWindow.Newer(sequence, blockSequences[index], blockSequences[index] != 0)) return false;
            var body = World.Blocks[index];
            if (!body) return false;
            blockSequences[index] = sequence;
            lastBlockSettled[index] = settled;
            var previous = targetWorld.blocks[index];
            if (previous.position == pose.position && previous.rotation == pose.rotation && targetWorld.active[index] == active)
            {
                if (settled && migrationVelocity?.Length == blockSequences.Length)
                    migrationVelocity[index] = migrationAngular[index] = Vector3.zero;
                return false;
            }

            float now = Time.unscaledTime;
            EstimateLiveBlockVelocity(index, previous, pose, now - lastBlockSamples[index], active && !settled);
            targetWorld.blocks[index] = pose;
            targetWorld.active[index] = active;
            QueueBlockMotion(index, body, pose, active, now, moving: active && !settled);
            return true;
        }

        void EstimateLiveBlockVelocity(int index, P.Pose previous, P.Pose pose, float elapsed, bool active)
        {
            if (migrationVelocity?.Length != blockSequences.Length)
            {
                migrationVelocity = new Vector3[blockSequences.Length];
                migrationAngular = new Vector3[blockSequences.Length];
            }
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
                cadence = previous > 0 && gap > 0 && gap <= .4f
                    ? Mathf.Clamp(Mathf.Lerp(previous, gap, .6f), .055f, .25f)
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

        void RenderBlockMotion()
        {
            if (blendingBlocks.Count == 0) return;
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
        }
    }
}
