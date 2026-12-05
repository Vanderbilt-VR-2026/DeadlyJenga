using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // Gingerbread Kingdom draws ~800 loose pieces with ~2,600 submeshes, one draw each, which Quest
    // cannot afford with the town in view. While a piece rests, its art is copied into a combined mesh
    // per 16 m cell and material, and its own renderers are hidden. A piece that moves, or whose look
    // changes (a disaster's property block or material), is detached: its triangles in the combined mesh
    // are collapsed with one small index-buffer write and its own renderers draw again. Nothing is ever
    // rebuilt during play; a map rebuild throws the batches away and builds them again, a few per frame.
    [DefaultExecutionOrder(960)]
    public sealed class KingdomRestingBatches : MonoBehaviour
    {
        public static bool Enabled = true;
        const float Cell = 16, SettleDelay = 4, MoveLimit = .02f;
        // cos(0.5 degree): a 1 degree turn detaches.
        static readonly float TurnDot = Mathf.Cos(.5f * Mathf.Deg2Rad);
        const int LookChecksPerFrame = 48;
        static readonly Unity.Profiling.ProfilerMarker Marker = new Unity.Profiling.ProfilerMarker("DJ.KingdomRestingBatches");

        sealed class Source
        {
            public Rigidbody body; public MeshRenderer[] renderers; public Material[][] materials;
            public Vector3 position; public Quaternion rotation;
            public readonly List<(Batch batch, int start, int count)> ranges = new();
            public bool detached;
        }
        sealed class Batch
        {
            public Vector2Int cell; public Material material; public ShadowCastingMode shadows; public bool receive;
            public readonly List<(Source source, MeshRenderer renderer, Mesh mesh, int submesh)> parts = new();
            public Mesh mesh; public GameObject owner; public bool built;
        }

        readonly List<Source> sources = new();
        readonly List<Batch> batches = new();
        readonly Dictionary<(Vector2Int, Material, ShadowCastingMode, bool), Batch> lookup = new();
        IWorldQuery world; int revision = -1; float buildAt; int buildCursor = -1, lookCursor;
        // Scratch buffers reused for every build and detach (no per-frame allocation).
        readonly List<Vector3> positions = new(), normals = new(), sourceVerts = new(), sourceNormals = new();
        readonly List<Vector4> tangents = new(), extras = new(), sourceTangents = new(), sourceExtras = new();
        readonly List<Vector2> uvs = new(), sourceUvs = new();
        readonly List<int> indices = new(), sourceIndices = new();
        int[] remap = new int[0], stamp = new int[0]; int stampValue;
        int[] zeros = new int[0];

        public int BatchCount { get; private set; }
        public bool BuildComplete => buildCursor >= 0 && buildCursor >= batches.Count;
        public int SourceCount => sources.Count;
        public int HiddenRenderers { get; private set; }
        public int DetachedSources { get; private set; }

        void LateUpdate()
        {
            using var measurement = Marker.Auto();
            var current = Services.World;
            int version = current is ISyncedWorld sync ? sync.Revision : 0;
            bool wanted = Enabled && current is ITraversalCollisionWorld { UsesOriginalColliders: true };
            if (!ReferenceEquals(current, world) || version != revision || !wanted && batches.Count > 0)
            {
                Release();
                world = current; revision = version; buildAt = Time.time + SettleDelay; buildCursor = -1;
            }
            if (!wanted || world == null) return;
            if (buildCursor < 0)
            {
                if (Time.time < buildAt) return;
                Collect();
                buildCursor = 0;
            }
            // Build combined meshes for at most ~2 ms per frame (at least one).
            long started = System.Diagnostics.Stopwatch.GetTimestamp(), budget = System.Diagnostics.Stopwatch.Frequency / 500;
            while (buildCursor < batches.Count)
            {
                Build(batches[buildCursor++]);
                if (System.Diagnostics.Stopwatch.GetTimestamp() - started > budget) break;
            }
            Watch();
        }

        void Collect()
        {
            foreach (var body in world.Blocks)
            {
                if (!body || !body.gameObject.activeInHierarchy) continue;
                var visual = body.transform.Find("Visual");
                if (!visual) continue;
                var renderers = visual.GetComponentsInChildren<MeshRenderer>();
                if (renderers.Length == 0 || !Batchable(renderers)) continue;
                var source = new Source { body = body, renderers = renderers, materials = new Material[renderers.Length][],
                    position = body.transform.position, rotation = body.transform.rotation };
                Vector3 center = Vector3.zero;
                for (int i = 0; i < renderers.Length; i++) { source.materials[i] = renderers[i].sharedMaterials; center += renderers[i].bounds.center; }
                center /= renderers.Length;
                var cell = new Vector2Int(Mathf.FloorToInt(center.x / Cell), Mathf.FloorToInt(center.z / Cell));
                sources.Add(source);
                for (int r = 0; r < renderers.Length; r++)
                {
                    var renderer = renderers[r];
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    for (int s = 0; s < mesh.subMeshCount && s < source.materials[r].Length; s++)
                    {
                        if (mesh.GetIndexCount(s) == 0) continue;
                        var key = (cell, source.materials[r][s], renderer.shadowCastingMode, renderer.receiveShadows);
                        if (!lookup.TryGetValue(key, out var batch))
                        {
                            batch = new Batch { cell = cell, material = key.Item2, shadows = key.Item3, receive = key.Item4 };
                            lookup.Add(key, batch); batches.Add(batch);
                        }
                        batch.parts.Add((source, renderer, mesh, s));
                    }
                }
            }
        }

        static bool Batchable(MeshRenderer[] renderers)
        {
            foreach (var renderer in renderers)
            {
                if (!renderer.enabled || renderer.forceRenderingOff || renderer.HasPropertyBlock()) return false;
                var filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh || !filter.sharedMesh.isReadable) return false;
                foreach (var material in renderer.sharedMaterials)
                    if (!material || material.renderQueue > 2500) return false;
            }
            return true;
        }

        void Build(Batch batch)
        {
            positions.Clear(); normals.Clear(); tangents.Clear(); uvs.Clear(); extras.Clear(); indices.Clear();
            bool hasExtras = false;
            foreach (var (source, renderer, mesh, submesh) in batch.parts)
            {
                if (source.detached || !renderer || !mesh) continue;
                int vertexCount = mesh.vertexCount;
                if (remap.Length < vertexCount) { remap = new int[vertexCount]; stamp = new int[vertexCount]; stampValue = 0; }
                stampValue++;
                mesh.GetVertices(sourceVerts); mesh.GetNormals(sourceNormals); mesh.GetTangents(sourceTangents);
                mesh.GetUVs(0, sourceUvs); mesh.GetUVs(2, sourceExtras); mesh.GetTriangles(sourceIndices, submesh);
                var matrix = renderer.localToWorldMatrix;
                hasExtras |= sourceExtras.Count > 0;
                int start = indices.Count;
                foreach (int index in sourceIndices)
                {
                    if (stamp[index] != stampValue)
                    {
                        stamp[index] = stampValue; remap[index] = positions.Count;
                        positions.Add(matrix.MultiplyPoint3x4(sourceVerts[index]));
                        normals.Add(index < sourceNormals.Count ? matrix.MultiplyVector(sourceNormals[index]).normalized : Vector3.up);
                        if (index < sourceTangents.Count)
                        {
                            var t = sourceTangents[index]; var d = matrix.MultiplyVector(t).normalized;
                            tangents.Add(new Vector4(d.x, d.y, d.z, t.w));
                        }
                        else tangents.Add(new Vector4(1, 0, 0, 1));
                        uvs.Add(index < sourceUvs.Count ? sourceUvs[index] : Vector2.zero);
                        extras.Add(index < sourceExtras.Count ? sourceExtras[index] : Vector4.zero);
                    }
                    indices.Add(remap[index]);
                }
                source.ranges.Add((batch, start, indices.Count - start));
            }
            if (indices.Count == 0) { batch.built = true; return; }
            var combined = new Mesh { name = "Gingerbread resting batch", indexFormat = IndexFormat.UInt32 };
            combined.SetVertices(positions); combined.SetNormals(normals); combined.SetTangents(tangents);
            combined.SetUVs(0, uvs);
            if (hasExtras) combined.SetUVs(2, extras);
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            combined.SetIndexBufferParams(indices.Count, IndexFormat.UInt32);
            combined.SetIndexBufferData(indices, 0, 0, indices.Count, quiet);
            combined.subMeshCount = 1;
            combined.SetSubMesh(0, new SubMeshDescriptor(0, indices.Count), MeshUpdateFlags.DontValidateIndices);
            combined.RecalculateBounds();
            var owner = new GameObject("Resting batch " + batch.cell + " " + batch.material.name);
            owner.transform.SetParent(transform, false);
            owner.layer = gameObject.layer;
            owner.AddComponent<MeshFilter>().sharedMesh = combined;
            var view = owner.AddComponent<MeshRenderer>();
            view.sharedMaterial = batch.material; view.shadowCastingMode = batch.shadows; view.receiveShadows = batch.receive;
            batch.mesh = combined; batch.owner = owner; batch.built = true;
            BatchCount++;
            // A source is hidden once every batch holding its art exists.
            foreach (var (source, _, _, _) in batch.parts)
            {
                if (source.detached || source.renderers[0].forceRenderingOff) continue;
                bool ready = true;
                foreach (var range in source.ranges) ready &= range.batch.built;
                if (ready && source.ranges.Count == CountParts(source))
                {
                    foreach (var renderer in source.renderers) if (renderer) renderer.forceRenderingOff = true;
                    HiddenRenderers += source.renderers.Length;
                }
            }
        }

        int CountParts(Source source)
        {
            int count = 0;
            for (int r = 0; r < source.renderers.Length; r++)
            {
                var mesh = source.renderers[r] ? source.renderers[r].GetComponent<MeshFilter>().sharedMesh : null;
                if (!mesh) continue;
                for (int s = 0; s < mesh.subMeshCount && s < source.materials[r].Length; s++) if (mesh.GetIndexCount(s) > 0) count++;
            }
            return count;
        }

        // Moving pieces detach at once; a changed look is noticed within a few frames.
        void Watch()
        {
            foreach (var source in sources)
            {
                if (source.detached) continue;
                var body = source.body;
                if (!body || !body.gameObject.activeInHierarchy) { Detach(source); continue; }
                // Checked even for sleeping or kinematic bodies: network replicas move kinematically.
                var t = body.transform;
                if ((t.position - source.position).sqrMagnitude > MoveLimit * MoveLimit ||
                    Mathf.Abs(Quaternion.Dot(t.rotation, source.rotation)) < TurnDot) Detach(source);
            }
            for (int n = 0; n < LookChecksPerFrame && sources.Count > 0; n++)
            {
                lookCursor = (lookCursor + 1) % sources.Count;
                var source = sources[lookCursor];
                if (source.detached) continue;
                for (int r = 0; r < source.renderers.Length; r++)
                {
                    var renderer = source.renderers[r];
                    if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.HasPropertyBlock() ||
                        !SameMaterials(renderer, source.materials[r])) { Detach(source); break; }
                }
            }
        }

        static readonly List<Material> current = new();
        static bool SameMaterials(Renderer renderer, Material[] expected)
        {
            renderer.GetSharedMaterials(current);
            if (current.Count != expected.Length) return false;
            for (int i = 0; i < expected.Length; i++) if (current[i] != expected[i]) return false;
            return true;
        }

        void Detach(Source source)
        {
            source.detached = true;
            DetachedSources++;
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds |
                MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;
            foreach (var (batch, start, count) in source.ranges)
            {
                if (!batch.mesh || count == 0) continue;
                if (zeros.Length < count) zeros = new int[Mathf.NextPowerOfTwo(count)];
                // Every corner on vertex 0: the triangles have no area and draw nothing.
                batch.mesh.SetIndexBufferData(zeros, 0, start, count, quiet);
            }
            foreach (var renderer in source.renderers)
                if (renderer && renderer.forceRenderingOff) { renderer.forceRenderingOff = false; HiddenRenderers--; }
        }

        void Release()
        {
            foreach (var source in sources)
                foreach (var renderer in source.renderers)
                    if (renderer) renderer.forceRenderingOff = false;
            foreach (var batch in batches)
            {
                if (batch.owner) Destroy(batch.owner);
                if (batch.mesh) Destroy(batch.mesh);
            }
            sources.Clear(); batches.Clear(); lookup.Clear();
            BatchCount = HiddenRenderers = DetachedSources = 0;
        }

        void OnDisable() { Release(); world = null; revision = -1; }
    }
}
