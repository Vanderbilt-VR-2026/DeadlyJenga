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
            var texture=Resources.Load<Texture2D>("CloudSocial/"+title);
            float height=width*texture.height/texture.width;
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
                        new Vector3(x+t*width,y+j*height,z+4*curve*t*t+slope*t);
                }
                if(k==Segments)break;
                int a=k*2,b=k*6;
                indices[b]=a;indices[b+1]=a+1;indices[b+2]=a+2;
                indices[b+3]=a+1;indices[b+4]=a+3;indices[b+5]=a+2;
            }
            mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=indices;
            mesh.RecalculateNormals();
            var mat=SkylineMaterial(shader,null);
            mat.mainTexture=texture;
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

            var bank=SkylineMaterial(Resources.Load<Shader>("CloudSocial/Billow"),null);
            bank.mainTexture=Resources.Load<Texture2D>("CloudSocial/Cumulus");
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
                    float size=Range(.35f,.95f)*h;
                    var offset=new Vector3(Mathf.Sin(a)*w*r,Range(-.55f,.6f)*h,Mathf.Cos(a)*depth*r);
                    shape.Puff(center+offset,new Vector3(size*1.3f,size,size*1.1f));
                    if(i%3==0)shape.Puff(center+offset*1.13f+Vector3.up*size*.58f,Vector3.one*size*.55f);
                }
            }
            Bank(-22,-5,9,22,5,5,12);
            Bank(-5,-8,8,16,6,4,11);
            Bank(12,-6,6,17,9,5,18);
            Bank(31,-3,9,15,8,5,14);
            Bank(-42,-3,7,14,6,5,10);
            Bank(-49,2,1,9,4,4,10);
            Bank(-10,1,6,8,5,3,7);
            Bank(2,6,9,10,6,3,9);
            Bank(46,5,9,13,9,4,12);
            Bank(55,17,13,10,5,5,9);
            Bank(29,9,8,12,5,4,9);
            Bank(15,12,13,13,6,3,10);
            Bank(-1,13,14,8,4,3,9);
            Bank(-40,-2,1,19,5,6,17);
            Bank(-21,2,3,7,3,4,9);
            Bank(24,2,10,30,7,9,22);
            Bank(53,11,12,11,6,7,14);
            Bank(42,15,15,14,4,5,11);
            Bank(10,9,13,14,4,5,13);
            Bank(19,7,4,9,3,4,10);
            Bank(-21,1,18,21,5,6,11);
            Scenery(root,"Sculpted cumulus",shape.Bake(),bank);
            shape=new SkylineShape();
            Bank(-33,1,-4,12,2,3,10);
            Bank(38,10,3,8,3,4,9);
            Bank(4,7,4,6,2,2,7);
            Bank(-22,3,0,7,1.6f,2,6);
            Bank(48,16,5,6,2.2f,1,5);
            Bank(26,10,6,5,1.5f,1,5);
            Bank(-50,3,-3,6,1.6f,1,5);
            Bank(2,13,11,5,1.8f,1,6);
            drift=Scenery(root,"Passing mist",shape.Bake(),bank).transform;
            shape=new SkylineShape();
            shape.Coach();
            tram=Scenery(root,"Berry tram",shape.Bake(),SkylineMaterial(shader,"COACH")).transform;
            MoveSkyline();

            Transform Island(string title,Vector3 at,float scale)
            {
                var island=new GameObject(title).transform;
                island.SetParent(transform,false);
                island.position=at;
                island.rotation=Quaternion.LookRotation(new Vector3(at.x,0,at.z));
                island.localScale=scale*Vector3.one;
                return island;
            }

            var pier=Island("Sorbet Pier",new Vector3(-146,53,-160),1.35f);
            District(pier,shader,"SorbetHills",21,5,9,68,3,-4);
            District(pier,shader,"SorbetPier",-17,0,0,77,4,1);
            shape=new SkylineShape();
            Bank(-24,-5,6,22,7,5,12);
            Bank(-44,-1,1,14,6,4,10);
            Bank(-9,-1,3,17,6,4,10);
            Bank(7,2,2,15,5,4,11);
            Bank(22,0,7,18,8,6,14);
            Bank(39,5,6,16,6,5,12);
            Bank(52,8,5,6,5,4,7);
            Bank(-29,2,-2,11,2,2,6);
            Scenery(pier,"Sorbet bank",shape.Bake(),bank);
            shape=new SkylineShape();
            Bank(-50,4,-3,6,2,2,4);
            Bank(12,6,-1,8,2,2,5);
            Bank(34,9,1,7,2,3,4);
            pierMist=Scenery(pier,"Pier mist",shape.Bake(),bank).transform;

            var prism=Island("Prism City",new Vector3(364,66,188),2.35f);
            District(prism,shader,"PrismTowers",5,-3,9,94,5,-3);
            District(prism,shader,"PrismQuay",-19,-4,0,58,3,2);
            shape=new SkylineShape();
            Bank(-34,-4,3,17,7,6,11);
            Bank(-11,-7,6,20,9,5,11);
            Bank(8,-9,8,16,10,6,12);
            Bank(26,-4,8,19,8,6,11);
            Bank(43,0,8,12,5,4,8);
            Bank(4,0,4,14,5,4,8);
            Bank(-45,0,0,7,4,3,6);
            Bank(-20,-1,-2,16,3,3,7);
            Scenery(prism,"Prism bank",shape.Bake(),bank);
            shape=new SkylineShape();
            Bank(29,3,0,14,2,2,6);
            Bank(-4,5,5,10,2,2,6);
            Bank(-31,12,6,6,1.5f,2,5);
            prismMist=Scenery(prism,"Tower mist",shape.Bake(),bank).transform;

            var paint=tram.GetComponent<MeshRenderer>().sharedMaterial;
            shape=new SkylineShape();
            shape.Aerostat(false);
            balloon=Scenery(pier,"Sherbet balloon",shape.Bake(),paint).transform;
            shape=new SkylineShape();
            shape.Aerostat(true);
            airship=Scenery(prism,"Prism express",shape.Bake(),paint).transform;
            MoveIslands();
            // One shared turn keeps the three skyline bearings separated at every radius.
            orbit=new GameObject("Cloud orbit").transform;
            orbit.SetParent(transform,false);
            orbit.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            satellites=new[]{pier,root,prism};
            for(int i=0;i<satellites.Length;i++)
            {
                satellites[i].SetParent(orbit,true);
                restHeights[i]=satellites[i].localPosition.y;
            }
            orbitStart=Time.timeAsDouble;
            MoveOrbit();
        }

        Transform orbit;
        Transform[] satellites;
        readonly float[] restHeights=new float[3];
        double orbitStart;

        void MoveOrbit()
        {
            if(!orbit)return;
            double seconds=Time.timeAsDouble-orbitStart;
            orbit.rotation=Quaternion.AngleAxis((float)(seconds%720)*.5f,Vector3.up);
            Bob(0,1.5f,21,0);
            Bob(1,2.1f,27,2.1f);
            Bob(2,2.8f,32,4.3f);

            void Bob(int index,float amplitude,float period,float phase)
            {
                float angle=(float)(seconds%period)*(2*Mathf.PI/period)+phase;
                var island=satellites[index];
                var pos=island.localPosition;
                pos.y=restHeights[index]+amplitude*Mathf.Sin(angle);
                island.localPosition=pos;
            }
        }

        Transform balloon,airship,pierMist,prismMist;
        void MoveIslands()
        {
            if(!airship)return;
            float t=Time.timeSinceLevelLoad;
            pierMist.localPosition=new Vector3(2*Mathf.Sin(t*.11f),.24f*Mathf.Sin(t*.21f),0);
            prismMist.localPosition=new Vector3(3*Mathf.Cos(t*.09f),.38f*Mathf.Cos(t*.15f),0);
            balloon.localPosition=new Vector3(-52+3*Mathf.Sin(t*.13f),24+2*Mathf.Cos(t*.22f),-4+2*Mathf.Cos(t*.13f));
            balloon.localRotation=Quaternion.Euler(0,5*t,3*Mathf.Sin(t*.42f));
            float phase=t*.049f;
            airship.localPosition=new Vector3(55*Mathf.Sin(phase),25+3*Mathf.Cos(phase*2),5-23*Mathf.Cos(phase));
            airship.localRotation=Quaternion.LookRotation(new Vector3(23*Mathf.Sin(phase),0,-55*Mathf.Cos(phase)));
        }

        static readonly float[] trackHeight={.425f,.442f,.46f,.475f,.488f,.498f,.508f,.518f,.526f,.535f,.548f,.565f,.61f};
        void Update()
        {
            MoveOrbit();
            MoveSkyline();
            MoveIslands();
        }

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
            drift.localPosition=new Vector3(1.5f*Mathf.Sin(time*.084f),.35f*Mathf.Sin(time*.19f),.6f*Mathf.Cos(time*.084f));
        }

        sealed class SkylineShape
        {
            readonly List<Vector2> uvs=new List<Vector2>();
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
                m.SetVertices(points);
                if(uvs.Count!=0)m.SetUVs(0,uvs);
                m.SetNormals(normals);m.SetColors(tint);m.SetTriangles(indices,0);
                return m;
            }
            int puffIndex;
            public void Puff(Vector3 center,Vector3 radius,Quaternion? orientation=null)
            {
                int start=points.Count;
                int tile=puffIndex++%4;
                const int steps=6;
                for(int j=0;j<=steps;j++)
                for(int i=0;i<=steps;i++)
                {
                    float u=(float)i/steps,v=(float)j/steps;
                    float x=(u-.5f)*3.24f,y=(v-.5f)*3.24f;
                    float depth=Mathf.Sqrt(Mathf.Max(0,1-(x*x+y*y)*.57f));
                    points.Add(center+(orientation??Quaternion.identity)*Vector3.Scale(radius,new Vector3(x,y,-depth)));
                    normals.Add(Vector3.back);
                    tint.Add(Color.white);
                    uvs.Add(new Vector2((tile%2+u)*.5f,(tile/2+v)*.5f));
                    if(i==steps||j==steps)continue;
                    int b=start+j*(steps+1)+i;
                    Face(b,b+steps+1,b+steps+2,b+1);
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
            public void Aerostat(bool express)
            {
                const int rings=12, sides=24;
                var berry=new Color(.95f,.022f,.095f,0);
                var mint=new Color(.015f,.62f,.78f,0);
                var cream=new Color(1,.77f,.38f,0);
                var hull=new Color(.13f,.045f,.025f,0);
                for(int j=0;j<rings;j++)
                for(int i=0;i<sides;i++)
                {
                    int b=points.Count;
                    Color band=express?(j==2||j==9?berry:i%4<2?mint:cream):i%4<2?berry:cream;
                    for(int k=0;k<4;k++)
                    {
                        float a=(i+(k==1||k==2?1:0))*Mathf.PI*2/sides;
                        float lat=((j+(k>=2?1:0))/(float)rings-.5f)*Mathf.PI;
                        float h=Mathf.Sin(lat),r=Mathf.Cos(lat);
                        Vector3 n=new Vector3(Mathf.Cos(a)*r,h,Mathf.Sin(a)*r);
                        if(express)n=new Vector3(n.y,n.x,n.z);
                        float width=2.05f+.58f*h;
                        points.Add(Vector3.Scale(n,express?new Vector3(5,1.8f,1.8f):new Vector3(width,2.65f,width)));
                        normals.Add(n);
                        tint.Add(band);
                    }
                    Face(b,b+1,b+2,b+3);
                }
                if(express)
                {
                    Box(new Vector3(-4,0,0),new Vector3(1.25f,4,.22f),berry);
                    Box(new Vector3(-4,0,0),new Vector3(1.25f,.22f,4),berry);
                    Box(new Vector3(.4f,-1.8f,0),new Vector3(3,.76f,1),hull);
                    Box(new Vector3(.4f,-1.78f,0),new Vector3(2.7f,.32f,1.05f),Color.white);
                }
                else
                {
                    Box(Vector3.down*3.5f,new Vector3(.94f,.8f,.94f),hull);
                    for(int sign=-1;sign<=1;sign+=2)
                        Box(new Vector3(.4f*sign,-2.75f,0),new Vector3(.07f,1.1f,.07f),cream);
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
