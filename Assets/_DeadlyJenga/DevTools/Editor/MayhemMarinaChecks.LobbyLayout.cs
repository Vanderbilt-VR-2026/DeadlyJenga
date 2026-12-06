using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Q49/Q50/Q51/Q58: the arrival circle, bridge and dock sit level with Showtime Plaza, the stone ramp,
    // the white strip and its lamps are gone, the life ring lies loose on the dock, and bamboo siding
    // closes the space under the plaza-to-cinema ramps. Runs in the real Marina lobby (Play Mode).
    public static partial class MayhemMarinaChecks
    {
        public static void RunLobbyLayout()
        {
            SessionState.SetBool(Key + "LobbyLayoutQ49", true);
            RunLayout(false);
        }

        public static void RunLobbySurfaceCleanup()
        {
            SessionState.SetBool(Key + "LobbySurfaceCleanup", true);
            RunLayout(false);
        }

        static IEnumerator CheckLobbySurfaceCleanup(IslandLobby lobby)
        {
            var marina = lobby.GetComponent<MayhemMarina>();
            Check(marina && marina.Built, "Marina is built through the normal lobby entry");
            if (!marina || !marina.Built) yield break;
            var root = marina.transform;
            var filters = marina.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh).ToArray();
            var obsoleteCenters = Enumerable.Range(0, 9).Select(i =>
            {
                float angle = Mathf.Lerp(-128, 123, i / 29f) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(angle) * 8.85f, 1.23f, 4 + Mathf.Cos(angle) * 10.85f);
            }).ToArray();
            var ivory = Vertices(marina, root, "Ivory").ToArray();
            int obsolete = ivory.Count(v => v.y > 1.26f && v.y < 1.36f && obsoleteCenters.Any(c =>
                new Vector2(v.x - c.x, v.z - c.z).sqrMagnitude < .30f));
            Check(obsolete == 0, $"detached old dock-side copings have zero remaining Ivory vertices ({obsolete})");
            Check(ivory.Any(v => Mathf.Abs(v.y - .86f) < .07f &&
                Mathf.Abs(new Vector2(v.x, v.z + 3.6f).magnitude - 7.02f) < .4f),
                "Showtime plaza's intact water edge is still visible");
            bool dockSlab = ivory.Any(v =>
            {
                var radial = new Vector2(v.x, v.z + 3.6f);
                float bearing = Mathf.Atan2(radial.x, radial.y) * Mathf.Rad2Deg;
                return v.y is > .735f and < .91f && bearing is > -91f and < -77f &&
                    Mathf.Abs(radial.magnitude - 7.02f) < .22f;
            });
            Check(!dockSlab, "three white rim pieces are removed from the dock-facing mouth");

            var probes = new List<GameObject>();
            MeshCollider Probe(MeshFilter filter)
            {
                if (!filter) return null;
                // Traversal navmesh collection excludes the Survivor layer, but direct mesh rays still work.
                var go = new GameObject("Marina audit visual probe") { layer = Layers.Survivor };
                probes.Add(go);
                go.transform.SetPositionAndRotation(filter.transform.position, filter.transform.rotation);
                go.transform.localScale = filter.transform.lossyScale;
                var probe = go.AddComponent<MeshCollider>();
                probe.sharedMesh = filter.sharedMesh;
                return probe;
            }
            var sand = Probe(filters.FirstOrDefault(f => f.name.StartsWith("Marina ") && f.name.EndsWith(" Sand")));
            var visibleRoof = filters.FirstOrDefault(f => f.name == "Hero annex tiki roof");
            var roof = Probe(visibleRoof);
            var paving = filters.Where(f => f.name.StartsWith("Marina ") &&
                (f.name.EndsWith(" Stone") || f.name.EndsWith(" Ivory") || f.name.EndsWith(" Wood")))
                .Select(Probe).ToArray();
            try
            {
                Physics.SyncTransforms();
                yield return null;
                const int worldFloor = 1 << Layers.Surface;

                var sizes = new[] { 1.04f, .79f, 1.22f };
                int grounded = 0;
                float shallowest = float.PositiveInfinity;
                for (int i = 0; i < marina.TikiPoses.Count && i < sizes.Length; i++)
                {
                    var pose = marina.TikiPoses[i];
                    float size = sizes[i];
                    for (int k = 0; k < 8; k++)
                    {
                        var radial = Quaternion.Euler(0, k * 45, 0) * Vector3.forward * .60f;
                        var foot = root.TransformPoint(pose.position + pose.rotation * (radial + Vector3.down * .27f) * size);
                        if (!sand || !sand.Raycast(new Ray(foot + root.up * 2, -root.up), out var ground, 4)) continue;
                        float burial = Vector3.Dot(ground.point - foot, root.up);
                        shallowest = Mathf.Min(shallowest, burial);
                        if (burial >= -.012f) grounded++;
                    }
                }
                Check(grounded == 24, $"all three carved tiki bases are seated in the live beach ({grounded}/24 foot probes, minimum burial {shallowest:F3} m)");

                int matchedRoof = 0, roofSamples = 0;
                Vector3? standingSpot = null;
                if (roof)
                {
                    var bounds = roof.bounds;
                    foreach (float across in new[] { .18f, .40f, .62f, .82f })
                    foreach (float along in new[] { .18f, .40f, .62f, .82f })
                    {
                        var start = new Vector3(Mathf.Lerp(bounds.min.x, bounds.max.x, across), bounds.max.y + 2,
                            Mathf.Lerp(bounds.min.z, bounds.max.z, along));
                        var ray = new Ray(start, Vector3.down);
                        if (!roof.Raycast(ray, out var art, 5)) continue;
                        roofSamples++;
                        if (Physics.Raycast(ray, out var hit, 5, worldFloor, QueryTriggerInteraction.Ignore) &&
                            hit.normal.y > .60f && Mathf.Abs(hit.point.y - art.point.y) < .16f)
                        {
                            matchedRoof++;
                            if (hit.normal.y > .96f && (!standingSpot.HasValue || hit.point.y > standingSpot.Value.y))
                                standingSpot = hit.point;
                        }
                    }
                }
                Check(roofSamples >= 8 && matchedRoof == roofSamples,
                    $"visible hero annex roof has climbable standing support ({matchedRoof}/{roofSamples} surface probes)");

                var player = lobby.Player;
                if (player?.gameObject && standingSpot.HasValue)
                {
                    var original = player.transform.position;
                    var facing = player.transform.rotation;
                    var spot = standingSpot.Value;
                    try
                    {
                        player.Place(spot + .19f * root.up, facing);
                        yield return Wait(.9f);
                        var displacement = player.transform.position - spot;
                        Check(Mathf.Abs(Vector3.Dot(displacement, root.up)) < .29f &&
                              Vector3.ProjectOnPlane(displacement, root.up).magnitude < .36f,
                            $"real lobby player stays on the hero annex ({displacement:F3} from expected roof)");
                    }
                    finally { if (player?.gameObject) player.Place(original, facing); }
                }
                else Check(false, "player and a level point on the hero annex roof are both available");

                int supported = 0, ghost = 0;
                foreach (float x in new[] { -19.9f, -19.55f, -19.15f, -10.2f, -9.65f, -8.65f })
                foreach (float z in new[] { 3.1f, 5.7f, 8.2f, 10.8f, 13.6f })
                {
                    var ray = new Ray(root.TransformPoint(new Vector3(x, 1.65f, z)), -root.up);
                    if (!Physics.Raycast(ray, out var foot, 3, worldFloor, QueryTriggerInteraction.Ignore)) continue;
                    float visibleY = float.NegativeInfinity;
                    foreach (var art in paving.Concat(new[] { sand }))
                        if (art && art.Raycast(ray, out var at, 3)) visibleY = Mathf.Max(visibleY, at.point.y);
                    bool matches = foot.point.y - visibleY < .11f;
                    if (matches) supported++;
                    else
                    {
                        ghost++;
                        File.AppendAllText(Report, $"Floor-only perimeter hit x={x:F2} z={z:F2}, collider y={foot.point.y:F3}, visible floor y={visibleY:F3}\n");
                    }
                }
                Check(supported > 15 && ghost == 0,
                    $"practice deck perimeter has visible surface under its support ({supported} supported, {ghost} floor-only)");

                var course = marina.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Jump Vault Climb");
                int activeTargets = course ? course.Cast<Transform>().Count(t => t.name.StartsWith("Tutorial ")) : 0;
                Check(activeTargets == 3, "the normal jump, vault and climb targets remain present");
                bool legacyRange = lobby.GetComponentsInChildren<Transform>(true).Any(t =>
                    t.name == "Marina practice knife rack" || t.name == "Knife range directions" ||
                    t.name.StartsWith("Marina knife target "));
                Check(!legacyRange, "obsolete practice-knife table, labels and targets are absent");

                var dock = new Vector3(-20, .716f, -23.645f);
                var circle = new Vector3(-10, .713f, -12.3f);
                var acrossBridge = Vector3.Cross(Vector3.up, (circle - dock).normalized);
                int blockedRopes = 0;
                foreach (float fraction in new[] { .23f, .44f, .66f })
                foreach (float side in new[] { -1f, 1f })
                {
                    var middle = Vector3.Lerp(dock, circle, fraction);
                    var forward = root.TransformDirection(side * acrossBridge);
                    if (Physics.SphereCast(root.TransformPoint(middle + Vector3.up * .48f), .10f, forward,
                        out var rail, 2.05f, worldFloor, QueryTriggerInteraction.Ignore) &&
                        rail.distance > 1.40f && rail.distance < 1.83f) blockedRopes++;
                }
                Check(blockedRopes == 6, $"both low dock ropes block a crossed path ({blockedRopes}/6)");
                bool openCircle = true;
                foreach (float across in new[] { -.5f, .0f, .5f })
                {
                    var start = circle + (circle - dock).normalized * .35f + acrossBridge * across * 2.7f + Vector3.up * .54f;
                    openCircle &= !Physics.Raycast(root.TransformPoint(start), root.TransformDirection(Vector3.forward),
                        .98f, worldFloor, QueryTriggerInteraction.Ignore);
                }
                Check(openCircle, "dock rail leaves the arrival-circle entrance clear");
                int solidPistons = 0;
                foreach (var piston in marina.GetComponentsInChildren<MarinaFamePiston>())
                {
                    var top = root.InverseTransformPoint(piston.transform.position).y + .16f;
                    var ray = new Ray(piston.transform.position + root.up * .75f, -root.up);
                    if (Physics.Raycast(ray, out var hit, 1.1f, worldFloor, QueryTriggerInteraction.Ignore) &&
                        Mathf.Abs(root.InverseTransformPoint(hit.point).y - top) < .035f) solidPistons++;
                }
                Check(solidPistons == 3, $"metal podium pistons have solid top support ({solidPistons}/3)");
                Check(MarinaPodium.Metals.All(metal =>
                {
                    var finish = MarinaPodium.Material(metal);
                    return finish.GetFloat("_Metallic") is >= .15f and <= .3f && finish.GetTexture("_BumpMap");
                }), "three podiums use tinted low-metallic finishes and the detailed brushed normal");
                var board = lobby.GetComponent<DeadlyJenga.Presentation.LobbyLastRoundBoard>();
                var setSupport = board ? board.GetType().GetMethod("SetStatueSupport", AnyMember) : null;
                if (setSupport == null) Check(false, "Marina last-match board has an owned statue support route");
                else
                {
                    board.enabled = false;
                    try
                    {
                        setSupport.Invoke(board, new object[] { 0, true });
                        setSupport.Invoke(board, new object[] { 0, true });
                        var anchor = lobby.transform.Find("Marina statue supports/Marina statue support 1");
                        var bodies = anchor ? anchor.GetComponentsInChildren<Rigidbody>() : new Rigidbody[0];
                        var box = bodies.Length == 1 ? bodies[0].GetComponent<BoxCollider>() : null;
                        var front = anchor ? anchor.position + root.up * .9f + root.forward * .85f : Vector3.zero;
                        var ray = new Ray(front, -root.forward);
                        Physics.SyncTransforms();
                        Check(bodies.Length == 1 && bodies[0].isKinematic && !bodies[0].useGravity && box &&
                              !box.isTrigger && box.size.y >= 1.7f && Vector3.Dot(anchor.up, root.up) > .99f &&
                              Physics.Raycast(ray, out var occupied, 1.6f, worldFloor, QueryTriggerInteraction.Ignore) && occupied.collider == box,
                            "one upright kinematic body physically blocks a staged occupied statue");
                        setSupport.Invoke(board, new object[] { 0, false });
                        Physics.SyncTransforms();
                        Check(anchor && !anchor.gameObject.activeInHierarchy && box && !box.gameObject.activeInHierarchy &&
                              (!Physics.Raycast(ray, out var empty, 1.6f, worldFloor, QueryTriggerInteraction.Ignore) || empty.collider != box),
                            "the occupied statue's collision disappears when the slot is empty");
                    }
                    finally
                    {
                        if (board) board.enabled = true;
                    }
                }
            }
            finally
            {
                foreach (var probe in probes) Object.Destroy(probe);
            }
            captureOrigin = root.position;
            Capture(new Vector3(-9.8f, 2.7f, -11.7f), new Vector3(-6.9f, 1f, -2.5f), 55, "Marina-surface-cleanup-dock-side.png");
            Capture(new Vector3(-27f, 2.3f, 16.4f), new Vector3(-23.2f, 1.1f, 14.6f), 54, "Marina-surface-cleanup-tiki.png");
            Capture(new Vector3(8.6f, 6.8f, 23.4f), new Vector3(12f, 3.9f, 19.5f), 56, "Marina-surface-cleanup-hero-roof.png");
            Capture(new Vector3(-16.4f, 2.45f, -20.2f), new Vector3(-10.0f, 1.1f, -12.3f), 60, "Marina-surface-cleanup-dock-rope.png");
            Capture(new Vector3(-.4f, 2.65f, -6.1f), new Vector3(0f, 1.15f, -.25f), 48, "Marina-surface-cleanup-podium.png");
            foreach (string shot in new[] { "dock-side", "tiki", "hero-roof", "dock-rope", "podium" })
                File.AppendAllText(Report, "CAPTURE FILE " + Path.GetFullPath(ProjectPath.Report("Marina-surface-cleanup-" + shot + ".png")) + "\n");
        }

        static IEnumerator CheckLobbyLayout(IslandLobby lobby)
        {
            var marina = lobby.GetComponent<MayhemMarina>();
            Check(marina && marina.Built, "Mayhem Marina lobby built");
            Physics.SyncTransforms();
            var root = lobby.transform;
            const int floorMask = 1 << Layers.Surface;
            float Floor(float x, float z, float from = 2.6f)
            {
                var origin = root.TransformPoint(new Vector3(x, from, z));
                return Physics.Raycast(origin, -root.up, out var hit, from + 3, floorMask, QueryTriggerInteraction.Ignore)
                    ? root.InverseTransformPoint(hit.point).y : float.NaN;
            }

            // Q49 heights, read from the walkable floor the lobby actually uses.
            float podium = Floor(-2, -6), circle = Floor(-10, -8), circleEdge = Floor(-8, -9.5f),
                bridge = Floor(-14, -18.65f), dock = Floor(-20.5f, -24.8f);
            File.AppendAllText(Report, $"HEIGHTS podium={podium:F3} circle={circle:F3} circleEdge={circleEdge:F3} bridge={bridge:F3} dock={dock:F3} " +
                $"bakedTeak={MayhemMarina.BakedCircleFloor:F3} bakedRockTop={MayhemMarina.BakedRockTopInCircle:F3} bakedLowered={MayhemMarina.BakedVerticesLowered}\n");
            bool JustAbove(float top, float over) => top - podium >= -.001f && top - podium <= over;
            Check(JustAbove(circle, .01f) && JustAbove(circleEdge, .01f), $"Arrival circle top {circle:F3} sits within 1 cm above the plaza stone {podium:F3}");
            Check(JustAbove(dock, .01f), $"Dock top {dock:F3} sits within 1 cm above the plaza stone {podium:F3}");
            Check(JustAbove(bridge, .012f), $"Bridge between dock and circle stays level ({bridge:F3})");
            Check(MayhemMarina.BakedVerticesLowered > 1000 && JustAbove(MayhemMarina.BakedCircleFloor, .012f) && MayhemMarina.BakedCircleFloor > circle,
                $"Baked teak floor {MayhemMarina.BakedCircleFloor:F3} lies a few mm on top of the stone");
            Check(MayhemMarina.BakedRockTopInCircle <= circle + .001f, $"Baked rock footing {MayhemMarina.BakedRockTopInCircle:F3} stays under the circle floor");

            // The old stone ramp from the circle down to the plaza is gone: its footprint is flat plaza height
            // and no stone geometry rises there.
            var arrival = new Vector2(-10, -8);
            var toPlaza = (new Vector2(MayhemMarina.PlazaCenter.x, MayhemMarina.PlazaCenter.z) - arrival).normalized;
            var across = new Vector2(-toPlaza.y, toPlaza.x);
            for (float along = 4.6f; along <= 7.6f; along += .25f)
            {
                var p = arrival + toPlaza * along;
                // Past here the line reaches the foot of the wooden plaza-to-cinema ramp, which is meant to rise.
                if (Mathf.Abs(p.x) > 1.9f && Mathf.Abs(p.x) < 5.7f && p.y > -5.45f && p.y < -2.2f) continue;
                float h = Floor(p.x, p.y);
                Check(JustAbove(h, .012f), $"Old ramp footprint flat at {along:F2} m ({h:F3})");
            }
            bool InRamp(Vector3 v)
            {
                var d = new Vector2(v.x, v.z) - arrival;
                return Vector2.Dot(d, toPlaza) > 5.4f && Vector2.Dot(d, toPlaza) < 7.6f && Mathf.Abs(Vector2.Dot(d, across)) < 1.6f;
            }
            Check(!Vertices(marina, root, "Stone").Any(v => InRamp(v) && v.y > .75f), "No stone ramp geometry between the circle and the plaza");

            // Q50: the white strip and its two lamps on the circle are gone.
            Check(!Vertices(marina, root, "Ivory").Any(v => v.x > -12.7f && v.x < -7.3f && v.z > -10.6f && v.z < -9.6f && v.y > .6f && v.y < 1.5f),
                "White strip removed from the circle");
            bool NearLamp(Vector3 v) => new[] { new Vector2(-12.5f, -10.25f), new Vector2(-7.5f, -10.25f) }
                .Any(l => Vector2.Distance(l, new Vector2(v.x, v.z)) < .4f);
            Check(!Vertices(marina, root, "Glow").Any(NearLamp) && !Vertices(marina, root, "DarkWood").Any(NearLamp),
                "Both lamp posts removed from the circle");

            // Q51: the life ring is a loose body on the dock; its old post and ring are gone.
            Check(!Vertices(marina, root, "Coral").Any(v => Vector3.Distance(v, new Vector3(-16.5f, 1.98f, -20.28f)) < .8f) &&
                !Vertices(marina, root, "DarkWood").Any(v => Vector2.Distance(new Vector2(v.x, v.z), new Vector2(-16.5f, -20.1f)) < .2f && v.y > 1.2f),
                "Old life ring stand removed");
            var ring = root.Find("Marina life ring");
            var body = ring ? ring.GetComponent<Rigidbody>() : null;
            Check(body && !body.isKinematic && body.useGravity && ring.GetComponents<Collider>().Length == 1 && ring.GetComponent<BoxCollider>(),
                "Life ring is a dynamic Rigidbody with one cheap box collider");
            Check(ring.GetComponent<IPushable>() != null, "Life ring can be pushed");
            var art = ring.Find("Visual") ? ring.Find("Visual").GetComponent<MeshRenderer>() : null;
            Check(art && art.sharedMaterials.Length == 3 && art.sharedMaterials[0].GetFloat("_Smoothness") > .8f && !art.GetComponent<Collider>(),
                "Life ring has its glossy orange, white and rope Visual (no collider)");
            yield return Wait(2.5f);
            // "Still" means it no longer drifts: under 1 cm of travel over half a second (solver jitter in place is fine).
            var settled = root.InverseTransformPoint(body.position);
            var velocity = body.linearVelocity;
            yield return Wait(.5f);
            var rest = root.InverseTransformPoint(body.position);
            float drift = Vector3.Distance(settled, rest);
            File.AppendAllText(Report, $"LIFE RING rest=({rest.x:F3}, {rest.y:F3}, {rest.z:F3}) drift={drift:F4} velocity={velocity:F3} " +
                $"sleeping={body.IsSleeping()} up={Vector3.Dot(ring.up, root.up):F3}\n");
            bool OnDock(Vector3 p) => p.x > -24.1f && p.x < -17.5f && p.z > -26.3f && p.z < -23.7f &&
                Mathf.Abs(p.y - MarinaDockActivities.LifeRingHalfHeight - dock) < .03f;
            Check(OnDock(rest) && drift < .01f && Vector3.Dot(ring.up, root.up) > .98f,
                "Life ring rests flat and still on the dock floor");
            ring.GetComponent<IPushable>().Push(root.right * 2f, null);
            yield return Wait(1.5f);
            var pushed = root.InverseTransformPoint(body.position);
            Check(Vector3.Distance(pushed, rest) > .1f && OnDock(pushed) && Vector3.Dot(ring.up, root.up) > .98f,
                $"A push slides the life ring along the dock and it settles flat ({Vector3.Distance(pushed, rest):F2} m)");

            // Q58: bamboo siding closes the space under both long edges of each plaza-to-cinema ramp.
            foreach (float side in new[] { -1f, 1f })
                foreach (float edge in new[] { 2f, 5.6f })
                {
                    bool inner = edge < 3;
                    int canes = Vertices(marina, root, "DarkWood").Count(v => Mathf.Abs(v.x - side * edge) < .12f && v.z > -5.4f && v.z < -2.2f && v.y > .75f);
                    Check(canes > 300, $"Bamboo canes under the {(inner ? "inner" : "outer")} edge of the {(side < 0 ? "west" : "east")} ramp ({canes} vertices)");
                    foreach (float z in inner ? new[] { -5f, -4.6f, -4.2f, -3.8f, -3.45f } : new[] { -5f, -4.4f, -3.8f, -3.2f, -2.6f })
                    {
                        float under = Mathf.Lerp(.71f, 1.86f, (z + 5.4f) / 3.2f) - .24f;
                        if (under - .71f < .12f) continue;
                        float outward = inner ? -side : side;
                        var start = new Vector3(side * edge + outward * .6f, (.71f + under) * .5f, z);
                        bool closed = Physics.Raycast(root.TransformPoint(start), root.TransformDirection(Vector3.right * -outward), out var hit, 1.2f, floorMask, QueryTriggerInteraction.Ignore)
                            && Mathf.Abs(root.InverseTransformPoint(hit.point).x - side * edge) < .1f;
                        Check(closed, $"No gap under the ramp edge x={side * edge:F1} at z={z:F2}");
                    }
                }

            yield return CheckDockSeams(marina, root, Floor);

            // Walk the actual survivor from the cinema down the ramp, across the plaza and circle, over the bridge
            // to the dock; the floor along the way never steps up or down more than the survivor's step height.
            // The bridge reaches the dock through its north edge, centred at x -20 (dock seams fix).
            var route = new[] { new Vector3(-3.8f, 1.9f, -1f), new Vector3(-3.8f, .75f, -6.2f), new Vector3(-7.5f, .75f, -7.6f),
                new Vector3(-10f, .75f, -9.5f), new Vector3(-10.2f, .75f, -12.6f), new Vector3(-15f, .75f, -17.95f),
                new Vector3(-19.5f, .75f, -23f), new Vector3(-20.3f, .75f, -24.8f) };
            float step = Mathf.Max(.03f, lobby.Survivor().Capsule.stepOffset);
            float largest = 0, previous = float.NaN;
            for (int i = 1; i < route.Length; i++)
            {
                var a = route[i - 1]; var b = route[i];
                int samples = Mathf.CeilToInt(Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)) / .05f);
                for (int s = 0; s <= samples; s++)
                {
                    var p = Vector3.Lerp(a, b, s / (float)samples);
                    float h = Floor(p.x, p.z);
                    Check(!float.IsNaN(h), $"Walkable floor under the route at {p.x:F2}, {p.z:F2}");
                    if (!float.IsNaN(previous)) largest = Mathf.Max(largest, Mathf.Abs(h - previous));
                    previous = h;
                }
            }
            File.AppendAllText(Report, $"ROUTE largest floor step={largest:F3} allowed={step:F3}\n");
            Check(largest <= step, $"Cinema to dock route has no step above the survivor step height ({largest:F3} <= {step:F3})");
            yield return Walk(lobby, route, "cinema ramp, plaza, arrival circle, bridge and dock", .5f);

            captureOrigin = root.position;
            Capture(new Vector3(-3.2f, 2.7f, -12f), new Vector3(-9.6f, .8f, -7.4f), 62, "Q49-circle-meets-plaza.png");
            Capture(new Vector3(-19.3f, 2.1f, -21.4f), new Vector3(-22.6f, .7f, -24.8f), 58, "Q49-Q51-dock-life-ring.png");
            Capture(new Vector3(-2.5f, 8f, -22f), new Vector3(-13f, .7f, -14f), 60, "Q49-dock-bridge-circle-overview.png");
            Capture(new Vector3(-9f, 1.5f, -4.9f), new Vector3(-5.3f, 1f, -3.6f), 60, "Q58-ramp-skirt-outer.png");
            Capture(new Vector3(0f, 1.5f, -8.4f), new Vector3(0f, 1f, -3.4f), 66, "Q58-ramp-skirts-inner.png");
            foreach (var shot in new[] { "Q49-circle-meets-plaza.png", "Q49-Q51-dock-life-ring.png", "Q49-dock-bridge-circle-overview.png",
                "Q58-ramp-skirt-outer.png", "Q58-ramp-skirts-inner.png" })
                File.AppendAllText(Report, "CAPTURE FILE " + Path.GetFullPath(ProjectPath.Report(shot)) + "\n");
            Check(dockSeamFailures == 0, $"All dock seam checks passed ({dockSeamFailures} failed)");
        }

        // Positions (lobby space) of one procedural Marina finish, read from its built mesh.
        // The boarding step's own art (dressed from the "Marina boarding step" body) is the step, not clutter on it.
        static IEnumerable<Vector3> Vertices(MayhemMarina marina, Transform root, string finish)
        {
            foreach (var filter in marina.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.name.StartsWith("Marina ") || !filter.name.EndsWith(" " + finish)) continue;
                if (OnBoardingStep(filter.transform)) continue;
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable) continue;
                foreach (var v in mesh.vertices) yield return root.InverseTransformPoint(filter.transform.TransformPoint(v));
            }
        }

        static bool OnBoardingStep(Transform t)
        {
            for (; t; t = t.parent) if (t.name == "Marina boarding step") return true;
            return false;
        }
            // Dock seams: the angled bridge meets the straight dock flush and level, its railings start on the
        // dock at the joint, the bollards stand on the deck, and the boarding step's footprint stays clear.
        // Uses plain numbers (not Presentation constants) so the same check also runs on the old layout.
        const float DockNorth = -23.6f, DockSouth = -26.4f, DockWest = -24.2f, DockEast = -17.4f;
        const float BoardsNorth = -23.645f, BoardsTop = .740f, DockTopY = .716f;

        static readonly (Vector3 eye, Vector3 target, float fov, string file)[] DockSeamShots =
        {
            (new Vector3(-25.6f, 2.6f, -22.6f), new Vector3(-22.6f, 1.0f, -26.5f), 50, "Dock-Seams-Boarding-View.png"),
            (new Vector3(-23.8f, 2.3f, -20.6f), new Vector3(-19.8f, .7f, -23.9f), 55, "Dock-Seams-Joint.png"),
            (new Vector3(-15.2f, 2.4f, -21.2f), new Vector3(-19.6f, .8f, -24.6f), 55, "Dock-Seams-Rails.png"),
            (new Vector3(-19.2f, 15f, -21.4f), new Vector3(-19.4f, .7f, -22.6f), 48, "Dock-Seams-Overhead.png"),
        };

        static int dockSeamFailures;

        // Soft check: logs PASS or FAIL and keeps going, so every seam result and still is recorded.
        static void SeamCheck(bool value, string message)
        {
            if (!value) dockSeamFailures++;
            File.AppendAllText(Report, (value ? "PASS " : "FAIL ") + message + "\n");
        }

        static IEnumerator CheckDockSeams(MayhemMarina marina, Transform root, System.Func<float, float, float, float> floor)
        {
            dockSeamFailures = 0;
            // Stills first, so they exist whatever the checks find.
            captureOrigin = root.position;
            foreach (var (eye, target, fov, file) in DockSeamShots)
            {
                Capture(eye, target, fov, file);
                File.AppendAllText(Report, "CAPTURE FILE " + Path.GetFullPath(ProjectPath.Report(file)) + "\n");
            }
            yield return null;

            // Read the drawn bridge and dock planks by casting rays at a temporary copy of the wood mesh.
            var woodFilters = marina.GetComponentsInChildren<MeshFilter>(true)
                .Where(f => f.name.StartsWith("Marina ") && f.name.EndsWith(" Wood") && f.sharedMesh && f.sharedMesh.isReadable).ToList();
            File.AppendAllText(Report, $"DOCK SEAMS wood meshes={woodFilters.Count} vertices={woodFilters.Sum(f => f.sharedMesh.vertexCount)}\n");
            var probes = new List<MeshCollider>();
            foreach (var filter in woodFilters)
            {
                var probe = new GameObject("Dock seam probe").AddComponent<MeshCollider>();
                probe.transform.SetPositionAndRotation(filter.transform.position, filter.transform.rotation);
                probe.transform.localScale = filter.transform.lossyScale;
                probe.sharedMesh = filter.sharedMesh;
                probes.Add(probe);
            }
            Physics.SyncTransforms();
            float WoodTop(float x, float z)
            {
                var ray = new Ray(root.TransformPoint(new Vector3(x, 2.5f, z)), -root.up);
                float best = float.NaN;
                foreach (var probe in probes)
                    if (probe.Raycast(ray, out var hit, 3f))
                    {
                        float y = root.InverseTransformPoint(hit.point).y;
                        if (float.IsNaN(best) || y > best) best = y;
                    }
                return best;
            }

            // Across the joint: just north of the dock boards the bridge planks are there (no gap) and level
            // with the boards; just south, only the dock deck lies under the baked boards (no bridge plank on top).
            int gaps = 0, steps = 0, overlaps = 0;
            for (float x = -22.2f; x <= -17.8f; x += .2f)
            {
                float north = WoodTop(x, BoardsNorth + .02f), south = WoodTop(x, BoardsNorth - .06f);
                if (float.IsNaN(north)) gaps++;
                else if (Mathf.Abs(north - BoardsTop) > .004f) steps++;
                if (!float.IsNaN(south) && south > DockTopY + .005f) overlaps++;
            }
            File.AppendAllText(Report, $"DOCK SEAMS joint samples: gaps={gaps} steps={steps} overlaps={overlaps} north(-20)={WoodTop(-20, BoardsNorth + .02f):F3} south(-20)={WoodTop(-20, BoardsNorth - .06f):F3}\n");
            SeamCheck(gaps == 0, $"Bridge planks reach the dock boards along the whole joint ({gaps} gaps)");
            SeamCheck(steps == 0, $"Bridge planks meet the dock boards level at the joint ({steps} samples off {BoardsTop:F3})");
            SeamCheck(overlaps == 0, $"No bridge plank lies on top of the dock ({overlaps} samples)");
            // Nothing from the bridge hangs past the dock's east end over the water.
            int pastEnd = 0;
            for (float z = -26.2f; z <= -23.8f; z += .2f)
                for (float x = -17.2f; x <= -15.6f; x += .2f)
                    if (!float.IsNaN(WoodTop(x, z))) pastEnd++;
            pastEnd += Vertices(marina, root, "Purple").Count(v => v.x > DockEast + .05f && v.x < -15.5f && v.z < DockNorth - .05f && v.z > -27.5f && v.y > .55f);
            SeamCheck(pastEnd == 0, $"Nothing from the bridge hangs past the dock's east end ({pastEnd} hits)");
            foreach (var probe in probes) Object.Destroy(probe.gameObject);

            // The walk floor is continuous and level across the joint, along its whole width.
            int holes = 0; float worst = 0;
            for (float x = -22.2f; x <= -17.8f; x += .2f)
            {
                float north = floor(x, BoardsNorth + .08f, 2.6f), south = floor(x, BoardsNorth - .08f, 2.6f);
                if (float.IsNaN(north) || float.IsNaN(south)) holes++; else worst = Mathf.Max(worst, Mathf.Abs(north - south));
            }
            SeamCheck(holes == 0 && worst < .01f, $"Walk floor continuous across the joint ({holes} holes, largest step {worst:F3})");

            // Railings: each side's first post stands on the dock right at the joint.
            var caps = Vertices(marina, root, "Purple").Where(v => v.y > 1.6f && v.y < 2.0f && v.z > DockSouth && v.z < -11f && v.x > -25 && v.x < -8).ToList();
            var posts = new List<Vector2>();
            foreach (var v in caps)
            {
                var p = new Vector2(v.x, v.z);
                if (posts.FindIndex(q => Vector2.Distance(q, p) < .5f) < 0) posts.Add(p);
            }
            var onDock = posts.Where(p => p.x > DockWest && p.x < DockEast && p.y > DockSouth && p.y < DockNorth).ToList();
            File.AppendAllText(Report, $"DOCK SEAMS post caps={caps.Count} posts={posts.Count} onDock={string.Join(" ", onDock.Select(p => $"({p.x:F2},{p.y:F2})"))}\n");
            SeamCheck(onDock.Count == 2 && onDock.All(p => p.y > BoardsNorth - .35f), $"Both railings start with a post on the dock at the joint ({onDock.Count} posts on the dock)");

            // Bollards stand fully on the deck, inside the water edge and both ends.
            var dark = Vertices(marina, root, "DarkWood").ToList();
            int overEdge = dark.Count(v => v.x > DockWest - .3f && v.x < DockEast + .3f && v.z < DockSouth - .002f && v.z > DockSouth - .4f && v.y > .7f);
            var tops = dark.Where(v => v.y > .95f && v.y < 1.1f && v.z > DockSouth - .3f && v.z < -25.6f && v.x > DockWest - .3f && v.x < DockEast + .3f).ToList();
            bool inside = tops.Count > 0 && tops.All(v => v.x > DockWest + .01f && v.x < DockEast - .01f && v.z > DockSouth + .01f);
            SeamCheck(overEdge == 0 && inside, $"Bollards stand on the deck inside its edges ({overEdge} vertices past the water edge, {tops.Count} top vertices)");

            // The boarding step (x -23.05..-22.15, z -26.4..-25.8) lands on clear deck.
            int inStep = new[] { "DarkWood", "Brass", "Wood", "Purple", "Glow" }.Sum(finish => Vertices(marina, root, finish)
                .Count(v => v.x > -23.05f && v.x < -22.15f && v.z > DockSouth && v.z < -25.8f && v.y > .745f && v.y < 2.5f));
            var clear = typeof(MayhemMarina).GetMethod("ClearBoardingStep", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            var coil = clear != null ? (Vector3)clear.Invoke(null, new object[] { new Vector3(-22.8f, .76f, -25.85f) }) : new Vector3(-22.8f, .76f, -25.85f);
            var board = clear != null ? (Vector3)clear.Invoke(null, new object[] { new Vector3(-22.8f, .74f, -25.85f) }) : Vector3.zero;
            SeamCheck(inStep == 0 && coil.z > -25.75f && board == new Vector3(-22.8f, .74f, -25.85f),
                $"Boarding step footprint is clear ({inStep} art vertices; baked rope coil moved to z {coil.z:F2}; dock boards untouched)");
        }
    }
}
