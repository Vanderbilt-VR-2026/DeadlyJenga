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

        static IEnumerator MeasureCollapse(CastlePlaySession session, string mapId, float[] multipliers, bool assert)
        {
            Note($"map force scale={MapDisasterProfile.ForceScale():F2}");
            // Stability: the untouched map should stand still.
            var idle = Snapshot(Services.World);
            yield return Wait(2);
            float drift = MovedShare(idle, .25f);
            Note($"COLLAPSE {mapId} idle drift={drift:P1} bodies={idle.Count}");
            Check(drift < .03f, $"map stands still without a disaster ({drift:P1} moved)");

            // The most destructive structural disaster per map is compared, since a tornado's route is random.
            float worst = 0;
            foreach (var id in CollapseDisasters)
            {
                var prefab = DemoDisasters.Prefabs.FirstOrDefault(p => p && p.name == id);
                if (!prefab) { Note($"{id} is not offered on this map"); continue; }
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
                    yield return Wait(CollapseSeconds);
                    DemoDisasters.StopAll(session);
                    yield return Wait(SettleSeconds);
                    float moved = MovedShare(start, MovedMetres);
                    wall = Time.realtimeSinceStartup - wall;
                    Note($"COLLAPSE {mapId} {id} x{multiplier} force={force:F1} bodies={start.Count} moved={moved:P1} " +
                         $"wall={wall:F1}s for {CollapseSeconds + SettleSeconds}s{MagnetNote()}");
                    if (multiplier == 1) worst = Mathf.Max(worst, moved);
                    if (assert && multiplier == 1)
                        Check(moved <= FlattenedShare, $"one {id} does not flatten the map ({moved:P1} moved)");
                }
            }
            if (mapId == "castle") cargoWorst = worst;
            else if (assert)
                Check(worst >= cargoWorst * ComparableShare,
                    $"the strongest structural disaster breaks up this map comparably to Cargo ({worst:P1} vs Cargo {cargoWorst:P1})");
        }

        // Held structures (Block Spires, Waterpark): how many of their blocks the disaster broke loose.
        static string MagnetNote()
        {
            int blocks = 0, broken = 0;
            foreach (var structure in Object.FindObjectsByType<MagneticStructure>(FindObjectsSortMode.None))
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
