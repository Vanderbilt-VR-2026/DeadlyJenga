using Unity.Profiling;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // Batch distant artwork only. Every block keeps its own dynamic body and collider.
    [DefaultExecutionOrder(500)]
    public sealed class CandyCrateBatchRenderer : MonoBehaviour
    {
        static readonly ProfilerMarker DJCrateBatchesMarker = new ProfilerMarker("DJ.CrateBatches");
        static CandyCrateBatchRenderer instance;
        readonly Dictionary<CandyCrateVisual, Entry> visuals = new Dictionary<CandyCrateVisual, Entry>();
        bool supported;
        sealed class Entry
        {
            public CandyCrateVisual visual;
            public MeshRenderer renderer;
            public Batch batch;
            public float refreshAt;
            public float refreshStagger;
            public float visualRefreshAt;
            public bool hidden;
            public Transform transform;
            public Matrix4x4 matrix;
            public bool hasMatrix;
        }
        readonly Dictionary<(Mesh, Material, int, ShadowCastingMode, bool, uint), Batch> batches =
            new Dictionary<(Mesh, Material, int, ShadowCastingMode, bool, uint), Batch>();
        sealed class Batch
        {
            public Mesh mesh;
            public RenderParams parameters;
            public readonly Matrix4x4[] matrices = new Matrix4x4[256];
            public int count;
            public int Flush()
            {
                if(count==0)return 0;
                int submitted=0;
                if(mesh&&parameters.material)
                {
                    Graphics.RenderMeshInstanced(parameters,mesh,0,matrices,count);
                    submitted=count;
                }
                count=0;
                return submitted;
            }
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        const float ProfileCellSize = 24f;
        readonly Dictionary<(Batch materialGroup, Vector3Int cell), Batch> spatialBatches = new();
        readonly List<Batch> spatialPool = new();
        bool profileBatches, profileSpatial;
        int profileDraws, profileInstances;

        public static (int frame, int draws, int instances) LastProfiledBatchFrame { get; private set; } = (-1, -1, -1);

        Batch SpatialBatch(Batch original, Matrix4x4 matrix)
        {
            var cell = new Vector3Int(Mathf.FloorToInt(matrix.m03 / ProfileCellSize),
                Mathf.FloorToInt(matrix.m13 / ProfileCellSize), Mathf.FloorToInt(matrix.m23 / ProfileCellSize));
            var key = (original, cell);
            if (spatialBatches.TryGetValue(key, out var group)) return group;
            int index = spatialBatches.Count;
            if (index == spatialPool.Count) spatialPool.Add(new Batch());
            group = spatialPool[index];
            group.mesh = original.mesh;
            group.parameters = original.parameters;
            spatialBatches.Add(key, group);
            return group;
        }

        void RecordSubmission(int count)
        {
            if (!profileBatches || count == 0) return;
            profileDraws++;
            profileInstances += count;
        }
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRuntime()
        {
            instance = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LastProfiledBatchFrame = (-1, -1, -1);
#endif
        }
        internal static void Register(CandyCrateVisual visual)
        {
            if(!instance)
            {
                var go=new GameObject("Candy crate artwork batches");
                go.hideFlags=HideFlags.DontSave;
                instance=go.AddComponent<CandyCrateBatchRenderer>();
                go.AddComponent<CandyCrateVisualUpdates>();
            }
            var renderer=visual.Renderer;
            instance.visuals[visual]=new Entry
            {
                visual=visual, renderer=renderer, transform=renderer.transform,
                refreshStagger=(visual.GetInstanceID()&31)*.004f
            };
        }
        internal static void Unregister(CandyCrateVisual visual)
        {if(instance)instance.visuals.Remove(visual);}
        internal static void RefreshVisuals(float now)
        {
            if (!instance) return;
            foreach (var entry in instance.visuals.Values)
            {
                if (now < entry.visualRefreshAt) continue;
                entry.visualRefreshAt = now + .22f + entry.refreshStagger;
                entry.visual.RefreshScheduled(now);
            }
        }
        void Awake()
        {
            supported = SystemInfo.supportsInstancing;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = System.Environment.GetCommandLineArgs();
            profileBatches = System.Array.IndexOf(args, "--dj-crate-batch-profile") >= 0;
            profileSpatial = profileBatches && System.Array.IndexOf(args, "--dj-crate-batch-spatial") >= 0;
#endif
        }
        void Refresh(Entry entry)
        {
            entry.batch=null;
            var visual=entry.visual;
            // Property blocks (for example ice tint) and custom artwork retain ordinary rendering.
            if(!supported||!visual.Distant)return;
            var mesh=visual.Mesh;
            if(!mesh||mesh.subMeshCount!=1)return;
            var renderer=entry.renderer;
            var material=renderer.sharedMaterial;
            if(!material||!material.enableInstancing||renderer.HasPropertyBlock())return;
            var key=(mesh,material,renderer.gameObject.layer,renderer.shadowCastingMode,renderer.receiveShadows,renderer.renderingLayerMask);
            if(!batches.TryGetValue(key,out var group))
            {
                group=new Batch{mesh=mesh,parameters=new RenderParams(material)
                {
                    layer=renderer.gameObject.layer,shadowCastingMode=renderer.shadowCastingMode,
                    receiveShadows=renderer.receiveShadows,renderingLayerMask=renderer.renderingLayerMask,
                    lightProbeUsage=LightProbeUsage.BlendProbes
                }};
                batches.Add(key,group);
            }
            entry.batch=group;
        }
        void LateUpdate()
        {
            using var measurement = DJCrateBatchesMarker.Auto();
            float now=Time.unscaledTime;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            profileDraws = profileInstances = 0;
#endif
            foreach(var entry in visuals.Values)
            {
                if(now>=entry.refreshAt)
                {
                    Refresh(entry);
                    entry.refreshAt=now+.22f+entry.refreshStagger;
                }
                bool batch=entry.batch!=null&&entry.renderer.enabled&&entry.visual.Distant;
                if(entry.hidden!=batch){entry.renderer.forceRenderingOff=batch;entry.hidden=batch;}
                if(!batch)continue;
                var group=entry.batch;
                if(!entry.hasMatrix||entry.transform.hasChanged)
                {
                    entry.matrix=entry.renderer.localToWorldMatrix;entry.hasMatrix=true;
                    entry.transform.hasChanged=false;
                }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (profileSpatial) group = SpatialBatch(group, entry.matrix);
#endif
                group.matrices[group.count++]=entry.matrix;
                if (group.count == group.matrices.Length) Submit(group);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (profileSpatial)
            {
                // Unity culls each cell's combined bounds, including off-camera shadow work.
                foreach (var group in spatialBatches.Values) Submit(group);
                spatialBatches.Clear();
            }
            else
#endif
            {
                foreach (var group in batches.Values) Submit(group);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (profileBatches) LastProfiledBatchFrame = (Time.frameCount, profileDraws, profileInstances);
#endif
        }
        void Submit(Batch group)
        {
            int count = group.Flush();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            RecordSubmission(count);
#endif
        }
        void OnDisable()
        {foreach(var entry in visuals.Values)if(entry.renderer){entry.renderer.forceRenderingOff=false;entry.hidden=false;}}
        void OnDestroy(){if(instance==this)instance=null;}
    }
}
