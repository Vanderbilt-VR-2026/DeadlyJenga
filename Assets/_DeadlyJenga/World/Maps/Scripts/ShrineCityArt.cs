using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CastlePrototype
{
    // Shrine City art: the authored Blender building meshes, baked per physics body (export_unity_art.py).
    // Each mesh is in its body's own frame, so the art moves and breaks with the body. Art only: no colliders, no mass.
    // Data: Resources/ShrineCityArt.bytes (gzip). Colours are baked into the vertices; alpha below 1 glows.
    public static class ShrineCityArt
    {
        const uint Magic = 0x31414353; // "SCA1"
        public const string ChildName = "Shrine art";
        static Mesh[] meshes;
        static Material finish;
        static bool loaded;

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            var asset = Resources.Load<TextAsset>("ShrineCityArt");
            if (!asset) { Debug.LogWarning("Shrine City art is missing (Resources/ShrineCityArt.bytes); bodies stay gray boxes."); return; }
            using var stream = new MemoryStream(asset.bytes);
            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            using var reader = new BinaryReader(gzip);
            if (reader.ReadUInt32() != Magic) throw new InvalidDataException("ShrineCityArt.bytes has the wrong format.");
            int count = reader.ReadInt32();
            meshes = new Mesh[count];
            for (int i = 0; i < count; i++)
            {
                int vertices = reader.ReadInt32(), indices = reader.ReadInt32();
                if (vertices == 0) continue;
                var points = new Vector3[vertices];
                var normals = new Vector3[vertices];
                var colors = new Color32[vertices];
                for (int v = 0; v < vertices; v++)
                    points[v] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                for (int v = 0; v < vertices; v++)
                    normals[v] = new Vector3(reader.ReadSByte(), reader.ReadSByte(), reader.ReadSByte()) / 127f;
                for (int v = 0; v < vertices; v++)
                    colors[v] = new Color32(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                var triangles = new int[indices];
                bool wide = vertices > 65535;
                for (int t = 0; t < indices; t++) triangles[t] = wide ? reader.ReadInt32() : reader.ReadUInt16();
                var mesh = new Mesh { name = "Shrine art " + i, indexFormat = wide ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.vertices = points;
                mesh.normals = normals;
                mesh.colors32 = colors;
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                meshes[i] = mesh;
            }
        }

        // True when body 'index' has authored art. Bodies without art keep their gray boxes.
        public static bool Has(int index)
        {
            Load();
            return meshes != null && index >= 0 && index < meshes.Length && meshes[index];
        }

        public static int BodyCount { get { Load(); return meshes?.Length ?? 0; } }

        // Hides the gray-box look and adds the baked art under the block's Visual root.
        public static void Dress(int index, CastleBlock block)
        {
            if (!block || !block.visualRoot || !Has(index)) return;
            foreach (var renderer in block.visualRoot.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            if (!finish && block.sectionMaterial)
            {
                // The block's own lacquer, white so the baked vertex colours show as authored.
                finish = new Material(block.sectionMaterial) { name = "Shrine City art", enableInstancing = true };
                finish.SetColor("_BaseColor", Color.white);
                finish.SetFloat("_Gloss", .7f); finish.SetFloat("_Spec", .35f); finish.SetFloat("_Rim", .45f);
                finish.SetFloat("_AlphaEmission", 4); finish.SetFloat("_Cull", 0);
            }
            var art = new GameObject(ChildName).transform;
            art.gameObject.layer = block.visualRoot.gameObject.layer;
            art.SetParent(block.visualRoot, false);
            var size = block.visualRoot.lossyScale;
            art.localScale = new Vector3(1 / size.x, 1 / size.y, 1 / size.z);
            art.localRotation = Quaternion.identity;
            art.gameObject.AddComponent<MeshFilter>().sharedMesh = meshes[index];
            var look = art.gameObject.AddComponent<MeshRenderer>();
            look.sharedMaterial = finish ? finish : block.sectionMaterial;
            // Small pieces (rails, lanterns, planks) cast no shadow: 763 shadow casters cost more than they add.
            look.shadowCastingMode = meshes[index].bounds.size.magnitude < 6 ? ShadowCastingMode.Off : ShadowCastingMode.On;
            look.lightProbeUsage = LightProbeUsage.Off;
            look.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
