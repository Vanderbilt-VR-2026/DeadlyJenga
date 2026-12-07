using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using F=DeadlyJenga.CandyArt.Marina.MarinaFinish;

namespace DeadlyJenga.CandyArt.Marina
{
    // Extra dressing for the studio gift shop (Blender art on):
    // - glass in the rear cashier window,
    // - grooved bark staves on the two "D"-shaped gable ends under the barrel roof (the signs sit on the front one),
    // - teak lap boards, dark timber trim and a candy-gloss tiki thatch roof on the hero suit annex.
    // All of it is art only. The glass is the one solid piece: it goes in the lobby's walkable mesh like the walls.
    public sealed partial class MayhemMarina
    {
        // Emission strengths for the gable signs (Quest may have no bloom, so the letters themselves must be bright).
        public const float NeonSignStrength = 5.5f, ShellSignStrength = 2.4f, SeaGlassSignStrength = .7f;
        const float AnnexRoofThickness = .09f;
        // The rear cashier window in the studio shop (lobby coordinates).
        public static readonly Vector3 CashierWindowCenter = new(16.78f, 4.085f, 4.1f);
        public static readonly Vector3 CashierWindowSize = new(.02f, 2.06f, 4.42f);

        readonly Dictionary<string, Material> studioMaterials = new();
        Transform dressing;

        // One mesh per material, built from quads.
        sealed class Sheet
        {
            public readonly List<Vector3> v = new(), n = new();
            public readonly List<Vector2> uv = new();
            public readonly List<int> t = new();
            // a, b, c, d go round the quad; facing says which side is the front.
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 facing, bool twoSided = false)
            {
                var normal = Vector3.Cross(b - a, d - a);
                if (normal.sqrMagnitude < 1e-10f) return;
                normal.Normalize();
                if (Vector3.Dot(normal, facing) < 0) { (b, d) = (d, b); (ub, ud) = (ud, ub); normal = -normal; }
                int s = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                for (int i = 0; i < 4; i++) n.Add(normal);
                t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3);
                if (twoSided) Quad(a, d, c, b, ua, ud, uc, ub, -facing);
            }
        }

        Transform EmitSheet(string name, Sheet sheet, Material material)
        {
            if (sheet.v.Count == 0 || !material) return null;
            var part = new Mesh { name = name, indexFormat = sheet.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            part.SetVertices(sheet.v); part.SetNormals(sheet.n); part.SetUVs(0, sheet.uv); part.SetTriangles(sheet.t, 0);
            part.RecalculateBounds(); part.RecalculateTangents();
            extraMeshes.Add(part);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(dressing, false);
            go.GetComponent<MeshFilter>().sharedMesh = part;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        Material DressingMaterial(string name, string texture, float[] color, float coat)
        {
            var finish = new Finish { name = name, texture = texture, normal = texture + "Normal", mask = texture + "Mask",
                color = color, glow = new float[] { 0, 0, 0 }, alpha = 1, rough = .4f, metal = 0, coat = coat, coatRough = .08f };
            var material = StudioMaterial(finish, Resources.Load<Material>(StudioPath + "Studio textured clear coat"));
            extraMaterials.Add(material);
            return material;
        }

        void GiftShopDressing(Vector3 floor)
        {
            dressing = new GameObject("Visual · Gift shop dressing").transform;
            dressing.SetParent(visual, false);
            // Q64: the rear cashier window gets glass (the shared Marina glass batch, solid like a wall).
            mesh.Box(CashierWindowCenter, CashierWindowSize, F.Glass, .005f, true);

            var bark = new Sheet();
            GableBark(bark, 7.738f, -1);
            GableBark(bark, 16.962f, 1);
            EmitSheet("Gable bark staves", bark, DressingMaterial("Gift shop bark", "GiftShopBark", new float[] { 1, 1, 1 }, .15f));

            HeroAnnex(floor);
        }

        // Height of the barrel roof's gable edge at lobby z (fitted to the studio roof).
        static float GableTop(float z)
        {
            const float radius = 12.33f;
            float dz = z - 4.1f;
            return 6.16f + 1.615f - (radius - Mathf.Sqrt(radius * radius - dz * dz));
        }

        // Vertical bark staves on one gable. back = the teak face it sits on; side = -1 faces -x (front), +1 faces +x.
        // Each stave is slightly rounded and separated by a dark groove; at most 16 mm deep so the signs stay in front.
        static void GableBark(Sheet sheet, float back, float side)
        {
            var random = new System.Random(side < 0 ? 64 : 65);
            var facing = Vector3.right * side;
            const float bottom = 6.18f, inset = .1f, depth = .016f, groove = .012f;
            Vector2 UV(float z, float y) => new(z / 1.2f, y / 1.2f);
            Vector3 At(float x, float y, float z) => new(back + side * x, y, z);
            float z0 = -1.94f;
            while (z0 < 10.14f)
            {
                float width = .11f + (float)random.NextDouble() * .08f, z1 = Mathf.Min(10.14f, z0 + width);
                float d = depth * (.75f + .25f * (float)random.NextDouble());
                float top0 = GableTop(z0) - inset, top1 = GableTop(z1) - inset;
                if (top0 > bottom + .05f || top1 > bottom + .05f)
                {
                    top0 = Mathf.Max(bottom, top0); top1 = Mathf.Max(bottom, top1);
                    // Three facets across the stave: bevelled edges and a full-depth middle.
                    float[] zs = { z0, z0 + width * .22f, z1 - width * .22f, z1 };
                    float[] ds = { d * .45f, d, d, d * .45f };
                    for (int i = 0; i < 3; i++)
                    {
                        float ta = Mathf.Lerp(top0, top1, (zs[i] - z0) / (z1 - z0)), tb = Mathf.Lerp(top0, top1, (zs[i + 1] - z0) / (z1 - z0));
                        sheet.Quad(At(ds[i], bottom, zs[i]), At(ds[i + 1], bottom, zs[i + 1]), At(ds[i + 1], tb, zs[i + 1]), At(ds[i], ta, zs[i]),
                            UV(zs[i], bottom), UV(zs[i + 1], bottom), UV(zs[i + 1], tb), UV(zs[i], ta), facing);
                    }
                    // Sides into the grooves and a slanted top.
                    sheet.Quad(At(0, bottom, z0), At(ds[0], bottom, z0), At(ds[0], top0, z0), At(0, top0, z0),
                        UV(z0, bottom), UV(z0 + .01f, bottom), UV(z0 + .01f, top0), UV(z0, top0), Vector3.back);
                    sheet.Quad(At(0, bottom, z1), At(ds[3], bottom, z1), At(ds[3], top1, z1), At(0, top1, z1),
                        UV(z1, bottom), UV(z1 + .01f, bottom), UV(z1 + .01f, top1), UV(z1, top1), Vector3.forward);
                    sheet.Quad(At(0, top0, z0), At(d, top0, z0), At(d, top1, z1), At(0, top1, z1),
                        UV(z0, top0), UV(z0, top0 + .01f), UV(z1, top1 + .01f), UV(z1, top1), Vector3.up + facing);
                    // The groove floor after this stave, flush with the gable.
                    float g1 = Mathf.Min(10.14f, z1 + groove), gt = Mathf.Max(bottom, GableTop(g1) - inset);
                    sheet.Quad(At(0, bottom, z1), At(0, bottom, g1), At(0, gt, g1), At(0, top1, z1),
                        UV(z1, bottom) + Vector2.right * .45f, UV(g1, bottom) + Vector2.right * .45f, UV(g1, gt) + Vector2.right * .45f, UV(z1, top1) + Vector2.right * .45f, facing);
                }
                z0 = z1 + groove;
            }
        }

        // Q70: the hero suit annex outside the shop's left wall. Its housing (HeroVault) is a rounded-back "U";
        // this wraps it in the shop's teak lap boards and dark timber, and gives it a layered tiki thatch roof.
        void HeroAnnex(Vector3 floor)
        {
            var q = Quaternion.Euler(0, 90, 0);
            const float hw = ShopWidth * .5f;
            float vx = -hw + .12f - VaultCentre, vz = VaultZ;
            float wall = -hw - .06f - vx;                      // the shop's outer teak face, from the loop centre
            float side = VaultAlong + .2f, backHalf = VaultAlong - (.9f + .55f), corner = .9f + .55f + .2f, back = 3.0f + .55f + .2f;
            float cornerX = -back + corner;
            // Q108: the housing walls now stop at StudioVaultTop, so the boards, fascia and thatch come down with them.
            const float top = StudioVaultTop;
            Vector3 A(Vector2 p, float y) => floor + q * new Vector3(vx + p.x, y, vz + p.y);
            Vector3 N(Vector2 n) => q * new Vector3(n.x, 0, n.y);

            // The outline at a distance off outside the housing walls: always the same point count.
            List<(Vector2 p, Vector2 n)> Outline(float off)
            {
                var list = new List<(Vector2, Vector2)>();
                float s = side + off, r = corner + off, b = back + off;
                void Line(Vector2 from, Vector2 to, Vector2 n, int steps) { for (int i = 0; i < steps; i++) list.Add((Vector2.Lerp(from, to, i / (float)steps), n)); }
                void Arc(Vector2 c, float from, float to) { for (int i = 0; i < 10; i++) { float a = Mathf.Lerp(from, to, i / 10f) * Mathf.Deg2Rad; var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); list.Add((c + n * r, n)); } }
                Line(new Vector2(wall, -s), new Vector2(cornerX, -s), Vector2.down, 14);
                Arc(new Vector2(cornerX, -backHalf), 270, 180);
                Line(new Vector2(-b, -backHalf), new Vector2(-b, backHalf), Vector2.left, 7);
                Arc(new Vector2(cornerX, backHalf), 180, 90);
                Line(new Vector2(cornerX, s), new Vector2(wall, s), Vector2.up, 14);
                list.Add((new Vector2(wall, s), Vector2.up));
                return list;
            }
            // A band between two outlines (off0 at y0 and off1 at y1). uScale/vScale set texture metres per tile.
            // lift tilts the front towards the sky (roof) or the ground (soffits).
            void Band(Sheet sheet, float off0, float y0, float off1, float y1, float uShift, float uScale, float v0, float v1, float lift = 0, bool twoSided = false, System.Func<int, float> drop = null)
            {
                var a = Outline(off0); var b = Outline(off1);
                float s = 0;
                for (int i = 0; i + 1 < a.Count; i++)
                {
                    float step = Vector2.Distance(a[i].p, a[i + 1].p);
                    float d0 = drop?.Invoke(i) ?? 0, d1 = drop?.Invoke(i + 1) ?? 0;
                    var facing = N(a[i].n + a[i + 1].n).normalized + Vector3.up * lift;
                    sheet.Quad(A(a[i].p, y0 - d0), A(a[i + 1].p, y0 - d1), A(b[i + 1].p, y1), A(b[i].p, y1),
                        new Vector2(uShift + s / uScale, v0), new Vector2(uShift + (s + step) / uScale, v0),
                        new Vector2(uShift + (s + step) / uScale, v1), new Vector2(uShift + s / uScale, v1), facing, twoSided);
                    s += step;
                }
            }

            // ---------- Teak lap boards, 22 cm like the shop's, each bottom edge kicked out ----------
            var boards = new Sheet();
            int row = 0;
            for (float y = .2f; y < top; y += .22f, row++)
            {
                float rowTop = Mathf.Min(top, y + .215f), shift = row * .37f;
                Band(boards, .07f, y, .035f, rowTop, shift, 2.8f, .06f, .06f + (rowTop - y) * .4f);
                Band(boards, .005f, y, .07f, y, shift, 2.8f, .05f, .06f, -3);
            }

            // The shop's outside teak face still has the old, taller opening; board it up above the lowered one.
            for (float y = top - .02f; y < 2.64f; y += .22f)
            {
                float y1 = Mathf.Min(2.64f, y + .215f);
                Vector2 l = new(wall - .008f, -VaultOpening - .04f), r = new(wall - .008f, VaultOpening + .04f);
                boards.Quad(A(l, y), A(r, y), A(r, y1), A(l, y1), new Vector2(0, .06f), new Vector2(1.7f, .06f),
                    new Vector2(1.7f, .06f + (y1 - y) * .4f), new Vector2(0, .06f + (y1 - y) * .4f), N(Vector2.left));
            }

            // ---------- Dark timber: sill, fascia under the roof, corner posts at the shop wall ----------
            var timber = new Sheet();
            Band(timber, .09f, .03f, .09f, .2f, 0, 2f, 0, .1f);
            Band(timber, .005f, .2f, .09f, .2f, 0, 2f, 0, .05f, 3);
            Band(timber, .11f, top - .04f, .11f, top + .22f, 0, 2f, .2f, .35f);
            Band(timber, .005f, top - .04f, .11f, top - .04f, 0, 2f, .2f, .25f, -3);
            foreach (float e in new[] { -1f, 1f })
            {
                var c = new Vector2(wall - .09f, e * (side + .06f));
                for (int f = 0; f < 4; f++)
                {
                    var n = Quaternion.Euler(0, 0, f * 90) * Vector3.right;
                    var dir = new Vector2(n.x, n.y); var along = new Vector2(-dir.y, dir.x);
                    var p0 = c + dir * .09f - along * .09f; var p1 = c + dir * .09f + along * .09f;
                    timber.Quad(A(p0, .03f), A(p1, .03f), A(p1, top + .22f), A(p0, top + .22f), new Vector2(0, 0), new Vector2(.1f, 0), new Vector2(.1f, 1.4f), new Vector2(0, 1.4f), N(dir));
                }
            }

            // ---------- Tiki roof: three overlapping thatch tiers with ragged drip edges, a flat cap and a ridge roll ----------
            var thatch = new Sheet();
            const float eaveOff = .45f, eaveY = top - .05f, topOff = -1.15f, topY = top + 1.02f;
            float slope = Vector2.Distance(new Vector2(eaveOff, eaveY), new Vector2(topOff, topY));
            float Off(float t) => Mathf.Lerp(eaveOff, topOff, t);
            float Y(float t) => Mathf.Lerp(eaveY, topY, t);
            (float, float)[] tiers = { (0, .42f), (.30f, .72f), (.60f, 1f) };
            for (int k = 0; k < tiers.Length; k++)
            {
                var (t0, t1) = tiers[k];
                float proud = .035f * (2 - k);              // lower tiers sit a little proud of the ones above
                float o0 = Off(t0) + proud, y0 = Y(t0) + proud, o1 = Off(t1) + proud * .5f, y1 = Y(t1) + proud * .5f;
                Band(thatch, o0, y0, o1, y1, k * .31f, 1f, 0, (t1 - t0) * slope, 1.2f);
                // Ragged drip edge: alternating straw lengths, seen from both sides.
                int seed = k;
                Band(thatch, o0 + .04f, y0, o0, y0, k * .31f, 1f, .78f, .99f, 0, true, i => .1f + .07f * ((i * 7 + seed * 3) % 3) / 2f);
                if (k == 0) Band(thatch, o0, y0, 0, eaveY + .02f, 0, 1f, .2f, .45f, -2);
            }
            // Use the same eave and upper outline for the lobby-owned roof surface.
            var cap = Outline(topOff);
            var eave = Outline(eaveOff);
            for (int i = 0; i + 1 < cap.Count; i++)
                mesh.WalkQuad(A(eave[i].p, eaveY), A(eave[i+1].p, eaveY),
                    A(cap[i].p, topY), A(cap[i+1].p, topY), AnnexRoofThickness);
            for (int i = 0; i + 1 < cap.Count / 2; i++)
            {
                int j = cap.Count - 1 - i;
                var a = A(cap[i].p, topY);
                var b = A(cap[i + 1].p, topY);
                var c = A(cap[j - 1].p, topY);
                var d = A(cap[j].p, topY);
                thatch.Quad(a, b, c, d, cap[i].p, cap[i + 1].p, cap[j - 1].p, cap[j].p, Vector3.up);
                mesh.WalkQuad(a, b, d, c, AnnexRoofThickness);
            }
            // Ridge roll: a fat straw bundle round the cap's edge.
            var ridge = Outline(topOff - .02f);
            const int sides = 6; const float radius = .1f;
            for (int i = 0; i + 1 < ridge.Count; i++)
                for (int s = 0; s < sides; s++)
                {
                    Vector3 Ring(int idx, int k)
                    {
                        float a = k * Mathf.PI * 2 / sides;
                        return A(ridge[idx].p, topY + .03f) + (N(ridge[idx].n) * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)) * radius;
                    }
                    var mid = (A(ridge[i].p, topY + .03f) + A(ridge[i + 1].p, topY + .03f)) * .5f;
                    var a0 = Ring(i, s); var a1 = Ring(i + 1, s); var b1 = Ring(i + 1, s + 1); var b0 = Ring(i, s + 1);
                    thatch.Quad(a0, a1, b1, b0, new Vector2(i * .3f, s / (float)sides), new Vector2(i * .3f + .3f, s / (float)sides),
                        new Vector2(i * .3f + .3f, (s + 1f) / sides), new Vector2(i * .3f, (s + 1f) / sides), (a0 + b1) * .5f - mid);
                }

            EmitSheet("Hero annex teak paneling", boards, studioMaterials.GetValueOrDefault("SB Weathered teak planks"));
            EmitSheet("Hero annex dark timber", timber, studioMaterials.GetValueOrDefault("SB Dark timber"));
            EmitSheet("Hero annex tiki roof", thatch, DressingMaterial("Gift shop candy thatch", "GiftShopThatch", new float[] { 1, 1, 1 }, .55f));
        }
    }
}
