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
            BuildFinishBatches("Terminal cabinet finishes", "TerminalFinishes", "TerminalCabinets", CinemaTrim);
            BuildFinishBatches("Resort stonework and signage", "ResortFinishes", "ResortSurfaces", ClearBoardingStep);
            // Carving paint is built on each live tiki surface. The old baked world-space
            // joinery predates the current grounding and facing of the figures.
            BuildGableGlow();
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

        internal static Mesh LoadShoreRelief(MarinaFinish finish)
        {
            var data = Resources.Load<TextAsset>("MayhemMarina/ShoreRelief" + finish);
            if (!data) return null;
            using var zip = new GZipStream(new MemoryStream(data.bytes), CompressionMode.Decompress);
            using var reader = new BinaryReader(zip);
            return ReadStudioBatch(reader, "Sculpted shore " + finish,
                finish == MarinaFinish.Rock ? (System.Action<byte[]>)(bytes => LowerBakedArrival(bytes, true)) : null);
        }

        void BuildGableGlow()
        {
            var texture = Resources.Load<Texture2D>("MayhemMarina/Studio/GableTubeGlow");
            var shader = Resources.Load<Shader>("MayhemMarina/MarinaTubeGlow");
            if (!texture || !shader) return;
            var points = new Vector3[8];
            var uv = new Vector2[8];
            void Panel(int first, float left, float right)
            {
                for (int j = 0; j < 4; j++)
                {
                    float z = (j == 0 || j == 3) ? left : right;
                    float v = j < 2 ? 0 : 1;
                    points[first+j] = new Vector3(7.526f,6.215f + .77f*v,z);
                    uv[first+j] = new Vector2((8.42f-z)/8.84f,v);
                }
            }
            Panel(0,8.42f,5.58f);
            Panel(4,2.69f,-.42f);
            var mesh = new Mesh { name="Gable neon spill", vertices=points, uv=uv,
                triangles=new[]{0,1,2,0,2,3,4,5,6,4,6,7} };
            var glow = new Material(shader) { name="Cyan glass glow", mainTexture=texture };
            glow.SetFloat("_Intensity", 1.8f);
            var part = new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
            part.transform.SetParent(visual,false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = glow;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            extraMaterials.Add(glow);
            extraMeshes.Add(mesh);
        }

        // The baked coil of mooring line sat where the dock's boarding step lands (x -23.05..-22.15,
        // z -26.4..-25.8); it now lies 15 cm further onto the deck. Only the coil is inside this box.
        internal static Vector3 ClearBoardingStep(Vector3 p) =>
            p.x > -23.1f && p.x < -22.55f && p.z > -25.88f && p.z < -25.34f && p.y > DockTop + .029f
                ? p + Vector3.forward * .15f : p;

        // The terminal batch also holds the cinema's posts and top-rail trim; they shrink with the cinema (Q60).
        internal static Vector3 CinemaTrim(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            // Cinema posts reach |x| 3.73 (their end caps 3.747); cabinet parts start at 3.732 and never
            // come below y 2.4 or above y 5 there.
            return x < 3.729f || x < 3.748f && (p.y < 2.4f || p.y > 5f) ? FitCinema(p) : p;
        }

        static void MoveVertices(byte[] bytes, int count, System.Func<Vector3, Vector3> move)
        {
            for (int i = 0; i < count; i++)
            {
                int at = i * 32;
                var p = move(new Vector3(System.BitConverter.ToSingle(bytes, at), System.BitConverter.ToSingle(bytes, at + 4), System.BitConverter.ToSingle(bytes, at + 8)));
                System.BitConverter.TryWriteBytes(new System.Span<byte>(bytes, at, 4), p.x);
                System.BitConverter.TryWriteBytes(new System.Span<byte>(bytes, at + 4, 4), p.y);
                System.BitConverter.TryWriteBytes(new System.Span<byte>(bytes, at + 8, 4), p.z);
            }
        }

        void BuildFinishBatches(string rootName, string layoutName, string meshName, System.Func<Vector3, Vector3> move = null)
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
                var part = ReadStudioBatch(reader, finish.name, bytes => LowerBakedArrival(bytes, false), move: move);
                // Q65: the CANDY / CLOTHES neon tubes burn brighter (same cyan) so they pop without bloom.
                if (finish.name == "Bent cyan neon glass") finish.strength = NeonSignStrength;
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
