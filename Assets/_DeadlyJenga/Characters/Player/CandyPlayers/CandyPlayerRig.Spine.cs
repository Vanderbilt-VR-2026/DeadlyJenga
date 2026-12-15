using DeadlyJenga.Core;
using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    // The torso has three bones: pelvis (the old Torso bone), spine and chest.
    // The two extra bones are added when the rig wakes, so the saved prefab and the
    // 44-bone list other scripts use do not change. The torso mesh is re-weighted by height.
    public sealed partial class CandyPlayerRig
    {
        const int SpineBoneIndex = 44, ChestBoneIndex = 45, SkinBoneCount = 46;
        internal static bool IsTorsoSkinBone(int bone) => bone == 0 || bone == SpineBoneIndex || bone == ChestBoneIndex;
        const string SpineName = "Candy spine", ChestName = "Candy chest";
        static readonly Dictionary<Mesh, Mesh> spineMeshes = new();
        Transform spine, chest;
        // Local pose of the pelvis and chest, used to place the legs and the shoulders.
        Vector3 pelvisPosition, chestPosition;
        Quaternion pelvisRotation = Quaternion.identity, chestRotation = Quaternion.identity;
        float breathSeed;
        public Transform SpineBone => spine;
        public Transform ChestBone => chest;

        void EnsureSpine()
        {
            if (!bodyRenderer || bones == null || bones.Length < 44) return;
            breathSeed = (GetInstanceID() & 1023) * .037f;
            spine = FindSpineBone(SpineName);
            chest = FindSpineBone(ChestName);
            if (!spine) spine = NewSpineBone(SpineName);
            if (!chest) chest = NewSpineBone(ChestName);
            var current = bodyRenderer.bones;
            if (current.Length < SkinBoneCount)
            {
                var all = new Transform[SkinBoneCount];
                for (int i = 0; i < current.Length && i < SpineBoneIndex; i++) all[i] = current[i];
                all[SpineBoneIndex] = spine; all[ChestBoneIndex] = chest;
                bodyRenderer.bones = all;
            }
            else
            {
                var all = (Transform[])current.Clone();
                all[SpineBoneIndex] = spine; all[ChestBoneIndex] = chest;
                bodyRenderer.bones = all;
            }
            bodyRenderer.sharedMesh = SpineMesh(bodyRenderer.sharedMesh);
        }

        Transform FindSpineBone(string boneName)
        {
            for (int i = 0; i < transform.childCount; i++)
                if (transform.GetChild(i).name == boneName) return transform.GetChild(i);
            return null;
        }

        Transform NewSpineBone(string boneName)
        {
            var bone = new GameObject(boneName).transform;
            bone.SetParent(transform, false);
            return bone;
        }

        // Pelvis keeps the lower torso, the spine takes the waist and the chest takes the ribs and shoulders.
        static Mesh SpineMesh(Mesh source)
        {
            if (!source || !source.isReadable || source.bindposes.Length < 44) return source;
            if (source.bindposes.Length >= SkinBoneCount) return source;
            if (spineMeshes.TryGetValue(source, out var cached) && cached) return cached;
            var vertices = source.vertices;
            var weights = source.boneWeights;
            if (weights.Length != vertices.Length) return source;
            for (int i = 0; i < vertices.Length; i++)
            {
                var w = weights[i];
                if (w.boneIndex0 != 0 || w.weight0 < .99f) continue;
                float y = vertices[i].y;
                float toSpine = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.70f, .92f, y));
                float toChest = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.96f, 1.16f, y));
                var pelvis = (bone: 0, weight: 1 - toSpine);
                var waist = (bone: SpineBoneIndex, weight: toSpine * (1 - toChest));
                var ribs = (bone: ChestBoneIndex, weight: toSpine * toChest);
                // Reduced skinning reads the strongest influences from the first slots.
                if (pelvis.weight < waist.weight) (pelvis, waist) = (waist, pelvis);
                if (waist.weight < ribs.weight) (waist, ribs) = (ribs, waist);
                if (pelvis.weight < waist.weight) (pelvis, waist) = (waist, pelvis);
                weights[i] = new BoneWeight
                {
                    boneIndex0 = pelvis.bone, weight0 = pelvis.weight,
                    boneIndex1 = waist.bone, weight1 = waist.weight,
                    boneIndex2 = ribs.bone, weight2 = ribs.weight
                };
            }
            // The baked arm tapers to a point at the shoulder. Round the first three
            // rings back over the joint so a raised arm still overlaps the chest.
            var normals = source.normals;
            var bindings = source.bindposes;
            RoundShoulder(2);
            RoundShoulder(5);
            void RoundShoulder(int upper)
            {
                var local = bindings[upper];
                var root = local.inverse;
                const float radius = .069f;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (weights[i].boneIndex0 != upper || weights[i].weight0 < .99f) continue;
                    var p = local.MultiplyPoint3x4(vertices[i]);
                    if (p.y < -.001f || p.y >= .07f) continue;
                    var radial = new Vector3(p.x, 0, p.z).normalized;
                    // Preserve the collapsed tip and the existing UV seam.
                    float angle = Mathf.Clamp01(p.y / .046f) * Mathf.PI * .5f;
                    var normal = radial * Mathf.Sin(angle) - Vector3.up * Mathf.Cos(angle);
                    var cap = normal * radius + Vector3.up * .008f;
                    float blend = Mathf.SmoothStep(1, 0, (p.y - .046f) / .024f);
                    vertices[i] = Vector3.Lerp(vertices[i], root.MultiplyPoint3x4(cap), blend);
                    normals[i] = Vector3.Slerp(normals[i], root.MultiplyVector(normal), blend);
                }
            }
            var mesh = Object.Instantiate(source);
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateTangents();
            mesh.name = source.name + " (spine)";
            mesh.boneWeights = weights;
            var binds = new Matrix4x4[SkinBoneCount];
            var old = source.bindposes;
            for (int i = 0; i < old.Length && i < SpineBoneIndex; i++) binds[i] = old[i];
            // The new bones rest at the rig origin, exactly like the pelvis bone.
            binds[SpineBoneIndex] = binds[ChestBoneIndex] = old[0];
            mesh.bindposes = binds;
            mesh.RecalculateBounds();
            spineMeshes[source] = mesh; spineMeshes[mesh] = mesh;
            return mesh;
        }

        // A dead-body copy moves only the pelvis, so the spine bones ride along with it.
        void SnapSpineToTorso()
        {
            if (!spine || !chest || bones == null) return;
            spine.SetParent(bones[0], false); chest.SetParent(bones[0], false);
            spine.localPosition = chest.localPosition = Vector3.zero;
            spine.localRotation = chest.localRotation = Quaternion.identity;
            spine.localScale = chest.localScale = Vector3.one;
        }

        // Every spine bone turns about its own pivot on top of the bone below it.
        // Pivots sit in the scaled torso (crouch and width already applied), like the old waist pivot.
        void PoseSpine(Vector3 offset, Quaternion pelvis, Quaternion spineRelative, Quaternion chestRelative, float crouch, float width)
        {
            var size = new Vector3(width, crouch, 1);
            Vector3 p0 = Vector3.up * (.67f * crouch), p1 = Vector3.up * (.80f * crouch), p2 = Vector3.up * (1.0f * crouch);
            pelvisRotation = pelvis;
            pelvisPosition = offset + p0 - pelvis * p0;
            Quaternion r1 = pelvis * spineRelative;
            Vector3 o1 = pelvisPosition + pelvis * (p1 - spineRelative * p1);
            chestRotation = r1 * chestRelative;
            chestPosition = o1 + r1 * (p2 - chestRelative * p2);
            bones[0].SetLocalPositionAndRotation(pelvisPosition, pelvisRotation);
            bones[0].localScale = size;
            if (!spine || !chest) { chestPosition = pelvisPosition; chestRotation = pelvisRotation; return; }
            if (spine.parent != transform) { spine.SetParent(transform, false); chest.SetParent(transform, false); }
            spine.SetLocalPositionAndRotation(o1, r1);
            spine.localScale = size;
            chest.SetLocalPositionAndRotation(chestPosition, chestRotation);
            chest.localScale = size;
        }

        // Lean, hip and shoulder counter-rotation and breathing, shared between the three torso bones.
        void PoseTorso(CandyAvatarFrame frame, Vector3 offset, float crouch, float width, float run, float dance, bool moving, float landing)
        {
            float gait = moving ? Mathf.InverseLerp(.12f, 4f, locomotionSpeed) : 0f;
            float counter = ArmCounterSwing(Mathf.Cos(walkPhase));
            // Pitch and roll follow the stride direction. The body leans a little when walking and more when running.
            float lean = run * 14f + gait * (1f - run) * 3f;
            float pitch = lean * strideDirection.z + landing * 16f;
            float roll = -(run * 13f + gait * (1f - run) * 2f) * strideDirection.x;
            // Hips and shoulders twist against each other, in time with the arm swing.
            // chestYaw (set before this call) turns the spine and chest toward the head and hands.
            float twist = Mathf.Lerp(3.5f, 9f, run) * gait * counter;
            float breath = Mathf.Sin(Time.time * 1.7f + breathSeed) * (1f - gait * .7f);
            pitch += traversalPitch;
            roll += traversalRoll;
            float hipTurn = 0;
            if (adaptive)
            {
                var local = Quaternion.Inverse(transform.rotation) * (impulse + hitLean);
                pitch += 10 * local.z + 8 * brake - 9 * flinch;
                roll -= 12 * local.x + 7 * turnLoad - 3 * weightSide;
                hipTurn = -12 * turnLoad + 5 * weightSide;
                twist += -11 * turnLoad + 12 * flinch;
                if (moving && gait < .1f)
                    breath += .38f * Mathf.Sin(Time.time * 1.31f + breathSeed);
            }
            Quaternion pelvis = Quaternion.Euler(frame.danceTorsoEuler * dance) * Quaternion.Euler(pitch * .25f, twist * .6f + hipTurn, roll * .2f);
            Quaternion spineStep = Quaternion.Euler(pitch * .35f + breath * .4f, -twist * .7f + chestYaw * .4f, roll * .35f);
            Quaternion chestStep = Quaternion.Euler(pitch * .4f + breath * .8f, -twist * .9f + chestYaw * .6f - hipTurn, roll * .45f);
            PoseSpine(offset, pelvis, spineStep, chestStep, crouch, width);
            if (spine && chest && GlazedBody && (!attachments || attachments.Appearance.clothing == AvatarClothing.None))
                ShapeCandyTorso(landing);
        }

        // Scale around the middle of the molded body. The IK anchors above stay in tracking space.
        void ShapeCandyTorso(float landing)
        {
            var skin = attachments ? attachments.Appearance.skin : AvatarSkin.Default;
            float softness = skin switch
            {
                AvatarSkin.DeepSeaDiver or AvatarSkin.Astronaut or AvatarSkin.NeonRobot or AvatarSkin.CrystalKnight => .2f,
                AvatarSkin.Snowman or AvatarSkin.Clownfish or AvatarSkin.Pineapple or AvatarSkin.CandyCorn => .55f,
                _ => 1f
            };
            float squash = .048f * landing * softness;
            float stretch = softness * .018f * Mathf.Sin(landing * Mathf.PI) * (1f - landing);
            float height = 1f - squash + stretch;
            float radius = 1f / Mathf.Sqrt(height);
            var waist = spine.localScale;
            var ribs = chest.localScale;
            spine.localScale = new Vector3(waist.x * (1f + .045f * softness) * radius, waist.y * height, waist.z * (1f + .055f * softness) * radius);
            chest.localScale = new Vector3(ribs.x * (1f + .015f * softness) * radius, ribs.y * height, ribs.z * (1f + .035f * softness) * radius);
            spine.localPosition += spine.localRotation * Vector3.up * (.83f * waist.y * (1f - height));
            chest.localPosition += chest.localRotation * Vector3.up * (.83f * ribs.y * (1f - height));
        }

        // The three torso bones as one block (a downed body is stiff).
        void PoseSpineRigid()
        {
            if (!spine || !chest) return;
            spine.localPosition = chest.localPosition = bones[0].localPosition;
            spine.localRotation = chest.localRotation = bones[0].localRotation;
            spine.localScale = chest.localScale = bones[0].localScale;
            pelvisPosition = chestPosition = bones[0].localPosition;
            pelvisRotation = chestRotation = bones[0].localRotation;
        }
    }
}
