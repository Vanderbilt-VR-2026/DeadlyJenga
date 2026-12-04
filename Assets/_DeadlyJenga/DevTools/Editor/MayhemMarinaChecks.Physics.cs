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
    // Quest playtest Q36 (panda + palms), Q37 (tiki collision) and Q42 (Benchy collision and body)
    // in the actual Mayhem Marina lobby. Batch entry: MayhemMarinaChecks.RunMarinaPhysics.
    public static partial class MayhemMarinaChecks
    {
        const BindingFlags AnyMember = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        public static void RunMarinaPhysics()
        {
            SessionState.SetBool(Key + "MarinaPhysics", true);
            RunLayout(false);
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

        static float BoatProbe(Transform boat, Rigidbody body, Vector3 from, Vector3 direction, float distance)
        {
            var origin = boat.TransformPoint(from);
            var hits = Physics.RaycastAll(origin, boat.TransformDirection(direction), distance, ~(1 << Layers.Survivor), QueryTriggerInteraction.Ignore)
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
            yield return Stand("roof", new Vector3(0, 2.8f, .3f), 2.4f, 2.85f);
            Check(high - low > .01f, $"The boat keeps bobbing with a rider ({high - low:F3} m)");
            player.Place(lobby.SafeSpawnPoint(), Quaternion.identity);
            yield return Wait(.5f);

            float before = hull.position.y, peak = before;
            motion.Push(Vector3.up * 8, null);
            float stop = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < stop) { peak = Mathf.Max(peak, hull.position.y); yield return null; }
            Check(peak - before > .12f, $"A shove heaves the boat ({peak - before:F2} m)");
            yield return Wait(3);
            var rest = lobby.transform.InverseTransformPoint(hull.position);
            Check(Vector3.Distance(rest, new Vector3(-20.8f, -.12f, -27.72f)) < .4f, "The boat settles back into its berth");
        }
    }
}
