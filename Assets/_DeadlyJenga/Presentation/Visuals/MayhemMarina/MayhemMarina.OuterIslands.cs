using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt.Marina
{
    // The Marina's horizon, in layers from near to far:
    //   cruise ship lanes (290-390 m), painted resort strips and two loose bands of painted islands.
    //   The open sectors in both bands let the ocean reach the sky between the islands.
    // Q31: the 3D outer islands and their candy towers were removed; they read as flat cut-outs.
    // Everything is unlit, alpha-blended and edge-faded, and stays inside the player camera's 700 m far clip.
    public sealed partial class MayhemMarina
    {
        const float ResortHorizon = 575;

        void PaintedHorizon()
        {
            var art = Resources.Load<Texture2D>(CandyFarHorizon.ChainArt);
            var material = CandyFarHorizon.Material(art, "Marina painted island backdrop");
            if (material)
            {
                var arcs = new CandyFarHorizon.Arcs();
                // The CatwalksHorizon painting's island band, above the waterline.
                void Island(float from, float to, float radius, float height, float uFrom, float uTo, float haze)
                {
                    arcs.Add(from, to, radius, -height * .03f, height, uFrom, uTo, .236f, .52f, haze);
                }

                // Far silhouettes draw first, with the higher ridges at the sides of the open water.
                Island(350, 377, 618, 47, .19f, .83f, .52f);
                Island( 51,  78, 623, 42, .80f, .14f, .58f);
                Island( 73,  99, 612, 29, .11f, .72f, .59f);
                Island( 94, 120, 620, 37, .85f, .22f, .54f);
                Island(119, 145, 624, 48, .04f, .77f, .52f);
                Island(173, 200, 622, 42, .75f, .16f, .55f);
                Island(195, 220, 610, 33, .22f, .81f, .59f);
                Island(214, 236, 616, 40, .76f, .18f, .53f);
                Island(265, 289, 623, 44, .09f, .71f, .53f);
                Island(284, 313, 612, 32, .81f, .19f, .58f);
                Island(308, 334, 620, 38, .06f, .73f, .56f);
                Island(329, 354, 615, 30, .75f, .19f, .59f);

                // Near islands overlap in a few views, so the deeper chain reads between them.
                Island(353, 374, 585, 41, .13f, .71f, .28f);
                Island( 56,  80, 595, 55, .82f, .12f, .26f);
                Island( 98, 126, 591, 46, .02f, .78f, .34f);
                Island(124, 144, 589, 32, .81f, .28f, .31f);
                Island(174, 193, 586, 38, .09f, .69f, .28f);
                Island(209, 234, 598, 51, .82f, .14f, .32f);
                Island(267, 293, 583, 52, .06f, .75f, .27f);
                Island(314, 343, 594, 39, .78f, .15f, .34f);

                var mesh = arcs.Build("Marina distant island backdrop");
                extraMeshes.Add(mesh);
                extraMaterials.Add(material);
                paintedHorizon = CandyFarHorizon.Draw(visual, "Marina distant island backdrop",
                    Vector3.up * OceanLevel, mesh, material);
            }
            PaintedResorts();
        }

        // Middle layer: the three illustrated resort shorelines from the 2048 x 1024 atlas,
        // bent into arcs so they face the lobby from every point on the island. Soft edges, light haze.
        void PaintedResorts()
        {
            var atlas = Resources.Load<Texture2D>("CandyScenery/MarinaResortIsles");
            var material = CandyFarHorizon.Material(atlas, "Marina painted resort islands", 0, 2965);
            if (!material) return;
            extraMaterials.Add(material);
            var arcs = new CandyFarHorizon.Arcs();
            // top and bottom are atlas pixel rows; the strip keeps the painting's proportions.
            void Resort(float fromBearing, float toBearing, int top, int bottom, float waterInset, bool mirrored)
            {
                float length = ResortHorizon * Mathf.Abs(toBearing - fromBearing) * Mathf.Deg2Rad;
                float height = length * (bottom - top) / 2016f;
                float left = 16f / 2048, right = 2032f / 2048;
                arcs.Add(fromBearing, toBearing, ResortHorizon, OceanLevel - waterInset, height,
                    mirrored ? right : left, mirrored ? left : right, 1 - bottom / 1024f, 1 - top / 1024f, .2f);
            }
            Resort( 60,  88, 251, 575, .9f, true);    // hillside villas, mirrored
            Resort(107, 139,   6, 227, .7f, false);   // lagoon hotel and cabanas
            Resort(181, 215, 598, 983, 1.2f, false);  // gingerbread resort and water slide
            Resort(296, 322, 251, 575, .9f, false);   // hillside villas
            var mesh = arcs.Build("Illustrated resort island arcs");
            extraMeshes.Add(mesh);
            paintedResorts = CandyFarHorizon.Draw(visual, "Painted candy resort islands", Vector3.zero, mesh, material);
        }
    }
}
