using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;
using F = DeadlyJenga.CandyArt.Marina.MarinaFinish;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina
    {
        const string ApprovedShopResource = StudioPath + "ApprovedGiftShop";
        [Serializable] sealed class ApprovedShopAsset
        {
            public string name;
            public float[] p, dimensions;
            public float yaw, scale;
        }

        [Serializable] sealed class ApprovedShopBatch
        {
            public string asset;
            public bool glass;
        }

        [Serializable] sealed class ApprovedShopLayout
        {
            public ApprovedShopAsset[] assets;
            public ApprovedShopBatch[] batches;
        }

        TextAsset approvedShopGeometry;
        ApprovedShopLayout approvedShop;

        void LoadApprovedShopLayout()
        {
            var text = Resources.Load<TextAsset>(ApprovedShopResource + "Layout");
            if (!text) return;
            approvedShopGeometry = Resources.Load<TextAsset>(ApprovedShopResource);
            if (!approvedShopGeometry) return;
            approvedShop = JsonUtility.FromJson<ApprovedShopLayout>(text.text);
        }

        Material ApprovedShopMaterial(bool glass)
        {
            var template = Resources.Load<Material>(StudioPath + "Studio textured clear coat");
            var finish = new Finish
            {
                name = glass ? "Approved shop glass" : "Approved shop display finishes",
                texture = "ApprovedGiftShopColors", normal = "ApprovedGiftShopNormal", mask = "ApprovedGiftShopMetal",
                color = new[] { 1f, 1f, 1f }, alpha = glass ? .8f : 1f,
                coat = glass ? .18f : 0f, coatRough = .42f
            };
            var material = StudioMaterial(finish, template);
            material.SetFloat("_BumpScale", .16f);
            material.SetFloat("_Smoothness", glass ? .68f : .78f);
            extraMaterials.Add(material);
            return material;
        }

        void AddApprovedShopAssets()
        {
            if (approvedShop == null) return;
            var root = new GameObject("Approved gift shop displays").transform;
            root.SetParent(dressing, false);
            var mounts = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (var item in approvedShop.assets)
            {
                var mount = new GameObject(item.name).transform;
                mount.SetParent(root, false);
                var position = Position(item.p);
                var rotation = Quaternion.Euler(0, item.yaw, 0);
                mount.SetLocalPositionAndRotation(position, rotation);
                mount.localScale = Vector3.one * item.scale;
                mounts.Add(item.name, mount);
                var size = Position(item.dimensions);
                if (position.y > CinemaFloor + 1)
                {
                    // A fitted wood shelf supports the wall sculptures above player head height.
                    mesh.Box(position - Vector3.up * .048f, new Vector3(size.x + .07f, .09f, size.z + .08f),
                        F.DarkWood, .03f, true, rotation);
                    continue;
                }
                if (item.name == "Salt Bar Merchandise Table")
                {
                    // The tasting stands and the display goods sit above the true tabletop.
                    mesh.SolidDisk(position, .26f, .12f);
                    mesh.SolidDisk(position + Vector3.up * .12f, .17f, .40f);
                    mesh.SolidDisk(position + Vector3.up * .52f, size.x * .5f, .053f);
                    continue;
                }
                // Only the display's stance is solid. Open legs, candy stems and glass need no mesh colliders.
                float height = Mathf.Min(size.y, 1.75f);
                float width = item.name == "Round 360 Candy Display" ? .95f : .88f;
                mesh.SolidBox(position + Vector3.up * height * .5f,
                    new Vector3(size.x * width, height, size.z * width), rotation);
            }

            var opaque = ApprovedShopMaterial(false);
            var glass = ApprovedShopMaterial(true);
            var furniture = new Material(opaque) { name = "Seaside Souvenirs satin furniture finish" };
            furniture.SetFloat("_BumpScale", .22f);
            furniture.SetFloat("_Smoothness", .62f);
            extraMaterials.Add(furniture);
            var displayGlass = new Material(glass) { name = "Seaside Souvenirs display glass finish" };
            displayGlass.SetFloat("_Smoothness", .80f);
            extraMaterials.Add(displayGlass);
            using var input = new GZipStream(new MemoryStream(approvedShopGeometry.bytes), CompressionMode.Decompress);
            using var reader = new BinaryReader(input);
            foreach (var batch in approvedShop.batches)
            {
                var part = ReadStudioBatch(reader, batch.asset);
                extraMeshes.Add(part);
                var visualPart = new GameObject(batch.glass ? "Display glass" : "Display geometry", typeof(MeshFilter), typeof(MeshRenderer));
                visualPart.transform.SetParent(mounts[batch.asset], false);
                visualPart.GetComponent<MeshFilter>().sharedMesh = part;
                var renderer = visualPart.GetComponent<MeshRenderer>();
                bool sculpture = batch.asset.StartsWith("XL ", StringComparison.Ordinal);
                renderer.sharedMaterial = batch.glass ? (sculpture ? glass : displayGlass) : (sculpture ? opaque : furniture);
                if (batch.glass) renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // The new round display takes the original demo pedestal's exact bay. Keep the rug and room only.
        static byte[] DropSupersededShopDisplays(string finish, byte[] vertices, byte[] triangles, ref int indices)
        {
            bool windowFinish = finish is "SS Coral" or "SS Cream" or "SS Gloss white" or "SS Gold leaf" or
                "SS Grape" or "SS Ivory trim" or "SS Lemon" or "SS Lilac" or "SS Mint clapboard" or
                "SS Palm leaf" or "SS Teal" or "SS Ink";
            bool rackFinish = finish is "SS Brass" or "SS Gloss white";
            int used = 0;
            for (int i = 0; i < indices * 4; i += 12)
            {
                bool Superseded(int offset)
                {
                    int start = BitConverter.ToInt32(triangles, offset) * 32;
                    float x = BitConverter.ToSingle(vertices, start);
                    float y = BitConverter.ToSingle(vertices, start + 4);
                    float z = BitConverter.ToSingle(vertices, start + 8);
                    if (x is > 11.43f and < 12.87f && y is > 1.897f and < 3.04f && z is > 3.38f and < 4.82f)
                        return true;
                    // Clear the two old window display props where the approved sculptures now stand.
                    if (windowFinish && x is > 8.07f and < 9.08f && y is > 2.05f and < 3.34f &&
                        (z is > -.86f and < 1.86f || z is > 6.27f and < 9.52f))
                        return true;
                    return rackFinish && x is > 9.78f and < 11.43f && y is > 2.61f and < 2.92f &&
                        z is > -1.59f and < -1.43f;
                }
                if (Superseded(i) && Superseded(i + 4) && Superseded(i + 8)) continue;
                if (used != i) Buffer.BlockCopy(triangles, i, triangles, used, 12);
                used += 12;
            }
            indices = used / 4;
            Array.Resize(ref triangles, used);
            return triangles;
        }
    }
}
