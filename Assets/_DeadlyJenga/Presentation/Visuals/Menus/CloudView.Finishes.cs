using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    sealed partial class CloudView
    {
        static bool ReplacedCloud(string label)=>
            label.StartsWith("Marshmallow fringe")||label.Contains("Far cloud sea")||
            (label.StartsWith("Billows ")&&(label.Contains("Sunlit cream")||label.Contains("Chantilly")));

        void FinishCity(MeshFilter[] filters)
        {
            var meshes=new Dictionary<string,Mesh>();
            foreach(var filter in filters)
            {
                var m=filter.sharedMesh;
                if(!m || filter.GetComponent<MeshRenderer>())continue;
                string label=m.name;
                if(ReplacedCloud(label))continue;
                meshes[label]=m;
                if(label.Contains("Cloud shelf")||label.Contains("cloud shoreline")||
                   label.Contains("Chantilly")||label.StartsWith("Nimbus "))
                {
                    var cloud=new Vector2[m.vertexCount];
                    for(int i=0;i<cloud.Length;i++)cloud[i].y=8;
                    m.uv2=cloud;
                }
            }

            // Matched to the vertex order of the quantized city meshes. Leave collision geometry intact.
            var data=Resources.Load<TextAsset>("CloudSocial/Patisserie");
            using(var stream=new MemoryStream(data.bytes))
            using(var reader=new BinaryReader(new GZipStream(stream,CompressionMode.Decompress)))
            {
                int length;
                while((length=reader.ReadInt32())>0)
                {
                    int count=reader.ReadInt32();
                    string name=Encoding.UTF8.GetString(reader.ReadBytes(length));
                    var bytes=reader.ReadBytes(count*2);
                    if(!meshes.TryGetValue(name,out var mesh)||mesh.vertexCount!=count)continue;
                    var finish=new Vector2[count];
                    for(int i=0;i<count;i++)finish[i]=new Vector2(bytes[2*i]/255f,bytes[2*i+1]);
                    mesh.uv2=finish;
                }
            }
            Resources.UnloadAsset(data);
            BuildShore();
            LightWindows();
        }

        void LightWindows()
        {
            glaze.SetTexture("_Terrace",Resources.Load<Texture2D>("CloudSocial/Terrace"));
            glaze.SetTexture("_Panels",Resources.Load<Texture2D>("CloudSocial/Panels"));
            var data=Resources.Load<TextAsset>("CloudSocial/Wicks");
            var origins=new float[data.bytes.Length/4];
            System.Buffer.BlockCopy(data.bytes,0,origins,0,origins.Length*4);
            Resources.UnloadAsset(data);
            var glow=SkylineMaterial(Resources.Load<Shader>("CloudSocial/Lamplight"),null);
            var vertices=new List<Vector3>();
            var uv=new List<Vector3>();
            var indices=new List<int>();
            for(int i=0;i<origins.Length;i+=4)
            {
                var center=new Vector3(origins[i],origins[i+1],origins[i+2]);
                for(int j=0;j<4;j++)
                {
                    vertices.Add(center);
                    uv.Add(new Vector3((j&1)*2-1,(j&2)-1,origins[i+3]));
                }
                indices.Add(i);indices.Add(i+1);indices.Add(i+2);
                indices.Add(i+2);indices.Add(i+1);indices.Add(i+3);
            }
            var mesh=new Mesh{name="Lantern glow"};
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0);
            var bounds=mesh.bounds;
            bounds.Expand(8);
            mesh.bounds=bounds;
            Scenery(transform,"Lantern glow",mesh,glow);
        }

        void BuildShore()
        {
            var material=SkylineMaterial(Resources.Load<Shader>("CloudSocial/Billow"),null);
            material.mainTexture=Resources.Load<Texture2D>("CloudSocial/Cumulus");
            var random=new System.Random(202612);
            float Range(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
            for(int sector=0;sector<12;sector++)
            {
                var bank=new SkylineShape();
                for(int j=0;j<10;j++)
                {
                    float a=(sector*10+j)*Mathf.PI/60;
                    var radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    var tangent=Vector3.Cross(Vector3.up,radial);
                    float height=Range(5,9)+2.5f*Mathf.Cos(7*a);
                    var center=radial*Range(120,128)+Vector3.up*(height*.65f-2);
                    var facing=Quaternion.LookRotation(radial-Vector3.up*.46f);
                    bank.Puff(center,new Vector3(13,height+3,10),facing);
                    for(int k=0;k<5;k++)
                    {
                        float size=Range(2.5f,6);
                        var fringe=center+tangent*Range(-7,7)-radial*Range(9,14);
                        fringe.y=Range(-1,2)+size*.38f;
                        bank.Puff(fringe,new Vector3(size*1.45f,size,size),facing);
                    }
                    bank.Puff(center+Vector3.up*height*.78f,new Vector3(8,5,7),facing);
                    var lip=Quaternion.LookRotation(radial-Vector3.up*1.3f);
                    for(int k=0;k<3;k++)
                    {
                        float size=Range(3.2f,5.1f);
                        var point=radial*Range(101,106)+tangent*(k-1)*2.2f;
                        point.y=Range(-1.8f,.3f);
                        bank.Puff(point,new Vector3(size*1.36f,size,size*.85f),lip);
                    }
                }
                Scenery(transform,"Chantilly shore "+sector,bank.Bake(),material);
            }
        }
    }
}
