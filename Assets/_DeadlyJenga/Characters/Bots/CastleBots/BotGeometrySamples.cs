using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastleBots
{
    // Sample real solid faces, including compound rooms and convex flights.
    public static class BotGeometrySamples
    {
        sealed class BodySamples
        {
            public Collider[] shapes;
            public readonly List<Collider> discovered=new();
            public float discoverAt;
            public readonly List<ShapeState> states=new();
            public readonly List<Vector3> points=new();
            public int version;public bool dirty=true;
        }
        struct ShapeState
        {
            public Collider shape;
            public bool active;
            public Matrix4x4 matrix;
            public Vector3 center,size;
            public Mesh mesh;
            public Bounds meshBounds;
            public int vertices;
            // Sub-centimetre jitter of a resting block keeps its samples; real moves rebuild them.
            static bool Close(Matrix4x4 a,Matrix4x4 b)
            {
                for(int row=0;row<3;row++)
                {
                    if(Mathf.Abs(a[row,3]-b[row,3])>.01f)return false;
                    for(int col=0;col<3;col++)if(Mathf.Abs(a[row,col]-b[row,col])>.004f)return false;
                }
                return true;
            }
            public bool Same(ShapeState other)=>shape==other.shape&&active==other.active&&Close(matrix,other.matrix)&&center.Equals(other.center)&&size.Equals(other.size)&&mesh==other.mesh&&meshBounds.Equals(other.meshBounds)&&vertices==other.vertices;
        }
        static readonly Dictionary<Rigidbody,BodySamples> cache=new();
        static readonly List<Rigidbody> cachedBodies=new();
        static int mapRevision,blockCount,retireCursor,lastTopologyFrame=-1;
        static bool repeatRetirement;
        readonly struct FaceSample
        {
            public readonly Vector3 normal,point;
            public FaceSample(Vector3 normal,Vector3 point){this.normal=normal;this.point=point;}
        }
        sealed class BoxFace {public Vector3 normal;public readonly List<Vector3> points=new();}
        static readonly Dictionary<(Vector3 center,Vector3 size,Vector3Int pattern),List<BoxFace>> boxSamples=new();
        static readonly Dictionary<Mesh,List<FaceSample>> meshSamples=new();
        static IWorldQuery world;
        static Rigidbody first;
        static int version;
        public static int MeshRevision {get;private set;}
        public static int Rebuilds {get;private set;}
        public static int Reuses {get;private set;}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset(){cache.Clear();cachedBodies.Clear();meshSamples.Clear();boxSamples.Clear();world=null;first=null;version=0;MeshRevision=0;Rebuilds=Reuses=0;mapRevision=blockCount=retireCursor=0;lastTopologyFrame=-1;repeatRetirement=false;}
        static void RetireReplacedBodies(IWorldQuery current,int count,int frame)
        {
            if(lastTopologyFrame==frame)return;
            lastTopologyFrame=frame;
            int revision=(current as ISyncedWorld)?.Revision??0;
            if(revision!=mapRevision||count<blockCount)
            {
                // Cargo swaps can keep the same world and hull while replacing every other body.
                if(retireCursor>0)repeatRetirement=true;
                else retireCursor=cachedBodies.Count;
            }
            mapRevision=revision;
            blockCount=count;
            for(int work=0;work<32 && retireCursor>0;work++)
            {
                int index=--retireCursor;
                var body=cachedBodies[index];
                if(body && body.gameObject.activeInHierarchy)continue;
                cache.Remove(body);
                int last=cachedBodies.Count-1;
                cachedBodies[index]=cachedBodies[last];
                cachedBodies.RemoveAt(last);
            }
            if(retireCursor==0 && repeatRetirement)
            {
                retireCursor=cachedBodies.Count;
                repeatRetirement=false;
            }
        }
        static BodySamples Entry(Rigidbody body)
        {
            var current=Services.World;
            var blocks=current?.Blocks;
            int count=blocks?.Count??0;
            var head=count>0?blocks[0]:null;
            if(!ReferenceEquals(world,current)||first!=head){Reset();world=current;first=head;}
            RetireReplacedBodies(current,count,Time.frameCount);
            if(!cache.TryGetValue(body,out var entry))
            {
                cache[body]=entry=new BodySamples();
                cachedBodies.Add(body);
            }
            if(entry.shapes==null||Time.time>=entry.discoverAt)
            {
                entry.discoverAt=Time.time+1+(uint)body.GetInstanceID()%31/31f;
                body.GetComponentsInChildren(true,entry.discovered);var found=entry.discovered;
                bool same=entry.shapes!=null&&entry.shapes.Length==found.Count;
                if(same)for(int i=0;i<found.Count;i++)if(entry.shapes[i]!=found[i]){same=false;break;}
                if(!same){entry.shapes=found.ToArray();entry.states.Clear();entry.dirty=true;}
            }
            return entry;
        }
        static Collider[] Shapes(Rigidbody body)=>Entry(body).shapes;
        // Call after editing mesh vertices in place; replacement meshes and collider edits are detected automatically.
        public static void Invalidate(Mesh mesh){MeshRevision++;if(mesh){meshSamples.Remove(mesh);}foreach(var e in cache.Values){e.states.Clear();e.dirty=true;}}
        public static int Version(Rigidbody body)=>cache.TryGetValue(body,out var entry)?entry.version:0;
        static ShapeState State(Collider shape,Rigidbody body,ref Transform lastTransform,ref Matrix4x4 lastMatrix)
        {
            var state=new ShapeState{shape=shape};
            if(!shape)return state;
            state.active=shape.enabled&&!shape.isTrigger&&shape.gameObject.activeInHierarchy&&shape.attachedRigidbody==body;
            var anchor = shape.transform;
            if (anchor != lastTransform)
            {
                lastTransform = anchor;
                lastMatrix = anchor.localToWorldMatrix;
            }
            state.matrix = lastMatrix;
            if(shape is BoxCollider box){state.center=box.center;state.size=box.size;}
            if(shape is MeshCollider collider&&collider.sharedMesh){state.mesh=collider.sharedMesh;state.vertices=state.mesh.vertexCount;state.meshBounds=state.mesh.bounds;}
            return state;
        }
        public static bool Near(Rigidbody body,Vector3 feet,float above,float below,float radius)
        {
            foreach(var shape in Shapes(body))
            {
                if(!shape||!shape.enabled||shape.isTrigger||!shape.gameObject.activeInHierarchy||shape.attachedRigidbody!=body)continue;
                var bounds=shape.bounds;
                if(bounds.min.y>feet.y+above||bounds.max.y<feet.y-below)continue;
                if(Vector3.ProjectOnPlane(bounds.ClosestPoint(feet)-feet,Vector3.up).sqrMagnitude<=radius*radius)return true;
            }
            return false;
        }
        public static void Fill(Rigidbody body,List<Vector3> points)
        {
            var entry = Refresh(body);
            points.Clear();
            points.AddRange(entry.points);
        }

        internal static int RefreshVersion(Rigidbody body) => Refresh(body).version;

        static BodySamples Refresh(Rigidbody body)
        {
            var entry=Entry(body);bool changed=entry.dirty||entry.states.Count!=entry.shapes.Length;
            // Shapes on the same GameObject share a matrix during this synchronous read.
            Transform lastTransform = null;
            Matrix4x4 lastMatrix = default;
            for(int i=0;i<entry.shapes.Length;i++)
            {
                var state=State(entry.shapes[i],body,ref lastTransform,ref lastMatrix);
                if(i>=entry.states.Count){entry.states.Add(state);changed=true;}
                else if(!entry.states[i].Same(state))
                {
                    var old=entry.states[i];
                    if(state.mesh&&state.mesh==old.mesh&&(state.vertices!=old.vertices||!state.meshBounds.Equals(old.meshBounds)))meshSamples.Remove(state.mesh);
                    entry.states[i]=state;changed=true;
                }
            }
            if(changed){Sample(body,entry.points,entry.shapes);entry.version=++version;entry.dirty=false;Rebuilds++;}else Reuses++;
            return entry;
        }
        // Static meshes may be very large or non-readable. Probe the collider itself at
        // several heights so a bridge or ceiling never merges the floors under it.
        internal static void SampleStatic(Collider shape, List<Vector3> points)
        {
            var anchor = shape.transform;
            if (shape is BoxCollider box)
            {
                var size = box.size;
                var scale = anchor.lossyScale;
                var normals = anchor.worldToLocalMatrix.transpose;
                for (int axis = 0; axis < 3; axis++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 normal = Vector3.zero;
                    normal[axis] = sign;
                    if (normals.MultiplyVector(normal).normalized.y < .4f) continue;
                    int a = (axis + 1) % 3, b = (axis + 2) % 3;
                    int width = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(size[a] * scale[a]) / 3), 2, 10);
                    int depth = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(size[b] * scale[b]) / 3), 2, 10);
                    for (int x = 0; x <= width; x++)
                    for (int z = 0; z <= depth; z++)
                    {
                        Vector3 point = box.center;
                        point[axis] += size[axis] * .5f * sign;
                        point[a] += size[a] * Mathf.Lerp(-.4f, .4f, x / (float)width);
                        point[b] += size[b] * Mathf.Lerp(-.4f, .4f, z / (float)depth);
                        points.Add(point);
                    }
                }
                return;
            }
            SampleColliderHits(shape, points, true);
        }

        static void SampleColliderHits(Collider shape, List<Vector3> points, bool local)
        {
            var bounds = shape.bounds;
            var anchor = shape.transform;
            int layers = shape is MeshCollider mesh && mesh.convex ? 1 : Mathf.Clamp(Mathf.CeilToInt(bounds.size.y / 2), 1, 4);
            for (int x = 0; x < 3; x++)
            for (int z = 0; z < 3; z++)
            {
                float px = Mathf.Lerp(bounds.min.x, bounds.max.x, .15f + x * .35f);
                float pz = Mathf.Lerp(bounds.min.z, bounds.max.z, .15f + z * .35f);
                float above = bounds.max.y + .1f;
                for (int level = 0; level < layers; level++)
                {
                    if (!shape.Raycast(new Ray(new Vector3(px, above, pz), Vector3.down), out var hit, above - bounds.min.y + .2f))
                    {
                        above = Mathf.Lerp(bounds.max.y, bounds.min.y, (level + 1f) / layers);
                        continue;
                    }
                    if (hit.normal.y >= .4f) points.Add(local ? anchor.InverseTransformPoint(hit.point) : hit.point);
                    above = hit.point.y - .15f;
                    if (above < bounds.min.y) break;
                }
            }
        }

        static void Sample(Rigidbody body,List<Vector3> points,Collider[] shapes)
        {
            points.Clear();
            foreach(var shape in shapes)
            {
                if(!shape||!shape.enabled||shape.isTrigger||!shape.gameObject.activeInHierarchy||shape.attachedRigidbody!=body)continue;
                var anchor=shape.transform;var matrix=anchor.localToWorldMatrix;
                if(shape is BoxCollider box)
                {
                    var size=box.size;var center=box.center;var scale=anchor.lossyScale;var pattern=Vector3Int.zero;
                    scale=new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
                    for(int axis=0;axis<3;axis++)
                    {
                        int a=(axis+1)%3,b=(axis+2)%3;int longAxis=size[a]*scale[a]>=size[b]*scale[b]?a:b;int shortAxis=longAxis==a?b:a;
                        if(size[longAxis]*scale[longAxis]>size[shortAxis]*scale[shortAxis]*1.5f)pattern[axis]=(longAxis+1)*32+Mathf.Clamp(Mathf.CeilToInt(size[longAxis]*scale[longAxis]*.8f/4.5f),2,24);
                    }
                    var key=(center,size,pattern);
                    if(!boxSamples.TryGetValue(key,out var faces))
                    {
                        faces=new List<BoxFace>(6);
                        for(int axis=0;axis<3;axis++)for(int sign=-1;sign<=1;sign+=2)
                        {
                            var face=new BoxFace();face.normal[axis]=sign;faces.Add(face);
                            int a=(axis+1)%3,b=(axis+2)%3;
                            for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
                            {var p=center;p[axis]+=size[axis]*.5f*sign;p[a]+=size[a]*x*.37f;p[b]+=size[b]*z*.37f;face.points.Add(p);}
                            if(pattern[axis]!=0)
                            {
                                int longAxis=pattern[axis]/32-1,steps=pattern[axis]%32;
                                int shortAxis=a==longAxis?b:a;
                                for(int step=0;step<=steps;step++)
                                {
                                    if(step*2==steps)continue;
                                    var p=center;p[axis]+=size[axis]*.5f*sign;p[longAxis]+=size[longAxis]*Mathf.Lerp(-.4f,.4f,step/(float)steps);face.points.Add(p);
                                }
                                // Crossing beams can leave usable approaches near their middle corners.
                                for(int edge=-1;edge<=1;edge+=2)
                                for(int side=-1;side<=1;side+=2)
                                {
                                    var p=center;
                                    p[axis]+=size[axis]*.5f*sign;
                                    p[longAxis]+=size[longAxis]*side*.11f;
                                    p[shortAxis]+=size[shortAxis]*edge*.37f;
                                    face.points.Add(p);
                                }
                            }
                        }
                        boxSamples[key]=faces;
                    }
                    var normals=anchor.worldToLocalMatrix.transpose;
                    foreach(var face in faces)if(normals.MultiplyVector(face.normal).normalized.y>=.4f)
                        foreach(var point in face.points)points.Add(matrix.MultiplyPoint3x4(point));
                }
                else if(shape is MeshCollider mesh&&mesh.sharedMesh)
                {
                    if (!mesh.sharedMesh.isReadable)
                    {
                        SampleColliderHits(mesh, points, false);
                        continue;
                    }
                    if(!meshSamples.TryGetValue(mesh.sharedMesh,out var faces))
                    {
                        var vertices=mesh.sharedMesh.vertices;var triangles=mesh.sharedMesh.triangles;faces=new List<FaceSample>();
                        for(int i=0;i<triangles.Length;i+=3)
                        {
                            var a=vertices[triangles[i]];var b=vertices[triangles[i+1]];var c=vertices[triangles[i+2]];
                            var normal=Vector3.Cross(b-a,c-a).normalized;
                            faces.Add(new FaceSample(normal,(a+b+c)/3));faces.Add(new FaceSample(normal,a*.6f+b*.2f+c*.2f));
                            faces.Add(new FaceSample(normal,a*.2f+b*.6f+c*.2f));faces.Add(new FaceSample(normal,a*.2f+b*.2f+c*.6f));
                        }
                        meshSamples[mesh.sharedMesh]=faces;
                    }
                    var normalMatrix=matrix.inverse.transpose;float winding=matrix.determinant<0?-1:1;
                    foreach(var face in faces)
                        if((normalMatrix.MultiplyVector(face.normal)*winding).normalized.y>=.4f)points.Add(matrix.MultiplyPoint3x4(face.point));
                }
            }
        }
    }
}
