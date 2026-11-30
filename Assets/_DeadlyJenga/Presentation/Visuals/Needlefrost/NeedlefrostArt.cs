using System.Collections.Generic;
using DeadlyJenga.CandyArt;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.Polar
{
    [DefaultExecutionOrder(980)]
    public sealed partial class NeedlefrostArt : MonoBehaviour
    {
        public Shader skyShader, waterShader;
        public Material icebergMaterial;
        public Texture2D horizon;
        const float OceanLevel=.08f;
        Material sky, sea, foam, previousSky, offshoreIce;
        Mesh foamMesh;
        IWorldQuery world;
        readonly List<Vector3> foamVertices=new List<Vector3>();
        readonly List<Vector2> foamUv=new List<Vector2>();
        readonly List<int> foamIndices=new List<int>();
        readonly List<Collider> iceContacts=new List<Collider>();
        readonly List<Bounds> shoreContacts=new List<Bounds>();
        readonly HashSet<Vector2Int> shoreCells=new HashSet<Vector2Int>();
        readonly List<Vector3[]> icebergSurfStrips=new List<Vector3[]>();
        int foamRevision=-1;
        float nextFoam;
        // Each practical follows the closest structural bearing through collapse and reset.
        static readonly Vector3[] lampSites={new Vector3(-24,17.6f,18.8f),new Vector3(16,18.6f,14.8f),
            new Vector3(0,17.9f,12.7f),new Vector3(16,3.9f,-6.6f)};
        static readonly Vector3[] fullCastleLamps={new Vector3(-135,13,10),new Vector3(0,14,-13.5f),
            new Vector3(-148,18,11),new Vector3(0,20,-8.2f),new Vector3(6,5,-33),new Vector3(-72,5,-28),
            new Vector3(12,2.8f,-31),new Vector3(-135,2.8f,-27)};
        static readonly float[] fullCastleLight={1.35f,1.8f,1.25f,2.05f,.95f,1.1f,-.7f,-.65f};
        static readonly float[] legacyLight={1,1,-1,-1};
        readonly Transform[] mounts=new Transform[8];
        readonly Vector3[] offsets=new Vector3[8];
        readonly Vector4[] lamps=new Vector4[8];
        float[] lightWeights;
        Mesh seaMesh, bergMesh;
        MeshFilter bergFilter;
        Rect iceExclusion;
        GameObject scenery;
        CandyEnvironment environment;
        bool oldLighting;
        readonly Dictionary<Renderer,bool> hidden = new Dictionary<Renderer,bool>();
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
            const int maxFoamContacts=480;
            const int segments=12;
            shoreContacts.Clear();shoreCells.Clear();
            foreach(var shape in iceContacts)
            {
                if(!shape || !shape.enabled || !shape.gameObject.activeInHierarchy)continue;
                Bounds b=shape.bounds;
                // Include the near-water shelf lip as well as the ice actually meeting the water.
                if(b.min.y>seaY+1.75f || b.max.y<=seaY)continue;
                if(Mathf.Min(b.extents.x,b.extents.z)<.25f || Mathf.Max(b.extents.x,b.extents.z)>36)continue;
                shoreContacts.Add(b);
                var min=ShoreCell(b.min);var max=ShoreCell(b.max);
                for(int x=min.x;x<=max.x;x++)
                for(int z=min.y;z<=max.y;z++)
                    shoreCells.Add(new Vector2Int(x,z));
            }
            int contacts=0;
            foreach(var b in shoreContacts)
            {
                if(!ExposedToSea(b))continue;
                if(contacts++>=maxFoamContacts)break;
                Vector3 local=transform.InverseTransformPoint(new Vector3(b.center.x,foamY,b.center.z));
                int start=foamVertices.Count;
                for(int k=0;k<=segments;k++)
                {
                    float a=k*(2f*Mathf.PI/segments),dx=Mathf.Cos(a),dz=Mathf.Sin(a);
                    float shell=1/Mathf.Max(Mathf.Abs(dx)/Mathf.Max(.1f,b.extents.x),Mathf.Abs(dz)/Mathf.Max(.1f,b.extents.z));
                    var dir=new Vector3(dx,0,dz);
                    foamVertices.Add(local+dir*(shell-.18f));foamUv.Add(Vector2.zero);
                    foamVertices.Add(local+dir*(shell+1.05f));foamUv.Add(Vector2.right);
                    if(k==segments)continue;
                    int v=start+k*2;
                    foamIndices.Add(v);foamIndices.Add(v+2);foamIndices.Add(v+1);
                    foamIndices.Add(v+1);foamIndices.Add(v+2);foamIndices.Add(v+3);
                }
            }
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
            new Vector2Int(Mathf.FloorToInt(point.x*.5f),Mathf.FloorToInt(point.z*.5f));

        bool ExposedToSea(Bounds bounds)
        {
            var min=ShoreCell(bounds.min);var max=ShoreCell(bounds.max);
            for(int x=min.x;x<=max.x;x++)
                if(!shoreCells.Contains(new Vector2Int(x,min.y-1)) ||
                    !shoreCells.Contains(new Vector2Int(x,max.y+1)))return true;
            for(int z=min.y;z<=max.y;z++)
                if(!shoreCells.Contains(new Vector2Int(min.x-1,z)) ||
                    !shoreCells.Contains(new Vector2Int(max.x+1,z)))return true;
            return false;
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

        void UpdatePracticals()
        {
            for(int i=0;i<mounts.Length;i++)
            {
                if(!mounts[i] || !mounts[i].gameObject.activeInHierarchy){lamps[i]=Vector4.zero;continue;}
                var at=mounts[i].TransformPoint(offsets[i]);
                lamps[i]=new Vector4(at.x,at.y,at.z,lightWeights[i]);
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
            var mesh=new Mesh{name="Weathered offshore ridges"};mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();return mesh;
        }

        void OnDisable()
        {
            if(!scenery)return;
            ReleaseChandeliers();
            if(environment)environment.applyLighting=oldLighting;
            foreach(var pair in hidden)if(pair.Key)pair.Key.enabled=pair.Value;
            hidden.Clear();if(RenderSettings.skybox==sky)RenderSettings.skybox=previousSky;
            Destroy(scenery);Destroy(seaMesh);Destroy(bergMesh);Destroy(foamMesh);Destroy(sky);Destroy(sea);Destroy(foam);Destroy(offshoreIce);
        }
    }
}
