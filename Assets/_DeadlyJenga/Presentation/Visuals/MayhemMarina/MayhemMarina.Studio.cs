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
                var p = Position(anchor.p);
                if (approvedShop != null && (pose == MannequinPose.Hanging ||
                    (pose == MannequinPose.Display && p.x < 9)))
                    continue;
                int slot=pose==MannequinPose.Head?head++:pose==MannequinPose.Hanging?hanging++:standing++;
                var look=pose==MannequinPose.Head?hatLooks[slot%hatLooks.Length]:rackLooks[slot%rackLooks.Length];
                float offset=pose==MannequinPose.Head?.22f:1.6f;
                // Build a full-size figure under a holder, then shrink the holder to the props' scale.
                // Hanging ones shrink about their hook, the rest about their own base.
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
            LoadApprovedShopLayout();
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
                if (finish.name.StartsWith("SS ", StringComparison.Ordinal)) TuneShopFinish(material);
                extraMaterials.Add(material);
                studioMaterials[finish.name] = material;
                if (finish.name == "LB Wood") mesh.StudioBark = material;
                if (finish.name == "LB DarkWood") mesh.StudioBarkRings = material;
                if (i >= recipe.meshCount)
                {
                    if (finish.name == "LB Leaf") mesh.StudioLeaf = Breezy(material);
                    if (finish.name == "LB LeafLight")
                    {
                        mesh.StudioLeafLight = Breezy(material);
                        // A third, sun-yellowed frond tone so the palm crowns differ in colour (Q59).
                        mesh.StudioLeafSun = new Material(mesh.StudioLeafLight) { name = "LB LeafSun" };
                        mesh.StudioLeafSun.SetColor("_BaseColor", mesh.StudioLeafLight.GetColor("_BaseColor") * SunLeafTint);
                        extraMaterials.Add(mesh.StudioLeafSun);
                    }
                    continue;
                }
                bool roof = finish.name is "SB Sailcloth cream" or "SB Sailcloth teal";
                var meshPart = ReadStudioBatch(reader, finish.name, dropPottedPalms: true,
                    replaceShopCentre: approvedShop != null && finish.name.StartsWith("SS "), keepReadable: roof);
                if (roof)
                {
                    mesh.SolidSurface(meshPart);
                    meshPart.UploadMeshData(true);
                }
                extraMeshes.Add(meshPart);
                if (meshPart.GetIndexCount(0) == 0) continue;
                var go = new GameObject(finish.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                if (finish.name.StartsWith("SB Surfboard")) go.transform.localPosition = BeachGearShift;
                go.GetComponent<MeshFilter>().sharedMesh = meshPart;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                if (finish.alpha < .99f) renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            studio = recipe;
            DressStudio(root,recipe.displays);
            foreach (var lamp in studio.lights)
            {
                bool outdoor = lamp.name.StartsWith("Ship lantern", StringComparison.Ordinal);
                bool display = lamp.name.StartsWith("Display spot", StringComparison.Ordinal);
                bool chandelier = lamp.name.StartsWith("Chandelier light", StringComparison.Ordinal);
                float gain = outdoor ? .26f : display ? .32f : chandelier ? .24f : .055f;
                Color color = Tint(lamp.color);
                if (lamp.name == "Shop fill") color = new Color(.52f, .82f, 1f);
                else if (!outdoor) color = Color.Lerp(color, new Color(1f, .82f, .64f), .75f);
                var light = Accent(lamp.name, Position(lamp.p), color, Mathf.Sqrt(lamp.watts) * gain,
                    outdoor ? 2.7f : display ? 5.6f : 5.4f);
                if (display || chandelier)
                {
                    light.type = LightType.Spot;
                    light.transform.localRotation = Quaternion.LookRotation(chandelier ? Vector3.down : Position(lamp.aim), Vector3.forward);
                    light.spotAngle = chandelier ? 105 : 58;
                    light.innerSpotAngle = chandelier ? 58 : 29;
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
                probe.intensity = 1.12f;
            }
            return true;
        }

        public static readonly Color SunLeafTint = new(1.18f, 1.06f, .58f, 1);

        static void TuneShopFinish(Material material)
        {
            // Separate pale counters from the wall and floor without losing the grain.
            Color dye = material.name switch
            {
                "SS Wallpaper stripes" => new Color(.61f, .89f, .93f),
                "SS Floor planks" => new Color(.90f, .72f, .61f),
                "SS Dark wood" => new Color(.81f, .60f, .58f),
                "SS Teal" or "SS Mint clapboard" or "SS Teal enamel" => new Color(.49f, .98f, 1f),
                "SS Lilac" or "SS Grape" => new Color(.94f, .68f, 1f),
                "SS Coral" or "SS Deep coral" => new Color(1f, .57f, .65f),
                _ => Color.white
            };
            material.SetColor("_BaseColor", material.GetColor("_BaseColor") * dye);
            float furnitureLimit = material.name switch
            {
                "SS Carrara marble" => .66f,
                "SS Honey wood" => .58f,
                "SS Dark wood" => .54f,
                "SS Teal enamel" => .62f,
                "SS Gloss white" => .64f,
                _ => .72f
            };
            material.SetFloat("_Smoothness", Mathf.Min(material.GetFloat("_Smoothness"), furnitureLimit));
            if (material.HasProperty("_ClearCoatMask"))
            {
                material.SetFloat("_ClearCoatMask", Mathf.Min(material.GetFloat("_ClearCoatMask"), .42f));
                material.SetFloat("_ClearCoatSmoothness", Mathf.Min(material.GetFloat("_ClearCoatSmoothness"), .70f));
                if (material.name is "SS Honey wood" or "SS Dark wood" or "SS Carrara marble" &&
                    material.HasProperty("_BumpScale"))
                    material.SetFloat("_BumpScale", material.name == "SS Carrara marble" ? .18f : .32f);
            }

            float emissionCap = material.name switch
            {
                "SS Bulb" => 1.15f,
                "SS Warm LED" => .85f,
                "SS Mint glow" => 1.5f,
                _ => 0
            };
            if (emissionCap <= 0) return;
            var emission = material.GetColor("_EmissionColor");
            if (emission.maxColorComponent > emissionCap)
                material.SetColor("_EmissionColor", emission * (emissionCap / emission.maxColorComponent));
        }

        static Mesh ReadStudioBatch(BinaryReader reader, string name, Action<byte[]> reshape = null, bool dropPottedPalms = false,
            Func<Vector3, Vector3> move = null, bool replaceShopCentre = false, bool keepReadable = false)
        {
            int vertices = reader.ReadInt32(), indices = reader.ReadInt32();
            var mesh = new Mesh { name = name };
            mesh.SetVertexBufferParams(vertices, new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            var vertexBytes = reader.ReadBytes(checked(vertices * 32));
            reshape?.Invoke(vertexBytes);
            if (move != null) MoveVertices(vertexBytes, vertices, move);
            mesh.SetVertexBufferData(vertexBytes, 0, 0, vertexBytes.Length);
            var indexBytes = reader.ReadBytes(checked(indices * 4));
            if (dropPottedPalms && IsPottedPalmBatch(name))
                indexBytes = DropPottedPalms(name, vertexBytes, indexBytes, ref indices);
            if (replaceShopCentre)
                indexBytes = DropSupersededShopDisplays(name, vertexBytes, indexBytes, ref indices);
            mesh.SetIndexBufferParams(indices, IndexFormat.UInt32);
            mesh.SetIndexBufferData(indexBytes, 0, 0, indexBytes.Length);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices));
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(!keepReadable);
            return mesh;
        }

        // Q47: the four potted palms in the shop's corners are baked into shared studio batches.
        // Each connected piece of a pot, trunk or crown is found and its triangles are left out.
        static readonly Vector2[] PottedPalmSpots = { new(8.45f, -1.3f), new(8.45f, 9.5f), new(16.25f, -1.3f), new(16.25f, 9.5f) };

        static bool IsPottedPalmBatch(string name) =>
            name is "SS Coral" or "SS Ivory trim" or "SS Dark wood" or "SS Palm leaf";

        static bool IsPottedPalmPart(string name, Vector3 min, Vector3 max)
        {
            foreach (var spot in PottedPalmSpots)
            {
                bool Inside(float half, float low, float high) =>
                    min.x >= spot.x - half && max.x <= spot.x + half && min.z >= spot.y - half && max.z <= spot.y + half
                    && min.y >= low && max.y <= high;
                // Pots and their rims are big pieces; small shop goods near the corners stay.
                if (name is "SS Coral" or "SS Ivory trim")
                {
                    if (Inside(.31f, 1.84f, 2.5f) && Mathf.Max(max.x - min.x, max.z - min.z) >= .3f) return true;
                }
                else if (name == "SS Dark wood")
                {
                    if (Inside(.07f, 2.44f, 3.38f)) return true;
                }
                else if (Inside(.7f, 3.1f, 3.46f)) return true;
            }
            return false;
        }

        static byte[] DropPottedPalms(string name, byte[] vertexBytes, byte[] indexBytes, ref int indices)
        {
            int vertexCount = vertexBytes.Length / 32;
            var index = new int[indices];
            for (int i = 0; i < indices; i++) index[i] = (int)BitConverter.ToUInt32(indexBytes, i * 4);

            // Group vertices that share triangles into pieces.
            var parent = new int[vertexCount];
            for (int i = 0; i < vertexCount; i++) parent[i] = i;
            int Root(int v) { while (parent[v] != v) v = parent[v] = parent[parent[v]]; return v; }
            for (int t = 0; t + 2 < indices; t += 3)
            {
                int a = Root(index[t]);
                parent[Root(index[t + 1])] = a;
                parent[Root(index[t + 2])] = a;
            }

            var min = new Vector3[vertexCount];
            var max = new Vector3[vertexCount];
            for (int i = 0; i < vertexCount; i++) { min[i] = Vector3.positiveInfinity; max[i] = Vector3.negativeInfinity; }
            for (int i = 0; i < vertexCount; i++)
            {
                var p = new Vector3(BitConverter.ToSingle(vertexBytes, i * 32), BitConverter.ToSingle(vertexBytes, i * 32 + 4),
                    BitConverter.ToSingle(vertexBytes, i * 32 + 8));
                int r = Root(i);
                min[r] = Vector3.Min(min[r], p);
                max[r] = Vector3.Max(max[r], p);
            }

            var kept = new MemoryStream(indexBytes.Length);
            for (int t = 0; t + 2 < indices; t += 3)
            {
                int r = Root(index[t]);
                if (IsPottedPalmPart(name, min[r], max[r])) continue;
                kept.Write(indexBytes, t * 4, 12);
            }
            var result = kept.ToArray();
            indices = result.Length / 4;
            return result;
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
                {
                    if (approvedShop == null) mesh.SolidDisk(center - Vector3.up * size.y * .5f, size.x * .5f, size.y);
                }
                else
                    mesh.SolidBox(shape.name.StartsWith("Surfboard") ? center + BeachGearShift : center, size);
            }
            // These fixed shelf cases and the cupola are baked into render batches, not the box recipe.
            var shelfSize = new Vector3(.225f, 1.15f, 1.5f);
            mesh.SolidBox(new Vector3(16.4775f, 2.45f, .0975f), shelfSize);
            mesh.SolidBox(new Vector3(16.4775f, 2.45f, 8.094f), shelfSize);
            mesh.SolidBox(new Vector3(13.35f, 8.54f, 4.1f), new Vector3(1.3f, 1.22f, 1.3f));
            HeroVault(floor, 90, false);
            GiftShopDressing(floor);
            GiftShopProps();
            AddApprovedShopAssets();
        }
    }
}
