using System;
using DeadlyJenga.Core;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina
    {
        const string StudioPath = "MayhemMarina/Studio/";
        [Serializable] sealed class StudioLayout
        {
            public Finish[] materials;
            public int meshCount;
            public float propScale;   // interior props were baked at this scale (0 = full size)
            public Shape[] boxes;
            public Practical[] lights;
            public DisplayAnchor[] displays;
        }
        [Serializable] sealed class Finish
        {
            public string name, texture, normal, mask;
            public float[] color, glow;
            public float alpha, rough, metal, strength, coat, coatRough;
        }
        [Serializable] sealed class Shape { public string name; public float[] p, size; }
        [Serializable] sealed class Practical { public string name; public float[] p, color, aim; public float watts; }

        [Serializable] sealed class DisplayAnchor { public float[] p; public string pose; }
        [Serializable] sealed class DisplayCatalog { public AvatarAppearance[] hair, headgear, eyewear, outfits; }

        void PrepareDisplayLooks()
        {
            if (displaysReady) return;
            var catalog=JsonUtility.FromJson<DisplayCatalog>(Resources.Load<TextAsset>("WardrobeCatalog").text);
            int[] hair=ShuffledIndices(catalog.hair.Length), hats=ShuffledIndices(catalog.headgear.Length),
                eyes=ShuffledIndices(catalog.eyewear.Length), outfits=ShuffledIndices(catalog.outfits.Length);
            for (int i=0;i<rackLooks.Length;i++)
            {
                rackLooks[i]=catalog.outfits[outfits[i%outfits.Length]];
                rackLooks[i].hair=catalog.hair[hair[i%hair.Length]].hair;
                if (i%2==0) rackLooks[i].eyewear=catalog.eyewear[eyes[i%eyes.Length]].eyewear;
                rackLooks[i].hairShade=(AvatarHairShade)(1+i%3);
                hatLooks[i]=catalog.headgear[hats[i%hats.Length]];
                hatLooks[i].hairShade=(AvatarHairShade)(1+i%3);
            }
            displaysReady=true;
        }

        void DressStudio(Transform root, DisplayAnchor[] anchors)
        {
            PrepareDisplayLooks();
            int hanging=0, head=0, standing=0;
            foreach(var anchor in anchors)
            {
                var pose=(MannequinPose)Enum.Parse(typeof(MannequinPose),anchor.pose);
                int slot=pose==MannequinPose.Head?head++:pose==MannequinPose.Hanging?hanging++:standing++;
                var look=pose==MannequinPose.Head?hatLooks[slot%hatLooks.Length]:rackLooks[slot%rackLooks.Length];
                float offset=pose==MannequinPose.Head?.22f:1.6f;
                // Build a full-size figure under a holder, then shrink the holder to the props' scale.
                // Hanging ones shrink about their hook, the rest about their own base.
                var p=Position(anchor.p);
                var pivot=pose==MannequinPose.Hanging?p:p-Vector3.up*offset*PropScale;
                var holder=new GameObject("Display holder").transform;
                holder.SetParent(root,false);
                holder.localPosition=pivot;
                var feet=root.TransformPoint(pivot+(p-Vector3.up*offset*PropScale-pivot)/PropScale);
                var rotation=root.rotation*Quaternion.Euler(0,pose==MannequinPose.Display?-90:0,0);
                Mannequins.Create(holder,feet,rotation,look,rackColors[slot%rackColors.Length],pose);
                holder.localScale=Vector3.one*PropScale;
            }
        }

        StudioLayout studio;
        float PropScale => studio!=null&&studio.propScale>0?studio.propScale:1;


        static Vector3 Position(float[] p) => new Vector3(p[0], p[1], p[2]);
        static Color Tint(float[] p) => new Color(p[0], p[1], p[2]).gamma;

        bool LoadStudio()
        {
            if (!UseBlenderArt) return false;
            var layout = Resources.Load<TextAsset>(StudioPath + "StudioLayout");
            var data = Resources.Load<TextAsset>(StudioPath + "StudioMesh");
            if (!layout || !data) return false;
            var recipe = JsonUtility.FromJson<StudioLayout>(layout.text);
            var root = new GameObject("Seaside Souvenirs (studio)").transform;
            root.SetParent(visual, false);
            var glossy = Resources.Load<Material>(StudioPath + "Studio clear coat");
            var texturedGloss = Resources.Load<Material>(StudioPath + "Studio textured clear coat");
            using var input = new GZipStream(new MemoryStream(data.bytes), CompressionMode.Decompress);
            using var reader = new BinaryReader(input);
            for (int i = 0; i < recipe.materials.Length; i++)
            {
                var finish = recipe.materials[i];
                // Q65: the SUNRISE shell letters and their sea-glass plaques glow, so the sign reads across the lobby.
                if (finish.name == "SB Shell cream") { finish.glow = new[] { 1f, .94f, .80f }; finish.strength = ShellSignStrength; }
                if (finish.name == "SB Sea glass teal") { finish.glow = new[] { .25f, .85f, .85f }; finish.strength = SeaGlassSignStrength; }
                var material = StudioMaterial(finish, string.IsNullOrEmpty(finish.normal) ? glossy : texturedGloss);
                extraMaterials.Add(material);
                studioMaterials[finish.name] = material;
                if (finish.name == "LB Wood") mesh.StudioBark = material;
                if (finish.name == "LB DarkWood") mesh.StudioBarkRings = material;
                if (i >= recipe.meshCount)
                {
                    if (finish.name == "LB Leaf") mesh.StudioLeaf = Breezy(material);
                    if (finish.name == "LB LeafLight") mesh.StudioLeafLight = Breezy(material);
                    continue;
                }
                var meshPart = ReadStudioBatch(reader, finish.name);
                extraMeshes.Add(meshPart);
                var go = new GameObject(finish.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                go.GetComponent<MeshFilter>().sharedMesh = meshPart;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                if (finish.alpha < .99f) renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            studio = recipe;
            DressStudio(root,recipe.displays);
            foreach (var lamp in studio.lights)
            {
                var light = Accent(lamp.name, Position(lamp.p), Tint(lamp.color), Mathf.Sqrt(lamp.watts) * .20f,
                    lamp.name.StartsWith("Ship lantern") ? 2.5f : 5f);
                if (lamp.name.StartsWith("Display spot"))
                {
                    light.type = LightType.Spot;
                    light.transform.localRotation = Quaternion.LookRotation(Position(lamp.aim), Vector3.forward);
                    light.spotAngle = 90;
                    light.innerSpotAngle = 45;
                }
            }
            var panorama = Resources.Load<Cubemap>(StudioPath + "StudioReflection");
            if (panorama)
            {
                var anchor = new GameObject("Shop interior reflection").transform;
                anchor.SetParent(root, false);
                anchor.localPosition = new Vector3(11.1f, 3.51f, 4.1f);
                var probe = anchor.gameObject.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Custom;
                probe.customBakedTexture = panorama;
                probe.boxProjection = true;
                probe.center = new Vector3(1.25f, .45f, 0);
                probe.size = new Vector3(9, 4.2f, 12);
                probe.blendDistance = .45f;
                probe.importance = 2;
            }
            return true;
        }

        static Mesh ReadStudioBatch(BinaryReader reader, string name)
        {
            int vertices = reader.ReadInt32(), indices = reader.ReadInt32();
            var mesh = new Mesh { name = name };
            mesh.SetVertexBufferParams(vertices, new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            var vertexBytes = reader.ReadBytes(checked(vertices * 32));
            mesh.SetVertexBufferData(vertexBytes, 0, 0, vertexBytes.Length);
            var indexBytes = reader.ReadBytes(checked(indices * 4));
            mesh.SetIndexBufferParams(indices, IndexFormat.UInt32);
            mesh.SetIndexBufferData(indexBytes, 0, 0, indexBytes.Length);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices));
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            return mesh;
        }

        static Material StudioMaterial(Finish finish, Material coatTemplate)
        {
            // The two templates retain the plain and mapped coat variants in player builds.
            var material = finish.coat > 0 && coatTemplate ? new Material(coatTemplate)
                : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.name = finish.name;
            if (finish.coat > 0 && coatTemplate)
            {
                material.SetFloat("_ClearCoatMask", finish.coat);
                material.SetFloat("_ClearCoatSmoothness", 1 - finish.coatRough);
            }
            var tint = Tint(finish.color);
            if (!string.IsNullOrEmpty(finish.texture))
            {
                material.SetTexture("_BaseMap", Resources.Load<Texture2D>(StudioPath + finish.texture));
                tint = Color.white;
            }
            if (!string.IsNullOrEmpty(finish.normal))
            {
                material.SetTexture("_BumpMap", Resources.Load<Texture2D>(StudioPath + finish.normal));
                material.EnableKeyword("_NORMALMAP");
            }
            if (!string.IsNullOrEmpty(finish.mask))
            {
                material.SetTexture("_MetallicGlossMap", Resources.Load<Texture2D>(StudioPath + finish.mask));
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            tint.a = finish.alpha;
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Metallic", finish.metal);
            material.SetFloat("_Smoothness", string.IsNullOrEmpty(finish.mask) ? 1 - finish.rough : 1);
            if (finish.strength > 0 && Position(finish.glow).sqrMagnitude > 0)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Tint(finish.glow) * finish.strength);
            }
            if (finish.alpha < .99f)
            {
                material.SetFloat("_Surface", 1);
                material.SetFloat("_ZWrite", 0);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            return material;
        }

        void StudioShop(Vector3 floor)
        {
            foreach (var shape in studio.boxes)
            {
                var center = Position(shape.p);
                var size = Position(shape.size);
                if (shape.name.StartsWith("Centrepiece tier"))
                    mesh.SolidDisk(center - Vector3.up * size.y * .5f, size.x * .5f, size.y);
                else
                    mesh.SolidBox(center, size);
            }
            HeroVault(floor, 90, false);
            GiftShopDressing(floor);
        }
    }
}
