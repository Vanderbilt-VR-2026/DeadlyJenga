using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using F = DeadlyJenga.CandyArt.Marina.MarinaFinish;

namespace DeadlyJenga.CandyArt.Marina
{
    // Q110: extra candy-plastic props for the studio gift shop (souvenir table, spinners, surfboards, lifebuoy,
    // beach toys, plush stand, candy cart, plants, lamps, rug). They were modelled in Blender and baked, already
    // placed, into one mesh with one palette material, so the whole set is a single draw call.
    // Lamp shades glow from the palette's glow map; there are no real-time lights.
    public sealed partial class MayhemMarina
    {
        [Serializable] sealed class GiftShopPropsLayout { public PropSolid[] solids; public PropGlass[] glass; public int totalTriangles; }
        [Serializable] sealed class PropSolid { public string prop; public float[] p, size; public float yaw; }
        [Serializable] sealed class PropGlass { public string shape; public float[] p; public float r, h; }

        public const float GiftShopPropGlow = 2.2f;

        void GiftShopProps()
        {
            var data = Resources.Load<TextAsset>(StudioPath + "GiftShopProps");
            var layoutText = Resources.Load<TextAsset>(StudioPath + "GiftShopPropsLayout");
            if (!data || !layoutText) return;
            var layout = JsonUtility.FromJson<GiftShopPropsLayout>(layoutText.text);

            Mesh props;
            using (var input = new GZipStream(new MemoryStream(data.bytes), CompressionMode.Decompress))
            using (var reader = new BinaryReader(input))
                props = ReadStudioBatch(reader, "Gift shop props");
            extraMeshes.Add(props);

            var material = new Material(Resources.Load<Material>(StudioPath + "Studio clear coat")) { name = "Gift shop props" };
            material.SetTexture("_BaseMap", Resources.Load<Texture2D>(StudioPath + "GiftShopPropPalette"));
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Metallic", 0);
            // The palette keeps the original authored colors. A broader satin reflection
            // separates the furniture from the high-gloss and glass confections.
            material.SetFloat("_Smoothness", .58f);
            material.SetFloat("_ClearCoatMask", .32f);
            material.SetFloat("_ClearCoatSmoothness", .69f);
            material.SetTexture("_EmissionMap", Resources.Load<Texture2D>(StudioPath + "GiftShopPropGlow"));
            material.SetColor("_EmissionColor", Color.white * GiftShopPropGlow);
            material.EnableKeyword("_EMISSION");
            extraMaterials.Add(material);

            var go = new GameObject("Gift shop props", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(dressing, false);
            go.GetComponent<MeshFilter>().sharedMesh = props;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;

            // Big props block the player through the lobby's walkable mesh, like the shop's other furniture.
            foreach (var solid in layout.solids)
                mesh.SolidBox(Position(solid.p), Position(solid.size), Quaternion.Euler(0, solid.yaw, 0));
            // Candy jar glass goes in the shared Marina glass batch.
            foreach (var glass in layout.glass)
                mesh.Disk(Position(glass.p), glass.r, glass.h, F.Glass, false, 16);
        }
    }
}
