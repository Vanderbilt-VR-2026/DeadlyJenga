using System;
using System.Collections;
using System.Collections.Generic;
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

        static Dictionary<string, Vector3> facadePivots;

        static Vector3 FacePoint(GingerbreadPiece host, Vector3 authored) =>
            host.transform.TransformPoint(authored - facadePivots[host.name]);

        static GingerbreadPiece StoryHost(GingerbreadKingdom map, FacadeBuilding building, int storey)
        {
            string name = $"{building.Name} | solid shell {storey:D2} | body ";
            return Pieces(map).Single(p => p.name == building.Name || p.name.StartsWith(name, StringComparison.Ordinal));
        }

        static IEnumerator AuditFacades(CastlePlaySession session, GingerbreadKingdom map)
        {
            var layout = JsonUtility.FromJson<AuditLayout>(Resources.Load<TextAsset>("GingerbreadPhysicsTown").text);
            facadePivots = layout.bodies.ToDictionary(b => b.name, b => b.p);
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
                    yield return ApproachFacade(survivor, map, building, slug + "-door", door, Vector3.forward, true, !FacadeOnly);
                    yield return ApproachFacade(survivor, map, building, slug + "-inside-rear", rear, Vector3.forward, false, true);
                    AuditFacadeFaces(map, building, slug);
                    if (!FacadeOnly)
                        yield return ApproachFacade(survivor, map, building, slug + "-door-exit", door, Vector3.back, true, false);
                }
                if (!FacadeOnly)
                {
                    AuditJoinedHouseFaces(map);
                    AuditLegacyHouseFaces(map);
                    var teaRoom = new FacadeBuilding("Side wall -1 / floor 1.012 | body 00114",
                        new Vector3(11.534f, .03f, 9.196f), 0, 0);
                    yield return ApproachFacade(survivor, map, teaRoom, "peppermint-tea-room-side", Vector3.zero,
                        new Vector3(.8387f, 0, .5446f), false, true);
                }
            }
            finally { survivor.Place(saved.position, saved.rotation); }
        }

        static IEnumerator ApproachFacade(CastleSurvivor survivor, GingerbreadKingdom map, FacadeBuilding building,
            string label, Vector3 target, Vector3 localDirection, bool opening, bool capture)
        {
            var wallHost = StoryHost(map, building, target.y > 2 ? 2 : 1);
            Vector3 wall = FacePoint(wallHost, building.Origin + building.Direction(target));
            Vector3 direction = Vector3.ProjectOnPlane(wallHost.transform.TransformDirection(
                building.Direction(localDirection)), Vector3.up).normalized;
            var authoredLocal = wallHost.transform.InverseTransformPoint(wall);
            var directionInHost = wallHost.transform.InverseTransformDirection(direction);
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
            var approachRay = new Ray(start + Vector3.up * 1.24f, direction);
            var hits = Physics.RaycastAll(approachRay.origin, direction, 1.95f, mask, QueryTriggerInteraction.Ignore);
            var contact = hits.OrderBy(h => h.distance).FirstOrDefault();
            bool host = contact.collider && contact.collider.attachedRigidbody == wallHost.Body;
            var hitInHost = host ? wallHost.transform.InverseTransformPoint(contact.point) : Vector3.zero;
            var normalInHost = host ? wallHost.transform.InverseTransformDirection(contact.normal) : Vector3.zero;
            var driver = new StreetWalkDriver { direction = direction };
            var prior = survivor.InputDriver;
            bool suspended = survivor.InputSuspended, driven = survivor.externallyDriven;
            survivor.InputDriver = driver;
            survivor.externallyDriven = true;
            try
            {
                for (float end = Time.time + 1.2f, cap = Time.realtimeSinceStartup + 35;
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
            bool face = host && contact.collider.enabled;
            var livePoint = wallHost.transform.TransformPoint(hitInHost);
            // The survivor pushes against a dynamic story. Compare both measurements at the same pose.
            var liveAuthored = wallHost.transform.TransformPoint(authoredLocal);
            var liveDirection = wallHost.transform.TransformDirection(directionInHost);
            float hostTravel = Vector3.Dot(liveAuthored - wall, direction);
            float surfaceOffset = face ? Vector3.Dot(livePoint - liveAuthored, liveDirection) : float.NaN;
            float pastSurface = face ? Vector3.Dot(finish - livePoint, liveDirection) : float.NaN;
            Line($"FACADE MOTOR {label}: {start} -> {finish}; travel={travel:F3} cross={cross:F3} " +
                $"input={driver.reads} first={first} hostTravel={hostTravel:F3} liveFaceOffset={surfaceOffset:F3} pastLiveFace={pastSurface:F3}");
            bool validGround = Mathf.Abs(start.y - initial.y) < .32f && Mathf.Abs(finish.y - initial.y) < .38f;
            bool stoppedAtFace = face && Vector3.Dot(wallHost.transform.TransformDirection(normalInHost), direction) < -.5f &&
                Mathf.Abs(surfaceOffset) < .5f && travel > .25f && pastSurface < -.03f;
            AuditCheck(driver.reads > 2 && AliveNow(survivor) && validGround &&
                (opening ? cross > .35f : stoppedAtFace),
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
                var host = StoryHost(map, building, position.y > 2 ? 2 : 1);
                var from = FacePoint(host, building.Origin + building.Direction(position));
                var n = host.transform.TransformDirection(building.Direction(normal));
                bool exterior = SolidFaceOnRay(map, building.Name, from + n * .48f, -n, .94f);
                bool interior = SolidFaceOnRay(map, building.Name, from - n * .48f, n, .94f);
                Line($"FACADE FACES {label}-{name}: outside={exterior} inside={interior}");
                AuditCheck(exterior && interior, $"Authored {name} has visible faces from both playable sides at {label}");
            }
            if (!FacadeOnly && building.Name != "Evergreen Court")
            {
                float roofBase = building.Name == "Peppermint Stack" ? 11.10f : 13.32f;
                var host = Pieces(map).Single(p => p.name.StartsWith(building.Name + " | baked roof", StringComparison.Ordinal));
                var center = FacePoint(host, building.Origin + building.Direction(new Vector3(1, roofBase + .65f, 2.90f)));
                var normal = host.transform.TransformDirection(building.Direction(Vector3.forward)).normalized;
                bool covered = true;
                foreach (int side in new[] { -1, 1 })
                {
                    var ray = new Ray(center + normal * (.35f * side), -normal * side);
                    covered &= SolidFaceOnRay(map, building.Name, ray.origin, ray.direction, .48f) &&
                        host.Shapes.Any(c => c.enabled && c.attachedRigidbody == host.Body && c.Raycast(ray, out _, .48f));
                }
                AuditCheck(covered, $"The {label} rear gable renders and blocks contact from both sides");
            }
        }

        static void AuditJoinedHouseFaces(GingerbreadKingdom map)
        {
            var faces = new[]
            {
                ("Sugarplum Grocer", "front end wall", new Vector3(-18.482f, 1.415f, -24.493f), new Vector3(.268f, 0, .963f)),
                ("Sugarplum Grocer", "rear end wall", new Vector3(-16.269f, 1.415f, -16.54f), new Vector3(.268f, 0, .963f)),
                ("Sugarplum Grocer", "biscuit floor", new Vector3(-17.375f, .102f, -20.516f), Vector3.up),
                ("Holly & Hearth", "rear wall", new Vector3(-2.059f, 1.48f, -7.203f), new Vector3(.317f, 0, -.9484f)),
                ("Holly & Hearth", "door jamb", new Vector3(-4.021f, 1.48f, -11.987f), new Vector3(.317f, 0, -.9484f)),
                ("Marzipan Row", "end wall", new Vector3(29.4f, 2.44f, 15.153f), new Vector3(.1017f, 0, .9948f)),
                ("Marzipan Row", "side wall", new Vector3(27.656f, 2.44f, 19.529f), new Vector3(.9948f, 0, -.1017f)),
                ("Jingle & Tinker", "side wall", new Vector3(13.262f, 1.405f, -16.028f), new Vector3(.8503f, 0, -.5263f)),
                ("North Star Post", "upper return", new Vector3(4.328f, 2.465f, 4.541f), new Vector3(.9535f, 0, .3013f)),
            };
            foreach (var (owner, name, position, localNormal) in faces)
            {
                var host = Pieces(map).Single(p => p.name.StartsWith(owner + " | joined shell and floors", StringComparison.Ordinal) &&
                    p.Body.mass > 10);
                AuditSolidSurface(map, host, $"{owner} {name}", position, localNormal);
            }
        }

        static void AuditLegacyHouseFaces(GingerbreadKingdom map)
        {
            var surfaces = new[]
            {
                ("Side wall -1 / floor 1.012 | body 00114", "Peppermint Tea Room side wall",
                    new Vector3(11.534f, .95f, 9.196f), new Vector3(.8387f, 0, .5446f)),
                ("Side wall -1 / floor 2.025 | body 00017", "Cocoa Lodge upper wall",
                    new Vector3(-11.583f, 3.09f, 5.682f), new Vector3(.891f, 0, .454f)),
                ("Independent sloped roof slab -1.011 | body 00112", "Peppermint Tea Room upper floor",
                    new Vector3(12.859f, 4.16f, 10.057f), Vector3.up),
                ("Independent sloped roof slab 1.031 | body 00238", "Frosted Almond Cottage sloped roof",
                    new Vector3(1.593f, 5.445f, -22.735f), new Vector3(.6392f, .6825f, .3543f)),
            };
            foreach (var (owner, label, position, normal) in surfaces)
                AuditSolidSurface(map, Pieces(map).Single(p => p.name == owner), label, position, normal);
        }

        static void AuditSolidSurface(GingerbreadKingdom map, GingerbreadPiece host, string label,
            Vector3 position, Vector3 localNormal)
        {
            var center = FacePoint(host, position);
            var normal = host.transform.TransformDirection(localNormal).normalized;
            bool covered = true;
            foreach (int side in new[] { -1, 1 })
            {
                var ray = new Ray(center + normal * (.29f * side), -normal * side);
                covered &= SolidFaceOnRay(map, host.name, ray.origin, ray.direction, .31f) &&
                    host.Shapes.Any(c => c.enabled && c.attachedRigidbody == host.Body && c.Raycast(ray, out _, .31f));
            }
            AuditCheck(covered, $"Restored {label} is rendered and solid on its structural body from both sides");
        }

        static IEnumerator PullRepairedTowerWall(GingerbreadKingdom map, GameObject hand)
        {
            var tower = FacadeBuildings[0];
            var host = Pieces(map).Single(p => p.name == "Peppermint Stack | solid shell 01 | body 00253");
            var wall = tower.Point(map, new Vector3(-tower.Width / 2, 1.27f, 1.05f));
            var outside = map.transform.TransformDirection(tower.Direction(Vector3.left)).normalized;
            var ray = new Ray(wall + outside, -outside);
            var hit = host.Shapes.Select(c => c.Raycast(ray, out var contact, 1.45f) ? contact : default)
                .Where(h => h.collider && h.collider.attachedRigidbody == host.Body).OrderBy(h => h.distance).FirstOrDefault();
            if (!AuditCheck(hit.collider && host.TryStartGrab(hand, hit.point),
                "The hand grips the repaired Peppermint Stack wall on its story Rigidbody"))
                yield break;
            var start = host.Body.position;
            try
            {
                for (float begin = Time.time, end = Time.realtimeSinceStartup + 45;
                    Time.time - begin < 2 && Time.realtimeSinceStartup < end; )
                {
                    host.Hold(hit.point + outside * ((Time.time - begin) * 3.5f));
                    yield return null;
                }
            }
            finally { host.Release(); }
            var displacement = Vector3.Distance(start, host.Body.position);
            Line($"FACADE PULL peppermint-stack: hostTravel={displacement:F3} wallHost={hit.collider.attachedRigidbody.name}");
            AuditCheck(displacement > .5f && hit.collider.attachedRigidbody == host.Body,
                "The repaired Peppermint Stack wall and its contact shape move together under a real hand pull");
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
