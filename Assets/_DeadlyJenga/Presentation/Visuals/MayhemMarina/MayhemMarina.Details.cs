using System.Collections.Generic;
using UnityEngine;
using F=DeadlyJenga.CandyArt.Marina.MarinaFinish;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina
    {
        // Q44: two palms used to stand in the stone ledge behind the training course. They now stand on
        // the sand either side of the west beach ramp. Values are (beach station, across the beach).
        public static readonly Vector2 WestRampSouthPalm = new(2.5f, .60f), WestRampNorthPalm = new(3.45f, .55f);
        public static Vector3 PalmFoot(Vector2 spot) => BeachPoint(spot.x, spot.y);

        void Planting()
        {
            // Rock shelves break up the two ends of the north cove. No bushes or potted plants (Q47/Q48).
            foreach (float head in new[] { 1.5f, 5.4f, 9.8f, 14.4f, 18.7f })
                for (int i=0; i<4; i++)
                {
                    var p = BeachPoint(head+i*.22f,.72f+.06f*(i%3));
                    Rock(p-Vector3.up*.22f,new Vector3(.72f+i*.15f,.52f+i*.13f,.95f),i+(int)(head*11),true);
                }
            Palm(BeachPoint(3.8f,.50f),6.8f,.65f,0);
            // West beach, just north of the beach ramp: on sand, clear of the stone ledge (Q44).
            Palm(BeachPoint(WestRampNorthPalm.x,WestRampNorthPalm.y),4.6f,-.4f,7);
            float[] groves = { WestRampSouthPalm.x, 4.8f, 5.5f, 6.1f, 8.8f, 9.5f, 10.3f, 12.3f, 15.1f, 18.9f };
            for (int i=0; i<groves.Length; i++)
            {
                float station=groves[i];
                bool besideCarving = i == 3 || i == 5;
                // The first one stands on the sand just south of the west beach ramp (Q44).
                var p=BeachPoint(station,i==0 ? WestRampSouthPalm.y : besideCarving ? .09f : .41f+.09f*(i%3));
                if(Mathf.Abs(p.x-PlayScreen.x)<6 && Mathf.Abs(p.z-PlayScreen.z)<7) p=BeachPoint(station,.69f);
                Palm(p,3.9f+(i*7%9)*.41f,i%2==0?1.25f+(i%3)*.34f:-.78f,i+10);
            }

            // The life ring lies loose on the dock now (MarinaDockActivities + MarinaLifeRingArt).
        }
        // The lobby's layout centre, which the tiki faces look toward (Q71: they used to stare out to sea).
        internal static readonly Vector3 LobbyHeart=new(0,0,1);
        readonly List<Pose> tikiPoses=new();
        public IReadOnlyList<Pose> TikiPoses=>tikiPoses;
        void GroundBeachCarving(Vector3[,] beach, float station, float across, float size, int design)
        {
            var sand = BeachPoint(station, across);
            sand.y = GroundHeight(sand);
            float lowest = sand.y;
            for (int i = 0; i < 8; i++)
            {
                var edge = sand + Quaternion.Euler(0, i * 45f, 0) * Vector3.forward * (.67f * size);
                lowest = Mathf.Min(lowest, GroundHeight(edge));
            }
            // Sink the downhill edge of the existing tapered foot without moving its XZ position.
            sand.y = Mathf.Min(sand.y, lowest + .17f * size);
            BeachCarving(sand, size, design);

            float GroundHeight(Vector3 sample)
            {
                for (int row = 0; row < beach.GetLength(0) - 1; row++)
                    for (int band = 0; band < beach.GetLength(1) - 1; band++)
                    {
                        var a = beach[row, band];
                        var b = beach[row + 1, band];
                        var c = beach[row, band + 1];
                        var d = beach[row + 1, band + 1];
                        if (TryTriangle(a, b, c, out float height) || TryTriangle(b, d, c, out height))
                            return height;
                    }
                return sample.y;

                bool TryTriangle(Vector3 a, Vector3 b, Vector3 c, out float height)
                {
                    var ab = b - a;
                    var ac = c - a;
                    var offset = sample - a;
                    float determinant = ab.x * ac.z - ab.z * ac.x;
                    height = 0;
                    if (Mathf.Abs(determinant) < .00001f) return false;
                    float u = (offset.x * ac.z - offset.z * ac.x) / determinant;
                    float v = (ab.x * offset.z - ab.z * offset.x) / determinant;
                    if (u < -.0001f || v < -.0001f || u + v > 1.0001f) return false;
                    height = a.y + ab.y * u + ac.y * v;
                    return true;
                }
            }
        }

        void BeachCarving(Vector3 sand,float size,int design)
        {
            var look=LobbyHeart-sand;
            float yaw=Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg;
            // Art and collision shell are both built through this one facing, so they turn together.
            var facing=Quaternion.Euler(0,yaw,design==1?-3:design==2?2:0);
            tikiPoses.Add(new Pose(sand,facing));
            Vector3 At(float x,float y,float z)=>sand+facing*new Vector3(x,y,z)*size;
            float Bell(float x)=>Mathf.Exp(-x*x);
            Vector3 Surface(float a,float t)
            {
                float y=t*2.95f-.27f,front=Mathf.Cos(a);
                float radius=(.77f+design*.035f)*(.87f+.13f*Mathf.Sin(t*Mathf.PI))*(1-.08f*Bell((y-.56f)/.22f));
                float x=radius*Mathf.Sin(a),ax=Mathf.Abs(x);
                float z=front*.68f;
                float band=Bell((y-2.17f)/.028f)+Bell((y-2.55f)/.03f);
                float chevron=Bell((y-2.30f-.10f*Mathf.Cos(a*(7+design)+design))/.037f);
                float split=Mathf.Pow(Mathf.Max(0,Mathf.Cos(a*17+.22f*Mathf.Sin(y*4)+design)),28);
                float cut=.042f*band+.042f*chevron+.015f*split+.010f*Mathf.Sin(a*33+y);
                x-=Mathf.Sin(a)*cut; z-=front*cut;
                if(front>0)
                {
                    float socket=Bell((ax-.32f)/.24f)*Bell((y-1.73f)/.15f);
                    float brow=Bell((ax-.32f)/.33f)*Bell((y-1.91f-.20f*ax)/.095f);
                    float nose=Bell(x/.15f)*Bell((y-1.54f)/.40f)+.54f*Bell(x/.24f)*Bell((y-1.34f)/.105f);
                    float cheek=Bell((ax-.46f)/.16f)*Bell((y-1.38f-.27f*ax)/.22f);
                    float lip=.83f+design*.05f+.18f*x*x+.035f*Mathf.Cos(x*6+design);
                    float lips=Bell(x/.43f)*(Bell((y-lip-.118f)/.067f)+.85f*Bell((y-lip+.12f)/.072f));
                    float hollow=Bell(x/.40f)*Bell((y-lip)/.082f);
                    z+=front*(.20f*brow-.19f*socket+.40f*nose+.15f*cheek+.16f*lips-.22f*hollow);
                }
                return At(x,y,z);
            }
            // Collision follows the carving itself (nose, lips and brow included) plus a small margin,
            // so players cannot lean into the statue and see its inside.
            Vector3 Shell(float a,float t)
            {
                var axis=At(0,t*2.95f-.27f,0);
                float reach=0;
                for(int i=-2;i<=2;i++)for(int j=-2;j<=2;j++)
                {
                    float near=Mathf.Clamp01(t+j*.018f);
                    var offset=Surface(a+i*.065f,near)-At(0,near*2.95f-.27f,0);
                    reach=Mathf.Max(reach,new Vector2(offset.x,offset.z).magnitude);
                }
                var outward=Surface(a,t)-axis;outward.y=0;
                return axis+outward.normalized*(reach+.04f);
            }
            mesh.CarvedLog(Surface,At(0,2.68f,0),studio!=null?F.CarvedWood:F.Wood);
            mesh.SolidLog(Shell,At(0,2.68f,0));
            ApplyCarvingPaint(design, size, facing, Surface);
        }

        [System.Serializable]
        sealed class CarvingStrip
        {
            public int design, columns;
            public string paint;
            public Vector3[] samples;
        }
        [System.Serializable]
        sealed class CarvingPattern { public CarvingStrip[] strips; }
        static CarvingPattern carvingPattern;

        void ApplyCarvingPaint(int design, float size, Quaternion rotation,
            System.Func<float,float,Vector3> surface)
        {
            if (carvingPattern == null)
            {
                var asset = Resources.Load<TextAsset>("MayhemMarina/TikiCarving");
                if (!asset) return;
                carvingPattern = JsonUtility.FromJson<CarvingPattern>(asset.text);
            }
            foreach (var strip in carvingPattern.strips)
            {
                if (strip.design != design) continue;
                var finish = strip.paint switch
                {
                    "Lagoon" => F.LagoonPaint, "Jade" => F.JadePaint, "Ochre" => F.OchrePaint,
                    "Vermilion" => F.VermilionPaint, "Shell" => F.ShellPaint, _ => F.CharcoalPaint
                };
                var points = new Vector3[strip.samples.Length];
                for (int i=0;i<points.Length;i++)
                {
                    var sample=strip.samples[i];
                    var outward=rotation*new Vector3(Mathf.Sin(sample.x),0,Mathf.Cos(sample.x));
                    float paintLift = .012f + .12f * sample.z;
                    points[i]=surface(sample.x,(sample.y+.27f)/2.95f)+outward*(paintLift*size);
                }
                mesh.CarvingStrip(points, strip.columns, rotation*Vector3.forward, finish);
            }
        }

        void Palm(Vector3 p,float height,float lean,int seed)
        {
            Vector3 offset=new(Mathf.Sin(seed*1.7f)*lean,0,Mathf.Cos(seed*2.2f)*lean);var path=new List<Vector3>();
            for(int i=0;i<=16;i++){float t=i/16f;path.Add(p+Vector3.up*(height*t)+offset*t*t);}
            float girth=.78f+.50f*Mathf.Abs(Mathf.Sin(seed*2.12f));
            mesh.Tube(path,.21f*girth,F.Wood,12,false,.13f*girth);Vector3 crown=path[path.Count-1];
            TrunkCollision(path,.21f*girth,.13f*girth);
            for(int i=0;i<14;i++)
            {
                float t=(i+.5f)/15f;var center=p+Vector3.up*(height*t)+offset*t*t;
                // Each bark ring lies across the trunk, so rings on a leaning palm stay round.
                var across=Quaternion.FromToRotation(Vector3.up,Vector3.up*height+offset*(2*t));
                mesh.Ellipsoid(center,new Vector3(girth*Mathf.Lerp(.215f,.14f,t),.027f,girth*Mathf.Lerp(.215f,.14f,t)),F.DarkWood,across,rings:4,sides:12);
            }
            // Q59: every crown has its own frond count, reach, droop, leaflet size and colour mix.
            var look=CrownLook(seed);
            var sun=mesh.UseLocalPlantFinishes&&mesh.StudioLeafSun?F.StudioLeafSun:F.LeafLight;
            int leafFrom=mesh.VertexCount(F.Leaf),lightFrom=mesh.VertexCount(F.LeafLight),sunFrom=mesh.VertexCount(sun);
            // Fuller crowns get slightly fewer leaflets per frond, so the leaf budget stays the same.
            int leaflets=look.fronds>8?12:14,steps=leaflets+2,sunFronds=0;
            bool nearShopWall = studio != null && seed is 18 or 19;
            for(int leaf=0;leaf<look.fronds;leaf++)
            {
                bool lower=leaf%2==1;
                float jitter=Mathf.Sin(seed*3.1f+leaf*2.3f);
                float angle=(leaf/(float)look.fronds*Mathf.PI*2)+seed*.37f+jitter*.22f;Vector3 dir=new(Mathf.Cos(angle),0,Mathf.Sin(angle)),side=Vector3.Cross(Vector3.up,dir);
                float length=height*(.43f+.13f*Mathf.Abs(Mathf.Sin(seed+leaf*1.73f)))*look.reach*(lower?.9f:1);
                if (nearShopWall)
                {
                    length = ShopWallFrondReach(crown, dir, length);
                    if (length < .08f) continue;
                }
                float droop=look.droop*(lower?1.3f:1)*(.88f+.12f*jitter);
                var stem=new List<Vector3>();
                Vector3 Along(float t)=>crown+dir*(length*t)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.8f*look.lift-.95f*droop*t*t);
                for(int i=0;i<=16;i++)stem.Add(Along(i/16f));
                mesh.Tube(stem,.032f,F.LeafLight,5,false,.009f);
                var (top,under)=FrondTones(look.palette,leaf,lower,seed,sun);
                if(top==sun)sunFronds++;
                for(int i=1;i<=leaflets;i++)
                {
                    float t=i/(float)steps;
                    float blade=Mathf.Sin(t*Mathf.PI)*1.05f*look.blade;
                    var start = Along(t);
                    var right = (side*.94f+dir*.35f).normalized;
                    var left = (-side*.94f+dir*.35f).normalized;
                    float rightReach = nearShopWall ? ShopWallFrondReach(start, right, blade) : blade;
                    float leftReach = nearShopWall ? ShopWallFrondReach(start, left, blade) : blade;
                    if (!nearShopWall || rightReach >= .04f) mesh.Leaf(start,right,rightReach,look.width,.10f,top);
                    if (!nearShopWall || leftReach >= .04f) mesh.Leaf(start,left,leftReach,look.width,.10f,under);
                }
            }
            look.leaflets=look.fronds*leaflets*2;look.sunFronds=sunFronds;
            PalmCrowns.Add(look);
            // Fronds move in the breeze (Q40): free at the tips, still at the crown.
            float reach=height*.56f*look.reach;
            mesh.MarkSway(F.Leaf,leafFrom,crown,reach,seed*1.7f);
            mesh.MarkSway(F.LeafLight,lightFrom,crown,reach,seed*1.7f);
            if(sun!=F.LeafLight)mesh.MarkSway(sun,sunFrom,crown,reach,seed*1.7f);
            for(int i=0;i<3;i++){float a=i*Mathf.PI*2/3;mesh.Ellipsoid(crown+new Vector3(Mathf.Cos(a)*.2f,-.14f,Mathf.Sin(a)*.2f),new Vector3(.16f,.2f,.16f),F.DarkWood,rings:7,sides:10);}
        }
        // Only the two beach crowns alongside the studio can reach its sign and rear wall.
        // Pad the wall line for the leaflet width and breeze, leaving the other palms alone.
        static readonly Bounds StudioShopPalmClearance = new(new Vector3(12.35f, 4.2f, 4.1f), new Vector3(9.6f, 5.8f, 12.6f));

        static float ShopWallFrondReach(Vector3 start, Vector3 direction, float length)
        {
            if (StudioShopPalmClearance.Contains(start)) return 0;
            return StudioShopPalmClearance.IntersectRay(new Ray(start, direction), out float entry)
                ? Mathf.Min(length, Mathf.Max(0, entry - .11f)) : length;
        }

        // How one palm crown is built (Q59). The lobby checks read these to confirm the variety.
        public struct PalmCrown
        {
            public int fronds, palette, leaflets, sunFronds;
            public float reach, droop, lift, blade, width;
        }
        public static readonly List<PalmCrown> PalmCrowns = new();
        // Palettes: 0 lush (mostly dark), 1 bright (mostly light), 2 sun-touched (some yellowed fronds).
        static PalmCrown CrownLook(int seed)
        {
            float Hash(int k)=>Mathf.Repeat(Mathf.Sin(seed*12.9898f+k*78.233f)*43758.547f,1f);
            return new PalmCrown
            {
                fronds=6+Mathf.Min(4,(int)(Hash(1)*5)),
                reach=Mathf.Lerp(.84f,1.16f,Hash(2)),
                droop=Mathf.Lerp(.6f,1.45f,Hash(3)),
                lift=Mathf.Lerp(.6f,1.1f,Hash(4)),
                blade=Mathf.Lerp(.85f,1.15f,Hash(5)),
                width=Mathf.Lerp(.09f,.15f,Hash(6)),
                palette=seed%3
            };
        }
        static (F top,F under) FrondTones(int palette,int leaf,bool lower,int seed,F sun)
        {
            bool yellowed=lower&&Mathf.Repeat(Mathf.Sin(seed*7.31f+leaf*3.7f)*9187.3f,1f)<(palette==2?.7f:.15f);
            if(yellowed)return (sun,sun);
            if(palette==0)return leaf%3==0?(F.LeafLight,F.Leaf):(F.Leaf,F.Leaf);
            if(palette==1)return leaf%3==0?(F.Leaf,F.LeafLight):(F.LeafLight,F.LeafLight);
            return leaf%2==0?(F.Leaf,F.LeafLight):(F.LeafLight,F.Leaf);
        }
        // Collision only: four boxes along the trunk, so players walk around a palm (or climb it)
        // instead of walking through it. The palm itself stays still.
        void TrunkCollision(List<Vector3> path,float baseRadius,float topRadius)
        {
            const int segments=4;
            for(int s=0;s<segments;s++)
            {
                var a=path[s*(path.Count-1)/segments];var b=path[(s+1)*(path.Count-1)/segments];
                float r=Mathf.Lerp(baseRadius,topRadius,(s+.5f)/segments);
                var along=b-a;
                mesh.SolidBox((a+b)*.5f,new Vector3(r*1.8f,along.magnitude,r*1.8f),Quaternion.FromToRotation(Vector3.up,along));
            }
        }
        void Pot(Vector3 p,float radius,float height,int seed)
        {
            mesh.Disk(p,radius*.82f,height*.12f,F.Ivory,false,24);
            mesh.Ellipsoid(p+Vector3.up*height*.49f,new Vector3(radius,height*.51f,radius),seed%2==0 ? F.CandyMint : F.Ivory,rings:7,sides:14,solid:true);
            mesh.Disk(p+Vector3.up*(height-.04f),radius*.89f,.06f,F.DarkWood,false,24);
            var rim=new List<Vector3>();for(int i=0;i<=32;i++){float a=i*Mathf.PI/16;rim.Add(p+new Vector3(Mathf.Cos(a)*radius*.89f,height,Mathf.Sin(a)*radius*.89f));}mesh.Tube(rim,.045f,F.Ivory,8);
            Shrub(p+Vector3.up*height,radius*1.5f,seed);
        }
        void Shrub(Vector3 p,float scale,int seed)
        {
            int blades=5+Mathf.Abs(seed*7)%7;
            for(int i=0;i<blades;i++)
            {
                float a=i*2.39996f+seed;Vector3 d=new(Mathf.Cos(a),0,Mathf.Sin(a));
                mesh.Leaf(p,d,scale*(.8f+(i%3)*.16f),scale*(.12f+.04f*(seed%4)),scale*(.32f+.13f*((seed+i)%5)),i%2==0?F.LeafLight:F.Leaf);
            }
            if(seed%3!=0)return;
            for(int i=0;i<3;i++)
            {
                float a=i*Mathf.PI*2/3;var center=p+new Vector3(Mathf.Cos(a)*scale*.22f,.48f*scale,Mathf.Sin(a)*scale*.22f);
                mesh.Beam(p,center,.018f,F.Leaf, false);
                for(int petal=0;petal<5;petal++){float b=petal*Mathf.PI*2/5;mesh.Ellipsoid(center+new Vector3(Mathf.Cos(b)*.09f,.01f,Mathf.Sin(b)*.09f),new Vector3(.085f,.04f,.085f),seed%2==0?F.Coral:F.Purple,rings:5,sides:8);}
                mesh.Ellipsoid(center+Vector3.up*.03f,Vector3.one*.045f,F.Brass,rings:4,sides:8);
            }
        }
        void Lantern(Vector3 p,float radius)
        {
            mesh.Ellipsoid(p,new Vector3(radius,radius*1.2f,radius),F.Glow,rings:10,sides:16);
            mesh.Disk(p-Vector3.up*radius*1.17f,radius*.6f,.05f,F.Brass,false,16);
            mesh.Disk(p+Vector3.up*radius*1.1f,radius*.6f,.05f,F.Brass,false,16);
            mesh.Beam(p+Vector3.up*radius,p+Vector3.up*(radius+.3f),.025f,F.Brass);
        }
        void Rock(Vector3 p,Vector3 radius,int seed,bool solid=false)
        {
            mesh.Ellipsoid(p,radius,F.Rock,Quaternion.Euler(seed*17,seed*63,seed*11),rings:6,sides:10,solid:solid);
            // The second chunk keeps the rock finish. The sculpted shore replaces the F.Rock batch, so
            // with F.Ivory this chunk was left on its own and rendered plain white (Q56).
            mesh.Ellipsoid(p+new Vector3(radius.x*.43f,radius.y*.21f,0),radius*.64f,F.RockChunk,Quaternion.Euler(14,seed*41,7),rings:5,sides:8);
        }
        void Buoy(Vector3 p,F color)
        {
            mesh.Disk(p,.23f,.16f,F.Ivory,false,20);mesh.Disk(p+Vector3.up*.15f,.16f,.19f,color,false,20);
            mesh.Disk(p+Vector3.up*.34f,.13f,.12f,F.Ivory,false,20);mesh.Ellipsoid(p+Vector3.up*.48f,new Vector3(.13f,.18f,.13f),color,rings:7,sides:12);
        }
        void DistantIslands()
        {
            for(int i=0;i<7;i++)
            {
                float a=Mathf.Lerp(-76,86,i/6f)*Mathf.Deg2Rad;float distance=145+(i%3)*37;var p=new Vector3(Mathf.Sin(a)*distance,-1.4f,Mathf.Cos(a)*distance+22);
                mesh.Ellipsoid(p,new Vector3(11,5.3f,8),F.Rock,rings:8,sides:16);
                for(int cluster=0;cluster<5;cluster++)
                {
                    float r=cluster*1.7f;var center=p+new Vector3(Mathf.Cos(r)*6,cluster%2*1.3f,Mathf.Sin(r)*4);
                    Rock(center,new Vector3(4.5f+cluster%2,4+cluster%3*1.4f,3.8f),i*11+cluster);
                }
                if(i%2==0)Palm(p+Vector3.up*4.9f,4.5f,.4f,i+30);
                if(i==5)
                {
                    mesh.Disk(p+Vector3.up*4.9f,.85f,6,F.Ivory,false,16);mesh.Disk(p+Vector3.up*10.6f,1.08f,.22f,F.Wood,false,16);mesh.Disk(p+Vector3.up*10.8f,.75f,.9f,F.Teal,false,16);mesh.Disk(p+Vector3.up*11.7f,1.05f,.18f,F.Coral,false,16);
                }
            }
        }
    }
}
