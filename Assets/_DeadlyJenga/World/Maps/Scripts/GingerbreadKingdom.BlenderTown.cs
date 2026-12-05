using System.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CastlePrototype
{
    // Full import of the Blender Gingerbread Kingdom (town, castle and Big Ben).
    // Every body, collision shape and glue joint comes from the Blender physics files; only the art is thinned.
    public sealed partial class GingerbreadKingdom : ITraversalCollisionWorld
    {
        public static bool UseBlenderPhysicsTown = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLayoutSelection() => UseBlenderPhysicsTown = true;
        // Survivors collide with and climb the imported pieces themselves.
        public bool UsesOriginalColliders => builtBlender;
        // The castle and Big Ben part files are authored in town coordinates, so they need no offset.
        const string BigBenResource = "GingerbreadPhysicsBigBen";
        static readonly (string file, Vector3 offset)[] BlenderParts =
        {
            ("GingerbreadPhysicsTown", Vector3.zero),
            ("GingerbreadPhysicsCastle", Vector3.zero),
            (BigBenResource, Vector3.zero),
        };
        const float SettleSeconds = 2.5f;
        const float LoadMargin = 3f;
        // Lightly loaded glue still holds this many times the lighter piece's weight.
        const float GlueStrength = 15f;
        const float BearingGlueStrength = 5f;
        const float BearingLoadMargin = 2f;

        [Serializable] sealed class BoxSpec { public Vector3 p, size, forward, up; public string climbRoute; }
        [Serializable] sealed class BodySpec { public string name; public float mass; public Vector3 p; public bool independent, smoothBearingSeat; public BoxSpec[] boxes; public int[] hulls, visuals; }
        [Serializable] sealed class StaticSpec { public string name, group; public int collider, visual; }
        [Serializable] sealed class JointSpec { public int a, b, count; public bool bearingSeam; public Vector3 at; public float impulse; }
        [Serializable] sealed class LayoutSpec
        {
            public float blenderHz; public bool hasSpawn; public Vector3 spawn, bodyMin, bodyMax;
            public BodySpec[] bodies; public StaticSpec[] statics; public JointSpec[] joints;
        }
        sealed class Glue { public FixedJoint joint; public float floor, cap, margin, load, twist; }

        PhysicsMaterial bridgeSeat;

        bool builtBlender;
        Vector3 blenderSpawn;
        Bounds blenderBounds;
        float blenderSettledAt;
        readonly List<Glue> blenderGlue = new();
        public int BlenderGlueCount => blenderGlue.Count;
        public bool BuiltFromBlender => builtBlender;

        void BuildBlenderTown()
        {
            builtBlender = true; blenderGlue.Clear();
            blenderSettledAt = Time.time + SettleSeconds;
            var anchor = new GameObject("Glue anchor").AddComponent<Rigidbody>();
            anchor.transform.SetParent(town, false); anchor.isKinematic = true;
            var kill = Group("Below the snow", town, V(0, -8.5f, 0));
            kill.gameObject.AddComponent<BoxCollider>().size = V(260, .6f, 260);
            kill.gameObject.AddComponent<UnderneathTreeLethalFloor>();
            bool first = true;
            foreach (var (file, offset) in BlenderParts)
            {
                var layoutAsset = Resources.Load<TextAsset>(file);
                var meshAsset = Resources.Load<TextAsset>(file + "Meshes");
                if (!layoutAsset || !meshAsset) { Debug.LogWarning("Missing Blender physics file " + file); continue; }
                var layout = JsonUtility.FromJson<LayoutSpec>(layoutAsset.text);
                var part = Group(file, town, offset);
                // The castle and Big Ben were tested in Blender on a flat floor at street level.
                if (!first) Foundation(part, layout.bodyMin, layout.bodyMax);
                var shapes = ReadBlenderMeshes(meshAsset.bytes);
                var host = OrnamentHosts(layout);
                var built = new GingerbreadPiece[layout.bodies.Length];
                for (int i = 0; i < host.Length; i++)
                    if (host[i] == i) built[i] = BlenderBody(part, layout.bodies, i, host, shapes);
                for (int i = 0; i < host.Length; i++) built[i] = built[host[i]];
                foreach (var spec in layout.statics) BlenderStatic(part, spec, shapes);
                if (file == BigBenResource) ApplyBigBenFinish(part);
                foreach (var j in layout.joints)
                {
                    if (j.b >= 0 && host[j.a] == host[j.b]) continue;
                    var a = built[j.a].Body;
                    var b = j.b >= 0 ? built[j.b].Body : anchor;
                    var at = part.TransformPoint(j.at);
                    var joint = a.gameObject.AddComponent<FixedJoint>();
                    joint.autoConfigureConnectedAnchor = false;
                    joint.connectedBody = b;
                    joint.anchor = a.transform.InverseTransformPoint(at);
                    joint.connectedAnchor = b.transform.InverseTransformPoint(at);
                    joint.enableCollision = false; joint.enablePreprocessing = false;
                    if (j.b >= 0)
                    {
                        // A 2 kg ornament glued to a 1 t floor jitters loose; the solver treats them as at most 10:1.
                        joint.massScale = Mathf.Min(1, 10 * a.mass / b.mass);
                        joint.connectedMassScale = Mathf.Min(1, 10 * b.mass / a.mass);
                    }
                    // Blender breaks glue on impulse per substep; PhysX breaks on force.
                    // Never stronger than Blender, and weak enough for gameplay to break.
                    float lighter = j.b >= 0 ? Mathf.Min(a.mass, b.mass) : a.mass;
                    float cap = j.impulse * layout.blenderHz;
                    // Restored front bearings need to release when pulled out from under their span.
                    float strength = j.bearingSeam ? BearingGlueStrength : GlueStrength;
                    float margin = j.bearingSeam ? BearingLoadMargin : LoadMargin;
                    float floor = Mathf.Min(cap, strength * 9.81f * lighter);
                    joint.breakForce = joint.breakTorque = float.PositiveInfinity;
                    blenderGlue.Add(new Glue { joint = joint, floor = floor, cap = cap, margin = margin });
                }
                // Spawn and bounds stay in map space; the properties convert them to world space.
                if (first && layout.hasSpawn) blenderSpawn = offset + layout.spawn;
                var lo = offset + layout.bodyMin; var hi = offset + layout.bodyMax;
                if (first) blenderBounds = new Bounds((lo + hi) * .5f, hi - lo); else { blenderBounds.Encapsulate(lo); blenderBounds.Encapsulate(hi); }
                first = false;
            }
            // Stand the spawn on the street surface itself.
            Physics.SyncTransforms();
            IgnoreStartingOverlaps();
            var above = transform.TransformPoint(blenderSpawn + Vector3.up * 20);
            if (Physics.Raycast(above, -transform.up, out var hit, 40, 1, QueryTriggerInteraction.Ignore))
                blenderSpawn = transform.InverseTransformPoint(hit.point);
        }

        void ApplyBigBenFinish(Transform tower)
        {
            foreach (var renderer in tower.GetComponentsInChildren<MeshRenderer>())
            {
                var materials = renderer.sharedMaterials;
                if (Array.IndexOf(materials, finishes[Red]) < 0) continue;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] == finishes[Red]) materials[i] = finishes[Cocoa];
                renderer.sharedMaterials = materials;
            }
        }

        void Foundation(Transform part, Vector3 lo, Vector3 hi)
        {
            var slab = Group("Flat foundation", part, V((lo.x + hi.x) * .5f, -.5f, (lo.z + hi.z) * .5f));
            slab.gameObject.AddComponent<BoxCollider>().size = V(hi.x - lo.x + 12, 1, hi.z - lo.z + 12);
        }

        readonly List<(Collider a, Collider b)> overlapping = new();
        public int StartingOverlapCount { get; private set; }
        int overlapCursor;
        // The Blender pieces sit slightly inside their neighbours. PhysX would push those apart at
        // rest and load the glue with random spikes, so they ignore each other until they separate.
        void IgnoreStartingOverlaps()
        {
            overlapping.Clear();
            var near = new Collider[64];
            foreach (var body in pieces)
                foreach (var shape in body.GetComponent<GingerbreadPiece>().shapes)
                {
                    var bounds = shape.bounds;
                    int n = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents, near, Quaternion.identity, 1 << Layers.Block, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        var other = near[i]; var rb = other.attachedRigidbody;
                        if (!rb || rb == body || other.GetInstanceID() <= shape.GetInstanceID() || !rb.GetComponent<GingerbreadPiece>()) continue;
                        if (!Physics.ComputePenetration(shape, shape.transform.position, shape.transform.rotation,
                                other, other.transform.position, other.transform.rotation, out _, out float depth) || depth < .004f) continue;
                        Physics.IgnoreCollision(shape, other, true); overlapping.Add((shape, other));
                    }
                }
            StartingOverlapCount = overlapping.Count;
        }

        void RestoreSeparatedShapes()
        {
            for (int i = 0; i < 32 && overlapping.Count > 0; i++)
            {
                overlapCursor %= overlapping.Count;
                var (a, b) = overlapping[overlapCursor];
                if (a && b)
                {
                    var seat = a.bounds; seat.Expand(.08f);
                    if (seat.Intersects(b.bounds)) { overlapCursor++; continue; }
                    Physics.IgnoreCollision(a, b, false);
                }
                overlapping.RemoveAt(overlapCursor);
            }
        }

        void FinishBlenderSettle()
        {
            if (builtBlender && blenderSettledAt <= 0) RestoreSeparatedShapes();
            // Joints cannot break while the freshly built town settles. During the last second
            // each joint records the load it carries; it then breaks at three times that load
            // (at least a light floor), so the town holds at rest but gameplay can break it.
            if (!builtBlender || blenderSettledAt <= 0) return;
            if (Time.time >= blenderSettledAt - 1f)
                foreach (var g in blenderGlue)
                    if (g.joint)
                    {
                        g.load = Mathf.Max(g.load, g.joint.currentForce.magnitude);
                        g.twist = Mathf.Max(g.twist, g.joint.currentTorque.magnitude);
                    }
            if (Time.time < blenderSettledAt) return;
            blenderSettledAt = 0;
            foreach (var g in blenderGlue)
                if (g.joint)
                {
                    g.joint.breakForce = Mathf.Min(g.cap, Mathf.Max(g.floor, g.load * g.margin));
                    g.joint.breakTorque = Mathf.Min(g.cap, Mathf.Max(g.floor * .75f, g.twist * g.margin));
                }
            // Rubble left by a disaster jittered awake for 20+ s (hundreds of hull bodies). Once the glue has
            // learned its loads, let slow pieces rest sooner. Set after the settle so the glue loads are unchanged.
            if (RubbleSleepThreshold > 0)
                foreach (var body in pieces)
                    if (body) body.sleepThreshold = RubbleSleepThreshold;
            // The settle runs at 16/6 so the glue learns steady loads; afterwards fewer solver passes
            // keep a quake or tornado (every body awake) affordable on Quest. 0 keeps 16/6.
            if (SettledSolverIterations > 0)
                foreach (var body in pieces)
                    if (body)
                    {
                        body.solverIterations = SettledSolverIterations;
                        body.solverVelocityIterations = SettledVelocityIterations;
                    }
        }

        // Solver passes after the settle (0 keeps the build values, 16/6; the perf check compares both).
        public static int SettledSolverIterations = 8;
        public static int SettledVelocityIterations = 2;

        // Measurement switch: 0 keeps the project default (.005).
        public static float RubbleSleepThreshold = .02f;

        // Light ornaments (3 kg or less) ride, as part of its body, on the heaviest piece they are glued to
        // (following chains of ornaments down to their structure). As separate bodies they shook loose at rest.
        static int[] OrnamentHosts(LayoutSpec layout)
        {
            var bodies = layout.bodies; var host = new int[bodies.Length];
            for (int i = 0; i < host.Length; i++) host[i] = i;
            for (int i = 0; i < host.Length; i++)
            {
                if (bodies[i].independent || bodies[i].mass > 3) continue;
                int best = -1;
                foreach (var j in layout.joints)
                {
                    if (j.b < 0) continue;
                    int other = j.a == i ? j.b : j.b == i ? j.a : -1;
                    if (other < 0 || bodies[other].mass <= bodies[i].mass) continue;
                    if (best < 0 || bodies[other].mass > bodies[best].mass) best = other;
                }
                if (best >= 0) host[i] = best;
            }
            for (int i = 0; i < host.Length; i++) while (host[host[i]] != host[i]) host[i] = host[host[i]];
            return host;
        }

        GingerbreadPiece BlenderBody(Transform part, BodySpec[] all, int index, int[] host, List<(Mesh mesh, int[] finishes)> shapes)
        {
            var spec = all[index];
            var go = new GameObject(spec.name) { layer = Layers.Block };
            go.transform.SetParent(part, false); go.transform.localPosition = spec.p;
            var rb = go.AddComponent<Rigidbody>();
            float mass = 0;
            for (int i = 0; i < all.Length; i++) if (host[i] == index) mass += all[i].mass;
            rb.mass = Mathf.Max(.5f, mass); rb.isKinematic = replica;
            rb.solverIterations = 16; rb.solverVelocityIterations = 6; rb.maxDepenetrationVelocity = .8f;
            var piece = go.AddComponent<GingerbreadPiece>(); piece.rigid = rb;
            piece.art = new GameObject("Visual").transform; piece.art.SetParent(go.transform, false);
            for (int i = 0; i < all.Length; i++)
                if (host[i] == index) AddParts(piece, all[i], all[i].p - spec.p, shapes, part.name);
            pieces.Add(rb);
            QuietDetail(piece, all, index, host);
            return piece;
        }

        // Furnished interiors sit inside closed walls and small trinkets throw specks: neither needs to
        // draw into the shadow map, which on Quest costs a second draw per submesh.
        static readonly string[] InteriorWords = { "furnished rooms", "fitted interior", "hearth, bar", "tea tables" };
        static void QuietDetail(GingerbreadPiece piece, BodySpec[] all, int index, int[] host)
        {
            bool interior = true;
            for (int i = 0; i < all.Length && interior; i++)
                if (host[i] == index)
                {
                    bool inside = false;
                    foreach (var word in InteriorWords) inside |= all[i].name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
                    interior = inside;
                }
            var renderers = piece.art.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            if (!interior && Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) >= .8f) return;
            foreach (var r in renderers) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        void AddParts(GingerbreadPiece piece, BodySpec spec, Vector3 shift, List<(Mesh mesh, int[] finishes)> shapes, string partName)
        {
            var go = piece.gameObject;
            var material = spec.smoothBearingSeat ? WestBridgeSeat() : friction;
            foreach (var box in spec.boxes)
            {
                var shape = new GameObject(string.IsNullOrEmpty(box.climbRoute) ? "Shape" : box.climbRoute) { layer = Layers.Block };
                shape.transform.SetParent(go.transform, false);
                shape.transform.localPosition = box.p + shift;
                shape.transform.localRotation = Quaternion.LookRotation(box.forward, box.up);
                var col = shape.AddComponent<BoxCollider>(); col.size = box.size;
                Shape(piece, col, material);
            }
            foreach (int h in spec.hulls)
            {
                var shape = new GameObject("Hull") { layer = Layers.Block };
                shape.transform.SetParent(go.transform, false); shape.transform.localPosition = shift;
                var col = shape.AddComponent<MeshCollider>(); col.convex = true; col.sharedMesh = shapes[h].mesh;
                Shape(piece, col, material);
            }
            bool roof = spec.name.IndexOf("roof slab", StringComparison.OrdinalIgnoreCase) >= 0;
            bool landmark = partName != "GingerbreadPhysicsTown";
            bool windows = partName != BigBenResource || spec.name.IndexOf("candy-cane shaft", StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (int v in spec.visuals)
                Art(piece.art, shapes[v], building: true, roof: roof, buildingName: windows ? spec.name : null,
                    landmark: landmark).localPosition = shift;
        }

        PhysicsMaterial WestBridgeSeat()
        {
            if (!bridgeSeat)
                bridgeSeat = new PhysicsMaterial("West bridge loose bearing")
                {
                    staticFriction = .025f,
                    dynamicFriction = .02f,
                    frictionCombine = PhysicsMaterialCombine.Minimum
                };
            return bridgeSeat;
        }

        void Shape(GingerbreadPiece piece, Collider col, PhysicsMaterial material)
        {
            col.sharedMaterial = material;
            // Survivors climb and stand on the moving pieces themselves.
            col.includeLayers = 1 << Layers.Survivor; col.layerOverridePriority = 12;
            piece.shapes.Add(col); Climbables.Register(col, piece);
        }

        void BlenderStatic(Transform part, StaticSpec spec, List<(Mesh mesh, int[] finishes)> shapes)
        {
            // Ground holds everything; set dressing (drifts, trees, lanterns) only stops survivors.
            bool decor = spec.group == "static_decor";
            var go = new GameObject(spec.name) { layer = decor ? Layers.Surface : 0 };
            go.transform.SetParent(part, false);
            var col = go.AddComponent<MeshCollider>(); col.sharedMesh = shapes[spec.collider].mesh; col.sharedMaterial = friction;
            Art(go.transform, shapes[spec.visual], snowbank: spec.name == "Rolling banks beneath the pine horizon");
        }

        Transform Art(Transform owner, (Mesh mesh, int[] finishes) art, bool building = false, bool snowbank = false, bool roof = false, string buildingName = "", bool landmark = false)
        {
            var go = new GameObject("Art"); go.transform.SetParent(owner, false);
            if (snowbank) ShapeSnowbanks(art.mesh);
            ProjectBlenderArtUvs(art.mesh);
            go.AddComponent<MeshFilter>().sharedMesh = art.mesh;
            var mats = new Material[art.finishes.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                int finish = art.finishes[i];
                // The Blender building export puts white roof and wall decoration in the snow slot.
                if (building && finish == Snow)
                {
                    SmoothConfection(art.mesh, i);
                    finish = Ice;
                }
                else if (building && (finish == Pink || finish == Violet || finish == Red))
                    SmoothConfection(art.mesh, i);
                else if (building && finish == Glow && buildingName != null)
                    MapWindowPanes(art.mesh, i, buildingName, landmark);
                else if (roof && finish == Cocoa) finish = RoofFinish;
                mats[i] = finishes[Mathf.Clamp(finish, 0, finishes.Length - 1)];
            }
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return go.transform;
        }

        // Store one frame per connected pane so its display stays attached during a collapse.
        static void MapWindowPanes(Mesh mesh, int slot, string buildingName, bool landmark)
        {
            var vertices = mesh.vertices;
            var triangles = mesh.GetTriangles(slot);
            var roots = new Dictionary<Vector3Int, Vector3Int>();
            Vector3Int Key(int index) => Vector3Int.RoundToInt(vertices[index] * 1000);
            Vector3Int Root(Vector3Int key)
            {
                if (!roots.ContainsKey(key)) roots[key] = key;
                while (key != roots[key])
                {
                    roots[key] = roots[roots[key]];
                    key = roots[key];
                }
                return key;
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var root = Root(Key(triangles[i]));
                roots[Root(Key(triangles[i + 1]))] = root;
                roots[Root(Key(triangles[i + 2]))] = root;
            }
            var bounds = new Dictionary<Vector3Int, Bounds>();
            var used = new HashSet<int>(triangles);
            foreach (int index in used)
            {
                var root = Root(Key(index));
                if (!bounds.TryGetValue(root, out var box)) box = new Bounds(vertices[index], Vector3.zero);
                box.Encapsulate(vertices[index]);
                bounds[root] = box;
            }
            var uv = new List<Vector4>();
            mesh.GetUVs(2, uv);
            if (uv.Count == 0) uv.AddRange(new Vector4[vertices.Length]);
            int seed = 17;
            foreach (char c in buildingName) seed = unchecked(seed * 31 + c);
            foreach (var pane in used.GroupBy(index => Root(Key(index))))
            {
                var box = bounds[pane.Key];
                if (box.size.y < .30f || Mathf.Max(box.size.x, box.size.z) < .25f) continue;
                // The long axis of the actual glass works on rotated facades too.
                Vector3 middle = Vector3.zero;
                foreach (int index in pane) middle += vertices[index];
                middle /= pane.Count();
                float xx = 0, xz = 0, zz = 0;
                foreach (int index in pane)
                {
                    var q = vertices[index] - middle;
                    xx += q.x * q.x;
                    xz += q.x * q.z;
                    zz += q.z * q.z;
                }
                float angle = .5f * Mathf.Atan2(2 * xz, xx - zz);
                var across = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                var normal = Vector3.Cross(across, Vector3.up);
                float min = float.PositiveInfinity, max = float.NegativeInfinity, depth = 0;
                foreach (int index in pane)
                {
                    var q = vertices[index] - middle;
                    float width = Vector3.Dot(q, across);
                    min = Mathf.Min(min, width);
                    max = Mathf.Max(max, width);
                    depth = Mathf.Max(depth, Mathf.Abs(Vector3.Dot(q, normal)));
                }
                if (max - min < .20f || (landmark && depth > .14f * (max - min))) continue;
                var cell = Vector3Int.RoundToInt(box.center * 5);
                uint pattern = (uint)(seed ^ cell.x * 73856093 ^ cell.y * 19349663 ^ cell.z * 83492791);
                float aspect = (max - min) / box.size.y;
                int display;
                if (buildingName.StartsWith("Sugarplum Grocer", StringComparison.Ordinal) && buildingName.EndsWith("00437", StringComparison.Ordinal))
                    display = 2;
                else if (buildingName.StartsWith("Holly & Hearth", StringComparison.Ordinal) && buildingName.EndsWith("00426", StringComparison.Ordinal))
                    display = 3;
                else if (buildingName.StartsWith("Holly & Hearth", StringComparison.Ordinal) && buildingName.EndsWith("00428", StringComparison.Ordinal))
                    display = 4;
                else if (aspect < .72f || aspect > 1.65f)
                    display = 31 + (int)(pattern % 10); // Central subjects tolerate deep side or top crops.
                else
                {
                    display = 5 + (int)(pattern % 26);
                    if (pattern % 29 == 0) display = 1; // Lace and holly.
                    else if (pattern % 3 == 0 && buildingName.StartsWith("Sugarplum Grocer", StringComparison.Ordinal))
                        display = 9 + (int)((pattern / 3) % 4);
                    else if (pattern % 3 == 0 && buildingName.StartsWith("Holly & Hearth", StringComparison.Ordinal))
                        display = 5 + (int)((pattern / 3) % 4);
                }
                foreach (int index in pane)
                {
                    float u = (Vector3.Dot(vertices[index] - middle, across) - min) / (max - min);
                    uv[index] = new Vector4(u, (vertices[index].y - box.min.y) / box.size.y, display, aspect);
                }
            }
            mesh.SetUVs(2, uv);
        }

        static void SmoothConfection(Mesh mesh, int slot)
        {
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            if (normals.Length != vertices.Length) return;

            var indices = mesh.GetTriangles(slot);
            var used = new HashSet<int>(indices);
            var sums = new Dictionary<Vector3Int, Vector3>(used.Count);
            foreach (int index in used)
            {
                var key = Vector3Int.RoundToInt(vertices[index] * 1500);
                sums.TryGetValue(key, out var normal);
                sums[key] = normal + normals[index];
            }
            var tangents = mesh.tangents;
            foreach (int index in used)
            {
                var key = Vector3Int.RoundToInt(vertices[index] * 1500);
                var smooth = sums[key].normalized;
                if (Vector3.Dot(smooth, normals[index]) < .30f) continue;
                normals[index] = Vector3.Slerp(normals[index], smooth, .78f);
                if (tangents.Length != vertices.Length) continue;
                var tangent = Vector3.ProjectOnPlane(tangents[index], normals[index]).normalized;
                tangents[index] = new Vector4(tangent.x, tangent.y, tangent.z, tangents[index].w);
            }
            mesh.normals = normals;
            if (tangents.Length == vertices.Length) mesh.tangents = tangents;
        }

        static void ShapeSnowbanks(Mesh mesh)
        {
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = vertices[i];
                float edge = Mathf.Max(Mathf.Abs(p.x) - 38, -p.z - 37);
                float shoulder = Mathf.SmoothStep(0, 1, edge / 8);
                float drift = Mathf.PerlinNoise(p.x * .12f + 25, p.z * .074f + 43);
                vertices[i].y += shoulder * drift * drift * 1.45f;
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        static void ProjectBlenderArtUvs(Mesh mesh)
        {
            if (mesh.HasVertexAttribute(VertexAttribute.TexCoord0)) return;
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = vertices[i];
                var n = i < normals.Length ? normals[i] : Vector3.up;
                uv[i] = Mathf.Abs(n.y) > .72f ? new Vector2(p.x, p.z) * .6f
                    : new Vector2(Mathf.Abs(n.x) > Mathf.Abs(n.z) ? p.z : p.x, p.y) * .6f;
            }
            mesh.uv = uv;
            if (normals.Length == vertices.Length) mesh.RecalculateTangents();
        }

        List<(Mesh, int[])> ReadBlenderMeshes(byte[] bytes)
        {
            using var reader = new BinaryReader(new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress));
            int count = reader.ReadInt32();
            var list = new List<(Mesh, int[])>(count);
            for (int m = 0; m < count; m++)
            {
                int vc = reader.ReadInt32();
                var verts = new Vector3[vc];
                for (int v = 0; v < vc; v++) verts[v] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                Vector3[] normals = null;
                if (reader.ReadByte() == 1)
                {
                    normals = new Vector3[vc];
                    for (int v = 0; v < vc; v++) normals[v] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                }
                int subs = reader.ReadInt32();
                var mesh = new Mesh { name = "Blender piece " + m };
                if (vc > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.vertices = verts; mesh.subMeshCount = subs;
                var fins = new int[subs];
                for (int s = 0; s < subs; s++)
                {
                    fins[s] = reader.ReadInt32();
                    var idx = new int[reader.ReadInt32()];
                    for (int i = 0; i < idx.Length; i++) idx[i] = reader.ReadInt32();
                    mesh.SetTriangles(idx, s, false);
                }
                if (normals != null) mesh.normals = normals;
                mesh.RecalculateBounds();
                meshes.Add(mesh); list.Add((mesh, fins));
            }
            return list;
        }
    }
}
