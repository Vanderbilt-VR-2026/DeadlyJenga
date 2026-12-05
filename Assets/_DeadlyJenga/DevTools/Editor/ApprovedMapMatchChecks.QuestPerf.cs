using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q100: Gingerbread Kingdom lagged whenever the town was in view and froze when
    // things broke. Desktop proxy only (not Quest numbers): render load counted from the camera
    // frustum (draws = visible submeshes, plus a real camera render for Unity's own counters),
    // per-step physics and script time from profiler markers during an Earthquake and a Tornado,
    // the slowest frame's contents, and managed allocations. Compared against Cargo and Pileup.
    public static partial class ApprovedMapMatchChecks
    {
        public static void RunQuestPerf() =>
            Start("mode-gingerbread-kingdom::quest-perf", "castle::quest-perf", "block-spires::quest-perf");

        const float PerfDisasterSeconds = 8;

        static IEnumerator MeasureQuestPerf(CastlePlaySession session, string mapId, Camera view, Vector3 feet)
        {
            yield return Wait(3);
            var world = Services.World;
            var resting = Object.FindFirstObjectByType<DeadlyJenga.CandyArt.KingdomRestingBatches>();
            float wallLimit = Time.realtimeSinceStartup + 60;
            while (resting && !resting.BuildComplete && Time.realtimeSinceStartup < wallLimit) yield return null;
            if (resting) Note($"PERF {mapId} resting batches={resting.BatchCount} sources={resting.SourceCount} hiddenRenderers={resting.HiddenRenderers} " +
                $"detached={resting.DetachedSources} complete={resting.BuildComplete}");
            int pieces = world.Blocks.Count(b => b);
            int colliders = world.Blocks.Where(b => b).Sum(b => b.GetComponentsInChildren<Collider>().Length);
            int joints = world.Blocks.Where(b => b).Sum(b => b.GetComponents<Joint>().Length);
            Note($"PERF {mapId} bodies={pieces} colliders={colliders} joints={joints} " +
                 $"solver={world.Blocks.FirstOrDefault(b => b)?.solverIterations}/{world.Blocks.FirstOrDefault(b => b)?.solverVelocityIterations} " +
                 $"fixedDt={Time.fixedDeltaTime:F3} maxDt={Time.maximumDeltaTime:F3} structureBatchDraws={DeadlyJenga.CandyArt.StructuralMeshBatches.DrawCalls}");

            // Render load: from the survivor's eye toward the map centre (the spawn view) and away from it.
            var eye = feet + Vector3.up * 1.6f;
            var toward = Vector3.ProjectOnPlane(world.Center - eye, Vector3.up);
            if (toward.sqrMagnitude < .01f) toward = Vector3.forward;
            yield return RenderLoad(mapId, "spawn-view", view, eye, Quaternion.LookRotation(toward.normalized));
            yield return RenderLoad(mapId, "look-away", view, eye, Quaternion.LookRotation(-toward.normalized));
            if (resting)
            {
                // The same spawn view drawn piece by piece (the pre-fix draw path), then batching is restored.
                DeadlyJenga.CandyArt.KingdomRestingBatches.Enabled = false;
                yield return null; yield return null;
                yield return RenderLoad(mapId, "spawn-view-unbatched", view, eye, Quaternion.LookRotation(toward.normalized));
                DeadlyJenga.CandyArt.KingdomRestingBatches.Enabled = true;
                yield return null; yield return null;
                wallLimit = Time.realtimeSinceStartup + 60;
                while (!resting.BuildComplete && Time.realtimeSinceStartup < wallLimit) yield return null;
                Note($"PERF {mapId} resting batches rebuilt={resting.BuildComplete} batches={resting.BatchCount}");
            }
            var overview = world.Center + Vector3.up * Mathf.Max(8, world.TopHeight * .5f) - toward.normalized * world.Radius * 1.2f;
            yield return RenderLoad(mapId, "overview", view, overview, Quaternion.LookRotation(world.Center - overview));

            yield return StepCost(mapId, "idle", null, 0);
            foreach (var id in new[] { "Earthquake", "Tornado" })
            {
                var prefab = DemoDisasters.Prefabs.FirstOrDefault(p => p && p.name == id);
                if (!prefab) { Note($"PERF {mapId} {id} not offered"); continue; }
                session.ResetMap();
                yield return Wait(3.5f);
                yield return StepCost(mapId, id, prefab, 1);
                if (world is GingerbreadKingdom && GingerbreadKingdom.SettledSolverIterations > 0)
                {
                    // Same disaster with the old settled solver (16/6) for comparison.
                    int keep = GingerbreadKingdom.SettledSolverIterations;
                    GingerbreadKingdom.SettledSolverIterations = 0;
                    session.ResetMap();
                    yield return Wait(3.5f);
                    yield return StepCost(mapId, id + "-solver16", prefab, 1);
                    GingerbreadKingdom.SettledSolverIterations = keep;
                }
            }
            DemoDisasters.StopAll(session);
            session.ResetMap();
            yield return Wait(2);
        }

        static IEnumerator RenderLoad(string mapId, string view, Camera source, Vector3 eye, Quaternion look)
        {
            if (!source) { Note($"RENDER {mapId} {view} no survivor camera"); yield break; }
            var go = new GameObject("Perf camera");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(source);
            cam.enabled = false;
            go.transform.SetPositionAndRotation(eye, look);
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            float shadowDistance = 50;
            var pipeline = GraphicsSettings.currentRenderPipeline;
            if (pipeline && pipeline.GetType().GetProperty("shadowDistance") is { } property) shadowDistance = (float)property.GetValue(pipeline);
            int renderers = 0, draws = 0, transparent = 0, transparentDraws = 0, shadowDraws = 0, particles = 0, lights = 0, lightsInView = 0;
            long triangles = 0, transparentTriangles = 0;
            var materials = new HashSet<Material>();
            var shaders = new HashSet<Shader>();
            var heavy = new Dictionary<string, long>();
            float tanHalf = Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad);
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy || (cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                var bounds = r.bounds;
                if (!GeometryUtility.TestPlanesAABB(planes, bounds)) continue;
                float distance = Mathf.Max(.01f, Vector3.Distance(eye, bounds.center));
                var lod = r.GetComponentInParent<LODGroup>();
                if (lod && lod.enabled)
                {
                    var lods = lod.GetLODs();
                    float scale = Mathf.Max(lod.transform.lossyScale.x, lod.transform.lossyScale.y, lod.transform.lossyScale.z);
                    float height = lod.size * scale / (2 * distance * tanHalf) * QualitySettings.lodBias;
                    if (lods.Length > 0 && height < lods[lods.Length - 1].screenRelativeTransitionHeight) continue;
                }
                if (r is ParticleSystemRenderer)
                {
                    var system = r.GetComponent<ParticleSystem>();
                    if (system) particles += system.particleCount;
                    continue;
                }
                int tris = 0, subs = 0;
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter)) mesh = filter.sharedMesh;
                var shared = r.sharedMaterials;
                if (mesh)
                {
                    subs = Mathf.Min(mesh.subMeshCount, shared.Length);
                    for (int s = 0; s < subs; s++) tris += (int)(mesh.GetIndexCount(s) / 3);
                }
                else subs = shared.Length;
                renderers++;
                draws += subs;
                triangles += tris;
                bool clear = false;
                for (int s = 0; s < subs; s++)
                {
                    var m = shared[s];
                    if (!m) continue;
                    materials.Add(m);
                    if (m.shader) shaders.Add(m.shader);
                    if (m.renderQueue > 2500) { clear = true; transparentDraws++; }
                }
                if (clear) { transparent++; transparentTriangles += tris; }
                if (r.shadowCastingMode != ShadowCastingMode.Off && distance < shadowDistance) shadowDraws += subs;
                string group = r.transform.parent ? r.transform.parent.name : r.name;
                if (r.transform.parent && r.transform.parent.name == "Visual" && r.transform.parent.parent) group = r.transform.parent.parent.name;
                group = group.Split('|')[0].Trim();
                heavy.TryGetValue(group, out var sum);
                heavy[group] = sum + tris;
            }
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (!light.enabled || !light.gameObject.activeInHierarchy || light.type == LightType.Directional) continue;
                lights++;
                if (GeometryUtility.TestPlanesAABB(planes, new Bounds(light.transform.position, Vector3.one * light.range * 2))) lightsInView++;
            }

            // Unity's own counters from one real render of the same view (0 when the editor cannot render).
            var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            var drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            var tris2 = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var target = new RenderTexture(1440, 1584, 24);
            yield return null;
            double renderMs = -1;
            try
            {
                cam.targetTexture = target;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                cam.Render();
                renderMs = watch.Elapsed.TotalMilliseconds;
            }
            catch (Exception e) { Note($"RENDER {mapId} {view} camera render failed: {e.Message}"); }
            yield return null;
            Note($"RENDER {mapId} {view} est: renderers={renderers} draws={draws} materials={materials.Count} shaders={shaders.Count} " +
                 $"tris={triangles / 1000}k shadowCasterDraws={shadowDraws} (within {shadowDistance:F0}m) transparent={transparent} " +
                 $"transparentDraws={transparentDraws} transparentTris={transparentTriangles / 1000}k particles={particles} " +
                 $"pointSpotLights={lights} inView={lightsInView} | unity: setpass={setPass.LastValue} batches={batches.LastValue} " +
                 $"draws={drawCalls.LastValue} tris={tris2.LastValue / 1000}k cpuRender={renderMs:F1}ms");
            Note($"RENDER {mapId} {view} heaviest groups (k tris): " +
                 string.Join(", ", heavy.OrderByDescending(p => p.Value).Take(8).Select(p => $"{p.Key}={p.Value / 1000}")));
            setPass.Dispose(); batches.Dispose(); drawCalls.Dispose(); tris2.Dispose();
            cam.targetTexture = null;
            Object.Destroy(target);
            Object.Destroy(go);
        }

        // Frame, physics-step and script cost for a phase, plus what ran in the slowest profiled frame.
        static IEnumerator StepCost(string mapId, string phase, GameObject disaster, float multiplier)
        {
            var session = Services.Session as CastlePlaySession;
            var world = Services.World;
            var start = Snapshot(world);
            if (disaster)
            {
                var parameters = DemoDisasters.Parameters(disaster);
                var values = new float[parameters.Count];
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = parameters[i].initial;
                    if (parameters[i].id == "warning") values[i] = parameters[i].min;
                    if (parameters[i].id == "duration") values[i] = parameters[i].Clamp(PerfDisasterSeconds + 2);
                }
                MapDisasterProfile.ApplyForceScale(parameters, values);
                for (int i = 0; i < values.Length; i++)
                    if (parameters[i].id == "force") values[i] = parameters[i].Clamp(values[i] * multiplier);
                if (!Check(DemoDisasters.ExecuteForMode(session, disaster.name, values), $"{phase} starts for the perf sample")) yield break;
            }
            string[] markers =
            {
                "Physics.Simulate", "FixedBehaviourUpdate", "BehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
                "GC Allocated In Frame", "GC.Collect", "DJ.KingdomWindowBounce", "DJ.StructureBatches", "Physics.ProcessReports",
            };
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var available = new Dictionary<string, ProfilerRecorderDescription>();
            foreach (var handle in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(handle);
                if (!available.ContainsKey(d.Name)) available.Add(d.Name, d);
            }
            var recorders = markers.Select(name => available.TryGetValue(name, out var d)
                ? ProfilerRecorder.StartNew(d.Category, d.Name, 1) : default).ToArray();
            var sums = new double[markers.Length];
            var peaks = new double[markers.Length];
            long simulateCalls = 0;
            var frames = new List<double>();
            bool driver = ProfilerDriver.enabled, profileEditor = ProfilerDriver.profileEditor, profiler = UnityEngine.Profiling.Profiler.enabled;
            ProfilerDriver.profileEditor = false;
            ProfilerDriver.enabled = true;
            UnityEngine.Profiling.Profiler.enabled = true;
            int firstFrame = -1;
            double fixedStart = Time.fixedTimeAsDouble, last = Time.realtimeSinceStartupAsDouble, wallStart = last;
            int awakePeak = 0;
            yield return null;
            firstFrame = ProfilerDriver.lastFrameIndex;
            last = Time.realtimeSinceStartupAsDouble;
            float until = Time.time + PerfDisasterSeconds;
            try
            {
                while (Time.time < until && Time.realtimeSinceStartupAsDouble - wallStart < 90)
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    frames.Add((now - last) * 1000);
                    last = now;
                    for (int i = 0; i < recorders.Length; i++)
                    {
                        var r = recorders[i];
                        if (!r.Valid || r.Count == 0) continue;
                        var sample = r.GetSample(0);
                        double value = markers[i] == "GC Allocated In Frame" ? sample.Value : sample.Value * 1e-6;
                        sums[i] += value;
                        peaks[i] = Math.Max(peaks[i], value);
                        if (i == 0) simulateCalls += sample.Count;
                    }
                    if (frames.Count % 10 == 0)
                    {
                        int awake = 0;
                        foreach (var body in world.Blocks) if (body && !body.isKinematic && !body.IsSleeping()) awake++;
                        awakePeak = Mathf.Max(awakePeak, awake);
                    }
                }
            }
            finally { foreach (var r in recorders) r.Dispose(); }
            if (disaster) DemoDisasters.StopAll(session);
            int steps = Mathf.Max(1, Mathf.RoundToInt((float)((Time.fixedTimeAsDouble - fixedStart) / Time.fixedDeltaTime)));
            int n = Mathf.Max(1, frames.Count);
            var sorted = frames.OrderBy(f => f).ToList();
            double p95 = sorted.Count > 0 ? sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * .95f))] : 0;
            string Per(int i) => $"{sums[i] / n:F2}/{peaks[i]:F1}";
            Note($"STEP {mapId} {phase} frames={frames.Count} steps={steps} frame mean/p95/max={frames.DefaultIfEmpty().Average():F1}/{p95:F1}/{frames.DefaultIfEmpty().Max():F0}ms " +
                 $"physicsPerStep={sums[0] / steps:F2}ms (calls {simulateCalls}) fixedScriptsPerStep={sums[1] / steps:F2}ms " +
                 $"update={Per(2)} lateUpdate={Per(3)} gcAllocPerFrame={sums[4] / n / 1024:F0}KB (peak {peaks[4] / 1024:F0}KB) gcCollect={Per(5)} " +
                 $"windowBounce={Per(6)} structureBatches={Per(7)} processReports={Per(8)} awakePeak={awakePeak} moved>1m={MovedShare(start, 1):P0} (mean/peak ms per frame)");
            WorstFrame(mapId, phase, firstFrame);
            var batches = Object.FindFirstObjectByType<DeadlyJenga.CandyArt.KingdomRestingBatches>();
            if (batches) Note($"BATCH {mapId} {phase} detached={batches.DetachedSources}/{batches.SourceCount} batches={batches.BatchCount}");
            ProfilerDriver.enabled = driver;
            ProfilerDriver.profileEditor = profileEditor;
            UnityEngine.Profiling.Profiler.enabled = profiler;
            if (disaster) yield return Wait(2);
        }

        // The slowest profiled frame of the phase: its biggest items (main thread), and the top allocating scripts.
        static void WorstFrame(string mapId, string phase, int firstFrame)
        {
            int lastFrame = ProfilerDriver.lastFrameIndex;
            firstFrame = Mathf.Max(firstFrame, ProfilerDriver.firstFrameIndex);
            if (firstFrame < 0 || lastFrame < firstFrame) { Note($"WORST {mapId} {phase} no profiler frames"); return; }
            int worst = -1; float worstMs = 0;
            var gcByScript = new Dictionary<string, double>();
            int counted = 0;
            var children = new List<int>();
            for (int f = firstFrame; f <= lastFrame; f++)
            {
                using var view = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                    HierarchyFrameDataView.columnTotalTime, false);
                if (view == null || !view.valid) continue;
                counted++;
                if (view.frameTimeMs > worstMs) { worstMs = view.frameTimeMs; worst = f; }
                var stack = new Stack<(int id, int depth)>();
                stack.Push((view.GetRootItemID(), 0));
                while (stack.Count > 0)
                {
                    var (id, depth) = stack.Pop();
                    string name = view.GetItemName(id);
                    if (depth > 0 && (name.Contains("()") || name.StartsWith("Coroutine")))
                    {
                        float gc = view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnGcMemory);
                        if (gc > 0) { gcByScript.TryGetValue(name, out var g); gcByScript[name] = g + gc; }
                        continue;
                    }
                    if (depth > 12) continue;
                    children.Clear(); view.GetItemChildren(id, children);
                    foreach (var c in children) stack.Push((c, depth + 1));
                }
            }
            Note($"GC {mapId} {phase} top allocating scripts (KB per frame over {counted} frames): " +
                 string.Join(", ", gcByScript.OrderByDescending(p => p.Value).Take(8).Select(p => $"{p.Key}={p.Value / Mathf.Max(1, counted) / 1024:F1}")));
            if (worst < 0) return;
            using (var view = ProfilerDriver.GetHierarchyFrameDataView(worst, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                HierarchyFrameDataView.columnTotalTime, false))
            {
                var items = new List<(string name, float ms)>();
                var stack = new Stack<(int id, int depth)>();
                stack.Push((view.GetRootItemID(), 0));
                while (stack.Count > 0)
                {
                    var (id, depth) = stack.Pop();
                    if (depth > 0) items.Add((new string('>', depth - 1) + view.GetItemName(id), view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnTotalTime)));
                    if (depth >= 4) continue;
                    children.Clear(); view.GetItemChildren(id, children);
                    foreach (var c in children) stack.Push((c, depth + 1));
                }
                Note($"WORST {mapId} {phase} frame {worst} {worstMs:F0}ms: " +
                     string.Join(", ", items.Where(i => i.ms >= Mathf.Max(2, worstMs * .04f)).OrderByDescending(i => i.ms).Take(18).Select(i => $"{i.name}={i.ms:F0}")));
            }
        }
    }
}
