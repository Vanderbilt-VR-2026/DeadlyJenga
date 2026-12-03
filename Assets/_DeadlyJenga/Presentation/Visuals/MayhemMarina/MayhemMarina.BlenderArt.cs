using System.IO;
using System.IO.Compression;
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
            BuildFinishBatches("Terminal cabinet finishes", "TerminalFinishes", "TerminalCabinets");
            BuildFinishBatches("Resort stonework and signage", "ResortFinishes", "ResortSurfaces");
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

        void BuildFinishBatches(string rootName, string layoutName, string meshName)
        {
            var layout = Resources.Load<TextAsset>("MayhemMarina/" + layoutName);
            var data = Resources.Load<TextAsset>("MayhemMarina/" + meshName);
            if (!layout || !data) return;

            var root = new GameObject(rootName).transform;
            root.SetParent(visual, false);
            using var stream = new GZipStream(new MemoryStream(data.bytes), CompressionMode.Decompress);
            using var reader = new BinaryReader(stream);
            foreach (var finish in JsonUtility.FromJson<StudioLayout>(layout.text).materials)
            {
                var part = ReadStudioBatch(reader, finish.name);
                var material = StudioMaterial(finish, null);
                extraMeshes.Add(part);
                extraMaterials.Add(material);
                var trim = new GameObject(finish.name, typeof(MeshFilter), typeof(MeshRenderer));
                trim.transform.SetParent(root, false);
                trim.GetComponent<MeshFilter>().sharedMesh = part;
                trim.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
        }

        // Land the shop-side hem on the first barrel-roof panels. Only this half of
        // the cloth contracts in depth, so both end ribs finish inside the gable trim.
        internal static Vector3 FitCanopyToShop(Vector3 p)
        {
            float t = Mathf.SmoothStep(0,1,Mathf.Clamp01(p.x/8.55f));
            float endZ = Mathf.Lerp(-2.23f,10.43f,Mathf.InverseLerp(-3.2f,12.9f,p.z));
            const float halfWidth = 6.45f, rise = 1.7f;
            const float radius = (halfWidth*halfWidth + rise*rise)/(2*rise);
            float offset = endZ-ShopDoorZ;
            float roofY = CinemaFloor + ShopWall + .1f + rise - radius +
                Mathf.Sqrt(radius*radius-offset*offset) + .08f;
            float depth = Mathf.Clamp((p.z-4.85f)/8.05f,-1,1);
            return p + new Vector3(-.58f,roofY-(5.95f-.12f*depth*depth),endZ-p.z)*t;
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
            for (int i=0;i<vertexCount;i++)
            {
                var p=positions[i];
                if (p.x<=0) continue;
                var n=normals[i];
                var dx=(FitCanopyToShop(p+Vector3.right*.01f)-FitCanopyToShop(p-Vector3.right*.01f))*50;
                var dz=(FitCanopyToShop(p+Vector3.forward*.01f)-FitCanopyToShop(p-Vector3.forward*.01f))*50;
                normals[i]=(Vector3.Cross(Vector3.up,dz)*n.x + Vector3.Cross(dz,dx)*n.y + Vector3.Cross(dx,Vector3.up)*n.z).normalized;
                positions[i]=FitCanopyToShop(p);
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
