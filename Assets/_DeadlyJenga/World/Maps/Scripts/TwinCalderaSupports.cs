using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    // Ragnarok's stones are held where they were built (Quest playtest Q96). Each stone rests on the
    // stones directly under it. Disasters wear stones down, high and outer ones first, and may loosen
    // a share of the map per second; a stone whose every support is gone falls the same physics step.
    static class TwinCalderaSupports
    {
        // How far a stone is lowered to find what it rests on.
        const float Probe = .06f;

        public static MagneticStructure Build(Transform root, IReadOnlyList<Rigidbody> bodies)
        {
            var structure = root.gameObject.AddComponent<MagneticStructure>();
            structure.UseBatchedBreakaway();
            structure.UseRestingSupport();
            int crowns = 0;
            foreach (var body in bodies)
                if (TwinCalderaRock.IsPipeCrown(body.name)) crowns++;
            structure.looseShare = .02f * (bodies.Count - crowns) / bodies.Count;
            // Split the existing release rate so one district cannot starve another.
            structure.SetHazardBreakShares(.50f, .42f, .08f);
            structure.shelteredWear = .2f;
            // Loose stones sit on held ones, so they need a real shove to tumble clear.
            structure.looseKick = 7f;
            // Heavy rock: a falling stone needs a harder hit to knock a held one loose at once.
            structure.hitRelease = 6f;

            var shapes = new Collider[bodies.Count];
            var owner = new Dictionary<Collider, int>();
            var blocks = new MagneticBlock[bodies.Count];
            for (int i = 0; i < bodies.Count; i++)
            {
                var body = bodies[i];
                var mesh = body.GetComponent<MeshCollider>();
                shapes[i] = mesh && mesh.enabled ? mesh : body.GetComponent<Collider>();
                owner[shapes[i]] = i;
                var block = body.gameObject.AddComponent<MagneticBlock>();
                block.strength = 3;
                float variation = ((uint)i * 2654435761u >> 24) / 255f;
                block.breakawayResistance = Mathf.Lerp(4f, 9f, variation);
                // Dense imported outcrops need to shed their individual stones under normal disaster tuning.
                if (TwinCalderaRock.IsPipeCrown(body.name))
                {
                    block.breakawayResistance *= .15f;
                    block.hazardBreakGroup = 1;
                }
                else if (IsObsidianDistrict(body.name))
                {
                    block.breakawayResistance *= .42f;
                    block.hazardBreakGroup = 2;
                }
                blocks[i] = block;
                structure.Add(block);
            }

            Physics.SyncTransforms();
            var near = new Collider[64];
            int mask = ~((1 << Layers.Survivor) | (1 << Layers.Surface));
            var drop = Vector3.down * Probe;
            for (int i = 0; i < shapes.Length; i++)
            {
                var shape = shapes[i];
                if (!shape) { blocks[i].foundationAnchor = true; continue; }
                var bounds = shape.bounds;
                var t = shape.transform;
                int n = Physics.OverlapBoxNonAlloc(bounds.center + drop, bounds.extents + Vector3.one * .01f, near,
                    Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                bool ground = false;
                int supports = 0;
                for (int k = 0; k < n; k++)
                {
                    var other = near[k];
                    if (!other || other == shape || other.isTrigger) continue;
                    bool held = owner.TryGetValue(other, out int j);
                    // A support sits lower than the stone it carries, so supports never form a loop.
                    if (held && (j == i || other.bounds.center.y >= bounds.center.y)) continue;
                    if (!held && other.attachedRigidbody && !other.attachedRigidbody.isKinematic) continue;
                    if (!Physics.ComputePenetration(shape, t.position + drop, t.rotation,
                            other, other.transform.position, other.transform.rotation, out var direction, out _)) continue;
                    // Only contact underneath counts; a stone beside this one does not hold it up.
                    if (direction.y < .3f) continue;
                    if (held) { structure.ConnectResting(j, i); supports++; }
                    else ground = true;
                }
                // Stones on the ground (or with nothing found under them) are foundations.
                blocks[i].foundationAnchor = ground || supports == 0;
            }
            structure.Recompute();
            return structure;
        }

        static bool IsObsidianDistrict(string name) =>
            name.StartsWith("Obsidian shard ", System.StringComparison.Ordinal) ||
            name.StartsWith("Obsidian terrace ", System.StringComparison.Ordinal);
    }
}
