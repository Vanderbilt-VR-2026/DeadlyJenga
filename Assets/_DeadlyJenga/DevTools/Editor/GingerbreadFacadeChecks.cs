using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class GingerbreadMatchFlowChecks
    {
        readonly struct FacadeBuilding
        {
            public readonly string Name;
            public readonly Vector3 Origin;
            public readonly float Yaw, Width, Door;
            public FacadeBuilding(string name, Vector3 origin, float yaw, float width, float door = 0)
            { Name = name; Origin = origin; Yaw = yaw; Width = width; Door = door; }

            public Vector3 Point(GingerbreadKingdom map, Vector3 local) =>
                map.transform.TransformPoint(Origin + Direction(local));
            public Vector3 Direction(Vector3 local) => Quaternion.Euler(0, -Yaw, 0) * local;
        }

        // Origin, yaw, width and door are the original stacked-house layout, in Unity coordinates.
        static readonly FacadeBuilding[] FacadeBuildings =
        {
            new("Peppermint Stack", new Vector3(-14.1879f, .052f, -28.6162f), 156, 4.8f),
            new("Evergreen Court", new Vector3(-24.3482f, .052f, 4.9823f), 156, 4.15f, .68f),
            new("Lantern Lofts", new Vector3(15.5480f, .052f, -2.5936f), 201, 4.8f),
        };

        static IEnumerator AuditFacades(CastlePlaySession session, GingerbreadKingdom map)
        {
            var survivor = session.Survivor();
            var saved = new Pose(survivor.transform.position, survivor.transform.rotation);
            try
            {
                foreach (var building in FacadeBuildings)
                {
                    string slug = building.Name.ToLowerInvariant().Replace(' ', '-');
                    var side = new Vector3(-building.Width / 2, .102f, 1.05f);
                    var door = new Vector3(building.Door, .102f, -2.85f);
                    var rear = new Vector3(0, 2.22f, 2.85f);
                    yield return ApproachFacade(survivor, map, building, slug + "-side", side, Vector3.right, false, true);
                    yield return ApproachFacade(survivor, map, building, slug + "-door", door, Vector3.forward, true, false);
                    yield return ApproachFacade(survivor, map, building, slug + "-inside-rear", rear, Vector3.forward, false, true);
                    AuditFacadeFaces(map, building, slug);
                }
            }
            finally { survivor.Place(saved.position, saved.rotation); }
        }

        static IEnumerator ApproachFacade(CastleSurvivor survivor, GingerbreadKingdom map, FacadeBuilding building,
            string label, Vector3 target, Vector3 localDirection, bool opening, bool capture)
        {
            Vector3 wall = building.Point(map, target);
            Vector3 direction = map.transform.TransformDirection(building.Direction(localDirection)).normalized;
            Vector3 initial = wall - direction * 1.05f;
            survivor.Place(initial + Vector3.up * .05f, Quaternion.LookRotation(direction));
            yield return Wait(.22f);
            var start = survivor.transform.position;
            if (capture)
            {
                var eye = start + Vector3.up * 1.56f;
                Shot("facade-" + label, eye, wall + Vector3.up * 1.25f, 65);
            }

            int mask = ~(1 << Layers.Survivor);
            var hits = Physics.RaycastAll(start + Vector3.up * 1.24f, direction, 1.95f, mask, QueryTriggerInteraction.Ignore);
            var contact = hits.OrderBy(h => h.distance).FirstOrDefault();
            bool host = contact.collider && contact.collider.attachedRigidbody &&
                contact.collider.attachedRigidbody.name.StartsWith(building.Name, StringComparison.Ordinal);
            var driver = new StreetWalkDriver { direction = direction };
            var prior = survivor.InputDriver;
            bool suspended = survivor.InputSuspended, driven = survivor.externallyDriven;
            survivor.InputDriver = driver;
            survivor.externallyDriven = true;
            try
            {
                for (float end = Time.time + .85f, cap = Time.realtimeSinceStartup + 35;
                    Time.time < end && Time.realtimeSinceStartup < cap; )
                {
                    survivor.InputSuspended = false;
                    if (Vector3.Dot(survivor.transform.position - wall, direction) > .65f) break;
                    yield return null;
                }
            }
            finally
            {
                survivor.InputDriver = prior;
                survivor.externallyDriven = driven;
                survivor.InputSuspended = suspended;
            }
            Vector3 finish = survivor.transform.position;
            float cross = Vector3.Dot(finish - wall, direction);
            float travel = Vector3.Dot(finish - start, direction);
            string first = contact.collider ? (contact.collider.attachedRigidbody ? contact.collider.attachedRigidbody.name : contact.collider.name) : "none";
            Line($"FACADE MOTOR {label}: {start} -> {finish}; travel={travel:F3} cross={cross:F3} input={driver.reads} first={first}");
            bool validGround = Mathf.Abs(start.y - initial.y) < .32f && Mathf.Abs(finish.y - initial.y) < .38f;
            AuditCheck(driver.reads > 2 && AliveNow(survivor) && validGround &&
                (opening ? cross > .35f : host && travel > .25f && cross < -.03f),
                $"Real survivor {(opening ? "walks through the authored entrance" : "stops at the authored solid wall")} at {label}");
        }

        static void AuditFacadeFaces(GingerbreadKingdom map, FacadeBuilding building, string label)
        {
            var sampleFaces = new[]
            {
                ("corner-return", new Vector3(-building.Width/2, 1.28f, 2.43f), Vector3.left),
                ("second-floor-rear", new Vector3(0, 3.4f, 2.85f), Vector3.forward),
                ("second-floor-window-edge", new Vector3(-building.Width * .27f + .47f, 3.36f, 2.85f), Vector3.forward),
                ("upper-floor-underside", new Vector3(.84f, 2.22f, .25f), Vector3.up),
            };
            foreach (var (name, position, normal) in sampleFaces)
            {
                var from = building.Point(map, position);
                var n = map.transform.TransformDirection(building.Direction(normal));
                bool exterior = SolidFaceOnRay(map, building.Name, from + n * .48f, -n, .94f);
                bool interior = SolidFaceOnRay(map, building.Name, from - n * .48f, n, .94f);
                Line($"FACADE FACES {label}-{name}: outside={exterior} inside={interior}");
                AuditCheck(exterior && interior, $"Authored {name} has visible faces from both playable sides at {label}");
            }
        }

        static bool SolidFaceOnRay(GingerbreadKingdom map, string owner, Vector3 origin, Vector3 direction, float distance)
        {
            var ray = new Ray(origin, direction);
            foreach (var piece in Pieces(map).Where(p => p.name.StartsWith(owner, StringComparison.Ordinal)))
            {
                foreach (var filter in piece.Visual.GetComponentsInChildren<MeshFilter>())
                {
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (!renderer || !renderer.enabled || !filter.sharedMesh ||
                        !renderer.bounds.IntersectRay(ray, out float near) || near > distance)
                        continue;
                    var matrix = filter.transform.localToWorldMatrix;
                    var mesh = filter.sharedMesh;
                    var vertices = mesh.vertices;
                    for (int slot = 0; slot < mesh.subMeshCount; slot++)
                    {
                        if (slot >= renderer.sharedMaterials.Length || !renderer.sharedMaterials[slot]) continue;
                        var triangles = mesh.GetTriangles(slot);
                        for (int i = 0; i < triangles.Length; i += 3)
                        {
                            var a = matrix.MultiplyPoint3x4(vertices[triangles[i]]);
                            var b = matrix.MultiplyPoint3x4(vertices[triangles[i + 1]]);
                            var c = matrix.MultiplyPoint3x4(vertices[triangles[i + 2]]);
                            if (FrontTriangle(ray, distance, a, b, c)) return true;
                        }
                    }
                }
            }
            return false;
        }

        static bool FrontTriangle(Ray ray, float distance, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, p = Vector3.Cross(ray.direction, ac);
            float determinant = Vector3.Dot(ab, p);
            if (determinant < .000001f) return false;
            Vector3 translated = ray.origin - a;
            float u = Vector3.Dot(translated, p) / determinant;
            if (u < -.0001f || u > 1.0001f) return false;
            Vector3 q = Vector3.Cross(translated, ab);
            float v = Vector3.Dot(ray.direction, q) / determinant;
            if (v < -.0001f || u + v > 1.0001f) return false;
            float t = Vector3.Dot(ac, q) / determinant;
            return t >= 0 && t <= distance;
        }
    }
}
