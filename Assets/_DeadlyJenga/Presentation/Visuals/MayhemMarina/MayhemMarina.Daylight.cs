using UnityEngine;
using UnityEngine.Rendering;
using F = DeadlyJenga.CandyArt.Marina.MarinaFinish;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina
    {
        // Trim shares the existing finish batches. Keep both board faces, ramps and mirror unobstructed.
        void PavilionTrim()
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var edge = FameBoard + Vector3.right * (side * 2.27f);
                mesh.Box(edge, new Vector3(.15f, 2.52f, .19f), F.Brass, .05f);
                mesh.Box(edge + Vector3.right * (side * .13f), new Vector3(.19f, 2.21f, .16f), F.CandyCoral, .07f);
                for (int row = -3; row <= 3; row++)
                    mesh.Ellipsoid(edge + new Vector3(side * .13f, row * .30f, 0),
                        new Vector3(.065f, .065f, .13f), F.Glow, null, 5, 8);
                // Fan-folded wrappers on the ends of the hanging sign.
                for (int fold = -2; fold <= 2; fold++)
                {
                    Vector3 tie = edge + Vector3.right * (side * .24f);
                    var end = tie + new Vector3(side * (.69f - .035f * Mathf.Abs(fold)), .235f * fold, 0);
                    mesh.Tube(new[] { tie, end }, .043f, fold % 2 == 0 ? F.CandyCoral : F.CandyCream, 8, false, .14f);
                    mesh.Ellipsoid(end, new Vector3(.12f, .14f, .14f), fold % 2 == 0 ? F.CandyCoral : F.CandyCream, null, 5, 8);
                }
                mesh.Ellipsoid(edge + Vector3.right * (side * .29f), new Vector3(.13f, .25f, .2f), F.Brass);
                var rail = FameBoard + Vector3.up * (side * 1.2f);
                mesh.Box(rail, new Vector3(4.65f, .125f, .19f), F.Brass, .04f);
                mesh.Box(rail + Vector3.up * (side * .083f), new Vector3(4.34f, .08f, .15f), F.CandyMint, .03f);

                // Inlaid edges keep the two routes legible below the podium lights.
                var start = new Vector3(side * 3.8f, PlazaTop, CinemaFront - 3.2f);
                var endRamp = new Vector3(start.x, CinemaFloor, CinemaFront);
                var rotation = Quaternion.LookRotation(endRamp - start);
                for (int border = -1; border <= 1; border += 2)
                {
                    var mid = (start + endRamp) * .5f + rotation * new Vector3(border * 1.64f, .009f, 0);
                    mesh.Box(mid, new Vector3(.14f, .01f, 3.36f), F.Teal, 0, false, rotation);
                    mesh.Box(mid + Vector3.right * (border * .09f), new Vector3(.028f, .01f, 3.36f), F.Brass, 0, false, rotation);
                    for (int step = -2; step <= 2; step++)
                        mesh.Box(mid + rotation * new Vector3(0, .006f, step * .64f),
                            new Vector3(.095f, .005f, .19f), F.CandyCream, 0, false, rotation);
                }
            }

            // Peppermint marquetry in the timber circle on the walk to the pier.
            var pier = new Vector3(ArrivalCircle.x, ArrivalTop + .009f, ArrivalCircle.y);
            mesh.ArcSlab(pier, Vector2.one * 2.17f, Vector2.one * 2.25f, .01f, 0, 360, F.Brass, false, 64);
            mesh.ArcSlab(pier, Vector2.one * 1.54f, Vector2.one * 1.73f, .01f, 0, 360, F.Teal, false, 64);
            mesh.Disk(pier, .31f, .01f, F.Brass, false, 32);
            for (int i = 0; i < 24; i++)
            {
                float angle = i * 15;
                mesh.ArcSlab(pier, Vector2.one * 1.81f, Vector2.one * 2.1f, .01f, angle, angle + 12,
                    i % 2 == 0 ? F.LagoonPaint : F.ShellPaint, false, 3);
                mesh.ArcSlab(pier, Vector2.one * .32f, Vector2.one * 1.43f, .01f, angle, angle + 15,
                    i % 2 == 0 ? F.VermilionPaint : F.ShellPaint, false, 3);
            }

            // Rolled gold hem and small pearl lamps around the plaza-facing arch.
            var hem = new Vector3[49];
            for (int i = 0; i < hem.Length; i++)
            {
                float x = i / 24f - 1;
                Vector3 p = new Vector3(8.55f * x, 5.83f + 2.08f * Mathf.Pow(1 - x * x, .62f), -3.2f);
                hem[i] = FitCanopyToShop(p) + new Vector3(0, -.17f, -.12f);
                if (i % 2 != 0 && Mathf.Abs(x) > .28f)
                    mesh.Ellipsoid(hem[i] + Vector3.down * .09f, Vector3.one * .084f, F.Glow, null, 5, 8);
            }
            mesh.Tube(hem, .062f, F.Brass, 8);
        }

        // One static, depth-tested transmittance layer. The fabric and its frame are
        // transparent in URP and otherwise cast almost no shade onto the paving.
        void CanopyShade()
        {
            var shader = Resources.Load<Shader>("MayhemMarina/MarinaDeckShade");
            if (!shader) return;
            var floor = new GameObject("Pavilion filtered daylight", typeof(MeshFilter), typeof(MeshRenderer));
            floor.transform.SetParent(visual, false);
            var material = new Material(shader) { name = "Light through striped sail" };
            var sheet = new Mesh { name = "Pavilion floor light" };
            const float y = CinemaFloor + .012f;
            sheet.vertices = new[] { new Vector3(-7.83f, y, CinemaFront), new Vector3(-7.83f, y, CinemaBack),
                new Vector3(7.83f, y, CinemaBack), new Vector3(7.83f, y, CinemaFront) };
            sheet.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            floor.GetComponent<MeshFilter>().sharedMesh = sheet;
            var renderer = floor.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            extraMaterials.Add(material);
            extraMeshes.Add(sheet);
        }
    }
}
