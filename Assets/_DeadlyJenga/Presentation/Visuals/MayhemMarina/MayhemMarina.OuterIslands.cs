using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt.Marina
{
    // The Marina's horizon, in layers from near to far:
    //   cruise ship lanes (290-390 m), 3D candy islands (about 430-600 m),
    //   painted resort strips (ResortHorizon) and the painted island chain (FarHorizon).
    // Islands sit in the gaps between resort strips and never cover the original chain arc.
    // Everything stays inside the player camera's 700 m far clip, even from the lobby's edge.
    public sealed partial class MayhemMarina
    {
        const float ResortHorizon = 575, FarHorizon = 630, FarHeight = 88;

        enum IslandShape { Ridge, Needle, Saddle, Cay, Sugarloaf }
        enum IslandDressing { None, Lighthouse, Resort, Towers }

        // Bearing is in degrees clockwise from the lobby's forward. Width and depth are half-sizes
        // (an island is about twice as wide as its width). Taper is how wide the summit stays.
        static readonly (string name, float bearing, float distance, float width, float depth, float height, float taper, IslandShape shape, IslandDressing dressing)[] OuterIslandPlan =
        {
            ("Needle Stack",  53.5f, 470,  28, 30, 72, .28f, IslandShape.Needle,    IslandDressing.None),
            ("Pelican Keys",  97.5f, 480,  55, 26, 16, .80f, IslandShape.Cay,       IslandDressing.Lighthouse),
            ("Longback Ridge", 156,  525, 110, 40, 38, .62f, IslandShape.Ridge,     IslandDressing.Towers),
            ("Shell Cay",      175,  455,  35, 22, 10, .80f, IslandShape.Cay,       IslandDressing.Resort),
            ("Split Saddle",   232,  505,  85, 36, 44, .75f, IslandShape.Saddle,    IslandDressing.None),
            ("Lantern Point",  254,  470,  55, 30, 28, .70f, IslandShape.Ridge,     IslandDressing.Lighthouse),
            ("Gumdrop Twins",  274,  495,  70, 32, 32, .72f, IslandShape.Saddle,    IslandDressing.Resort),
            ("Sugarloaf",      289,  480,  40, 32, 60, .40f, IslandShape.Sugarloaf, IslandDressing.Towers),
        };

        // All islands share one mesh: sand, painted rock, painted thicket and candy buildings.
        // That is four draw calls for the whole archipelago, and no scripts.
        void BuildOuterIslands()
        {
            Material Surface(string name, Color color, string artwork)
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", .12f);
                if (artwork != null) mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("CandyScenery/" + artwork));
                extraMaterials.Add(mat);
                return mat;
            }
            var finishes = new List<Material> {
                Surface("Salt-washed sand", new Color(.89f,.78f,.59f), null),
                Surface("Painted granite", Color.white, "WaterparkPaintedStone"),
                Surface("Coastal thicket", Color.white, "WaterparkPaintedGrove")
            };
            // Candy buildings use vertex colours, so every colour shares one material.
            var coastShader = Resources.Load<Shader>("CandyScenery/CandyCatwalksCoast");
            if (coastShader)
            {
                var candy = new Material(coastShader) { name = "Outer island candy buildings" };
                candy.SetFloat("_CoastStyle", 0);
                extraMaterials.Add(candy);
                finishes.Add(candy);
            }

            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var colors = new List<Color>();
            var faces = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            float[] levels = {0, .07f, .13f, .66f, .89f, 1};

            foreach (var plan in OuterIslandPlan)
            {
                var rng = new System.Random((int)plan.bearing);
                float Random(float a, float b) => Mathf.Lerp(a,b,(float)rng.NextDouble());
                var place = Quaternion.Euler(0, plan.bearing, 0);
                var turn = place * Quaternion.Euler(0, Random(-14, 14), 0);
                var center = place * Vector3.forward * plan.distance + Vector3.up * OceanLevel;
                Vector3 World(Vector3 local) => center + turn * local;
                float width = plan.width, depth = plan.depth, height = plan.height, taper = plan.taper;

                void Mound(Vector3 origin, float w, float d, float h, float crown, bool tree, int sides)
                {
                    float phase = Random(0,6);
                    float[] radii = {1, .95f, .84f, crown, crown*.58f, 0};
                    int start = vertices.Count;
                    for (int row=0; row<levels.Length; row++)
                    {
                        for (int i=0; i<=sides; i++)
                        {
                            float a = (i%sides)*Mathf.PI*2/sides;
                            float r = radii[row]*(1+.12f*Mathf.Sin(3*a+phase)+.09f*Mathf.Cos(5*a-phase));
                            float y = levels[row]*h*(1+.12f*Mathf.Cos(2*a+phase)*r);
                            vertices.Add(World(origin + new Vector3(w*(Mathf.Cos(a)*r+.15f*levels[row]),y,d*Mathf.Sin(a)*r)));
                            uv.Add(new Vector2(i/(float)sides*3, levels[row]));
                            colors.Add(Color.white);
                            if (i==sides || row==levels.Length-1) continue;
                            int k=start+row*(sides+1)+i, up=k+sides+1;
                            var tri=faces[tree || row>=3 ? 2 : row==0 ? 0 : 1];
                            tri.Add(k);tri.Add(up);tri.Add(k+1);
                            if(row<levels.Length-2){tri.Add(k+1);tri.Add(up);tri.Add(up+1);}
                        }
                    }
                }

                // Rough height of the main mound at a fraction of its radius (0 = summit, 1 = shore).
                float Ground(float r)
                {
                    float[] rs = {1, .95f, .84f, Mathf.Min(taper,.8f), Mathf.Min(taper,.8f)*.58f, 0};
                    for (int i=0; i<rs.Length-1; i++)
                        if (r >= rs[i+1]) return -1.1f + height*Mathf.Lerp(levels[i+1], levels[i], Mathf.InverseLerp(rs[i+1], rs[i], r));
                    return -1.1f + height;
                }

                Mound(Vector3.down*1.1f, width, depth, height, taper, false, 27);
                if (plan.shape == IslandShape.Saddle)
                    Mound(new Vector3(width*.42f,-1.1f,depth*.1f), width*.55f, depth*.8f, height*.82f, taper*.8f, false, 20);
                if (plan.shape == IslandShape.Needle)
                    for (int i=0; i<2; i++)
                        Mound(new Vector3(width*(i==0?-.55f:.6f),-1.1f,depth*.2f), width*.28f, depth*.35f, height*Random(.45f,.62f), .3f, false, 12);
                if (plan.shape == IslandShape.Sugarloaf)
                    Mound(new Vector3(-width*.5f,-1.1f,0), width*.45f, depth*.7f, height*.35f, .7f, false, 16);

                int ledges = plan.shape == IslandShape.Cay ? 5 : 7;
                for (int i=0; i<ledges; i++)
                {
                    float a=i*.9f;
                    var ledge=new Vector3(Mathf.Cos(a)*width*.71f,-.75f,Mathf.Sin(a)*depth*.71f);
                    float h=height*Random(.18f,.51f);
                    float w=width*Random(.17f,.32f), d=depth*Random(.24f,.46f);
                    Mound(ledge,w,d,h,.6f,false,14);
                    Mound(ledge+new Vector3(w*.1f,h*.79f,0),w*.55f,d*.65f,Random(2.5f,5.5f),.65f,true,9);
                }
                int trees = Mathf.RoundToInt(10 + width/10);
                for (int i=0; i<trees; i++)
                {
                    float a=Random(0,6.28f),r=Random(.1f,.72f)*taper;
                    var pos=new Vector3((.13f+Mathf.Cos(a)*r)*width,height*(.96f-.32f*r/taper)-1.15f,Mathf.Sin(a)*r*depth);
                    Mound(pos,Random(3,7),Random(3,6),Random(3,7),.7f,true,9);
                }

                if (finishes.Count > 3) Dress(plan.dressing);

                // Candy buildings: simple low-poly prisms and cones, coloured per vertex.
                void Dress(IslandDressing dressing)
                {
                    Color coral = new(1,.42f,.45f), ivory = new(.98f,.96f,.9f), lemon = new(1,.86f,.32f);
                    Color mint = new(.45f,.9f,.74f), lilac = new(.74f,.6f,1), pink = new(1,.52f,.72f), sky = new(.45f,.76f,1);
                    Vector3 On(float x, float z) => new Vector3(x*width, Ground(new Vector2(x, z).magnitude) - 1.5f, z*depth);
                    if (dressing == IslandDressing.Lighthouse)
                    {
                        var foot = On(.55f, -.2f);
                        float h = Mathf.Max(22, height*.9f);
                        for (int band=0; band<6; band++)
                            Prism(foot+Vector3.up*(band*h/6), 4.2f-band*.3f, 4.2f-(band+1)*.3f, h/6, band%2==0?coral:ivory);
                        Prism(foot+Vector3.up*h, 2.6f, 2.6f, 3.2f, lemon);
                        Prism(foot+Vector3.up*(h+3.2f), 3.4f, 0, 3.6f, coral);
                    }
                    if (dressing == IslandDressing.Resort)
                    {
                        Color[] walls = {pink, mint, lemon, sky};
                        for (int i=0; i<4; i++)
                        {
                            var foot = On(-.45f+i*.3f, -.2f+.12f*(i%2));
                            float h = Random(14, 24);
                            Prism(foot, 6.5f, 6, h, walls[i]);
                            Prism(foot+Vector3.up*h, 6.4f, 6.4f, 1.6f, ivory);
                            Prism(foot+Vector3.up*(h+1.6f), 7.4f, 0, Random(6,9), i%2==0?coral:lilac);
                        }
                        Dome(On(.05f,.25f), 13, pink);
                    }
                    if (dressing == IslandDressing.Towers)
                    {
                        for (int i=0; i<3; i++)
                        {
                            var foot = On(-.3f+i*.32f, .05f);
                            float h = Random(22, 36);
                            Prism(foot, 5.5f, 4.5f, h, i==1?lilac:ivory);
                            Prism(foot+Vector3.up*h, 6, 0, 10, i==1?lemon:coral);
                        }
                    }
                }
                // An 8-sided tube from radius r0 at the bottom to r1 at the top (r1 = 0 makes a cone).
                void Prism(Vector3 bottom, float r0, float r1, float h, Color color)
                {
                    const int sides = 8;
                    int start = vertices.Count;
                    for (int i=0; i<=sides; i++)
                    {
                        float a = i*Mathf.PI*2/sides;
                        var dir = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                        vertices.Add(World(bottom+dir*r0)); vertices.Add(World(bottom+dir*r1+Vector3.up*h));
                        uv.Add(Vector2.zero); uv.Add(Vector2.zero); colors.Add(color); colors.Add(color);
                        if (i==sides) continue;
                        int k=start+i*2;
                        faces[3].Add(k);faces[3].Add(k+1);faces[3].Add(k+2);
                        if (r1>0){faces[3].Add(k+1);faces[3].Add(k+3);faces[3].Add(k+2);}
                    }
                }
                void Dome(Vector3 bottom, float r, Color color)
                {
                    for (int ring=0; ring<4; ring++)
                    {
                        float a0=ring*Mathf.PI/8, a1=(ring+1)*Mathf.PI/8;
                        Prism(bottom+Vector3.up*(Mathf.Sin(a0)*r), Mathf.Cos(a0)*r, ring==3?0:Mathf.Cos(a1)*r, (Mathf.Sin(a1)-Mathf.Sin(a0))*r, color);
                    }
                }
            }

            var islands = new Mesh { name = "Marina outer islands" };
            if (vertices.Count > 65000) islands.indexFormat = IndexFormat.UInt32;
            islands.SetVertices(vertices); islands.SetUVs(0,uv); islands.SetColors(colors);
            islands.subMeshCount = finishes.Count;
            for (int j=0; j<finishes.Count; j++) islands.SetTriangles(faces[j],j);
            islands.RecalculateNormals(); islands.RecalculateBounds(); extraMeshes.Add(islands);
            var view = WaterSurface("Marina outer islands", Vector3.zero, islands, finishes[0]);
            view.sharedMaterials = finishes.ToArray(); view.receiveShadows = false;
            view.lightProbeUsage = LightProbeUsage.Off; view.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        // Curved painted arcs that all share one mesh (one draw call per painting).
        sealed class PaintedArcs
        {
            readonly List<Vector3> vertices = new();
            readonly List<Vector2> uvs = new();
            readonly List<Color> colors = new();
            readonly List<int> triangles = new();

            // u runs left to right as seen from the lobby; give uFrom > uTo to mirror the painting.
            public void Add(float fromBearing, float toBearing, float radius, float bottom, float height,
                float uFrom, float uTo, float vLow, float vHigh)
            {
                int spans = Mathf.CeilToInt(Mathf.Abs(toBearing-fromBearing)/2);
                int start = vertices.Count;
                for (int i=0; i<=spans; i++)
                {
                    float t = i/(float)spans;
                    var point = Quaternion.Euler(0, Mathf.Lerp(fromBearing,toBearing,t), 0)*Vector3.forward*radius + Vector3.up*bottom;
                    vertices.Add(point); vertices.Add(point+Vector3.up*height);
                    float u = Mathf.Lerp(uFrom,uTo,t);
                    uvs.Add(new Vector2(u,vLow)); uvs.Add(new Vector2(u,vHigh));
                    colors.Add(Color.white); colors.Add(Color.white);
                    if (i==spans) continue;
                    int a = start+i*2;
                    triangles.AddRange(new[]{a,a+1,a+2,a+1,a+3,a+2});
                }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices); mesh.SetUVs(0,uvs); mesh.SetColors(colors); mesh.SetTriangles(triangles,0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                return mesh;
            }
        }

        // Far layer: the approved painted island chain, plus three more arcs (two mirrored)
        // that sit behind resort strips so those directions read as layered coastline.
        void PaintedHorizon()
        {
            var shader=Resources.Load<Shader>("CandyScenery/CandyCatwalksCoast");
            var artwork=Resources.Load<Texture2D>("CandyScenery/CatwalksHorizon");
            if(!shader || !artwork)return;
            var material=new Material(shader){name="Marina · distant painted land"};
            material.SetTexture("_CoastHorizon",artwork);
            extraMaterials.Add(material);
            var arcs = new PaintedArcs();
            float bottom = OceanLevel - FarHeight*.0944f;
            arcs.Add(-34,  47, FarHorizon, bottom, FarHeight, 0,   1,   .222f, .52f);   // the original composition
            arcs.Add(104, 142, FarHorizon, bottom, FarHeight, .40f,.95f,.222f, .52f);
            arcs.Add(178, 218, FarHorizon, bottom, FarHeight, .90f,.35f,.222f, .52f);
            arcs.Add(288, 326, FarHorizon, bottom, FarHeight, .62f,.12f,.222f, .52f);
            var strip = arcs.Build("Marina painted horizon");
            extraMeshes.Add(strip);
            paintedHorizon=WaterSurface("Marina distant island backdrop",Vector3.zero,strip,material);
            PaintedResorts(shader);
            paintedHorizon.receiveShadows=false;
            paintedHorizon.lightProbeUsage=LightProbeUsage.Off;
            paintedHorizon.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }

        // Middle layer: the three illustrated resort shorelines from the 2048 x 1024 atlas,
        // bent into arcs so they face the lobby from every point on the island.
        void PaintedResorts(Shader shader)
        {
            var atlas=Resources.Load<Texture2D>("CandyScenery/MarinaResortIsles");
            if(!atlas) return;
            var material=new Material(shader){name="Marina painted resort islands"};
            material.SetTexture("_CoastHorizon",atlas);
            extraMaterials.Add(material);
            var arcs = new PaintedArcs();
            // top and bottom are atlas pixel rows; the strip keeps the painting's proportions.
            void Resort(float fromBearing, float toBearing, int top, int bottom, float waterInset, bool mirrored)
            {
                float length = ResortHorizon*Mathf.Abs(toBearing-fromBearing)*Mathf.Deg2Rad;
                float height = length*(bottom-top)/2016f;
                float left = 16f/2048, right = 2032f/2048;
                arcs.Add(fromBearing, toBearing, ResortHorizon, OceanLevel-waterInset, height,
                    mirrored?right:left, mirrored?left:right, 1-bottom/1024f, 1-top/1024f);
            }
            Resort( 60,  88, 251, 575, .9f, true);    // hillside villas, mirrored
            Resort(107, 139,   6, 227, .7f, false);   // lagoon hotel and cabanas
            Resort(181, 215, 598, 983, 1.2f, false);  // gingerbread resort and water slide
            Resort(296, 322, 251, 575, .9f, false);   // hillside villas
            var mesh = arcs.Build("Illustrated resort island arcs");
            extraMeshes.Add(mesh);
            paintedResorts=WaterSurface("Painted candy resort islands",Vector3.zero,mesh,material);
            paintedResorts.receiveShadows=false;
            paintedResorts.lightProbeUsage=LightProbeUsage.Off;
            paintedResorts.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }
    }
}
