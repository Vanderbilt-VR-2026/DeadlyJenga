using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    public sealed class TwinCalderaScenery : MonoBehaviour
    {
        public Material lava, sky, skyline;
        Mesh surface, mountains, plumes, ridges;
        Texture3D ashNoise;

        void Start()
        {
            Shader.SetGlobalFloat("_CalderaLavaLevel", transform.position.y);
            if (lava) Shader.SetGlobalFloat("_CalderaCurrentWarp", lava.GetFloat("_Warp"));
        }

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
            // Spill onto passing characters and debris at the two inner banks.
            foreach (var bank in new[] { new Vector3(-11,2,-7), new Vector3(12,2,8) })
            {
                var glow = new GameObject("Molten channel light");
                glow.transform.SetParent(transform,false);
                glow.transform.localPosition = bank;
                var light = glow.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f,.29f,.045f);
                light.intensity = 3.1f;
                light.range = 18;
                light.shadows = LightShadows.None;
            }

            // The twelve eroded volcanoes and their ash plumes, exported from Blender.
            var data = Resources.Load<TextAsset>("TwinCaldera/CalderaVolcanoes");
            if (!data) return;
            int stride = Application.isMobilePlatform ? 2 : 1;
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var volcanoCoordinates = new List<Vector2>();
            var triangles = new List<int>();
            var plumeVertices = new List<Vector3>();
            var vents = new Dictionary<string, Vector3>();
            var plumeOrigins = new List<Vector4>();
            var plumeShape = new List<Vector4>();
            var plumeTriangles = new List<int>();
            foreach (var raw in data.text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                var f = line.Split('|');
                if (f[0] == "V") vents[f[1]] = AddVolcano(f, stride, vertices, colors, volcanoCoordinates, triangles);
                else if (f[0] == "P" && vents.TryGetValue(f[1].Replace(" ash plume", ""), out var vent))
                    AddPlume(f, vent, plumeVertices, plumeOrigins, plumeShape, plumeTriangles);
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
            plumes.SetUVs(0,plumeOrigins);
            plumes.SetUVs(1,plumeShape);
            plumes.SetTriangles(plumeTriangles,0);
            var part = Show("Ash plumes", plumes, plumeMaterial);
            const int latticeSize = 32;
            var values = new byte[latticeSize * latticeSize * latticeSize];
            new System.Random(2307).NextBytes(values);
            ashNoise = new Texture3D(latticeSize, latticeSize, latticeSize, TextureFormat.R8, false)
            {
                name = "Caldera ash density lattice", wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            ashNoise.SetPixelData(values, 0);
            ashNoise.Apply(false, true);
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_AshNoise", ashNoise);
            part.GetComponent<MeshRenderer>().SetPropertyBlock(properties);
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
        static Vector3 AddVolcano(string[] f, int stride, List<Vector3> vertices, List<Color> colors,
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
            bool outerNorth = f[1] == "The Maw";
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
                    // Keep the outer northern summit below the storm shelf in the overview.
                    // AddPlume takes its origin from the reshaped crater floor.
                    if (outerNorth) point.y *= .40f;
                    vertices.Add(point);
                    colors.Add(new Color(Read(c[3]), Read(c[4]), outerNorth ? 1 : 0, 1));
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
            return new Vector3(center.x, vertices[start].y, center.y);
        }

        // A closed world-space proxy bounds the ray integration; all sites share one draw.
        static void AddPlume(string[] f, Vector3 vent, List<Vector3> vertices,
            List<Vector4> origins, List<Vector4> shapes, List<int> triangles)
        {
            float height = Read(f[3]);
            var shape = new Vector4(Read(f[6])/height, Read(f[7])/height,
                Mathf.Clamp(Read(f[5])/height, .16f, .46f), Read(f[8]));
            float radius = shape.z * 1.22f;
            var low = new Vector3(Mathf.Min(0, shape.x)-radius, -.015f, Mathf.Min(0, shape.y)-radius);
            var high = new Vector3(Mathf.Max(0, shape.x)+radius, 1.02f, Mathf.Max(0, shape.y)+radius);
            int first = vertices.Count;
            for (int corner=0; corner<8; corner++)
            {
                var pos = new Vector3((corner & 1)==0 ? low.x : high.x,
                    (corner & 2)==0 ? low.y : high.y, (corner & 4)==0 ? low.z : high.z);
                vertices.Add(vent + height * pos);
                origins.Add(new Vector4(vent.x, vent.y, vent.z, height));
                shapes.Add(shape);
            }
            int[] faces = {0,2,1, 1,2,3, 4,5,6, 5,7,6, 0,4,2, 2,4,6,
                1,3,5, 3,7,5, 0,1,4, 1,5,4, 2,6,3, 3,6,7};
            foreach (int corner in faces) triangles.Add(first + corner);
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
            if (ashNoise) Destroy(ashNoise);
            if (ridges) Destroy(ridges);
        }
    }

    internal sealed class TwinCalderaLighting
    {
        readonly Light key, priorSun;
        readonly Color sky, equator, ground, lightColor;
        readonly AmbientMode ambientMode;
        readonly float reflectionIntensity, ambientIntensity, lightIntensity, shadowStrength;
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
            reflectionIntensity=RenderSettings.reflectionIntensity;
            RenderSettings.reflectionIntensity=0;
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.16f,.15f,.22f);
            RenderSettings.ambientEquatorColor=new Color(.13f,.085f,.12f);
            RenderSettings.ambientGroundColor=new Color(.38f,.13f,.043f);
            RenderSettings.ambientIntensity=.78f;
            if (!key) return;
            lightColor=key.color;
            lightIntensity=key.intensity;
            lightRotation=key.transform.rotation;
            lightShadows=key.shadows;
            shadowStrength=key.shadowStrength;
            RenderSettings.sun=key;
            key.transform.rotation=Quaternion.LookRotation(new Vector3(.66f,-.40f,.63f));
            key.color=new Color(.82f,.78f,.88f);
            key.intensity=.34f;
            key.shadowStrength=.93f;
            key.shadows=LightShadows.Soft;
        }

        internal void Restore(bool restoreSceneLighting)
        {
            if (restoreSceneLighting)
            {
                RenderSettings.sun = priorSun;
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientSkyColor = sky;
                RenderSettings.ambientEquatorColor = equator;
                RenderSettings.ambientGroundColor = ground;
                RenderSettings.ambientIntensity = ambientIntensity;
                RenderSettings.reflectionIntensity = reflectionIntensity;
            }
            if (!key) return;
            key.color=lightColor;
            key.intensity=lightIntensity;
            key.transform.rotation=lightRotation;
            key.shadows=lightShadows;
            key.shadowStrength=shadowStrength;
        }
    }
}
