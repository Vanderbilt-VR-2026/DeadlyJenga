using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class FossilBasinMap
    {
        const string WestSkullBridge = "Link bridge T rex switchback to brontosaurus skull";
        const string WestTideCauseway = "Link causeway tide landing to brontosaurus";
        [Serializable] sealed class ExpansionBox { public Vector3 p, size, forward, up; }
        [Serializable] sealed class ExpansionMember { public string name, kind; public float mass; public Vector3 p; public ExpansionBox[] boxes; }
        [Serializable] sealed class ExpansionJoint { public string a, b; public Vector3 at; public float breakForce; }
        [Serializable] sealed class ExpansionLayout { public ExpansionMember[] members; public ExpansionJoint[] joints; }

        void IncludeExpansionBox(Vector3 center,Quaternion rotation,Vector3 size)
        {
            var half=size*.5f;
            for(int corner=0;corner<8;corner++)
            {
                var offset=new Vector3((corner&1)==0?-half.x:half.x,
                    (corner&2)==0?-half.y:half.y,(corner&4)==0?-half.z:half.z);
                playableLocal.Encapsulate(center+rotation*offset);
            }
        }

        void BuildExpansion()
        {
            var layoutAsset = Resources.Load<TextAsset>("FossilBasinExpansion");
            var meshAsset = Resources.Load<TextAsset>("FossilBasinExpansionMeshes");
            if (!layoutAsset || !meshAsset) return;

            var layout = JsonUtility.FromJson<ExpansionLayout>(layoutAsset.text);
            if (layout?.members == null) return;

            using var compressed = new MemoryStream(meshAsset.bytes);
            using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
            using var reader = new BinaryReader(gzip);
            int meshCount = reader.ReadInt32();
            if (meshCount != layout.members.Length)
                Debug.LogWarning($"FossilBasinExpansion mesh count {meshCount} != layout members {layout.members.Length}");

            var anchor = new GameObject("Expansion Bearing Anchor");
            anchor.transform.SetParent(structure, false);
            var anchorBody = anchor.AddComponent<Rigidbody>();
            anchorBody.isKinematic = true;

            var byName = new Dictionary<string, FossilMember>(layout.members.Length, StringComparer.Ordinal);
            for (int i = 0; i < layout.members.Length; i++)
            {
                var spec = layout.members[i];
                var member = Piece(spec.name, spec.p, Mathf.Max(3f, spec.mass), c =>
                {
                    if (spec.boxes == null) return;
                    foreach (var box in spec.boxes)
                    {
                        var rot = box.forward.sqrMagnitude > 1e-6f && box.up.sqrMagnitude > 1e-6f
                            ? Quaternion.LookRotation(box.forward, box.up)
                            : Quaternion.identity;
                        c.Proxy(box.p, rot, box.size);
                        IncludeExpansionBox(box.p,rot,box.size);
                        if (spec.kind == "deck" && box.size.z > .3f) AddExpansionLanterns(c, box, rot);
                    }
                });
                if (i < meshCount) ReadExpansionMesh(member, reader);
                byName[spec.name] = member;
            }

            if (layout.joints == null) return;
            foreach (var j in layout.joints)
            {
                if (!byName.TryGetValue(j.a, out var a)) continue;
                Rigidbody b = null;
                float force = j.breakForce;
                if (j.b == "bearing" || j.b == "map")
                {
                    // The two west connector ends sit against moving Faceoff landings.
                    // Their original world pins held the spans up after those landings fell.
                    if (j.a == WestSkullBridge || j.a == WestTideCauseway)
                    {
                        string bay = j.a == WestSkullBridge ? "R5 " : "B1 ";
                        b = bodies.Find(body => body.name.StartsWith(bay, StringComparison.Ordinal) &&
                            body.name.EndsWith(" deck 0", StringComparison.Ordinal));
                        force = j.a == WestSkullBridge ? 2600f : j.breakForce;
                        if (!b) Debug.LogError($"Fossil Basin connector {j.a} is missing its {bay.Trim()} landing");
                    }
                    else
                    {
                        b = anchorBody;
                        // These exposed piers are sacrificial above the submerged bearing.
                        if (j.a.StartsWith(WestTideCauseway + " pier ", StringComparison.Ordinal))
                            force = 1350f;
                        else if (j.a.StartsWith("Front ", StringComparison.Ordinal) &&
                            j.a.Contains(" foot platform pier "))
                            force = 3400f;
                        else if (j.a.StartsWith("Link ", StringComparison.Ordinal))
                            force = Mathf.Max(force, 18000f);
                    }
                }
                else if (byName.TryGetValue(j.b, out var mb)) b = mb.Body;
                if (b) Socket(a.Body, b, j.at, force);
            }
        }

        // Deck lanterns from the Blender expansion: one at each end of the deck's near edge. Decorative, no collider.
        static void AddExpansionLanterns(FossilCarving c, ExpansionBox box, Quaternion rot)
        {
            var top = box.p + rot * Vector3.forward * (box.size.z * .5f);
            for (int side = -1; side <= 1; side += 2)
            {
                var lamp = top + rot * new Vector3(side * (box.size.x * .5f - .45f), -(box.size.y * .5f - .45f), 0);
                c.Box(lamp + Vector3.up * .09f, new Vector3(.28f, .18f, .28f), Timber, Flat, false);
                c.Box(lamp + Vector3.up * .33f, new Vector3(.2f, .3f, .2f), new Color32(255, 216, 122, 255), Flat, false);
                c.Box(lamp + Vector3.up * .51f, new Vector3(.25f, .06f, .25f), Brass, Flat, false);
            }
        }

        void ReadExpansionMesh(FossilMember member, BinaryReader reader)
        {
            int vc = reader.ReadInt32(), ic = reader.ReadInt32();
            var verts = new Vector3[vc];
            var norms = new Vector3[vc];
            var cols = new Color32[vc];
            var tris = new int[ic];
            for (int v = 0; v < vc; v++)
            {
                verts[v] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                norms[v] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                cols[v] = new Color32(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
            }
            for (int t = 0; t < ic; t++) tris[t] = reader.ReadInt32();

            var mesh = new Mesh { name = member.name + " expansion mesh" };
            if (vc > 65535) mesh.indexFormat = IndexFormat.UInt32;
            // Keep the lanterns carved for this member alongside the imported Blender mesh.
            var carved = member.mesh;
            if (carved && carved.vertexCount > 0)
            {
                int start = verts.Length;
                var allVerts = new List<Vector3>(verts); allVerts.AddRange(carved.vertices);
                var allNorms = new List<Vector3>(norms); allNorms.AddRange(carved.normals);
                var allCols = new List<Color32>(cols); allCols.AddRange(carved.colors32);
                var allTris = new List<int>(tris);
                foreach (int t in carved.triangles) allTris.Add(start + t);
                verts = allVerts.ToArray(); norms = allNorms.ToArray(); cols = allCols.ToArray(); tris = allTris.ToArray();
                if (verts.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
            }
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.colors32 = cols;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            member.mesh = mesh;
            member.art.GetComponent<MeshFilter>().sharedMesh = mesh;
            member.art.GetComponent<MeshRenderer>().sharedMaterial = stone;
        }
    }
}
