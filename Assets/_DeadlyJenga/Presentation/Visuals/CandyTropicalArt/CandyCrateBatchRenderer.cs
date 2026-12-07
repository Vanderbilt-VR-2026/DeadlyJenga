using Unity.Profiling;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using DeadlyJenga.Core;
#endif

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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            public int nearSample = -1;
            public Matrix4x4 nearMatrix;
            public int nearSubmitted = -1;
#endif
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
        void Awake()
        {
            supported = SystemInfo.supportsInstancing;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = System.Environment.GetCommandLineArgs();
            profileNear = System.Array.IndexOf(args, "--dj-walled-near-profile") >= 0;
            tryNear = profileNear && System.Array.IndexOf(args, "--dj-walled-near-batch") >= 0;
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (profileNear) ProfileWalledNear();
#endif
        }
        void OnDisable()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            RestoreNear();
#endif
            foreach(var entry in visuals.Values)if(entry.renderer){entry.renderer.forceRenderingOff=false;entry.hidden=false;}
        }
        void OnDestroy(){if(instance==this)instance=null;}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        const string CandyShader = "Candy Tropical/Molded Plastic";
        struct NearInstance
        {
            public Matrix4x4 objectToWorld;
            public Matrix4x4 prevObjectToWorld;
        }

        sealed class NearBatch
        {
            public RenderParams parameters;
            public Mesh mesh;
            public readonly List<Entry> entries = new();
        }

        readonly Dictionary<(Mesh, Material, int, uint, ShadowCastingMode, bool, MotionVectorGenerationMode,
            LightProbeUsage, ReflectionProbeUsage, int), NearBatch> nearGroups = new();
        readonly List<NearBatch> nearPool = new();
        readonly NearInstance[] nearMatrices = new NearInstance[256];
        readonly List<Material> nearMaterials = new(2);
        readonly List<Entry> nearSuppressed = new();
        bool profileNear, tryNear;
        public static (int frame, int eligible, int submitted, int draws, int blockers) LastWalledNearFrame { get; private set; }
            = (-1, -1, -1, -1, -1);

        void ProfileWalledNear()
        {
            var session = Services.Session;
            if (MatchChoices.MapId != "mode-walled-castle" || gameObject.scene.name != "Game" || session == null ||
                session.IsVR || !supported)
            {
                RestoreNear();
                return;
            }

            int frame = Time.frameCount;
            int blockers = LightmapSettings.lightProbes && LightmapSettings.lightProbes.count > 0 ? 1 : 0;
            if (FindAnyObjectByType<ReflectionProbe>()) blockers |= 2;
            if (blockers != 0)
            {
                RestoreNear();
                LastWalledNearFrame = (frame, 0, 0, 0, blockers);
                return;
            }

            nearGroups.Clear();
            int eligible = 0, submitted = 0, draws = 0;
            foreach (var entry in visuals.Values)
            {
                var renderer = entry.renderer;
                var mesh = entry.visual.Mesh;
                if (!entry.visual.UsesGeneratedNearMesh || !mesh || mesh.subMeshCount != 1 || !renderer.enabled ||
                    !renderer.gameObject.activeInHierarchy || renderer.HasPropertyBlock() || renderer.probeAnchor ||
                    (renderer.forceRenderingOff && !entry.hidden && entry.nearSubmitted != frame - 1) ||
                    renderer.lightProbeProxyVolumeOverride || renderer.additionalVertexStreams ||
                    renderer.lightProbeUsage != LightProbeUsage.BlendProbes ||
                    renderer.reflectionProbeUsage != ReflectionProbeUsage.BlendProbes ||
                    renderer.staticShadowCaster || renderer.isPartOfStaticBatch ||
                    renderer.lightmapIndex is >= 0 and < 0xfffe || renderer.realtimeLightmapIndex is >= 0 and < 0xfffe)
                    continue;
                renderer.GetSharedMaterials(nearMaterials);
                if (nearMaterials.Count != 1) continue;
                var material = nearMaterials[0];
                if (!material || !material.enableInstancing || material.shader.name != CandyShader || material.renderQueue > 2500) continue;

                var matrix = renderer.localToWorldMatrix;
                bool stationary = entry.nearSample == frame - 1 && entry.nearMatrix.Equals(matrix);
                entry.nearSample = frame;
                entry.nearMatrix = matrix;
                if (!stationary) continue;
                eligible++;
                if (!tryNear) continue;
                var key = (mesh, material, renderer.gameObject.layer, renderer.renderingLayerMask, renderer.shadowCastingMode,
                    renderer.receiveShadows, renderer.motionVectorGenerationMode, renderer.lightProbeUsage,
                    renderer.reflectionProbeUsage, renderer.rendererPriority);
                if (!nearGroups.TryGetValue(key, out var group))
                {
                    int index = nearGroups.Count;
                    if (index == nearPool.Count) nearPool.Add(new NearBatch());
                    group = nearPool[index];
                    group.entries.Clear();
                    group.mesh = mesh;
                    group.parameters = new RenderParams(material)
                    {
                        layer = key.layer, renderingLayerMask = key.renderingLayerMask, shadowCastingMode = key.shadowCastingMode,
                        receiveShadows = key.receiveShadows, motionVectorMode = key.motionVectorGenerationMode,
                        lightProbeUsage = key.lightProbeUsage, reflectionProbeUsage = key.reflectionProbeUsage,
                        rendererPriority = key.rendererPriority
                    };
                    nearGroups.Add(key, group);
                }
                group.entries.Add(entry);
            }

            foreach (var group in nearGroups.Values)
            {
                if (group.entries.Count < 2) continue;
                for (int start = 0; start < group.entries.Count; start += nearMatrices.Length)
                {
                    int count = Mathf.Min(nearMatrices.Length, group.entries.Count - start);
                    for (int i = 0; i < count; i++)
                    {
                        var matrix = group.entries[start + i].nearMatrix;
                        nearMatrices[i] = new NearInstance { objectToWorld = matrix, prevObjectToWorld = matrix };
                    }
                    try
                    {
                        Graphics.RenderMeshInstanced(group.parameters, group.mesh, 0, nearMatrices, count);
                    }
                    catch (System.InvalidOperationException error)
                    {
                        tryNear = false;
                        RestoreNear();
                        LastWalledNearFrame = (frame, eligible, submitted, draws, 4);
                        Debug.LogWarning("Walled Castle near crate test reverted to original renderers: " + error.Message);
                        return;
                    }
                    for (int i = 0; i < count; i++)
                    {
                        var entry = group.entries[start + i];
                        if (entry.nearSubmitted != frame - 1)
                        {
                            entry.renderer.forceRenderingOff = true;
                            nearSuppressed.Add(entry);
                        }
                        entry.nearSubmitted = frame;
                    }
                    submitted += count;
                    draws++;
                }
            }
            for (int i = nearSuppressed.Count - 1; i >= 0; i--)
            {
                var entry = nearSuppressed[i];
                if (entry.nearSubmitted == frame) continue;
                if (entry.renderer && !entry.hidden) entry.renderer.forceRenderingOff = false;
                entry.nearSubmitted = -1;
                nearSuppressed.RemoveAt(i);
            }
            LastWalledNearFrame = (frame, eligible, submitted, draws, blockers);
        }

        void RestoreNear()
        {
            foreach (var entry in nearSuppressed)
            {
                if (entry.renderer && !entry.hidden) entry.renderer.forceRenderingOff = false;
                entry.nearSubmitted = -1;
            }
            nearSuppressed.Clear();
        }
#endif
    }
}
