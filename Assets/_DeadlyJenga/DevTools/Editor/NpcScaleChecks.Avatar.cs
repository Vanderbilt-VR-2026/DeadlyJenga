using System;
using System.IO;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CharacterNetwork;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcScaleChecks
    {
        static readonly FieldInfo BreathSeed = typeof(CandyPlayerRig).GetField("breathSeed", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo BodyYawReady = typeof(CandyPlayerRig).GetField("bodyYawReady", BindingFlags.Instance | BindingFlags.NonPublic);
        const float PoseStep = 1f / 72f;

        static void CheckAvatarPose()
        {
            if (session.Player is not Component player || !player.TryGetComponent<CandyPlayerAvatar>(out var avatar) || !avatar.visualPrefab)
                throw new InvalidOperationException("A live survivor and production visual prefab are required.");
            if (BreathSeed == null || BodyYawReady == null)
                throw new InvalidOperationException("Cannot set deterministic pose witness timing.");

            var root = new GameObject("Avatar pose witness");
            try
            {
                var origin = new Vector3(100, 80, 100);
                var floor = new GameObject("Sloped pose support") { layer = Layers.Surface };
                floor.transform.SetParent(root.transform);
                floor.transform.SetPositionAndRotation(origin, Quaternion.Euler(4, 0, 9));
                floor.AddComponent<BoxCollider>().size = new Vector3(7, .5f, 7);
                Physics.SyncTransforms();

                var rigParent = new GameObject("Scaled pose witness parent").transform;
                rigParent.SetParent(root.transform);
                rigParent.rotation = Quaternion.Euler(0, 33, 0);
                rigParent.localScale = new Vector3(1.25f, .9f, .76f);
                var rig = UnityEngine.Object.Instantiate(avatar.visualPrefab, rigParent);
                BreathSeed.SetValue(rig, -Time.time * 1.7f);

                var copy = new GameObject("Replicated NPC pose witness");
                copy.transform.SetParent(root.transform);
                var remote = NetworkActors.CreateView(NetworkKinds.Survivor, copy,
                    new NetworkContext { localSurvivor = player.gameObject, actorId = "bot-pose-witness", host = false }) as SurvivorNetworkView;
                if (!remote) throw new InvalidOperationException("Could not create the production remote survivor view.");

                using var writer = File.CreateText(NpcFixtureEvidence.Output(Evidence, "NpcAvatarPose.csv"));
                writer.WriteLine("view,frame,bone,x,y,z,qx,qy,qz,qw,sx,sy,sz");
                for (int frameNumber = 0; frameNumber < 6; frameNumber++)
                {
                    var frame = WitnessFrame(origin, frameNumber);
                    BodyYawReady.SetValue(rig, false);
                    rig.ApplyFrame(frame, frameNumber < 4, PoseStep);
                    CheckAnchors(rig, frame);
                    RecordBones(writer, "local", frameNumber, rig);

                    using var bytes = new MemoryStream();
                    using var send = new BinaryWriter(bytes);
                    CharacterWire.WriteSurvivor(send, frame, 0);
                    send.Flush();
                    bytes.Position = 0;
                    using var read = new BinaryReader(bytes);
                    remote.ReadState(read, true);
                    remote.SnapToState();
                    var replica = remote.Visual.GetComponent<CandyPlayerRig>();
                    BreathSeed.SetValue(replica, -Time.time * 1.7f);
                    BodyYawReady.SetValue(replica, false);
                    remote.Render(PoseStep);
                    CheckAnchors(replica, frame);
                    var capsule = copy.GetComponentInChildren<CapsuleCollider>();
                    if (!capsule || !capsule.enabled || Vector3.Distance(capsule.transform.position, frame.feet) > .001f ||
                        Mathf.Abs(capsule.height - 1.7f * frame.scale) > .001f)
                        throw new InvalidOperationException("Remote collision diverged from the replicated pose.");
                    RecordBones(writer, "wire", frameNumber, replica);
                }
                Debug.Log("PASS NPC pose witness: six local and six replicated poses preserved head, palms and remote capsule.");
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
            }
        }

        static CandyAvatarFrame WitnessFrame(Vector3 origin, int frame)
        {
            var feet = origin + new Vector3(frame * .08f, frame == 5 ? .25f : 0, frame * .03f);
            float scale = frame >= 3 ? .94f : 1.06f;
            var yaw = Quaternion.Euler(0, frame * 18f, 0);
            var head = feet + Vector3.up * (frame == 3 ? 1.12f : 1.6f) * scale;
            CandyHandPose Hand(bool left)
            {
                float side = left ? -1 : 1;
                return new CandyHandPose
                {
                    tracked = true,
                    skeletonTracked = frame != 0,
                    position = head + yaw * new Vector3(frame == 2 ? side * -.13f : side * .23f, -.44f, .32f),
                    rotation = yaw * Quaternion.Euler(frame * 15, side * 23, -side * 11),
                    skeleton = CandyHandSkeleton.Rest(left, frame == 2 ? .92f : .15f)
                };
            }
            return new CandyAvatarFrame
            {
                feet = feet, head = head, scale = scale, headRotation = yaw * Quaternion.Euler(-frame * 4, 0, 0),
                left = Hand(true), right = Hand(false), danceWeight = frame == 4 ? .8f : 0,
                danceLeftFoot = new Vector3(-.2f, .16f, .14f), danceRightFoot = new Vector3(.2f, .1f, -.15f),
                danceTorsoEuler = new Vector3(12, 8, 4)
            };
        }

        static void CheckAnchors(CandyPlayerRig rig, CandyAvatarFrame frame)
        {
            var head = frame.head + (frame.headRotation * rig.style.headCenterOffset + Vector3.down * .14f) * frame.scale;
            if (Vector3.Distance(rig.LeftPalm.position, frame.left.position) > .001f ||
                Vector3.Distance(rig.RightPalm.position, frame.right.position) > .001f ||
                Vector3.Distance(rig.HeadAnchor.position, head) > .001f ||
                Quaternion.Angle(rig.LeftPalm.rotation, frame.left.rotation) > .1f ||
                Quaternion.Angle(rig.RightPalm.rotation, frame.right.rotation) > .1f ||
                Quaternion.Angle(rig.HeadAnchor.rotation, frame.headRotation) > .1f)
                throw new InvalidOperationException("The rig moved a frame-supplied head or palm anchor.");
        }

        static void RecordBones(TextWriter writer, string view, int frame, CandyPlayerRig rig)
        {
            var bones = rig.bodyRenderer.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                var p = bone.position;
                var q = bone.rotation;
                var s = bone.localScale;
                writer.WriteLine(FormattableString.Invariant($"{view},{frame},{i},{p.x:R},{p.y:R},{p.z:R},{q.x:R},{q.y:R},{q.z:R},{q.w:R},{s.x:R},{s.y:R},{s.z:R}"));
            }
        }
    }
}
