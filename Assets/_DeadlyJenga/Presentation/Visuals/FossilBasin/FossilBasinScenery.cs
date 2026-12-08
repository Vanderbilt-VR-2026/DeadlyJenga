using DeadlyJenga.CandyArt;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DeadlyJenga.Presentation
{
    public sealed class FossilBasinScenery : MonoBehaviour
    {
        internal static readonly Vector3 SunDirection = new(-.677f, .388f, -.626f);
        public Material sky,tar;
        public Material islandProfiles;
        public GameObject swimmerModel;
        public AudioClip swimmerCall;
        public Material swimmerSkin;

        readonly GameObject[] animals = new GameObject[2];
        GameObject islands;
        Mesh islandMesh;
        Material islandHaze;
        void OnEnable()
        {
            foreach (var animal in animals) if (animal) animal.SetActive(true);
            if (islands) islands.SetActive(true);
        }

        void Awake()
        {
            gameObject.AddComponent<DeadlyJenga.CandyAudio.ExtinctionSoundscape>();
            if (islandProfiles) BuildIslandProfiles();
            if (!swimmerModel || !swimmerSkin) return;
            for (int i = 0; i < animals.Length; i++)
            {
                var animal = new GameObject(i == 0 ? "Circling Spinosaurus" : "Outer-channel Spinosaurus");
                animals[i] = animal;
                animal.transform.SetParent(transform, false);
                animal.AddComponent<FossilBasinSwimmer>().Initialize(swimmerModel, swimmerSkin, swimmerCall, i);
            }
        }

        void BuildIslandProfiles()
        {
            var atlas = islandProfiles.GetTexture("_BaseMap") as Texture2D;
            islandHaze = CandyFarHorizon.Material(atlas, "Jurassic sunset island haze");
            if (islandHaze)
            {
                islandHaze.SetFloat("_Mist", .58f);
                islandHaze.SetFloat("_EdgeFade", .23f);
                islandHaze.SetFloat("_FootFade", .30f);
                islandHaze.SetColor("_HazeColor", new Color(.34f, .19f, .27f));
            }

            var arcs = new CandyFarHorizon.Arcs();
            // Lay the distant silhouettes first and leave the sunset opening clear.
            Strip(-104, -65, 498, 26, .18f, .87f, 508, 710, .38f);
            Strip(-39, -13, 455, 28, .04f, .55f, 253, 489, .43f);
            Strip(18, 47, 532, 22, .11f, .89f, 508, 710, .42f);
            Strip(109, 149, 474, 31, .46f, .96f, 253, 489, .35f);
            // A few smaller, distinct waterline forms provide visible parallax from the decks.
            Strip(-65, -47, 315, 13, .015f, .31f, 0, 229, .17f);
            Strip(48, 66, 273, 16, .62f, .995f, 0, 229, .16f);
            Strip(145, 156, 334, 15, .895f, .995f, 253, 489, .21f);

            islandMesh = arcs.Build("Jurassic curved island silhouettes");
            islands = CandyFarHorizon.Draw(transform, "Jurassic offshore islands", Vector3.zero,
                islandMesh, islandHaze ? islandHaze : islandProfiles).gameObject;

            void Strip(float from, float to, float radius, float height,
                float left, float right, int top, int bottom, float haze)
            {
                const float imageHeight = 724f;
                arcs.Add(from, to, radius, -.46f, height, left, right,
                    1 - bottom / imageHeight, 1 - top / imageHeight, haze);
            }
        }

        void OnDestroy()
        {
            if (islandMesh) Destroy(islandMesh);
            if (islandHaze) Destroy(islandHaze);
        }
        CandyEnvironment environment;
        bool sandOff;
        CandySeaLife seaLife;
        bool wildlifeActive;
        RenderPipelineAsset previousPipeline;
        UniversalRenderPipelineAsset fossilPipeline;

        void ExtendDesktopShadows()
        {
            if (Application.platform == RuntimePlatform.Android ||
                Application.platform == RuntimePlatform.IPhonePlayer ||
                GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline ||
                pipeline.shadowCascadeCount != 4 || pipeline.shadowDistance >= 115f)
                return;

            previousPipeline = QualitySettings.renderPipeline;
            fossilPipeline = Instantiate(pipeline);
            fossilPipeline.name = "Fossil Basin desktop shadows";
            fossilPipeline.hideFlags = HideFlags.HideAndDontSave;
            fossilPipeline.shadowDistance = 115f;
            fossilPipeline.cascade4Split = new Vector3(.066f, .17f, .39f);
            fossilPipeline.mainLightShadowmapResolution = Mathf.Max(4096, pipeline.mainLightShadowmapResolution);
            QualitySettings.renderPipeline = fossilPipeline;
        }

        void LateUpdate()
        {
            if (!fossilPipeline) ExtendDesktopShadows();
            if(environment)
            {
                if(!seaLife)
                {
                    seaLife=environment.GetComponentInChildren<CandySeaLife>(true);
                    if(seaLife){wildlifeActive=seaLife.gameObject.activeSelf;seaLife.gameObject.SetActive(false);}
                }
                return;
            }
            environment=CandyEnvironment.ForMap(this);
            if(!environment)return;
            sandOff=environment.sandRenderer.forceRenderingOff;
            environment.sandRenderer.forceRenderingOff=true;
        }
        void OnDisable()
        {
            if (islands) islands.SetActive(false);
            foreach (var animal in animals) if (animal) animal.SetActive(false);
            if (fossilPipeline)
            {
                if (QualitySettings.renderPipeline == fossilPipeline)
                    QualitySettings.renderPipeline = previousPipeline;
                Destroy(fossilPipeline);
                fossilPipeline = null;
                previousPipeline = null;
            }
            if(!environment)return;
            environment.sandRenderer.forceRenderingOff=sandOff;
            if(seaLife)seaLife.gameObject.SetActive(wildlifeActive);
            seaLife=null;environment=null;
        }
    }
}
