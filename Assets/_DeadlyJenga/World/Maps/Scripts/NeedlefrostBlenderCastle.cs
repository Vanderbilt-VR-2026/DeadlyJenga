using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CastlePrototype
{
    // Provisional full-map import of the Blender Needlefrost Keep (Princess Ice Castle) physics scene.
    // Off by default: the normal match still builds the live Needlefrost layout. Validation tests switch it on.
    // The Blender export provides the layout. The runtime fits its bearings and survivor routes to PhysX.
    public sealed class NeedlefrostBlenderCastle : MonoBehaviour
    {
        public static bool Enabled;
        const string LayoutFile = "NeedlefrostBlenderCastle", MeshFile = "NeedlefrostBlenderCastleMeshes";
        const string CrownSpire = "Central keep upper • spire";
        const string CrownBearing = "Central keep upper • body";
        const float SettleSeconds = 5f, LoadMargin = 3f, JointFloor = 15f;
        static readonly string[] LandingWords = { "landing", "court", "terrace", "deck", "plaza", "shelf slab", "refuge" };

        [Serializable] sealed class BoxSpec { public Vector3 p, size, forward, up; }
        [Serializable] sealed class BodySpec { public string name, role; public float mass, friction; public Vector3 p; public BoxSpec[] boxes; public int[] hulls, visuals; }
        [Serializable] sealed class StaticSpec { public string name, group; public int collider; public bool convex; public int[] visuals; }
        [Serializable] sealed class JointSpec { public int a, b; public Vector3 at; public float impulse; public bool collide; }
        [Serializable] sealed class PairSpec { public int a, b; }
        [Serializable] sealed class Colour { public string name; public float r, g, b, glow, alpha; }
        [Serializable] sealed class LayoutSpec
        {
            public string source; public float blenderHz; public Vector3 bodyMin, bodyMax;
            public Colour[] palette; public BodySpec[] bodies; public StaticSpec[] statics; public JointSpec[] joints; public PairSpec[] ignores;
        }
        sealed class Glue { public FixedJoint joint; public float floor, nominalLimit, load, twist; }

        readonly List<Glue> glue = new();
        readonly List<Mesh> meshes = new();
        readonly List<Material> materials = new();
        Material crownGlass, stairInlay;
        int sapphireRoofSlot, pavingSlot;
        bool[] figurePalette;
        readonly List<Vector3> landings = new();
        readonly List<NeedlefrostPiece> spawnSupports = new();
        readonly Collider[] spawnObstruction = new Collider[1];
        float settleAt;
        int landingCursor, fallbackCursor;
        public string Source { get; private set; }
        public Bounds LocalBounds { get; private set; }
        public int JointCount => glue.Count;
        public int IgnoredPairs { get; private set; }
        public int StaticCount { get; private set; }
        public int VisualCount { get; private set; }
        public bool Settled => settleAt <= 0;
        public int LimitsAboveBlender { get; private set; }

        // Builds the castle under root and adds every dynamic piece to bodies. Returns null when the files are missing.
        public static NeedlefrostBlenderCastle Build(Transform root, List<Rigidbody> bodies, Material ice, PhysicsMaterial friction, bool replica)
        {
            var layoutAsset = Resources.Load<TextAsset>(LayoutFile);
            var meshAsset = Resources.Load<TextAsset>(MeshFile);
            if (!layoutAsset || !meshAsset) { Debug.LogError("Missing Needlefrost Blender castle files in Resources."); return null; }
            var castle = root.gameObject.AddComponent<NeedlefrostBlenderCastle>();
            // Blender simulated the ice with friction 0.7.
            if (!friction) friction = new PhysicsMaterial("Needlefrost Blender ice") { dynamicFriction = .6f, staticFriction = .7f, frictionCombine = PhysicsMaterialCombine.Average };
            castle.Load(JsonUtility.FromJson<LayoutSpec>(layoutAsset.text), meshAsset.bytes, bodies, ice, friction, replica);
            return castle;
        }

        void Load(LayoutSpec layout, byte[] meshBytes, List<Rigidbody> bodies, Material ice, PhysicsMaterial friction, bool replica)
        {
            Source = layout.source;
            settleAt = Time.time + SettleSeconds;
            figurePalette = Array.ConvertAll(layout.palette, colour =>
                colour.name.StartsWith("PC figure ", StringComparison.Ordinal) ||
                colour.name.StartsWith("PC villager ", StringComparison.Ordinal));
            foreach (var c in layout.palette) materials.Add(Paint(ice, c));
            sapphireRoofSlot = Array.FindIndex(layout.palette, c => c.name == "PC • sapphire spire");
            pavingSlot = Array.FindIndex(layout.palette, c => c.name == "Rime • walking surface");
            if (sapphireRoofSlot >= 0 && materials[sapphireRoofSlot].HasProperty("_SurfaceFinish"))
            {
                crownGlass = new Material(materials[sapphireRoofSlot]) { name = "Needlefrost • main crown sapphire" };
                crownGlass.SetColor("_Tint", new Color(.16f, .39f, .74f));
                crownGlass.SetFloat("_SurfaceFinish", 10);
                crownGlass.SetFloat("_FinishEmission", .10f);
            }
            var shapes = ReadMeshes(meshBytes);
            var built = new NeedlefrostPiece[layout.bodies.Length];
            var trim = new List<BodySpec>();
            var bounds = new Bounds(layout.bodyMin, Vector3.zero); bounds.Encapsulate(layout.bodyMax);
            for (int i = 0; i < built.Length; i++)
            {
                var spec = layout.bodies[i];
                if (WingTrim(spec.name)) { trim.Add(spec); continue; }
                var piece = built[i] = Body(spec, shapes, friction, replica);
                bodies.Add(piece.rigid);
                spawnSupports.Add(piece);
                string low = spec.name.ToLowerInvariant();
                if (Array.Exists(LandingWords, w => low.Contains(w))) landings.Add(spec.p);
            }
            AttachRoofTrim(trim, built, shapes);
            foreach (var spec in layout.statics)
            {
                if (spec.collider < 0 && (spec.name == "Court survivor • hood" || spec.name == "Gate survivor • hood" ||
                    (spec.visuals.Length > 0 && Array.TrueForAll(spec.visuals, index => IsFigureMesh(shapes[index].Item2)))))
                    continue;
                Static(spec, shapes, friction);
                StaticCount++;
            }
            FitBearingSeats(built, ice, friction);
            Physics.SyncTransforms();
            var shapeBounds = new Bounds[built.Length];
            for (int i = 0; i < built.Length; i++)
            {
                if (!built[i]) continue;
                shapeBounds[i] = built[i].shapes[0].bounds;
                foreach (var shape in built[i].shapes) shapeBounds[i].Encapsulate(shape.bounds);
                built[i].AuthoredBottomY = shapeBounds[i].min.y;
            }
            foreach (var j in layout.joints)
            {
                if (!built[j.a] || !built[j.b]) continue;
                var a = built[j.a].rigid; var b = built[j.b].rigid;
                var at = transform.TransformPoint(j.at);
                // The export used centre midpoints. On long decks that puts a voussoir's weld metres outside the stone.
                var seatA = shapeBounds[j.a].ClosestPoint(at);
                var seatB = shapeBounds[j.b].ClosestPoint(at);
                float limit = j.impulse < 0 ? float.PositiveInfinity : j.impulse * layout.blenderHz;
                Join(a, b, (seatA + seatB) * .5f, limit, j.collide);
            }
            // Pieces Blender let pass through each other (carved into one another) ignore each other here too.
            foreach (var pair in layout.ignores)
            {
                if (!built[pair.a] || !built[pair.b]) continue;
                foreach (var sa in built[pair.a].shapes)
                    foreach (var sb in built[pair.b].shapes) { Physics.IgnoreCollision(sa, sb, true); IgnoredPairs++; }
            }
            Physics.SyncTransforms();
            foreach (var piece in built)
            {
                if (!piece) continue;
                foreach (var s in piece.shapes)
                {
                    bounds.Encapsulate(transform.InverseTransformPoint(s.bounds.min));
                    bounds.Encapsulate(transform.InverseTransformPoint(s.bounds.max));
                }
            }
            int rime = Array.FindIndex(layout.palette, c => c.name.StartsWith("Rime", StringComparison.Ordinal));
            var treadIce = rime >= 0 ? materials[rime] : ice;
            if (treadIce && treadIce.HasProperty("_SurfaceFinish"))
            {
                stairInlay = new Material(treadIce) { name = "Needlefrost • brushed brass on frost" };
                stairInlay.SetFloat("_SurfaceFinish", 12);
            }
            BuildTraversal(layout.bodies, built, stairInlay ? stairInlay : treadIce);
            LocalBounds = bounds;
        }

        const string FrostTrim = " • frost along folded roof";

        static bool WingTrim(string name) =>
            name.StartsWith("East Royal Wing" + FrostTrim, StringComparison.Ordinal) ||
            name.StartsWith("West Royal Wing" + FrostTrim, StringComparison.Ordinal);

        void AttachRoofTrim(List<BodySpec> trim, NeedlefrostPiece[] pieces, List<(Mesh mesh, int[] colours)> shapes)
        {
            var east = Array.Find(pieces, p => p && p.name == "East Royal Wing • folded sapphire roof");
            var west = Array.Find(pieces, p => p && p.name == "West Royal Wing • folded sapphire roof");
            foreach (var spec in trim)
            {
                var roof = spec.name.StartsWith("East", StringComparison.Ordinal) ? east : west;
                var frame = new GameObject(spec.name).transform;
                frame.SetParent(roof.Visual, false);
                frame.localPosition = spec.p - roof.AuthoredLocalPosition;
                foreach (int v in spec.visuals) Art(frame, shapes[v]);
                roof.Body.mass += spec.mass;
            }
        }

        void BuildTraversal(BodySpec[] specs, NeedlefrostPiece[] pieces, Material ice)
        {
            void Flight(string prefix, float lastRise, Vector3 heading, float widthLimit,
                float entryRise = 0, bool levelNoses = false)
            {
                var flight = new List<int>();
                for (int i = 0; i < specs.Length; i++)
                    if (specs[i].name.StartsWith(prefix, StringComparison.Ordinal) && specs[i].boxes.Length == 1)
                        flight.Add(i);
                flight.Sort((a, b) => Vector3.Dot(specs[a].p, heading).CompareTo(Vector3.Dot(specs[b].p, heading)));
                for (int i = 0; i < flight.Count; i++)
                {
                    var index = flight[i];
                    var step = specs[index];
                    var box = step.boxes[0];
                    var top = step.p + box.p + Vector3.up * (box.size.y * .5f + .01f);
                    float rise = lastRise;
                    if (i + 1 < flight.Count)
                    {
                        var next = specs[flight[i + 1]];
                        rise = next.p.y + next.boxes[0].p.y + next.boxes[0].size.y * .5f + .01f - top.y;
                    }
                    bool across = Mathf.Abs(heading.x) > .5f;
                    float depth = across ? box.size.x : box.size.z;
                    float width = Mathf.Min(widthLimit, (across ? box.size.z : box.size.x) - .1f);
                    var front = top - heading * (depth * .5f);
                    var back = top + heading * (depth * .5f) + Vector3.up * rise;
                    if (i == 0 && entryRise > 0)
                        AddIceRamp(pieces[index], front - heading * .9f - Vector3.up * entryRise, front, width, ice);
                    if (levelNoses && rise > .04f)
                    {
                        // One continuous convex tread so the capsule cannot snag on an internal lip.
                        AddIceRamp(pieces[index], front, back + heading * .05f, width, ice, .31f);
                    }
                    else AddIceRamp(pieces[index], front, back, width, ice);
                }
            }

            // Each ice ramp belongs to one destructible tread. A missing tread opens a real route gap.
            Flight("West shelf stair step ", 0, Vector3.forward, 3.8f);
            Flight("Grand stair lower step ", .5f, Vector3.forward, 3.8f, levelNoses: true);
            Flight("Grand stair upper step ", 0, Vector3.forward, 3.8f, levelNoses: true);
            Flight("East switchback 1 step ", 0, Vector3.right, 2.5f, .5f);
            Flight("East switchback 2 step ", 0, Vector3.left, 2.5f, .5f);
            var bridge = Array.Find(pieces, p => p && p.name == "Low ravine bridge • deck");
            if (bridge)
            {
                AddIceRamp(bridge, new Vector3(6.6f, 2.61f, -36), new Vector3(8.25f, 3.41f, -36), 2.7f, ice);
                AddIceRamp(bridge, new Vector3(15.75f, 3.41f, -36), new Vector3(17.4f, 2.61f, -36), 2.7f, ice);
            }
            var upper = Array.Find(pieces, p => p && p.name == "Upper ravine bridge • deck");
            if (upper)
            {
                AddIceRamp(upper, new Vector3(6.14f, 7.59f, -21), new Vector3(7.86f, 8.43f, -21), 2.7f, ice);
                AddIceRamp(upper, new Vector3(7.86f, 8.43f, -21), new Vector3(8.34f, 8.43f, -21), 2.7f, ice);
                AddIceRamp(upper, new Vector3(15.66f, 8.43f, -21), new Vector3(16.14f, 8.43f, -21), 2.7f, ice);
                AddIceRamp(upper, new Vector3(16.14f, 8.43f, -21), new Vector3(17.68f, 7.61f, -21), 2.7f, ice);
            }
            var grotto = Array.Find(pieces, p => p && p.name == "East lit grotto climb");
            if (grotto)
            {
                var entrance = new Vector3(-95.58f, 4.90f, -12.53f);
                var lip = new Vector3(-97.02f, 6.68f, -10.94f);
                AddIceRamp(grotto, entrance, lip, 1.55f, ice);
                AddIceRamp(grotto, lip, new Vector3(-98.05f, 6.68f, -9.79f), 1.55f, ice);
            }
        }

        void AddIceRamp(NeedlefrostPiece piece, Vector3 front, Vector3 back, float width, Material ice, float levelNose = 0)
        {
            var side = Vector3.Cross(Vector3.up, back - front).normalized * (width * .5f);
            front -= piece.AuthoredLocalPosition;
            back -= piece.AuthoredLocalPosition;
            var heading = Vector3.ProjectOnPlane(back - front, Vector3.up).normalized;
            var sections = levelNose > 0
                ? new[] { front, back - heading * levelNose, back }
                : new[] { front, back };
            int topCount = sections.Length * 2;
            var vertices = new Vector3[topCount * 2];
            var uv = new Vector2[vertices.Length];
            var indices = new List<int>(60);
            for (int i = 0; i < sections.Length; i++)
            {
                int left = i * 2, right = left + 1;
                vertices[left] = sections[i] - side;
                vertices[right] = sections[i] + side;
                vertices[left + topCount] = vertices[left] - Vector3.up * .12f;
                vertices[right + topCount] = vertices[right] - Vector3.up * .12f;
                float along = (float)i / (sections.Length - 1);
                uv[left] = uv[left + topCount] = new Vector2(0, along);
                uv[right] = uv[right + topCount] = new Vector2(1, along);
                if (i == sections.Length - 1) continue;
                indices.AddRange(new[]
                {
                    left, left + 2, right, right, left + 2, right + 2,
                    left + topCount, right + topCount, left + 2 + topCount,
                    right + topCount, right + 2 + topCount, left + 2 + topCount,
                    left, left + topCount, left + 2, left + 2, left + topCount, left + 2 + topCount,
                    right, right + 2, right + topCount, right + 2, right + 2 + topCount, right + topCount
                });
            }
            int last = topCount - 2;
            indices.AddRange(new[] { 0, 1, topCount, 1, 1 + topCount, topCount,
                last, last + topCount, last + 1, last + 1, last + topCount, last + 1 + topCount });
            var mesh = new Mesh { name = "Frosted ice tread", vertices = vertices, uv = uv, triangles = indices.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            meshes.Add(mesh);
            var go = new GameObject("Frosted ice tread") { layer = Layers.Surface };
            go.transform.SetParent(piece.Visual, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = ice;
            var ramp = go.AddComponent<MeshCollider>();
            ramp.convex = true;
            ramp.sharedMesh = mesh;
            // Traversal follows the tread; overlapping lips must not replace its structural hull contacts.
            ramp.excludeLayers = (1 << Layers.Block) | (1 << Layers.Surface);
            Shape(piece, ramp, null);
            VisualCount++;
        }

        void Join(Rigidbody a, Rigidbody b, Vector3 at, float nominalLimit, bool collide)
        {
            var joint = a.gameObject.AddComponent<FixedJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = b;
            joint.anchor = a.transform.InverseTransformPoint(at);
            joint.connectedAnchor = b.transform.InverseTransformPoint(at);
            joint.enableCollision = collide;
            joint.enablePreprocessing = false;
            joint.massScale = Mathf.Min(1, 10 * a.mass / b.mass);
            joint.connectedMassScale = Mathf.Min(1, 10 * b.mass / a.mass);
            joint.breakForce = joint.breakTorque = float.PositiveInfinity;
            float floor = JointFloor * 9.81f * Mathf.Min(a.mass, b.mass);
            glue.Add(new Glue { joint = joint, nominalLimit = nominalLimit, floor = floor });
        }

        void FitBearingSeats(NeedlefrostPiece[] pieces, Material ice, PhysicsMaterial friction)
        {
            var named = new Dictionary<string, NeedlefrostPiece>(pieces.Length);
            foreach (var piece in pieces) if (piece) named.Add(piece.name, piece);

            // These seats bridge measured gaps in the v18 colliders. They move with the upper members.
            void Seat(string member, string support, float x, float z, float bottom, float top, float width)
            {
                var upper = named[member];
                if (top - bottom > .025f)
                    BearingBox(upper, new Vector3(x, (bottom + top) * .5f, z),
                        new Vector3(width, top - bottom, width), ice, friction);
                var lower = named[support];
                var anchor = transform.TransformPoint(new Vector3(x, bottom, z));
                Join(upper.Body, lower.Body, anchor, 30 * 9.81f * Mathf.Min(upper.Body.mass, lower.Body.mass), true);
            }

            Seat("Terrace crystal 0", "Ice block t1 -8,-2", -47.016f, 1.131f, 2.383f, 2.486f, .35f);
            Seat("Terrace crystal 1", "Ice block t2 6,-2", 36.683f, 2.365f, 7.36f, 7.481f, .35f);
            Seat("Terrace crystal 2", "Ice block t2 7,-2", 40.407f, 2.483f, 7.401f, 7.47f, .35f);
            Seat("Terrace crystal 3", "Ice block t2 4,4", 25.56f, 39.293f, 7.392f, 7.479f, .35f);
            Seat("Terrace crystal 4", "Ice pier • support for Terrace crystal 4", 36.794f, 36.362f, 7.292f, 7.433f, .45f);
            Seat("Terrace crystal 6", "Ice block t2 -2,6", -14.415f, 49.177f, 7.351f, 7.44f, .35f);
            Seat("Terrace crystal 7", "Ice block t2 7,0", 39.644f, 16.805f, 7.264f, 7.452f, .35f);
            Seat("Terrace crystal 8", "Ice block t1 -2,8", -10.932f, 62.679f, 2.375f, 2.474f, .35f);
            Seat("Terrace crystal 10", "Ice block t2 5,4", 29.42f, 37.819f, 7.251f, 7.416f, .35f);
            Seat("Terrace crystal 11", "Ice block t1 -4,6", -26.61f, 49.778f, 2.356f, 2.493f, .35f);
            Seat("West terrace shelter pillar -2,1.6", "Ice block t2 -5,-4", -32.495f, -11.166f, 7.467f, 8f, .8f);
            Seat("West terrace shelter pillar 2,-1.6", "Ice block t2 -5,-4", -27.85f, -12.64f, 7.467f, 8f, .65f);
            Seat("West terrace shelter pillar 2,1.6", "Ice block t2 -5,-4", -28.562f, -9.777f, 7.467f, 8f, .8f);
            Seat("East terrace shelter pillar -2,-1.6", "Ice block t2 5,-5", 29.505f, -14.938f, 7.228f, 8f, .8f);
            Seat("East terrace shelter pillar 2,1.6", "Ice block t2 6,-4", 34.383f, -12.881f, 8f, 8f, .8f);
            Seat("Ice pier • support for Outer coast • inhabited ice arcade.002",
                "West sheltered parapet • separate deck block.003", -164.278f, 3.196f, 8.288f, 8.288f, 1f);

            const string ledge = "Terrace ledge -23,5,0-1";
            const string pier = "Ice pier • support for " + ledge;
            // This ledge's short pier overhangs the sloping terrace. Continue it to a discrete seabed pad.
            BearingBox(named[pier], new Vector3(-138f, -2.9475f, 26.1f), new Vector3(3.2f, 8.125f, 1.2f), ice, friction);
            var seabed = new GameObject("Seabed pad • west terrace ledge") { layer = Layers.Block };
            seabed.transform.SetParent(transform, false);
            seabed.transform.localPosition = new Vector3(-138f, -7.21f, 26.1f);
            var pad = seabed.AddComponent<BoxCollider>();
            pad.size = new Vector3(3.4f, .4f, 1.4f);
            pad.sharedMaterial = friction;
            pad.excludeLayers = 1 << Layers.Survivor;
            Seat(ledge, pier, -138f, 26.1f, 2.851f, 2.851f, 1f);
        }

        void BearingBox(NeedlefrostPiece member, Vector3 centre, Vector3 size, Material ice, PhysicsMaterial friction)
        {
            var footing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            footing.name = "Bearing ice";
            footing.layer = Layers.Block;
            footing.transform.SetParent(member.Visual, false);
            footing.transform.localPosition = centre - member.AuthoredLocalPosition;
            footing.transform.localScale = size;
            footing.GetComponent<MeshRenderer>().sharedMaterial = ice;
            Shape(member, footing.GetComponent<BoxCollider>(), friction);
            member.Body.mass += 920 * size.x * size.y * size.z;
        }

        NeedlefrostPiece Body(BodySpec spec, List<(Mesh mesh, int[] colours)> shapes, PhysicsMaterial friction, bool replica)
        {
            var go = new GameObject(spec.name) { layer = Layers.Block };
            go.transform.SetParent(transform, false); go.transform.localPosition = spec.p;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(1, spec.mass); rb.isKinematic = replica;
            rb.solverIterations = 16; rb.solverVelocityIterations = 6; rb.maxDepenetrationVelocity = .8f;
            rb.interpolation = RigidbodyInterpolation.Interpolate; rb.sleepThreshold = .005f;
            var piece = go.AddComponent<NeedlefrostPiece>(); piece.rigid = rb;
            piece.AuthoredLocalPosition = spec.p;
            piece.art = new GameObject("Visual").transform; piece.art.SetParent(go.transform, false);
            foreach (var box in spec.boxes)
            {
                var rotation = Quaternion.LookRotation(box.forward, box.up);
                if (spec.name == "Ice block t3 0,-5")
                {
                    // The platform fills the last stair riser. Keep its lower bearing and
                    // rear landing while clearing the part of its top that overlaps the steps.
                    var half = new Vector3(box.size.x, box.size.y, box.size.z * .5f);
                    var offset = rotation * Vector3.forward * (box.size.z * .25f);
                    AddImportedBox(piece, box.p + offset, half, rotation, friction);
                    const float stairCut = 1.35f;
                    AddImportedBox(piece, box.p - offset - rotation * Vector3.up * (.5f * stairCut),
                        half - Vector3.up * stairCut, rotation, friction);
                }
                else AddImportedBox(piece, box.p, box.size, rotation, friction);
            }
            foreach (int h in spec.hulls)
            {
                var shape = new GameObject("Hull") { layer = Layers.Block };
                shape.transform.SetParent(go.transform, false);
                var col = shape.AddComponent<MeshCollider>(); col.convex = true;
                col.sharedMesh = CrownSeatHull(spec.name, shapes[h].mesh);
                Shape(piece, col, friction);
            }
            bool mainCrown = spec.name == CrownSpire;
            foreach (int v in spec.visuals) Art(piece.art, shapes[v], mainCrown, spec.p);
            return piece;
        }

        static void AddImportedBox(NeedlefrostPiece piece, Vector3 position, Vector3 size, Quaternion rotation,
            PhysicsMaterial friction)
        {
            var shape = new GameObject("Shape") { layer = Layers.Block };
            shape.transform.SetParent(piece.transform, false);
            shape.transform.localPosition = position;
            shape.transform.localRotation = rotation;
            var collider = shape.AddComponent<BoxCollider>();
            collider.size = size;
            Shape(piece, collider, friction);
        }

        Mesh CrownSeatHull(string member, Mesh mesh)
        {
            if (member != CrownSpire && member != CrownBearing) return mesh;
            // The exported horizontal faces keep the crown upright after all its welds break.
            // The narrow eastern shoulder is a compression seat; intact braces resist tipping.
            bool spire = member == CrownSpire;
            var bounds = mesh.bounds;
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                var point = vertices[i];
                float fromSeat = spire ? point.y - bounds.min.y : bounds.max.y - point.y;
                float surround = Mathf.Lerp(.13f, 1f, Mathf.Clamp01(fromSeat / (spire ? 4f : 2.8f)));
                point.x = Mathf.Lerp(bounds.center.x + 1.3f, point.x, surround);
                point.z = Mathf.Lerp(bounds.center.z, point.z, surround);
                vertices[i] = point;
            }
            var fitted = Instantiate(mesh);
            fitted.name = "Needlefrost • narrow crown ice seat";
            fitted.vertices = vertices;
            fitted.RecalculateBounds();
            meshes.Add(fitted);
            return fitted;
        }

        static void Shape(NeedlefrostPiece piece, Collider col, PhysicsMaterial friction)
        {
            if (friction) col.sharedMaterial = friction;
            // Survivors climb and stand on the moving pieces themselves.
            col.includeLayers = 1 << Layers.Survivor; col.layerOverridePriority = 12;
            piece.shapes.Add(col); Climbables.Register(col, piece);
        }

        void Static(StaticSpec spec, List<(Mesh mesh, int[] colours)> shapes, PhysicsMaterial friction)
        {
            // Surface only collides with survivors. The submerged bearings must contact Block rigidbodies.
            bool seabed = spec.group == "seabed";
            var go = new GameObject(spec.name) { layer = seabed ? Layers.Block : Layers.Surface };
            go.transform.SetParent(transform, false);
            if (spec.collider >= 0)
            {
                var col = go.AddComponent<MeshCollider>(); col.convex = spec.convex; col.sharedMesh = shapes[spec.collider].mesh;
                if (friction) col.sharedMaterial = friction;
                if (seabed) col.excludeLayers = 1 << Layers.Survivor;
            }
            foreach (int v in spec.visuals) Art(go.transform, shapes[v]);
        }

        void Art(Transform owner, (Mesh mesh, int[] colours) art, bool mainCrown = false, Vector3? authoredPosition = null)
        {
            if (IsFigureMesh(art.colours)) return;
            var go = new GameObject("Art"); go.transform.SetParent(owner, false);
            if (authoredPosition.HasValue && pavingSlot >= 0 && Array.IndexOf(art.colours, pavingSlot) >= 0 &&
                materials[pavingSlot].HasProperty("_SurfaceFinish"))
                MapCourtyardPaving(art.mesh, authoredPosition.Value);
            go.AddComponent<MeshFilter>().sharedMesh = art.mesh;
            var mats = new Material[art.colours.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                int slot = Mathf.Clamp(art.colours[i], 0, materials.Count - 1);
                mats[i] = mainCrown && crownGlass && slot == sapphireRoofSlot ? crownGlass : materials[slot];
            }
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            VisualCount++;
        }

        bool IsFigureMesh(int[] colours) => colours.Length > 0 &&
            Array.TrueForAll(colours, slot => slot >= 0 && slot < figurePalette.Length && figurePalette[slot]);

        static void MapCourtyardPaving(Mesh mesh, Vector3 authoredPosition)
        {
            var bounds = mesh.bounds;
            bounds.center += authoredPosition;
            if (bounds.max.y < 2 || bounds.min.y > 16)
                return;
            bool forecourt = bounds.min.x < -122 && bounds.max.x > -157 && bounds.min.z < 12 && bounds.max.z > -27;
            bool link = bounds.min.x < -41 && bounds.max.x > -119 && bounds.min.z < 11 && bounds.max.z > 5;
            bool palace = bounds.min.x < 26 && bounds.max.x > -25 && bounds.min.z < -6 && bounds.max.z > -35;
            if (!forecourt && !link && !palace)
                return;

            // Imported visual meshes use no UVs and have separate collider meshes. Preserve the resting
            // coordinates on the surface so the artwork travels with individual slabs during collapse.
            const float pavingOffset = 256f;
            var vertices = mesh.vertices;
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var point = vertices[i] + authoredPosition;
                uv[i] = new Vector2(point.x + pavingOffset, point.z);
            }
            mesh.uv = uv;
        }

        // The castle owns its own body's colours: one tinted copy of the map's ice material per Blender material.
        static Material Paint(Material ice, Colour c)
        {
            var m = ice ? new Material(ice) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Needlefrost Blender • " + c.name;
            var colour = new Color(c.r, c.g, c.b, 1).gamma;
            string name = c.name.ToLowerInvariant();
            bool Has(string word) => name.Contains(word);
            // The exported palette names retain the authored surface roles even for procedural Blender materials.
            int surface = 2;
            float emission = 0;
            if (Has("compressed") || Has("blue ice bricks") || Has("sea ice")) surface = 1;
            if (Has("pearl ice wall")) colour = new Color(.64f, .73f, .85f);
            if (Has("shaded ice wall")) colour = new Color(.36f, .50f, .69f);
            if (Has("rime") || Has("snow") || Has("frost catching") || Has("frost silver") ||
                Has("foam") || Has("whitewater")) surface = 8;
            if (Has("spire")) { surface = 3; colour = new Color(.12f, .24f, .46f); }
            if (Has("crown") || Has("crystal") || Has("glitter"))
            {
                surface = 10;
                if (Has("blade")) colour = new Color(.22f, .51f, .79f);
                emission = Mathf.Min(c.glow, .16f);
            }
            if (Has("recess") || Has("gate front deep"))
            {
                surface = 2;
                colour = new Color(.10f, .20f, .32f);
            }
            if (Has("timber") || Has("ice planks") || Has("rigging") || Has("ship") && Has("translucent sea ice"))
            {
                surface = 4;
                if (Has("ice planks")) colour = new Color(.32f, .23f, .17f);
                if (Has("rigging")) colour = new Color(.15f, .13f, .12f);
                if (Has("translucent sea ice")) colour = new Color(.26f, .19f, .145f);
            }
            if (Has("sail") || Has("canvas") || Has("pennant") || Has("flag"))
            {
                surface = 5;
                if (Has("sail")) colour = new Color(.82f, .80f, .70f);
            }
            if (Has("brass") || Has("gold trim") || Has("iron"))
            {
                surface = 6;
                if (!Has("iron")) colour = new Color(.66f, .47f, .24f);
            }
            if (Has("figure") || Has("villager")) surface = 9;
            if (Has("window") || Has("lantern") || Has("cyan ice light") || Has("cyan gate light") ||
                Has("cyan sigil") || Has("ravine water"))
            {
                surface = 7;
                bool cyan = Has("cyan") || Has("ravine");
                colour = cyan ? new Color(.11f, .54f, .83f) : new Color(1f, .49f, .16f);
                emission = cyan ? .62f : 1.2f;
            }
            if (Has("ravine water"))
            {
                surface = 11;
                colour = new Color(.08f, .31f, .48f);
            }
            if (Has("gate front deep"))
            {
                surface = 13;
                colour = new Color(.13f, .26f, .43f);
            }
            if (m.HasProperty("_SurfaceFinish"))
            {
                m.SetColor("_Tint", colour);
                m.SetFloat("_SurfaceFinish", surface);
                m.SetFloat("_FinishEmission", emission);
                if (Has("rose window") && m.HasProperty("_RoseWindow"))
                    m.SetFloat("_RoseWindow", 1);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            if (m.HasProperty("_Color")) m.SetColor("_Color", colour);
            if (emission > 0 && m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", colour * emission); }
            return m;
        }

        List<(Mesh, int[])> ReadMeshes(byte[] bytes)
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
                var mesh = new Mesh { name = "Needlefrost Blender piece " + m };
                if (vc > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.vertices = verts; mesh.subMeshCount = subs;
                var colours = new int[subs];
                for (int s = 0; s < subs; s++)
                {
                    colours[s] = reader.ReadInt32();
                    var idx = new int[reader.ReadInt32()];
                    for (int i = 0; i < idx.Length; i++) idx[i] = reader.ReadInt32();
                    mesh.SetTriangles(idx, s, false);
                }
                if (normals != null) mesh.normals = normals;
                mesh.RecalculateBounds();
                meshes.Add(mesh); list.Add((mesh, colours));
            }
            return list;
        }

        void FixedUpdate()
        {
            // Sample after the initial contact impulse and while the heavy joints settle.
            // Blender's nominal limits cannot cap a joint below the rest load that PhysX actually measures.
            if (settleAt <= 0) return;
            if (Time.time >= settleAt - 3f)
                foreach (var g in glue)
                    if (g.joint) { g.load = Mathf.Max(g.load, g.joint.currentForce.magnitude); g.twist = Mathf.Max(g.twist, g.joint.currentTorque.magnitude); }
            if (Time.time < settleAt) return;
            settleAt = 0;
            foreach (var g in glue)
                if (g.joint)
                {
                    float safeForce = g.load * LoadMargin;
                    float safeTorque = g.twist * LoadMargin;
                    if (safeForce > g.nominalLimit || safeTorque > g.nominalLimit) LimitsAboveBlender++;
                    g.joint.breakForce = Mathf.Max(safeForce, Mathf.Min(g.floor, g.nominalLimit));
                    g.joint.breakTorque = Mathf.Max(safeTorque, Mathf.Min(g.floor * .75f, g.nominalLimit));
                }
        }

        // A clear, upward-facing top of a landing, court or deck above the water, cycling through them.
        public bool TrySpawn(float waterHeight, out Vector3 feet)
        {
            feet = default;
            var physics = gameObject.scene.GetPhysicsScene();
            for (int n = 0; n < landings.Count; n++)
            {
                var top = transform.TransformPoint(landings[(landingCursor + n) % landings.Count]) + Vector3.up * 12;
                if (!TrySpawnAt(physics, top, 30, waterHeight, out feet)) continue;
                landingCursor = (landingCursor + n + 1) % landings.Count;
                return true;
            }
            // If a collapse removes the authored landings, use a surviving dry piece with real
            // footing and headroom. Do not guess a floor from the original map bounds.
            for (int n = 0; n < spawnSupports.Count; n++)
            {
                int index = (fallbackCursor + n) % spawnSupports.Count;
                var piece = spawnSupports[index];
                if (!piece || !piece.gameObject.activeInHierarchy || !StableSpawnSupport(piece.Body)) continue;
                foreach (var shape in piece.Shapes)
                {
                    if (!shape || !shape.enabled) continue;
                    var bounds = shape.bounds;
                    if (bounds.max.y <= waterHeight + .35f || Mathf.Min(bounds.size.x, bounds.size.z) < 1) continue;
                    var top = new Vector3(bounds.center.x, bounds.max.y + .2f, bounds.center.z);
                    if (!TrySpawnAt(physics, top, bounds.size.y + .4f, waterHeight, out feet)) continue;
                    fallbackCursor = (index + 1) % spawnSupports.Count;
                    return true;
                }
            }
            return false;
        }

        bool TrySpawnAt(PhysicsScene physics, Vector3 top, float range, float waterHeight, out Vector3 feet)
        {
            feet = default;
            const int mask = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            if (!physics.Raycast(top, Vector3.down, out var hit, range, mask, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .85f || hit.point.y <= waterHeight + .35f ||
                !Climbables.TryGet(hit.collider, out var climbable) || !climbable.CanClimb || !StableSpawnSupport(hit.rigidbody))
                return false;
            var at = hit.point + Vector3.up * .08f;
            if (physics.OverlapCapsule(at + Vector3.up * .2f, at + Vector3.up * .95f, .18f, spawnObstruction,
                mask | (1 << Layers.Survivor), QueryTriggerInteraction.Ignore) > 0) return false;
            feet = at;
            return true;
        }

        static bool StableSpawnSupport(Rigidbody body) =>
            body && (body.isKinematic || body.linearVelocity.sqrMagnitude <= 1 && body.angularVelocity.sqrMagnitude <= .25f);

        void OnDestroy()
        {
            if (stairInlay) Destroy(stairInlay);
            if (crownGlass) Destroy(crownGlass);
            foreach (var m in meshes) if (m) Destroy(m);
            foreach (var m in materials) if (m) Destroy(m);
        }
    }
}
