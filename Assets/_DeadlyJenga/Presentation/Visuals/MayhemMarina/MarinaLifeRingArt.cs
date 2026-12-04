using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt.Marina
{
    // The look of the dock's life ring: a glossy candy-orange and white ring with a cream grab line
    // looped round it. GameSession (MarinaDockActivities) owns the body, collider and floating;
    // this only adds a "Visual" child sized to that body (ring radius .45 m, .18 m tall).
    public sealed class MarinaLifeRingArt : MonoBehaviour
    {
        const float Radius = .36f, Tube = .09f, Rope = .012f;
        Mesh mesh;
        readonly List<Material> materials = new();

        public static void Attach(Transform body)
        {
            if (!body || body.Find("Visual")) return;
            var visual = new GameObject("Visual", typeof(MeshFilter), typeof(MeshRenderer));
            visual.transform.SetParent(body, false);
            visual.AddComponent<MarinaLifeRingArt>().Build();
        }

        void Build()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var parts = new[] { new List<int>(), new List<int>(), new List<int>() }; // orange, white, rope

            // Eight bands round the ring, orange and white in turn.
            for (int band = 0; band < 8; band++)
            {
                var path = new List<Vector3>();
                for (int i = 0; i <= 6; i++)
                    path.Add(OnRing((band + i / 6f) * 45f, Radius, 0));
                TubeAlong(path, Tube, 14, false, Vector3.up, vertices, normals, parts[band % 2]);
            }

            // The grab line is tied round the white bands and droops onto the deck between them.
            var rope = new List<Vector3>();
            for (int tie = 0; tie < 4; tie++)
                for (int i = 0; i < 16; i++)
                {
                    float u = i / 16f, sag = Mathf.Sin(u * Mathf.PI);
                    rope.Add(OnRing(67.5f + (tie + u) * 90f, Radius + Tube + Rope + .05f * sag, -(Tube - Rope) * sag));
                }
            TubeAlong(rope, Rope, 6, true, Vector3.up, vertices, normals, parts[2]);
            for (int tie = 0; tie < 4; tie++)
                foreach (float offset in new[] { -1.6f, 1.6f })
                {
                    float angle = 67.5f + tie * 90f + offset;
                    var center = OnRing(angle, Radius, 0);
                    var outward = OnRing(angle, 1, 0);
                    var wrap = new List<Vector3>();
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.PI * 2 / 12;
                        wrap.Add(center + (outward * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)) * (Tube + Rope * .6f));
                    }
                    TubeAlong(wrap, Rope, 6, true, Vector3.Cross(Vector3.up, outward), vertices, normals, parts[2]);
                }

            mesh = new Mesh { name = "Marina life ring" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.subMeshCount = parts.Length;
            for (int i = 0; i < parts.Length; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;

            var renderer = GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[]
            {
                Candy("Life ring candy orange", new Color(1f, .36f, .04f), .92f),
                Candy("Life ring candy white", new Color(.98f, .97f, .94f), .92f),
                Candy("Life ring rope", new Color(.94f, .84f, .60f), .32f)
            };
            renderer.shadowCastingMode = ShadowCastingMode.On;
        }

        static Vector3 OnRing(float degrees, float radius, float height)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a) * radius, height, Mathf.Sin(a) * radius);
        }

        // A round tube along a path. "across" is any direction that never lines up with the path.
        static void TubeAlong(List<Vector3> path, float radius, int sides, bool closed, Vector3 across,
            List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
        {
            int count = path.Count, start = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                var next = closed ? path[(i + 1) % count] : path[Mathf.Min(i + 1, count - 1)];
                var previous = closed ? path[(i - 1 + count) % count] : path[Mathf.Max(i - 1, 0)];
                var tangent = (next - previous).normalized;
                var u = Vector3.Cross(tangent, across).normalized;
                var v = Vector3.Cross(u, tangent).normalized;
                for (int j = 0; j < sides; j++)
                {
                    float a = j * Mathf.PI * 2 / sides;
                    var normal = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                    vertices.Add(path[i] + normal * radius);
                    normals.Add(normal);
                }
            }
            int rings = closed ? count : count - 1;
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * sides + j, b = start + i * sides + (j + 1) % sides;
                    int c = start + (i + 1) % count * sides + j, d = start + (i + 1) % count * sides + (j + 1) % sides;
                    Face(a, b, c); Face(b, d, c);
                }

            // Wind each triangle so it faces outward.
            void Face(int a, int b, int c)
            {
                var facing = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (Vector3.Dot(facing, normals[a]) >= 0) triangles.AddRange(new[] { a, b, c });
                else triangles.AddRange(new[] { a, c, b });
            }
        }

        Material Candy(string label, Color color, float smoothness)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = label, enableInstancing = true };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0);
            materials.Add(material);
            return material;
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            foreach (var material in materials) if (material) Destroy(material);
        }
    }
}
