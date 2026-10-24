using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastleBots
{
    // Sample real solid faces, including compound rooms and convex flights.
    public static class BotGeometrySamples
    {
        static readonly Dictionary<Rigidbody,Collider[]> cache=new();
        static readonly Dictionary<Mesh,(Vector3[] vertices,int[] triangles)> meshData=new();
        static IWorldQuery world;
        static Rigidbody first;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset(){cache.Clear();meshData.Clear();world=null;first=null;}
        static Collider[] Shapes(Rigidbody body)
        {
            var current=Services.World;var head=current!=null&&current.Blocks.Count>0?current.Blocks[0]:null;
            if(!ReferenceEquals(world,current)||first!=head){Reset();world=current;first=head;}
            if(!cache.TryGetValue(body,out var shapes))cache[body]=shapes=body.GetComponentsInChildren<Collider>();
            return shapes;
        }
        public static bool Near(Rigidbody body,Vector3 feet,float above,float below,float radius)
        {
            foreach(var shape in Shapes(body))
            {
                if(!shape||!shape.enabled||shape.isTrigger||shape.attachedRigidbody!=body)continue;
                var bounds=shape.bounds;
                if(bounds.min.y>feet.y+above||bounds.max.y<feet.y-below)continue;
                if(Vector3.ProjectOnPlane(bounds.ClosestPoint(feet)-feet,Vector3.up).sqrMagnitude<=radius*radius)return true;
            }
            return false;
        }
        public static void Fill(Rigidbody body,List<Vector3> points)
        {
            points.Clear();var shapes=Shapes(body);
            foreach(var shape in shapes)
            {
                if(!shape||!shape.enabled||shape.isTrigger||shape.attachedRigidbody!=body)continue;
                var anchor=shape.transform;var matrix=anchor.localToWorldMatrix;var rotation=anchor.rotation;
                if(shape is BoxCollider box)
                {
                    var size=box.size;var center=box.center;var scale=anchor.lossyScale;
                    for(int axis=0;axis<3;axis++)for(int sign=-1;sign<=1;sign+=2)
                    {
                        var normal=Vector3.zero;normal[axis]=sign;if((rotation*normal).y<.4f)continue;
                        int a=(axis+1)%3,b=(axis+2)%3;
                        for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
                        {var p=center;p[axis]+=size[axis]*.5f*sign;p[a]+=size[a]*x*.37f;p[b]+=size[b]*z*.37f;points.Add(matrix.MultiplyPoint3x4(p));}
                        int longAxis=size[a]*scale[a]>=size[b]*scale[b]?a:b;
                        int shortAxis=longAxis==a?b:a;
                        if(size[longAxis]*scale[longAxis]>size[shortAxis]*scale[shortAxis]*1.5f)
                        {
                            int steps=Mathf.Clamp(Mathf.CeilToInt(size[longAxis]*scale[longAxis]*.8f/4.5f),2,24);
                            for(int step=0;step<=steps;step++)
                            {var p=center;p[axis]+=size[axis]*.5f*sign;p[longAxis]+=size[longAxis]*Mathf.Lerp(-.4f,.4f,step/(float)steps);points.Add(matrix.MultiplyPoint3x4(p));}
                        }

                    }
                }
                else if(shape is MeshCollider mesh&&mesh.sharedMesh)
                {
                    if(!meshData.TryGetValue(mesh.sharedMesh,out var data))meshData[mesh.sharedMesh]=data=(mesh.sharedMesh.vertices,mesh.sharedMesh.triangles);
                    for(int i=0;i<data.triangles.Length;i+=3)
                    {
                        var a=matrix.MultiplyPoint3x4(data.vertices[data.triangles[i]]);var b=matrix.MultiplyPoint3x4(data.vertices[data.triangles[i+1]]);var c=matrix.MultiplyPoint3x4(data.vertices[data.triangles[i+2]]);
                        if(Vector3.Cross(b-a,c-a).normalized.y<.4f)continue;
                        points.Add((a+b+c)/3);points.Add(a*.6f+b*.2f+c*.2f);points.Add(a*.2f+b*.6f+c*.2f);points.Add(a*.2f+b*.2f+c*.6f);
                    }
                }
            }
        }
    }
}
