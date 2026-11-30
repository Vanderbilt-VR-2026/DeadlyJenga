using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt.Marina
{
    // Art brought over from the Blender lobby pass. It only replaces how things look:
    // collision still comes from MarinaMesh and is handed to the lobby as before.
    public sealed partial class MayhemMarina
    {
        // Turn off to get the procedural lobby exactly as it was.
        public static bool UseBlenderArt = true;
        public Transform BlenderArt {get;private set;}

        void BlenderArtPass()
        {
            if(!UseBlenderArt)return;
            var data=Resources.Load<TextAsset>("MayhemMarina/MarinaCanopy");
            var shader=Resources.Load<Shader>("MayhemMarina/MarinaSailcloth");
            if(!data||!shader){Debug.LogWarning("[Marina] Blender canopy missing; keeping the old net canopy.");return;}
            var canopy=ReadMesh(data.bytes,"Marina · Blender canopy");
            if(!canopy)return;
            int canopyTriangles=(int)canopy.GetIndexCount(0)/3;
            // The Blender sailcloth replaces the old net cloth (its collision stays).
            foreach(Transform child in visual)
                if(child.name.EndsWith("NetCloth"))child.gameObject.SetActive(false);
            BlenderArt=new GameObject("Visual · Blender art").transform;BlenderArt.SetParent(visual,false);
            var go=new GameObject("Blender canopy",typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(BlenderArt,false);
            go.GetComponent<MeshFilter>().sharedMesh=canopy;
            var material=new Material(shader){name="Marina sailcloth",enableInstancing=true};
            var renderer=go.GetComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            extraMeshes.Add(canopy);extraMaterials.Add(material);
            Debug.Log($"[Marina] Blender canopy: {canopyTriangles} triangles, bounds {canopy.bounds}");
        }

        static Mesh ReadMesh(byte[] bytes,string name)
        {
            using var reader=new BinaryReader(new MemoryStream(bytes));
            int vertexCount=reader.ReadInt32(),indexCount=reader.ReadInt32();
            if(vertexCount<=0||indexCount<=0||bytes.Length!=8+vertexCount*36+indexCount*4)
            {Debug.LogWarning("[Marina] Blender canopy file has the wrong size.");return null;}
            var positions=new Vector3[vertexCount];var normals=new Vector3[vertexCount];
            var uv=new Vector2[vertexCount];var kind=new Vector2[vertexCount];
            for(int i=0;i<vertexCount;i++)
            {
                positions[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                normals[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                uv[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                kind[i]=new Vector2(reader.ReadSingle(),0);
            }
            var indices=new int[indexCount];
            for(int i=0;i<indexCount;i++)indices[i]=reader.ReadInt32();
            var mesh=new Mesh{name=name,indexFormat=vertexCount>65000?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.vertices=positions;mesh.normals=normals;mesh.uv=uv;mesh.uv2=kind;mesh.triangles=indices;
            mesh.RecalculateBounds();mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
