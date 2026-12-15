using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    sealed partial class CloudView
    {
        readonly List<MeshRenderer> gardens=new List<MeshRenderer>();
        struct Sweet
        {
            public Vector3 center,radius,outward;
            public Color32 color;
        }

        void BuildGardens()
        {
            var groups=new Dictionary<Vector2Int,List<Sweet>>();
            var source=Resources.Load<TextAsset>("CloudSocial/Garden");
            using(var r=new BinaryReader(new MemoryStream(source.bytes)))
            {
                Vector3 ReadPoint()=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                while(r.BaseStream.Position<r.BaseStream.Length)
                {
                    var s=new Sweet{center=ReadPoint(),radius=ReadPoint(),outward=ReadPoint(),
                        color=new Color32(r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte())};
                    var key=new Vector2Int(Mathf.FloorToInt(s.center.x/13),Mathf.FloorToInt(s.center.z/13));
                    if(!groups.TryGetValue(key,out var group))groups.Add(key,group=new List<Sweet>());
                    group.Add(s);
                }
            }
            Resources.UnloadAsset(source);
            var shapes=new GardenMesh();
            foreach(var group in groups.Values)
            {
                foreach(var sweet in group)shapes.Grow(sweet);
                var mesh=shapes.Finish();
                gardens.Add(Scenery(transform,"Sugar orchard",mesh,glaze));
            }
            GardenDistance(eye.transform.position);
        }

        void GardenDistance(Vector3 position)
        {
            foreach(var patch in gardens)
                patch.enabled=patch.bounds.SqrDistance(position)<(patch.enabled?33*33:29*29);
        }

        sealed partial class GardenMesh
        {
            readonly List<Vector3> vertices=new List<Vector3>();
            readonly List<Vector3> normals=new List<Vector3>();
            readonly List<Color32> colors=new List<Color32>();
            readonly List<int> indices=new List<int>();
            readonly System.Random rng=new System.Random(1415);
            readonly Dictionary<int,Vector3[]> rings=new Dictionary<int,Vector3[]>();
            const float Turn=Mathf.PI*2;
            float Pick(float a,float b)=>Mathf.Lerp(a,b,(float)rng.NextDouble());
            static Color32 Tint(Color32 c,float light)=>new Color32(
                (byte)Mathf.Min(c.r*light,255),(byte)Mathf.Min(c.g*light,255),(byte)Mathf.Min(c.b*light,255),c.a);

            void Vertex(Vector3 p,Vector3 n,Color32 c)
            {
                vertices.Add(p); normals.Add(n); colors.Add(c);
            }

            void Triangle(int a,int b,int c)
            {
                indices.Add(a);indices.Add(b);indices.Add(c);
            }

            void Bonbon(Vector3 p,Vector3 scale,Color32 tint,int count)
            {
                int first=vertices.Count,rows=count/2;
                if(!rings.TryGetValue(count,out var dirs))
                {
                    dirs=new Vector3[count*(rows+1)];
                    for(int i=0;i<=rows;i++)
                    for(int j=0;j<count;j++)
                    {
                        float a=Turn*j/count,b=Mathf.PI*(i/(float)rows-.5f);
                        dirs[i*count+j]=new Vector3(Mathf.Cos(a)*Mathf.Cos(b),Mathf.Sin(b),Mathf.Sin(a)*Mathf.Cos(b));
                    }
                    rings.Add(count,dirs);
                }
                for(int i=0;i<dirs.Length;i++)
                {
                    Vector3 n=dirs[i];
                    Vertex(p+Vector3.Scale(n,scale),n,Tint(tint,.94f+.17f*n.y));
                    if(i>=rows*count)continue;
                    int a=first+i,b=(i+1)%count==0?a+1-count:a+1;
                    if(i>=count)Triangle(a,a+count,b);
                    if(i<(rows-1)*count)Triangle(b,a+count,b+count);
                }
            }

            void Petal(Vector3 root,Vector3 axis,Vector3 direction,float size,float width,Color32 tint)
            {
                int first=vertices.Count;
                Vector3 side=Vector3.Cross(axis,direction);
                for(int j=0;j<=5;j++)
                {
                    float u=j*.2f;
                    float arch=Mathf.Sin(Mathf.PI*u);
                    var p=root+size*(direction*u+axis*(.34f*arch+.24f*u));
                    var n=(axis-direction*(1.07f*Mathf.Cos(Mathf.PI*u)+.24f)).normalized;
                    var span=side*(size*width*(.015f+arch));
                    Vertex(p-span,n-side*.32f,Tint(tint,.84f));
                    Vertex(p+n*size*.071f*arch,n,Tint(tint,1.24f));
                    Vertex(p+span,n+side*.32f,tint);
                    if(j==0)continue;
                    int a=first+j*3-3;
                    for(int k=a;k<a+2;k++)
                    {
                        Triangle(k,k+3,k+1);Triangle(k+1,k+3,k+4);
                    }
                }
            }

            public void Grow(Sweet s)
            {
                float r=s.radius.x;
                bool crown=r>.37f;
                var tint=s.color;
                tint.a=(byte)(crown?157:184);
                Bonbon(s.center,s.radius*(r>.8f?1.009f:1.022f),tint,crown?20:12);
                var n=s.outward;
                if(n.y<-.65f)return;
                var right=Vector3.Cross(n,Mathf.Abs(n.y)>.93f?Vector3.forward:Vector3.up).normalized;
                var up=Vector3.Cross(n,right);
                float rotation=Pick(0,Turn);
                Vector3 Fan(float a)=>right*Mathf.Cos(a)+up*Mathf.Sin(a);
                var basePoint=s.center+Vector3.Scale(n,s.radius)*.96f;
                bool flower=crown&&Pick(0,1)<.56f;
                int leaves=flower?3:2;
                float length=Mathf.Min(.54f,r*Pick(.56f,.86f));
                if(!crown||flower||Pick(0,1)<.58f)
                    for(int j=0;j<leaves;j++)
                        Petal(basePoint,n,Fan(rotation+j*2.38f),length*Pick(.8f,1.15f),.245f,
                            j==0?new Color32(22,155,119,140):new Color32(125,202,73,148));
                if(!flower)return;
                var heart=basePoint+n*.078f;
                Color32 petal=tint.g>tint.r?new Color32(255,122,160,152):new Color32(255,236,196,152);
                for(int j=0;j<5;j++)
                    Petal(heart,n,Fan(rotation+j*Turn/5),length*.69f,.44f,petal);
                Bonbon(heart+n*.037f,Vector3.one*length*.18f,new Color32(255,190,47,195),8);
            }

            public Mesh Finish()
            {
                var mesh=new Mesh{name="Orchard detail"};
                if(vertices.Count>65534)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetTriangles(indices,0);
                mesh.UploadMeshData(true);
                vertices.Clear();normals.Clear();colors.Clear();indices.Clear();
                return mesh;
            }
        }
    }
}
