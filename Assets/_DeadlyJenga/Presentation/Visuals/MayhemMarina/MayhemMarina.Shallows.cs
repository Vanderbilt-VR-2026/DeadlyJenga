using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace DeadlyJenga.CandyArt.Marina
{
    // Q57: the Cargo map's clear, glimmering shallows at the lobby beach. The ocean shader already
    // has Cargo's coast look; it only needs to know how deep the water really is. This bakes the
    // sand and rock heights into a small height map (once, when the lobby is built), so the water
    // turns clear over the shallow sand, shows the sand's refracted-light glimmer, foams at the
    // edge, and laps up the sand and back (ShoreLap metres, in the ocean and sand shaders).
    public sealed partial class MayhemMarina
    {
        public const int ShoreMapSize = 192;
        public const float ShoreMapExtent = 80;
        public const float ShoreLap = .05f;
        public static readonly Vector2 ShoreMapCenter = new(0, 3);
        public Texture2D ShoreHeights => shoreHeights;
        public MeshRenderer ShoreSand => mesh?.RendererFor(MarinaFinish.Sand);
        // For the lobby checks: shallow and dry grid points, and how long the bake took.
        public int ShallowTexels { get; private set; }
        public int DryTexels { get; private set; }
        public float ShoreBakeMilliseconds { get; private set; }
        Texture2D shoreHeights;

        // Heights are stored above the seabed reference the ocean uses (_SandTop).
        float SeabedReference => OceanLevel - SeabedDepth;

        void BuildShoreHeights()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int n = ShoreMapSize;
            float cell = ShoreMapExtent / n;
            var min = ShoreMapCenter - Vector2.one * (ShoreMapExtent * .5f);
            var heights = new float[n * n];
            for (int i = 0; i < heights.Length; i++) heights[i] = -.6f;
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            foreach (var finish in new[] { MarinaFinish.Sand, MarinaFinish.Rock })
            {
                vertices.Clear(); indices.Clear();
                if (!ShoreGeometry(finish, vertices, indices)) continue;
                for (int t = 0; t + 2 < indices.Count; t += 3)
                    Rasterize(vertices[indices[t]], vertices[indices[t + 1]], vertices[indices[t + 2]]);
            }
            ShallowTexels = DryTexels = 0;
            foreach (float h in heights)
            {
                if (h > SeabedDepth + .07f) DryTexels++;
                else if (h > SeabedDepth - 1.2f) ShallowTexels++;
            }
            shoreHeights = new Texture2D(n, n, TextureFormat.RFloat, false, true)
            {
                name = "Marina shore heights",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            shoreHeights.SetPixelData(heights, 0);
            shoreHeights.Apply(false, true);
            ShoreBakeMilliseconds = (float)clock.Elapsed.TotalMilliseconds;

            // Keeps the highest surface at each grid point (sand under a rock gives the rock top).
            void Rasterize(Vector3 a, Vector3 b, Vector3 c)
            {
                float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(den) < 1e-6f) return;
                int x0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - min.x) / cell - .5f));
                int x1 = Mathf.Min(n - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - min.x) / cell - .5f));
                int z0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - min.y) / cell - .5f));
                int z1 = Mathf.Min(n - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - min.y) / cell - .5f));
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = min.x + (x + .5f) * cell, pz = min.y + (z + .5f) * cell;
                    float u = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / den;
                    float v = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / den;
                    float w = 1 - u - v;
                    if (u < -1e-4f || v < -1e-4f || w < -1e-4f) continue;
                    float y = u * a.y + v * b.y + w * c.y - SeabedReference;
                    int k = z * n + x;
                    if (y > heights[k]) heights[k] = y;
                }
            }
        }

        // The sculpted Blender shore is uploaded to the GPU only, so read its file again here.
        bool ShoreGeometry(MarinaFinish finish, List<Vector3> vertices, List<int> indices)
        {
            var data = UseBlenderArt ? Resources.Load<TextAsset>("MayhemMarina/ShoreRelief" + finish) : null;
            if (data)
            {
                using var zip = new GZipStream(new MemoryStream(data.bytes), CompressionMode.Decompress);
                using var reader = new BinaryReader(zip);
                int count = reader.ReadInt32(), indexCount = reader.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    vertices.Add(new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
                    reader.ReadBytes(20);
                }
                for (int i = 0; i < indexCount; i++) indices.Add((int)reader.ReadUInt32());
                return true;
            }
            var renderer = mesh.RendererFor(finish);
            var shape = renderer ? renderer.GetComponent<MeshFilter>().sharedMesh : null;
            if (!shape || !shape.isReadable) return false;
            shape.GetVertices(vertices);
            shape.GetTriangles(indices, 0);
            return true;
        }

        // Called once the ocean exists: hand it the height map and switch on the lapping edge.
        void ApplyShallows()
        {
            if (!shoreHeights || oceanProperties == null || !ocean || !ocean.sharedMaterial ||
                !ocean.sharedMaterial.HasProperty("_ShoreLap")) return;
            oceanProperties.SetTexture("_TerrainHeight", shoreHeights);
            oceanProperties.SetFloat("_HasTerrain", 1);
            oceanProperties.SetFloat("_ShoreLap", ShoreLap);
            var sand = mesh.RendererFor(MarinaFinish.Sand);
            if (sand && sand.sharedMaterial && sand.sharedMaterial.HasProperty("_ShoreLap"))
                sand.sharedMaterial.SetFloat("_ShoreLap", ShoreLap);
        }

        void PlaceShallows()
        {
            if (!shoreHeights || oceanProperties == null || oceanProperties.GetFloat("_ShoreLap") <= 0) return;
            var center = transform.TransformPoint(new Vector3(ShoreMapCenter.x, 0, ShoreMapCenter.y));
            oceanProperties.SetVector("_TerrainBounds", new Vector4(center.x, center.z, ShoreMapExtent, ShoreMapExtent));
        }
    }
}
