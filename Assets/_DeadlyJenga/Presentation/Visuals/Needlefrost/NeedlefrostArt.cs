using System.Collections.Generic;
using DeadlyJenga.CandyArt;
using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.NinjaArt;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DeadlyJenga.Polar
{
    [DefaultExecutionOrder(980)]
    public sealed partial class NeedlefrostArt : MonoBehaviour
    {
        public Shader skyShader, waterShader;
        public Material icebergMaterial;
        public Texture2D horizon;
        const float OceanLevel=.08f;
        const float ShoreCellSize=1.25f;
        static readonly Vector2Int[] shoreEdges={Vector2Int.up,Vector2Int.right,Vector2Int.down,Vector2Int.left};
        Material sky, sea, foam, previousSky, offshoreIce;
        Mesh foamMesh;
        IWorldQuery world;
        readonly List<Vector3> foamVertices=new List<Vector3>();
        readonly List<Vector2> foamUv=new List<Vector2>();
        readonly List<int> foamIndices=new List<int>();
        readonly List<Collider> iceContacts=new List<Collider>();
        readonly HashSet<Vector2Int> shoreCells=new HashSet<Vector2Int>();
        readonly List<Vector3[]> icebergSurfStrips=new List<Vector3[]>();
        int foamRevision=-1;
        float nextFoam;
        // Each practical follows the closest structural bearing through collapse and reset.
        static readonly Vector3[] lampSites={new Vector3(-24,17.6f,18.8f),new Vector3(16,18.6f,14.8f),
            new Vector3(0,17.9f,12.7f),new Vector3(16,3.9f,-6.6f)};
        static readonly Vector3[] fullCastleLamps={new Vector3(-135,13,10),new Vector3(0,15.4f,-13.5f),
            new Vector3(-134,22,13),new Vector3(-99,8.2f,-9),new Vector3(6,5,-33),new Vector3(-72,5,-28),
            new Vector3(13,3.6f,-36),new Vector3(-101,5.8f,-6),
            new Vector3(-94,7.4f,5.55f),new Vector3(-86,6.5f,10.45f)};
        static readonly float[] fullCastleLight={1.55f,3.4f,2.8f,2.15f,1.25f,1.1f,-1.7f,-1.55f,1.8f,1.5f};
        static readonly float[] legacyLight={1,1,-1,-1};
        readonly Transform[] mounts=new Transform[fullCastleLamps.Length];
        readonly Vector3[] offsets=new Vector3[fullCastleLamps.Length];
        readonly Vector4[] lamps=new Vector4[fullCastleLamps.Length];
        float[] lightWeights;
        Mesh seaMesh, bergMesh;
        MeshFilter bergFilter;
        Rect iceExclusion;
        GameObject scenery;
        CandyEnvironment environment;
        bool oldLighting;
        readonly Dictionary<Renderer,bool> hidden = new Dictionary<Renderer,bool>();
        readonly Dictionary<UniversalAdditionalCameraData,bool> desktopCameras=new();
        Volume desktopGlow;
        VolumeProfile glowProfile;
        Mesh practicalHalos;
        MeshFilter haloFilter;
        Material haloMaterial;
        float nextCheck;

        void OnEnable()
        {
            if(!Application.isPlaying) return;
            previousSky=RenderSettings.skybox;
            sky=new Material(skyShader); sea=new Material(waterShader);
            sky.SetTexture("_Horizon",horizon);
            scenery=new GameObject("Polar coast");scenery.transform.SetParent(transform,false);
            seaMesh=OceanSurface();
            Render("Open sea",seaMesh,sea);
            world=GetComponent<IWorldQuery>();
            foam=new Material(waterShader);foam.SetFloat("_ContactFoam",1);
            foamMesh=new Mesh{name="Foam around immersed ice"};foamMesh.MarkDynamic();
            Render("Ice contact foam",foamMesh,foam);
            offshoreIce=new Material(icebergMaterial){name="Moonlit offshore ice"};
            offshoreIce.SetFloat("_SurfaceFinish",1);
            offshoreIce.SetColor("_Tint",new Color(.31f,.49f,.73f));
            bergFilter=Render("Offshore ice field",null,offshoreIce);
            RefreshIcebergs();
            Apply();
        }

        MeshFilter Render(string label,Mesh mesh,Material material)
        {
            var go=new GameObject(label);go.transform.SetParent(scenery.transform,false);
            var filter=go.AddComponent<MeshFilter>();
            filter.sharedMesh=mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial=material;
            return filter;
        }

        void LateUpdate()
        {
            if(!scenery)return;
            if(Time.unscaledTime>=nextFoam){nextFoam=Time.unscaledTime+.18f;UpdateFoam();}
            if(Time.unscaledTime<nextCheck)return;
            nextCheck=Time.unscaledTime+1;Apply();
        }

        void Apply()
        {
            RenderSettings.skybox=sky;
            UpdateDesktopGlow();
            var env=CandyEnvironment.ForMap(this);
            if(!env)return;
            if(environment!=env){environment=env;oldLighting=env.applyLighting;}
            env.applyLighting=false;
            foreach(var r in env.GetComponentsInChildren<Renderer>(true))
            {
                if(!hidden.ContainsKey(r))hidden.Add(r,r.enabled);
                r.enabled=false;
            }
        }

        bool UsesDesktopGlow() => world!=null && world.PlayableBounds.size.x>180 &&
            Services.Session?.IsVR!=true && UniversalRenderPipeline.asset &&
            UniversalRenderPipeline.asset.supportsHDR;

        void UpdateDesktopGlow()
        {
            if(!UsesDesktopGlow())
            {
                if(desktopGlow)desktopGlow.enabled=false;
                RestoreDesktopCameras();
                return;
            }
            if(!desktopGlow)
            {
                var grade=new GameObject("Needlefrost practical glow",typeof(Volume));
                grade.transform.SetParent(scenery.transform,false);
                desktopGlow=grade.GetComponent<Volume>();
                desktopGlow.isGlobal=true;
                desktopGlow.priority=4;
                glowProfile=ScriptableObject.CreateInstance<VolumeProfile>();
                desktopGlow.sharedProfile=glowProfile;
                var bloom=glowProfile.Add<Bloom>();
                bloom.threshold.Override(1.03f);
                bloom.intensity.Override(.68f);
                bloom.scatter.Override(.67f);
                bloom.clamp.Override(5f);
            }
            desktopGlow.enabled=true;
            ConfigureDesktopCamera(Services.Session?.ActiveCamera);
        }

        public bool ConfigureDesktopCamera(Camera camera)
        {
            if(!camera || !desktopGlow || !desktopGlow.enabled || !UsesDesktopGlow() || !camera.allowHDR)
                return false;
            var data=camera.GetUniversalAdditionalCameraData();
            if(data.renderType!=CameraRenderType.Base || (data.volumeLayerMask.value&(1<<desktopGlow.gameObject.layer))==0)
                return false;
            if(!desktopCameras.ContainsKey(data))desktopCameras.Add(data,data.renderPostProcessing);
            data.renderPostProcessing=true;
            return true;
        }

        void RestoreDesktopCameras()
        {
            foreach(var pair in desktopCameras)
                if(pair.Key)pair.Key.renderPostProcessing=pair.Value;
            desktopCameras.Clear();
        }

        void UpdateFoam()
        {
            if(world==null)return;
            int revision=(world as ISyncedWorld)?.Revision??0;
            if(revision!=foamRevision)
            {
                foamRevision=revision;iceContacts.Clear();
                RefreshIcebergs();
                BindPracticals();
                BindChandeliers();
                BindLanternHalos();
                foreach(var body in world.Blocks)
                {
                    if(!body)continue;
                    var contact=body.GetComponent<Collider>() ?? body.GetComponentInChildren<Collider>();
                    if(contact)iceContacts.Add(contact);
                }
            }
            UpdatePracticals();
            foamVertices.Clear();foamUv.Clear();foamIndices.Clear();
            float seaY=world.WaterHeight(transform.position);
            float foamY=Mathf.Max(seaY,transform.TransformPoint(Vector3.up*OceanLevel).y)+.035f;
            shoreCells.Clear();
            foreach(var shape in iceContacts)
            {
                if(!shape || !shape.enabled || !shape.gameObject.activeInHierarchy)continue;
                Bounds b=shape.bounds;
                // Include the near-water shelf lip as well as the ice actually meeting the water.
                if(b.min.y>seaY+3f || b.max.y<=seaY)continue;
                if(Mathf.Min(b.extents.x,b.extents.z)<.25f || Mathf.Max(b.extents.x,b.extents.z)>36)continue;
                var min=ShoreCell(b.min);var max=ShoreCell(b.max);
                for(int x=min.x;x<=max.x;x++)
                for(int z=min.y;z<=max.y;z++)
                    shoreCells.Add(new Vector2Int(x,z));
            }
            AddShoreFoam(foamY);
            foreach(var strip in icebergSurfStrips)
            {
                int start=foamVertices.Count;
                foamVertices.AddRange(strip);
                for(int i=0;i<strip.Length;i+=2)
                {
                    foamUv.Add(Vector2.zero);foamUv.Add(Vector2.right);
                    int current=start+i,next=start+(i+2)%strip.Length;
                    foamIndices.Add(current);foamIndices.Add(next);foamIndices.Add(current+1);
                    foamIndices.Add(current+1);foamIndices.Add(next);foamIndices.Add(next+1);
                }
            }
            foamMesh.Clear();foamMesh.SetVertices(foamVertices);foamMesh.SetUVs(0,foamUv);
            foamMesh.SetTriangles(foamIndices,0);
        }

        static Vector2Int ShoreCell(Vector3 point) =>
            new Vector2Int(Mathf.FloorToInt(point.x/ShoreCellSize),Mathf.FloorToInt(point.z/ShoreCellSize));

        void AddShoreFoam(float foamY)
        {
            const int vertexLimit=11200;
            float halfCell=ShoreCellSize*.5f;
            var worldToLocal=transform.worldToLocalMatrix;
            foreach(var cell in shoreCells)
            {
                var center=new Vector3(cell.x*ShoreCellSize+halfCell,foamY,cell.y*ShoreCellSize+halfCell);
                foreach(var edge in shoreEdges)
                {
                    if(shoreCells.Contains(cell+edge))continue;
                    int first=foamVertices.Count;
                    if(first>=vertexLimit)return;
                    var outward=new Vector3(edge.x,0,edge.y);
                    var side=new Vector3(edge.y,0,-edge.x)*(halfCell+.08f);
                    var near=center+outward*(halfCell-.18f);
                    var far=center+outward*(halfCell+.86f);
                    foamVertices.Add(worldToLocal.MultiplyPoint3x4(near-side));
                    foamVertices.Add(worldToLocal.MultiplyPoint3x4(far-side));
                    foamVertices.Add(worldToLocal.MultiplyPoint3x4(near+side));
                    foamVertices.Add(worldToLocal.MultiplyPoint3x4(far+side));
                    foamUv.Add(Vector2.zero);foamUv.Add(Vector2.right);
                    foamUv.Add(Vector2.zero);foamUv.Add(Vector2.right);
                    foamIndices.Add(first);foamIndices.Add(first+2);foamIndices.Add(first+1);
                    foamIndices.Add(first+1);foamIndices.Add(first+2);foamIndices.Add(first+3);
                }
            }
        }

        void BindPracticals()
        {
            bool fullCastle=world.PlayableBounds.size.x>180;
            var sites=fullCastle?fullCastleLamps:lampSites;
            lightWeights=fullCastle?fullCastleLight:legacyLight;
            System.Array.Clear(mounts,0,mounts.Length);
            for(int i=0;i<sites.Length;i++)
            {
                var at=transform.TransformPoint(sites[i]);float nearest=float.PositiveInfinity;
                mounts[i]=null;
                foreach(var body in world.Blocks)
                {
                    if(!body)continue;
                    float d=(body.worldCenterOfMass-at).sqrMagnitude;
                    if(d>=nearest)continue;
                    nearest=d;mounts[i]=body.transform;
                }
                if(mounts[i])offsets[i]=mounts[i].InverseTransformPoint(at);
            }
        }

        void BindLanternHalos()
        {
            if(world.PlayableBounds.size.x<=180)return;
            if(!haloMaterial)
            {
                var shader=Resources.Load<Shader>("NinjaScenery/NinjaGlow");
                if(!shader)return;
                haloMaterial=new Material(shader){name="Needlefrost lantern halos"};
                haloMaterial.SetFloat("_NearFade",.40f);
                haloMaterial.SetFloat("_FarFade",95);
                haloMaterial.SetFloat("_FogDim",0);
                haloMaterial.SetFloat("_Intensity",1.14f);
                haloFilter=Render("Needlefrost lantern halos",null,haloMaterial);
            }
            if(practicalHalos)Destroy(practicalHalos);
            haloFilter.sharedMesh=null;
            var glow=new NinjaGlowMesh();
            int count=0;
            // These named emitters are stationary authored lanterns. Use their actual render bounds.
            foreach(var renderer in GetComponentsInChildren<MeshRenderer>())
            {
                var owner=renderer.transform.parent;
                if(renderer.name!="Art" || !owner || owner.name.IndexOf("chandelier",System.StringComparison.OrdinalIgnoreCase)>=0)
                    continue;
                string label=owner.name;
                bool bridge=label.StartsWith("Link lantern ",System.StringComparison.Ordinal) &&
                    label.EndsWith(" glass",System.StringComparison.Ordinal);
                bool flame=label.IndexOf("flame",System.StringComparison.OrdinalIgnoreCase)>=0;
                if((!bridge && !flame) || owner.GetComponentInParent<Rigidbody>())continue;
                Bounds bounds=renderer.bounds;
                if(!renderer.enabled || bounds.size.sqrMagnitude<.01f)continue;
                var center=scenery.transform.InverseTransformPoint(bounds.center);
                float radius=Mathf.Clamp(bounds.extents.magnitude*1.42f,.24f,.88f);
                glow.Halo(center,radius,new Color(1,.46f,.14f,.49f),count*.47f+1);
                if(++count==40)break;
            }
            if(glow.Count>0)haloFilter.sharedMesh=practicalHalos=glow.Build("Imported lantern halos",1.8f);
        }

        void UpdatePracticals()
        {
            for(int i=0;i<mounts.Length;i++)
            {
                if(!mounts[i] || !mounts[i].gameObject.activeInHierarchy){lamps[i]=Vector4.zero;continue;}
                var at=mounts[i].TransformPoint(offsets[i]);
                float pulse=lightWeights[i]>0 ? .96f+.04f*Mathf.Sin(Time.time*5.8f+i*2.37f) : 1;
                lamps[i]=new Vector4(at.x,at.y,at.z,lightWeights[i]*pulse);
            }
            Shader.SetGlobalVectorArray("_NeedlefrostMoonlitLights",lamps);
        }

        static Mesh OceanSurface()
        {
            // The fine central patch resolves chop near the player; the outside cells reach the horizon.
            const int cells=80,stride=cells+1;
            var verts=new Vector3[stride*stride];var tris=new int[cells*cells*6];
            float Coordinate(int k)
            {
                if(k==0)return -1350;
                if(k==cells)return 1350;
                return (k-cells*.5f)*1.8f;
            }
            for(int z=0;z<stride;z++)
            for(int x=0;x<stride;x++)
            {
                int v=z*stride+x;
                verts[v]=new Vector3(Coordinate(x),OceanLevel,Coordinate(z));
                if(x==cells||z==cells)continue;
                int t=(z*cells+x)*6;
                tris[t]=v;tris[t+1]=v+stride;tris[t+2]=v+stride+1;
                tris[t+3]=v;tris[t+4]=v+stride+1;tris[t+5]=v+1;
            }
            var mesh=new Mesh{name="Polar ocean chop"};mesh.vertices=verts;mesh.triangles=tris;
            mesh.RecalculateBounds();return mesh;
        }

        void RefreshIcebergs()
        {
            if(world==null)return;
            var bounds=world.PlayableBounds;
            var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);
            var max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
            for(int i=0;i<4;i++)
            {
                var point=new Vector3((i&1)==0?bounds.min.x:bounds.max.x,bounds.center.y,(i&2)==0?bounds.min.z:bounds.max.z);
                var local=transform.InverseTransformPoint(point);
                var xz=new Vector2(local.x,local.z);
                min=Vector2.Min(min,xz);max=Vector2.Max(max,xz);
            }
            const float clearance=3f;
            var exclusion=Rect.MinMaxRect(min.x-clearance,min.y-clearance,max.x+clearance,max.y+clearance);
            if(bergMesh&&exclusion==iceExclusion)return;
            if(bergMesh)Destroy(bergMesh);
            iceExclusion=exclusion;
            bergFilter.sharedMesh=bergMesh=Icebergs(exclusion,icebergSurfStrips);
        }

        static Mesh Icebergs(Rect exclusion,List<Vector3[]> surfStrips)
        {
            var vertices=new List<Vector3>();var indices=new List<int>();
            var surface=new List<Vector2>();
            surfStrips.Clear();
            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                int i=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);
                indices.Add(i);indices.Add(i+1);indices.Add(i+2);
            }
            var random=new System.Random(8071);
            float Rand(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
            for(int island=0;island<24;island++)
            {
                float angle=island*2.39996f,dist=Rand(78,170);
                var center=new Vector3(Mathf.Sin(angle)*dist,-1,Mathf.Cos(angle)*dist);
                for(int peak=0;peak<4;peak++)
                {
                    float r=Rand(4,14),h=Rand(5,21);
                    var foot=center+new Vector3(Rand(-9,9),0,Rand(-6,6));
                    float lean=Rand(-.72f,.72f);
                    var tip=foot+new Vector3(r*lean,h,r*Rand(-.35f,.35f));
                    var low=new Vector3[9];var mid=new Vector3[9];var crest=new Vector3[9];
                    for(int i=0;i<9;i++)
                    {
                        float a=i*Mathf.PI*2/9;
                        low[i]=foot+new Vector3(Mathf.Cos(a)*r*Rand(.86f,1.1f),0,Mathf.Sin(a)*r*.72f);
                        var rim=low[i]-foot;
                        mid[i]=foot+rim*Rand(.79f,.98f)+new Vector3(.3f,h*Rand(.13f,.30f),.14f);
                        crest[i]=tip+new Vector3(rim.x*.40f,-h*Rand(.08f,.49f),rim.z*.31f);
                    }
                    // Ridges are scenery. Keep their full footprint clear of the ship, bridges and courts.
                    var peakBounds=new Bounds(tip,Vector3.zero);
                    for(int i=0;i<9;i++)
                    {
                        peakBounds.Encapsulate(low[i]);peakBounds.Encapsulate(mid[i]);peakBounds.Encapsulate(crest[i]);
                    }
                    var footprint=Rect.MinMaxRect(peakBounds.min.x,peakBounds.min.z,peakBounds.max.x,peakBounds.max.z);
                    if(exclusion.Overlaps(footprint))continue;
                    var surf=new Vector3[low.Length*2];
                    for(int i=0;i<9;i++)
                    {
                        var waterline=Vector3.Lerp(low[i],mid[i],Mathf.InverseLerp(low[i].y,mid[i].y,OceanLevel));
                        var outwards=waterline-foot;outwards.y=0;
                        outwards.Normalize();
                        waterline.y=OceanLevel+.035f;
                        surf[i*2]=waterline-outwards*.14f;
                        surf[i*2+1]=waterline+outwards*1.32f;
                        int j=(i+1)%9;Face(low[i],mid[i],mid[j]);Face(low[i],mid[j],low[j]);
                        Face(mid[i],crest[i],crest[j]);Face(mid[i],crest[j],mid[j]);Face(crest[i],tip,crest[j]);
                    }
                    surfStrips.Add(surf);
                }
            }
            // Existing near-field ice uses the glacier finish. Distant summits use a hazier palette.
            for(int i=0;i<vertices.Count;i++)surface.Add(Vector2.zero);
            AddOuterIslands(exclusion,vertices,indices,surface);
            var mesh=new Mesh{name="Weathered offshore ridges"};mesh.SetVertices(vertices);mesh.SetUVs(0,surface);
            mesh.SetTriangles(indices,0);mesh.RecalculateNormals();return mesh;
        }

        static void AddOuterIslands(Rect coast,List<Vector3> vertices,List<int> indices,List<Vector2> surface)
        {
            var origin=new Vector3(coast.center.x,OceanLevel,coast.center.y);
            float coastRadius=coast.size.magnitude*.5f;
            void Island(float degrees,float distance,float length,float depth,float height,int seed,bool tabular=false)
            {
                float angle=degrees*Mathf.Deg2Rad;
                var offshore=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                var along=new Vector3(offshore.z,0,-offshore.x);
                var centre=origin+offshore*(coastRadius+distance);
                const int segments=24,rows=7;
                var points=new Vector3[segments+1,rows];
                for(int x=0;x<=segments;x++)
                {
                    float u=(float)x/segments;
                    float taper=Mathf.Pow(Mathf.Max(0,Mathf.Sin(u*Mathf.PI)),.58f);
                    float ridge=Mathf.PerlinNoise(seed+u*5.4f,.38f);
                    float split=Mathf.Abs(Mathf.Sin(u*13.7f+seed));
                    float summit=tabular?.70f+ridge*.12f:.21f+ridge*.83f+split*.25f;
                    float spine=(ridge-.5f)*.62f;
                    for(int z=0;z<rows;z++)
                    {
                        float v=2f*z/(rows-1)-1;
                        float shoulder=Mathf.Clamp01(1-Mathf.Abs(v-spine)/(v>spine?1-spine:1+spine));
                        float cut=tabular?Mathf.Clamp01(shoulder*3.8f):Mathf.Pow(shoulder,.86f);
                        float striation=Mathf.PerlinNoise(seed+u*13,z*.81f)-.5f;
                        points[x,z]=centre+along*((u-.5f)*length)+offshore*(v*(.12f+.88f*taper)*depth*.5f+ridge*depth*.15f)
                            +Vector3.up*(taper*cut*height*(summit+striation*(tabular?.045f:.23f))-1.8f);
                    }
                }
                void Triangle(Vector3 a,Vector3 b,Vector3 c)
                {
                    int first=vertices.Count;
                    vertices.Add(a);vertices.Add(b);vertices.Add(c);
                    indices.Add(first);indices.Add(first+1);indices.Add(first+2);
                    var kind=new Vector2(tabular?-32:-31,Mathf.Clamp01(distance/470f));
                    surface.Add(kind);surface.Add(kind);surface.Add(kind);
                }
                for(int x=0;x<segments;x++)
                for(int z=0;z<rows-1;z++)
                {
                    Triangle(points[x,z],points[x,z+1],points[x+1,z]);
                    Triangle(points[x+1,z],points[x,z+1],points[x+1,z+1]);
                }
            }
            Island(34,290,148,51,51,27);
            Island(52,248,49,23,13,49,true);
            Island(128,372,104,44,40,81);
            Island(203,267,136,56,44,36);
            Island(187,212,43,21,12,14,true);
            Island(282,337,93,48,36,65);
        }

        void OnDisable()
        {
            if(!scenery)return;
            ReleaseChandeliers();
            RestoreDesktopCameras();
            if(glowProfile)
            {
                foreach(var component in glowProfile.components)Destroy(component);
                Destroy(glowProfile);
            }
            glowProfile=null;
            desktopGlow=null;
            if(environment)environment.applyLighting=oldLighting;
            foreach(var pair in hidden)if(pair.Key)pair.Key.enabled=pair.Value;
            hidden.Clear();if(RenderSettings.skybox==sky)RenderSettings.skybox=previousSky;
            Destroy(scenery);Destroy(seaMesh);Destroy(bergMesh);Destroy(foamMesh);Destroy(sky);Destroy(sea);Destroy(foam);Destroy(offshoreIce);
            Destroy(practicalHalos);Destroy(haloMaterial);
        }
    }
}
