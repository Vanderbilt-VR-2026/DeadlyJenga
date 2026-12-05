using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DeadlyJenga.CandyArt
{
    [DefaultExecutionOrder(950)]
    public sealed class ChristmasTownAtmosphere : MonoBehaviour
    {
        public Material winterSky;
        public Light keyLight;
        public Light[] localLights=Array.Empty<Light>();
        public Volume desktopGrade;
        // The look. Defaults are the Christmas Candy Town values; a map can set its own.
        public Color fogColor=new Color(.19f,.22f,.35f);
        public float fogStart=65,fogEnd=175;
        public Color ambientSky=new Color(.32f,.4f,.65f),ambientEquator=new Color(.36f,.32f,.43f),ambientGround=new Color(.19f,.14f,.23f);
        public Color moonColor=new Color(.68f,.77f,1);
        public float moonIntensity=.85f;
        [Min(0)] public float desktopShadowDistance;
        public Vector3 moonAngles=new Vector3(27,-35,0);
        // Warm light spilling from windows that use this glass material (none = no spill lights).
        public Material windowGlass;
        public Color spillColor=new Color(1,.62f,.3f);
        public float spillRange=7,spillIntensity=2;
        public int spillLights=48;
        public bool placeSpillAtGlass;
        [Range(0, 1)] public float desktopWindowBloom;
        // Quest fallback: realtime point lights are costly in VR, so by default the lit glass alone carries the glow there.
        public bool spillInVR;
        // How many of the local lights nearest the viewer stay on (desktop / VR).
        public int desktopLightCap=16,vrLightCap=6;
        public Shader groundSpillShader;
        [Min(0)] public float groundSpillStrength;
        [Range(0, 24)] public int vrGroundSpillCap;
        [Min(0)] public float groundSpillContact;
        // Combine resting map pieces into a few draws per cell (see KingdomRestingBatches).
        public bool batchRestingPieces;
        KingdomRestingBatches restingBatches;
        readonly List<Light> spill=new List<Light>();
        readonly List<(MeshRenderer surface, Light window, Vector3 start)> groundSpill=new();
        Mesh groundSpillQuad;
        Material groundSpillMaterial;
        Volume generatedGrade;
        VolumeProfile windowGrade;
        readonly KingdomWindowBounce windowBounce = new KingdomWindowBounce();
        Light[] authoredLights;
        struct HiddenRenderer { public Renderer renderer; public bool enabled; }
        sealed class EnvironmentState
        {
            public CandyEnvironment environment;public bool apply;
            public Light sun;public Color color;public float intensity;public Quaternion rotation;
        }
        readonly List<HiddenRenderer> hidden=new List<HiddenRenderer>();
        readonly List<EnvironmentState> environments=new List<EnvironmentState>();
        readonly Dictionary<UniversalAdditionalCameraData,bool> cameras=new Dictionary<UniversalAdditionalCameraData,bool>();
        Camera shadowCamera;
        UniversalRenderPipelineAsset shadowPipeline;
        float previousShadowDistance;
        Material previousSky;
        bool previousFog,captured;
        Color previousFogColor,previousSkyColor,previousEquator,previousGround;
        float previousStart,previousEnd,nextFind;
        FogMode previousFogMode;AmbientMode previousAmbientMode;
        int[] lightOrder;
        Vector3 sortFrom;
        Comparison<int> lightComparison;
        public void ApplyPreview()
        {
            RenderSettings.skybox=winterSky;RenderSettings.fog=true;RenderSettings.fogColor=fogColor;
            RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogStartDistance=fogStart;RenderSettings.fogEndDistance=fogEnd;
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=ambientSky;
            RenderSettings.ambientEquatorColor=ambientEquator;RenderSettings.ambientGroundColor=ambientGround;
            SetKey(keyLight);
        }
        void SetKey(Light light)
        {
            if(!light)return;light.color=moonColor;light.intensity=moonIntensity;light.transform.rotation=Quaternion.Euler(moonAngles);
        }
        // One warm point light per cluster of lit windows, parented to a window piece so it falls with the building.
        // Rebuilt when the map rebuilds (its pieces, and these lights, are destroyed).
        void RefreshSpill()
        {
            bool vr = Services.Session?.IsVR ?? false;
            if (!windowGlass || (vr && !spillInVR && vrGroundSpillCap == 0)) return;
            if(spill.Count>0&&!spill.Exists(l=>!l))return;
            foreach(var light in spill)if(light)Destroy(light.gameObject);spill.Clear();
            ClearGroundSpill();
            windowBounce.Clear();
            var clusters=new Dictionary<Vector3Int,(Renderer first,Vector3 sum,int count)>();
            foreach(var renderer in GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer.transform.parent && renderer.transform.parent.name == "Snow-laden spruce groups") continue;
                var materials = renderer.sharedMaterials;
                if(Array.IndexOf(materials,windowGlass)<0)continue;
                if (placeSpillAtGlass && FindGlassSpill(renderer, materials, clusters))
                    continue;
                var b=renderer.bounds;var key=Vector3Int.FloorToInt(b.center/8);
                // Just outside the building on the side facing the town centre, at window height, so it lights the street.
                var inward=Vector3.ProjectOnPlane(transform.position-b.center,Vector3.up);
                var at=new Vector3(b.center.x,b.min.y+1.5f,b.center.z)+(inward.sqrMagnitude>.01f?inward.normalized*(Mathf.Max(b.extents.x,b.extents.z)+1):Vector3.zero);
                clusters[key]=clusters.TryGetValue(key,out var c)?(c.first,c.sum+at,c.count+1):(renderer,at,1);
            }
            int made=0;
            var ordered = new List<(Renderer first, Vector3 sum, int count)>(clusters.Values);
            if (placeSpillAtGlass)
            {
                ordered.Sort((a, b) => (a.sum.y / a.count).CompareTo(b.sum.y / b.count));
                windowBounce.Build(transform.position, ordered);
            }
            foreach(var c in ordered)
            {
                if(made++>=spillLights)break;
                var go=new GameObject("Window spill");go.transform.SetParent(c.first.transform,false);go.transform.position=c.sum/c.count;
                var light=go.AddComponent<Light>();light.type=LightType.Point;light.color=spillColor;light.range=spillRange;
                light.intensity=spillIntensity;light.shadows=LightShadows.None;light.renderMode=LightRenderMode.ForcePixel;spill.Add(light);
                light.enabled = !vr || spillInVR;
                if (placeSpillAtGlass ? go.transform.position.y <= transform.position.y + 3.3f
                    : c.first.bounds.min.y <= transform.position.y + 2.4f)
                    AddGroundSpill(light, c.first.bounds.center);
            }
            if(authoredLights==null)authoredLights=localLights;
            var all=new Light[authoredLights.Length+spill.Count];authoredLights.CopyTo(all,0);spill.CopyTo(all,authoredLights.Length);
            localLights=all;lightOrder=new int[all.Length];for(int i=0;i<lightOrder.Length;i++)lightOrder[i]=i;
        }
        bool FindGlassSpill(MeshRenderer renderer, Material[] materials,
            Dictionary<Vector3Int, (Renderer first, Vector3 sum, int count)> clusters)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            var mesh = filter ? filter.sharedMesh : null;
            if (!mesh || !mesh.isReadable) return false;

            bool found = false;
            var vertices = mesh.vertices;
            var matrix = renderer.localToWorldMatrix;
            for (int slot = 0; slot < materials.Length && slot < mesh.subMeshCount; slot++)
            {
                if (materials[slot] != windowGlass || mesh.GetTopology(slot) != MeshTopology.Triangles) continue;
                var indices = mesh.GetTriangles(slot);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = matrix.MultiplyPoint3x4(vertices[indices[i]]);
                    var b = matrix.MultiplyPoint3x4(vertices[indices[i + 1]]);
                    var c = matrix.MultiplyPoint3x4(vertices[indices[i + 2]]);
                    var cross = Vector3.Cross(b - a, c - a);
                    float area = cross.magnitude;
                    if (area < .075f || Mathf.Abs(cross.y) > .35f * area) continue;

                    var center = (a + b + c) / 3f;
                    var outward = Vector3.ProjectOnPlane(cross, Vector3.up).normalized;
                    var offset = center + outward * 1.1f;
                    // Thin panes may have a back face buried behind their frame.
                    if (Physics.Linecast(center + outward * .06f, offset, out var hit, ~0, QueryTriggerInteraction.Ignore)
                        && hit.transform.IsChildOf(transform))
                        continue;

                    found = true;
                    var key = Vector3Int.FloorToInt(offset / 3f);
                    clusters[key] = clusters.TryGetValue(key, out var cluster)
                        ? (cluster.first, cluster.sum + offset, cluster.count + 1)
                        : (renderer, offset, 1);
                }
            }
            return found;
        }
        void AddGroundSpill(Light window, Vector3 facade)
        {
            if (!groundSpillShader || groundSpillStrength <= 0f) return;

            Vector3 start = window.transform.position;
            var above = new Vector3(start.x, transform.position.y + .65f, start.z);
            if (!Physics.Raycast(above, Vector3.down, out var hit, 1f, ~0, QueryTriggerInteraction.Ignore) ||
                !hit.transform.IsChildOf(transform) || hit.normal.y < .8f) return;

            if (!groundSpillQuad)
            {
                groundSpillQuad = new Mesh { name = "Feathered window spill" };
                groundSpillQuad.vertices = new[] { new Vector3(-1,0,-1), new Vector3(-1,0,1), new Vector3(1,0,1), new Vector3(1,0,-1) };
                groundSpillQuad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
                groundSpillQuad.triangles = new[] { 0,1,2, 0,2,3 };
                groundSpillQuad.RecalculateBounds();
                groundSpillMaterial = new Material(groundSpillShader) { name = "Gingerbread snow window spill" };
                groundSpillMaterial.SetColor("_Color", new Color(spillColor.r, spillColor.g, spillColor.b, groundSpillStrength));
                groundSpillMaterial.SetFloat("_Contact", groundSpillContact);
            }

            var pool = new GameObject("Ground window spill");
            pool.transform.SetParent(transform, false);
            pool.transform.position = hit.point + Vector3.up * .027f;
            var away = Vector3.ProjectOnPlane(start - facade, Vector3.up);
            if (away.sqrMagnitude > .01f) pool.transform.rotation = Quaternion.LookRotation(away);
            pool.transform.localScale = new Vector3(.48f, 1, .35f) * spillRange;
            pool.AddComponent<MeshFilter>().sharedMesh = groundSpillQuad;
            var surface = pool.AddComponent<MeshRenderer>();
            surface.sharedMaterial = groundSpillMaterial;
            surface.shadowCastingMode = ShadowCastingMode.Off;
            surface.receiveShadows = false;
            groundSpill.Add((surface, window, start));
        }

        void ClearGroundSpill()
        {
            foreach (var pool in groundSpill)
                if (pool.surface) Destroy(pool.surface.gameObject);
            groundSpill.Clear();
        }

        void OnEnable()
        {
            if(!Application.isPlaying)return;
            // Kept outside the map so the window-spill scan never sees the combined meshes.
            if (batchRestingPieces && !restingBatches)
                restingBatches = new GameObject("Gingerbread resting batches").AddComponent<KingdomRestingBatches>();
            if (desktopShadowDistance > 0)
            {
                RenderPipelineManager.beginCameraRendering += ExtendCameraShadows;
                RenderPipelineManager.endCameraRendering += EndCameraShadows;
            }
            if (!desktopGrade && desktopWindowBloom > 0)
            {
                generatedGrade = gameObject.AddComponent<Volume>();
                generatedGrade.isGlobal = true;
                generatedGrade.priority = 12;
                windowGrade = ScriptableObject.CreateInstance<VolumeProfile>();
                generatedGrade.sharedProfile = windowGrade;
                var bloom = windowGrade.Add<Bloom>();
                bloom.threshold.Override(.92f);
                bloom.intensity.Override(desktopWindowBloom);
                bloom.scatter.Override(.62f);
                desktopGrade = generatedGrade;
            }
            previousSky=RenderSettings.skybox;previousFog=RenderSettings.fog;previousFogColor=RenderSettings.fogColor;
            previousStart=RenderSettings.fogStartDistance;previousEnd=RenderSettings.fogEndDistance;previousFogMode=RenderSettings.fogMode;
            previousAmbientMode=RenderSettings.ambientMode;previousSkyColor=RenderSettings.ambientSkyColor;
            previousEquator=RenderSettings.ambientEquatorColor;previousGround=RenderSettings.ambientGroundColor;captured=true;nextFind=0;
            lightOrder=new int[localLights.Length];for(int i=0;i<lightOrder.Length;i++)lightOrder[i]=i;
        }
        void ExtendCameraShadows(ScriptableRenderContext context, Camera camera)
        {
            if (shadowCamera || camera.cameraType != CameraType.Game || camera.stereoEnabled ||
                (Services.Session?.IsVR ?? false) || GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline ||
                pipeline.shadowDistance >= desktopShadowDistance) return;
            shadowCamera = camera;
            shadowPipeline = pipeline;
            previousShadowDistance = pipeline.shadowDistance;
            pipeline.shadowDistance = desktopShadowDistance;
        }

        void EndCameraShadows(ScriptableRenderContext context, Camera camera)
        {
            if (camera == shadowCamera) RestoreCameraShadows();
        }

        void RestoreCameraShadows()
        {
            if (shadowPipeline) shadowPipeline.shadowDistance = previousShadowDistance;
            shadowPipeline = null;
            shadowCamera = null;
        }
        void LateUpdate()
        {
            if(!captured)return;
            bool lightingHazard=false;
            foreach(var state in DisasterStates.Active)
            {var frame=state.Capture();if(frame!=null&&frame.warning<=0&&(frame.kind=="PowerOutage"||frame.kind=="Vampire"))lightingHazard=true;}
            bool vr=Services.Session?.IsVR??false;
            if(desktopGrade)desktopGrade.enabled=!vr&&!lightingHazard;
            if(!lightingHazard)
            {
                ApplyPreview();
                foreach(var item in environments)if(item.sun)SetKey(item.sun);
            }
            if(Time.unscaledTime>=nextFind)
            {
                nextFind=Time.unscaledTime+.5f;
                RefreshSpill();
                if (placeSpillAtGlass) windowBounce.RemoveDisplacedWindows();
                if(CandyEnvironment.ForMap(this) is CandyEnvironment environment && environment)
                {
                    Hide(environment.sandRenderer);Hide(environment.waterRenderer);
                    if(!environments.Exists(s=>s.environment==environment))
                    {
                        var sun=environment.sun;
                        environments.Add(new EnvironmentState{environment=environment,apply=environment.applyLighting,sun=sun,
                            color=sun?sun.color:Color.white,intensity=sun?sun.intensity:0,rotation=sun?sun.transform.rotation:Quaternion.identity});
                    }
                    environment.applyLighting=false;
                }
                foreach(var camera in Camera.allCameras)
                {
                    var data=camera.GetComponent<UniversalAdditionalCameraData>();if(!data||camera.cameraType!=CameraType.Game)continue;
                    if(!cameras.ContainsKey(data))cameras[data]=data.renderPostProcessing;
                    if(!vr)data.renderPostProcessing=true;
                }
                var view=Services.Session?.ActiveCamera;
                var position=view?view.transform.position:transform.position;
                sortFrom=position;
                lightComparison??=(a,b)=>Distance(localLights[a],sortFrom).CompareTo(Distance(localLights[b],sortFrom));
                Array.Sort(lightOrder,lightComparison);
                int liveLights = 0;
                foreach (int index in lightOrder)
                {
                    var light = localLights[index];
                    if (!light) continue;
                    bool permitted = !vr || spillInVR || !spill.Contains(light);
                    light.enabled = permitted && liveLights < (vr ? vrLightCap : desktopLightCap) && !lightingHazard;
                    if (light.enabled) liveLights++;
                }
                if (vr && vrGroundSpillCap > 0)
                    groundSpill.Sort((a,b) => Distance(a.window, position).CompareTo(Distance(b.window, position)));
            }
            if(lightingHazard)foreach(var light in localLights)if(light)light.enabled=false;
            if (placeSpillAtGlass) windowBounce.SetActive(!lightingHazard);
            int visiblePools = 0;
            foreach (var pool in groundSpill)
            {
                if (!pool.surface) continue;
                pool.surface.enabled = !lightingHazard && pool.window &&
                    (!vr || visiblePools < vrGroundSpillCap) &&
                    (pool.window.transform.position - pool.start).sqrMagnitude < 2.25f;
                if (pool.surface.enabled) visiblePools++;
            }
            if(keyLight)keyLight.enabled=!environments.Exists(s=>s.sun);
            foreach(var item in hidden)if(item.renderer)item.renderer.enabled=false;
        }
        static float Distance(Light light,Vector3 position)=>light?(light.transform.position-position).sqrMagnitude:float.PositiveInfinity;
        void Hide(Renderer renderer)
        {
            if(!renderer)return;
            foreach(var item in hidden)if(item.renderer==renderer)return;
            hidden.Add(new HiddenRenderer{renderer=renderer,enabled=renderer.enabled});renderer.enabled=false;
        }
        void OnDisable()
        {
            if (restingBatches) Destroy(restingBatches.gameObject);
            restingBatches = null;
            RenderPipelineManager.beginCameraRendering -= ExtendCameraShadows;
            RenderPipelineManager.endCameraRendering -= EndCameraShadows;
            RestoreCameraShadows();
            if(!captured)return;
            foreach(var light in spill)if(light)Destroy(light.gameObject);spill.Clear();
            ClearGroundSpill();
            windowBounce.Clear();
            if (groundSpillQuad) Destroy(groundSpillQuad);
            if (groundSpillMaterial) Destroy(groundSpillMaterial);
            if (generatedGrade)
            {
                generatedGrade.enabled = false;
                Destroy(generatedGrade);
                Destroy(windowGrade);
                desktopGrade = null;
            }
            if(authoredLights!=null){localLights=authoredLights;authoredLights=null;}
            foreach(var item in hidden)if(item.renderer)item.renderer.enabled=item.enabled;hidden.Clear();
            foreach(var item in environments)
            {
                if(item.environment)item.environment.applyLighting=item.apply;
                if(item.sun){item.sun.color=item.color;item.sun.intensity=item.intensity;item.sun.transform.rotation=item.rotation;}
            }
            environments.Clear();foreach(var item in cameras)if(item.Key)item.Key.renderPostProcessing=item.Value;cameras.Clear();
            RenderSettings.skybox=previousSky;RenderSettings.fog=previousFog;RenderSettings.fogColor=previousFogColor;
            RenderSettings.fogStartDistance=previousStart;RenderSettings.fogEndDistance=previousEnd;RenderSettings.fogMode=previousFogMode;
            RenderSettings.ambientMode=previousAmbientMode;RenderSettings.ambientSkyColor=previousSkyColor;
            RenderSettings.ambientEquatorColor=previousEquator;RenderSettings.ambientGroundColor=previousGround;captured=false;
        }
    }
}
