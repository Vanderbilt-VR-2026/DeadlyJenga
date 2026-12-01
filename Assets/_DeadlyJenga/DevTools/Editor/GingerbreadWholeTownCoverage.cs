using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class GingerbreadMatchFlowChecks
    {
        [Serializable] sealed class AuditLayout { public AuditBody[] bodies; public AuditStatic[] statics; }
        [Serializable] sealed class AuditBody
        {
            public string name;
            public Vector3 p;
            public float mass;
            public bool independent;
            public int[] visuals, hulls;
            public AuditBox[] boxes;
        }
        [Serializable] sealed class AuditBox { public Vector3 p, size, forward, up; }
        [Serializable] sealed class AuditStatic { public string name, group; public int visual, collider; }

        static void AuditWholeTown(GingerbreadKingdom map, string label)
        {
            string path = Folder + "/coverage-" + label + ".tsv";
            using var report = new StreamWriter(path);
            report.WriteLine("part\tauthored item\truntime host\tbinding\tvisual meshes\tcolliders\tsurface hits\tstatus");
            var checkedShaders = new Dictionary<Shader, bool>();
            int bodyRows = 0, staticRows = 0, hostedRows = 0, failedRows = 0;
            foreach (var partName in new[] { "GingerbreadPhysicsTown", "GingerbreadPhysicsCastle", "GingerbreadPhysicsBigBen" })
            {
                var asset = Resources.Load<TextAsset>(partName);
                var layout = JsonUtility.FromJson<AuditLayout>(asset.text);
                var part = map.GetComponentsInChildren<Transform>().Single(t => t.name == partName);
                var roots = part.GetComponentsInChildren<GingerbreadPiece>().ToDictionary(p => p.name);
                var specs = layout.bodies.ToDictionary(b => b.name);
                var ownership = new Dictionary<string, HashSet<Collider>>();
                var parts = part.GetComponentsInChildren<MeshFilter>()
                    .Where(f => f.sharedMesh && f.sharedMesh.name.StartsWith("Blender piece ", StringComparison.Ordinal))
                    .ToDictionary(f => f.sharedMesh.name);

                foreach (var source in layout.bodies)
                {
                    var mounted = source.visuals.Select(i => parts.GetValueOrDefault("Blender piece " + i)).ToArray();
                    var piece = mounted.FirstOrDefault(f => f)?.GetComponentInParent<GingerbreadPiece>();
                    bool visual = piece && mounted.Length > 0 && mounted.All(f =>
                        f && f.GetComponentInParent<GingerbreadPiece>() == piece && Renders(f, checkedShaders));
                    bool requiredIndependent = source.mass > 3 || source.independent;
                    bool own = piece && piece.name == source.name;
                    bool hostMatches = piece && roots.ContainsKey(piece.name) &&
                        (own || !requiredIndependent && specs[piece.name].mass > source.mass);
                    if (visual)
                    {
                        var visualShift = source.p - specs[piece.name].p;
                        visual = mounted.All(f => f.transform.parent == piece.Visual &&
                            Close(f.transform.localPosition, visualShift));
                    }
                    int contacts = 0, matched = 0;
                    if (piece)
                    {
                        if (!ownership.TryGetValue(piece.name, out var used))
                            ownership[piece.name] = used = new HashSet<Collider>();
                        var shift = source.p - specs[piece.name].p;
                        foreach (var box in source.boxes)
                        {
                            var shape = piece.Shapes.OfType<BoxCollider>().FirstOrDefault(c => !used.Contains(c) &&
                                Close(c.transform.localPosition, shift + box.p) && Close(c.size, box.size) &&
                                Quaternion.Angle(c.transform.localRotation, Quaternion.LookRotation(box.forward, box.up)) < .15f);
                            Record(shape, piece, used, ref matched, ref contacts);
                        }
                        foreach (int index in source.hulls)
                        {
                            var shape = piece.Shapes.OfType<MeshCollider>().FirstOrDefault(c => !used.Contains(c) &&
                                c.convex && c.sharedMesh && c.sharedMesh.name == "Blender piece " + index &&
                                Close(c.transform.localPosition, shift));
                            Record(shape, piece, used, ref matched, ref contacts);
                        }
                    }
                    bool contact = matched == source.boxes.Length + source.hulls.Length && matched > 0 && contacts == matched;
                    bool ok = visual && hostMatches && contact && !piece.Body.isKinematic;
                    report.WriteLine($"{partName}\t{source.name}\t{(piece ? piece.name : "")}\t{(own ? "independent" : "compound")}\t{mounted.Count(f => f)}\t{matched}\t{contacts}\t{(ok ? "OK" : $"FAIL visual={visual} host={hostMatches} contact={contact}")}");
                    bodyRows++;
                    if (!own) hostedRows++;
                    if (!ok) failedRows++;
                }
                if (ownership.Sum(p => p.Value.Count) != roots.Values.Sum(p => p.Shapes.Count))
                {
                    report.WriteLine($"{partName}\tUnaccounted dynamic collider\t\t\t\t\t\tFAIL");
                    failedRows++;
                }
                foreach (var source in layout.statics)
                {
                    var filter = parts.GetValueOrDefault("Blender piece " + source.visual);
                    var collider = filter ? filter.GetComponentInParent<MeshCollider>() : null;
                    bool bound = collider && collider.enabled && !collider.isTrigger && !collider.attachedRigidbody &&
                        collider.sharedMesh && collider.sharedMesh.name == "Blender piece " + source.collider &&
                        collider.name == source.name;
                    bool hit = bound && HasContact(collider);
                    bool ok = filter && Renders(filter, checkedShaders) && hit;
                    report.WriteLine($"{partName}\t{source.name}\t{source.name}\t{source.group}\t{(filter ? 1 : 0)}\t{(bound ? 1 : 0)}\t{(hit ? 1 : 0)}\t{(ok ? "OK" : "FAIL")}");
                    staticRows++;
                    if (!ok) failedRows++;
                }
            }
            report.Flush();
            Line($"COVERAGE {label}: {bodyRows} authored structural/dressing records, {hostedRows} compound, {staticRows} static route/dressing records, {failedRows} gaps. {path}");
            AuditCheck(failedRows == 0, "Every imported Town, Castle and Big Ben record has its expected active renderer, host and usable collider shapes");
        }

        static bool AuditCheck(bool ok, string message)
        {
            if (!ok) failed = true;
            Line((ok ? "PASS " : "FAIL ") + message);
            return ok;
        }

        static bool Close(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < .000001f;

        static bool Renders(MeshFilter filter, Dictionary<Shader, bool> shaders)
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            var mesh = filter.sharedMesh;
            if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                !mesh || mesh.vertexCount < 3 || mesh.bounds.size.sqrMagnitude <= 0)
                return false;
            var materials = renderer.sharedMaterials;
            if (materials.Length != mesh.subMeshCount) return false;
            for (int i = 0; i < materials.Length; i++)
            {
                var shader = materials[i] ? materials[i].shader : null;
                if (!shader || mesh.GetIndexCount(i) == 0) return false;
                if (!shaders.TryGetValue(shader, out bool valid))
                    shaders[shader] = valid = shader.isSupported && !ShaderUtil.ShaderHasError(shader);
                if (!valid) return false;
            }
            return true;
        }

        static void Record(Collider shape, GingerbreadPiece piece, HashSet<Collider> used, ref int matches, ref int hits)
        {
            if (!shape) return;
            used.Add(shape);
            if (!shape.enabled || shape.isTrigger || !shape.gameObject.activeInHierarchy ||
                shape.attachedRigidbody != piece.Body || (shape.includeLayers.value & (1 << Layers.Survivor)) == 0)
                return;
            matches++;
            if (HasContact(shape)) hits++;
        }

        static bool HasContact(Collider shape)
        {
            if (FindSurface(shape)) return true;
            if (!(shape is MeshCollider collider) || !collider.sharedMesh) return false;
            var mesh = collider.sharedMesh;
            var vertices = mesh.vertices;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var indices = mesh.GetTriangles(sub);
                int stride = Mathf.Max(1, indices.Length / 144) * 3;
                for (int i = 0; i + 2 < indices.Length; i += stride)
                {
                    var a = collider.transform.TransformPoint(vertices[indices[i]]);
                    var b = collider.transform.TransformPoint(vertices[indices[i + 1]]);
                    var c = collider.transform.TransformPoint(vertices[indices[i + 2]]);
                    var n = Vector3.Cross(b - a, c - a).normalized;
                    if (n.sqrMagnitude < .5f) continue;
                    var center = (a + b + c) / 3;
                    float reach = shape.bounds.extents.magnitude + .05f;
                    if (shape.Raycast(new Ray(center + n * reach, -n), out _, 2 * reach) ||
                        shape.Raycast(new Ray(center - n * reach, n), out _, 2 * reach)) return true;
                }
            }
            return false;
        }

        static IEnumerator AuditUpperRoutes(CastlePlaySession session, GingerbreadKingdom map)
        {
            var survivor = session.Survivor();
            var saved = new Pose(survivor.transform.position, survivor.transform.rotation);
            var bridge = Pieces(map).Single(p => p.name.StartsWith("DROP | Independent deck span.001", StringComparison.Ordinal));
            var deck = bridge.Shapes.OfType<BoxCollider>().OrderByDescending(s => s.size.x).First();
            var direction = -Vector3.ProjectOnPlane(deck.transform.right, Vector3.up).normalized;
            var deckStart = deck.bounds.center - direction * 1.35f;
            yield return WalkAuthoredSurface(survivor, bridge, deckStart, direction, 2.5f, "west bridge deck");
            var bridgeEye = survivor.ViewCamera.transform.position;
            Shot("17-west-bridge-player-eye", bridgeEye, bridgeEye + direction, 62);

            var floor = Pieces(map).First(p => p.name.StartsWith("Biscuit floor 3 | coverage body ", StringComparison.Ordinal));
            var floorShape = floor.Shapes.OrderByDescending(s => s.bounds.size.x * s.bounds.size.z).First();
            var inside = floorShape.bounds.center;
            var heading = Vector3.ProjectOnPlane(floorShape.transform.forward, Vector3.up).normalized;
            yield return WalkAuthoredSurface(survivor, floor, inside - heading * .75f, heading, 1.25f, "upper interior floor");
            var eye = survivor.ViewCamera.transform.position;
            Shot("18-upper-interior-player-eye", eye, eye + heading + Vector3.up * .06f, 65);
            var roof = Pieces(map).Single(p => p.name == WorkshopRoof);
            // Stay parallel to the long axis of the workshop slab, between the eave and ridge.
            var roofStart = map.transform.TransformPoint(new Vector3(-21.91f, 5.35f, 46.15f));
            var roofHeading = map.transform.TransformDirection(new Vector3(-.682f, 0, -.731f).normalized);
            yield return WalkAuthoredSurface(survivor, roof, roofStart, roofHeading, 1.4f, "workshop sloped roof");
            var roofEye = survivor.ViewCamera.transform.position;
            Shot("24-workshop-roof-player-eye", roofEye, roofEye + roofHeading - Vector3.up * .3f, 63);

            survivor.Place(saved.position, saved.rotation);
            yield return Wait(.35f);
            var rear = roof.GetComponentInChildren<MeshRenderer>().bounds.center;
            ShotFromTerrain("19-workshop-rear", rear, new Vector3(-6, 0, 7), roof.Body);

            const string lintelFloor = "Biscuit floor 2.009 | body 00086";
            var host = Pieces(map).SingleOrDefault(p => p.name == lintelFloor);
            var lintel = host ? host.Shapes.OfType<MeshCollider>()
                .SingleOrDefault(c => c.sharedMesh && c.sharedMesh.name == "Blender piece 1961") : null;
            var edge = host ? host.Visual.GetComponentsInChildren<MeshFilter>()
                .SingleOrDefault(f => f.sharedMesh && f.sharedMesh.name == "Blender piece 1960") : null;
            if (AuditCheck(lintel && edge && lintel.attachedRigidbody == host.Body && HasContact(lintel),
                    "Exposed Orange Peel Lodge lintel art and usable contact share its authored biscuit floor host"))
            {
                var edgeCenter = edge.GetComponent<MeshRenderer>().bounds.center;
                ShotFromTerrain("22-orange-peel-lintel", edgeCenter, new Vector3(-3.1f, 0, -3.4f));
            }
        }

        static IEnumerator PullKeepCarrier(GingerbreadKingdom map, GameObject hand)
        {
            var carriers = Pieces(map).Where(p => p.name.StartsWith("Castle towers |", StringComparison.Ordinal) &&
                (p.name.EndsWith("body 00054", StringComparison.Ordinal) || p.name.EndsWith("body 00065", StringComparison.Ordinal)))
                .OrderBy(p => p.name).ToArray();
            if (!AuditCheck(carriers.Length == 2, "Both authored keep carriers exist"))
                yield break;
            int mask = (1 << Layers.Block) | (1 << Layers.Surface);
            foreach (var carrier in carriers)
            {
                if (!TryExposedCarrierFace(carrier, mask, out var hit, out var outward))
                {
                    AuditCheck(false, $"Found exposed keep carrier contact on {carrier.name}");
                    continue;
                }
                var start = carrier.Body.position;
                var seams = map.GetComponentsInChildren<FixedJoint>().Where(j =>
                    j.gameObject == carrier.gameObject || j.connectedBody == carrier.Body).ToArray();
                if (!AuditCheck(carrier.TryStartGrab(hand, hit.point), $"The hand grabs exposed keep carrier {carrier.name}"))
                    continue;
                try
                {
                    for (float begin = Time.time, cap = Time.realtimeSinceStartup + 60;
                        Time.time - begin < 2 && Time.realtimeSinceStartup < cap;)
                    {
                        carrier.Hold(hit.point + outward * Mathf.Min(8, (Time.time - begin) * 4));
                        yield return null;
                    }
                }
                finally { carrier.Release(); }
                yield return Wait(.45f);
                Line($"KEEP CARRIER {carrier.name}: face={hit.point} travel={Vector3.Distance(start, carrier.Body.position):F2} m seams={seams.Count(j => j)}/{seams.Length}");
            }
        }

        static bool TryExposedCarrierFace(GingerbreadPiece carrier, int mask, out RaycastHit hit, out Vector3 outward)
        {
            foreach (var shape in carrier.Shapes.OrderBy(c => Mathf.Abs(c.bounds.center.y - 5)))
            {
                Bounds bounds = shape.bounds;
                foreach (var side in new[] { Vector3.left, Vector3.right, Vector3.back, Vector3.forward })
                {
                    Vector3 eye = bounds.center + side * (bounds.extents.magnitude + 8);
                    if (Physics.Raycast(eye, -side, out hit, bounds.extents.magnitude + 12, mask, QueryTriggerInteraction.Ignore) &&
                        hit.collider.attachedRigidbody == carrier.Body)
                    {
                        outward = side;
                        return true;
                    }
                }
            }
            hit = default;
            outward = default;
            return false;
        }

        static IEnumerator DropWestBridge(GingerbreadKingdom map, GameObject hand)
        {
            var span = Pieces(map).Single(p => p.name.StartsWith("DROP | Independent deck span.001", StringComparison.Ordinal));
            var support = Pieces(map).Single(p => p.name.StartsWith("PULL | Removable central bearing.001", StringComparison.Ordinal));
            var post = support.Shapes.OfType<BoxCollider>().First();
            var start = span.Body.position;
            var outward = Vector3.ProjectOnPlane(post.transform.forward, Vector3.up).normalized;
            var ray = new Ray(post.bounds.center + outward * 3, -outward);
            if (!AuditCheck(post.Raycast(ray, out var contact, 4) && support.TryStartGrab(hand, contact.point),
                    "The hand can contact and grab the west bridge central bearing"))
                yield break;
            var prior = support.Body.position;
            try
            {
                for (float begin = Time.time, cap = Time.realtimeSinceStartup + 60;
                    Time.time - begin < 1.4f && Time.realtimeSinceStartup < cap;)
                {
                    support.Hold(contact.point + outward * Mathf.Min(5, (Time.time - begin) * 4));
                    yield return null;
                }
            }
            finally { support.Release(); }
            yield return Wait(1.4f);
            float drop = start.y - span.Body.position.y;
            float carried = Vector3.Dot(support.Body.position - prior, outward);
            Line($"BRIDGE central bearing removed {carried:F2} m, independent deck drop {drop:F2} m, deck {start} -> {span.Body.position}");
            Shot("26-west-bridge-span-drop", start + outward * 4 + Vector3.up * 2, start - Vector3.up, 63);
            AuditCheck(carried > 1 && drop > .5f, "Removing the west bridge bearing drops its independent deck");
        }

        static void ShotFromTerrain(string name, Vector3 target, Vector3 offset, Rigidbody subject = null)
        {
            int mask = (1 << Layers.Block) | (1 << Layers.Surface);
            Vector3 eye = default;
            var offsets = subject ? new[] { 1f, .7f, 1.35f, 1.7f } : new[] { 1f };
            var heights = subject ? new[] { 5.5f, 7f, 9f, 11f } : new[] { 1.65f };
            foreach (float height in heights)
                foreach (float scale in offsets)
                    foreach (int angle in new[] { 0, 24, -24, 48, -48, 72, -72 })
                    {
                        eye = target + Quaternion.AngleAxis(angle, Vector3.up) * (offset * scale);
                        eye.y = 35;
                        if (!Physics.Raycast(eye, Vector3.down, out var ground, 40, 1, QueryTriggerInteraction.Ignore))
                            continue;
                        eye.y = ground.point.y + height;
                        if (Physics.CheckSphere(eye, .32f, mask, QueryTriggerInteraction.Ignore))
                            continue;
                        var across = Vector3.Cross(Vector3.up, target - eye).normalized;
                        if (!ClearSightLine(eye, target, mask, subject) ||
                            (subject && (!ClearSightLine(eye, target + across * 1.5f - Vector3.up, mask, subject) ||
                                !ClearSightLine(eye, target - across * 1.5f - Vector3.up, mask, subject))))
                            continue;
                        Line($"PASS Capture {name} clears the terrain at +{height:F2} m");
                        Shot(name, eye, target, 62);
                        return;
                    }
            AuditCheck(false, $"Capture {name} has a clear view above the terrain");
        }

        static bool ClearSightLine(Vector3 eye, Vector3 target, int mask, Rigidbody subject) =>
            !Physics.Linecast(eye, Vector3.Lerp(eye, target, .9f), out var hit, mask, QueryTriggerInteraction.Ignore) ||
            (subject && hit.collider.attachedRigidbody == subject);

        static IEnumerator WalkAuthoredSurface(CastleSurvivor survivor, GingerbreadPiece piece, Vector3 from,
            Vector3 direction, float distance, string label)
        {
            Vector3 origin = new Vector3(from.x, piece.Shapes.Max(c => c.bounds.max.y) + .2f, from.z);
            var ray = new Ray(origin, Vector3.down);
            var hit = piece.Shapes.Select(c => c.Raycast(ray, out var contact, 5) ? contact : default)
                .Where(h => h.collider && h.normal.y > .7f).OrderBy(h => h.distance).FirstOrDefault();
            if (!AuditCheck(hit.collider, $"Found a walkable contact on {label} at {from}"))
                yield break;
            survivor.Place(hit.point + Vector3.up * .06f, Quaternion.LookRotation(direction));
            yield return Wait(.25f);
            var start = survivor.transform.position;
            var driver = new StreetWalkDriver { direction = direction };
            var prior = survivor.InputDriver;
            bool suspended = survivor.InputSuspended, driven = survivor.externallyDriven;
            survivor.InputDriver = driver;
            survivor.externallyDriven = true;
            try
            {
                for (float until = Time.time + 1.6f, cap = Time.realtimeSinceStartup + 60;
                    Time.time < until && Time.realtimeSinceStartup < cap &&
                    Vector3.Dot(survivor.transform.position - start, direction) < distance; )
                {
                    survivor.InputSuspended = false;
                    yield return null;
                }
            }
            finally
            {
                survivor.InputDriver = prior;
                survivor.externallyDriven = driven;
                survivor.InputSuspended = suspended;
            }
            var end = survivor.transform.position;
            bool onPiece = Physics.Raycast(end + Vector3.up * .45f, Vector3.down, out var landed, .8f,
                (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore) &&
                landed.collider.attachedRigidbody == piece.Body && landed.normal.y > .7f;
            Line($"UPPER {label}: {start} -> {end}, input={driver.reads}, grounded={survivor.Grounded}, contact={(landed.collider ? landed.collider.name : "none")}");
            AuditCheck(driver.reads > 2 && AliveNow(survivor) && onPiece &&
                Vector3.Dot(end - start, direction) >= distance - .1f, $"Live survivor traverses {label} on its authored Rigidbody");
        }
    }
}
