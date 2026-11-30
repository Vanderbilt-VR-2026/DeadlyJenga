using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyArt
{
    [DefaultExecutionOrder(1800)]
    public sealed class JunctionDusk : MonoBehaviour
    {
        public Texture panorama;
        public Shader skyShader, sandShader;
        public Texture sandAlbedo;   // the Blender sand colour, baked over its 185 m disc
        static readonly int WorldToMap=Shader.PropertyToID("_JunctionWorldToMap");
        static readonly int StoreSpill = Shader.PropertyToID("_JunctionStoreSpill");
        static readonly int SheriffSpill = Shader.PropertyToID("_JunctionSheriffSpill");
        static readonly int PyramidShadow = Shader.PropertyToID("_JunctionPyramidShadow");
        // Porch lamp positions in the Paintover Match scene, converted to map space.
        static readonly Vector3 StoreLamp = new(-37.4292f, 5.9632f, -3.2788f);
        static readonly Vector3 SheriffLamp = new(-35.3670f, 5.4378f, 3.5554f);
        Material sky, sand, previousSky;
        public Shader steamShader;
        Material steamMaterial;
        GameObject sheet;
        CandyEnvironment environment;
        bool previousWater,previousSand;
        Light sun;
        Quaternion oldSunRotation;
        Color oldSunColor;
        float oldSunIntensity;
        int decoratedRevision=-1;
        int lightingRevision = -1;
        Transform store, sheriff, capstone, baseCourse;
        Vector3 localStoreLamp, localSheriffLamp, initialCapstone, initialBase;

        void ApplyLocalLighting(ISyncedWorld world)
        {
            if (lightingRevision != world.Revision)
            {
                var built = world.Root.Find("Sphinx Junction");
                if (!built) return;
                store = built.Find("General store frame/Visual");
                sheriff = built.Find("Sheriff office frame/Visual");
                capstone = built.Find("Great pyramid | teal band and gilded capstone");
                baseCourse = built.Find("Great pyramid | course 00 | front face block 0");
                if (store) localStoreLamp = store.InverseTransformPoint(transform.TransformPoint(StoreLamp));
                if (sheriff) localSheriffLamp = sheriff.InverseTransformPoint(transform.TransformPoint(SheriffLamp));
                if (capstone) initialCapstone = transform.InverseTransformPoint(capstone.position);
                if (baseCourse) initialBase = transform.InverseTransformPoint(baseCourse.position);
                lightingRevision = world.Revision;
            }

            SetSpill(StoreSpill, store, localStoreLamp, 4.1f);
            SetSpill(SheriffSpill, sheriff, localSheriffLamp, 3.6f);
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
        void OnDisable()
        {
            Shader.SetGlobalVector(StoreSpill, Vector4.zero);
            Shader.SetGlobalVector(SheriffSpill, Vector4.zero);
            Shader.SetGlobalFloat(PyramidShadow, 0);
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
        void OnDestroy(){if(sky)Destroy(sky);if(sand)Destroy(sand);if(steamMaterial)Destroy(steamMaterial);}
    }
}
