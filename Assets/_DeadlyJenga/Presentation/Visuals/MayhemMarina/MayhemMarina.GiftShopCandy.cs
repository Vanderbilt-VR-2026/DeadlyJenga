using System.Collections.Generic;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina
    {
        static readonly Color raspberryCandy = new(.67f, .027f, .068f);
        static readonly Color orangeCandy = new(.97f, .27f, .035f);
        static readonly Color creamCandy = new(.96f, .81f, .60f);
        static readonly float[] servingSurface = { 2.630f, 2.820f, 2.820f, 2.631f, 2.632f, 2.632f,
            2.465f, 2.465f, 2.465f, 2.633f, 2.642f, 2.618f };
        static readonly float[] candyBase = { .071f, .070f, .049f, .040f, .040f, .043f };
        readonly Dictionary<int, Transform> shopCandy = new();
        ILobbyCandyRuntime candyShop;
        readonly List<CandyInHand> eatingCandy = new();
        readonly Dictionary<(Color color, float smoothness), Material> candyFinishes = new();

        sealed class CandyInHand
        {
            public IModeActor actor;
            public Transform visual;
            public LobbyCandyTake take;
            public float started;
            public bool bitten;
        }

        void BuildGiftShopCandy()
        {
            if (controls is not ILobbyCandyRuntime shelf || approvedShop == null) return;
            candyShop = shelf;
            foreach (var slot in shelf.CandySlots)
            {
                var here = visual.InverseTransformPoint(slot.WorldPosition);
                float top = here.y - candyBase[(int)slot.Kind];
                float baseHeight = servingSurface[slot.Id];
                // Plain tasting pedestals stay in place when the real piece is consumed.
                var rim = slot.Id % 2 == 0 ? MarinaFinish.CandyCream : MarinaFinish.CandyMint;
                if (top > baseHeight + .025f)
                {
                    mesh.Disk(new Vector3(here.x, baseHeight - .006f, here.z), .081f, .015f, MarinaFinish.Brass, false, 16);
                    mesh.Disk(new Vector3(here.x, baseHeight, here.z), .055f, top - baseHeight, rim, false, 16);
                }
                mesh.Disk(new Vector3(here.x, top - .011f, here.z), .084f, .012f, rim, false, 20);
                mesh.ArcSlab(new Vector3(here.x, top, here.z), Vector2.one * .070f, Vector2.one * .082f,
                    .004f, 0, 360, MarinaFinish.Brass, false, 20);
                var piece = MakeGiftShopCandy(slot.Kind, slot.Id);
                piece.transform.SetParent(visual, false);
                piece.transform.position = slot.WorldPosition;
                piece.transform.localRotation = Quaternion.Euler(0, 31f + 67f * slot.Id, 0);
                shopCandy.Add(slot.Id, piece.transform);
            }
            candyShop.CandyTaken += PresentCandyTake;
        }

        void ReleaseGiftShopCandy()
        {
            if (candyShop != null) candyShop.CandyTaken -= PresentCandyTake;
            candyShop = null;
            eatingCandy.Clear();
            shopCandy.Clear();
        }

        void PresentCandyTake(LobbyCandyTake take)
        {
            if (!take.Actor || take.Actor.GetComponent<IModeActor>() is not { } actor ||
                !shopCandy.TryGetValue(take.Slot.Id, out var source)) return;
            var carried = Instantiate(source, visual);
            carried.name = "Carried " + take.Slot.Kind;
            carried.localScale = source.localScale;
            carried.gameObject.SetActive(true);
            source.gameObject.SetActive(false);
            eatingCandy.Add(new CandyInHand { actor = actor, visual = carried, take = take, started = Time.unscaledTime });
            CandyGiftShopSound.Lift(take);
        }

        void UpdateGiftShopCandy()
        {
            if (candyShop == null) return;
            foreach (var slot in candyShop.CandySlots)
            {
                if (!shopCandy.TryGetValue(slot.Id, out var piece)) continue;
                bool onDisplay = candyShop.CandyAvailable(slot.Id);
                if (piece.gameObject.activeSelf != onDisplay) piece.gameObject.SetActive(onDisplay);
            }
            for (int i = eatingCandy.Count - 1; i >= 0; i--)
            {
                var piece = eatingCandy[i];
                float age = Time.unscaledTime - piece.started;
                if (age > .98f || piece.actor is not Component component || !component || !piece.actor.Alive)
                {
                    Destroy(piece.visual.gameObject);
                    eatingCandy.RemoveAt(i);
                    continue;
                }
                Pose hand = piece.actor.HandPose(piece.take.LeftHand);
                float grab = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.06f, .23f, age));
                var hold = hand.position + hand.rotation * new Vector3(0, .032f, .026f);
                piece.visual.SetPositionAndRotation(Vector3.Lerp(piece.take.Slot.WorldPosition, hold, grab), hand.rotation);
                float gripScale = Mathf.Lerp(1, .78f, grab);
                if (age < .56f)
                {
                    piece.visual.localScale = Vector3.one * gripScale;
                    continue;
                }
                if (!piece.bitten)
                {
                    piece.bitten = true;
                    CandyGiftShopSound.Bite(piece.take, piece.actor.ViewPose.position);
                }
                float size = age < .69f ? .76f : Mathf.Lerp(.62f, 0, Mathf.InverseLerp(.80f, .97f, age));
                piece.visual.localScale = Vector3.one * (size * gripScale);
            }
        }

        Material CandyFinish(Color color, float smoothness)
        {
            if (candyFinishes.TryGetValue((color, smoothness), out var material)) return material;
            var template = Resources.Load<Material>(StudioPath + "Studio clear coat");
            material = template ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.name = "Marina edible confection glaze";
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            if (material.HasProperty("_ClearCoatMask")) material.SetFloat("_ClearCoatMask", smoothness * .63f);
            candyFinishes.Add((color, smoothness), material);
            extraMaterials.Add(material);
            return material;
        }

        Mesh roundCandyShape, stickCandyShape;

        Mesh CandyPieceShape(bool stick)
        {
            var cached = stick ? stickCandyShape : roundCandyShape;
            if (cached) return cached;
            int segments = stick ? 10 : 12;
            int rings = stick ? 7 : 10;
            var vertices = new List<Vector3>((segments + 1) * (rings + 1));
            var normals = new List<Vector3>(vertices.Capacity);
            var uv = new List<Vector2>(vertices.Capacity);
            var indices = new List<int>(segments * rings * 6);
            for (int y = 0; y <= rings; y++)
            {
                float latitude = Mathf.PI * y / rings;
                float ny = Mathf.Cos(latitude);
                float radius = Mathf.Sin(latitude);
                for (int x = 0; x <= segments; x++)
                {
                    float longitude = 2f * Mathf.PI * x / segments;
                    var normal = new Vector3(Mathf.Cos(longitude) * radius, ny, Mathf.Sin(longitude) * radius);
                    normals.Add(normal);
                    vertices.Add(normal * .5f + Vector3.up * (stick ? Mathf.Sign(ny) * .5f : 0));
                    uv.Add(new Vector2(x / (float)segments, 1 - y / (float)rings));
                    if (y == rings || x == segments) continue;
                    int a = y * (segments + 1) + x, b = a + segments + 1;
                    if (y > 0) { indices.Add(a); indices.Add(a + 1); indices.Add(b + 1); }
                    if (y + 1 < rings) { indices.Add(a); indices.Add(b + 1); indices.Add(b); }
                }
            }
            var mesh = new Mesh { name = stick ? "Rounded confection stick" : "Rounded confection" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateTangents();
            extraMeshes.Add(mesh);
            if (stick) stickCandyShape = mesh;
            else roundCandyShape = mesh;
            return mesh;
        }

        GameObject MakeGiftShopCandy(LobbyCandyKind kind, int id)
        {
            var parts = new Dictionary<Material, List<CombineInstance>>();
            var sphere = CandyPieceShape(false);
            var capsule = CandyPieceShape(true);
            void Part(Mesh mesh, Vector3 position, Vector3 dimensions, Color color, float sheen, Quaternion turn)
            {
                if (!mesh) return;
                var material = CandyFinish(color, sheen);
                if (!parts.TryGetValue(material, out var segment)) parts.Add(material, segment = new());
                segment.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(position, turn, dimensions) });
            }
            void Fruit(Vector3 position, Vector3 dimensions, Color color, float sheen = .82f) =>
                Part(sphere, position, dimensions, color, sheen, Quaternion.identity);

            switch (kind)
            {
                case LobbyCandyKind.RibbonPop:
                    Part(capsule, new(0, -.041f, 0), new(.010f, .029f, .010f), creamCandy, .42f, Quaternion.identity);
                    Fruit(new(0, .032f, 0), new(.115f, .115f, .03f), raspberryCandy);
                    foreach (float face in new[] { -.015f, .015f })
                    {
                        for (int i = 0; i < 27; i++)
                        {
                            float a = i * .43f, r = .001f + .00185f * i;
                            Fruit(new(Mathf.Cos(a) * r, .032f + Mathf.Sin(a) * r, face),
                                new(.009f, .009f, .006f), creamCandy, .76f);
                        }
                    }
                    break;
                case LobbyCandyKind.GummyBear:
                    bool mango = id == 1;
                    var gummy = mango ? orangeCandy : raspberryCandy;
                    Fruit(new(0, -.012f, 0), new(.070f, .093f, .052f), gummy);
                    Fruit(new(0, .042f, 0), new(.069f, .060f, .053f), gummy);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Fruit(new(side * .027f, .065f, 0), Vector3.one * .030f, gummy);
                        Fruit(new(side * .036f, -.007f, .007f), new(.035f, .044f, .035f), gummy);
                        Fruit(new(side * .026f, -.054f, .013f), new(.037f, .032f, .038f), gummy);
                    }
                    Fruit(new(0, .031f, .022f), new(.036f, .022f, .024f), Color.Lerp(gummy, creamCandy, .35f), .76f);
                    break;
                case LobbyCandyKind.SourWorm:
                    var lime = new Color(.27f, .63f, .08f);
                    for (int segment = 0; segment < 9; segment++)
                    {
                        float x = (segment - 4) * .021f;
                        Vector3 middle = new(x, -.015f + Mathf.Abs(x) * .35f, .027f * Mathf.Sin(segment * .67f));
                        Fruit(middle, new(.036f, .043f, .043f), segment < 4 ? lime : raspberryCandy, .69f);
                        for (int dust = 0; dust < 4; dust++)
                        {
                            float a = (segment * 17 + dust * 113) * Mathf.Deg2Rad;
                            Fruit(middle + new Vector3(Mathf.Cos(a), .5f + Mathf.Sin(a) * .45f, Mathf.Sin(a)) * .018f,
                                Vector3.one * .0045f, creamCandy, .52f);
                        }
                    }
                    break;
                case LobbyCandyKind.SeaSaltToffee:
                case LobbyCandyKind.ChocolateTruffle:
                    bool toffee = kind == LobbyCandyKind.SeaSaltToffee;
                    var caramel = toffee ? new Color(.59f, .23f, .055f) : new Color(.23f, .073f, .039f);
                    Fruit(Vector3.zero, toffee ? new(.100f, .048f, .082f) : new(.087f, .072f, .089f), caramel, .75f);
                    Fruit(Vector3.down * .023f, toffee ? new(.105f, .033f, .084f) : new(.089f, .032f, .092f), caramel * .77f, .68f);
                    for (int i = 0; i < 13; i++)
                    {
                        float x = (i - 6) * .0052f, z = .014f * Mathf.Sin(i * 1.2f);
                        Fruit(new(x, toffee ? .020f : .030f, z),
                            new(.005f, .004f, .007f), toffee ? creamCandy : orangeCandy, .40f);
                    }
                    break;
                default:
                    Fruit(new(-.015f, -.017f, 0), new(.052f, .048f, .053f), raspberryCandy);
                    Fruit(new(.020f, -.013f, .003f), new(.055f, .052f, .056f), Color.Lerp(raspberryCandy, orangeCandy, .18f));
                    var green = new Color(.19f, .36f, .05f);
                    Part(capsule, new(-.005f, .019f, 0), new(.005f, .025f, .005f), green, .62f, Quaternion.Euler(0, 0, -20));
                    Part(capsule, new(.016f, .021f, .003f), new(.005f, .028f, .005f), green, .62f, Quaternion.Euler(0, 0, 12));
                    Part(sphere, new(.015f, .043f, .001f), new(.034f, .011f, .014f), green, .68f, Quaternion.Euler(0, 0, -13));
                    break;
            }

            var root = new GameObject($"Shop candy · {id} · {kind}");
            foreach (var pair in parts)
            {
                var mesh = new Mesh { name = kind + " candy geometry" };
                mesh.CombineMeshes(pair.Value.ToArray());
                mesh.RecalculateBounds();
                extraMeshes.Add(mesh);
                var layer = new GameObject("Candy finish", typeof(MeshFilter), typeof(MeshRenderer));
                layer.transform.SetParent(root.transform, false);
                layer.GetComponent<MeshFilter>().sharedMesh = mesh;
                layer.GetComponent<MeshRenderer>().sharedMaterial = pair.Key;
            }
            return root;
        }
    }
}
