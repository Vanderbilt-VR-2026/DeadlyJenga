using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using Unity.Collections;
using UnityEngine.Rendering;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // A snapshot of the instantiated map. Reused mesh data is written once.
    static class MarinaPhysicalExport
    {
        [Serializable] class Manifest { public List<Part> parts=new(); public List<Finish> materials=new(); public List<Solid> collision=new(); }
        [Serializable] class Part { public string path; public int mesh; public int[] slots; public float[] matrix; }
        [Serializable] class Finish { public string name, shader, colorMap, normalMap; public Color color; public float smooth,metal; public Vector4 uv; }
        [Serializable] class Solid { public string path,type; public int mesh=-1,axis; public float[] matrix; public Vector3 center,size; public float radius,height; public bool trigger; }

        public static int Write(Transform lobby,string dir)
        {
            Directory.CreateDirectory(dir);
            var manifest=new Manifest();
            var meshes=new Dictionary<Mesh,int>();
            var finishes=new Dictionary<Material,int>();
            var textures=new Dictionary<Texture,string>();
            using var writer=new BinaryWriter(File.Create(Path.Combine(dir,"geometry.bin")));
            string PathOf(Transform t)=>t==lobby ? lobby.name : t.parent ? PathOf(t.parent)+"/"+t.name : t.name;
            float[] MatrixOf(Transform t)
            {
                var m=lobby.worldToLocalMatrix*t.localToWorldMatrix;
                var v=new float[16]; for(int row=0;row<4;row++)for(int col=0;col<4;col++)v[row*4+col]=m[row,col];
                return v;
            }
            int Geometry(Mesh mesh)
            {
                if(meshes.TryGetValue(mesh,out int id))return id;
                id=meshes.Count; meshes.Add(mesh,id);
                using var access=MeshUtility.AcquireReadOnlyMeshData(mesh);
                var data=access[0];
                using var vertices=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
                using var uv=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
                using var normals=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
                using var colors=new NativeArray<Color32>(data.vertexCount,Allocator.Temp);
                data.GetVertices(vertices);
                if(data.HasVertexAttribute(VertexAttribute.Normal))data.GetNormals(normals);
                if(data.HasVertexAttribute(VertexAttribute.TexCoord0))data.GetUVs(0,uv);
                bool hasColor=data.HasVertexAttribute(VertexAttribute.Color);
                if(hasColor)data.GetColors(colors);
                writer.Write(id);writer.Write(vertices.Length);writer.Write(mesh.subMeshCount);
                for(int i=0;i<vertices.Length;i++)
                {
                    var v=vertices[i];var n=i<normals.Length?normals[i]:Vector3.zero;var t=i<uv.Length?uv[i]:Vector2.zero;
                    var c=hasColor?colors[i]:new Color32(255,255,255,255);
                    writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);writer.Write(n.x);writer.Write(n.y);writer.Write(n.z);
                    writer.Write(t.x);writer.Write(t.y);writer.Write(c.r);writer.Write(c.g);writer.Write(c.b);writer.Write(c.a);
                }
                for(int s=0;s<mesh.subMeshCount;s++){
                    var sub=data.GetSubMesh(s);
                    using var idx=new NativeArray<int>(sub.topology==MeshTopology.Triangles?sub.indexCount:0,Allocator.Temp);
                    if(idx.Length>0)data.GetIndices(idx,s);
                    writer.Write(idx.Length);foreach(int k in idx)writer.Write(k);
                }
                return id;
            }
            string TextureFile(Material m,string property,bool normal=false)
            {
                if(!m.HasProperty(property))return "";
                var t=m.GetTexture(property);
                if(!(t is Texture2D tex) || tex.width<4)return "";
                if(textures.TryGetValue(t,out var file))return file;
                var source=AssetDatabase.GetAssetPath(t);
                if(File.Exists(source) && Array.IndexOf(new[]{".png",".jpg",".jpeg",".tga",".exr"},Path.GetExtension(source).ToLowerInvariant())>=0)
                {
                    file="image-"+textures.Count+Path.GetExtension(source);
                    File.Copy(source,Path.Combine(dir,file),true);
                }
                else
                {
                    if(normal)return "";
                    file="image-"+textures.Count+".png";
                    int width=Mathf.Min(2048,tex.width),height=Mathf.Max(1,Mathf.RoundToInt((float)width*tex.height/tex.width));
                    var rt=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                    var prev=RenderTexture.active;var image=new Texture2D(width,height,TextureFormat.RGBA32,false);
                    try{Graphics.Blit(t,rt);RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();File.WriteAllBytes(Path.Combine(dir,file),image.EncodeToPNG());}
                    finally{RenderTexture.active=prev;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.Destroy(image);}
                }
                textures.Add(t,file);return file;
            }
            int MaterialId(Material m)
            {
                if(!m)return -1;
                if(finishes.TryGetValue(m,out int id))return id;
                id=finishes.Count;finishes.Add(m,id);
                string map=m.HasProperty("_BaseMap")?"_BaseMap":"_MainTex";
                var sc=m.HasProperty(map)?m.GetTextureScale(map):Vector2.one;
                var off=m.HasProperty(map)?m.GetTextureOffset(map):Vector2.zero;
                manifest.materials.Add(new Finish{name=m.name,shader=m.shader.name,color=m.HasProperty("_BaseColor")?m.GetColor("_BaseColor"):m.HasProperty("_Color")?m.color:Color.white,
                    metal=m.HasProperty("_Metallic")?m.GetFloat("_Metallic"):0,smooth=m.HasProperty("_Smoothness")?m.GetFloat("_Smoothness"):.38f,
                    uv=new Vector4(sc.x,sc.y,off.x,off.y),colorMap=TextureFile(m,map),normalMap=TextureFile(m,"_BumpMap",true)});
                return id;
            }
            foreach(var r in lobby.GetComponentsInChildren<MeshRenderer>())
            {
                var filter=r.GetComponent<MeshFilter>();if(!r.enabled||!filter||!filter.sharedMesh)continue;
                var mats=r.sharedMaterials;var slots=Array.ConvertAll(mats,MaterialId);
                manifest.parts.Add(new Part{path=PathOf(r.transform),matrix=MatrixOf(r.transform),mesh=Geometry(filter.sharedMesh),slots=slots});
            }
            foreach(var c in lobby.GetComponentsInChildren<Collider>())
            {
                if(!c.enabled)continue;
                var s=new Solid{path=PathOf(c.transform),matrix=MatrixOf(c.transform),type=c.GetType().Name,trigger=c.isTrigger};
                if(c is MeshCollider mc && mc.sharedMesh)s.mesh=Geometry(mc.sharedMesh);
                else if(c is BoxCollider b){s.center=b.center;s.size=b.size;}
                else if(c is SphereCollider sp){s.center=sp.center;s.radius=sp.radius;}
                else if(c is CapsuleCollider cp){s.center=cp.center;s.radius=cp.radius;s.height=cp.height;s.axis=cp.direction;}
                manifest.collision.Add(s);
            }
            File.WriteAllText(Path.Combine(dir,"map.json"),JsonUtility.ToJson(manifest));
            return manifest.parts.Count;
        }
    }
}
