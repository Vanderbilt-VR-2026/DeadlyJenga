using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.World.Hazards;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q04: structural disasters should break non-Cargo maps up about as much as Cargo.
    // Each trial rebuilds the map, runs one disaster with its match settings for a fixed time,
    // lets the pieces settle, then counts how many map bodies moved more than a metre.
    public static partial class ApprovedMapMatchChecks
    {
        // Walled Castle is left out: its towers are being put to sleep at spawn by the perf lane.
        static readonly string[] CollapseMaps =
        {
            "castle", "block-spires", "tidal-circuit", "fossil-basin", "mode-tycoon",
            "mode-twin-caldera", "mode-gingerbread-kingdom", "mode-shrine-city",
        };
        static readonly string[] CollapseDisasters = { "Earthquake", "Tornado" };
        const float CollapseSeconds = 10, SettleSeconds = 2, MovedMetres = 1;
        // A non-Cargo map passes when it loses at least this share of what Cargo loses.
        const float ComparableShare = .6f;
        // ...and no single disaster may move more than this share of a map in one trial.
        const float FlattenedShare = .6f;
        // Maps whose profile sets a structural force (plus Cargo as the reference) for the final check.
        static readonly string[] TunedCollapseMaps = { "castle", "fossil-basin", "tidal-circuit", "mode-twin-caldera" };
        static float cargoWorst;

        public static void RunWaterparkCrumbleCheck() => Start("mode-tycoon::collapse-check");
        public static void RunRagnarokDistricts()
        {
            if (!UnityEditor.EditorApplication.ExecuteMenuItem("Tools/Deadly Jenga/Validate Disaster Setup"))
                throw new System.InvalidOperationException("Disaster setup validator is unavailable.");
            Start("mode-twin-caldera::ragnarok-districts");
        }

        static IEnumerator MeasureRagnarokDistricts(CastlePlaySession session)
        {
            var bodies = Snapshot(Services.World);
            var organ = bodies.Where(sample => sample.body.name.StartsWith("Organ pipe ", System.StringComparison.Ordinal)).ToArray();
            var obsidian = bodies.Where(sample => sample.body.name.StartsWith("Obsidian shard ", System.StringComparison.Ordinal) ||
                sample.body.name.StartsWith("Obsidian terrace ", System.StringComparison.Ordinal)).ToArray();
            if (!Check(organ.Length > 400 && obsidian.Length > 30, "Both imported rock districts are in the live map")) yield break;
            yield return Wait(5);
            Check(MovedShare(bodies, .25f) < .01f &&
                organ.Concat(obsidian).All(sample => (sample.body.position - sample.position).sqrMagnitude < .25f * .25f),
                "The original map and both imported districts stay put without an impact");

            var prefab = DemoDisasters.Prefabs.FirstOrDefault(item => item && item.name == "Earthquake");
            if (!Check(prefab, "Earthquake is offered on Ragnarok")) yield break;
            var parameters = DemoDisasters.Parameters(prefab);
            var values = parameters.Select(item => item.id == "warning" ? item.min :
                item.id == "duration" ? item.Clamp(12) : item.initial).ToArray();
            MapDisasterProfile.ApplyMatchTier(prefab, MapDisasterProfile.AutomaticTier, parameters, values);
            if (!Check(DemoDisasters.ExecuteForMode(session, prefab.name, values),
                    "The production Low Earthquake starts through the match hazard path")) yield break;
            yield return Wait(12);
            DemoDisasters.StopAll(session);
            yield return Wait(2);

            void Inspect(string label, (Rigidbody body, Vector3 position)[] district)
            {
                int moved = district.Count(sample => !sample.body || (sample.body.position - sample.position).sqrMagnitude >= 1);
                int released = district.Count(sample => sample.body && !sample.body.isKinematic);
                Check(moved >= Mathf.CeilToInt(district.Length * .08f),
                    $"{label} breaks apart under Low Earthquake with {moved}/{district.Length} pieces moving at least 1 m and {released} dynamic");
            }
            Inspect("Organ Pipes", organ);
            var crowns = organ.Where(sample => sample.body.name.EndsWith(" crown", System.StringComparison.Ordinal)).ToArray();
            if (Check(crowns.Length > 100, "The tall pipes have separate playable breakaway crowns"))
                Inspect("Organ Pipe crowns", crowns);
            Inspect("Obsidian Ridge", obsidian);
            float total = MovedShare(bodies, 1);
            Check(total < .6f, $"The trial leaves most of Ragnarok standing ({total:P1} moved)");
        }

        static IEnumerator CheckBlockCharSurfaces(CastlePlaySession session, string mapId, IWorldQuery world)
        {
            var shader = Resources.Load<Shader>("CandyScenery/CandyCharredBlock");
            if (!Check(shader && !ShaderUtil.ShaderHasError(shader), "charred surface shader compiles")) yield break;
            if (mapId == "castle")
            {
                var fire = DemoDisasters.Prefabs.FirstOrDefault(prefab => prefab && prefab.name == "Fire");
                if (Check(fire, "Cargo offers the production Fire disaster"))
                {
                    var parameters = DemoDisasters.Parameters(fire);
                    var settings = parameters.Select(option => option.id == "warning" ? option.min : option.initial).ToArray();
                    if (Check(DemoDisasters.ExecuteForMode(session, fire.name, settings), "production Fire starts in the live match"))
                    {
                        float deadline = Time.realtimeSinceStartup + 8f;
                        bool hot = false;
                        var surface = new MaterialPropertyBlock();
                        while (!hot && Time.realtimeSinceStartup < deadline)
                        {
                            yield return null;
                            foreach (var source in DisasterStates.Active)
                            {
                                var frame = source.Capture();
                                if (frame?.kind != "Fire" || frame.residualOnly || frame.burns == null) continue;
                                foreach (var burn in frame.burns)
                                {
                                    if (burn.flameRemaining <= 0 || burn.block < 0 || burn.block >= world.Blocks.Count) continue;
                                    var body = world.Blocks[burn.block];
                                    if (!body) continue;
                                    var root = body.GetComponent<IClimbable>()?.Visual;
                                    if (!root) root = body.transform;
                                    foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                                    {
                                        if (!renderer.enabled || !renderer.sharedMaterial || renderer.sharedMaterial.shader != shader) continue;
                                        renderer.GetPropertyBlock(surface, 0);
                                        hot |= surface.GetFloat("_Heat") >= .99f &&
                                            surface.GetFloat("_BurnAmount") > 0 && surface.GetFloat("_BurnAmount") < .95f;
                                    }
                                }
                            }
                        }
                        Check(hot, "actual ignitions put the hot-char surface on live Cargo blocks");
                        DemoDisasters.StopAll(session);
                        var hotScars = (world as Component)?.GetComponent<FireScars>();
                        if (hotScars) Object.Destroy(hotScars);
                        yield return null;
                        yield return null;
                    }
                }
            }

            var wet = Resources.Load<Shader>("CandyScenery/CandyWetSurface");
            var scars = FireScars.For(world);
            if (!Check(scars, "production fire aftermath attaches to this world")) yield break;
            var cases = new Dictionary<Renderer, Material[]>();
            int visibleBlocks = 0;
            for (int i = 0; i < world.Blocks.Count; i++)
            {
                var body = world.Blocks[i];
                if (!body || !body.gameObject.activeInHierarchy) continue;
                var root = body.GetComponent<IClimbable>()?.Visual;
                if (!root) root = body.transform;
                bool found = false;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                {
                    if (!renderer.enabled || (renderer is not MeshRenderer && renderer is not SkinnedMeshRenderer) ||
                        renderer.GetComponent<TextMesh>()) continue;
                    var materials = renderer.sharedMaterials;
                    if (!materials.Any(material => material && material.shader != wet)) continue;
                    cases[renderer] = materials;
                    found = true;
                }
                if (!found) continue;
                visibleBlocks++;
                scars.Scorch(i, 0);
            }

            yield return null;
            yield return null;
            int eligible = 0, coated = 0, incomplete = 0, wetOverlays = 0, keptWetOverlays = 0;
            var bad = new HashSet<string>();
            var properties = new MaterialPropertyBlock();
            foreach (var pair in cases)
            {
                var renderer = pair.Key;
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var materials = renderer.sharedMaterials;
                var mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh :
                    renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                if (mesh && materials.Length < mesh.subMeshCount)
                {
                    incomplete++;
                    bad.Add(renderer.name + " missing a live submesh material slot");
                }
                foreach (var source in pair.Value)
                    if (source && source.shader == wet)
                    {
                        wetOverlays++;
                        if (materials.Contains(source)) keptWetOverlays++;
                    }
                for (int i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (!material || material.shader == wet) continue;
                    eligible++;
                    if (material.shader == shader)
                    {
                        renderer.GetPropertyBlock(properties, i);
                        if (properties.GetFloat("_BurnAmount") >= .99f && properties.GetFloat("_Heat") == 0f)
                        {
                            coated++;
                            continue;
                        }
                    }
                    bad.Add(material.shader.name + " / " + renderer.name);
                }
            }
            Check(visibleBlocks > 0 && eligible > 0 && coated == eligible && incomplete == 0,
                $"all {eligible} visible block-material slots on {visibleBlocks} blocks reach cold char ({coated} coated); " +
                $"uncovered: {string.Join(", ", bad.Take(12))}");
            Check(wetOverlays == keptWetOverlays, $"all {wetOverlays} wet overlays retain their original material");
            Note("source shaders: " + string.Join(", ", cases.Values.SelectMany(items => items)
                .Where(material => material).Select(material => material.shader.name).Distinct().OrderBy(name => name)));

            if (mapId == "block-spires" && Camera.main)
            {
                var crate = cases.Keys.Select(renderer => renderer.GetComponent<CandyCrateVisual>())
                    .FirstOrDefault(visual => visual && visual.GetComponent<MeshFilter>().sharedMesh.subMeshCount == 3);
                if (Check(crate, "Pileup has a live three-slot detail crate"))
                {
                    var eye = Camera.main.transform;
                    var before = new Pose(eye.position, eye.rotation);
                    var mesh = crate.GetComponent<MeshFilter>();
                    var renderer = crate.GetComponent<Renderer>();
                    try
                    {
                        eye.position = crate.transform.position + Vector3.up * 500;
                        crate.Refresh();
                        Check(mesh.sharedMesh.subMeshCount == 1 && renderer.sharedMaterials.Length == 1 &&
                            renderer.sharedMaterial.shader == shader, "near-to-far LOD immediately chars its one live slot");
                        eye.position = crate.transform.position + Vector3.up * 2;
                        crate.Refresh();
                        Check(mesh.sharedMesh.subMeshCount == 3 && renderer.sharedMaterials.Length == 3 &&
                            renderer.sharedMaterials.All(material => material && material.shader == shader),
                            "far-to-near LOD immediately chars all three live slots");
                    }
                    finally { eye.SetPositionAndRotation(before.position, before.rotation); }
                    yield return null;
                    yield return null;
                    Check(renderer.sharedMaterials.All(material => material && material.shader == shader),
                        "the ongoing burn reapplies on every slot after the LOD swap");
                }
            }

            var sample = cases.Keys.Where(renderer => renderer && renderer.enabled && !renderer.forceRenderingOff &&
                renderer.gameObject.activeInHierarchy && renderer.sharedMaterials.Any(material => material && material.shader == shader))
                .OrderBy(renderer => renderer is MeshRenderer mesh && mesh.TryGetComponent<MeshFilter>(out var filter) &&
                    filter.sharedMesh && filter.sharedMesh.subMeshCount == 1 ? 1 : 0)
                .ThenByDescending(renderer => renderer.bounds.size.sqrMagnitude).FirstOrDefault();
            if (Check(sample, "a visible charred renderer is available for a pixel witness")) Check(CaptureColdChar(mapId, sample), "rendered cold char is dark and textured with no pale panels");

            Object.Destroy(scars);
            yield return null;
            yield return null;
            int stillCharred = cases.Keys.Count(renderer => renderer &&
                renderer.sharedMaterials.Any(material => material && material.shader == shader));
            Check(stillCharred == 0, $"surface cleanup leaves no charred material slots ({stillCharred} remain)");
        }

        static bool CaptureColdChar(string mapId, Renderer renderer)
        {
            const int Layer = 31;
            const int Size = 320;
            var view = new GameObject("Char surface evidence").AddComponent<Camera>();
            view.enabled = false;
            view.cullingMask = 1 << Layer;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.green;
            view.orthographic = true;
            var bounds = renderer.bounds;
            float radius = Mathf.Max(.4f, bounds.extents.magnitude);
            view.orthographicSize = radius * 1.18f;
            view.transform.position = bounds.center + new Vector3(1, .65f, -1).normalized * (radius * 3 + 1);
            view.transform.LookAt(bounds.center);
            view.farClipPlane = radius * 6 + 5;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(Size, Size, 24);
            var pixels = new Texture2D(Size, Size, TextureFormat.RGB24, false);
            int originalLayer = renderer.gameObject.layer;
            try
            {
                renderer.gameObject.layer = Layer;
                view.targetTexture = target;
                view.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(ProjectPath.Report("BlockChar-" + mapId + ".png"), pixels.EncodeToPNG());
                var texels = pixels.GetPixels32().Where(color => color.g < color.r + 60).ToArray();
                int pale = texels.Count(color => Mathf.Min(color.r, Mathf.Min(color.g, color.b)) >= 181);
                int darkest = texels.Length == 0 ? 0 : texels.Min(color => color.r);
                int brightest = texels.Length == 0 ? 0 : texels.Max(color => color.r);
                Note($"cold char render {renderer.name}: {texels.Length} subject pixels, {pale} pale, red range {darkest}-{brightest}");
                return texels.Length >= 160 && pale <= texels.Length * .01f && brightest - darkest >= 8;
            }
            finally
            {
                renderer.gameObject.layer = originalLayer;
                RenderTexture.active = previous;
                view.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(view.gameObject);
                Object.Destroy(pixels);
            }
        }

        static IEnumerator MeasureCollapse(CastlePlaySession session, string mapId, float[] multipliers, bool assert)
        {
            bool checkWaterpark = assert && mapId == "mode-tycoon";
            Note($"map force scale={MapDisasterProfile.ForceScale():F2}");
            // Stability: the untouched map should stand still.
            var idle = Snapshot(Services.World);
            yield return Wait(2);
            float drift = MovedShare(idle, .25f);
            Note($"COLLAPSE {mapId} idle drift={drift:P1} bodies={idle.Count}");
            Check(checkWaterpark ? idle.Count > 0 && drift == 0 : drift < .03f,
                $"map stands still without a disaster ({drift:P1} moved)");
            // Held structures: nothing may hang in the air, and blocks must react at once.
            bool held = Structures().Any();
            if (checkWaterpark) Check(held, "Waterpark has its held module structure before either hazard");
            int idleFloating = held ? FloatingBlocks() : 0;
            if (held)
            {
                Note($"COLLAPSE {mapId} idle floating={idleFloating}");
                if (HeldStacks(mapId)) Check(idleFloating == 0, $"no held block hangs in the air at rest ({idleFloating})");
                yield return MeasureReleaseLatency(mapId);
                yield return MeasurePushResponse(mapId);
            }

            // The most destructive structural disaster per map is compared, since a tornado's route is random.
            float worst = 0;
            foreach (var id in CollapseDisasters)
            {
                var prefab = DemoDisasters.Prefabs.FirstOrDefault(p => p && p.name == id);
                if (!prefab)
                {
                    if (checkWaterpark) Check(false, $"{id} is offered in Waterpark");
                    else Note($"{id} is not offered on this map");
                    continue;
                }
                // Measuring: Earthquake at half and full force, Tornado at full force.
                foreach (float multiplier in assert ? multipliers : id == "Earthquake" ? new[] { .5f, 1f } : new[] { 1f })
                {
                    session.ResetMap();
                    yield return Wait(1.5f);
                    var world = Services.World;
                    var parameters = DemoDisasters.Parameters(prefab);
                    var values = new float[parameters.Count];
                    for (int i = 0; i < values.Length; i++)
                    {
                        values[i] = parameters[i].initial;
                        if (parameters[i].id == "warning") values[i] = parameters[i].min;
                        if (parameters[i].id == "duration") values[i] = parameters[i].Clamp(CollapseSeconds);
                    }
                    MapDisasterProfile.ApplyForceScale(parameters, values);
                    float force = 0;
                    for (int i = 0; i < values.Length; i++)
                        if (parameters[i].id == "force") force = values[i] = parameters[i].Clamp(values[i] * multiplier);

                    var start = Snapshot(world);
                    float wall = Time.realtimeSinceStartup;
                    if (!Check(DemoDisasters.ExecuteForMode(session, id, values), $"{id} x{multiplier} starts")) continue;
                    var cost = new CollapseCost();
                    float trialEnd = Time.time + CollapseSeconds;
                    yield return SampleCost(world, CollapseSeconds, cost);
                    if (checkWaterpark) Check(Time.time >= trialEnd, $"{id} samples the full Waterpark trial");
                    DemoDisasters.StopAll(session);
                    yield return Wait(SettleSeconds);
                    float moved = MovedShare(start, MovedMetres);
                    wall = Time.realtimeSinceStartup - wall;
                    Note($"COLLAPSE {mapId} {id} x{multiplier} force={force:F1} bodies={start.Count} moved={moved:P1} " +
                         $"wall={wall:F1}s for {CollapseSeconds + SettleSeconds}s{MagnetNote()}");
                    Note($"COST {mapId} {id} x{multiplier} {cost}");
                    if (held)
                    {
                        int floating = FloatingBlocks();
                        Note($"COLLAPSE {mapId} {id} x{multiplier} floating={floating} (idle {idleFloating})");
                        if (HeldStacks(mapId)) Check(floating == 0, $"no held block is left hanging after the {id} ({floating})");
                    }
                    if (multiplier == 1) worst = Mathf.Max(worst, moved);
                    if (checkWaterpark && id == "Tornado" && multiplier == 1)
                        Check(moved >= .15f && moved <= .30f, $"standard Tornado moves 15 to 30% of Waterpark ({moved:P1})");
                    else if (assert && multiplier == 1)
                        Check(moved <= FlattenedShare, $"one {id} does not flatten the map ({moved:P1} moved)");
                }
            }
            if (mapId == "mode-twin-caldera")
                Check(worst >= .15f && worst <= .30f, $"Q96: one structural disaster moves 15-30% of Ragnarok ({worst:P1})");
            if (mapId == "castle") cargoWorst = worst;
            else if (assert && !checkWaterpark)
                Check(worst >= cargoWorst * ComparableShare,
                    $"the strongest structural disaster breaks up this map comparably to Cargo ({worst:P1} vs Cargo {cargoWorst:P1})");
        }

        // Where a disaster trial's frame time goes (Physics.Simulate, scripts, the magnet code) and how many bodies are awake.
        sealed class CollapseCost
        {
            public int frames;
            public double frameMs, maxFrameMs, physicsMs, fixedScriptMs, recomputeMs, releaseMs;
            public int peakAwake;
            public override string ToString()
            {
                int n = Mathf.Max(1, frames);
                return $"frames={frames} frame={frameMs / n:F1}ms max={maxFrameMs:F0}ms physics={physicsMs / n:F1}ms " +
                       $"fixedScripts={fixedScriptMs / n:F1}ms magnetRecompute={recomputeMs / n:F2}ms magnetRelease={releaseMs / n:F2}ms " +
                       $"peakAwake={peakAwake}";
            }
        }

        static IEnumerator SampleCost(IWorldQuery world, float seconds, CollapseCost cost)
        {
            var physics = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Simulate");
            var scripts = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "FixedBehaviourUpdate");
            var recompute = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "DJ.Magnet.Recompute");
            var release = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "DJ.Magnet.Release");
            float until = Time.time + seconds, deadline = Time.realtimeSinceStartup + 120, last = Time.realtimeSinceStartup;
            try
            {
                while (Time.time < until && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    float now = Time.realtimeSinceStartup;
                    double ms = (now - last) * 1000; last = now;
                    cost.frames++;
                    cost.frameMs += ms;
                    if (ms > cost.maxFrameMs) cost.maxFrameMs = ms;
                    cost.physicsMs += physics.LastValue * 1e-6;
                    cost.fixedScriptMs += scripts.LastValue * 1e-6;
                    cost.recomputeMs += recompute.LastValue * 1e-6;
                    cost.releaseMs += release.LastValue * 1e-6;
                    if (cost.frames % 15 == 0)
                    {
                        int awake = 0;
                        foreach (var body in world.Blocks)
                            if (body && !body.isKinematic && !body.IsSleeping()) awake++;
                        if (awake > cost.peakAwake) cost.peakAwake = awake;
                    }
                }
            }
            finally { physics.Dispose(); scripts.Dispose(); recompute.Dispose(); release.Dispose(); }
        }

        // Maps whose held blocks rest only on what is under them, so none may hang in the air.
        static bool HeldStacks(string mapId) => mapId == "block-spires" || mapId == "mode-twin-caldera";

        static IEnumerable<MagneticStructure> Structures() =>
            Object.FindObjectsByType<MagneticStructure>(FindObjectsSortMode.None).Where(s => s && s.Blocks.Count > 0);

        static readonly Collider[] beneath = new Collider[16];
        static int BlockMask => ~((1 << Layers.Survivor) | (1 << Layers.Surface));

        // The held block resting on top of `block`, if any (within 5 cm).
        static MagneticBlock Below(MagneticBlock block)
        {
            var box = block.GetComponent<BoxCollider>();
            if (!box || !box.enabled) return BelowShape(block);
            var bounds = box.bounds;
            var centre = new Vector3(bounds.center.x, bounds.min.y - .025f, bounds.center.z);
            var half = new Vector3(bounds.extents.x * .45f, .03f, bounds.extents.z * .45f);
            int n = Physics.OverlapBoxNonAlloc(centre, half, beneath, Quaternion.identity, BlockMask, QueryTriggerInteraction.Ignore);
            MagneticBlock found = null;
            for (int i = 0; i < n; i++)
            {
                var other = beneath[i];
                if (!other || other.attachedRigidbody == block.Body) continue;
                if (other.attachedRigidbody && other.attachedRigidbody.TryGetComponent<MagneticBlock>(out var magnet)) found = magnet;
                else return block; // something that is not a held block (ground, rock) holds it
            }
            return found;
        }

        // Ragnarok's stones use convex mesh colliders: lower the stone 6 cm and look for contact underneath.
        static readonly Collider[] beneathShape = new Collider[64];
        static MagneticBlock BelowShape(MagneticBlock block)
        {
            var shape = block.GetComponent<MeshCollider>();
            if (!shape || !shape.enabled) return null;
            // Same probe as TwinCalderaSupports uses to find what a stone rests on.
            var drop = Vector3.down * .06f;
            var bounds = shape.bounds;
            var beneath = beneathShape;
            int n = Physics.OverlapBoxNonAlloc(bounds.center + drop, bounds.extents + Vector3.one * .01f, beneath, Quaternion.identity, BlockMask, QueryTriggerInteraction.Ignore);
            MagneticBlock found = null;
            for (int i = 0; i < n; i++)
            {
                var other = beneath[i];
                if (!other || other.isTrigger || other.attachedRigidbody == block.Body) continue;
                if (!Physics.ComputePenetration(shape, shape.transform.position + drop, shape.transform.rotation,
                        other, other.transform.position, other.transform.rotation, out var direction, out _) || direction.y < .3f) continue;
                if (other.attachedRigidbody && other.attachedRigidbody.TryGetComponent<MagneticBlock>(out var magnet)) { if (magnet.Supported) found = magnet; }
                else return block;
            }
            return found;
        }

        // Held (kinematic) blocks with no collider within 5 cm beneath them.
        static int FloatingBlocks()
        {
            int floating = 0;
            foreach (var structure in Structures())
                foreach (var block in structure.Blocks)
                    if (block && block.Supported && !block.foundationAnchor && block.gameObject.activeInHierarchy && !Below(block))
                        floating++;
            return floating;
        }

        // Remove the block under a held block and time how long the held block takes to start falling.
        static IEnumerator MeasureReleaseLatency(string mapId)
        {
            MagneticBlock top = null, support = null;
            foreach (var structure in Structures())
            {
                foreach (var block in structure.Blocks)
                {
                    if (!block || !block.Supported || block.foundationAnchor) continue;
                    var under = Below(block);
                    if (under && under != block && under.Supported && !under.foundationAnchor) { top = block; support = under; break; }
                }
                if (top) break;
            }
            if (!top) { Note($"COLLAPSE {mapId} release latency: no stacked held pair found"); yield break; }
            float start = Time.time, latency = -1;
            support.gameObject.SetActive(false);
            while (Time.time - start < 1)
            {
                yield return new WaitForFixedUpdate();
                if (!top.Body.isKinematic && top.Body.linearVelocity.y < -.05f) { latency = Time.time - start; break; }
            }
            Note($"COLLAPSE {mapId} release latency={(latency < 0 ? "none in 1 s" : $"{latency:F3}s")}");
            // Block Spires stacks cubes; Waterpark's interlocked modules are held sideways by design.
            if (mapId == "block-spires")
                Check(latency >= 0 && latency < .2f, $"a held block falls at once when its support goes ({(latency < 0 ? "never" : $"{latency:F3}s")})");
        }

        // Push the highest held block like a player would and time how long until it moves.
        static IEnumerator MeasurePushResponse(string mapId)
        {
            var top = Structures().SelectMany(s => s.Blocks).Where(b => b && b.Supported && !b.foundationAnchor)
                .OrderByDescending(b => b.Body.position.y).FirstOrDefault();
            if (!top)
            {
                if (mapId == "mode-tycoon") Check(false, "a held Waterpark module is available for the direct push check");
                yield break;
            }
            var pusher = new GameObject("Collapse check pusher");
            float start = Time.time, latency = -1;
            top.GetComponent<IPushable>().Push(Vector3.right * 2, pusher);
            while (Time.time - start < 1)
            {
                yield return new WaitForFixedUpdate();
                if (!top.Body.isKinematic && top.Body.linearVelocity.magnitude > .5f) { latency = Time.time - start; break; }
            }
            Object.Destroy(pusher);
            Note($"COLLAPSE {mapId} push response={(latency < 0 ? "none in 1 s" : $"{latency:F3}s")}");
            Check(latency >= 0 && latency < .2f, $"a pushed held block moves at once ({(latency < 0 ? "never" : $"{latency:F3}s")})");
        }

        // Held structures (Block Spires, Waterpark): how many of their blocks the disaster broke loose.
        static string MagnetNote()
        {
            int blocks = 0, broken = 0;
            foreach (var structure in Structures())
            {
                blocks += structure.Blocks.Count;
                broken += structure.BrokenCount;
            }
            return blocks > 0 ? $" magnets broken={broken}/{blocks}" : "";
        }

        static List<(Rigidbody body, Vector3 position)> Snapshot(IWorldQuery world) =>
            world.Blocks.Where(body => body && body.gameObject.activeInHierarchy)
                .Select(body => (body, body.position)).ToList();

        static float MovedShare(List<(Rigidbody body, Vector3 position)> start, float metres)
        {
            if (start.Count == 0) return 0;
            int moved = start.Count(item => !item.body || !item.body.gameObject.activeInHierarchy ||
                Vector3.Distance(item.body.position, item.position) > metres);
            return moved / (float)start.Count;
        }
    }
}
