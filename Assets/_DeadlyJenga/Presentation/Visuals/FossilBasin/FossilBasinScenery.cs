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

        GameObject animal;
        GameObject islands;
        Mesh islandMesh;
        void OnEnable()
        {
            if (animal) animal.SetActive(true);
            if (islands) islands.SetActive(true);
        }

        void Awake()
        {
            gameObject.AddComponent<DeadlyJenga.CandyAudio.ExtinctionSoundscape>();
            if (islandProfiles) BuildIslandProfiles();
            if (!swimmerModel || !swimmerSkin) return;
            animal = new GameObject("Circling Spinosaurus");
            animal.transform.SetParent(transform, false);
            animal.AddComponent<FossilBasinSwimmer>().Initialize(swimmerModel, swimmerSkin, swimmerCall);
        }

        void BuildIslandProfiles()
        {
            var vertices = new Vector3[12];
            var uv = new Vector2[12];
            var triangles = new int[18];
            // Short stretches of coastline at different distances give the decks real parallax.
            AddProfile(0, -32, 157, 110, 0, 229);
            AddProfile(1, 38, 186, 119, 253, 489);
            AddProfile(2, -148, 138, 68, 508, 710);
            islandMesh = new Mesh { name = "Jurassic offshore silhouettes", vertices = vertices, uv = uv, triangles = triangles };
            islandMesh.RecalculateBounds();
            islands = new GameObject("Jurassic offshore islands");
            islands.transform.SetParent(transform, false);
            islands.AddComponent<MeshFilter>().sharedMesh = islandMesh;
            var renderer = islands.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = islandProfiles;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            void AddProfile(int index, float heading, float radius, float width, float top, float bottom)
            {
                var rotation = Quaternion.Euler(0, heading, 0);
                var center = rotation * Vector3.forward * radius + Vector3.down * .2f;
                var side = rotation * Vector3.right * (width * .5f);
                var rise = Vector3.up * (width * (bottom - top) / 2172f * 1.45f);
                int first = index * 4;
                vertices[first] = center - side;
                vertices[first + 1] = center - side + rise;
                vertices[first + 2] = center + side + rise;
                vertices[first + 3] = center + side;
                float low = 1 - bottom / 724f, high = 1 - top / 724f;
                uv[first] = new Vector2(0, low);
                uv[first + 1] = new Vector2(0, high);
                uv[first + 2] = new Vector2(1, high);
                uv[first + 3] = new Vector2(1, low);
                int t = index * 6;
                triangles[t] = first; triangles[t + 1] = first + 1; triangles[t + 2] = first + 2;
                triangles[t + 3] = first; triangles[t + 4] = first + 2; triangles[t + 5] = first + 3;
            }
        }

        void OnDestroy()
        {
            if (islandMesh) Destroy(islandMesh);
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
