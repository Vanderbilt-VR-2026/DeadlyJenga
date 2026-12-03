using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyArt
{
    // A single visual mesh on the bar. Profiles are measured in metres from the counter top.
    internal sealed class JunctionBarware : MonoBehaviour
    {
        Mesh mesh;

        internal static void Place(Transform map, Transform saloon)
        {
            if (!saloon || saloon.Find("Bar service")) return;
            var service = new GameObject("Bar service");
            service.transform.SetParent(map, false);
            service.transform.localPosition = new Vector3(-22.34f, 3.85f, -.33f);
            service.transform.localRotation = Quaternion.Euler(0, 20.05f, 0);
            service.transform.SetParent(saloon, true);
            var bar = service.AddComponent<JunctionBarware>();
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            Color32 brass = new(207, 151, 69, 255), cream = new(214, 189, 139, 255);
            void Turn(float x, float z, float scale, Color32 body, params (float radius, float height, Color32 tint)[] rings)
            {
                const int sides = 14;
                int first = vertices.Count;
                for (int r = 0; r < rings.Length; r++)
                {
                    var ring = rings[r];
                    for (int i = 0; i < sides; i++)
                    {
                        float a = i * 2 * Mathf.PI / sides;
                        vertices.Add(new Vector3(x + scale*ring.radius*Mathf.Cos(a), scale*ring.height, z + scale*ring.radius*Mathf.Sin(a)));
                        colors.Add(ring.tint.a == 0 ? body : ring.tint);
                        if (r == 0) continue;
                        int lower = first + (r-1)*sides + i, next = first + (r-1)*sides + (i+1)%sides;
                        triangles.Add(lower); triangles.Add(lower+sides); triangles.Add(next);
                        triangles.Add(next); triangles.Add(lower+sides); triangles.Add(next+sides);
                    }
                }
            }
            void Bottle(float x, float z, float size, Color32 glaze)
            {
                Turn(x,z,size,glaze,(.09f,0,default),(.105f,.025f,default),(.104f,.21f,default),
                    (.10f,.23f,cream),(.097f,.27f,cream),(.09f,.29f,default),(.046f,.34f,default),
                    (.043f,.44f,default),(.052f,.45f,brass),(.045f,.48f,brass),(0,.48f,brass));
            }
            void Cup(float x, float z)
            {
                Turn(x,z,1,cream,(.058f,0,default),(.071f,.025f,default),(.075f,.135f,default),
                    (.077f,.15f,brass),(.064f,.15f,brass),(.061f,.12f,default),(0,.055f,default));
            }
            Bottle(-1.92f,.055f,1.05f,new Color32(46,107,87,255));
            Bottle(-1.64f,.13f,.83f,new Color32(149,81,44,255));
            Cup(-1.48f,-.08f);
            Cup(.87f,-.08f);
            Bottle(1.24f,.08f,.93f,new Color32(49,93,111,255));
            bar.mesh = new Mesh { name = "Glazed bottles and brass-rimmed cups" };
            bar.mesh.SetVertices(vertices);
            bar.mesh.SetColors(colors);
            bar.mesh.SetTriangles(triangles,0);
            bar.mesh.RecalculateNormals();
            service.AddComponent<MeshFilter>().sharedMesh = bar.mesh;
            service.AddComponent<MeshRenderer>().sharedMaterial = saloon.GetComponent<MeshRenderer>().sharedMaterial;
        }

        void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
