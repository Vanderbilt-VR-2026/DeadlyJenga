using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.Presentation.Editor
{
    // Version 2 adds each frame's body centre (Q99 sea splashes).
    [ScriptedImporter(2,"motion")]
    public sealed class CreatureMotionImporter : ScriptedImporter
    {
        [Serializable] sealed class Header
        {
            public int vertices, frames;
            public string name;
            public float[] lo, span;
            public CreatureMotionAsset.Clip[] clips;
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            using var file=File.OpenRead(ctx.assetPath);
            using var stream=new GZipStream(file,CompressionMode.Decompress);
            using var read=new BinaryReader(stream);
            int jsonSize=read.ReadInt32(), vertices=read.ReadInt32(), indices=read.ReadInt32();
            var h=JsonUtility.FromJson<Header>(Encoding.UTF8.GetString(read.ReadBytes(jsonSize)));
            if(vertices!=h.vertices || vertices<=0 || indices<=0) throw new InvalidDataException("Invalid creature mesh");
            var asset=ScriptableObject.CreateInstance<CreatureMotionAsset>();
            asset.name=h.name; asset.clips=h.clips;
            asset.low=new Vector3(h.lo[0],h.lo[1],h.lo[2]);
            asset.span=new Vector3(h.span[0],h.span[1],h.span[2]);
            var mesh=new Mesh{name=h.name,indexFormat=vertices>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            var positions=new Vector3[vertices];
            var colors=new Color32[vertices];
            for(int i=0;i<vertices;i++) colors[i]=new Color32(read.ReadByte(),read.ReadByte(),read.ReadByte(),255);
            var triangles=new int[indices];
            for(int i=0;i<indices;i++)triangles[i]=read.ReadInt32();
            int width=Mathf.Min(1024,Mathf.NextPowerOfTwo(vertices));
            int rows=(vertices+width-1)/width;
            var lookup=new Vector2[vertices];
            for(int i=0;i<vertices;i++) lookup[i]=new Vector2((i%width+.5f)/width,i/width+.5f);
            foreach(var clip in h.clips)
            {
                int height=rows*clip.count;
                var tex=new Texture2D(width,height,TextureFormat.RGBAHalf,false,true)
                    {name=clip.name,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                var bits=new ushort[width*height*4];
                clip.centres=new Vector3[clip.count];
                for(int f=0;f<clip.count;f++)
                {
                    var data=read.ReadBytes(vertices*6);
                    if(data.Length!=vertices*6)throw new EndOfStreamException();
                    double sx=0,sy=0,sz=0;
                    for(int i=0;i<vertices;i++)
                    {
                        int p=i*6, k=(f*rows*width+i)*4;
                        float x=BitConverter.ToUInt16(data,p)/65535f,y=BitConverter.ToUInt16(data,p+2)/65535f,z=BitConverter.ToUInt16(data,p+4)/65535f;
                        bits[k]=Mathf.FloatToHalf(x);bits[k+1]=Mathf.FloatToHalf(y);bits[k+2]=Mathf.FloatToHalf(z);
                        sx+=x;sy+=y;sz+=z;
                        if(clip.first==0 && f==0)positions[i]=asset.low+Vector3.Scale(asset.span,new Vector3(x,y,z));
                    }
                    clip.centres[f]=asset.low+Vector3.Scale(asset.span,new Vector3((float)(sx/vertices),(float)(sy/vertices),(float)(sz/vertices)));
                }
                tex.SetPixelData(bits,0);tex.Apply(false,true);clip.poses=tex;
                ctx.AddObjectToAsset("clip-"+clip.first,tex);
            }
            mesh.vertices=positions;mesh.colors32=colors;mesh.uv=lookup;mesh.triangles=triangles;
            mesh.RecalculateNormals();mesh.bounds=new Bounds(asset.low+asset.span*.5f,asset.span+Vector3.one*.02f);
            mesh.UploadMeshData(true);asset.mesh=mesh;
            ctx.AddObjectToAsset("mesh",mesh);ctx.AddObjectToAsset("creature",asset);ctx.SetMainObject(asset);
        }
    }
}
