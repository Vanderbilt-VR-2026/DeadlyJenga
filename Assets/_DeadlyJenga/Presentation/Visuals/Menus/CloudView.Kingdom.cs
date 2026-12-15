using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.Presentation
{
    sealed partial class CloudView
    {
        readonly List<Material> skylineMaterials=new List<Material>();
        Transform tram,drift;
        const int Segments=64;

        MeshRenderer Scenery(Transform parent,string title,Mesh mesh,Material material)
        {
            parcels.Add(mesh);
            var go=new GameObject(title);
            go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return renderer;
        }

        Material SkylineMaterial(Shader shader,string keyword)
        {
            var mat=new Material(shader);
            if(keyword!=null)mat.EnableKeyword(keyword);
            skylineMaterials.Add(mat);
            return mat;
        }

        static Vector3 Rail(float u,float v)
        {
            float t=u-.5f;
            return new Vector3(-2+44*t,3.5f+14.667f*(.34f+(v-.34f)*(.48f+.49f*u)),4+5*t-4*t*t);
        }

        void District(Transform parent,Shader shader,string title,float x,float y,float z,float width,float curve,float slope)
        {
            var mesh=new Mesh{name=title};
            var vertices=new Vector3[2*(Segments+1)];
            var uv=new Vector2[vertices.Length];
            var indices=new int[Segments*6];
            for(int k=0;k<=Segments;k++)
            {
                float u=(float)k/Segments,t=u-.5f;
                for(int j=0;j<2;j++)
                {
                    uv[2*k+j]=new Vector2(u,j);
                    vertices[2*k+j]=title=="02-Viaduct"?Rail(u,j):
                        new Vector3(x+t*width,y+j*width/3,z+4*curve*t*t+slope*t);
                }
                if(k==Segments)break;
                int a=k*2,b=k*6;
                indices[b]=a;indices[b+1]=a+1;indices[b+2]=a+2;
                indices[b+3]=a+1;indices[b+4]=a+3;indices[b+5]=a+2;
            }
            mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=indices;
            mesh.RecalculateNormals();
            var mat=SkylineMaterial(shader,null);
            mat.mainTexture=Resources.Load<Texture2D>("CloudSocial/"+title);
            Scenery(parent,title,mesh,mat);
        }

        void BuildKingdom()
        {
            var shader=Resources.Load<Shader>("CloudSocial/Kingdom");
            var root=new GameObject("Bonbon Heights").transform;
            root.SetParent(transform,false);
            root.position=new Vector3(-152,49,248);
            root.rotation=Quaternion.LookRotation(new Vector3(-152,0,248));
            root.localScale=Vector3.one*1.95f;
            District(root,shader,"01-Station",-36,0,0,42,2,1);
            District(root,shader,"02-Viaduct",0,0,0,0,0,0);
            District(root,shader,"03-Hillside",29,8,9,58,2.5f,1.5f);
            District(root,shader,"04-Palace",24,15,16,61,3,-1.5f);

            var bank=SkylineMaterial(shader,"BANK");
            var shape=new SkylineShape();
            var random=new System.Random(472);
            float Range(float lo,float hi)=>Mathf.Lerp(lo,hi,(float)random.NextDouble());
            void Bank(float x,float y,float z,float w,float h,float depth,int count)
            {
                var center=new Vector3(x,y,z);
                shape.Puff(center,new Vector3(w,h,depth));
                for(int i=0;i<count;i++)
                {
                    float a=Range(0,6.283f),r=Range(.55f,1);
                    float size=Range(.25f,.85f)*h;
                    var offset=new Vector3(Mathf.Sin(a)*w*r,Range(-.55f,.6f)*h,Mathf.Cos(a)*depth*r);
                    shape.Puff(center+offset,new Vector3(size*1.3f,size,size*1.1f));
                    shape.Puff(center+offset*1.13f+Vector3.up*size*.58f,Vector3.one*size*.55f);
                }
            }
            Bank(-5,-6,9,55,8,11,33);
            Bank(-40,-2,1,19,5,6,17);
            Bank(-21,2,3,7,3,4,9);
            Bank(24,2,10,30,7,9,22);
            Bank(53,11,12,11,5,7,14);
            Bank(42,15,15,14,4,5,11);
            Bank(10,9,13,14,4,5,13);
            Bank(19,7,4,9,3,4,10);
            Bank(-21,1,18,21,5,6,11);
            Scenery(root,"Sculpted cumulus",shape.Bake(),bank);
            shape=new SkylineShape();
            Bank(-33,1,-4,12,2,3,10);
            Bank(38,10,3,8,3,4,9);
            Bank(4,7,4,6,2,2,7);
            drift=Scenery(root,"Passing mist",shape.Bake(),bank).transform;
            shape=new SkylineShape();
            shape.Coach();
            tram=Scenery(root,"Berry tram",shape.Bake(),SkylineMaterial(shader,"COACH")).transform;
            MoveSkyline();
        }

        static readonly float[] trackHeight={.425f,.442f,.46f,.475f,.488f,.498f,.508f,.518f,.526f,.535f,.548f,.565f,.61f};
        void Update()=>MoveSkyline();

        void MoveSkyline()
        {
            if(!tram)return;
            float time=Time.timeSinceLevelLoad;
            float u=.05f+.6f*Mathf.PingPong(time/24,1);
            float index=(u-.05f)*20;
            int k=Mathf.Clamp((int)index,0,trackHeight.Length-2);
            float v=Mathf.Lerp(trackHeight[k],trackHeight[k+1],index-k);
            var position=Rail(u,v);
            tram.localPosition=position+new Vector3(0,.04f,-.39f);
            var tangent=Rail(u+.05f,v+trackHeight[k+1]-trackHeight[k])-position;
            tram.localRotation=Quaternion.FromToRotation(Vector3.right,tangent.normalized);
            tram.localScale=Vector3.one*(1.13f-u*.63f);
            drift.localPosition=new Vector3(1.5f*Mathf.Sin(time*.084f),.35f*Mathf.Sin(time*.19f),0);
        }

        sealed class SkylineShape
        {
            readonly List<Vector3> points=new List<Vector3>();
            readonly List<Vector3> normals=new List<Vector3>();
            readonly List<Color> tint=new List<Color>();
            readonly List<int> indices=new List<int>();
            void Face(int a,int b,int c,int d)
            {
                indices.Add(a);indices.Add(b);indices.Add(c);
                indices.Add(a);indices.Add(c);indices.Add(d);
            }
            public Mesh Bake()
            {
                var m=new Mesh{name="Bonbon Heights"};
                m.SetVertices(points);m.SetNormals(normals);m.SetColors(tint);m.SetTriangles(indices,0);
                return m;
            }
            public void Puff(Vector3 center,Vector3 radius)
            {
                int start=points.Count;
                const int rows=8,cols=14;
                for(int j=0;j<=rows;j++)
                {
                    float angle=(j/(float)rows-.5f)*Mathf.PI;
                    for(int i=0;i<cols;i++)
                    {
                        float a=2*Mathf.PI*i/cols;
                        var n=new Vector3(Mathf.Sin(a)*Mathf.Cos(angle),Mathf.Sin(angle),Mathf.Cos(a)*Mathf.Cos(angle));
                        var p=center+Vector3.Scale(radius,n);
                        float noise=Mathf.PerlinNoise(p.x*.48f+p.z*.24f,p.y*.59f);
                        points.Add(p+(p-center)*((noise-.5f)*.19f));
                        normals.Add(new Vector3(n.x/radius.x,n.y/radius.y,n.z/radius.z).normalized);
                        tint.Add(new Color(Mathf.Clamp01(.51f+n.y*.37f+p.y*.018f),noise,0,1));
                        if(j==rows)continue;
                        int b=start+j*cols+i,c=start+j*cols+(i+1)%cols;
                        Face(b,c,c+cols,b+cols);
                    }
                }
            }
            void Box(Vector3 center,Vector3 size,Color color)
            {
                Vector3[] axes={Vector3.right,Vector3.up,Vector3.forward};
                for(int i=0;i<3;i++)
                for(int sign=-1;sign<=1;sign+=2)
                {
                    int b=points.Count;
                    Vector3 n=axes[i]*sign,u=axes[(i+1)%3]*sign,v=axes[(i+2)%3];
                    foreach(var corner in new[]{n-u-v,n+u-v,n+u+v,n-u+v})
                    {
                        points.Add(center+Vector3.Scale(size*.5f,corner));
                        normals.Add(n);
                        tint.Add(color);
                    }
                    Face(b,b+1,b+2,b+3);
                }
            }
            public void Coach()
            {
                var red=new Color(.68f,.016f,.035f,0);
                var brown=new Color(.068f,.019f,.012f,0);
                var brass=new Color(.89f,.42f,.08f,0);
                Box(new Vector3(0,.11f,0),new Vector3(2.5f,.22f,.66f),brown);
                Box(new Vector3(0,.67f,0),new Vector3(2.45f,1.04f,.64f),red);
                Box(new Vector3(0,1.21f,0),new Vector3(2.65f,.17f,.78f),brown);
                Box(new Vector3(0,.52f,0),new Vector3(2.49f,.09f,.69f),brass);
                for(int j=-2;j<=2;j++)
                    Box(new Vector3(j*.45f,.86f,0),new Vector3(.35f,.46f,.68f),new Color(.6f,.42f,.15f,1));
                foreach(int sign in new[]{-1,1})
                    Box(new Vector3(sign*1.23f,.42f,0),new Vector3(.1f,.17f,.25f),Color.white);
            }
        }
    }
}
