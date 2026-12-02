using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using DeadlyJenga.Core;

namespace DeadlyJenga.CandyArt
{
    [ExecuteAlways,RequireComponent(typeof(MeshFilter))]
    public sealed class CandySandbar:MonoBehaviour
    {
        public CandyArtProfile profile;
        [Tooltip("The map this sand surrounds. Any component that implements IMapFootprint.")]
        [FormerlySerializedAs("generator")] public MonoBehaviour map;
        IMapFootprint Map => map as IMapFootprint;
        static readonly List<Footprint> ground = new List<Footprint>();
        Mesh owned;Texture2D heights;int signature;
        public Texture2D HeightMap=>heights;
        public Vector2 HalfSize{get;private set;}
        internal bool CompactSandbar { get; set; }
        internal bool TwinSandbar { get; set; }
        internal MeshCollider AuthoredBeach { get; set; }
        internal bool CatwalksBeach { get; set; }
        internal bool CompactCastleBeach { get; set; }
        internal float BeachWaterOffset { get; set; }
        Vector2 coastHalf;
        Vector3[] flatVertices, caveVertices;
        float[] sandX, sandZ;
        int terrainResolution;
        bool deformed;
        public float SampleHeight(Vector2 p)=>SurfaceHeight(p);
        struct Foot {public Vector2 center,half;public Quaternion rotation;}
        readonly List<Foot> feet=new List<Foot>();
        void OnEnable(){Refresh();}
        void OnDisable(){Release();}
        void Dispose(Object item){if(!item)return;if(Application.isPlaying)Destroy(item);else DestroyImmediate(item);}
        void Release(){Dispose(owned);Dispose(heights);owned=null;heights=null;flatVertices=caveVertices=null;deformed=false;}

        internal bool TrySampleSurface(Vector3 point, out Vector3 surface)
        {
            surface = default;
            if (!owned || !isActiveAndEnabled || !TryGetComponent<MeshRenderer>(out var renderer) ||
                !renderer.enabled) return false;
            var local = transform.InverseTransformPoint(point);
            if (Mathf.Abs(local.x) > HalfSize.x || Mathf.Abs(local.z) > HalfSize.y) return false;
            local.y = SurfaceHeight(new Vector2(local.x, local.z));
            surface = transform.TransformPoint(local);
            return true;
        }

        // Centres and dimensions are in local space. Overlapping holes share a floor.
        internal void ApplyCaveIns(IReadOnlyList<Vector4> craters)
        {
            if (!owned || (craters.Count == 0 && !deformed)) return;
            if (flatVertices == null)
            {
                flatVertices = owned.vertices;
                owned.MarkDynamic();
            }
            caveVertices ??= new Vector3[flatVertices.Length];
            System.Array.Copy(flatVertices, caveVertices, flatVertices.Length);

            int row = terrainResolution + 1;
            foreach (var crater in craters)
            {
                float cell = Mathf.Max(sandX[row / 2 + 1] - sandX[row / 2], sandZ[row / 2 + 1] - sandZ[row / 2]);
                float radius = Mathf.Max(crater.z, cell * 2.25f);
                float reach = radius * 1.14f;
                int minX = Mathf.Max(1, AtOrAbove(sandX, crater.x - reach));
                int maxX = Mathf.Min(row - 2, AtOrAbove(sandX, crater.x + reach));
                int minZ = Mathf.Max(1, AtOrAbove(sandZ, crater.y - reach));
                int maxZ = Mathf.Min(row - 2, AtOrAbove(sandZ, crater.y + reach));
                for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    int index = z * row + x;
                    var original = flatVertices[index];
                    var offset = new Vector2(original.x - crater.x, original.z - crater.y);
                    float irregularity = Mathf.PerlinNoise(original.x * .85f + 17, original.z * .85f + 6);
                    float distance = offset.magnitude / (radius * (.94f + .12f * irregularity));
                    if (distance >= 1.07f) continue;
                    float bowl = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.09f, .88f, distance));
                    float lip = 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(distance - .87f) / .20f);
                    float y = original.y - crater.w * bowl + Mathf.Min(.11f, crater.w * .24f) * lip;
                    if (y < original.y) caveVertices[index].y = Mathf.Min(caveVertices[index].y, y);
                    else if (caveVertices[index].y >= original.y) caveVertices[index].y = Mathf.Max(caveVertices[index].y, y);
                }
            }
            owned.SetVertices(caveVertices);
            owned.RecalculateBounds();
            owned.RecalculateNormals();
            deformed = craters.Count != 0;
        }

        static int AtOrAbove(float[] axis, float value)
        {
            int index = System.Array.BinarySearch(axis, value);
            return index < 0 ? ~index : index;
        }

        static float[] MeshAxis(int resolution, float span, float beach, bool catwalks)
        {
            var axis = new float[resolution + 1];
            int fringe = catwalks ? 16 : 0;
            beach = catwalks ? Mathf.Min(span, beach + 6) : span;
            for (int i = 0; i <= resolution; i++)
            {
                if (i < fringe) axis[i] = Mathf.Lerp(-span, -beach, i / (float)fringe);
                else if (i > resolution - fringe) axis[i] = Mathf.Lerp(beach, span, (i + fringe - resolution) / (float)fringe);
                else axis[i] = Mathf.Lerp(-beach, beach, (i - fringe) / (float)(resolution - fringe * 2));
            }
            return axis;
        }
        public void Refresh()
        {
            if(!profile)return;var shape=map?Map:null;
            int hash=profile.terrainResolution*4+(CatwalksBeach?1:0)+(CompactSandbar?2:0);
            void Hash(float value){hash=hash*31+value.GetHashCode();}
            Hash(profile.sandMargin);Hash(profile.sandRelief);Hash(profile.sandDepth);Hash(profile.sandShoreWidth);Hash(profile.islandRadius);
            if(shape!=null)Hash(shape.FootprintVersion);
            Hash(CompactCastleBeach ? 1 : 0);
            if(CatwalksBeach) Hash(BeachWaterOffset);
            if(AuthoredBeach) Hash(AuthoredBeach.GetInstanceID());
            if(TwinSandbar) Hash(1);
            if(owned&&heights&&hash==signature)return;
            Release();feet.Clear();float half=shape!=null?shape.FootprintHalfSize:profile.islandRadius*.65f;
            // A softly oval natural island has room at its shoulders while covering the castle's corners.
            coastHalf=new Vector2(half+profile.sandMargin+2.7f,half+profile.sandMargin+2.3f);
            if(shape!=null){ground.Clear();shape.GetGroundFootprints(ground);
                foreach(var piece in ground)feet.Add(new Foot{center=piece.center,half=piece.halfSize,rotation=Quaternion.Inverse(piece.rotation)});}
            if(CompactCastleBeach) coastHalf=new Vector2(31.9f,40.2f);
            else if(CatwalksBeach) coastHalf=CastleCoastRadii(half);
            if (AuthoredBeach)
            {
                var bounds = AuthoredBeach.sharedMesh.bounds;
                coastHalf = new Vector2(bounds.extents.x, bounds.extents.z) * .93f;
            }
            else if(CompactSandbar) coastHalf=new Vector2(half+2.2f,half+1.9f);
            HalfSize=coastHalf+Vector2.one*(CatwalksBeach?56f:profile.sandShoreWidth);
            BuildMesh();signature=hash;
        }
        Vector2 CastleCoastRadii(float half)
        {
            var aspect=new Vector2(1.10f,.97f);
            float reach=half;
            foreach(var foot in feet)
            {
                Quaternion rotation=Quaternion.Inverse(foot.rotation);
                for(int x=-1;x<=1;x+=2)
                for(int z=-1;z<=1;z+=2)
                {
                    Vector3 offset=rotation*new Vector3(x*foot.half.x,0,z*foot.half.y);
                    Vector2 corner=foot.center+new Vector2(offset.x,offset.z);
                    reach=Mathf.Max(reach,new Vector2(corner.x/aspect.x,corner.y/aspect.y).magnitude);
                }
            }
            return aspect*(reach+Mathf.Max(7.3f,profile.sandMargin+4.4f));
        }

        float SupportDistance(Vector2 p)
        {
            float distance=float.PositiveInfinity;
            foreach(var foot in feet)
            {
                Vector3 local=foot.rotation*new Vector3(p.x-foot.center.x,0,p.y-foot.center.y);
                Vector2 q=new Vector2(Mathf.Abs(local.x),Mathf.Abs(local.z))-foot.half;
                float d=new Vector2(Mathf.Max(q.x,0),Mathf.Max(q.y,0)).magnitude+Mathf.Min(Mathf.Max(q.x,q.y),0);
                distance=Mathf.Min(distance,d);
            }
            return distance;
        }
        public float ShapeDistance(Vector2 p)
        {
            if (TwinSandbar)
            {
                // Distance to the union of the two Blender shelves. The imported collider
                // remains the source of truth for the emerged sand and the neck.
                Vector2 radii = new(10.25f, 8.45f);
                float west = new Vector2((p.x + 8) / radii.x, p.y / radii.y).magnitude;
                float east = new Vector2((p.x - 8) / radii.x, p.y / radii.y).magnitude;
                return (Mathf.Min(west, east) - 1) * radii.y;
            }
            Vector2 half=coastHalf;
            Vector2 q=new Vector2(Mathf.Abs(p.x)/half.x,Mathf.Abs(p.y)/half.y);
            float coast=(Mathf.Pow(q.x*q.x*q.x+q.y*q.y*q.y,1f/3)-1)*Mathf.Min(half.x,half.y);
            float a=Mathf.Atan2(p.y,p.x);
            float shoulder=.22f*Mathf.Sin(a*3+.7f)+.15f*Mathf.Sin(a*5-1.2f)+.09f*Mathf.Sin(a*7+.4f);
            if(CompactCastleBeach)
            {
                float superellipse = Mathf.Pow(Mathf.Pow(q.x, 9.5f) + Mathf.Pow(q.y, 9.5f), 1f / 9.5f);
                return (superellipse - 1) * Mathf.Min(half.x, half.y) - shoulder;
            }
            if(CatwalksBeach)
            {
                float headland=3.2f*Mathf.Sin(a-.95f)+2.45f*Mathf.Sin(a*3-1.4f);
                float coves=1.72f*Mathf.Sin(a*5+.4f)+.72f*Mathf.Sin(a*9-1.25f);
                float grain=(Mathf.PerlinNoise(p.x*.15f+12.6f,p.y*.15f+4.7f)-.5f)*1.32f;
                return (q.magnitude-1)*Mathf.Min(half.x,half.y)-headland-coves-grain;
            }
            return coast-shoulder;
        }
        float SurfaceHeight(Vector2 p)
        {
            if (AuthoredBeach)
            {
                float unit = Mathf.Abs(transform.lossyScale.y);
                var start = transform.TransformPoint(new Vector3(p.x, 2, p.y));
                if (AuthoredBeach.Raycast(new Ray(start, -transform.up), out var hit, 5 * unit))
                    return transform.InverseTransformPoint(hit.point).y;
                return BeachWaterOffset - .34f - Mathf.Clamp(ShapeDistance(p) * .22f, 0, 9f);
            }
            float edge=ShapeDistance(p);
            float bank=-profile.sandDepth*Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.2f,profile.sandShoreWidth,edge));
            float support=SupportDistance(p);
            float reliefMask=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.48f,1.4f,support));
            float n=Mathf.PerlinNoise(p.x*.32f+21.7f,p.y*.32f+9.1f)*.72f+Mathf.PerlinNoise(p.x*.67f+8,p.y*.67f+31)*.28f;
            // Rounded dips leave raised molded ridges at support level; terrain never intrudes into a player or block.
            float relief=-profile.sandRelief*(.12f+.88f*n)*reliefMask;
            if (CompactCastleBeach)
            {
                float wet = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 1.8f, edge));
                float depth = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.8f, 22, edge));
                return Mathf.Lerp(0, Mathf.Min(0, BeachWaterOffset - .3f), wet) - 8.5f * depth;
            }
            if(CatwalksBeach)
            {
                float a=Mathf.Atan2(p.y,p.x);
                float exposure=.5f+.5f*Mathf.Sin(a*2+.84f);
                float beachWidth=Mathf.Lerp(5.2f,10.5f,exposure);
                float wetRamp=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-beachWidth,5.0f,edge));
                float shelfLength=Mathf.Lerp(27f,44f,exposure);
                float shelfDistance=Mathf.Max(0,edge+1.5f);
                float shelf=1-Mathf.Exp(-Mathf.Pow(shelfDistance/shelfLength,2.05f));
                float dryLevel=Mathf.Max(.06f,BeachWaterOffset+.32f);
                float bed=Mathf.Lerp(dryLevel,BeachWaterOffset-.30f,wetRamp)-8.9f*shelf;
                float bedDetail=(n-.5f)*.18f*wetRamp*(1-shelf);
                float supported=1-reliefMask;
                float supportLevel=Mathf.Max(0,bed);
                return Mathf.Lerp(bed+relief*.11f*(1-wetRamp)+bedDetail,supportLevel,supported);
            }
            return bank+relief*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,profile.sandShoreWidth,edge)));
        }
        void BuildMesh()
        {
            int resolution=CatwalksBeach?160:Mathf.Clamp(profile.terrainResolution,48,160),row=resolution+1;
            terrainResolution=resolution;
            sandX = MeshAxis(resolution, HalfSize.x, coastHalf.x, CatwalksBeach);
            sandZ = MeshAxis(resolution, HalfSize.y, coastHalf.y, CatwalksBeach);
            var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();var samples=new float[row*row];
            for(int z=0;z<=resolution;z++)for(int x=0;x<=resolution;x++)
            {
                Vector2 p = new Vector2(Mathf.Lerp(-HalfSize.x, HalfSize.x, (float)x / resolution), Mathf.Lerp(-HalfSize.y, HalfSize.y, (float)z / resolution));
                samples[z * row + x] = SurfaceHeight(p);
            }
            for(int z=0;z<=resolution;z++)for(int x=0;x<=resolution;x++)
            {
                var p = new Vector2(sandX[x], sandZ[z]);
                var unit = new Vector2(p.x / (2 * HalfSize.x) + .5f, p.y / (2 * HalfSize.y) + .5f);
                var texel = unit * resolution;
                int left = Mathf.Min(resolution - 1, Mathf.FloorToInt(texel.x));
                int near = Mathf.Min(resolution - 1, Mathf.FloorToInt(texel.y));
                float first = Mathf.Lerp(samples[near * row + left], samples[near * row + left + 1], texel.x - left);
                float second = Mathf.Lerp(samples[(near + 1) * row + left], samples[(near + 1) * row + left + 1], texel.x - left);
                vertices.Add(new Vector3(p.x, Mathf.Lerp(first, second, texel.y - near), p.y));
                uv.Add(unit);
            }
            for(int z=0;z<resolution;z++)for(int x=0;x<resolution;x++)
            {int a=z*row+x,b=a+1,c=a+row,d=c+1;triangles.Add(a);triangles.Add(c);triangles.Add(b);triangles.Add(b);triangles.Add(c);triangles.Add(d);}
            var border=new List<int>();for(int x=0;x<resolution;x++)border.Add(x);for(int z=0;z<resolution;z++)border.Add(z*row+resolution);for(int x=resolution;x>0;x--)border.Add(resolution*row+x);for(int z=resolution;z>0;z--)border.Add(z*row);
            int bottom=vertices.Count;float floor=CatwalksBeach?BeachWaterOffset-10f:-profile.sandDepth-1.2f;
            foreach(int id in border){var v=vertices[id];v.y=floor;vertices.Add(v);uv.Add(Vector2.zero);}
            int center=vertices.Count;vertices.Add(new Vector3(0,floor,0));uv.Add(Vector2.zero);
            for(int i=0;i<border.Count;i++)
            {int j=(i+1)%border.Count,a=border[i],b=border[j],c=bottom+i,d=bottom+j;triangles.Add(a);triangles.Add(b);triangles.Add(c);triangles.Add(b);triangles.Add(d);triangles.Add(c);triangles.Add(center);triangles.Add(c);triangles.Add(d);}
            owned=new Mesh{name="Tight molded sand terrain",hideFlags=HideFlags.HideAndDontSave};owned.SetVertices(vertices);owned.SetUVs(0,uv);owned.SetTriangles(triangles,0);owned.RecalculateNormals();owned.RecalculateBounds();GetComponent<MeshFilter>().sharedMesh=owned;
            heights=new Texture2D(row,row,TextureFormat.RFloat,false,true){name="Static sand terrain heights",hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};heights.SetPixelData(samples,0);heights.Apply(false,true);
        }
    }
}
