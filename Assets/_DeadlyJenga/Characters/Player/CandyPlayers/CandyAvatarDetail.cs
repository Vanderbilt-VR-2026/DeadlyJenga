using System.Collections.Generic;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyPlayers
{
    // Only distant external bodies change detail. Tracking, skeletons and local hands stay exact.
    [DefaultExecutionOrder(450)]
    public sealed class CandyAvatarDetail : MonoBehaviour
    {
        static readonly Dictionary<(Mesh, int), Mesh> meshes = new Dictionary<(Mesh, int), Mesh>();
        static Camera[] cameras = new Camera[8];
        static int cameraFrame = -1, cameraCount, users;
        static int lastRendererBuildFrame = -1;
        static readonly ProfilerMarker BuildRenderer = new("DJ.Avatar.BuildDetailRenderer");
        static readonly ProfilerMarker ReduceMesh = new("DJ.Avatar.ReduceDetailMesh");
        static readonly ProfilerMarker ReadMesh = new("DJ.Avatar.ReadDetailMesh");
        static readonly ProfilerMarker WriteSkin = new("DJ.Avatar.WriteDetailSkin");
        static MeshWorkspace meshWorkspace;
        readonly List<Material> sharedMaterials = new List<Material>();
        CandyPlayerRig rig;
        Mesh fullBody, fullHead;
        SkinnedMeshRenderer[] bodies = new SkinnedMeshRenderer[3], heads = new SkinnedMeshRenderer[3];
        MaterialPropertyBlock properties;
        float nextRefresh;
        int detail;
        public int Detail => detail;
        internal Mesh FullHeadMesh => fullHead;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            foreach (var mesh in meshes.Values) if (mesh) { if(Application.isPlaying)Destroy(mesh);else DestroyImmediate(mesh); }
            meshes.Clear(); cameraFrame = -1; cameraCount = 0; users = 0;
            meshWorkspace = null;
            lastRendererBuildFrame = -1;
        }
        void Awake()
        {
            properties = new MaterialPropertyBlock();
            users++;rig = GetComponent<CandyPlayerRig>();
            fullBody = rig.bodyRenderer.sharedMesh; fullHead = rig.headRenderer.sharedMesh;
            bodies[0] = rig.bodyRenderer; heads[0] = rig.headRenderer;
        }
        internal void SetWardrobeMeshes(Mesh body, Mesh head)
        {
            fullBody = body;
            fullHead = head;
            for (int level = 0; level < bodies.Length; level++)
            {
                if (bodies[level]) bodies[level].sharedMesh = Reduced(body, level);
                if (heads[level]) heads[level].sharedMesh = Reduced(head, level);
            }
        }

        void LateUpdate()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .2f + (GetInstanceID() & 15) * .005f;
            Refresh(spreadBuilds: true);
        }
        public void Refresh() => Refresh(spreadBuilds: false);

        void Refresh(bool spreadBuilds)
        {
            if (!rig || !rig.enabled) return;
            int level = 0;
            if (!rig.ownerCamera)
            {
                if (cameraFrame != Time.frameCount)
                {
                    cameraFrame = Time.frameCount;
                    int count = Camera.allCamerasCount;
                    if (cameras.Length < count) cameras = new Camera[Mathf.NextPowerOfTwo(count)];
                    cameraCount = Camera.GetAllCameras(cameras);
                }
                float distance = float.PositiveInfinity;
                for (int i = 0; i < cameraCount; i++)
                {
                    var camera = cameras[i];
                    if (!camera || !camera.isActiveAndEnabled || camera.cameraType != CameraType.Game) continue;
                    if (camera.orthographic) { distance = 0; break; }
                    float projected = Vector3.Distance(camera.transform.position, rig.transform.position) / Mathf.Max(.1f, rig.transform.lossyScale.y);
                    projected *= Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f) / .57735f;
                    distance = Mathf.Min(distance, projected);
                }
                if (!float.IsPositiveInfinity(distance))
                    level = distance < (detail == 0 ? 8 : 7) ? 0 : distance < (detail == 2 ? 18 : 21) ? 1 : 2;
            }
            if (level == detail) return;
            if (spreadBuilds && level > 0 && (!bodies[level] || !heads[level]))
            {
                // Keep the current visible pair until this avatar can build both new renderers.
                if (lastRendererBuildFrame == Time.frameCount) return;
                lastRendererBuildFrame = Time.frameCount;
            }
            rig.bodyRenderer = Select(bodies, rig.bodyRenderer, fullBody, level);
            rig.headRenderer = Select(heads, rig.headRenderer, fullHead, level);
            detail = level;
        }
        SkinnedMeshRenderer Select(SkinnedMeshRenderer[] levels, SkinnedMeshRenderer current, Mesh source, int level)
        {
            var next = levels[level];
            if (!next)
            {
                using var build = BuildRenderer.Auto();
                var original = levels[0];
                var child = new GameObject(original.name + " detail " + level);
                child.layer = original.gameObject.layer;
                child.transform.SetParent(original.transform.parent, false);
                child.transform.localPosition = original.transform.localPosition;
                child.transform.localRotation = original.transform.localRotation;
                child.transform.localScale = original.transform.localScale;
                next = child.AddComponent<SkinnedMeshRenderer>();
                next.enabled = false;
                next.sharedMesh = Reduced(source, level);
                next.bones = original.bones;
                next.rootBone = original.rootBone;
                next.localBounds = original.localBounds;
                next.quality = original.quality;
                next.updateWhenOffscreen = original.updateWhenOffscreen;
                next.skinnedMotionVectors = original.skinnedMotionVectors;
                levels[level] = next;
            }
            if (next == current) return current;
            if (properties == null) properties = new MaterialPropertyBlock();
            // Each renderer keeps one vertex layout for its entire lifetime.
            current.GetPropertyBlock(properties);
            next.SetPropertyBlock(properties);
            current.GetSharedMaterials(sharedMaterials);
            next.SetSharedMaterials(sharedMaterials);
            for (int index = 0; index < sharedMaterials.Count; index++)
            {
                current.GetPropertyBlock(properties, index);
                // A slot override takes precedence over the body tint on the renderer.
                next.SetPropertyBlock(properties.isEmpty ? null : properties, index);
            }
            next.shadowCastingMode = current.shadowCastingMode;
            next.receiveShadows = current.receiveShadows;
            next.renderingLayerMask = current.renderingLayerMask;
            next.lightProbeUsage = current.lightProbeUsage;
            next.reflectionProbeUsage = current.reflectionProbeUsage;
            next.motionVectorGenerationMode = current.motionVectorGenerationMode;
            next.forceRenderingOff = current.forceRenderingOff;
            next.enabled = current.enabled;
            current.enabled = false;
            return next;
        }

        // All mesh reduction runs synchronously on Unity's main thread.
        sealed class MeshWorkspace
        {
            public readonly List<Vector3> positions = new(), normals = new(), vertices = new(), mergedNormals = new();
            public readonly List<Vector2> uv = new(), mergedUv = new();
            public readonly List<BoneWeight> weights = new(), skin = new();
            public readonly List<int> counts = new(), indices = new(), triangles = new();
            public readonly Dictionary<(Vector3Int, int, int, int, int, int, int), int> groups = new();
            public int[] mapping = System.Array.Empty<int>();
        }

        public static Mesh Reduced(Mesh source, int level)
        {
            if (!source || level == 0 || !source.isReadable) return source;
            if (meshes.TryGetValue((source, level), out var found) && found) return found;
            using var reduction = ReduceMesh.Auto();
            // Skin partitions stop neighbouring fingers or differently driven joints welding together.
            var work = meshWorkspace ??= new MeshWorkspace();
            var positions = work.positions; var normals = work.normals; var uv = work.uv;
            var weights = work.weights;
            using (ReadMesh.Auto())
            {
                source.GetVertices(positions); source.GetNormals(normals); source.GetUVs(0, uv);
                source.GetBoneWeights(weights);
            }
            if (weights.Count != positions.Count || normals.Count != positions.Count || uv.Count != positions.Count) return source;
            float size = level == 1 ? .009f : .022f;
            var groups = work.groups; var vertices = work.vertices; var ns = work.mergedNormals;
            var tex = work.mergedUv; var skin = work.skin; var counts = work.counts;
            groups.Clear(); vertices.Clear(); ns.Clear(); tex.Clear(); skin.Clear(); counts.Clear();
            if (work.mapping.Length < positions.Count) work.mapping = new int[Mathf.NextPowerOfTwo(positions.Count)];
            var mapping = work.mapping;
            for (int i = 0; i < positions.Count; i++)
            {
                var w = weights[i]; var p = positions[i];
                var key = (Vector3Int.RoundToInt(p / size), w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3, Mathf.RoundToInt(w.weight0 * 8), Mathf.RoundToInt(w.weight1 * 8));
                if (!groups.TryGetValue(key, out int index))
                {
                    index = vertices.Count; groups.Add(key, index); vertices.Add(p); ns.Add(normals[i]); tex.Add(uv[i]); skin.Add(w); counts.Add(1);
                }
                else { vertices[index] += p; ns[index] += normals[i]; tex[index] += uv[i]; counts[index]++; }
                mapping[i] = index;
            }
            for (int i = 0; i < vertices.Count; i++) { vertices[i] /= counts[i]; ns[i] = ns[i].normalized; tex[i] /= counts[i]; }
            var mesh = new Mesh { name = source.name + " external detail " + level, indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices); mesh.SetNormals(ns); mesh.SetUVs(0, tex);
            WriteDetailSkin(mesh, source, skin);
            mesh.subMeshCount = source.subMeshCount;
            var triangles = work.triangles; var indices = work.indices;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                triangles.Clear(); source.GetTriangles(indices, sub);
                for (int i = 0; i < indices.Count; i += 3)
                {
                    int a = mapping[indices[i]], b = mapping[indices[i + 1]], c = mapping[indices[i + 2]];
                    if (a == b || a == c || b == c) continue;
                    triangles.Add(a); triangles.Add(b); triangles.Add(c);
                }
                mesh.SetTriangles(triangles, sub, false);
            }
            mesh.bounds = source.bounds;
            meshes[(source, level)] = mesh; return mesh;
        }
        static void WriteDetailSkin(Mesh mesh, Mesh source, List<BoneWeight> skin)
        {
            using var measurement = WriteSkin.Auto();
            mesh.SetBindposes(source.GetBindposes());
            using var counts = new NativeArray<byte>(skin.Count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            using var weights = new NativeArray<BoneWeight1>(skin.Count * 4, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            int used = PackWeights(skin, counts, weights);
            mesh.SetBoneWeights(counts, weights.GetSubArray(0, used));
        }
        static int PackWeights(List<BoneWeight> skin, NativeArray<byte> counts, NativeArray<BoneWeight1> weights)
        {
            int end = 0;
            for (int i = 0; i < skin.Count; i++)
            {
                int start = end;
                var vertex = skin[i];
                Add(vertex.boneIndex0, vertex.weight0);
                Add(vertex.boneIndex1, vertex.weight1);
                Add(vertex.boneIndex2, vertex.weight2);
                Add(vertex.boneIndex3, vertex.weight3);
                counts[i] = (byte)(end - start);
            }
            return end;

            void Add(int bone, float weight)
            {
                if (weight > 0)
                    weights[end++] = new BoneWeight1 { boneIndex = bone, weight = weight };
            }
        }
        void OnDestroy() { if(--users<=0)Reset(); }
        void OnDisable()
        {
            if (!rig || !rig.enabled) return;
            rig.bodyRenderer = Select(bodies, rig.bodyRenderer, fullBody, 0);
            rig.headRenderer = Select(heads, rig.headRenderer, fullHead, 0);
            detail = 0;
        }
    }
}
