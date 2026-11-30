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
        public Mesh swimmerModel;
        public Material swimmerSkin;

        GameObject animal;
        void OnEnable() { if (animal) animal.SetActive(true); }

        void Awake()
        {
            if (!swimmerModel || !swimmerSkin) return;
            animal = new GameObject("Circling Spinosaurus");
            animal.transform.SetParent(transform, false);
            animal.AddComponent<FossilBasinSwimmer>().Initialize(swimmerModel, swimmerSkin);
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
            if (animal) animal.SetActive(false);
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
