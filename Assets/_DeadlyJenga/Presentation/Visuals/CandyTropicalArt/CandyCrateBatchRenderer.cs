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
            public void Flush()
            {
                if(count==0)return;
                if(mesh&&parameters.material)Graphics.RenderMeshInstanced(parameters,mesh,0,matrices,count);
                count=0;
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRuntime() { instance=null; }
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

        internal static void Invalidate(CandyCrateVisual visual)
        {
            if (!visual || !instance || !instance.visuals.TryGetValue(visual, out var entry)) return;
            entry.batch = null;
            entry.refreshAt = 0;
            if (!entry.hidden) return;
            entry.renderer.forceRenderingOff = false;
            entry.hidden = false;
        }
        void Awake(){supported=SystemInfo.supportsInstancing;}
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
                group.matrices[group.count++]=entry.matrix;
                if(group.count==group.matrices.Length)group.Flush();
            }
            foreach(var group in batches.Values)group.Flush();
        }
        void OnDisable()
        {foreach(var entry in visuals.Values)if(entry.renderer){entry.renderer.forceRenderingOff=false;entry.hidden=false;}}
        void OnDestroy(){if(instance==this)instance=null;}
    }
}
