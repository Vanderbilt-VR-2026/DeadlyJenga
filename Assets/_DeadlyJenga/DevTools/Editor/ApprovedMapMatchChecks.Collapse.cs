using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q04: structural disasters should break non-Cargo maps up about as much as Cargo.
    // Each trial rebuilds the map, runs one disaster with its match settings for a fixed time,
    // lets the pieces settle, then counts how many map bodies moved more than a metre.
    public static partial class ApprovedMapMatchChecks
    {
        static readonly string[] CollapseMaps =
        {
            "castle", "block-spires", "tidal-circuit", "fossil-basin", "mode-tycoon",
            "mode-twin-caldera", "mode-gingerbread-kingdom", "mode-shrine-city", "mode-walled-castle",
        };
        static readonly string[] CollapseDisasters = { "Earthquake", "Tornado" };

        // Use one map per checked request under the shared warm editor time limit.
        public static void RunCollapseCargo() => StartCollapseMap("castle");
        public static void RunCollapsePileup() => StartCollapseMap("block-spires");
        public static void RunCollapseCircuit() => StartCollapseMap("tidal-circuit");
        public static void RunCollapseFossil() => StartCollapseMap("fossil-basin");
        public static void RunCollapseWaterpark() => StartCollapseMap("mode-tycoon");
        public static void RunCollapseRagnarok() => StartCollapseMap("mode-twin-caldera");
        public static void RunCollapseGingerbread() => StartCollapseMap("mode-gingerbread-kingdom");
        public static void RunCollapseBushido() => StartCollapseMap("mode-shrine-city");
        public static void RunCollapseWalledCastle() => StartCollapseMap("mode-walled-castle");

        static void StartCollapseMap(string mapId) =>
            StartWithReport($"ApprovedMapCollapse-{mapId}.report.txt", mapId + "::collapse");

        const float CollapseSeconds = 12, SettleSeconds = 3, MovedMetres = 1;
        // A non-Cargo map passes when it loses at least this share of what Cargo loses.
        const float ComparableShare = .6f;
        static readonly Dictionary<string, float> cargoCollapse = new();

        static IEnumerator MeasureCollapse(CastlePlaySession session, string mapId, float[] multipliers, bool assert)
        {
            Note($"map force scale={MapDisasterProfile.ForceScale():F2}");
            // Stability: the untouched map should stand still.
            var idle = Snapshot(Services.World);
            yield return Wait(3);
            float drift = MovedShare(idle, .25f);
            Note($"COLLAPSE {mapId} idle drift={drift:P1} bodies={idle.Count}");
            Check(drift < .03f, $"map stands still without a disaster ({drift:P1} moved)");
            if (mapId == "fossil-basin") ReportFossilRegions(idle, .25f, "untouched");

            foreach (var id in CollapseDisasters)
            {
                var prefab = DemoDisasters.Prefabs.FirstOrDefault(p => p && p.name == id);
                if (!prefab) { Note($"{id} is not offered on this map"); continue; }
                foreach (float multiplier in multipliers)
                {
                    session.ResetMap();
                    yield return Wait(2);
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
                    yield return Wait(CollapseSeconds);
                    DemoDisasters.StopAll(session);
                    yield return Wait(SettleSeconds);
                    float moved = MovedShare(start, MovedMetres);
                    wall = Time.realtimeSinceStartup - wall;
                    Note($"COLLAPSE {mapId} {id} x{multiplier} force={force:F1} bodies={start.Count} moved={moved:P1} " +
                         $"wall={wall:F1}s for {CollapseSeconds + SettleSeconds}s");
                    if (mapId == "fossil-basin") ReportFossilRegions(start, MovedMetres, $"{id} x{multiplier}");
                    if (mapId == "castle" && multiplier == 1) cargoCollapse[id] = moved;
                    if (assert && multiplier == 1 && mapId != "castle" && mapId != "mode-walled-castle" &&
                        cargoCollapse.TryGetValue(id, out float cargo))
                        Check(moved >= cargo * ComparableShare,
                            $"{id} breaks up this map comparably to Cargo ({moved:P1} vs Cargo {cargo:P1})");
                }
            }
        }

        static List<(Rigidbody body, Vector3 position, string label, bool kinematic)> Snapshot(IWorldQuery world) =>
            world.Blocks.Where(body => body && body.gameObject.activeInHierarchy)
                .Select(body => (body, body.position, body.name, body.isKinematic)).ToList();

        static void ReportFossilRegions(List<(Rigidbody body, Vector3 position, string label, bool kinematic)> snapshot,
            float metres, string scenario)
        {
            var brontosaurus = snapshot.Where(item => item.label.StartsWith("Brontosaurus ", System.StringComparison.Ordinal)).ToList();
            var remainder = snapshot.Where(item => !item.label.StartsWith("Brontosaurus ", System.StringComparison.Ordinal)).ToList();
            // The approved imported skeleton has 18 individually named bone assemblies.
            Check(brontosaurus.Select(item => item.label).Distinct().Count() == 18,
                $"{scenario}: all 18 brontosaurus assemblies are represented by live rigidbodies");
            Note($"{scenario}: brontosaurus moved {MovedShare(brontosaurus, metres):P1}, rest of map {MovedShare(remainder, metres):P1}");
            Note($"{scenario}: brontosaurus bodies={brontosaurus.Count}, initially kinematic={brontosaurus.Count(item => item.kinematic)}");
            foreach (var item in brontosaurus)
            {
                string travel = !item.body || !item.body.gameObject.activeInHierarchy
                    ? "removed"
                    : $"{Vector3.Distance(item.body.position, item.position):F2} m";
                Note($"{scenario}: {item.label}: {travel}");
            }
        }

        static float MovedShare(List<(Rigidbody body, Vector3 position, string label, bool kinematic)> start, float metres)
        {
            if (start.Count == 0) return 0;
            int moved = start.Count(item => !item.body || !item.body.gameObject.activeInHierarchy ||
                Vector3.Distance(item.body.position, item.position) > metres);
            return moved / (float)start.Count;
        }
    }
}
