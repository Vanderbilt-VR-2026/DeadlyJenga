using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using F=DeadlyJenga.CandyArt.Marina.MarinaFinish;

namespace DeadlyJenga.CandyArt.Marina
{
    // Showtime Plaza leads into the covered cinema and out to the waterfront.
    public sealed partial class MayhemMarina
    {
        const float PlazaTop = .71f;

        // Open arcs (degrees, 0 = toward the cinema) where the plaza meets other decks.
        static readonly Vector2[] PlazaOpenings = { new(-35, 35), new(88, 112), new(-135, -77) };

        static Vector3 OnPlaza(float degrees, float radius, float height = 0)
        {
            float a = degrees * Mathf.Deg2Rad;
            return PlazaCenter + new Vector3(Mathf.Sin(a) * radius, height, Mathf.Cos(a) * radius);
        }

        static bool PlazaEdgeOpen(float degrees)
        {
            foreach (var open in PlazaOpenings)
                if (degrees >= open.x && degrees <= open.y) return true;
            return false;
        }

        void CruiseShips()
        {
            var fleet = new GameObject("Marina cruise ships");
            fleet.transform.SetParent(visual, false);
            fleet.AddComponent<MarinaCruiseShips>().Build(visual.Find("Marina ocean"), OceanLevel);
            var sea = new GameObject("Marina sea life");
            sea.transform.SetParent(visual, false);
            sea.transform.localPosition = Vector3.up * OceanLevel;
            // Q29: dolphins and the whale surface 90-145 m out (they were 130-235 m, too far to see or hear).
            sea.AddComponent<CandySeaLife>().Build(90, 115, true, visual.Find("Marina ocean"));
        }

        void ShowtimePlaza()
        {
            var floor = new Vector3(PlazaCenter.x, PlazaTop, PlazaCenter.z);
            // Rock footing and a single flat stone deck, flush within the capsule step with its neighbours.
            mesh.Disk(floor + Vector3.down * 2.2f, PlazaRadius + .3f, 2.07f, F.Rock, true, 72);
            mesh.Disk(floor + Vector3.down * .13f, PlazaRadius, .13f, F.Stone, true, 72);

            // Flush inlays: a candy-tile mosaic medallion and a brass ring (art only, no collision).
            var mosaic = floor + Vector3.back * 3.85f;
            mesh.Disk(mosaic, 1.15f, .010f, F.CandyCream, false, 48);
            F[] tiles = { F.CandyMint, F.CandyCoral, F.CandyLilac, F.CandyCream };
            for (int ring = 0; ring < 3; ring++)
            {
                float inner = 1.38f + ring * .38f, outer = inner + .32f;
                int count = 16 + ring * 8;
                for (int i = 0; i < count; i++)
                {
                    float from = i * 360f / count + 1.2f, to = (i + 1) * 360f / count - 1.2f;
                    mesh.ArcSlab(mosaic, Vector2.one * inner, Vector2.one * outer, .010f, from, to, tiles[(i + ring) % tiles.Length], false, 3);
                }
            }
            // A five-pointed candy star at the very centre.
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f;
                var ray = Quaternion.Euler(0, a, 0) * Vector3.forward * .4f;
                mesh.Box(mosaic + ray + Vector3.up * .016f, new Vector3(.29f, .004f, .80f), F.CandyCoral, .002f, false, Quaternion.Euler(0, a, 0));
            }
            mesh.ArcSlab(mosaic, Vector2.one * 1.15f, Vector2.one * 1.26f, .010f, 0, 360, F.Brass, false, 48);
            mesh.ArcSlab(floor, Vector2.one * (PlazaRadius - .62f), Vector2.one * (PlazaRadius - .48f), .008f, 0, 360, F.Brass, false, 72);

            // Rounded masonry copings only where the plaza meets open water.
            for (int i = 0; i < 64; i++)
            {
                float a = -180 + i * 5.625f;
                if (PlazaEdgeOpen(a)) continue;
                var p = OnPlaza(a, PlazaRadius - .18f, PlazaTop - PlazaCenter.y + .08f);
                mesh.Box(p, new Vector3(.86f, .2f, .42f), F.Ivory, .07f, false, Quaternion.Euler(0, a + 90, 0));
            }
            // Low lanterns ring the plaza edge so it reads as a stage at every time of day.
            foreach (float angle in new[] { -160f, 140f, 180f })
                DeckLight(OnPlaza(angle, PlazaRadius - .55f, PlazaTop - PlazaCenter.y));
        }

        // Q45/Q46: the clothing rack and the gift-shop surfboards moved together from the shop's south
        // window to its north end, against the solid front wall past the left window.
        public static readonly Vector3 BeachGearShift = new(0, 0, 10.6f);
        // Where the clothing rack stands (its base centre), the spot it had before Q45/Q46.
        public static Vector3 RackCenter => new Vector3(Wardrobe.x, CinemaFloor, Wardrobe.z) + StyleStageTurn * new Vector3(2.35f, 0, 1.15f);

        void StyleStage()
        {
            var turn = StyleStageTurn;
            Vector3 At(float x, float y, float z) => new Vector3(Wardrobe.x, CinemaFloor, Wardrobe.z) + turn * new Vector3(x, y, z);

            // The stone transition is shared by the visible rim and its walking surface.
            const float diskRadius = .79f, bevelRadius = .98f, deckHeight = .10f;
            mesh.Disk(At(0, 0, 0), diskRadius, deckHeight, F.Stone, true, 48);
            mesh.BeveledStepEdge(At(0, 0, 0), diskRadius, bevelRadius, deckHeight, F.Stone);
            mesh.ArcSlab(At(0, .002f, 0), Vector2.one * bevelRadius, Vector2.one * 1.01f, .004f,
                0, 360, F.Glow, false, 48);
            mesh.ArcSlab(At(0, .10f, 0), Vector2.one * .68f, Vector2.one * .71f, .008f, 0, 360, F.Brass, false, 48);

            Vector3 Mirror(float x,float y,float z) => StyleMirror + StyleMirrorFacing * new Vector3(x,y,z);
            mesh.Ellipsoid(Mirror(0,0,.045f),new Vector3(.48f,.99f,.035f),F.DarkWood,StyleMirrorFacing,12,40);
            var bezel = new List<Vector3>();
            for (int i=0; i<=64; i++)
            {
                float angle=i*Mathf.PI/32;
                bezel.Add(Mirror(.47f*Mathf.Cos(angle),.98f*Mathf.Sin(angle),.002f));
            }
            mesh.Tube(bezel,.035f,F.Brass,10);
            foreach (float side in new[] {-1f,1f})
            {
                var hinge = Mirror(side*.26f,.18f,.08f);
                var heel = new Vector3(StyleMirror.x+.48f,CinemaFloor+.025f,StyleMirror.z+side*.29f);
                var toe = new Vector3(StyleMirror.x-.14f,CinemaFloor+.025f,heel.z);
                mesh.Beam(hinge,heel,.025f,F.Brass,true);
                mesh.Beam(Mirror(side*.25f,-.78f,.035f),toe,.028f,F.DarkWood,true);
                mesh.Beam(heel,toe,.016f,F.Brass);
            }

            // Keep the cabinet and clothing rack on opposite sides of the mirror.
            {
                // Q104: the rack is back at its original spot beside the style stage. Only the gift-shop
                // surfboards still use BeachGearShift (Q45/Q46 had moved the rack with them).
                var rack = turn * Quaternion.Euler(0, -38, 0);
                Vector3 R(float x, float y, float z) => RackCenter + rack * new Vector3(x, y, z);
                // Same display style as the gift shop: bodies hang side-on from the rod on white
                // lollipop sticks, and the hats sit on real player heads on short upright sticks.
                const float rod = 2.4f, shelf = 2.78f;
                mesh.Beam(R(-.75f, 0, 0), R(-.75f, shelf, 0), .045f, F.Brass, true);
                mesh.Beam(R(.75f, 0, 0), R(.75f, shelf, 0), .045f, F.Brass, true);
                mesh.Beam(R(-.78f, rod, 0), R(.78f, rod, 0), .03f, F.Brass);
                mesh.Box(R(0, .08f, 0), new Vector3(1.7f, .16f, .55f), F.DarkWood, .05f, false, rack);
                for (int j = 0; j < 4; j++)
                {
                    float x = (j - 1.5f) * .37f;
                    mesh.Beam(R(x, rod - .41f, 0), R(x, rod, 0), .014f, F.Ivory);
                    mesh.Ellipsoid(R(x, rod + .03f, 0), Vector3.one * .035f, F.Ivory, null, 7, 12);
                    Mannequins.Create(visual, R(x, rod - 1.85f, 0), rack * Quaternion.Euler(0, 90, 0), rackLooks[j], rackColors[j], MannequinPose.Hanging);
                }
                mesh.Box(R(0, shelf, .05f), new Vector3(1.67f, .05f, .5f), F.Wood, .015f, false, rack);
                for (int j = 0; j < 3; j++)
                {
                    var foot = R((j - 1) * .52f, shelf + .025f, .05f);
                    mesh.Disk(foot, .09f, .03f, F.Brass, false, 24);
                    mesh.Beam(foot + Vector3.up * .025f, foot + Vector3.up * .3f, .014f, F.Ivory);
                    Mannequins.Create(visual, foot + Vector3.up * .055f, rack * Quaternion.Euler(0, 180, 0), hatLooks[j + 3], hatColors[j + 3], MannequinPose.Head);
                }
            }

            // The wardrobe tablet on its stand: a weighted base, a brass pole and a tilted tablet in a dark case.
            var standFoot = new Vector3(StyleScreen.x, CinemaFloor, StyleScreen.z);
            mesh.Disk(standFoot, .24f, .04f, F.Metal, false, 24);
            mesh.Beam(standFoot + Vector3.up * .04f, StyleScreen + Vector3.down * .2f, .028f, F.Brass, true);
            mesh.Box(StyleScreen + Vector3.down * .2f, new Vector3(.12f, .06f, .12f), F.Metal, .02f);
            var tablet = StyleScreen + StyleTabletFacing * Vector3.forward * .028f;
            mesh.Box(tablet, new Vector3(.7f, .55f, .04f), F.DarkWood, .03f, false, StyleTabletFacing);
            mesh.Box(tablet + StyleTabletFacing * new Vector3(0, -.24f, -.022f), new Vector3(.08f, .012f, .004f), F.Glow, .002f, false, StyleTabletFacing);
            Accent("Style stage", At(0, 3.2f, .4f), new Color(1, .85f, .72f), 5.2f, 5.5f);
        }

        void HallOfFame()
        {
            var turn = FameTurn;

            // Winners' steps in front of the board. Solid, so players can hop up for a victory pose.
            // On each one a round piston head pivots back and forth, carrying the winner's statue and
            // three pop-up spotlights that light it (see MarinaFamePiston).
            // Each step is solid polished metal (gold, silver, reddish bronze) with its rank engraved
            // into a plate on the front face, toward the plaza.
            for (int i = 0; i < FameSteps.Length; i++)
            {
                var step = FameSteps[i];
                var top = FamePodium + turn * step;
                var metal = MarinaPodium.Metals[i];
                mesh.Box(top - Vector3.up * (step.y * .5f), new Vector3(1.1f, step.y, 1.0f), metal, .09f, true, turn);
                var front = turn * Vector3.back;
                MarinaPodium.Plate(mesh, top - Vector3.up * (step.y * .5f) + front * .5f, front, metal, MarinaPodium.Labels[i]);
                mesh.ArcSlab(top, Vector2.one * .49f, Vector2.one * .53f, .015f, 0, 360, F.Glow, false, 40);
                // The circular footprint is unchanged as the decorative piston turns.
                mesh.SolidDisk(top, MarinaFamePiston.Radius, FameStepCap);
                MarinaFamePiston.Build(visual, i, top, turn, metal);
            }
            Accent("Recent match", FamePodium + turn * new Vector3(0, 3.1f, -1.8f), new Color(1, .74f, .50f), 3.8f, 5.4f);
        }
    }
}
