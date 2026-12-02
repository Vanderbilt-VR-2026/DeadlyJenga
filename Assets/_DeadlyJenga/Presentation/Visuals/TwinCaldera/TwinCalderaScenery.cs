using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    public sealed class TwinCalderaScenery : MonoBehaviour
    {
        public Material lava, sky, skyline;
        Mesh surface, mountains, plumes, ridges;

        void Start() => Shader.SetGlobalFloat("_CalderaLavaLevel", transform.position.y);

        void Awake()
        {
            if (Application.isPlaying && !GetComponent<DeadlyJenga.CandyAudio.CalderaSoundscape>())
                gameObject.AddComponent<DeadlyJenga.CandyAudio.CalderaSoundscape>();
            // Same static grid as the candy ocean: dense near the map for the swells, a cheap ring to the horizon.
            const float size = 3200;
            surface = CandyOceanSurface.Create(Application.isMobilePlatform ? 64 : 96, size, 110);
            surface.name = "Lava surface";
            Show("Lava ocean", surface, lava).transform.localScale = new Vector3(size,1,size);
            BuildDistantRidges();

            // The twelve eroded volcanoes and their ash plumes, exported from Blender.
            var data = Resources.Load<TextAsset>("TwinCaldera/CalderaVolcanoes");
            if (!data) return;
            int stride = Application.isMobilePlatform ? 2 : 1;
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var volcanoCoordinates = new List<Vector2>();
            var triangles = new List<int>();
            var plumeVertices = new List<Vector3>();
            var plumeUv = new List<Vector2>();
            var plumeShape = new List<Vector3>();
            var plumeTriangles = new List<int>();
            foreach (var raw in data.text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                var f = line.Split('|');
                if (f[0] == "V") AddVolcano(f, stride, vertices, colors, volcanoCoordinates, triangles);
                else if (f[0] == "P") AddPlume(f, plumeVertices, plumeUv, plumeShape, plumeTriangles);
            }
            mountains = new Mesh { name = "Caldera distant volcanoes", indexFormat = IndexFormat.UInt32 };
            mountains.SetVertices(vertices);
            mountains.SetColors(colors);
            mountains.SetUVs(0,volcanoCoordinates);
            mountains.SetTriangles(triangles,0);
            mountains.RecalculateNormals();
            Show("Volcanic skyline", mountains, skyline);
            var plumeMaterial = Resources.Load<Material>("TwinCaldera/AshPlume");
            if (!plumeMaterial || plumeVertices.Count == 0) return;
            plumes = new Mesh { name = "Caldera ash plumes" };
            plumes.SetVertices(plumeVertices);
            plumes.SetUVs(0,plumeUv);
            plumes.SetUVs(1,plumeShape);
            plumes.SetTriangles(plumeTriangles,0);
            // The strips turn to face the camera in the shader, so widen the culling box.
            var bounds = plumes.bounds; bounds.Expand(300); plumes.bounds = bounds;
            Show("Ash plumes", plumes, plumeMaterial);
        }

        static float Read(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        void BuildDistantRidges()
        {
            var material = Resources.Load<Material>("TwinCaldera/DistantRidges");
            if (!material) return;
            var vertices = new List<Vector3>();
            var uv = new List<Vector3>();
            var indices = new List<int>();
            // Curved pieces of panorama sit at distinct distances. Open gaps show the
            // farther skybox range, and translations produce small amounts of parallax.
            AddRidgeSector(-170,-140,1320,vertices,uv,indices);
            AddRidgeSector(-126,-86,1040,vertices,uv,indices);
            AddRidgeSector(-72,-38,1220,vertices,uv,indices);
            AddRidgeSector(-31,-7,1080,vertices,uv,indices);
            AddRidgeSector(11,36,1190,vertices,uv,indices);
            AddRidgeSector(54,93,1030,vertices,uv,indices);
            AddRidgeSector(110,152,1270,vertices,uv,indices);
            ridges = new Mesh {name="Partial volcanic panoramas"};
            ridges.SetVertices(vertices);
            ridges.SetUVs(0,uv);
            ridges.SetTriangles(indices,0);
            ridges.RecalculateBounds();
            // The shader remaps these distant coordinates inside the player far plane.
            var bounds = ridges.bounds;
            bounds.Expand(1700);
            ridges.bounds = bounds;
            Show("Distant volcanic panorama sectors",ridges,material);
        }

        static void AddRidgeSector(float from, float to, float radius, List<Vector3> vertices,
            List<Vector3> uv, List<int> triangles)
        {
            int first = vertices.Count;
            int segments = Mathf.CeilToInt((to-from)/3);
            for (int i=0; i<=segments; i++)
            {
                float t=(float)i/segments;
                float bearing=Mathf.Lerp(from,to,t)*Mathf.Deg2Rad;
                var center=new Vector3(Mathf.Sin(bearing)*radius,0,Mathf.Cos(bearing)*radius);
                for (int row=0; row<=1; row++)
                {
                    var height=Mathf.Lerp(-.032f,.179f,row)*radius;
                    vertices.Add(center+Vector3.up*height);
                    uv.Add(new Vector3(bearing/(2*Mathf.PI)+.5f,.001f+.498f*row,t));
                }
                if (i==0) continue;
                int k=first+i*2;
                triangles.Add(k-2); triangles.Add(k); triangles.Add(k-1);
                triangles.Add(k-1); triangles.Add(k); triangles.Add(k+1);
            }
        }

        // One volcano: a closed grid of rings (summit to foot) by spokes (around).
        static void AddVolcano(string[] f, int stride, List<Vector3> vertices, List<Color> colors,
            List<Vector2> local, List<int> triangles)
        {
            int rings = int.Parse(f[2]), spokes = int.Parse(f[3]);
            var points = f[4].Split(';');
            var center = Vector2.zero;
            for (int j=0; j<spokes; j+=stride)
            {
                var peak = points[j].Split(',');
                center += new Vector2(Read(peak[0]),Read(peak[2]));
            }
            center /= spokes/stride;
            var keptRings = new List<int>();
            for (int i = 0; i < rings; i += stride) keptRings.Add(i);
            if (keptRings[keptRings.Count-1] != rings-1) keptRings.Add(rings-1);
            int around = spokes / stride, start = vertices.Count;
            foreach (int i in keptRings)
                for (int j = 0; j < around; j++)
                {
                    var c = points[i*spokes + j*stride].Split(',');
                    var point = new Vector3(Read(c[0]), Read(c[1]), Read(c[2]));
                    // Break the radial profile into buttresses and collapsed shoulders.
                    // Keep the crater centered beneath its existing ash emitter.
                    Vector2 offset = new Vector2(point.x, point.z) - center;
                    Vector2 direction = offset.normalized;
                    float slope = i / (float)(rings - 1);
                    float shoulder = Mathf.Sin(slope * Mathf.PI);
                    float spur = Mathf.PerlinNoise(direction.x * 2.7f + center.x, direction.y * 2.7f + center.y);
                    float bed = Mathf.PerlinNoise(point.x * .039f, point.z * .039f);
                    float widening = shoulder * ((spur - .43f) * 1.45f + .21f * direction.x);
                    point.x += offset.x * widening;
                    point.z += offset.y * widening;
                    point.y *= 1 + shoulder * ((bed - .5f) * .32f + (spur - .5f) * .49f);
                    vertices.Add(point);
                    colors.Add(new Color(Read(c[3]), Read(c[4]), 0, 1));
                    local.Add(new Vector2(point.x,point.z)-center);
                }
            for (int i = 0; i < keptRings.Count-1; i++)
                for (int j = 0; j < around; j++)
                {
                    int a = start + i*around + j, b = start + i*around + (j+1) % around;
                    int c = b + around, d = a + around;
                    triangles.Add(a); triangles.Add(b); triangles.Add(c);
                    triangles.Add(a); triangles.Add(c); triangles.Add(d);
                }
        }

        // One ash column: a bent vertical strip that drifts downwind as it rises.
        static void AddPlume(string[] f, List<Vector3> vertices, List<Vector2> uv, List<Vector3> shape, List<int> triangles)
        {
            var b = f[2].Split(',');
            var crater = new Vector3(Read(b[0]), Read(b[1]), Read(b[2]));
            float height = Read(f[3]), r0 = Read(f[4]), r1 = Read(f[5]), glow = Read(f[8]);
            var wind = new Vector3(Read(f[6]), 0, Read(f[7]));
            float seed = crater.x * .013f + crater.z * .007f;
            const int Segments = 12;
            int start = vertices.Count;
            for (int s = 0; s <= Segments; s++)
            {
                float t = (float)s / Segments;
                var axis = crater + Vector3.up * (height * t) + wind * (t * t);
                float width = Mathf.Lerp(r0 + r1 * .47f, r1 * 1.58f, Mathf.SmoothStep(0, 1, t));
                for (int side = -1; side <= 1; side += 2)
                {
                    vertices.Add(axis); uv.Add(new Vector2(side, t)); shape.Add(new Vector3(width, glow, seed));
                }
                if (s == 0) continue;
                int k = start + s*2;
                triangles.Add(k-2); triangles.Add(k); triangles.Add(k+1);
                triangles.Add(k-2); triangles.Add(k+1); triangles.Add(k-1);
            }
        }

        GameObject Show(string label, Mesh mesh, Material material)
        {
            var part = new GameObject(label);
            part.transform.SetParent(transform,false);
            part.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return part;
        }

        void OnDestroy()
        {
            if (surface) Destroy(surface);
            if (mountains) Destroy(mountains);
            if (plumes) Destroy(plumes);
            if (ridges) Destroy(ridges);
        }
    }

    internal sealed class TwinCalderaLighting
    {
        readonly Light key, priorSun;
        readonly Color sky, equator, ground, lightColor;
        readonly AmbientMode ambientMode;
        readonly float ambientIntensity, lightIntensity, shadowStrength;
        readonly Quaternion lightRotation;
        readonly LightShadows lightShadows;

        internal TwinCalderaLighting(Light key)
        {
            this.key=key;
            priorSun=RenderSettings.sun;
            ambientMode=RenderSettings.ambientMode;
            sky=RenderSettings.ambientSkyColor;
            equator=RenderSettings.ambientEquatorColor;
            ground=RenderSettings.ambientGroundColor;
            ambientIntensity=RenderSettings.ambientIntensity;
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.27f,.30f,.49f);
            RenderSettings.ambientEquatorColor=new Color(.16f,.10f,.19f);
            RenderSettings.ambientGroundColor=new Color(.26f,.09f,.04f);
            RenderSettings.ambientIntensity=.72f;
            if (!key) return;
            lightColor=key.color;
            lightIntensity=key.intensity;
            lightRotation=key.transform.rotation;
            lightShadows=key.shadows;
            shadowStrength=key.shadowStrength;
            RenderSettings.sun=key;
            key.transform.rotation=Quaternion.LookRotation(new Vector3(.66f,-.40f,.63f));
            key.color=new Color(1f,.61f,.46f);
            key.intensity=1.05f;
            key.shadowStrength=.93f;
            key.shadows=LightShadows.Soft;
        }

        internal void Restore()
        {
            RenderSettings.sun=priorSun;
            RenderSettings.ambientMode=ambientMode;
            RenderSettings.ambientSkyColor=sky;
            RenderSettings.ambientEquatorColor=equator;
            RenderSettings.ambientGroundColor=ground;
            RenderSettings.ambientIntensity=ambientIntensity;
            if (!key) return;
            key.color=lightColor;
            key.intensity=lightIntensity;
            key.transform.rotation=lightRotation;
            key.shadows=lightShadows;
            key.shadowStrength=shadowStrength;
        }
    }
}
