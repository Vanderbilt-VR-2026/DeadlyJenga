using System;
using System.IO;
using Unity.Collections;
using System.IO.Compression;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.Presentation
{
    public sealed class MainlandView : MonoBehaviour, IMainlandWarmup
    {
        class Piece
        {
            public Vector3[] points, normals;
            public Vector2[] lighting;
            public bool window;
            public Color32[] colors;
            public int[] indices;
            public int vertices, elements;
        }
        class Site
        {
            public Transform root;
            public GameObject proxy, detail;
            public Bounds bounds;
            public bool loaded;
        }
        Site[] sites;
        IMainlandLayout city;
        Material sugar, sky, glass;
        Texture2D courts;
        byte[] floorIndex;
        MaterialPropertyBlock floorProps;
        readonly HashSet<Mesh> live=new HashSet<Mesh>();
        public bool Ready {get;private set;}
        public int ProxyCount {get;private set;}
        public float PeakReadMs {get;private set;}
        public float PeakUploadMs {get;private set;}
        public bool Detailed(int i)=>sites[i].detail && sites[i].detail.activeSelf;

        readonly MemoryStream scratch=new MemoryStream(12*1024*1024);
        readonly List<Piece> buffers=new List<Piece>();

        byte[] packed=new byte[6*1024*1024];
        Piece[][] Decode(byte[] bytes,int length,int count)
        {
            using var stream=new GZipStream(new MemoryStream(bytes,0,length,false),CompressionMode.Decompress);
            var data=count==1?scratch:new MemoryStream();
            data.SetLength(0);
            stream.CopyTo(data);
            var raw=data.GetBuffer();
            int pos=0;
            int Word(){ int w=BitConverter.ToInt32(raw,pos);pos+=4;return w; }
            float Axis(){ int v=BitConverter.ToInt16(raw,pos);pos+=2;return v/256f; }
            var all=new Piece[count][];
            for(int i=0;i<count;i++)
            {
                var parts=all[i]=new Piece[Word()];
                for(int j=0;j<parts.Length;j++)
                {
                    int n=Word(), m=Word();
                    bool window=n<0;
                    n=Math.Abs(n);
                    if(count==1 && buffers.Count<=j)buffers.Add(new Piece());
                    var part=parts[j]=count==1?buffers[j]:new Piece();
                    if(part.points==null||part.points.Length<n)
                    {
                        int capacity=count==1?Math.Max(n,24000):n;
                        part.points=new Vector3[capacity];
                        part.colors=new Color32[capacity];
                        if(count==1)
                        {
                            part.normals=new Vector3[capacity];
                            part.lighting=new Vector2[capacity];
                        }
                    }
                    if(part.indices==null||part.indices.Length<m)part.indices=new int[count==1?Math.Max(m,130000):m];
                    part.window=window;
                    part.vertices=n;
                    part.elements=m;
                    for(int k=0;k<n;k++)
                    {
                        part.points[k]=new Vector3(Axis(),Axis(),Axis());
                        part.colors[k]=new Color32(raw[pos],raw[pos+1],raw[pos+2],raw[pos+3]);
                        pos+=4;
                        if(count==1)
                        {
                            part.normals[k]=new Vector3(raw[pos]-127,raw[pos+1]-127,raw[pos+2]-127)*(1f/127f);
                            part.lighting[k]=new Vector2(raw[pos+3]/255f,1);
                            pos+=4;
                        }
                    }
                    for(int k=0;k<m;k++,pos+=2)part.indices[k]=BitConverter.ToUInt16(raw,pos);
                }
            }
            if(pos!=data.Length)throw new InvalidDataException("Unexpected district geometry");
            return all;
        }

        void Upload(Transform parent,Piece part,int index=-1)
        {
            double start=Time.realtimeSinceStartupAsDouble;
            var mesh=new Mesh {name="Sugar shell"};
            mesh.SetVertices(part.points,0,part.vertices);
            mesh.SetColors(part.colors,0,part.vertices);
            if(part.normals!=null)
            {
                mesh.SetNormals(part.normals,0,part.vertices);
                mesh.SetUVs(0,part.lighting,0,part.vertices);
            }
            mesh.SetTriangles(part.indices,0,part.elements,0);
            mesh.UploadMeshData(true);
            live.Add(mesh);
            var go=new GameObject("Batch");
            go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=part.window?glass:sugar;
            if(index>=0 && !part.window)
            {
                var props=floorProps;
                props.SetFloat("_FirstFloor",floorIndex[index]);
                renderer.SetPropertyBlock(props);
            }
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            PeakUploadMs=Mathf.Max(PeakUploadMs,(float)((Time.realtimeSinceStartupAsDouble-start)*1000));
        }

        void Release(Site site)
        {
            foreach(Transform child in site.detail.transform)
            {
                var mesh=child.GetComponent<MeshFilter>().sharedMesh;
                live.Remove(mesh);
                Destroy(mesh);
            }
            site.proxy.SetActive(true);
            site.loaded=false;
            Destroy(site.detail);
            site.detail=null;
        }

        void Streets()
        {
            var v=new List<Vector3>();
            var f=new List<int>();
            var c=new List<Color32>();
            void Tile(float x,float y,float z,float w,float h,Color32 tint)
            {
                int i=v.Count;
                v.Add(new Vector3(x-w/2,y,z-h/2));v.Add(new Vector3(x-w/2,y,z+h/2));
                v.Add(new Vector3(x+w/2,y,z+h/2));v.Add(new Vector3(x+w/2,y,z-h/2));
                for(int j=0;j<4;j++) c.Add(tint);
                f.AddRange(new[]{i,i+1,i+2,i,i+2,i+3});
            }
            var cream=new Color32(255,224,162,255);
            Tile(0,-.045f,0,580,620,new Color32(94,66,87,255));
            var roads=new HashSet<int>();
            for(int i=0;i<sites.Length;i++)
            {
                var s=sites[i];
                var p=s.bounds.center;
                Tile(p.x,-.028f,p.z,s.bounds.size.x+3,s.bounds.size.z+2,new Color32(218,161,133,255));
                float z=s.root.TransformPoint(0,0,city.Footprint(i).yMin-6.5f).z;
                if(!roads.Add(Mathf.RoundToInt(z)))continue;
                Tile(0,-.036f,z,578,9,new Color32(66,62,85,255));
                for(int x=-285;x<286;x+=6)Tile(x,-.019f,z,3,.14f,cream);
                foreach(int side in new[]{-1,1})Tile(0,-.018f,z+side*4,578,.18f,cream);
            }
            Upload(transform,new Piece{vertices=v.Count,elements=f.Count,points=v.ToArray(),colors=c.ToArray(),indices=f.ToArray()});
        }

        Task<Piece[][]> Read(TextAsset source,int n)
        {
            // Only one job owns the staging buffers, from read through final mesh upload.
            var data=source.GetData<byte>();
            int length=data.Length;
            if(length>packed.Length)packed=new byte[length];
            NativeArray<byte>.Copy(data,packed,length);
            Resources.UnloadAsset(source);
            return Task.Run(()=>Decode(packed,length,n));
        }

        IEnumerator Start()
        {
            city=GetComponent<IMainlandLayout>();
            while(!city.Plotted)yield return null;
            sugar=new Material(Resources.Load<Shader>("Mainland/Glaze"));
            glass=new Material(Resources.Load<Shader>("Mainland/Windows"));
            sky=new Material(Resources.Load<Shader>("CloudSocial/Daylight"));
            sky.SetTexture("_SkyTex",Resources.Load<Texture2D>("CloudSocial/Apricot"));
            RenderSettings.skybox=sky;
            floorProps=new MaterialPropertyBlock();
            var atlas=Resources.Load<TextAsset>("Mainland/Courts");
            var field=atlas.GetData<byte>();
            floorIndex=new byte[city.Count];
            NativeArray<byte>.Copy(field,floorIndex,city.Count);
            courts=new Texture2D(2048,2048,TextureFormat.RG16,false,true);
            courts.LoadRawTextureData(field.GetSubArray(city.Count,field.Length-city.Count));
            courts.Apply(false,true);
            sugar.SetTexture("_Courts",courts);
            Resources.UnloadAsset(atlas);
            var env=sky.GetTexture("_SkyTex");
            sugar.SetTexture("_SkyTex",env);
            glass.SetTexture("_SkyTex",env);
            var load=Read(Resources.Load<TextAsset>("Mainland/District"),city.Count);
            sites=new Site[city.Count];
            for(int i=0;i<sites.Length;i++)
            {
                Transform root=city.Building(i);
                Rect b=city.Footprint(i);
                var site=sites[i]=new Site{root=root,proxy=new GameObject("Street silhouette"),
                    bounds=new Bounds(root.TransformPoint(b.center.x,0,b.center.y),new Vector3(b.width,80,b.height))};
                site.proxy.transform.SetParent(root,false);
            }
            Streets();
            while(!load.IsCompleted)yield return null;
            for(int i=0;i<sites.Length;i++)
            {
                foreach(var piece in load.Result[i])Upload(sites[i].proxy.transform,piece);
                ProxyCount++;
                if(i%6==5)yield return null;
            }
            load=null;
            bool cameraSet=false;
            while(true)
            {
                var eye=Services.Session?.ActiveCamera;
                if(eye && !cameraSet){eye.clearFlags=CameraClearFlags.Skybox;cameraSet=true;}
                Vector3 point=eye?eye.transform.position:city.Arrival;
                int next=-1;
                float best=38*38;
                bool waiting=false;
                for(int i=0;i<sites.Length;i++)
                {
                    Site s=sites[i];
                    float d=s.bounds.SqrDistance(point);
                    if(s.detail)
                    {
                        if(d>51*51)Release(s);
                    }
                    else
                    {
                        if(d<16*16)waiting=true;
                        if(d<best){best=d;next=i;}
                    }
                }
                if(!waiting && !Ready){Ready=true;PeakUploadMs=PeakReadMs=0;}
                if(next<0){yield return null;continue;}
                var site=sites[next];
                var request=Resources.LoadAsync<TextAsset>("Mainland/"+(next+1).ToString("000"));
                yield return request;
                double begin=Time.realtimeSinceStartupAsDouble;
                var job=Read((TextAsset)request.asset,1);
                PeakReadMs=Mathf.Max(PeakReadMs,(float)((Time.realtimeSinceStartupAsDouble-begin)*1000));
                while(!job.IsCompleted)yield return null;
                if(eye && site.bounds.SqrDistance(eye.transform.position)>51*51)continue;
                var group=site.detail=new GameObject("Furnished interior");
                group.transform.SetParent(site.root,false);
                group.SetActive(false);
                double slice=Time.realtimeSinceStartupAsDouble;
                foreach(var part in job.Result[0])
                {
                    if(eye && site.bounds.SqrDistance(eye.transform.position)>51*51)break;
                    Upload(group.transform,part,next);
                    if(Time.realtimeSinceStartupAsDouble-slice>=.00125)
                    {
                        yield return null;
                        slice=Time.realtimeSinceStartupAsDouble;
                    }
                }
                if(group.transform.childCount!=job.Result[0].Length){Release(site);continue;}
                site.loaded=true;
                if(site.bounds.SqrDistance(point)<24*24){site.proxy.SetActive(false);group.SetActive(true);}
                yield return null;
            }
        }

        void LateUpdate()
        {
            if(sites==null || !Ready)return;
            var eye=Services.Session?.ActiveCamera;
            if(!eye)return;
            foreach(var s in sites)
            {
                if(!s.loaded)continue;
                float d=s.bounds.SqrDistance(eye.transform.position);
                bool close=d<(s.proxy.activeSelf?24*24:29*29);
                if(s.proxy.activeSelf==close)s.proxy.SetActive(!close);
                if(s.detail.activeSelf!=close)s.detail.SetActive(close);
            }
        }

        void OnDestroy()
        {
            foreach(var mesh in live)if(mesh)Destroy(mesh);
            if(courts)Destroy(courts);
            if(glass)Destroy(glass);
            if(sky)Destroy(sky);
            if(sugar)Destroy(sugar);
        }
    }
}
