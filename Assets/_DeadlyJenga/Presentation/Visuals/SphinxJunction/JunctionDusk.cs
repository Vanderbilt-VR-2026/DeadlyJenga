using DeadlyJenga.Core;
using UnityEngine;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace DeadlyJenga.CandyArt
{
    [DefaultExecutionOrder(1800)]
    public sealed class JunctionDusk : MonoBehaviour
    {
        public Texture panorama;
        public Shader skylineShader;
        public Shader skyShader, sandShader;
        public Texture sandAlbedo;   // the Blender sand colour, baked over its 185 m disc
        static readonly int WorldToMap=Shader.PropertyToID("_JunctionWorldToMap");
        static readonly int StoreSpill = Shader.PropertyToID("_JunctionStoreSpill");
        static readonly int SheriffSpill = Shader.PropertyToID("_JunctionSheriffSpill");
        static readonly int PyramidShadow = Shader.PropertyToID("_JunctionPyramidShadow");
        static readonly int SurfaceDetail = Shader.PropertyToID("_JunctionSurfaceDetail");
        static readonly int SurfaceStrength = Shader.PropertyToID("_JunctionSurfaceStrength");
        static readonly int SaloonSpill = Shader.PropertyToID("_JunctionSaloonSpill");
        static readonly int SphinxSpillLeft = Shader.PropertyToID("_JunctionSphinxSpillLeft");
        static readonly int SphinxSpillRight = Shader.PropertyToID("_JunctionSphinxSpillRight");
        static readonly int HallSpill = Shader.PropertyToID("_JunctionHallSpill");
        // Porch lamp positions in the Paintover Match scene, converted to map space.
        static readonly Vector3 StoreLamp = new(-37.4292f, 5.9632f, -3.2788f);
        static readonly Vector3 SheriffLamp = new(-35.3670f, 5.4378f, 3.5554f);
        Material sky, sand, previousSky;
        Texture2D surfaceDetail;
        public Shader steamShader;
        Material steamMaterial;
        Mesh dunes;
        GameObject sheet;
        CandyEnvironment environment;
        bool previousWater,previousSand;
        Light sun;
        Quaternion oldSunRotation;
        Color oldSunColor;
        float oldSunIntensity;
        int decoratedRevision=-1;
        int lightingRevision = -1;
        Transform store, sheriff, saloon, sphinxChest, hall, capstone, baseCourse;
        Vector3 localStoreLamp, localSheriffLamp, initialCapstone, initialBase;
        Vector3 localSaloonLamp, localSphinxLeft, localSphinxRight, localHallLamp;

        void ApplyLocalLighting(ISyncedWorld world)
        {
            if (lightingRevision != world.Revision)
            {
                var built = world.Root.Find("Sphinx Junction");
                if (!built) return;
                ApplyContactBake(built);
                store = built.Find("General store frame/Visual");
                sheriff = built.Find("Sheriff office frame/Visual");
                saloon = built.Find("Saloon timber storey 0/Visual");
                JunctionBarware.Place(built, saloon);
                sphinxChest = built.Find("Sphinx torso bay 06/Visual");
                hall = built.Find("Pyramid podium and hall floor/Visual");
                capstone = built.Find("Great pyramid | teal band and gilded capstone");
                baseCourse = built.Find("Great pyramid | course 00 | front face block 0");
                if (store) localStoreLamp = store.InverseTransformPoint(transform.TransformPoint(StoreLamp));
                if (sheriff) localSheriffLamp = sheriff.InverseTransformPoint(transform.TransformPoint(SheriffLamp));
                localSaloonLamp = BindBlenderLamp(saloon, new Vector3(-24.899f, -4.038f, 5.687f));
                localSphinxLeft = BindBlenderLamp(sphinxChest, new Vector3(-2.757f, -2.85f, 6.806f));
                localSphinxRight = BindBlenderLamp(sphinxChest, new Vector3(2.757f, -2.85f, 6.806f));
                localHallLamp = BindBlenderLamp(hall, new Vector3(34.986f, 11.868f, 6.7f));
                if (capstone) initialCapstone = transform.InverseTransformPoint(capstone.position);
                if (baseCourse) initialBase = transform.InverseTransformPoint(baseCourse.position);
                lightingRevision = world.Revision;
            }

            SetSpill(StoreSpill, store, localStoreLamp, 4.1f);
            SetSpill(SheriffSpill, sheriff, localSheriffLamp, 3.6f);
            SetSpill(SaloonSpill, saloon, localSaloonLamp, 5.2f);
            SetSpill(SphinxSpillLeft, sphinxChest, localSphinxLeft, 5.4f);
            SetSpill(SphinxSpillRight, sphinxChest, localSphinxRight, 5.4f);
            SetSpill(HallSpill, hall, localHallLamp, 8.5f);
            // The broad silhouette is only valid while it still describes the pyramid.
            float strength = 0;
            if (capstone && baseCourse)
            {
                float movement = Mathf.Max(Vector3.Distance(initialCapstone, transform.InverseTransformPoint(capstone.position)),
                    Vector3.Distance(initialBase, transform.InverseTransformPoint(baseCourse.position)));
                strength = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, 3.5f, movement));
            }
            Shader.SetGlobalFloat(PyramidShadow, strength);
        }

        Vector3 BindBlenderLamp(Transform visual, Vector3 blenderPosition)
        {
            if (!visual) return Vector3.zero;
            var mapPosition = new Vector3(blenderPosition.x / 1.103f, (blenderPosition.z + .16f) / 1.142f, blenderPosition.y);
            return visual.InverseTransformPoint(transform.TransformPoint(mapPosition));
        }

        // Meshes are expanded into three vertices per visible export triangle.
        // The second UV channel travels with each member when its bearings give way.
        static void ApplyContactBake(Transform built)
        {
            var bake = Resources.Load<TextAsset>("SphinxJunctionContact");
            if (!bake) return;
            using var stream = new MemoryStream(bake.bytes, false);
            using var packed = new DeflateStream(stream, CompressionMode.Decompress);
            using var reader = new BinaryReader(packed);
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                string member = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16()));
                int vertices = reader.ReadInt32();
                byte[] samples = reader.ReadBytes(vertices * 2);
                var visual = built.Find(member + "/Visual");
                var mesh = visual ? visual.GetComponent<MeshFilter>()?.sharedMesh : null;
                if (!mesh || mesh.vertexCount != vertices) continue;
                var lighting = new Vector2[vertices];
                for (int j = 0; j < vertices; j++)
                    lighting[j] = new Vector2(samples[j * 2], samples[j * 2 + 1]) / 255f;
                mesh.uv2 = lighting;
                if (member.StartsWith("Sphinx torso bay", System.StringComparison.Ordinal))
                {
                    var authored = mesh.vertices;
                    var toMap = built.worldToLocalMatrix * visual.localToWorldMatrix;
                    for (int j = 0; j < authored.Length; j++)
                        authored[j] = toMap.MultiplyPoint3x4(authored[j]);
                    mesh.SetUVs(2, authored);
                }
            }
        }

        static void SetSpill(int property, Transform visual, Vector3 lamp, float radius)
        {
            var position = visual ? visual.TransformPoint(lamp) : Vector3.zero;
            Shader.SetGlobalVector(property, new Vector4(position.x, position.y, position.z, visual ? radius * radius : 0));
        }

        void AddLettering(ISyncedWorld world)
        {
            if(decoratedRevision==world.Revision)return;
            var facade=world.Root.Find("Sphinx Junction/Saloon false front and cornice/Visual");
            if(!facade)return;
            var board=new GameObject("Painted saloon lettering");
            board.transform.SetParent(facade,false);
            board.transform.localPosition=new Vector3(0,1.14f,-3.21f);
            var text=board.AddComponent<TextMesh>();
            text.text="S A L O O N";text.anchor=TextAnchor.MiddleCenter;
            text.alignment=TextAlignment.Center;text.fontSize=80;text.characterSize=.107f;
            text.color=new Color(.21f,.10f,.07f);
            var engine=world.Root.Find("Sphinx Junction/Copper Canyon locomotive/Visual");
            if(engine && steamMaterial)
            {
                var stack=new GameObject("Chimney steam");
                stack.transform.SetParent(engine,false);
                stack.transform.localPosition=new Vector3(0,2.46f,1.08f);
                var plume=stack.AddComponent<ParticleSystem>();
                plume.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=plume.main;
                main.startLifetime=1.6f; main.startSize=.31f; main.startSpeed=0;
                main.maxParticles=22; main.simulationSpace=ParticleSystemSimulationSpace.World;
                main.startColor=new Color(.85f,.78f,.74f,.44f);
                var shape=plume.shape; shape.enabled=false;
                var flow=plume.velocityOverLifetime; flow.enabled=true;
                flow.space=ParticleSystemSimulationSpace.World;
                flow.x=-.36f; flow.y=1.68f; flow.z=.2f;
                var emission=plume.emission; emission.rateOverTime=9;
                var size=plume.sizeOverLifetime; size.enabled=true;
                size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,3.1f));
                var fade=plume.colorOverLifetime;fade.enabled=true;
                var gradient=new Gradient();
                gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                    new[]{new GradientAlphaKey(.65f,0),new GradientAlphaKey(0,1)});
                fade.color=gradient;
                plume.GetComponent<ParticleSystemRenderer>().sharedMaterial=steamMaterial;
                plume.Play();
            }
            decoratedRevision=world.Revision;
        }
        void Start()
        {
            surfaceDetail = Resources.Load<Texture2D>("SphinxJunctionSurface");
            PublishSurfaceDetail();
            previousSky=RenderSettings.skybox;
            sky=new Material(skyShader);
            sky.SetTexture("_MainTex",panorama);
            sand=new Material(sandShader);
            if(sandAlbedo)sand.SetTexture("_SandTex",sandAlbedo);
            if(steamShader)steamMaterial=new Material(steamShader);
            sheet=GameObject.CreatePrimitive(PrimitiveType.Plane);
            var col=sheet.GetComponent<Collider>();
            col.enabled=false; Destroy(col);
            sheet.name="Flowing quicksand";
            sheet.transform.SetParent(transform,false);
            // the Blender sand disc: 185 m radius at Blender height -1 (map x is 1.103 and height 1.142 times smaller)
            sheet.transform.localPosition=new Vector3(0,-.7356f,0);
            sheet.transform.localScale=new Vector3(33.6f,1,37);
            sheet.GetComponent<Renderer>().sharedMaterial=sand;
            AddDistantDunes();
            JunctionSkyline.Place(transform, skylineShader);
        }

        void AddDistantDunes()
        {
            const int sectors = 180, rows = 7;
            var vertices = new Vector3[(sectors + 1) * rows];
            var indices = new int[sectors * (rows - 1) * 6];
            int index = 0;
            for (int i = 0; i <= sectors; i++)
            {
                float a = 2 * Mathf.PI * (i % sectors) / sectors;
                float near = 103 + 9 * Mathf.Sin(3*a + .8f) + 5 * Mathf.Cos(7*a);
                float far = 146 + 8 * Mathf.Sin(4*a - .6f);
                float crest = 2.4f + 1.7f * Mathf.Sin(5*a) + .9f * Mathf.Cos(9*a);
                float ridge = 3.8f + 1.9f * Mathf.Cos(6*a) + 1.2f * Mathf.Sin(11*a);
                for (int row = 0; row < rows; row++)
                {
                    float r = row switch { 0 => near-18, 1 => near-4, 2 => near, 3 => near+9,
                        4 => far-16, 5 => far, _ => far+13 };
                    float h = row switch { 1 => crest*.74f, 2 => crest, 4 => ridge*.31f, 5 => ridge, _ => -.95f };
                    int v = i * rows + row;
                    vertices[v] = new Vector3(r*Mathf.Cos(a)/1.103f, h, r*Mathf.Sin(a));
                    if (i == sectors || row == rows-1) continue;
                    indices[index++] = v; indices[index++] = v+rows; indices[index++] = v+1;
                    indices[index++] = v+1; indices[index++] = v+rows; indices[index++] = v+rows+1;
                }
            }
            dunes = new Mesh { name = "Distant windward and leeward dunes", vertices = vertices, triangles = indices };
            dunes.RecalculateNormals();
            var scenery = new GameObject("Distant dunes");
            scenery.transform.SetParent(transform, false);
            scenery.AddComponent<MeshFilter>().sharedMesh = dunes;
            var renderer = scenery.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = sand;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        void LateUpdate()
        {
            if(!sky) return;
            RenderSettings.skybox=sky;
            Shader.SetGlobalMatrix(WorldToMap,transform.worldToLocalMatrix);
            if (Services.World is ISyncedWorld world && world.Root == transform)
            {
                AddLettering(world);
                ApplyLocalLighting(world);
            }
            if(!environment)
            {
                environment=CandyEnvironment.ForMap(this);
                if(environment)
                {
                    sun=environment.sun;
                    if(sun)
                    {
                        oldSunRotation=sun.transform.rotation;
                        oldSunColor=sun.color;
                        oldSunIntensity=sun.intensity;
                    }
                    previousWater=environment.waterRenderer.enabled;
                    previousSand=environment.sandRenderer.forceRenderingOff;
                }
            }
            if(environment)
            {
                if(sun)
                {
                    // the Blender "Low amber sun", carried into map space
                    sun.transform.rotation=Quaternion.LookRotation(transform.TransformDirection(new Vector3(.6225f,-.4418f,.646f)));
                    sun.color=new Color(1,.74f,.51f);
                    sun.intensity=1.16f;
                }
                environment.waterRenderer.enabled=false;
                environment.sandRenderer.forceRenderingOff=true;
            }
        }
        void OnEnable() => PublishSurfaceDetail();

        void PublishSurfaceDetail()
        {
            Shader.SetGlobalTexture(SurfaceDetail, surfaceDetail ? surfaceDetail : Texture2D.grayTexture);
            Shader.SetGlobalFloat(SurfaceStrength, surfaceDetail ? 1 : 0);
            Shader.SetGlobalTexture("_JunctionGlassPanorama", panorama ? panorama : Texture2D.grayTexture);
        }

        void OnDisable()
        {
            Shader.SetGlobalTexture("_JunctionGlassPanorama", Texture2D.grayTexture);
            Shader.SetGlobalVector(StoreSpill, Vector4.zero);
            Shader.SetGlobalVector(SheriffSpill, Vector4.zero);
            Shader.SetGlobalVector(SaloonSpill, Vector4.zero);
            Shader.SetGlobalVector(SphinxSpillLeft, Vector4.zero);
            Shader.SetGlobalVector(SphinxSpillRight, Vector4.zero);
            Shader.SetGlobalVector(HallSpill, Vector4.zero);
            Shader.SetGlobalFloat(PyramidShadow, 0);
            Shader.SetGlobalFloat(SurfaceStrength, 0);
            Shader.SetGlobalTexture(SurfaceDetail, Texture2D.grayTexture);
            lightingRevision = -1;
            if(environment)
            {
                environment.waterRenderer.enabled=previousWater;
                environment.sandRenderer.forceRenderingOff=previousSand;
            }
            if(sun)
            {
                sun.transform.rotation=oldSunRotation;sun.color=oldSunColor;sun.intensity=oldSunIntensity;
            }
            if(sky && RenderSettings.skybox==sky) RenderSettings.skybox=previousSky;
        }
        void OnDestroy(){if(sky)Destroy(sky);if(sand)Destroy(sand);if(steamMaterial)Destroy(steamMaterial);if(dunes)Destroy(dunes);}
    }
}
