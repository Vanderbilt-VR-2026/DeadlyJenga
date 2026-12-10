using DeadlyJenga.Core;
using Fusion;
using UnityEngine;
using P = DeadlyJenga.CastlePrototype.CastleLanProtocol;

namespace DeadlyJenga.CastlePrototype
{
    internal struct BlockMotionForecast
    {
        internal const float RefreshInterval = .5f;
        internal const float MaxPrediction = .6f;
        internal const float NearDistance = 22f;
        internal const int Words = 3;
        const float VelocityUnit = .125f, SpinUnit = .0625f;
        const int Present = 1 << 30, Falling = 1 << 31;

        internal int VelocityWord, SpinWord;
        internal float SampleTime;
        internal bool Valid => (VelocityWord & Present) != 0;
        internal Vector3 Velocity => UnpackVector(VelocityWord, VelocityUnit);
        internal Vector3 Spin => UnpackVector(SpinWord, SpinUnit);
        internal Vector3 Acceleration => (VelocityWord & Falling) != 0 ? Physics.gravity : Vector3.zero;

        internal static BlockMotionForecast Capture(Rigidbody body, float sampleTime)
        {
            var velocity = body.linearVelocity;
            var spin = body.angularVelocity;
            if ((velocity.sqrMagnitude < .25f && spin.sqrMagnitude < .25f) ||
                !TryPackVector(velocity, VelocityUnit, out int v) || !TryPackVector(spin, SpinUnit, out int w))
                return default;
            bool falling = body.useGravity && Mathf.Abs(Vector3.Dot(velocity, Physics.gravity.normalized)) > 1.5f;
            return new BlockMotionForecast { VelocityWord = v | Present | (falling ? Falling : 0),
                SpinWord = w, SampleTime = sampleTime };
        }

        internal P.Pose Predict(P.Pose pose, float age)
        {
            float dt = Mathf.Clamp(age, 0, MaxPrediction);
            var spin = Spin;
            float speed = spin.magnitude;
            if (speed > .001f)
                pose.rotation = Quaternion.AngleAxis(speed * Mathf.Rad2Deg * dt, spin / speed) * pose.rotation;
            pose.position += (Velocity + Acceleration * (.5f * dt)) * dt;
            return pose;
        }

        internal static float SquaredDistanceToPath(Vector3 observer, Vector3 start, Vector3 end)
        {
            var path = end - start;
            float lengthSquared = path.sqrMagnitude;
            float fraction = lengthSquared > .0001f ? Mathf.Clamp01(Vector3.Dot(observer - start, path) / lengthSquared) : 0;
            return (observer - start - path * fraction).sqrMagnitude;
        }

        static bool TryPackVector(Vector3 value, float unit, out int word)
        {
            word = 0;
            for (int i = 0; i < 3; i++)
            {
                float component = value[i] / unit;
                if (!float.IsFinite(component) || Mathf.Abs(component) > 511) return false;
                word |= (Mathf.RoundToInt(component) & 1023) << (10 * i);
            }
            return true;
        }

        static Vector3 UnpackVector(int word, float unit)
        {
            var result = Vector3.zero;
            for (int i = 0; i < 3; i++)
            {
                int component = (word >> (10 * i)) & 1023;
                result[i] = (component >= 512 ? component - 1024 : component) * unit;
            }
            return result;
        }

        // Only offset a dedicated model child. This keeps every collider on the host-driven pose.
        internal static Transform FindVisual(Rigidbody body, out float radius)
        {
            radius = 0;
            if (!body.TryGetComponent<IClimbable>(out var climbable)) return null;
            var visual = climbable.Visual;
            if (!visual || visual.parent != body.transform || visual.GetComponentInChildren<Collider>(true)) return null;

            // Pileup puts its crate mesh under the visual root at generation time.
            if (visual.TryGetComponent<Renderer>(out var model))
                radius = VisualRadius(body.position, model.bounds);
            else
                foreach (var childModel in visual.GetComponentsInChildren<Renderer>(true))
                    radius = Mathf.Max(radius, VisualRadius(body.position, childModel.bounds));
            return radius > 0 ? visual : null;
        }

        static float VisualRadius(Vector3 origin, Bounds bounds) =>
            (bounds.center - origin).magnitude + bounds.extents.magnitude;
    }

    public sealed class CastleBlockMotionPage : NetworkBehaviour
    {
        internal const uint PrefabNumber = 100002;
        internal const int BlockCount = 8;
        internal const int PoseBytes = 20;
        internal const int PoseWords = PoseBytes / sizeof(int);
        [Networked, Capacity(BlockCount * PoseWords)] NetworkArray<int> Poses => default;
        [Networked, Capacity(BlockCount * BlockMotionForecast.Words)] NetworkArray<int> Forecasts => default;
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
            int changedMask, int[] data, BlockMotionForecast[] forecasts)
        {
            var poses = Poses;
            var motion = Forecasts;
            for (int slot = 0; slot < count; slot++)
            {
                if ((changedMask & (1 << slot)) == 0) continue;
                int offset = slot * PoseWords;
                for (int i = 0; i < PoseWords - 1; i++)
                    if (poses[offset + i] != data[offset + i]) poses.Set(offset + i, data[offset + i]);
                poses.Set(offset + PoseWords - 1, sequence);
                int at = slot * BlockMotionForecast.Words;
                var forecast = forecasts[slot];
                if (motion[at] != forecast.VelocityWord) motion.Set(at, forecast.VelocityWord);
                if (!forecast.Valid) continue;
                if (motion[at + 1] != forecast.SpinWord) motion.Set(at + 1, forecast.SpinWord);
                motion.Set(at + 2, System.BitConverter.SingleToInt32Bits(forecast.SampleTime));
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
            var motion = Forecasts;
            int changed = 0, received = 0, forecasts = 0;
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
                int at = i * BlockMotionForecast.Words;
                var forecast = new BlockMotionForecast { VelocityWord = motion[at], SpinWord = motion[at + 1],
                    SampleTime = System.BitConverter.Int32BitsToSingle(motion[at + 2]) };
                if (forecast.Valid) forecasts++;
                if (provider.Session.ApplyBlockMotion(StartIndex + i, slotSequence, pose,
                    (ActiveMask & bit) != 0, (SettledMask & bit) != 0, forecast)) changed++;
            }
            applied = Sequence;
            provider.Session.RecordBlockPage(received, changed, forecasts);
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
