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
using UnityEngine.Rendering.Universal;

namespace DeadlyJenga.Presentation
{
    public sealed partial class MainlandView : MonoBehaviour, IMainlandWarmup
    {
        UniversalRenderPipelineAsset mainlandPipeline;
        RenderPipelineAsset previousPipeline;
        VolumeProfile grade;
        Texture3D bounce;
        Light sunlight;
        bool desktop;

        void LightDistrict()
        {
            desktop=!Application.isMobilePlatform && !UnityEngine.XR.XRSettings.isDeviceActive;
            if(desktop && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset original)
            {
                previousPipeline=QualitySettings.renderPipeline;
                mainlandPipeline=Instantiate(original);
                mainlandPipeline.hideFlags=HideFlags.HideAndDontSave;
                mainlandPipeline.name="Mainland daylight";
                mainlandPipeline.renderScale=1;
                mainlandPipeline.msaaSampleCount=2;
                mainlandPipeline.supportsHDR=true;
                mainlandPipeline.colorGradingMode=ColorGradingMode.HighDynamicRange;
                mainlandPipeline.shadowDistance=36;
                mainlandPipeline.shadowCascadeCount=2;
                mainlandPipeline.cascade2Split=.42f;
                mainlandPipeline.mainLightShadowmapResolution=2048;
                QualitySettings.renderPipeline=mainlandPipeline;
            }
            sunlight=new GameObject("Late afternoon").AddComponent<Light>();
            sunlight.transform.SetParent(transform,false);
            sunlight.transform.rotation=Quaternion.LookRotation(new Vector3(-.54f,-.84f,.61f));
            sunlight.type=LightType.Directional;
            sunlight.color=new Color(1,.89f,.75f);
            sunlight.intensity=1.25f;
            sunlight.shadows=desktop?LightShadows.Soft:LightShadows.None;
            sunlight.shadowStrength=.88f;
            sunlight.shadowBias=.18f;
            sunlight.shadowNormalBias=.24f;
            RenderSettings.sun=sunlight;
            if(!desktop)return;
            var volume=gameObject.AddComponent<Volume>();
            volume.isGlobal=true;
            volume.priority=50;
            grade=ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile=grade;
            grade.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var color=grade.Add<ColorAdjustments>();
            color.postExposure.Override(.69f);
            color.saturation.Override(9);
            var bloom=grade.Add<Bloom>();
            bloom.threshold.Override(1.12f);
            bloom.intensity.Override(.32f);
            bloom.scatter.Override(.56f);
            var vignette=grade.Add<Vignette>();
            vignette.intensity.Override(.105f);
            vignette.smoothness.Override(.42f);
        }

        public void ConfigureCamera(Camera cam)
        {
            cam.clearFlags=CameraClearFlags.Skybox;
            if(!desktop)return;
            cam.allowHDR=true;
            cam.allowMSAA=true;
            var data=cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing=true;
            data.renderShadows=true;
            data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality=AntialiasingQuality.High;
        }

        static Task<byte[]> UnpackLight()
        {
            var source=Resources.Load<TextAsset>("Mainland/Bounce");
            var bytes=source.bytes;
            Resources.UnloadAsset(source);
            return Task.Run(()=>
            {
                using var reader=new GZipStream(new MemoryStream(bytes),CompressionMode.Decompress);
                byte[] volume=new byte[640*640*54*2];
                int used=0;
                while(used<volume.Length)
                {
                    int read=reader.Read(volume,used,volume.Length-used);
                    if(read==0)throw new EndOfStreamException("Incomplete Mainland lighting");
                    used+=read;
                }
                return volume;
            });
        }

        void RestoreLighting()
        {
            if(mainlandPipeline)
            {
                if(QualitySettings.renderPipeline==mainlandPipeline)QualitySettings.renderPipeline=previousPipeline;
                Destroy(mainlandPipeline);
            }
            if(grade)
            {
                foreach(var part in grade.components)if(part)Destroy(part);
                Destroy(grade);
            }
            if(bounce)Destroy(bounce);
        }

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
        Texture2D courts, surfaces;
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
                            part.lighting[k]=new Vector2(raw[pos+3]/255f,0);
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
            if(part.vertices>65534)mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(part.points,0,part.vertices);
            mesh.SetColors(part.colors,0,part.vertices);
            if(part.normals!=null)
            {
                mesh.SetNormals(part.normals,0,part.vertices);
                mesh.SetUVs(0,part.lighting,0,part.vertices);
            }
            mesh.SetTriangles(part.indices,0,part.elements,0);
            if(index>=0 && part.normals==null)mesh.RecalculateNormals();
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
                props.SetFloat("_FloorEnd",index+1<floorIndex.Length?floorIndex[index+1]:178);
                renderer.SetPropertyBlock(props);
            }
            renderer.shadowCastingMode=desktop && !part.window && parent!=transform ? ShadowCastingMode.TwoSided : ShadowCastingMode.Off;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            PeakUploadMs=Mathf.Max(PeakUploadMs,(float)((Time.realtimeSinceStartupAsDouble-start)*1000));
        }

        void Release(Site site)
        {
            foreach(Transform child in site.detail.transform)
            {
                var mesh=child.GetComponent<MeshFilter>().sharedMesh;
                if(Array.IndexOf(shrubs,mesh)>=0)continue;
                live.Remove(mesh);
                Destroy(mesh);
            }
            site.proxy.SetActive(true);
            site.loaded=false;
            Destroy(site.detail);
            site.detail=null;
        }

        int[][] decoration;

        void ReadDecoration()
        {
            var source=Resources.Load<TextAsset>("Mainland/Decor");
            using var reader=new BinaryReader(new MemoryStream(source.bytes));
            decoration=new int[city.Count][];
            for(int i=0;i<city.Count;i++)
            {
                int[] spans=decoration[i]=new int[reader.ReadInt32()*4];
                for(int j=0;j<spans.Length;j++)spans[j]=reader.ReadInt32();
            }
            Resources.UnloadAsset(source);
        }

        void DressRooms(Piece[] pieces,int building)
        {
            var spans=decoration[building];
            for(int j=0;j<spans.Length;j+=4)
            {
                var part=pieces[spans[j]];
                int start=spans[j+1],end=start+spans[j+2];
                if(end>part.vertices)throw new InvalidDataException("Decor out of range");
                for(int k=start;k<end;k++)part.lighting[k].y=spans[j+3];
            }
        }

        struct Clearance
        {
            public int batch, start, count;
            public float bottom;
        }

        Clearance[][] clearances;

        void ReadClearances()
        {
            var source=Resources.Load<TextAsset>("Mainland/Clearance");
            using var reader=new BinaryReader(new MemoryStream(source.bytes));
            clearances=new Clearance[city.Count][];
            for(int i=0;i<city.Count;i++)
            {
                var edits=clearances[i]=new Clearance[reader.ReadInt32()];
                for(int j=0;j<edits.Length;j++)
                    edits[j]=new Clearance{batch=reader.ReadInt32(),start=reader.ReadInt32(),
                        count=reader.ReadInt32(),bottom=reader.ReadSingle()};
            }
            Resources.UnloadAsset(source);
        }

        void ClearCeilings(Piece[] pieces,int building)
        {
            foreach(var edit in clearances[building])
            {
                var points=pieces[edit.batch].points;
                float low=float.MaxValue,high=float.MinValue;
                int end=edit.start+edit.count;
                for(int k=edit.start;k<end;k++)
                {
                    low=Mathf.Min(low,points[k].y);
                    high=Mathf.Max(high,points[k].y);
                }
                // Preserve the roof silhouette and gather drapes above their signs.
                float pivot=edit.bottom%4.8f>4.5f?edit.bottom+.21f:high;
                if(pivot<=edit.bottom || low>=edit.bottom)continue;
                float scale=(pivot-edit.bottom)/(pivot-low);
                for(int k=edit.start;k<end;k++)
                    if(points[k].y<pivot)points[k].y=pivot+(points[k].y-pivot)*scale;
            }
        }

        readonly Mesh[] shrubs=new Mesh[4];
        TextAsset planting;

        Mesh FloweringMint(int variant)
        {
            if(shrubs[variant])return shrubs[variant];
            var v=new List<Vector3>();
            var f=new List<int>();
            var c=new List<Color32>();
            var rng=new System.Random(130+variant);
            float Roll()=>(float)rng.NextDouble();
            Color32 petal=variant switch
            {
                0=>new Color32(255,86,112,255),
                1=>new Color32(255,185,75,255),
                2=>new Color32(255,143,201,255),
                _=>new Color32(250,237,198,255)
            };
            void Leaf(Vector3 p,Vector3 axis,Vector3 across,Vector3 up,Color color)
            {
                int j=v.Count;
                v.Add(p);v.Add(p+.42f*axis-across);v.Add(p+axis);
                v.Add(p+.42f*axis+across);v.Add(p+.48f*axis+up);
                for(int k=0;k<4;k++)
                {
                    c.Add(Color.Lerp(new Color(.04f,.18f,.115f),color,k==0?.23f:1));
                    f.Add(j+k);f.Add(j+(k+1)%4);f.Add(j+4);
                }
                c.Add(color);
            }
            for(int k=0;k<260;k++)
            {
                float y=1-1.52f*(k+.5f)/260, angle=k*2.39996f;
                var side=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                var n=side*Mathf.Sqrt(1-y*y)+Vector3.up*y;
                var u=Vector3.Cross(side,Vector3.up);
                var t=Vector3.Cross(u,n);
                var pos=n*.68f-Vector3.up*y*.066f;
                var green=Color.Lerp(new Color(.035f,.32f,.23f),new Color(.49f,.86f,.34f),Roll()*.82f+.16f*y);
                Leaf(pos,(t*.145f+n*(.07f+.085f*Roll())+u*(Roll()-.5f)*.18f),u*.07f,n*.064f,green);
                if(k%11!=variant)continue;
                var center=pos+n*.125f;
                for(int j=0;j<5;j++)
                {
                    float a=j*1.256637f;
                    var dir=Mathf.Cos(a)*u+Mathf.Sin(a)*t;
                    Leaf(center,dir*.116f+n*.041f,Vector3.Cross(dir,n)*.047f,n*.05f,petal);
                }
                Leaf(center-t*.04f,t*.08f,u*.04f,n*.065f,new Color(1,.76f,.08f));
            }
            var mesh=shrubs[variant]=new Mesh{name="Flowering mint"};
            mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(f,0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            live.Add(mesh);
            return mesh;
        }

        void DressPlanters(Transform group,int index)
        {
            var anchors=planting.GetData<float>();
            for(int k=0;k<4;k++)
            {
                int j=(index*4+k)*3;
                var plant=new GameObject("Mint crown");
                plant.transform.SetParent(group,false);
                plant.transform.localPosition=new Vector3(anchors[j],anchors[j+1],anchors[j+2]);
                plant.transform.localRotation=Quaternion.Euler(0,37*index+71*k,0);
                plant.AddComponent<MeshFilter>().sharedMesh=FloweringMint((index+k/2)%4);
                var renderer=plant.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=sugar;
                renderer.shadowCastingMode=desktop?ShadowCastingMode.TwoSided:ShadowCastingMode.Off;
                renderer.lightProbeUsage=LightProbeUsage.Off;
            }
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
                for(int x=-285;x<286;x+=6)
                {
                    if(Mathf.Abs(x)%60==15)
                    {
                        for(int k=-5;k<=5;k++)Tile(x,-.019f,z+k*.68f,3.2f,.36f,cream);
                    }
                    else Tile(x,-.019f,z,3,.14f,cream);
                }
                foreach(int side in new[]{-1,1})
                {
                    Tile(0,-.018f,z+side*4,578,.12f,cream);
                    Tile(0,-.034f,z+side*4.92f,578,.84f,new Color32(111,67,62,255));
                    for(int x=-288;x<288;x+=2)
                    {
                        Tile(x+1,-.027f,z+side*5.04f,1.976f,.57f,new Color32(241,199,151,255));
                        Tile(x+1,-.026f,z+side*4.8f,1.976f,.068f,new Color32(255,225,180,255));
                        if(x%36!=0)continue;
                        Tile(x,-.024f,z+side*4.62f,.96f,.226f,new Color32(40,35,48,255));
                        for(int k=-4;k<=4;k++)
                            Tile(x+k*.1f,-.021f,z+side*4.62f,.046f,.225f,new Color32(164,114,80,255));
                    }
                }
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
            LightDistrict();
            var lighting=UnpackLight();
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
            var texture=Resources.Load<TextAsset>("Mainland/Surfaces");
            surfaces=new Texture2D(512,512,TextureFormat.RGBA32,true,true){filterMode=FilterMode.Trilinear,anisoLevel=4};
            surfaces.SetPixelData(texture.GetData<byte>(),0);
            surfaces.Apply(true,true);
            Resources.UnloadAsset(texture);
            sugar.SetTexture("_Finish",surfaces);
            while(!lighting.IsCompleted)yield return null;
            bounce=new Texture3D(640,640,54,TextureFormat.RG16,false);
            bounce.SetPixelData(lighting.Result,0);
            bounce.Apply(false,true);
            lighting=null;
            sugar.SetTexture("_Bounce",bounce);
            ReadClearances();
            ReadDecoration();
            planting=Resources.Load<TextAsset>("Mainland/Planting");
            Streets();
            CandyHills();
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
                if(eye && !cameraSet){ConfigureCamera(eye);cameraSet=true;}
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
                int building=next;
                int levels=(building+1<floorIndex.Length?floorIndex[building+1]:178)-floorIndex[building];
                var fittings=Task.Run(()=>MakeFittings(building,levels));
                PeakReadMs=Mathf.Max(PeakReadMs,(float)((Time.realtimeSinceStartupAsDouble-begin)*1000));
                while(!job.IsCompleted || !fittings.IsCompleted)yield return null;
                if(eye && site.bounds.SqrDistance(eye.transform.position)>51*51)continue;
                ClearCeilings(job.Result[0],next);
                DressRooms(job.Result[0],next);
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
                DressPlanters(group.transform,next);
                Upload(group.transform,fittings.Result,next);
                site.loaded=true;
                if(site.bounds.SqrDistance(point)<24*24){site.proxy.SetActive(false);group.SetActive(true);}
                yield return null;
            }
        }

        readonly CastlePrototype.SocialFollow follow = new CastlePrototype.SocialFollow();
        void OnDisable() => follow.Release();

        void LateUpdate()
        {
            if (Ready && ReferenceEquals(city, Services.Session))
                follow.Draw(Services.Session, transform, Application.isFocused || Application.isBatchMode, "Mainland follow camera");
            else follow.Release();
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
            RestoreLighting();
            if(surfaces)Destroy(surfaces);
            if(courts)Destroy(courts);
            if(glass)Destroy(glass);
            if(sky)Destroy(sky);
            if(sugar)Destroy(sugar);
        }
    }
}
