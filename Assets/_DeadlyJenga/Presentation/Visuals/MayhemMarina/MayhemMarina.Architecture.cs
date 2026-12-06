using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using F=DeadlyJenga.CandyArt.Marina.MarinaFinish;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina
    {
        // The stone island stops at this angle (degrees around the island, 0 = toward the cinema,
        // 90 = east, -90 = west). Everything from here round through the back and the east is open beach.
        const float EastCut = -55;

        void ShoreAndCourts()
        {
            mesh.ArcSlab(new Vector3(0,-1.6f,4),new Vector2(9,11),new Vector2(24,21),2.8f,-110,EastCut,F.Rock,true,72);
            mesh.ArcSlab(new Vector3(0,1.12f,4),new Vector2(9,11),new Vector2(23.8f,20.8f),.13f,-110,EastCut,F.Stone,true,72);
            // The main deck ends at the back of the cinema; behind it is beach.
            mesh.Box(new Vector3(0,.6f,7.2f),new Vector3(16,1.2f,9.4f),F.Ivory,.28f,true);
            mesh.Box(new Vector3(0,1.22f,7.2f),new Vector3(16,.13f,9.4f),F.Stone,.045f,true);
            mesh.Box(new Vector3(-14,.6f,8),new Vector3(11,1.2f,12),F.Ivory,.4f,true);
            mesh.Box(new Vector3(-14,1.22f,8),new Vector3(11,.13f,12),F.Stone,.04f,true);
            // The arrival circle sits level with the plaza (see MayhemMarina.ArrivalLevel).
            mesh.Disk(new Vector3(-10,-.8f-ArrivalDrop,-8),5.55f,2,F.Rock,true);
            mesh.Disk(new Vector3(-10,ArrivalTop-.13f,-8),5.35f,.13f,F.Stone,true);
            // The wooden rim stays open where the circle meets the plaza, so the floors join flat.
            mesh.ArcSlab(new Vector3(-10,1.34f-ArrivalDrop,-8),Vector2.one*4.9f,Vector2.one*5.3f,.10f,15,31,F.Wood,false,6);
            mesh.ArcSlab(new Vector3(-10,1.34f-ArrivalDrop,-8),Vector2.one*4.9f,Vector2.one*5.3f,.10f,101,250,F.Wood,false,32);

            DockBridge();
            mesh.Box(new Vector3(-8.27f,1.225f,3.15f),new Vector3(1.12f,.12f,2.65f),F.Stone,0,true);
            mesh.Box(new Vector3(0,1.294f,3.1f),new Vector3(15.4f,.007f,1.1f),F.Ivory,.002f);
            TileLines(new Vector3(0,1.292f,7.2f),new Vector2(15,9));
            if (!UseBlenderArt) TileLines(new Vector3(-14,1.292f,7),new Vector2(10,10));
            for(int i=0;i<5;i++)
            {
                float a=i*2.21f;Rock(new Vector3(-10+Mathf.Cos(a)*5.35f,-.05f-ArrivalDrop,-8+Mathf.Sin(a)*5.35f),new Vector3(1.7f,.9f,1.3f),i);
            }
        }
        // Paired survey points run from the outer training deck around the rear of the
        // pavilion, then return along the boutique. Each row is (inland x,z; reef x,z).
        static readonly Vector4[] Coast = {
            new(-20,-2, -20.8f,-2.6f), new(-18.8f,1, -25.4f,-1),
            new(-19,5, -25.9f,4.4f), new(-19,9, -29.3f,8.9f),
            new(-18,13, -27.7f,13.8f), new(-15,13, -26.2f,21.3f),
            new(-12,13, -21.6f,24.5f), new(-9.5f,12, -16.8f,20.9f),
            new(-6,10.5f, -12,19.8f), new(-3,10.5f, -8.5f,24.8f),
            new(0,10.5f, -4.4f,26), new(4,10.5f, 1,21.4f),
            new(7.8f,10, 7.2f,18.9f), new(11,11, 12.3f,20.4f),
            new(15.5f,9, 20.8f,19.8f), new(15.7f,6.7f, 21.8f,12.9f),
            new(15.7f,4, 21.2f,6.4f), new(15.7f,1, 19.8f,1.6f),
            new(15,-1.6f, 18.3f,-3.8f), new(12,-1.6f, 15,-6.3f),
            new(8,-1.9f, 10,-7), new(6.4f,-3.6f, 6.6f,-4.2f)
        };

        static Vector3 BeachPoint(float station, float across)
        {
            int last = Coast.Length - 1;
            int i = Mathf.Min(Mathf.FloorToInt(station), last - 1);
            float t = station - i;
            var a = Coast[Mathf.Max(i-1,0)]; var b = Coast[i];
            var c = Coast[i+1]; var d = Coast[Mathf.Min(i+2,last)];
            var row = .5f * (2*b + (-a+c)*t + (2*a-5*b+4*c-d)*t*t + (-a+3*b-3*c+d)*t*t*t);
            float x = Mathf.Lerp(row.x,row.z,across);
            float z = Mathf.Lerp(row.y,row.w,across);
            float dune = Mathf.SmoothStep(0,1,Mathf.InverseLerp(3.6f,5.2f,station)) *
                (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(10.5f,12,station)));
            float ramp = Mathf.Clamp01(Mathf.Abs(x+12)/3);
            float crest = Mathf.Sin(across*Mathf.PI) * dune * ramp * (.8f+.32f*Mathf.Sin(station*1.9f));
            float shopBank = Mathf.SmoothStep(0,1,Mathf.InverseLerp(11.5f,14,station)) *
                (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(18,20,station)));
            float height = .38f + crest + shopBank * 1.04f * (1-Mathf.SmoothStep(0,1,across/.7f));
            height -= 1.32f * Mathf.SmoothStep(0,1,Mathf.InverseLerp(.62f,1,across));
            if (station >= 11 && station <= 18.9f)
            {
                float back = ShopDoorZ + ShopWidth*.5f + 5.8f;
                float side = EastGlassX + ShopDepth + .4f;
                float dx = Mathf.Max(EastGlassX-x,0,x-side);
                float dz = Mathf.Max(ShopDoorZ-ShopWidth*.5f-z,0,z-back);
                float distance = Mathf.Sqrt(dx*dx+dz*dz);
                float bank = 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.15f,2.15f,distance));
                float endFade = Mathf.Clamp01(station-11)*Mathf.Clamp01(18.9f-station);
                height = Mathf.Lerp(height,CinemaFloor-.16f,bank*endFade);
            }
            return new Vector3(x,height,z);
        }

        void MarshAndBeach()
        {
            const int steps = 6, bands = 10;
            int intervals = (Coast.Length-1)*steps;
            var points = new Vector3[intervals+1,bands+1];
            for (int step = 0; step <= intervals; step++)
                for (int band = 0; band <= bands; band++)
                    points[step,band] = BeachPoint(step/(float)steps,band/(float)bands);
            mesh.BeachSurface(points);
            GroundBeachCarving(points, 4.25f, .59f, 1.04f, 0);
            GroundBeachCarving(points, 6.55f, .60f, .79f, 1);
            GroundBeachCarving(points, 9.8f, .56f, 1.22f, 2);
            Ramp(new Vector3(7.0f, PlazaTop, -4.4f), new Vector3(10.6f, .40f, -4.4f), 3f, false);
            Ramp(new Vector3(-23.0f,1.25f,8.78f),new Vector3(-24.1f,1.25f,8.93f),2.7f,false);
            Ramp(new Vector3(-24.1f,1.25f,8.93f),new Vector3(-25.8f,.36f,9.25f),2.7f,false);
            Ramp(new Vector3(-12f,1.285f,14f),new Vector3(-12f,.40f,17.3f),2.7f,false);
        }

        void BoatDock()
        {
            // Level with the plaza and the arrival circle (see MayhemMarina.ArrivalLevel).
            var down = Vector3.down * DockDrop;
            mesh.Box(new Vector3(-20.8f, 1.12f, -25.0f) + down, new Vector3(6.8f, .24f, 2.8f), F.Wood, .045f, true);
            // Mark the open water edge with a flush contrasting trim.
            mesh.Box(new Vector3(-20.8f,1.244f,-26.27f) + down,new Vector3(6.32f,.014f,.16f),F.DarkWood,.006f);
            for (int i=0;i<9;i++)
                mesh.Box(new Vector3(-23.6f+i*.70f,1.254f,-26.27f) + down,new Vector3(.27f,.012f,.13f),F.Brass,.005f);
            // Four bollards, evenly spaced between the brass strips and fully on the deck
            // (radius .12, so they stay 8 cm inside the water edge and 13 cm inside both ends).
            foreach (var spot in DockBollards)
            {
                var point = new Vector3(spot.x, DockTop, spot.y);
                mesh.Beam(point - Vector3.up * 1.65f, point + Vector3.up * .32f, .12f, F.DarkWood);
                mesh.Disk(point + Vector3.up * .28f, .15f, .065f, F.Brass, false, 14);
            }
        }
        // Bollard centres (x, z). The boarding step lands at x -23.05 to -22.15, between the first two.
        internal static readonly Vector2[] DockBollards = { new(-23.95f, -26.2f), new(-21.85f, -26.2f), new(-19.75f, -26.2f), new(-17.65f, -26.2f) };

        // The baked dock boards stop 4 cm short of the deck's north edge and sit 2.4 cm above it.
        internal const float DockBoardsNorth = -23.645f, DockBoardLift = .024f;
        // Where the bridge's centre line crosses the dock's north edge.
        internal static readonly Vector3 DockBridgeJoint = new(-20f, DockTop, DockBoardsNorth);
        internal static readonly Vector3 DockBridgeCircleEnd = new(-10, ArrivalTop, -12.3f);

        // The bridge leaves the dock through its north edge. Its first planks are cut along that edge,
        // so they meet the dock boards flush (no overlap, no gap) and at the boards' height, and the
        // whole bridge width lands on the dock instead of hanging past its end.
        void DockBridge()
        {
            var along = Vector3.ProjectOnPlane(DockBridgeCircleEnd - DockBridgeJoint, Vector3.up).normalized;
            // Start far enough back that both corners of the square bridge end are on the dock.
            float back = 1.8f * Mathf.Abs(along.x) / along.z + .05f;
            var from = DockBridgeJoint - along * back;
            from.y = DockTop;
            Bridge(from, DockBridgeCircleEnd, 3.6f, 0, false, DockBridgeJoint, Vector3.forward, DockBoardLift);
        }

        // Kept only as named spots (the review camera and the lobby checks use them).
        static readonly Vector3 BeaconWalkStart = new(9.25f, 1.31f, -4.55f);
        static readonly Vector3 BeaconWalkEnd = new(11.5f, 1.285f, 2.6f);

        void DirectionBoard(Vector3 basePosition, Quaternion facing, float width)
        {
            for (int side = -1; side <= 1; side += 2)
                mesh.Box(basePosition + facing * Vector3.right * (side * (width * .5f - .25f)) + Vector3.up * .64f,
                    new Vector3(.14f, 1.28f, .19f), F.DarkWood, .035f, false, facing);
            mesh.Box(basePosition + Vector3.up * 1.35f, new Vector3(width, .64f, .14f), F.Teal, .065f, false, facing);
        }
        void DeckLight(Vector3 foot)
        {
            mesh.Box(foot + Vector3.up * .25f, new Vector3(.17f, .5f, .17f), F.DarkWood, .025f);
            mesh.Box(foot + Vector3.up * .54f, new Vector3(.20f, .12f, .20f), F.Glow, .018f);
            mesh.Box(foot + Vector3.up * .625f, new Vector3(.24f, .05f, .24f), F.Brass, .015f);
        }
        void TileLines(Vector3 center,Vector2 area)
        {
            // The stone finish carries its own recessed 1.55 m joints.
            if (UseBlenderArt) return;
            for(float x=-area.x*.5f+.8f;x<area.x*.5f;x+=1.55f)mesh.Box(center+Vector3.right*x,new Vector3(.013f,.006f,area.y),F.Ivory,.001f);
            for(float z=-area.y*.5f+.7f;z<area.y*.5f;z+=1.55f)mesh.Box(center+Vector3.forward*z+Vector3.up*.002f,new Vector3(area.x,.006f,.013f),F.Ivory,.001f);
        }
        // clipPoint/keep (optional): only bridge on the keep side of that line is drawn, and the railings
        // start there. startLift raises the planks at that line to meet the next floor, fading out by the far end.
        void Bridge(Vector3 from,Vector3 to,float width,float arch,bool rightSideEntry=false,
            Vector3? clipPoint=null,Vector3 keep=default,float startLift=0)
        {
            Vector3 direction=Vector3.ProjectOnPlane(to-from,Vector3.up).normalized,side=Vector3.Cross(Vector3.up,direction);float length=Vector3.Distance(from,to);var q=Quaternion.LookRotation(direction);
            Vector3 P(float t)=>Vector3.Lerp(from,to,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*arch;
            float Keep(Vector3 p)=>clipPoint.HasValue?Vector3.Dot(Vector3.ProjectOnPlane(p-clipPoint.Value,Vector3.up),keep):1;
            // Where a line along the bridge (offset sideways) crosses the clip line, as a fraction of its length.
            float ClipAt(Vector3 offset,float inside=0)
            {
                if(!clipPoint.HasValue)return 0;
                float k0=Keep(from+offset),k1=Keep(to+offset);
                return Mathf.Abs(k1-k0)<1e-4f?0:Mathf.Clamp01((inside-k0)/(k1-k0));
            }
            float joint=ClipAt(Vector3.zero);
            float Lift(float t)=>startLift*Mathf.Clamp01((1-t)/Mathf.Max(.001f,1-joint));
            int planks=Mathf.CeilToInt(length/.29f);
            for(int i=0;i<planks;i++)
            {
                float t=(i+.5f)/planks;var slope=(P(Mathf.Min(1,t+.01f))-P(Mathf.Max(0,t-.01f))).normalized;
                var pose=Quaternion.LookRotation(slope);
                var top=P(t)+Vector3.up*Lift(t);
                var size=new Vector3(width,.14f,length/planks+.009f);
                var corners=new List<Vector3>();
                foreach(var c in new[]{new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)})
                    corners.Add(top+pose*new Vector3(c.x*size.x*.5f,0,c.y*size.z*.5f));
                int inside=corners.Count(c=>Keep(c)>=0);
                if(inside==0)continue;
                if(inside==4)mesh.Box(top-pose*Vector3.up*.07f,size,F.Wood,.018f,false,pose);
                else CutPlank(corners,top,pose,Keep);
                foreach(int sign in new[]{-1,1})
                {
                    var nail=top+side*(sign*(width*.5f-.12f))+Vector3.up*.007f;
                    if(Keep(nail)>.03f)mesh.Ellipsoid(nail,new Vector3(.025f,.008f,.025f),F.Brass,rings:4,sides:8);
                }
            }
            int spans=arch>0?12:1;
            for(int i=0;i<spans;i++)
                mesh.WalkStrip(P(i/(float)spans),P((i+1f)/spans),side*(width*.5f));
            for(int sign=-1;sign<=1;sign+=2)
            {
                if(rightSideEntry && sign==1)
                {
                    // Keep the terrace ramp's entrance open through the bridge railing.
                    var offset=side*(width*.5f+.08f);
                    Rail(P(0)+offset,P(.46f)+offset);
                    Rail(P(.93f)+offset,P(1)+offset);
                    continue;
                }
                // With a clip line, the railing's first post stands 10 cm back from it, on the floor it meets.
                var railOffset = side * (sign * (width * .5f - .10f));
                float first = ClipAt(railOffset, -.10f);
                float last = 1;
                if (clipPoint.HasValue)
                {
                    var railStart = new Vector2(from.x + railOffset.x, from.z + railOffset.z) - ArrivalCircle;
                    var railDirection = new Vector2(direction.x, direction.z);
                    float dot = Vector2.Dot(railStart, railDirection);
                    const float circleRadius = 5.35f;
                    float discriminant = dot * dot - railStart.sqrMagnitude + circleRadius * circleRadius;
                    if (discriminant > 0)
                        last = Mathf.Clamp01((-dot - Mathf.Sqrt(discriminant) - .13f) / length);
                }
                if (last <= first) continue;
                int posts = Mathf.Max(1, Mathf.CeilToInt(length * (last - first) / 2.1f));
                Vector3 RailPoint(float f)
                {
                    float t = Mathf.Lerp(first, last, f);
                    return P(t) + Vector3.up * Lift(t) + railOffset;
                }
                var ropeLow=new List<Vector3>();var ropeHigh=new List<Vector3>();
                for(int i=0;i<=posts;i++)
                {
                    var p = RailPoint(i / (float)posts);
                    Post(p);
                    if(i%2==0 && i<posts)
                    {
                        mesh.Beam(p-Vector3.up*.15f,p-Vector3.up*2.1f,.14f,F.DarkWood);
                        mesh.Box(p+Vector3.up*1.19f,new Vector3(.16f,.07f,.16f),F.Glow,.015f);
                        mesh.Box(p+Vector3.up*1.24f,new Vector3(.21f,.035f,.21f),F.Brass,.014f);
                    }
                    for(int s=0;s<10;s++)
                    {
                        float u=s/10f;if(i==posts&&s>0)break;
                        var r=RailPoint(Mathf.Min(1,(i+u)/posts));float sag=Mathf.Sin(u*Mathf.PI)*.13f;
                        ropeLow.Add(r+Vector3.up*(.55f-sag));ropeHigh.Add(r+Vector3.up*(1.0f-sag));
                    }
                }
                mesh.Tube(ropeLow,.035f,F.Wood,7,true);mesh.Tube(ropeHigh,.045f,F.Wood,7,true);
            }
        }
        // One plank cut by the clip line: its top outline is clipped, then drawn as a solid slab .14 m deep.
        void CutPlank(List<Vector3> corners,Vector3 center,Quaternion pose,System.Func<Vector3,float> keep)
        {
            var top=new List<Vector3>();
            for(int i=0;i<corners.Count;i++)
            {
                Vector3 a=corners[i],b=corners[(i+1)%corners.Count];
                float ka=keep(a),kb=keep(b);
                if(ka>=0)top.Add(a);
                if((ka>=0)!=(kb>=0))top.Add(Vector3.Lerp(a,b,ka/(ka-kb)));
            }
            if(top.Count<3)return;
            Vector3 up=pose*Vector3.up,depth=up*.14f;
            Vector2 Uv(Vector3 p)=>new Vector2(Vector3.Dot(p-center,pose*Vector3.right),Vector3.Dot(p-center,pose*Vector3.forward))*.28f;
            mesh.Polygon(top,top.Select(Uv).ToList(),up,F.Wood);
            mesh.Polygon(top.Select(p=>p-depth).ToList(),top.Select(Uv).ToList(),-up,F.Wood);
            var middle=top.Aggregate(Vector3.zero,(sum,p)=>sum+p)/top.Count;
            for(int i=0;i<top.Count;i++)
            {
                Vector3 a=top[i],b=top[(i+1)%top.Count];
                var outward=Vector3.Cross(b-a,up).normalized;
                if(Vector3.Dot(outward,(a+b)*.5f-middle)<0)outward=-outward;
                float run=Vector3.Distance(a,b);
                mesh.Polygon(new[]{a,b,b-depth,a-depth},new[]{new Vector2(0,0),new Vector2(run,0),new Vector2(run,.14f),new Vector2(0,.14f)},outward,F.Wood);
            }
        }
        void Post(Vector3 p)
        {
            mesh.Box(p+Vector3.up*.48f,new Vector3(.19f,1.03f,.19f),F.Wood,.025f,true);
            mesh.Box(p+Vector3.up*.91f,new Vector3(.27f,.35f,.27f),F.Ivory,.06f);
            mesh.Box(p+Vector3.up*1.1f,new Vector3(.28f,.13f,.28f),F.Purple,.05f);
        }
        void Pavilion()
        {
            // Wooden boardwalk ramps from the plaza up into the cinema.
            // The plaza sits well below the cinema. Two wooden boardwalk ramps climb up either side;
            // the gap between them holds the winners' podium at plaza level (see HallOfFame).
            const float rampLength=3.2f,rampInner=2.0f,rampOuter=5.6f;
            foreach(float side in new[]{-1f,1f})
            {
                float x=side*(rampInner+rampOuter)*.5f;
                Ramp(new Vector3(x,PlazaTop,CinemaFront-rampLength),new Vector3(x,CinemaFloor,CinemaFront),rampOuter-rampInner,false,F.Wood);
                // Dark bamboo siding closes the open space under both long edges of the ramp.
                RampSkirt(side*(rampInner+.04f),-side,CinemaFront-rampLength,CinemaFront);
                RampSkirt(side*(rampOuter-.04f),side,CinemaFront-rampLength,CinemaFront);
            }
            // Masonry face under the cinema front, down to the plaza.
            mesh.Box(new Vector3(0,(PlazaTop-.05f+CinemaFloor-.58f)*.5f,CinemaFront+2.35f),new Vector3(15.8f,CinemaFloor-.58f-PlazaTop+.05f,4.7f),F.Ivory,.06f,true);
            // The arrival circle now meets the plaza flush, so the old stone ramp between them is gone.
            float depth=CinemaBack-CinemaFront;
            float center=(CinemaFront+CinemaBack)*.5f;
            mesh.Box(new Vector3(0,CinemaFloor-.3f,center),new Vector3(15.8f,.6f,depth),F.Stone,0,true);
            TileLines(new Vector3(0,CinemaFloor+.003f,center),new Vector2(15.22f,depth-.45f));
            for(int side=-1;side<=1;side+=2)
            {
                var trim=new Vector3(side*7.64f,CinemaFloor+.004f,center);
                mesh.Box(trim,new Vector3(.16f,.007f,depth-.36f),F.CandyMint,.001f);
                mesh.Box(trim-Vector3.right*(side*.15f),new Vector3(.065f,.007f,depth-.36f),F.Ivory,.001f);
            }
            Rail(new Vector3(-7.78f,CinemaFloor,CinemaFront+.5f),new Vector3(-7.78f,CinemaFloor,2.0f));
            WardrobeConnector();
            var roof=new Vector3(0,5.95f,center);
            mesh.CurvedRoof(roof,17.1f,depth+2.0f,2.08f,F.NetCloth);
            GlassWalls(roof,depth+2.0f);
            // The two-sided last-match board hangs from the roof where the cinema sign used to be
            // (LobbyLastRoundBoard draws its screens on both faces).
            mesh.Box(FameBoard,new Vector3(4.5f,2.4f,.14f),F.Teal,.08f);
            for(int side=-1;side<=1;side+=2)
                mesh.Beam(FameBoard+new Vector3(side*1.8f,1.15f,0),FameBoard+new Vector3(side*1.8f,1.7f,0),.055f,F.Brass);
            for(int side=-1;side<=1;side+=2)
            {
                if (studio != null && side > 0) continue;
                float x=side*7.4f;
                float z=CinemaFront+.45f;
                mesh.Box(new Vector3(x,CinemaFloor+.17f,z),new Vector3(.78f,.34f,.78f),F.Stone,.08f,true);
                var cap = new Vector3(x,6.72f,z);
                var brace = new Vector3(side*6.55f,7.0f,z);
                mesh.Beam(new Vector3(x,CinemaFloor+.22f,z),cap,.18f,F.Wood,true);
                mesh.Beam(new Vector3(x,5.08f,z),brace,.13f,F.Wood);
                if (!UseBlenderArt) Lantern(new Vector3(x,4.4f,z-.35f),.16f);
            }
            GiftShopSignStand();
            if (!UseBlenderArt)
            {
                WindowMarquee("CANDY", ShopDoorZ + 3.55f);
                WindowMarquee("CLOTHES", ShopDoorZ - 3.55f);
            }
            BuildBeachCinema();
            if (!UseBlenderArt)
            {
                Lantern(new Vector3(-3.4f,5.46f,2.6f),.21f);
                Lantern(new Vector3(3.4f,5.46f,2.6f),.21f);
                Lantern(new Vector3(-3.8f,5.35f,8.3f),.22f);
                Lantern(new Vector3(3.8f,5.35f,8.3f),.22f);
            }
        }
        void WindowMarquee(string word, float z)
        {
            // Five columns of seven diodes per glyph. The letters share a single emissive batch.
            const string alphabet = "ACDEHLNOSTY";
            string[] columns = { "7E1111117E","3E41414122","7F4141221C","7F49494941",
                "7F0808087F","7F40404040","7F0204087F","3E4141413E","2649494932",
                "01017F0101","0304780403" };
            const float pitch = .054f;
            float width = (word.Length * 6 - 1) * pitch;
            foreach (float offset in new[] {-width*.35f,width*.35f})
                mesh.Box(new Vector3(7.51f,5.50f,z+offset),new Vector3(.42f,.12f,.10f),F.Metal);
            mesh.Box(new Vector3(7.29f,5.50f,z),new Vector3(.09f,.54f,width+.24f),F.Metal,.035f);
            for (int letter=0; letter<word.Length; letter++)
            {
                string glyph = columns[alphabet.IndexOf(word[letter])];
                for (int col=0; col<5; col++)
                {
                    int bits = System.Convert.ToInt32(glyph.Substring(col*2,2),16);
                    for (int row=0; row<7; row++)
                        if ((bits & (1<<row)) != 0)
                            mesh.Box(new Vector3(7.235f,5.50f+(3-row)*pitch,
                                z+width*.5f-(letter*6+col+.5f)*pitch),new Vector3(.018f,.043f,.043f),F.BlueLed);
                }
            }
        }

        public const string ComingSoonTitle = "COMING\nSOON";
        public const string ComingSoonNote = "Accepting large unsolicited cash donations,\nloan forgiveness, and employment";
        // Scale a sign so it fits inside width x height metres.
        static void FitSign(TextMesh label,float width,float height)
        {
            var bounds=label.GetComponent<MeshRenderer>().localBounds;
            label.transform.localScale=Vector3.one*Mathf.Min(width/Mathf.Max(.001f,bounds.size.x),height/Mathf.Max(.001f,bounds.size.y));
        }
        void GiftShopSignStand()
        {
            var foot = new Vector3(6.85f,CinemaFloor,ShopDoorZ+2.15f);
            var turn = Quaternion.Euler(0,62,0);
            Vector3 At(float x,float y,float z) => foot + turn*new Vector3(x,y,z);
            foreach (int side in new[] {-1,1})
            {
                // Both leaves meet at the hinge, with their reading faces tilted skyward.
                var facing = turn * Quaternion.Euler(0,side<0 ? 180 : 0,0) * Quaternion.Euler(13,0,0);
                var center = At(0,.67f,-side*.15f);
                Vector3 Face(float x,float y,float z) => center + facing*new Vector3(x,y,z);
                mesh.Box(center,new Vector3(.94f,.91f,.055f),F.Wood,.035f,true,facing);
                mesh.Box(Face(0,0,-.036f),new Vector3(.84f,.80f,.025f),F.Teal,.018f,false,facing);
                // Q66: bold COMING SOON on two lines, a brass rule, then a smaller plain two-line note.
                mesh.Box(Face(0,-.07f,-.053f),new Vector3(.6f,.013f,.008f),F.Brass,0,false,facing);
                FitSign(Sign(ComingSoonTitle,Face(0,.17f,-.056f),.1f,Color.white,facing.eulerAngles),.56f,.34f);
                var note=Sign(ComingSoonNote,Face(0,-.22f,-.056f),.1f,Color.white,facing.eulerAngles);
                note.fontStyle=FontStyle.Normal;
                FitSign(note,.76f,.2f);
                foreach (float x in new[]{-.44f,.44f})
                    mesh.Beam(At(x,.025f,-side*.30f),At(x,1.20f,0),.032f,F.Wood,true);
            }
            mesh.Beam(At(-.50f,1.20f,0),At(.50f,1.20f,0),.035f,F.Brass);
            foreach (float x in new[]{-.44f,.44f})
                mesh.Beam(At(x,.32f,-.22f),At(x,.32f,.22f),.014f,F.Brass);
        }
        // The gift shop sits on the south end of the cinema's east side, inside the roofed part:
        // its porch starts at the cinema front. The wardrobe stage is north of its door.
        const float ShopDoorZ = CinemaFront + ShopWidth * .5f + .3f, EastGlassX = 7.85f, BackGlassZ = 11.65f, ShopDoorHalf = 1.3f;

        // Glass walling around the cinema: tall panes in wooden frames, cut to meet the curved roof.
        // Behind the terminals it runs the full width; on the east side it leaves a doorway into the shop.
        void GlassWalls(Vector3 roof,float roofDepth)
        {
            float Top(Vector3 p)=>MarinaMesh.CurvedRoofHeight(roof,17.1f,roofDepth,2.08f,p.x,p.z)-.2f;
            float floor=CinemaFloor+.25f;
            GlassRun(new Vector3(-7.9f,0,BackGlassZ),new Vector3(EastGlassX,0,BackGlassZ),floor,Top,true,F.TerminalGlass);
            if (studio != null)
            {
                GlassRun(new Vector3(EastGlassX,0,CinemaFront+.05f),new Vector3(EastGlassX,0,ShopDoorZ-ShopWidth*.5f),floor,Top,true);
                GlassRun(new Vector3(EastGlassX,0,ShopDoorZ+ShopWidth*.5f),new Vector3(EastGlassX,0,BackGlassZ),floor,Top,true);
                return;
            }
            GlassRun(new Vector3(EastGlassX,0,CinemaFront+.05f),new Vector3(EastGlassX,0,ShopDoorZ-ShopDoorHalf),floor,Top,true);
            GlassRun(new Vector3(EastGlassX,0,ShopDoorZ+ShopDoorHalf),new Vector3(EastGlassX,0,BackGlassZ),floor,Top,true);
            GlassRun(new Vector3(EastGlassX,0,ShopDoorZ-ShopDoorHalf),new Vector3(EastGlassX,0,ShopDoorZ+ShopDoorHalf),CinemaFloor+3.1f,Top,false);
            // The porch between the lobby and the shop front is closed at both ends with the same glass,
            // and along its open side south of the cinema.
            float shopFront=EastGlassX+.05f+ShopPorch;
            float porchSouth=ShopDoorZ-(ShopWidth*.5f+.3f);
            if(porchSouth<CinemaFront)
                GlassRun(new Vector3(EastGlassX,0,porchSouth),new Vector3(EastGlassX,0,CinemaFront+.05f),floor,_=>CinemaFloor+ShopWall,true);
            foreach(float side in new[]{-1f,1f})
            {
                float z=ShopDoorZ+side*(ShopWidth*.5f+.3f);
                GlassRun(new Vector3(EastGlassX,0,z),new Vector3(shopFront,0,z),floor,_=>CinemaFloor+ShopWall,true);
            }
        }
        void GlassRun(Vector3 from,Vector3 to,float bottom,System.Func<Vector3,float> top,bool sill,F glazing=F.Glass)
        {
            from.y=to.y=0;float length=Vector3.Distance(from,to);
            if(length<.2f)return;
            int panes=Mathf.Max(1,Mathf.RoundToInt(length/1.6f));
            Vector3 At(float t,float y){var p=Vector3.Lerp(from,to,t);p.y=y;return p;}
            float Top(float t)=>top(Vector3.Lerp(from,to,t));
            if(sill)mesh.Box(At(.5f,CinemaFloor+.125f),new Vector3(.3f,.25f,length),F.DarkWood,.04f,true,Quaternion.LookRotation(to-from));
            else mesh.Box(At(.5f,bottom),new Vector3(.16f,.12f,length),F.Wood,.03f,false,Quaternion.LookRotation(to-from));
            const int steps=4;
            for(int i=0;i<panes*steps;i++)
            {
                float a=i/(float)(panes*steps),b=(i+1)/(float)(panes*steps);
                mesh.Pane(At(a,bottom),At(b,bottom),At(a,Top(a)),At(b,Top(b)),glazing,true);
            }
            for(int i=0;i<=panes;i++){float t=i/(float)panes;mesh.Beam(At(t,bottom),At(t,Top(t)+.1f),.055f,F.Wood);}
            var cap=new List<Vector3>();
            for(int i=0;i<=24;i++){float t=i/24f;cap.Add(At(t,Top(t)));}
            mesh.Tube(cap,.06f,F.Wood,8);
        }

        // Seaside Souvenirs opens straight off the cinema's east side, level with its floor, on a stone base
        // down to the beach (the base also carries the hero suit vault's housing).
        void GiftShopWing()
        {
            var floor=new Vector3(EastGlassX+.05f+ShopPorch+ShopDepth*.5f,CinemaFloor,ShopDoorZ);
            if (studio != null) floor.x = EastGlassX + ShopDepth * .5f;
            float x0=EastGlassX-.25f,x1=floor.x+ShopDepth*.5f+.4f,z0=ShopDoorZ-ShopWidth*.5f-.5f,z1=ShopDoorZ+ShopWidth*.5f+5.8f;
            mesh.Box(new Vector3((x0+x1)*.5f,(CinemaFloor-.01f+.3f)*.5f,(z0+z1)*.5f),new Vector3(x1-x0,CinemaFloor-.01f-.3f,z1-z0),F.Stone,.06f,true);
            if (studio != null)
                StudioShop(floor);
            else
                GiftShop(floor,90);
        }
        // Where the hanging projector used to be. It read as floating in the headset (Q38), so the
        // screen now stands on its own; checks use this point to make sure nothing is left there.
        public static readonly Vector3 RemovedProjectorSpot = new(-1.35f,5.49f,5.75f);

        void BuildBeachCinema()
        {
            const float s = CinemaScale;
            mesh.Box(FitCinema(new Vector3(0,3.85f,11.16f)),CinemaFrameSize,F.CandyGrape,.13f*s);
            mesh.Box(FitCinema(new Vector3(0,3.85f,10.99f)),new Vector3(7.25f,3.28f,.09f)*s,F.CreamFabric,.026f*s);
            mesh.Beam(FitCinema(new Vector3(-3.80f,5.55f,10.99f)),FitCinema(new Vector3(3.80f,5.55f,10.99f)),.13f*s,F.Metal);
            mesh.Beam(FitCinema(new Vector3(-3.69f,2.18f,10.99f)),FitCinema(new Vector3(3.69f,2.18f,10.99f)),.075f*s,F.DarkWood);
            for (int side=-1;side<=1;side+=2)
            {
                float x=side*3.61f;
                mesh.Beam(FitCinema(new Vector3(x,5.57f,11.00f)),FitCinema(new Vector3(x,6.12f,11.00f)),.024f*s,F.Brass);
                mesh.Ellipsoid(FitCinema(new Vector3(side*3.82f,5.55f,10.99f)),new Vector3(.13f,.145f,.145f)*s,F.Brass);
            }

            CandyRainbow(FitCinema(new Vector3(0,5.46f,10.82f)),.41f*s);
            BuildCandyCabinet(false);
            BuildCandyCabinet(true);
        }
        void CandyRainbow(Vector3 origin,float width)
        {
            for(int band=0;band<3;band++)
            {
                var path=new List<Vector3>();
                float scale=1-band*.19f;
                for(int i=0;i<=18;i++)
                {
                    float angle=Mathf.PI*i/18;
                    path.Add(origin+new Vector3(Mathf.Cos(angle)*width,Mathf.Sin(angle)*width*.49f,0)*scale);
                }
                mesh.Tube(path,width*.055f,band==0?F.CandyCoral:band==1?F.Glow:F.CandyMint,8);
            }
        }
        void BuildCandyCabinet(bool host)
        {
            float x=host?4.87f:-4.87f;
            var color=host?F.CandyMint:F.CandyLilac;
            // The display plane and lobby-owned collision envelope stay fixed.
            mesh.Box(new Vector3(x,3.13f,11.20f),new Vector3(2.08f,2.52f,.88f),F.CandyCream,.24f);
            mesh.Box(new Vector3(x,1.98f,11.13f),new Vector3(2.18f,.24f,1.02f),F.CandyGrape,.09f);
            mesh.Box(new Vector3(x,2.10f,11.10f),new Vector3(2.12f,.11f,.98f),color,.045f);
            mesh.Box(new Vector3(x,2.13f,10.61f),new Vector3(1.78f,.035f,.035f),F.Glow,.012f);

            // A deep hood, layered bezel and sculpted side cheeks read as one console.
            mesh.Box(new Vector3(x,3.30f,10.94f),new Vector3(2.09f,1.99f,.61f),color,.22f);
            mesh.Box(new Vector3(x,3.28f,10.64f),new Vector3(1.91f,1.79f,.17f),F.CandyCream,.085f);
            mesh.Box(new Vector3(x,3.28f,10.60f),new Vector3(1.77f,1.65f,.12f),F.CandyGrape,.065f);
            for(int side=-1;side<=1;side+=2)
            {
                mesh.Box(new Vector3(x+side*.99f,3.22f,11.03f),new Vector3(.18f,2.12f,.86f),color,.08f);
                mesh.Box(new Vector3(x+side*1.035f,3.21f,11.18f),new Vector3(.075f,1.62f,.45f),F.CandyCream,.035f);
                mesh.Box(new Vector3(x+side*.973f,3.27f,10.565f),new Vector3(.035f,1.45f,.03f),F.Glow,.012f);
                for(int vent=0;vent<4;vent++)
                    mesh.Box(new Vector3(x+side*1.078f,2.62f+vent*.12f,11.19f),new Vector3(.014f,.045f,.26f),F.CandyGrape,.006f);
            }
            mesh.Box(new Vector3(x,4.30f,11.00f),new Vector3(2.16f,.42f,.91f),color,.18f);
            mesh.Box(new Vector3(x,4.32f,10.56f),new Vector3(1.78f,.20f,.08f),F.CandyGrape,.075f);
            mesh.Box(new Vector3(x,4.32f,10.513f),new Vector3(1.43f,.046f,.022f),F.Glow,.018f);
            CandyRainbow(new Vector3(x,4.53f,10.77f),.40f);

            // A quiet recessed apron replaces the old fake keyboard/button clutter.
            mesh.Box(new Vector3(x,2.28f,10.87f),new Vector3(1.89f,.32f,.36f),F.CandyGrape,.075f);
            mesh.Box(new Vector3(x,2.36f,10.76f),new Vector3(2.10f,.15f,.64f),F.CandyCream,.065f);
            mesh.Box(new Vector3(x,2.30f,10.444f),new Vector3(1.84f,.06f,.035f),color,.018f);
            for(int side=-1;side<=1;side+=2)
                for(int vent=0;vent<5;vent++)
                    mesh.Box(new Vector3(x+side*.60f+(vent-2)*.065f,2.26f,10.681f),new Vector3(.022f,.105f,.018f),color,.008f);
            mesh.Box(new Vector3(x,2.26f,10.676f),new Vector3(.40f,.10f,.025f),F.CandyCream,.038f);
        }
        void WardrobeConnector()
        {
            var from=new Vector3(-10,1.285f,7.6f);
            var to=new Vector3(-7.9f,CinemaFloor,7.6f);
            var rotation=Quaternion.LookRotation((to-from).normalized);
            // Offset along the slab normal, so its top meets both existing flat landings exactly.
            mesh.Box((from+to)*.5f-rotation*Vector3.up*.11f,new Vector3(3.2f,.22f,Vector3.Distance(from,to)),F.Stone,0,true,rotation);
        }
        // The deck beside the plaza (behind the wardrobe) is a small crate course for trying out
        // climbing and jumping. Crates are fixed in place: solid art, no physics.
        // Routes stay clear: the cinema connector (z 7.6) and the ramp down to the back beach (x -12).
        void GardenLounge()
        {
            // No potted plants here any more (Q47).
            BuildTrainingCourse();
        }

        void Portal(Vector3 center,float width,float height,float depth,bool wardrobePassage=false)
        {
            float half=width*.5f;
            for(int side=-1;side<=1;side+=2)
            {
                if(side<0||!wardrobePassage)
                    mesh.Box(center+new Vector3(side*(half-.5f),height*.42f,0),new Vector3(1.05f,height*.85f,depth),F.Ivory,.4f,true);
            }
            var arch=new List<Vector3>();
            for(int i=0;i<=40;i++){float a=Mathf.PI-i*Mathf.PI/40;arch.Add(center+new Vector3(Mathf.Cos(a)*(half-.45f),height*.59f+Mathf.Sin(a)*height*.35f,-depth*.5f));}
            mesh.Tube(arch,.53f,F.Ivory,16,true);
            mesh.CurvedRoof(center+new Vector3(0,height*.57f,0),width,depth,height*.35f,F.Ivory);
        }
        // A curved bank of seating on the arrival island.
        void ArrivalSeating()
        {
            for(int i=0;i<3;i++)
            {
                float angle=Mathf.Lerp(130,205,i/2f)*Mathf.Deg2Rad;var p=new Vector3(-10+Mathf.Cos(angle)*4.0f,ArrivalTop,-8+Mathf.Sin(angle)*4.0f);
                Sofa(p,1.35f,Quaternion.Euler(0,90-angle*Mathf.Rad2Deg,0));
            }
        }
        void Sofa(Vector3 p,float width,Quaternion q)
        {
            void B(Vector3 d,Vector3 s,F color,float bevel=.10f,bool solid=false)=>mesh.Box(p+q*d,s,color,bevel,solid,q);
            B(new Vector3(0,.25f,0),new Vector3(width,.5f,1.25f),F.Wood,.15f,true);
            B(new Vector3(0,.60f,0),new Vector3(width-.24f,.27f,1.0f),F.CreamFabric,.10f,true);
            B(new Vector3(0,1.05f,.48f),new Vector3(width-.12f,.78f,.27f),F.CreamFabric,.11f,true);
            for(int side=-1;side<=1;side+=2)B(new Vector3(side*(width*.5f-.10f),.65f,0),new Vector3(.22f,.58f,1.25f),F.Wood,.08f,true);
            int cushions=Mathf.Max(1,Mathf.RoundToInt(width/1.4f));
            for(int i=0;i<cushions;i++)
            {
                float x=(i-(cushions-1)*.5f)*1.05f;
                mesh.Box(p+q*new Vector3(x,.95f,.25f),new Vector3(.62f,.6f,.20f),i%2==0?F.MintFabric:F.CoralFabric,.12f,false,q*Quaternion.Euler(-12,0,6));
            }
        }
        void Table(Vector3 p,float radius)
        {
            mesh.Disk(p+Vector3.up*.08f,radius*.63f,.45f,F.Wood,true,28);mesh.Disk(p+Vector3.up*.53f,radius,.15f,F.Wood,true,40);
            for(int i=0;i<3;i++)
            {
                float a=i*Mathf.PI*2/3;var c=p+new Vector3(Mathf.Cos(a)*radius*.5f,.68f,Mathf.Sin(a)*radius*.5f);
                mesh.Disk(c,.1f,.16f,F.Ivory,false,12);
            }
        }
        void Ramp(Vector3 from,Vector3 to,float width,bool guarded=true,F finish=F.Stone)
        {
            var slope=(to-from).normalized;var rotation=Quaternion.LookRotation(slope);
            float length=Vector3.Distance(from,to);
            mesh.Box((from+to)*.5f-rotation*Vector3.up*.11f,new Vector3(width,.22f,length),finish,0,false,rotation);
            // A wooden ramp gets dark seams between its boards.
            if(finish==F.Wood)
                for(float d=.3f;d<length-.05f;d+=.3f)
                    mesh.Box(from+slope*d+rotation*Vector3.up*.002f,new Vector3(width-.04f,.006f,.02f),F.DarkWood,.002f,false,rotation);
            mesh.WalkStrip(from,to,Vector3.Cross(Vector3.up,slope).normalized*(width*.5f));
            if(!guarded)return;
            Vector3 side=Vector3.Cross(Vector3.up,slope).normalized*(width*.5f+.12f);Rail(from-side,to-side);Rail(from+side,to+side);
        }
        // Bamboo siding under one long edge of a plaza-to-cinema ramp, from the plaza floor up to the ramp.
        // A dark backing panel (also solid, so nobody walks under the ramp) sits behind upright canes.
        // x: the edge, just inside the ramp; outward: +1 or -1 (which way the siding faces).
        void RampSkirt(float x,float outward,float lowZ,float highZ)
        {
            float floor=PlazaTop-.02f;
            float Top(float z)=>Mathf.Lerp(PlazaTop,CinemaFloor,Mathf.InverseLerp(lowZ,highZ,z))-.05f;
            mesh.Pane(new Vector3(x,floor,highZ),new Vector3(x,floor,lowZ),new Vector3(x,Top(highZ),highZ),new Vector3(x,floor+.004f,lowZ),F.DarkWood,true);
            float cane=x+outward*.035f;
            for(float z=lowZ+.16f;z<highZ-.03f;z+=.085f)
            {
                if(Top(z)-floor<.07f)continue;
                mesh.Tube(new[]{new Vector3(cane,floor,z),new Vector3(cane,Top(z),z)},.04f,F.DarkWood,6);
            }
            // Two lashing rails tie the canes together: one along the floor, one under the ramp edge.
            float rail=x+outward*.08f;
            mesh.Beam(new Vector3(rail,floor+.07f,lowZ+.45f),new Vector3(rail,floor+.07f,highZ),.03f,F.DarkWood);
            mesh.Beam(new Vector3(rail,Top(lowZ+.9f)-.06f,lowZ+.9f),new Vector3(rail,Top(highZ)-.06f,highZ),.03f,F.DarkWood);
        }
        void Rail(Vector3 from,Vector3 to)
        {
            int count=Mathf.CeilToInt(Vector3.Distance(from,to)/1.75f);
            for(int i=0;i<=count;i++)Post(Vector3.Lerp(from,to,i/(float)count));
            mesh.Beam(from+Vector3.up*.58f,to+Vector3.up*.58f,.035f,F.Wood);
            mesh.Beam(from+Vector3.up*1.03f,to+Vector3.up*1.03f,.065f,F.Wood,true);
        }
    }
}
