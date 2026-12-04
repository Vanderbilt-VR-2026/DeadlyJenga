using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt.Marina
{
    // The Marina's horizon, in layers from near to far:
    //   cruise ship lanes (290-390 m), painted resort strips (ResortHorizon) and the soft painted
    //   island chain, which wraps all the way round in two layers (ChainNear with gaps, ChainFar closed).
    // Q31: the 3D outer islands and their candy towers were removed; they read as flat cut-outs.
    // Everything is unlit, alpha-blended and edge-faded, and stays inside the player camera's 700 m far clip.
    public sealed partial class MayhemMarina
    {
        const float ResortHorizon = 575, ChainNear = 590, ChainFar = 622, ChainHeight = 56;

        // Far layer: the approved painted island chain, all the way round.
        void PaintedHorizon()
        {
            paintedHorizon = CandyFarHorizon.BuildChain(visual, "Marina distant island backdrop", Vector3.up * OceanLevel, 0,
                ChainNear, ChainFar, ChainHeight, 0, extraMeshes, extraMaterials);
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
