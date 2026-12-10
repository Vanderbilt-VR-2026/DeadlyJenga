using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using Fusion;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleFusionSession
    {
        const int MotionPagesPerSample = 12;
        const float MotionPageMaxWait = .4f;
        const double MotionInterval = 1d / 15;
        const float CheckpointInterval = 3;
        const int BlocksPerPage = CastleBlockMotionPage.BlockCount;
        const float PositionThresholdSquared = .002f * .002f;
        const float RotationThresholdDot = .9999965f;

        readonly Dictionary<int, CastleBlockMotionPage> motionPages = new();
        readonly List<(int page, float score, float age)> dirtyMotionPages = new();
        readonly List<Vector3> motionObservers = new();
        readonly HashSet<(NetworkId page, PlayerRef player)> deprioritized = new();
        readonly int[] packedMotion = new int[BlocksPerPage * CastleBlockMotionPage.PoseWords];
        Vector3[] sentBlockPositions;
        Quaternion[] sentBlockRotations;
        bool[] sentBlockActive;
        bool[] sentBlockAsleep;
        float[] lastMotionPageAt, motionDirtySince;
        Transform motionRoot;
        int motionRevision, motionSequence;
        double nextMotionSample;
        bool? motionOverride;
        bool MotionStreamOn => latestProvider && castle && castle.MatchWorld is ISyncedWorld &&
            motionOverride != false;

        NetworkUpdateCounter motionPageTraffic, motionBlockTraffic;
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

        internal bool ApplyBlockMotion(int index, int sequence, CastleLanProtocol.Pose pose, bool active, bool settled) =>
            castle.ApplyLiveBlock(index, sequence, pose, active, settled);

        internal void RecordBlockPage(int slots, int changed)
        {
            motionPageTraffic.Record(slots * CastleBlockMotionPage.PoseBytes);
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
            motionPages.Clear();
            dirtyMotionPages.Clear();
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
            if (motionRoot != synced.Root || motionRevision != synced.Revision || sentBlockPositions?.Length != blocks.Count)
            {
                ClearMotionPages(true);
                motionRoot = synced.Root;
                motionRevision = synced.Revision;
                SeedBlockMotion(blocks);
            }
            if (!HasAdmittedPeer()) return;
            double now = Time.unscaledTimeAsDouble;
            if (now < nextMotionSample) return;
            nextMotionSample = AdvanceNetworkDeadline(nextMotionSample, now, MotionInterval);

            motionObservers.Clear();
            foreach (var actor in castle.HumanPositions()) motionObservers.Add(actor.Value);
            castle.AddInteractiveBlockPositions(motionObservers);
            dirtyMotionPages.Clear();
            int deferred = 0;
            float oldestDeferred = 0;
            for (int page = 0; page < lastMotionPageAt.Length; page++)
            {
                int start = page * BlocksPerPage;
                int end = Mathf.Min(start + BlocksPerPage, blocks.Count);
                float closest = float.PositiveInfinity;
                bool dirty = false, finalPose = false;
                for (int index = start; index < end; index++)
                {
                    var block = blocks[index];
                    bool active = block && block.gameObject.activeSelf;
                    Vector3 position = block ? block.position : sentBlockPositions[index];
                    if (active == sentBlockActive[index] && (!active ||
                        (IsAsleep(block) == sentBlockAsleep[index] &&
                         (position - sentBlockPositions[index]).sqrMagnitude <= PositionThresholdSquared &&
                         Mathf.Abs(Quaternion.Dot(block.rotation, sentBlockRotations[index])) >= RotationThresholdDot))) continue;
                    dirty = true;
                    finalPose |= !active || IsAsleep(block);
                    foreach (var observer in motionObservers) closest = Mathf.Min(closest, (observer - position).sqrMagnitude);
                }
                if (!dirty)
                {
                    motionDirtySince[page] = -1;
                    continue;
                }
                if (motionDirtySince[page] < 0) motionDirtySince[page] = (float)now;
                float age = (float)now - motionDirtySince[page];
                float sinceSent = (float)now - lastMotionPageAt[page];
                if (!finalPose && closest > 18 * 18 && sinceSent < .2f)
                {
                    deferred++;
                    oldestDeferred = Mathf.Max(oldestDeferred, age);
                    continue;
                }
                float score = Mathf.Min(80, Mathf.Sqrt(closest)) - (finalPose ? 20 : 0);
                dirtyMotionPages.Add((page, score, age));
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
                if (i < limit && PublishBlockMotionPage(blocks, item.page, sequence, (float)now))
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
            sentBlockPositions = new Vector3[blocks.Count];
            sentBlockRotations = new Quaternion[blocks.Count];
            sentBlockActive = new bool[blocks.Count];
            sentBlockAsleep = new bool[blocks.Count];
            lastMotionPageAt = new float[(blocks.Count + BlocksPerPage - 1) / BlocksPerPage];
            motionDirtySince = new float[lastMotionPageAt.Length];
            Array.Fill(motionDirtySince, -1f);
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                if (!block) continue;
                sentBlockPositions[i] = block.position;
                sentBlockRotations[i] = block.rotation;
                sentBlockActive[i] = block.gameObject.activeSelf;
                sentBlockAsleep[i] = sentBlockActive[i] && IsAsleep(block);
            }
        }

        bool PublishBlockMotionPage(IReadOnlyList<Rigidbody> blocks, int pageIndex, int sequence, float now)
        {
            if (!motionPages.TryGetValue(pageIndex, out var page) || !page)
            {
                var instance = runner.Spawn(NetworkPrefabId.FromRaw(CastleBlockMotionPage.PrefabNumber));
                if (!instance) return false;
                page = motionPages[pageIndex] = instance.GetComponent<CastleBlockMotionPage>();
            }
            int start = pageIndex * BlocksPerPage;
            int count = Mathf.Min(BlocksPerPage, blocks.Count - start);
            int mask = 0, settledMask = 0, changed = 0, changedMask = 0;
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int i = 0; i < count; i++)
            {
                int index = start + i;
                var block = blocks[index];
                bool active = block && block.gameObject.activeSelf;
                bool settled = active && IsAsleep(block);
                Vector3 position = block ? block.position : Vector3.zero;
                Quaternion rotation = block ? block.rotation : Quaternion.identity;
                if (sentBlockActive[index] != active || active &&
                    (sentBlockAsleep[index] != settled || (sentBlockPositions[index] - position).sqrMagnitude > PositionThresholdSquared ||
                    Mathf.Abs(Quaternion.Dot(sentBlockRotations[index], rotation)) < RotationThresholdDot))
                {
                    changed++;
                    changedMask |= 1 << i;
                    sentBlockPositions[index] = position;
                    sentBlockRotations[index] = rotation;
                    sentBlockActive[index] = active;
                    sentBlockAsleep[index] = settled;
                    int at = i * CastleBlockMotionPage.PoseWords;
                    packedMotion[at] = BitConverter.SingleToInt32Bits(position.x);
                    packedMotion[at + 1] = BitConverter.SingleToInt32Bits(position.y);
                    packedMotion[at + 2] = BitConverter.SingleToInt32Bits(position.z);
                    packedMotion[at + 3] = CastleBlockMotionPage.PackRotation(rotation);
                }
                if (active)
                {
                    mask |= 1 << i;
                    if (settled) settledMask |= 1 << i;
                    min = Vector3.Min(min, position);
                    max = Vector3.Max(max, position);
                }
            }
            if (changedMask == 0) return true;
            page.Publish(sceneTag, motionRevision, start, count, mask, settledMask, sequence, changedMask, packedMotion);
            if (mask != 0) UpdateRecipientPriority(page.Object, (min + max) * .5f, 18 + (max - min).magnitude * .5f);
            lastMotionPageAt[pageIndex] = now;
            RecordBlockPage(changed, changed);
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
