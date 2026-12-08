using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    internal static class TwinCalderaRock
    {
        internal static bool IsOrganPipe(string name) =>
            name.StartsWith("Organ pipe ", System.StringComparison.Ordinal);

        internal static bool IsPipeCrown(string name) =>
            IsOrganPipe(name) && name.EndsWith(" crown", System.StringComparison.Ordinal);

        // Eight clipped corners and a broken crown give each stone a distinct
        // silhouette. Both the visible rock and collision use these faces.
        internal static void Fit(CastleBlock block,TwinCalderaLayout.Piece piece,int index,Material material)
        {
            var go=block.gameObject;
            go.name=piece.name;
            block.appearance=null;
            foreach(Transform child in block.visualRoot) child.gameObject.SetActive(false);
            var box=go.GetComponent<BoxCollider>();
            block.UseOriginalTraversal();
            box.enabled=false;
            var mesh=piece.hull!=null?Hull(piece,index):Shape(piece,index);
            var hull=go.GetComponent<MeshCollider>();
            hull.sharedMaterial=box.sharedMaterial;
            hull.convex=true;
            // The imported pipes interlock horizontally. Leave clearance for loose rocks
            // while keeping the visible shape and the survivor's climbing contact intact.
            var physicsMesh = IsPipeCrown(piece.name) ? NarrowPipeHull(mesh) : mesh;
            hull.sharedMesh=physicsMesh;
            hull.excludeLayers=(1<<Layers.Survivor)|(1<<Layers.Surface);

            hull.layerOverridePriority=11;
            var skin=new GameObject("Survivor contact");
            skin.transform.SetParent(go.transform,false);
            skin.layer=Layers.Surface;
            var traversal=skin.AddComponent<MeshCollider>();
            traversal.convex=true;
            traversal.sharedMesh=mesh;
            traversal.excludeLayers=~(1<<Layers.Survivor);
            traversal.includeLayers=1<<Layers.Survivor;
            traversal.layerOverridePriority=12;
            var stone=new GameObject("Visual");
            stone.transform.SetParent(block.visualRoot,false);
            var chipped = ChipCorner(mesh, piece.placement.Size, index, piece.kind);
            stone.AddComponent<MeshFilter>().sharedMesh=chipped;
            stone.AddComponent<MeshRenderer>().sharedMaterial=material;
            var cleanup=stone.AddComponent<TwinCalderaMeshLifetime>();
            cleanup.mesh=mesh;
            cleanup.chipped=chipped;
            cleanup.physicsMesh=physicsMesh;

        }

        static Mesh NarrowPipeHull(Mesh source)
        {
            var mesh = Object.Instantiate(source);
            mesh.name = source.name + " physics hull";
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i].x *= .86f;
                vertices[i].z *= .86f;
            }
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            return mesh;
        }

        // Slice a shallow corner off the render mesh. Clip in local coordinates
        // so the exposed cleavage plane follows this individual stone after a pull.
        static Mesh ChipCorner(Mesh source, Vector3 size, int seed, int kind)
        {
            var random = new System.Random(seed);
            float Direction() => (float)(random.NextDouble()+.45)*(random.Next(2)==0 ? -1 : 1);
            var normal = new Vector3(Direction(),Direction(),Direction()).normalized;
            var points = source.vertices;
            float support = float.NegativeInfinity;
            foreach (var p in points) support = Mathf.Max(support, Vector3.Dot(normal,p));
            float unitPerMetre = new Vector3(normal.x/Mathf.Max(.01f,size.x),
                normal.y/Mathf.Max(.01f,size.y), normal.z/Mathf.Max(.01f,size.z)).magnitude;
            float cut = support - Mathf.Min(.105f, (.045f+.085f*(float)random.NextDouble())*unitPerMetre);
            var vertices = new List<Vector3>(points.Length+24);
            var indices = new List<int>(points.Length+48);
            var rim = new List<Vector3>();
            var polygon = new Vector3[4];
            var tris = source.triangles;
            for (int i=0;i<tris.Length;i+=3)
            {
                int count=0;
                for(int edge=0;edge<3;edge++)
                {
                    Vector3 p=points[tris[i+edge]], q=points[tris[i+(edge+1)%3]];
                    float a=Vector3.Dot(normal,p)-cut, b=Vector3.Dot(normal,q)-cut;
                    if(a<=0) polygon[count++]=p;
                    if((a>0)==(b>0)) continue;
                    Vector3 hit=Vector3.LerpUnclamped(p,q,a/(a-b));
                    polygon[count++]=hit;
                    bool known=false;
                    foreach(var r in rim) if((r-hit).sqrMagnitude<1e-10f){known=true;break;}
                    if(!known)rim.Add(hit);
                }
                if(count<3)continue;
                int first=vertices.Count;
                for(int j=0;j<count;j++)vertices.Add(polygon[j]);
                for(int j=1;j<count-1;j++){indices.Add(first);indices.Add(first+j);indices.Add(first+j+1);}
            }
            if(rim.Count<3)return source;
            Vector3 center=Vector3.zero;
            foreach(var p in rim)center+=p;
            center/=rim.Count;
            Vector3 u=Vector3.Cross(normal,Vector3.up).normalized, v=Vector3.Cross(normal,u);
            float Angle(Vector3 p)=>Mathf.Atan2(Vector3.Dot(p-center,v),Vector3.Dot(p-center,u));
            rim.Sort((p,q)=>Angle(p).CompareTo(Angle(q)));
            int cap=vertices.Count;
            vertices.Add(center);vertices.AddRange(rim);
            for(int j=0;j<rim.Count;j++){indices.Add(cap);indices.Add(cap+1+j);indices.Add(cap+1+(j+1)%rim.Count);}
            var uv=new Vector2[vertices.Count];
            for(int i=0;i<uv.Length;i++)uv[i]=new Vector2(kind,seed);
            var result=new Mesh{name=source.name+" chipped surface"};
            result.SetVertices(vertices);result.SetTriangles(indices,0);result.uv=uv;
            result.RecalculateNormals();result.RecalculateBounds();
            return result;
        }

        // A Blender piece: one vertex per triangle corner keeps every face flat-shaded.
        // uv.x tells the basalt shader which rock this is (0 = the original basalt).
        static Mesh Hull(TwinCalderaLayout.Piece p, int seed)
        {
            int n=p.triangles.Length;
            var v=new Vector3[n];var uv=new Vector2[n];var tri=new int[n];
            for(int i=0;i<n;i++){v[i]=p.hull[p.triangles[i]];uv[i]=new Vector2(p.kind,seed);tri[i]=i;}
            var mesh=new Mesh{name=p.name};
            mesh.vertices=v;mesh.uv=uv;mesh.triangles=tri;
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh Shape(TwinCalderaLayout.Piece p,int seed)
        {
            var v=new List<Vector3>(48);
            var tri=new List<int>(84);
            void Face(params Vector3[] points)
            {
                int start=v.Count;
                v.AddRange(points);
                for(int i=1;i<points.Length-1;i++)
                {tri.Add(start);tri.Add(start+i);tri.Add(start+i+1);}
            }
            float cut=.055f+.018f*(seed%5);
            Vector2[] outline={new(-.5f+cut,-.5f),new(-.5f,-.5f+cut),new(-.5f,.5f-cut),
                new(-.5f+cut,.5f),new(.5f-cut,.5f),new(.5f,.5f-cut),new(.5f,-.5f+cut),new(.5f-cut,-.5f)};
            var lo=new Vector3[8]; var hi=new Vector3[8];
            for(int i=0;i<8;i++)
            {
                Vector2 uv=outline[i];
                lo[i]=new Vector3(uv.x,-.5f+p.bottomRise*uv.y/p.placement.Size.y,uv.y);
                hi[i]=new Vector3(uv.x*p.taper+p.lean,.5f+p.topRise*uv.y/p.placement.Size.y,uv.y*p.taper);
            }
            Face(hi);
            for(int i=0;i<8;i++){int j=(i+1)%8;Face(lo[i],lo[j],hi[j],hi[i]);}
            System.Array.Reverse(lo);Face(lo);
            var mesh=new Mesh {name=p.name};
            var surfaceData = new List<Vector2>(v.Count);
            for (int i=0;i<v.Count;i++) surfaceData.Add(new Vector2(p.kind,seed));
            mesh.SetVertices(v);mesh.SetUVs(0,surfaceData);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            return mesh;
        }
    }

    internal sealed class TwinCalderaMeshLifetime : MonoBehaviour
    {
        internal Mesh mesh, chipped, physicsMesh;

        void OnDestroy()
        {

            if(chipped && chipped!=mesh)Destroy(chipped);
            if(physicsMesh && physicsMesh!=mesh)Destroy(physicsMesh);
            if(mesh)Destroy(mesh);
        }
    }
}
