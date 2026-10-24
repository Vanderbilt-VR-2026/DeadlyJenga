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
                var anchor=shape.transform;
                if(shape is BoxCollider box)
                {
                    for(int axis=0;axis<3;axis++)for(int sign=-1;sign<=1;sign+=2)
                    {
                        var normal=Vector3.zero;normal[axis]=sign;if(anchor.TransformDirection(normal).y<.4f)continue;
                        int a=(axis+1)%3,b=(axis+2)%3;
                        for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
                        {var p=box.center;p[axis]+=box.size[axis]*.5f*sign;p[a]+=box.size[a]*x*.37f;p[b]+=box.size[b]*z*.37f;points.Add(anchor.TransformPoint(p));}
                        var scale=anchor.lossyScale;int longAxis=box.size[a]*scale[a]>=box.size[b]*scale[b]?a:b;
                        int shortAxis=longAxis==a?b:a;
                        if(box.size[longAxis]*scale[longAxis]>box.size[shortAxis]*scale[shortAxis]*1.5f)
                        {
                            int steps=Mathf.Clamp(Mathf.CeilToInt(box.size[longAxis]*scale[longAxis]*.8f/4.5f),2,24);
                            for(int step=0;step<=steps;step++)
                            {var p=box.center;p[axis]+=box.size[axis]*.5f*sign;p[longAxis]+=box.size[longAxis]*Mathf.Lerp(-.4f,.4f,step/(float)steps);points.Add(anchor.TransformPoint(p));}
                        }

                    }
                }
                else if(shape is MeshCollider mesh&&mesh.sharedMesh)
                {
                    if(!meshData.TryGetValue(mesh.sharedMesh,out var data))meshData[mesh.sharedMesh]=data=(mesh.sharedMesh.vertices,mesh.sharedMesh.triangles);
                    for(int i=0;i<data.triangles.Length;i+=3)
                    {
                        var a=anchor.TransformPoint(data.vertices[data.triangles[i]]);var b=anchor.TransformPoint(data.vertices[data.triangles[i+1]]);var c=anchor.TransformPoint(data.vertices[data.triangles[i+2]]);
                        if(Vector3.Cross(b-a,c-a).normalized.y<.4f)continue;
                        points.Add((a+b+c)/3);points.Add(a*.6f+b*.2f+c*.2f);points.Add(a*.2f+b*.6f+c*.2f);points.Add(a*.2f+b*.2f+c*.6f);
                    }
                }
            }
        }
    }
}
