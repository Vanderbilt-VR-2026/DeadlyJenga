using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Wildlife;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q36 (panda + palms), Q37 (tiki collision), Q42 (Benchy collision and body),
    // Q52 (bigger Benchy) and Q30 (no ocean inside the Benchy) in the actual Mayhem Marina lobby. Batch entry: MayhemMarinaChecks.RunMarinaPhysics.
    public static partial class MayhemMarinaChecks
    {
        const BindingFlags AnyMember = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        public static void RunMarinaPhysics()
        {
            SessionState.SetBool(Key + "MarinaPhysics", true);
            RunLayout(false);
        }

        public static void RunMarinaDockWildlife()
        {
            SessionState.SetBool(Key + "MarinaDockWildlife", true);
            RunLayout(false);
        }

        static IEnumerator CheckMarinaDockWildlife(IslandLobby lobby)
        {
            var clearing = lobby.transform.Find("Marina panda clearing");
            Check(clearing, "The live Marina has the panda clearing");
            var parent = clearing.Find("Dumpling");
            var cub = clearing.Find("Cub");
            Check(parent && cub, "The authored panda cub joins Dumpling in the clearing");
            var parentSkin = parent.GetComponentInChildren<SkinnedMeshRenderer>();
            var cubSkin = cub.GetComponentInChildren<SkinnedMeshRenderer>();
            Check(cubSkin && cubSkin.sharedMesh && parentSkin && cubSkin.bounds.size.y < parentSkin.bounds.size.y,
                "The animated cub is smaller than the adult at its actual Unity scale");
            var cubBody = cub.GetComponent<CapsuleCollider>();
            Check(cubBody && !cubBody.isTrigger && cubBody.attachedRigidbody && cubBody.attachedRigidbody.isKinematic,
                "The cub has a fitted solid kinematic torso");
            CheckBeachPandaBody(lobby);

            var animals = lobby.GetComponentsInChildren<IslandAnimal>();
            var penguin = animals.SingleOrDefault(animal => animal.Species == "penguin");
            var crabs = animals.Where(animal => animal.Species == "crab").ToArray();
            bool OnDock(IslandAnimal animal)
            {
                var local = lobby.transform.InverseTransformPoint(animal.transform.position);
                return local.x is > -24.2f and < -17.4f && local.z is > -26.4f and < -23.6f && local.y > .62f;
            }
            Check(penguin && crabs.Length == 3, "One penguin and all three crabs are present");
            Vector3 firstCub = cub.position;
            float firstPenguin = penguin.DistanceTravelled;
            bool allDry = true, cubDry = true;
            float end = Time.realtimeSinceStartup + 5;
            while (Time.realtimeSinceStartup < end)
            {
                allDry &= OnDock(penguin) && crabs.All(OnDock);
                cubDry &= cub.position.y > lobby.WaterHeight(cub.position) &&
                    Vector3.Distance(parent.position, cub.position) < 5;
                yield return null;
            }
            Check(allDry && penguin.DistanceTravelled - firstPenguin > .35f,
                $"The penguin waddles on the dry dock with the crabs ({penguin.DistanceTravelled - firstPenguin:F2} m)");
            Check(cubDry && Vector3.Distance(cub.position, firstCub) > .4f,
                "The cub takes a live lap on dry ground near the adult");

            if (!System.Environment.GetCommandLineArgs().Contains("-skipMarinaCapture"))
            {
                captureOrigin = Vector3.zero;
                var pair = (parent.position + cub.position) * .5f;
                Capture(pair + new Vector3(4.2f, 2.25f, 4.5f), pair + Vector3.up * .43f, 48, "Marina-Panda-Pair.png");
                var dockEye = penguin.transform.position;
                Capture(dockEye + new Vector3(2.2f, 1.6f, 2.8f), dockEye + Vector3.up * .4f, 50, "Marina-Dock-Penguin.png");
            }

            yield return CheckBenchy(lobby);
            var play = lobby as IPlayMenuControls;
            Check(play.CanChoosePlay, "The live Marina can start a Cargo Survival match");
            play.StartPlay("survival", "castle");
            float deadline = Time.realtimeSinceStartup + 135;
            CastlePlaySession game = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                game = Object.FindFirstObjectByType<CastlePlaySession>();
                if (game && game.Modes && game.Modes.Frame?.phase == RoundPhase.Playing) break;
                yield return null;
            }
            Check(game && game.Modes && game.Modes.Frame?.phase == RoundPhase.Playing && MatchChoices.MapId == "castle",
                "The actual Cargo match is playing");
            yield return Wait(4.5f);

            var foam = Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)
                .SingleOrDefault(ps => ps.name == "Shared Benchy wakes" && ps.gameObject.scene == game.gameObject.scene);
            Check(foam, "Cargo's sailing Benchies share one wake pool");
            var ocean = Services.World;
            var boats = foam.transform.parent.Cast<Transform>().Where(t => t.name.StartsWith("Toy boat ")).ToArray();
            Check(boats.Length == 4 && foam.main.maxParticles == 144 && foam.particleCount > 40 && !foam.GetComponent<Collider>(),
                $"Four boats share a bounded visual wake ({foam.particleCount} particles)");
            var particles = new ParticleSystem.Particle[foam.main.maxParticles];
            int count = foam.GetParticles(particles);
            bool waterline = particles.Take(count)
                .All(p => Mathf.Abs(p.position.y - ocean.WaterHeight(p.position) - .09f) < .12f);
            bool trailing = boats.All(boat =>
            {
                float length = boat.GetComponentsInChildren<MeshRenderer>().Max(renderer => renderer.bounds.size.magnitude);
                return particles.Take(count).Any(p =>
                {
                    var behind = p.position - boat.position;
                    return behind.sqrMagnitude < length * length * 5 && Vector3.Dot(boat.forward, behind) < -length * .28f;
                });
            });
            Check(waterline && trailing, "Foam stays on the waterline and trails all four moving hulls");

            if (System.Environment.GetCommandLineArgs().Contains("-skipMarinaCapture")) yield break;
            // Same-frame pair isolates the foam from moving water, exposure and the hull.
            captureOrigin = Vector3.zero;
            var show = boats[0];
            var eye = show.position + show.right * 18 - show.forward * 9 + Vector3.up * 11;
            var look = show.position - show.forward * 3;
            Capture(eye, look, 48, "Cargo-Benchy-Wake.png");
            var paint = foam.GetComponent<ParticleSystemRenderer>();
            try
            {
                paint.enabled = false;
                Capture(eye, look, 48, "Cargo-Benchy-Wake-Control.png");
            }
            finally { paint.enabled = true; }
        }

        static IEnumerator CheckMarinaPhysics(IslandLobby lobby)
        {
            Physics.SyncTransforms();
            yield return CheckTikis(lobby);
            CheckPalms(lobby);
            yield return CheckPanda(lobby);
            yield return CheckBenchy(lobby);
            lobby.Player.Place(lobby.SafeSpawnPoint(), Quaternion.identity);
        }

        static Transform MarinaVisual(IslandLobby lobby)
        {
            var marina = lobby.GetComponent<MayhemMarina>();
            Check(marina && marina.Built, "Mayhem Marina art is built");
            return (Transform)typeof(MayhemMarina).GetField("visual", AnyMember).GetValue(marina);
        }

        static Vector3 Beach(Transform visual, float station, float across) =>
            visual.TransformPoint((Vector3)typeof(MayhemMarina).GetMethod("BeachPoint", AnyMember).Invoke(null, new object[] { station, across }));

        // Rays toward each tiki: the walkable collision must be hit no later than the carved art.
        static IEnumerator CheckTikis(IslandLobby lobby)
        {
            var visual = MarinaVisual(lobby);
            const int probeLayer = 31;
            var probes = new List<GameObject>();
            var filters = lobby.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh).ToArray();
            // The studio finish gives tikis their own CarvedWood batch; without it they share plain Wood.
            var carved = filters.Where(f => f.sharedMesh.name.EndsWith("CarvedWood")).ToArray();
            if (carved.Length == 0) carved = filters.Where(f => f.sharedMesh.name.EndsWith(" Wood")).ToArray();
            foreach (var filter in carved)
            {
                var mesh = filter.sharedMesh;
                var probe = new GameObject("Tiki art probe") { layer = probeLayer };
                probe.transform.SetPositionAndRotation(filter.transform.position, filter.transform.rotation);
                probe.transform.localScale = filter.transform.lossyScale;
                probe.AddComponent<MeshCollider>().sharedMesh = mesh;
                probes.Add(probe);
            }
            Check(probes.Count > 0, "Carved wood art meshes found for the tiki probe");
            Physics.SyncTransforms();
            yield return null;
            (float station, float across, float size)[] tikis = { (4.25f, .59f, 1.04f), (6.55f, .60f, .79f), (9.8f, .56f, 1.22f) };
            int rays = 0, leaks = 0;
            float worst = float.MaxValue;
            foreach (var tiki in tikis)
            {
                var sand = Beach(visual, tiki.station, tiki.across);
                int before = rays, leaksBefore = leaks;
                for (int h = 0; h < 5; h++)
                    for (int k = 0; k < 36; k++)
                    {
                        var direction = Quaternion.Euler(0, k * 10, 0) * Vector3.forward;
                        float length = 1.6f * tiki.size;
                        var origin = sand + Vector3.up * ((.3f + h * .5f) * tiki.size) + direction * length;
                        if (!Physics.Raycast(origin, -direction, out var art, length, 1 << probeLayer, QueryTriggerInteraction.Ignore)) continue;
                        var flat = art.point - sand;
                        flat.y = 0;
                        if (flat.magnitude > 1.4f * tiki.size) continue; // something else, not this tiki
                        rays++;
                        float margin = Physics.Raycast(origin, -direction, out var wall, length, 1 << Layers.Surface, QueryTriggerInteraction.Ignore)
                            ? art.distance - wall.distance : -1;
                        worst = Mathf.Min(worst, margin);
                        if (margin < -.01f) leaks++;
                    }
                File.AppendAllText(Report, $"Tiki at station {tiki.station}: rays={rays - before} leaks={leaks - leaksBefore}\n");
            }
            foreach (var probe in probes) Object.Destroy(probe);
            Check(rays > 300 && leaks == 0, $"Tiki collision covers the carved art on every probe ({rays} rays, worst margin {worst:F3} m)");
        }

        static void CheckPalms(IslandLobby lobby)
        {
            var visual = MarinaVisual(lobby);
            foreach (var (station, across) in new[] { (3.8f, .50f), (MayhemMarina.WestRampNorthPalm.x, MayhemMarina.WestRampNorthPalm.y) })
            {
                var root = Beach(visual, station, across);
                int blocked = 0;
                for (int k = 0; k < 8; k++)
                {
                    var direction = Quaternion.Euler(0, k * 45, 0) * Vector3.forward;
                    if (Physics.Raycast(root + Vector3.up * 1.1f + direction * 1.2f, -direction, out var hit, 1.2f,
                        1 << Layers.Surface, QueryTriggerInteraction.Ignore) && hit.distance > .8f) blocked++;
                }
                Check(blocked >= 7, $"Palm trunk at station {station} is solid from {blocked}/8 sides");
            }
        }

        static IEnumerator CheckPanda(IslandLobby lobby)
        {
            var panda = lobby.transform.Find("Marina panda clearing/Dumpling");
            Check(panda, "Marina beach panda present");
            var capsule = panda.GetComponent<CapsuleCollider>();
            var body = panda.GetComponent<Rigidbody>();
            var pushable = panda.GetComponent<IPushable>();
            Check(capsule && body && body.isKinematic && pushable != null && panda.gameObject.layer == 2,
                "Panda has a kinematic body, a capsule and IPushable");
            float scale = panda.lossyScale.x, radius = capsule.radius * scale, height = capsule.height * scale;
            File.AppendAllText(Report, $"Panda capsule radius={radius:F2} height={height:F2} center={capsule.center}\n");
            Check(radius > .12f && radius < .7f && height > .5f && height < 2.5f, "Panda capsule is panda sized");
            var controller = lobby.Player.gameObject.GetComponent<CharacterController>();
            Check(!Physics.GetIgnoreLayerCollision(2, Layers.Survivor) && controller && (controller.excludeLayers.value & (1 << 2)) == 0,
                "The player's capsule collides with the panda");

            var resident = typeof(PandaBody).GetField("resident", AnyMember).GetValue(panda.GetComponent<PandaBody>());
            var shove = resident.GetType().GetField("shove", AnyMember);
            var shoveVelocity = resident.GetType().GetField("shoveVelocity", AnyMember);
            float Shove() => ((Vector3)shove.GetValue(resident)).magnitude + ((Vector3)shoveVelocity.GetValue(resident)).magnitude;

            pushable.Push(Vector3.ProjectOnPlane(panda.right, Vector3.up).normalized * 2.5f, null);
            yield return Wait(.5f);
            float pushed = ((Vector3)shove.GetValue(resident)).magnitude;
            Check(pushed > .1f, $"A shove slides the panda ({pushed:F2} m)");
            yield return Wait(6);
            Check(Shove() < .01f, "The panda drifts back onto its loop");

            Physics.SyncTransforms();
            var middle = capsule.bounds.center;
            var side = Vector3.ProjectOnPlane(panda.right, Vector3.up).normalized;
            var stand = new Vector3(middle.x, panda.position.y, middle.z) + side * (radius + .3f);
            lobby.Player.Place(stand, Quaternion.LookRotation(-side));
            float bumped = 0, until = Time.realtimeSinceStartup + .6f;
            while (Time.realtimeSinceStartup < until) { bumped = Mathf.Max(bumped, Shove()); yield return null; }
            Check(bumped > .001f, $"Walking into the panda nudges it ({bumped:F3})");
            lobby.Player.Place(lobby.SafeSpawnPoint(), Quaternion.identity);
            yield return Wait(.3f);
        }

        // from, direction and distance are in the hull's own (unscaled 4.8 m Benchy) units.
        static float BoatProbe(Transform boat, Rigidbody body, Vector3 from, Vector3 direction, float distance)
        {
            var origin = boat.TransformPoint(from);
            var hits = Physics.RaycastAll(origin, boat.TransformDirection(direction), distance * boat.lossyScale.x, ~(1 << Layers.Survivor), QueryTriggerInteraction.Ignore)
                .Where(h => h.rigidbody == body).OrderBy(h => h.distance).ToArray();
            return hits.Length > 0 ? boat.InverseTransformPoint(hits[0].point).y : float.NaN;
        }

        static IEnumerator CheckBenchy(IslandLobby lobby)
        {
            var hull = lobby.transform.Find("Moored Benchy");
            var dock = lobby.GetComponent<MarinaDockActivities>();
            Check(hull && dock, "Moored Benchy present");
            var body = hull.GetComponent<Rigidbody>();
            var motion = hull.GetComponent<MarinaBoat>();
            int colliders = hull.GetComponentsInChildren<BoxCollider>().Length;
            Check(body && body.isKinematic && motion && colliders >= 20, $"Benchy is a kinematic buoyant body with fitted collision ({colliders} boxes)");
            Physics.SyncTransforms();

            // Q52: the whole hull (art and boxes together) is scaled up from the 4.8 m boat.
            var art = hull.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f => f.sharedMesh && f.sharedMesh.name == "BenchyWhite");
            Check(art, "Benchy art mesh is under the hull");
            float length = art.sharedMesh.bounds.size.z * art.transform.lossyScale.z;
            float scale = hull.lossyScale.x;
            File.AppendAllText(Report, $"Benchy hull scale={scale:F2} art length={length:F2} m (was 4.73 m)\n");
            Check(scale >= 2 && length >= 2 * 4.73f, $"Benchy is at least twice its old size ({length:F1} m long)");
            var deckBox = hull.Find("Collision Aft deck").GetComponent<BoxCollider>();
            var deckSize = Vector3.Scale(deckBox.size, deckBox.transform.lossyScale);
            Check(deckSize.x > 3.5f && deckSize.z > 5, $"Benchy collision scales with the art (aft deck {deckSize.x:F1} x {deckSize.z:F1} m)");
            if (!System.Environment.GetCommandLineArgs().Contains("-skipMarinaCapture")) CaptureBenchy(lobby, hull, dock);

            void Top(string label, Vector3 from, float lowest, float highest)
            {
                float y = BoatProbe(hull, body, from, Vector3.down, 4);
                File.AppendAllText(Report, $"Benchy {label} top y={y:F2}\n");
                Check(!float.IsNaN(y) && y >= lowest && y <= highest, $"Benchy {label} is solid at the art height ({y:F2} in [{lowest}, {highest}])");
            }
            Top("aft deck", new Vector3(0, 1.5f, -1.2f), 0, .2f);
            Top("cabin floor", new Vector3(0, 1.9f, 0), 0, .2f);
            Top("roof", new Vector3(0, 4, .3f), 2.45f, 2.7f);
            Top("bow deck", new Vector3(0, 3, 1.6f), .65f, 1.05f);
            Top("smokestack", new Vector3(0, 4.5f, -.39f), 3.3f, 3.5f);
            Check(!float.IsNaN(BoatProbe(hull, body, new Vector3(2.5f, 1, 1), Vector3.left, 2.5f)), "Benchy bow bulwark blocks from the side");
            Check(!float.IsNaN(BoatProbe(hull, body, new Vector3(0, .9f, -2.6f), Vector3.forward, 2.6f)), "Benchy cabin back wall blocks from the stern");
            Check(float.IsNaN(BoatProbe(hull, body, new Vector3(2.5f, 1.2f, .08f), Vector3.left, 5)), "Benchy side doorways stay open");
            // Walkable at VR scale: headroom in the cabin and doorways a player fits through.
            float roofUnderside = BoatProbe(hull, body, new Vector3(0, .3f, .1f), Vector3.up, 3);
            float headroom = (roofUnderside - .08f) * scale;
            File.AppendAllText(Report, $"Benchy cabin headroom={headroom:F2} m\n");
            Check(!float.IsNaN(roofUnderside) && headroom > 2.2f, $"Benchy cabin has standing headroom ({headroom:F2} m)");
            int open = 0;
            for (float z = -.2f; z <= .4f; z += .05f)
                if (float.IsNaN(BoatProbe(hull, body, new Vector3(2.5f, .8f, z), Vector3.left, 5))) open++;
            float doorway = open * .05f * scale;
            Check(doorway > .9f, $"Benchy side doorways are wide enough to walk through ({doorway:F2} m)");
            CheckBenchyEdges(lobby, hull, body, art);

            // A player stands on the deck and on the roof while the boat keeps bobbing.
            var player = lobby.Player;
            float low = float.MaxValue, high = float.MinValue;
            bool carried = false;
            IEnumerator Stand(string label, Vector3 local, float floor, float ceiling)
            {
                player.Place(hull.TransformPoint(local), hull.rotation);
                float end = Time.realtimeSinceStartup + 2.5f;
                while (Time.realtimeSinceStartup < end)
                {
                    low = Mathf.Min(low, hull.position.y);
                    high = Mathf.Max(high, hull.position.y);
                    carried |= dock.CarriesPlayer;
                    yield return null;
                }
                var feet = hull.InverseTransformPoint(player.transform.position);
                File.AppendAllText(Report, $"Benchy {label}: player local feet={feet}\n");
                Check(feet.y >= floor && feet.y <= ceiling && Mathf.Abs(feet.x) < 1.2f && feet.z > -2.4f && feet.z < 2.4f,
                    $"Player stays standing on the Benchy {label}");
            }
            yield return Stand("aft deck", new Vector3(0, .3f, -1.2f), -.05f, .35f);
            Check(carried, "The boat knows it carries the player (no water recovery on its deck)");
            yield return Stand("cabin", new Vector3(0, .3f, .1f), -.05f, .35f);
            yield return Stand("roof", new Vector3(0, 2.8f, .3f), 2.4f, 2.85f);
            Check(high - low > .01f, $"The boat keeps bobbing with a rider ({high - low:F3} m)");
            yield return CheckBenchyWaterline(lobby, hull, body, art);
            player.Place(lobby.SafeSpawnPoint(), Quaternion.identity);
            yield return Wait(.5f);

            float before = hull.position.y, peak = before;
            motion.Push(Vector3.up * 8, null);
            float stop = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < stop) { peak = Mathf.Max(peak, hull.position.y); yield return null; }
            Check(peak - before > .12f, $"A shove heaves the boat ({peak - before:F2} m)");
            yield return Wait(3);
            var rest = lobby.transform.InverseTransformPoint(hull.position);
            Check(Vector3.Distance(rest, MarinaDockActivities.Berth) < .4f, "The boat settles back into its berth");
        }

        // Q30: over a full bob cycle with a rider at the stern, the ocean (plus its tallest wave) stays
        // below every floor inside the hull art, and the hull never runs into the dock or the island.
        static IEnumerator CheckBenchyWaterline(IslandLobby lobby, Transform hull, Rigidbody body, MeshFilter art)
        {
            var floors = new List<Vector3>();
            foreach (var filter in hull.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.name.StartsWith("Benchy")) continue;
                var v = mesh.vertices;
                var t = mesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]], middle = (a + b + c) / 3;
                    // Upward faces inside the deck outline. Below .09 (one unit = boat length) is the keel's outside.
                    if (Vector3.Cross(b - a, c - a).normalized.y < .9f || Mathf.Abs(middle.x) > .2f || Mathf.Abs(middle.z) > .42f || middle.y < .09f) continue;
                    floors.Add(hull.InverseTransformPoint(filter.transform.TransformPoint(middle)));
                }
            }
            float lowest = floors.Count > 0 ? floors.Min(f => f.y) : float.NaN;
            File.AppendAllText(Report, $"Benchy interior floor samples={floors.Count} lowest local y={lowest:F3}\n");
            Check(floors.Count > 50, "Benchy interior floors sampled from the art");

            var marina = lobby.GetComponent<MayhemMarina>();
            var ocean = (Renderer)typeof(MayhemMarina).GetField("ocean", AnyMember).GetValue(marina);
            float water = lobby.transform.TransformPoint(Vector3.up * -.12f).y, waves = .32f;
            if (ocean && ocean.HasPropertyBlock())
            {
                var block = new MaterialPropertyBlock();
                ocean.GetPropertyBlock(block);
                water = Mathf.Max(water, block.GetFloat("_WaterHeight"));
                waves = Mathf.Max(.12f, block.GetFloat("_WaveHeight"));
            }
            File.AppendAllText(Report, $"Ocean height={water:F3} tallest wave={waves:F2}\n");

            // Outer skin points of the art (hull-local), thinned to keep the overlap queries cheap.
            var skin = new List<Vector3>();
            var verts = art.sharedMesh.vertices;
            for (int i = 0; i < verts.Length; i += 2)
                if (Mathf.Abs(verts[i].x) > .17f) skin.Add(hull.InverseTransformPoint(art.transform.TransformPoint(verts[i])));

            var player = lobby.Player;
            player.Place(hull.TransformPoint(new Vector3(0, .3f, -1.9f)), hull.rotation);
            var parts = hull.GetComponentsInChildren<BoxCollider>();
            var hits = new Collider[16];
            var bumps = new HashSet<string>();
            float clearance = float.MaxValue, low = float.MaxValue, high = float.MinValue;
            int frames = 0;
            float end = Time.realtimeSinceStartup + 10;
            while (Time.realtimeSinceStartup < end)
            {
                var pose = hull.localToWorldMatrix;
                foreach (var floor in floors) clearance = Mathf.Min(clearance, pose.MultiplyPoint3x4(floor).y - water - waves);
                low = Mathf.Min(low, hull.position.y);
                high = Mathf.Max(high, hull.position.y);
                if (frames++ % 6 == 0)
                {
                    Physics.SyncTransforms();
                    foreach (var part in parts)
                        Bumps(part.transform.TransformPoint(part.center), Vector3.Scale(part.size, part.transform.lossyScale) * .5f, part.transform.rotation, ~(1 << Layers.Survivor));
                    // The hull art's outer skin against the dock, its posts and the island.
                    foreach (var point in skin)
                        Bumps(pose.MultiplyPoint3x4(point), Vector3.one * .04f, Quaternion.identity, 1 | (1 << Layers.Surface));
                }
                yield return null;
            }
            void Bumps(Vector3 center, Vector3 half, Quaternion rotation, int mask)
            {
                int count = Physics.OverlapBoxNonAlloc(center, half, hits, rotation, mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (hits[i].attachedRigidbody != body && !hits[i].transform.IsChildOf(hull)) bumps.Add(hits[i].name);
            }
            File.AppendAllText(Report, $"Benchy bob cycle frames={frames} heave={high - low:F3} m worst floor clearance above wave tops={clearance:F3} m bumps=[{string.Join(", ", bumps)}]\n");
            Check(high - low > .05f, $"The bigger Benchy still bobs over the cycle ({high - low:F3} m)");
            Check(clearance > .03f, $"No ocean surface rises above the Benchy's interior floors at max bob ({clearance:F2} m spare)");
            Check(bumps.Count == 0, "The Benchy clears the dock and the island while it bobs");
        }

        // The gunwale collision reaches the art's outer edge, and the step from the dock onto it is short.
        static void CheckBenchyEdges(IslandLobby lobby, Transform hull, Rigidbody body, MeshFilter art)
        {
            var verts = art.sharedMesh.vertices.Select(v => hull.InverseTransformPoint(art.transform.TransformPoint(v))).ToArray();
            int probes = 0, misses = 0;
            float worst = 0;
            for (float z = -1.9f; z <= .3f; z += .2f)
            {
                // Outer edge of the art between the waterline and the gunwale top, at this station.
                float edge = verts.Where(v => Mathf.Abs(v.z - z) < .1f && v.y > .05f && v.y < .34f).Select(v => Mathf.Abs(v.x)).DefaultIfEmpty(0).Max();
                if (edge < .5f) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    probes++;
                    float y = BoatProbe(hull, body, new Vector3(side * (edge - .04f), 2, z), Vector3.down, 3);
                    if (float.IsNaN(y) || y < 0) { misses++; worst = Mathf.Max(worst, edge); }
                }
            }
            File.AppendAllText(Report, $"Benchy gunwale edge probes={probes} misses={misses}\n");
            Check(probes >= 16 && misses == 0, "Benchy collision covers the art out to its gunwale edge (no overhang to slip off)");

            // Walk from the dock out toward the berth at stations along the hull: last dock surface, then the first boat surface.
            // The dock top sits at .716 in lobby space; the berth and hull bounds come from the live boat.
            var bounds = new Bounds(hull.position, Vector3.zero);
            foreach (var c in body.GetComponentsInChildren<Collider>()) if (!c.isTrigger) bounds.Encapsulate(c.bounds);
            var lo = lobby.transform.InverseTransformPoint(bounds.min);
            var hi = lobby.transform.InverseTransformPoint(bounds.max);
            float minX = Mathf.Min(lo.x, hi.x) + .3f, maxX = Mathf.Max(lo.x, hi.x) - .3f;
            float far = Mathf.Max(lo.z, hi.z) + 4, near = MarinaDockActivities.Berth.z;
            float gap = float.MaxValue, step = 0;
            int stations = 0, found = 0;
            float dockLevel = lobby.transform.TransformPoint(new Vector3(0, .716f, 0)).y;
            var seen = new List<string>();
            for (float x = minX; x <= maxX; x += .5f)
            {
                stations++;
                // Last walkable edge (dock or boarding step), its height, and the tallest rise so far.
                float dockEdge = float.NaN, dockTop = 0, rise = 0;
                for (float z = far; z > near; z -= .025f)
                {
                    var top = lobby.transform.TransformPoint(new Vector3(x, 6, z));
                    var hits = Physics.RaycastAll(top, Vector3.down, 8, ~(1 << Layers.Survivor), QueryTriggerInteraction.Ignore);
                    if (hits.Length == 0) continue;
                    var first = hits.OrderBy(h => h.distance).First();
                    if (first.rigidbody == body)
                    {
                        if (!float.IsNaN(dockEdge))
                        {
                            found++;
                            float g = dockEdge - z, up = Mathf.Max(rise, first.point.y - dockTop);
                            seen.Add($"x={x:F1}:{g:F2}/{up:F2}");
                            // Keep the best boarding spot: a short step wins, then the narrowest gap.
                            bool ok = g < .45f && up < .5f, bestOk = gap < .45f && step < .5f;
                            if ((ok && !bestOk) || (ok == bestOk && g < gap)) { gap = g; step = up; }
                        }
                        break;
                    }
                    float local = lobby.transform.InverseTransformPoint(first.point).y;
                    if (float.IsNaN(dockEdge)) { if (Mathf.Abs(local - .716f) < .2f) { dockEdge = z; dockTop = first.point.y; } continue; }
                    // Anything lower than the dock is water or seabed (part of the gap); anything else is walkable.
                    if (first.point.y < dockLevel - .2f) continue;
                    if (first.point.y > dockTop + .02f) rise = Mathf.Max(rise, first.point.y - dockTop);
                    dockEdge = z; dockTop = first.point.y;
                }
            }
            File.AppendAllText(Report, $"Benchy boarding stations={stations} found={found} x=[{minX:F1},{maxX:F1}] z=[{far:F1},{near:F1}] best gap={(found > 0 ? gap.ToString("F2") : "none")} m step up={step:F2} m (x:gap/up) [{string.Join(", ", seen)}]\n");
            bool boardable = found > 0 && gap < .45f && step < .5f;
            if (!boardable) failed = true;
            File.AppendAllText(Report, (boardable ? "PASS " : "FAIL ") + (found > 0
                ? $"Boarding from the dock is a short step ({gap:F2} m across, {step:F2} m up)\n"
                : "Boarding from the dock is a short step (probe found no dock edge next to the Benchy)\n"));
        }

        static void CaptureBenchy(IslandLobby lobby, Transform hull, MarinaDockActivities dock)
        {
            captureOrigin = lobby.transform.position;
            var side = (eye: new Vector3(-6, 7, -44), target: new Vector3(-20.8f, 2.2f, -28.5f));
            var deck = (eye: new Vector3(-31, 10, -37), target: new Vector3(-20.5f, .8f, -29));
            // Before: the old 4.8 m boat at its old berth, posed for the picture only.
            hull.GetLocalPositionAndRotation(out var position, out var rotation);
            var size = hull.localScale;
            dock.enabled = false;
            hull.SetLocalPositionAndRotation(new Vector3(-20.8f, -.12f, -27.72f), Quaternion.Euler(0, 90, 0));
            hull.localScale = Vector3.one;
            try
            {
                Capture(side.eye, side.target, 50, "Marina-Benchy-Before-Side.png");
                Capture(deck.eye, deck.target, 50, "Marina-Benchy-Before-Deck.png");
            }
            finally
            {
                hull.localScale = size;
                hull.SetLocalPositionAndRotation(position, rotation);
                dock.enabled = true;
                Physics.SyncTransforms();
            }
            Capture(side.eye, side.target, 50, "Marina-Benchy-After-Side.png");
            Capture(deck.eye, deck.target, 50, "Marina-Benchy-After-Deck.png");
            Capture(new Vector3(-25.6f, 2.6f, -22.6f), new Vector3(-22.6f, 1.0f, -26.5f), 50, "Marina-Boarding-Step.png");
        }
    }
}
