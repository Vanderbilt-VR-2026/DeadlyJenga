using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // The desert beyond the town, in layers outward from the 185 m sand disc:
    // dune ridges (about 160-310 m), the canyon outcrops and pyramids (JunctionSkyline, about 240-370 m),
    // curved painted horizon strips (400-560 m, like the island maps' painted coasts),
    // and open sand out to 1150 m that fades into the painted sunset at the horizon.
    // Two draw calls: one for the sand floor and dunes, one for all strips.
    internal sealed class JunctionHorizon : MonoBehaviour
    {
        // The island maps paint their farthest coast at 446-552 m. The desert reaches at least as far.
        public const float HorizonRadius = 560, FloorRadius = 1150, StripInnerRadius = 400;
        const float FloorHeight = -.95f, ViewDistance = 1300;

        readonly List<Mesh> meshes = new();
        readonly List<Material> materials = new();
        Camera viewCamera;
        float previousViewDistance;

        internal static void Place(Transform parent)
        {
            var shader = Resources.Load<Shader>("SphinxJunctionHorizon");
            if (!shader) return;
            var desert = new GameObject("Far desert and horizon strips");
            desert.transform.SetParent(parent, false);
            desert.AddComponent<JunctionHorizon>().Build(shader);
        }

        void Build(Shader shader)
        {
            var sand = new Material(shader) { name = "Sphinx Junction far sand" };
            sand.SetFloat("_Strip", 0);
            materials.Add(sand);
            var ground = new Builder();
            Floor(ground);
            Dunes(ground);
            Draw("Open desert to the horizon", ground.Build("Sphinx Junction far desert floor and dunes"), sand);

            var atlas = Resources.Load<Texture2D>("SphinxJunctionHorizonStrips");
            if (!atlas) return;
            var painted = new Material(shader) { name = "Sphinx Junction painted horizon strips" };
            painted.SetFloat("_Strip", 1);
            painted.SetTexture("_StripTex", atlas);
            materials.Add(painted);
            var strips = new Builder();
            // Atlas rows from the bottom of the texture: 0 far ridge, 1 pyramids, 2 mesas, 3 near dunes.
            Arc(strips, 3, 0, 360, StripInnerRadius, 26, 9);
            Arc(strips, 2, 95, 185, 450, 60, 1.5f);
            Arc(strips, 2, 255, 345, 455, 60, 1.5f);
            Arc(strips, 1, 12, 78, 500, 55, 1.25f);
            Arc(strips, 1, 192, 244, 505, 55, 1);
            Arc(strips, 0, 0, 360, HorizonRadius, 70, 5);
            Draw("Painted desert horizon strips", strips.Build("Sphinx Junction curved horizon strips"), painted);
        }

        // A flat ring of open sand from under the Blender disc out past the horizon strips.
        static void Floor(Builder mesh)
        {
            float[] radii = { 140, 200, 280, 400, 560, 800, FloorRadius };
            const int sectors = 96;
            int start = mesh.Count;
            for (int i = 0; i <= sectors; i++)
            {
                float a = 2 * Mathf.PI * (i % sectors) / sectors;
                foreach (float r in radii)
                    mesh.Point(new Vector3(r * Mathf.Cos(a), FloorHeight, r * Mathf.Sin(a)), Vector2.zero);
            }
            mesh.Grid(start, sectors, radii.Length);
        }

        // Windward and leeward dune ridges, pushed out beyond the sand disc.
        static void Dunes(Builder mesh)
        {
            const int sectors = 180, rows = 7;
            int start = mesh.Count;
            for (int i = 0; i <= sectors; i++)
            {
                float a = 2 * Mathf.PI * (i % sectors) / sectors;
                float near = 200 + 14 * Mathf.Sin(3*a + .8f) + 8 * Mathf.Cos(7*a);
                float far = 290 + 12 * Mathf.Sin(4*a - .6f);
                float crest = 4.1f + 2.9f * Mathf.Sin(5*a) + 1.5f * Mathf.Cos(9*a);
                float ridge = 6.5f + 3.2f * Mathf.Cos(6*a) + 2 * Mathf.Sin(11*a);
                for (int row = 0; row < rows; row++)
                {
                    float r = row switch { 0 => near-22, 1 => near-6, 2 => near, 3 => near+12,
                        4 => far-22, 5 => far, _ => far+18 };
                    float h = row switch { 1 => crest*.74f, 2 => crest, 4 => ridge*.31f, 5 => ridge, _ => FloorHeight };
                    mesh.Point(new Vector3(r*Mathf.Cos(a), h, r*Mathf.Sin(a)), Vector2.zero);
                }
            }
            mesh.Grid(start, sectors, rows);
        }

        // One curved strip: an arc of upright quads facing the map centre, cut from one atlas row.
        static void Arc(Builder mesh, int row, float fromDegrees, float toDegrees, float radius, float height, float tiles)
        {
            const float rowPixels = 256, atlasPixels = 1024;
            float bottomV = (row * rowPixels + 16) / atlasPixels;   // the art's solid base, 16 px above the row edge
            float topV = (row * rowPixels + 248) / atlasPixels;
            int spans = Mathf.Max(8, Mathf.CeilToInt((toDegrees - fromDegrees) / 3));
            int start = mesh.Count;
            for (int i = 0; i <= spans; i++)
            {
                float t = (float)i / spans;
                float a = Mathf.Lerp(fromDegrees, toDegrees, t) * Mathf.Deg2Rad;
                var foot = new Vector3(Mathf.Cos(a) * radius, -3, Mathf.Sin(a) * radius);
                mesh.Point(foot, new Vector2(t * tiles, bottomV));
                mesh.Point(foot + Vector3.up * height, new Vector2(t * tiles, topV));
            }
            for (int i = 0; i < spans; i++)
            {
                int k = start + i * 2;
                mesh.Triangle(k, k + 1, k + 2);
                mesh.Triangle(k + 1, k + 3, k + 2);
            }
        }

        void Draw(string name, Mesh mesh, Material material)
        {
            meshes.Add(mesh);
            var part = new GameObject(name);
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        // The horizon is 1150 m away: keep the live camera's far plane past it while this map is shown.
        void LateUpdate()
        {
            var active = Services.Session?.ActiveCamera;
            if (active == viewCamera) return;
            RestoreCamera();
            if (!active || active.farClipPlane >= ViewDistance) return;
            viewCamera = active;
            previousViewDistance = active.farClipPlane;
            active.farClipPlane = ViewDistance;
        }

        void RestoreCamera()
        {
            if (viewCamera && Mathf.Approximately(viewCamera.farClipPlane, ViewDistance))
                viewCamera.farClipPlane = previousViewDistance;
            viewCamera = null;
        }

        void OnDisable() => RestoreCamera();

        void OnDestroy()
        {
            foreach (var mesh in meshes) if (mesh) Destroy(mesh);
            foreach (var material in materials) if (material) Destroy(material);
        }

        sealed class Builder
        {
            readonly List<Vector3> points = new();
            readonly List<Vector2> uvs = new();
            readonly List<int> triangles = new();
            public int Count => points.Count;
            public void Point(Vector3 p, Vector2 uv) { points.Add(p); uvs.Add(uv); }
            public void Triangle(int a, int b, int c) { triangles.Add(a); triangles.Add(b); triangles.Add(c); }

            // Rings of points laid out sector by sector; faces point up.
            public void Grid(int start, int sectors, int rows)
            {
                for (int i = 0; i < sectors; i++)
                    for (int row = 0; row < rows - 1; row++)
                    {
                        int v = start + i * rows + row;
                        Triangle(v, v + rows, v + 1);
                        Triangle(v + 1, v + rows, v + rows + 1);
                    }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(points); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.bounds = new Bounds(Vector3.zero, new Vector3(FloorRadius * 2, 200, FloorRadius * 2));
                return mesh;
            }
        }
    }
}
