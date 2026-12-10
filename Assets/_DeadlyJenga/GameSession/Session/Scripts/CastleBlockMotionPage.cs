using Fusion;
using UnityEngine;
using P = DeadlyJenga.CastlePrototype.CastleLanProtocol;

namespace DeadlyJenga.CastlePrototype
{
    public sealed class CastleBlockMotionPage : NetworkBehaviour
    {
        internal const uint PrefabNumber = 100002;
        internal const int BlockCount = 8;
        internal const int PoseBytes = 20;
        internal const int PoseWords = PoseBytes / sizeof(int);
        [Networked, Capacity(BlockCount * PoseWords)] NetworkArray<int> Poses => default;
        [Networked] int SceneEpoch { get; set; }
        [Networked] int MapRevision { get; set; }
        [Networked] int StartIndex { get; set; }
        [Networked] int Slots { get; set; }
        [Networked] int ActiveMask { get; set; }
        [Networked] int SettledMask { get; set; }
        [Networked] int Sequence { get; set; }

        CastleLatestPoseProvider provider;
        int applied;
        public override void Spawned() => provider = Runner.GetComponent<CastleLatestPoseProvider>();

        internal void Publish(int scene, int revision, int start, int count, int mask, int settledMask, int sequence,
            int changedMask, int[] data)
        {
            var poses = Poses;
            for (int slot = 0; slot < count; slot++)
            {
                if ((changedMask & (1 << slot)) == 0) continue;
                int offset = slot * PoseWords;
                for (int i = 0; i < PoseWords - 1; i++)
                    if (poses[offset + i] != data[offset + i]) poses.Set(offset + i, data[offset + i]);
                poses.Set(offset + PoseWords - 1, sequence);
            }
            SceneEpoch = scene;
            MapRevision = revision;
            StartIndex = start;
            Slots = count;
            ActiveMask = mask;
            SettledMask = settledMask;
            Sequence = sequence;
        }

        public override void Render()
        {
            if (HasStateAuthority || !provider || !provider.Session ||
                !CastleFusionSession.LivePoseWindow.Newer(Sequence, applied, applied != 0) ||
                Slots < 1 || Slots > BlockCount ||
                !provider.Session.AcceptBlockMotionPage(Runner, SceneEpoch, MapRevision)) return;

            var poses = Poses;
            int changed = 0, received = 0;
            for (int i = 0; i < Slots; i++)
            {
                int offset = i * PoseWords;
                int slotSequence = poses[offset + PoseWords - 1];
                if (!CastleFusionSession.LivePoseWindow.Newer(slotSequence, applied, applied != 0)) continue;
                received++;
                var position = new Vector3(System.BitConverter.Int32BitsToSingle(poses[offset]),
                    System.BitConverter.Int32BitsToSingle(poses[offset + 1]), System.BitConverter.Int32BitsToSingle(poses[offset + 2]));
                var pose = new P.Pose(position, UnpackRotation(poses[offset + 3]));
                int bit = 1 << i;
                if (provider.Session.ApplyBlockMotion(StartIndex + i, slotSequence, pose,
                    (ActiveMask & bit) != 0, (SettledMask & bit) != 0)) changed++;
            }
            applied = Sequence;
            provider.Session.RecordBlockPage(received, changed);
        }

        const float RotationLimit = .70710678f;
        internal static int PackRotation(Quaternion q)
        {
            int largest = 0;
            for (int i = 1; i < 4; i++) if (Mathf.Abs(q[i]) > Mathf.Abs(q[largest])) largest = i;
            int packed = largest;
            float sign = q[largest] < 0 ? -1 : 1;
            int shift = 2;
            for (int i = 0; i < 4; i++)
            {
                if (i == largest) continue;
                int bits = Mathf.Clamp(Mathf.RoundToInt(q[i] * sign * (511 / RotationLimit)), -511, 511);
                packed |= (bits & 1023) << shift;
                shift += 10;
            }
            return packed;
        }

        internal static Quaternion UnpackRotation(int packed)
        {
            int largest = packed & 3;
            var q = new Quaternion();
            float sum = 0;
            int shift = 2;
            for (int i = 0; i < 4; i++)
            {
                if (i == largest) continue;
                int bits = (packed >> shift) & 1023;
                if (bits >= 512) bits -= 1024;
                q[i] = bits * (RotationLimit / 511);
                sum += q[i] * q[i];
                shift += 10;
            }
            q[largest] = Mathf.Sqrt(Mathf.Max(0, 1 - sum));
            return q;
        }
    }
}
