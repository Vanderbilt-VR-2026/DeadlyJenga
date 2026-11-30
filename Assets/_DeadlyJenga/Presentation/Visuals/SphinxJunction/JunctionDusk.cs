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
        static readonly int PorchProbe = Shader.PropertyToID("_JunctionPorchProbe");
        // General store | porch lamp, converted from the Paintover Match scene to map space.
        static readonly Vector3 PorchLamp = new(-37.4292f, 5.9632f, -3.2788f);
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
        int porchRevision = -1;
        Renderer porchRenderer;
        Material porchMaterial, originalPorchMaterial;

        void ApplyPorchLight(ISyncedWorld world)
        {
            if (porchRevision == world.Revision) return;
            var visual = world.Root.Find("Sphinx Junction/General store frame/Visual");
            if (!visual || !visual.TryGetComponent<Renderer>(out var renderer)) return;
            porchRevision = world.Revision;
            if (porchRenderer == renderer) return;
            RestorePorchMaterial();
            porchRenderer = renderer;
            originalPorchMaterial = renderer.sharedMaterial;
            porchMaterial = new Material(originalPorchMaterial) { name = "General store porch lighting" };
            porchMaterial.EnableKeyword("_JUNCTION_PORCH_LIGHT");
            var local = visual.InverseTransformPoint(transform.TransformPoint(PorchLamp));
            porchMaterial.SetVector(PorchProbe, new Vector4(local.x, local.y, local.z, 0));
            renderer.sharedMaterial = porchMaterial;
        }

        void RestorePorchMaterial()
        {
            if (porchRenderer && porchRenderer.sharedMaterial == porchMaterial)
                porchRenderer.sharedMaterial = originalPorchMaterial;
            if (porchMaterial) Destroy(porchMaterial);
            porchRenderer = null;
            porchMaterial = null;
            originalPorchMaterial = null;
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
                ApplyPorchLight(world);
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
            RestorePorchMaterial();
            porchRevision = -1;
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
