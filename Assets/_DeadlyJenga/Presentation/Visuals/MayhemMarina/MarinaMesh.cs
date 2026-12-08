using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt.Marina
{
    public enum MarinaFinish { Ivory, Stone, Wood, DarkWood, Coral, Teal, Red, Green, Purple, Leaf, LeafLight, Sand, Rock, Metal, Brass, Glow, CreamFabric, MintFabric, CoralFabric, Glass, CandyCream, CandyCoral, CandyLilac, CandyMint, CandyGrape, CanopyLining, NetCloth, StudioLeaf, StudioLeafLight, StudioBark, StudioBarkRings, BlueLed, TerminalGlass, ShellPaint, LagoonPaint, JadePaint, OchrePaint, VermilionPaint, CharcoalPaint, CarvedWood, RockChunk, PodiumGold, PodiumSilver, PodiumBronze, PodiumEngraving, StudioLeafSun }

    // Static art is combined by finish. The lobby receives a separate simplified solid mesh.
    public sealed class MarinaMesh : IDisposable
    {
        sealed class Batch
        {
            public readonly List<Vector3> vertices=new(),normals=new();
            public readonly List<Vector2> uv=new();
            // Frond breeze per vertex (x: how free to move, y: palm phase); empty when nothing sways.
            public readonly List<Vector2> sway=new();
            public readonly List<int> indices=new();
            public int Vertex(Vector3 p,Vector3 n,Vector2 t){int i=vertices.Count;vertices.Add(p);normals.Add(n);uv.Add(t);return i;}
            public void Triangle(int a,int b,int c,Vector3 normal)
            {if(Vector3.Dot(Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]),normal)<0)(b,c)=(c,b);indices.Add(a);indices.Add(b);indices.Add(c);}
        }
        readonly Dictionary<MarinaFinish,Batch> batches=new();
        readonly Batch collision=new();
        readonly List<Mesh> meshes=new();
        readonly List<Material> materials=new();
        public int RenderTriangles {get;private set;}
        public int CollisionTriangles=>collision.indices.Count/3;
        public Mesh CollisionMesh {get;private set;}
        public bool UseLocalPlantFinishes { get; set; }
        public Material StudioLeaf, StudioLeafLight, StudioBark, StudioBarkRings, StudioLeafSun;
        // The renderer each finish ended up on (the lobby reads the shore shape from the sand and rock).
        readonly Dictionary<MarinaFinish,MeshRenderer> finishedRenderers=new();
        public MeshRenderer RendererFor(MarinaFinish finish)=>finishedRenderers.TryGetValue(finish,out var r)?r:null;

        // Palm fronds: remember where a frond starts, then MarkSway once it is built. Vertices nearer
        // the crown move less, so fronds bend from the trunk instead of sliding off it.
        public int VertexCount(MarinaFinish finish)=>Get(finish).vertices.Count;
        public void MarkSway(MarinaFinish finish,int from,Vector3 crown,float reach,float phase)
        {
            var b=Get(finish);
            while(b.sway.Count<b.vertices.Count)b.sway.Add(Vector2.zero);
            for(int i=from;i<b.vertices.Count;i++)
            {
                float free=Mathf.Clamp01(Vector3.Distance(b.vertices[i],crown)/reach);
                b.sway[i]=new Vector2(free*free,phase);
            }
        }
        Batch Get(MarinaFinish finish)
        {
            if (UseLocalPlantFinishes)
                finish = finish switch
                {
                    MarinaFinish.Leaf => MarinaFinish.StudioLeaf,
                    MarinaFinish.LeafLight => MarinaFinish.StudioLeafLight,
                    MarinaFinish.Wood => MarinaFinish.StudioBark,
                    MarinaFinish.DarkWood => MarinaFinish.StudioBarkRings,
                    _ => finish
                };
            if (!batches.TryGetValue(finish, out var batch))
                batches[finish] = batch = new Batch();
            return batch;
        }
        static void Quad(Batch b,Vector3 a,Vector3 c,Vector3 d,Vector3 e,Vector3 n)
        {
            Vector3 u=(c-a).normalized,v=(d-a).normalized;
            int s=b.Vertex(a,n,new Vector2(Vector3.Dot(a,u),Vector3.Dot(a,v))*.25f);
            b.Vertex(c,n,new Vector2(Vector3.Dot(c,u),Vector3.Dot(c,v))*.25f);
            b.Vertex(d,n,new Vector2(Vector3.Dot(d,u),Vector3.Dot(d,v))*.25f);
            b.Vertex(e,n,new Vector2(Vector3.Dot(e,u),Vector3.Dot(e,v))*.25f);
            b.Triangle(s,s+1,s+2,n);b.Triangle(s+1,s+3,s+2,n);
        }
        public void SolidBox(Vector3 center, Vector3 size, Quaternion? rotation = null)
        {
            Vector3 h = size * .5f;
            var turn = rotation ?? Quaternion.identity;
            void Face(Vector3 normal, Vector3 a, Vector3 b)
            {
                var c = center + turn * Vector3.Scale(normal, h);
                a = turn * a; b = turn * b; normal = turn * normal;
                Quad(collision, c-a-b, c+a-b, c-a+b, c+a+b, normal);
            }
            foreach (float side in new[] {-1f, 1f})
            {
                Face(Vector3.up*side, Vector3.right*h.x, Vector3.forward*h.z);
                Face(Vector3.right*side, Vector3.up*h.y, Vector3.forward*h.z);
                Face(Vector3.forward*side, Vector3.right*h.x, Vector3.up*h.y);
            }
        }

        public void SolidSurface(Mesh surface)
        {
            int first = collision.vertices.Count;
            foreach (var position in surface.vertices)
                collision.Vertex(position, Vector3.zero, Vector2.zero);
            foreach (int index in surface.triangles)
                collision.indices.Add(first + index);
        }

        public void SolidDisk(Vector3 center, float radius, float height)
        {
            var up = Vector3.up * height;
            for (int i=0; i<32; i++)
            {
                Vector3 Rim(int k) => center + Quaternion.Euler(0,k*360f/32,0) * Vector3.forward * radius;
                var a=Rim(i); var b=Rim(i+1);
                Quad(collision,a,b,a+up,b+up,((a+b)*.5f-center).normalized);
                int top=collision.Vertex(center+up,Vector3.up,Vector2.zero);
                collision.Vertex(a+up,Vector3.up,Vector2.zero);
                collision.Vertex(b+up,Vector3.up,Vector2.zero);
                collision.Triangle(top,top+1,top+2,Vector3.up);
            }
        }

        // Collision only: a closed, coarse shell around a carved log such as the tiki statues.
        public void SolidLog(Func<float,float,Vector3> surface, Vector3 crown, int columns = 24, int rows = 14)
        {
            var grid = new Vector3[(columns + 1) * (rows + 1)];
            for (int y = 0; y <= rows; y++)
                for (int x = 0; x <= columns; x++)
                    grid[y * (columns + 1) + x] = surface((float)x / columns * Mathf.PI * 2 - Mathf.PI, (float)y / rows);
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    int i = y * (columns + 1) + x;
                    Vector3 a = grid[i], b = grid[i + 1], c = grid[i + columns + 1], d = grid[i + columns + 2];
                    var middle = (a + b + c + d) * .25f;
                    Quad(collision, a, b, c, d, (middle - new Vector3(crown.x, middle.y, crown.z)).normalized);
                }
            for (int x = 0; x < columns; x++)
            {
                int top = collision.Vertex(crown, Vector3.up, Vector2.zero);
                collision.Vertex(grid[rows * (columns + 1) + x], Vector3.up, Vector2.zero);
                collision.Vertex(grid[rows * (columns + 1) + x + 1], Vector3.up, Vector2.zero);
                collision.Triangle(top, top + 1, top + 2, Vector3.up);
            }
        }

        // A flat convex polygon (art only), fanned from its first point.
        public void Polygon(IList<Vector3> points,IList<Vector2> uvs,Vector3 normal,MarinaFinish finish)
        {
            var b=Get(finish);int start=b.vertices.Count;
            for(int i=0;i<points.Count;i++)b.Vertex(points[i],normal,uvs[i]);
            for(int i=1;i+1<points.Count;i++)b.Triangle(start,start+i,start+i+1,normal);
        }
        public void Box(Vector3 center,Vector3 size,MarinaFinish finish,float bevel=.07f,bool solid=false,Quaternion? rotation=null)
        {
            var b=Get(finish);var q=rotation??Quaternion.identity;Vector3 half=size*.5f;
            float r=Mathf.Min(bevel,Mathf.Min(half.x,Mathf.Min(half.y,half.z))*.8f);
            void Face(Vector3 normal,Vector3 u,Vector3 v)
            {
                float hu=Vector3.Dot(half,new Vector3(Mathf.Abs(u.x),Mathf.Abs(u.y),Mathf.Abs(u.z)));
                float hv=Vector3.Dot(half,new Vector3(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z)));
                float hn=Vector3.Dot(half,new Vector3(Mathf.Abs(normal.x),Mathf.Abs(normal.y),Mathf.Abs(normal.z)));
                float[] xs={-hu,-hu+r*.293f,-hu+r,hu-r,hu-r*.293f,hu};
                float[] ys={-hv,-hv+r*.293f,-hv+r,hv-r,hv-r*.293f,hv};
                if(r<=.002f||Mathf.Min(size.x,Mathf.Min(size.y,size.z))<.02f)
                {
                    Vector3 a=center+q*(normal*hn-u*hu-v*hv),c=center+q*(normal*hn+u*hu-v*hv),d=center+q*(normal*hn-u*hu+v*hv),e=center+q*(normal*hn+u*hu+v*hv);
                    Quad(b,a,c,d,e,q*normal);if(solid)Quad(collision,a,c,d,e,q*normal);return;
                }
                if(Mathf.Min(size.x,Mathf.Min(size.y,size.z))<.25f){xs=new[]{-hu,-hu+r,hu-r,hu};ys=new[]{-hv,-hv+r,hv-r,hv};}
                int nx=xs.Length,ny=ys.Length,start=b.vertices.Count;
                for(int y=0;y<ny;y++)for(int x=0;x<nx;x++)
                {
                    Vector3 p=normal*hn+u*xs[x]+v*ys[y],inner=new(Mathf.Clamp(p.x,-half.x+r,half.x-r),Mathf.Clamp(p.y,-half.y+r,half.y-r),Mathf.Clamp(p.z,-half.z+r,half.z-r));
                    Vector3 n=(p-inner).normalized;
                    b.Vertex(center+q*(inner+n*r),q*n,new Vector2(xs[x],ys[y])*.28f);
                }
                for(int y=0;y<ny-1;y++)for(int x=0;x<nx-1;x++){int i=start+y*nx+x;b.Triangle(i,i+1,i+nx,q*normal);b.Triangle(i+1,i+nx+1,i+nx,q*normal);}
                if(solid)Quad(collision,center+q*(normal*hn-u*hu-v*hv),center+q*(normal*hn+u*hu-v*hv),center+q*(normal*hn-u*hu+v*hv),center+q*(normal*hn+u*hu+v*hv),q*normal);
            }
            Face(Vector3.up,Vector3.right,Vector3.forward);Face(Vector3.down,Vector3.right,Vector3.forward);
            Face(Vector3.forward,Vector3.right,Vector3.up);Face(Vector3.back,Vector3.right,Vector3.up);
            Face(Vector3.right,Vector3.forward,Vector3.up);Face(Vector3.left,Vector3.forward,Vector3.up);
        }
        public void Ellipsoid(Vector3 center,Vector3 radius,MarinaFinish finish,Quaternion? rotation=null,int rings=9,int sides=16,bool solid=false)
        {
            var b=Get(finish);var q=rotation??Quaternion.identity;int start=b.vertices.Count,firstIndex=b.indices.Count;
            for(int y=0;y<=rings;y++)for(int x=0;x<=sides;x++)
            {
                float a=x*Mathf.PI*2/sides,t=y*Mathf.PI/rings;Vector3 n=new(Mathf.Sin(t)*Mathf.Cos(a),Mathf.Cos(t),Mathf.Sin(t)*Mathf.Sin(a));
                Vector3 normal=new Vector3(n.x/radius.x,n.y/radius.y,n.z/radius.z).normalized;
                b.Vertex(center+q*Vector3.Scale(n,radius),q*normal,new Vector2(x/(float)sides,y/(float)rings));
            }
            for(int y=0;y<rings;y++)for(int x=0;x<sides;x++){int i=start+y*(sides+1)+x;var n=(b.normals[i]+b.normals[i+1]+b.normals[i+sides+1]).normalized;b.Triangle(i,i+1,i+sides+1,n);b.Triangle(i+1,i+sides+2,i+sides+1,n);}
            if(solid)
            {
                int offset=collision.vertices.Count;
                for(int i=start;i<b.vertices.Count;i++)collision.Vertex(b.vertices[i],b.normals[i],b.uv[i]);
                for(int i=firstIndex;i<b.indices.Count;i++)collision.indices.Add(offset+b.indices[i]-start);
            }
        }
        // Wide bands follow the recessed sockets and mouth across their full width.
        public void CarvingStrip(Vector3[] points,int columns,Vector3 forward,MarinaFinish finish)
        {
            var batch=Get(finish);
            int first=batch.vertices.Count;
            for(int i=0;i<points.Length;i++)
            {
                int row=i-i%columns;
                var across=points[row+columns-1]-points[row];
                var along=points[Mathf.Min(points.Length-columns,row+columns)+columns/2]-points[Mathf.Max(0,row-columns)+columns/2];
                var normal=Vector3.Cross(across,along).normalized;
                if(Vector3.Dot(normal,forward)<0)normal=-normal;
                var horizontal=Vector3.Cross(Vector3.up,forward);
                batch.Vertex(points[i],normal,new Vector2(Vector3.Dot(points[i],horizontal),points[i].y));
                if(row==0||i%columns==0)continue;
                int at=first+i;
                batch.Triangle(at-columns-1,at-columns,at,normal);
                batch.Triangle(at-columns-1,at,at-1,normal);
            }
        }
        public void CarvedLog(Func<float,float,Vector3> surface,Vector3 crown,MarinaFinish finish)
        {
            const int columns=72, rows=68;
            var batch=Get(finish);
            int first=batch.vertices.Count;
            for(int y=0;y<=rows;y++) for(int x=0;x<=columns;x++)
            {
                float a=(float)x/columns*Mathf.PI*2-Mathf.PI,t=(float)y/rows;
                batch.Vertex(surface(a,t),Vector3.zero,new Vector2(2f*x/columns,t));
            }
            int VertexAt(int x,int y)=>first+y*(columns+1)+x;
            for(int y=0;y<=rows;y++) for(int x=0;x<=columns;x++)
            {
                int k=VertexAt(x,y);
                Vector3 across=batch.vertices[VertexAt((x+1)%columns,y)]-batch.vertices[VertexAt((x+columns-1)%columns,y)];
                Vector3 along=batch.vertices[VertexAt(x,Math.Min(rows,y+1))]-batch.vertices[VertexAt(x,Math.Max(0,y-1))];
                var normal=Vector3.Cross(across,along).normalized;
                batch.normals[k]=normal;
                if(x==0||y==0)continue;
                batch.Triangle(k-columns-2,k-columns-1,k,normal);
                batch.Triangle(k-columns-2,k,k-1,normal);
            }
            int center=batch.Vertex(crown,Vector3.up,new Vector2(.5f,.5f));
            for(int x=0;x<columns;x++)
                batch.Triangle(center,first+rows*(columns+1)+x,first+rows*(columns+1)+x+1,Vector3.up);
        }

        public void BeachSurface(Vector3[,] points)
        {
            int rows = points.GetLength(0), bands = points.GetLength(1);
            var sand = Get(MarinaFinish.Sand);
            int firstSand = sand.vertices.Count, firstFloor = collision.vertices.Count;
            for (int r = 0; r < rows; r++)
                for (int b = 0; b < bands; b++)
                {
                    var p = points[r,b];
                    var tangent = points[Mathf.Min(r+1,rows-1),b] - points[Mathf.Max(r-1,0),b];
                    var slope = points[r,Mathf.Min(b+1,bands-1)] - points[r,Mathf.Max(b-1,0)];
                    var normal = Vector3.Cross(tangent,slope).normalized;
                    if (normal.y < 0) normal = -normal;
                    sand.Vertex(p,normal,new Vector2(p.x,p.z)*.25f);
                    collision.Vertex(p,normal,Vector2.zero);
                }
            void Stitch(Batch batch,int first)
            {
                for (int r = 0; r < rows-1; r++)
                    for (int b = 0; b < bands-1; b++)
                    {
                        int i = first + r*bands + b;
                        batch.Triangle(i,i+bands,i+1,Vector3.up);
                        batch.Triangle(i+bands,i+bands+1,i+1,Vector3.up);
                    }
            }
            Stitch(sand,firstSand);
            Stitch(collision,firstFloor);
        }
        public void ArcSlab(Vector3 center,Vector2 inner,Vector2 outer,float height,float from,float to,MarinaFinish finish,bool solid=true,int segments=48)
        {
            var b=Get(finish);
            Vector3 P(float angle,Vector2 r,float y){float a=angle*Mathf.Deg2Rad;return center+new Vector3(Mathf.Sin(a)*r.x,y,Mathf.Cos(a)*r.y);}
            for(int i=0;i<segments;i++)
            {
                float a=Mathf.Lerp(from,to,i/(float)segments),d=Mathf.Lerp(from,to,(i+1f)/segments);
                Vector3 i0=P(a,inner,0),i1=P(d,inner,0),o0=P(a,outer,0),o1=P(d,outer,0),up=Vector3.up*height;
                void Q(Vector3 v0,Vector3 v1,Vector3 v2,Vector3 v3,Vector3 n){Quad(b,v0,v1,v2,v3,n);if(solid)Quad(collision,v0,v1,v2,v3,n);}
                Q(i0+up,i1+up,o0+up,o1+up,Vector3.up);Q(o0,o1,i0,i1,Vector3.down);
                Vector3 outward=Vector3.ProjectOnPlane((o0+o1)*.5f-center,Vector3.up).normalized;
                Q(o0,o1,o0+up,o1+up,outward);Q(i1,i0,i1+up,i0+up,-outward);
                if(i==0)Q(i0,o0,i0+up,o0+up,(i0-i1).normalized);
                if(i==segments-1)Q(o1,i1,o1+up,i1+up,(i1-i0).normalized);
            }
        }
        public void BeveledStepEdge(Vector3 center, float innerRadius, float outerRadius, float height,
            MarinaFinish finish)
        {
            const int sides = 48;
            var surface = Get(finish);
            Vector3 Radial(int side)
            {
                float angle = side * (Mathf.PI * 2 / sides);
                return new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
            }
            for (int side = 0; side < sides; side++)
            {
                var first = Radial(side);
                var next = Radial((side + 1) % sides);
                var outerFirst = center + first * outerRadius;
                var outerNext = center + next * outerRadius;
                var innerFirst = center + first * innerRadius + Vector3.up * height;
                var innerNext = center + next * innerRadius + Vector3.up * height;
                var outward = (first + next).normalized;
                var normal = (Vector3.up * (outerRadius - innerRadius) + outward * height).normalized;
                Quad(surface, outerFirst, outerNext, innerFirst, innerNext, normal);
                Quad(collision, outerFirst, outerNext, innerFirst, innerNext, normal);
            }
        }

        public void WalkStrip(Vector3 from,Vector3 to,Vector3 halfWidth)
        {WalkQuad(from-halfWidth,to-halfWidth,from+halfWidth,to+halfWidth);}

        public void WalkQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float thickness = 0)
        {
            Quad(collision, a, b, c, d, Vector3.up);
            if (thickness <= 0) return;
            var drop = Vector3.up * thickness;
            Quad(collision, a - drop, b - drop, c - drop, d - drop, Vector3.down);
        }

        public void Disk(Vector3 center,float radius,float height,MarinaFinish finish,bool solid=true,int sides=48)
        {ArcSlab(center,Vector2.zero,Vector2.one*radius,height,0,360,finish,solid,sides);}
        public void Tube(IList<Vector3> points,float radius,MarinaFinish finish,int sides=10,bool solid=false,float endRadius=-1)
        {
            var b=Get(finish);int start=b.vertices.Count;var u=Vector3.zero;
            for(int i=0;i<points.Count;i++)
            {
                var tangent=(points[Mathf.Min(i+1,points.Count-1)]-points[Mathf.Max(0,i-1)]).normalized;
                // Carry the previous ring's side along the curve. Picking it fresh per ring flipped it
                // where a leaning palm trunk tilted past 18 degrees, which pinched one segment (Q39).
                if(i>0)u=Vector3.ProjectOnPlane(u,tangent).normalized;
                if(u.sqrMagnitude<.5f)u=Vector3.Cross(tangent,Mathf.Abs(tangent.y)>.95f?Vector3.forward:Vector3.up).normalized;
                var v=Vector3.Cross(tangent,u);
                float r=endRadius>=0?Mathf.Lerp(radius,endRadius,i/(float)(points.Count-1)):radius;
                for(int j=0;j<=sides;j++){float a=j*Mathf.PI*2/sides;var n=u*Mathf.Cos(a)+v*Mathf.Sin(a);b.Vertex(points[i]+n*r,n,new Vector2(j/(float)sides,i*.15f));}
            }
            for(int i=0;i<points.Count-1;i++)for(int j=0;j<sides;j++)
            {
                int n=start+i*(sides+1)+j;Vector3 normal=(b.normals[n]+b.normals[n+1]).normalized;
                b.Triangle(n,n+1,n+sides+1,normal);b.Triangle(n+1,n+sides+2,n+sides+1,normal);
                if(solid)Quad(collision,b.vertices[n],b.vertices[n+1],b.vertices[n+sides+1],b.vertices[n+sides+2],normal);
            }
            for(int end=0;end<2;end++)
            {
                int row=start+(end==0?0:points.Count-1)*(sides+1);var c=points[end==0?0:points.Count-1];var n=(points[end==0?0:points.Count-1]-points[end==0?1:points.Count-2]).normalized;
                for(int j=0;j<sides;j++)Quad(b,c,b.vertices[row+j],c,b.vertices[row+j+1],n);
            }
        }
        public void Beam(Vector3 a,Vector3 b,float radius,MarinaFinish finish,bool solid=false)=>Tube(new[]{a,b},radius,finish,10,solid);
        public void Leaf(Vector3 root,Vector3 direction,float length,float width,float arch,MarinaFinish finish)
        {
            var b=Get(finish);var side=Vector3.Cross(Vector3.up,direction).normalized;int start=b.vertices.Count;
            for(int i=0;i<=6;i++)
            {
                float t=i/6f,w=Mathf.Sin(t*Mathf.PI)*width;var p=root+direction*length*t+Vector3.up*(Mathf.Sin(t*Mathf.PI)*arch-.4f*t*t*length);
                Vector3 n=(Vector3.up-direction*.2f).normalized;
                b.Vertex(p-side*w,n,new Vector2(0,t));b.Vertex(p+Vector3.up*w*.16f,n,new Vector2(.5f,t));b.Vertex(p+side*w,n,new Vector2(1,t));
            }
            // Give leaf undersides their own normals and winding so palms remain full from below.
            int backOffset=b.vertices.Count-start;
            for(int i=0;i<backOffset;i++)b.Vertex(b.vertices[start+i],-b.normals[start+i],b.uv[start+i]);
            for(int i=0;i<6;i++)for(int j=0;j<2;j++)
            {
                int a=start+i*3+j;
                b.Triangle(a,a+1,a+3,Vector3.up);b.Triangle(a+1,a+4,a+3,Vector3.up);
                a+=backOffset;
                b.Triangle(a,a+1,a+3,Vector3.down);b.Triangle(a+1,a+4,a+3,Vector3.down);
            }
        }
        // A see-through glass sheet (both faces drawn), e.g. one pane of a window wall.
        public void Pane(Vector3 a,Vector3 b,Vector3 c,Vector3 d,MarinaFinish finish,bool solid=false)
        {
            var n=Vector3.Cross(b-a,c-a).normalized;
            Quad(Get(finish),a,b,c,d,n);Quad(Get(finish),a,b,c,d,-n);
            if(solid){Quad(collision,a,b,c,d,n);Quad(collision,a,b,c,d,-n);}
        }
        // Height of a CurvedRoof's surface at a point, for walls that should meet it.
        public static float CurvedRoofHeight(Vector3 center,float width,float depth,float rise,float worldX,float worldZ)
        {
            float x=Mathf.Clamp((worldX-center.x)/(width*.5f),-1,1),z=(worldZ-center.z)/(depth*.5f);
            return center.y+rise*Mathf.Pow(Mathf.Max(0,1-x*x),.62f)-.12f*z*z;
        }
        public void CurvedRoof(Vector3 center,float width,float depth,float rise,MarinaFinish finish, bool striped = false)
        {
            bool net=finish==MarinaFinish.NetCloth;
            var b=Get(finish);const int nx=40,nz=12;int start=b.vertices.Count;
            Vector3 P(float x,float z)
            {
                var point=center+new Vector3(x*width*.5f,rise*Mathf.Pow(Mathf.Max(0,1-x*x),.62f)-.12f*z*z,z*depth*.5f);
                return net && MayhemMarina.UseBlenderArt ? MayhemMarina.FitCanopyToShop(point) : point;
            }
            for(int iz=0;iz<=nz;iz++)for(int ix=0;ix<=nx;ix++)
            {
                float x=ix*2f/nx-1,z=iz*2f/nz-1;var p=P(x,z);
                var dx=P(Mathf.Clamp(x+.002f,-1,1),z)-P(Mathf.Clamp(x-.002f,-1,1),z);var dz=P(x,z+.002f)-P(x,z-.002f);
                b.Vertex(p,Vector3.Cross(dz,dx).normalized,new Vector2(ix/(float)nx*3,iz/(float)nz*2));
            }
            var lining=Get(MarinaFinish.CanopyLining);
            for(int z=0;z<nz;z++)for(int x=0;x<nx;x++)
            {
                int i=start+z*(nx+1)+x;
                var a=b.vertices[i];var right=b.vertices[i+1];
                var back=b.vertices[i+nx+1];var far=b.vertices[i+nx+2];
                if(striped && x/5%2==1)
                    Quad(Get(MarinaFinish.CandyCream),a,right,back,far,b.normals[i]);
                else
                {
                    b.Triangle(i,i+1,i+nx+1,Vector3.up);
                    b.Triangle(i+1,i+nx+2,i+nx+1,Vector3.up);
                }
                Quad(collision,a,right,back,far,Vector3.up);
                var drop=Vector3.up*.14f;
                Quad(collision,a-drop,right-drop,back-drop,far-drop,Vector3.down);
                if(!net)Quad(lining,a-drop,right-drop,back-drop,far-drop,Vector3.down);
            }
            for(int side=-1;side<=1;side+=2)
            {
                var line=new List<Vector3>();
                for(int i=0;i<=nx;i++){var p=P(i*2f/nx-1,side);line.Add(p);}
                Tube(line,.12f,MarinaFinish.Ivory,10);
            }
            for(int rib=0;rib<=4;rib++)
            {
                float z=Mathf.Lerp(-1,1,rib/4f);var line=new List<Vector3>();for(int i=0;i<=32;i++)line.Add(P(i/16f-1,z)-Vector3.up*.20f);
                Tube(line,.13f,MarinaFinish.Wood,10);
            }
            for(int panel=1;panel<8;panel++)
            {
                float x=panel/4f-1;var line=new List<Vector3>();for(int i=0;i<=nz;i++)line.Add(P(x,i*2f/nz-1)+Vector3.up*.012f);
                Tube(line,.018f,MarinaFinish.Ivory,6);
            }
        }
        public void Flush(Transform root,float waterHeight)
        {
            foreach(var entry in batches)
            {
                if (entry.Key is MarinaFinish.Stone or MarinaFinish.Wood or MarinaFinish.DarkWood)
                {
                    // Project in map metres so adjacent planks and slabs have a consistent grain scale.
                    float scale = entry.Key == MarinaFinish.Stone ? .5f / 1.55f : .62f;
                    for (int i = 0; i < entry.Value.vertices.Count; i++)
                    {
                        var p = entry.Value.vertices[i];
                        var n = entry.Value.normals[i];
                        var uv = Mathf.Abs(n.y) >= Mathf.Max(Mathf.Abs(n.x), Mathf.Abs(n.z))
                            ? new Vector2(p.x, p.z) : Mathf.Abs(n.x) > Mathf.Abs(n.z)
                                ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
                        entry.Value.uv[i] = uv * scale;
                    }
                }
                string objectName = "Marina Ãƒâ€š� "+entry.Key;
                var mesh = MayhemMarina.UseBlenderArt && entry.Key is (MarinaFinish.Rock or MarinaFinish.Sand)
                    ? MayhemMarina.LoadShoreRelief(entry.Key) : null;
                if (!mesh)
                {
                    mesh = Make(entry.Value, objectName);
                    if (ScanFor(entry.Key) != null || entry.Key is MarinaFinish.StudioBark or MarinaFinish.StudioBarkRings || MarinaPodium.IsPodiumFinish(entry.Key))
                        mesh.RecalculateTangents();
                }
                meshes.Add(mesh);
                RenderTriangles += (int)mesh.GetIndexCount(0)/3;
                var go=new GameObject(objectName,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(root,false);go.GetComponent<MeshFilter>().sharedMesh=mesh;
                var material = entry.Key switch
                {
                    MarinaFinish.StudioLeaf => StudioLeaf,
                    MarinaFinish.StudioLeafLight => StudioLeafLight,
                    MarinaFinish.StudioLeafSun => StudioLeafSun,
                    MarinaFinish.StudioBark => StudioBark,
                    MarinaFinish.StudioBarkRings => StudioBarkRings,
                    // Podium metals are shared by every mesh that uses them and are never freed here.
                    _ when MarinaPodium.IsPodiumFinish(entry.Key) => MarinaPodium.Material(entry.Key),
                    _ => null
                };
                if (!material) { material = MaterialFor(entry.Key); materials.Add(material); }
                var renderer=go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial=material;
                if (entry.Key == MarinaFinish.TerminalGlass)
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                finishedRenderers[entry.Key]=renderer;
                if(entry.Key==MarinaFinish.Sand&&material.HasProperty("_WaterHeight"))
                    material.SetFloat("_WaterHeight",waterHeight);
            }
            CollisionMesh=Make(collision,"Marina walkable architecture");meshes.Add(CollisionMesh);batches.Clear();
        }
        static string ScanFor(MarinaFinish finish) => finish switch
        {
            MarinaFinish.Stone => "Tile",
            MarinaFinish.Rock or MarinaFinish.RockChunk => "Rock",
            MarinaFinish.Wood or MarinaFinish.DarkWood => "Deck",
            MarinaFinish.CarvedWood => "Carving",
            _ => null
        };

        static void ApplyCoastalScan(MarinaFinish finish, Material material)
        {
            var scan = ScanFor(finish);
            if (scan == null) return;
            const string prefix = "MayhemMarina/Studio/Coastal";
            var albedo = Resources.Load<Texture2D>(prefix + scan);
            var normal = Resources.Load<Texture2D>(prefix + scan + "Normal");
            if (albedo)
            {
                material.SetTexture("_BaseMap", albedo);
                material.SetFloat("_SmoothnessTextureChannel", 1);
                material.SetFloat("_Smoothness", 1);
                material.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                material.SetColor("_BaseColor", finish == MarinaFinish.DarkWood ? new Color(.52f,.40f,.35f) : Color.white);
            }
            if (normal)
            {
                material.EnableKeyword("_NORMALMAP");
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", finish == MarinaFinish.Stone ? .25f : .55f);
            }
        }

        static void ApplyBakedFinish(MarinaFinish finish, Material material)
        {
            const string path="MayhemMarina/Studio/Physical";
            if (finish >= MarinaFinish.ShellPaint && finish <= MarinaFinish.CharcoalPaint)
            {
                string color=finish.ToString().Replace("Paint","");
                var pigment=Resources.Load<Texture2D>(path+color);
                if (pigment)
                {
                    material.SetTexture("_BaseMap",pigment);
                    material.SetColor("_BaseColor",Color.white);
                    material.SetFloat("_Smoothness",.35f);
                }
                return;
            }
            if (finish is MarinaFinish.Glass or MarinaFinish.TerminalGlass)
            {
                material.SetFloat("_Smoothness",.935f);
                return;
            }
            bool metal=finish is MarinaFinish.Metal or MarinaFinish.Brass;
            bool enamel=finish is MarinaFinish.Ivory or MarinaFinish.Coral or MarinaFinish.Teal;
            if (!metal && !enamel) return;
            var mask=Resources.Load<Texture2D>(path+(metal?"MetalWear":"EnamelWear"));
            if (!mask) return;
            material.SetTexture("_MetallicGlossMap",mask);
            material.SetFloat("_Smoothness",1);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        static Mesh Make(Batch b,string name)
        {var m=new Mesh{name=name,indexFormat=IndexFormat.UInt32};m.SetVertices(b.vertices);m.SetNormals(b.normals);m.SetUVs(0,b.uv);
            if(b.sway.Count>0){while(b.sway.Count<b.vertices.Count)b.sway.Add(Vector2.zero);m.SetUVs(3,b.sway);}
            m.SetTriangles(b.indices,0);m.RecalculateBounds();return m;}
        public static Material MaterialFor(MarinaFinish finish)
        {
            Color[] colors={new(1,.94f,.81f),new(.93f,.80f,.63f),new(.83f,.51f,.28f),new(.51f,.31f,.19f),new(1,.25f,.32f),new(.10f,.47f,.44f),new(.95f,.045f,.06f),new(.075f,.79f,.29f),new(.57f,.12f,.85f),new(.12f,.43f,.17f),new(.43f,.68f,.19f),new(.80f,.63f,.40f),new(.64f,.57f,.46f),new(.10f,.16f,.19f),new(.69f,.40f,.12f),new(1,.74f,.34f),new(1,.89f,.70f),new(.28f,.77f,.68f),new(.98f,.41f,.43f),new(.15f,.56f,.64f,.19f),new(1,.95f,.84f),new(1,.33f,.38f),new(.68f,.48f,.92f),new(.29f,.85f,.69f),new(.12f,.055f,.19f),new(1,.94f,.79f),new(1,.95f,.86f)};
            var sandShader=finish==MarinaFinish.Sand?Shader.Find("Candy Tropical/Sand"):null;
            var m=new Material(sandShader?sandShader:Shader.Find("Universal Render Pipeline/Lit"))
                {name="Marina "+finish,enableInstancing=true};
            m.SetColor("_BaseColor",finish switch
            {
                MarinaFinish.CarvedWood => new Color(.36f,.23f,.14f),
                // Loose rock pieces look like Rock but stay when the sculpted shore replaces Rock (Q56).
                MarinaFinish.RockChunk => colors[(int)MarinaFinish.Rock],
                MarinaFinish.Sand => new Color(.89f,.84f,.76f),
                MarinaFinish.BlueLed => new Color(.10f,.39f,1f),
                MarinaFinish.TerminalGlass => new Color(.65f,.87f,.95f,.085f),
                MarinaFinish.ShellPaint => new Color(.96f,.87f,.70f),
                MarinaFinish.LagoonPaint => new Color(.075f,.62f,.67f),
                MarinaFinish.JadePaint => new Color(.20f,.55f,.32f),
                MarinaFinish.OchrePaint => new Color(.85f,.60f,.20f),
                MarinaFinish.VermilionPaint => new Color(.71f,.18f,.14f),
                MarinaFinish.CharcoalPaint => new Color(.145f,.09f,.08f),
                _ => colors[(int)finish]
            });
            if(sandShader)
            {
                m.SetFloat("_CatwalksCoast",1);
                m.SetFloat("_CoastDayWater",1);
                var grain=Resources.Load<Texture2D>("MayhemMarina/Studio/CoastalSand");
                var caustics=Resources.Load<Texture2D>("CandyScenery/CatwalksRefractedLight");
                m.SetFloat("_CoastHasGrain",grain?1:0);
                var detail=Resources.Load<Texture2D>("MayhemMarina/Studio/CoastalSandDetail");
                if(detail) { m.SetTexture("_ShoreDetail",detail); m.SetFloat("_ShoreDetailAmount",1); }
                if(grain)m.SetTexture("_CoastSandGrain",grain);
                if(caustics)m.SetTexture("_CoastCaustics",caustics);
                return m;
            }
            float gloss=finish switch
            {
                MarinaFinish.CanopyLining => .23f,
                MarinaFinish.Red or MarinaFinish.Green or MarinaFinish.Purple => .74f,
                MarinaFinish.Stone => .29f,
                MarinaFinish.Wood => .48f,
                MarinaFinish.CandyCream or MarinaFinish.CandyCoral or MarinaFinish.CandyLilac
                    or MarinaFinish.CandyMint or MarinaFinish.CandyGrape => .70f,
                MarinaFinish.CreamFabric or MarinaFinish.MintFabric or MarinaFinish.CoralFabric => .24f,
                _ => .46f,
            };
            m.SetFloat("_Smoothness",finish >= MarinaFinish.ShellPaint ? .24f : gloss);
            m.SetFloat("_Metallic",finish is MarinaFinish.Metal or MarinaFinish.Brass ? .42f : 0f);
            if(finish is MarinaFinish.CanopyLining or MarinaFinish.Leaf or MarinaFinish.LeafLight)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor",colors[(int)finish].linear *
                    (finish==MarinaFinish.CanopyLining ? .24f : .085f));
            }
            if(finish>=MarinaFinish.CandyCream && finish<MarinaFinish.CandyGrape)
            {
                m.EnableKeyword("_EMISSION");
                float tintFloor=finish is MarinaFinish.CandyLilac or MarinaFinish.CandyMint ? .42f : .075f;
                m.SetColor("_EmissionColor",colors[(int)finish]*tintFloor);
            }
            if(finish is MarinaFinish.Glass or MarinaFinish.TerminalGlass)
            {
                m.SetFloat("_Surface",1);m.SetFloat("_ZWrite",0);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);m.SetFloat("_Smoothness",.88f);m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.SetOverrideTag("RenderType","Transparent");m.renderQueue=3000;
            }
            if (finish == MarinaFinish.TerminalGlass)
            {
                // Keep the light tint from the first frame, while the lobby probe is still capturing.
                m.SetFloat("_EnvironmentReflections", 0);
                m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", new Color(.19f, .30f, .37f));
            }
            if(finish==MarinaFinish.NetCloth)
            {
                // Loose cream netting: threads are nearly solid, the holes let most light and sky through.
                m.SetFloat("_Surface",1);m.SetFloat("_ZWrite",0);m.SetFloat("_Cull",0);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.SetOverrideTag("RenderType","Transparent");m.renderQueue=3000;
                m.SetTexture("_BaseMap",NetTexture());m.SetTextureScale("_BaseMap",new Vector2(14,12));m.SetFloat("_Smoothness",.15f);
            }
            if(finish==MarinaFinish.BlueLed){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",new Color(.015f,.16f,1f)*2f);}
            if(finish==MarinaFinish.Glow){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",new Color(1,.56f,.16f)*2.0f);}
            ApplyCoastalScan(finish, m);
            if (MayhemMarina.UseBlenderArt) ApplyBakedFinish(finish, m);
            return m;
        }
        static Texture2D netTexture;
        // One diamond cell of fishnet; the material tiles it across the cloth.
        static Texture2D NetTexture()
        {
            if(netTexture)return netTexture;
            const int size=64;var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float u=(x+.5f)/size,v=(y+.5f)/size;
                float d=Mathf.Max(Mathf.Abs(Mathf.Repeat(u+v,1)-.5f),Mathf.Abs(Mathf.Repeat(u-v,1)-.5f));
                float thread=Mathf.Clamp01((.09f-(.5f-d))/.03f+1);
                pixels[y*size+x]=new Color32(255,255,255,(byte)Mathf.Lerp(70,250,thread));
            }
            netTexture=new Texture2D(size,size,TextureFormat.RGBA32,true){name="Marina fishnet",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=4};
            netTexture.SetPixels32(pixels);netTexture.Apply(true,true);
            return netTexture;
        }
        public void Dispose(){foreach(var m in meshes)if(m)UnityEngine.Object.Destroy(m);foreach(var m in materials)if(m)UnityEngine.Object.Destroy(m);meshes.Clear();materials.Clear();}
    }
}
