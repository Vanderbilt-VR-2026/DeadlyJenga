using UnityEngine;
using System.Collections.Generic;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class SphinxJunctionMap
    {
        readonly List<(Collider First, Collider Second)> authoredSeams = new();
        readonly HashSet<Rigidbody> bakedMembers = new();

        Rigidbody AddBakedMember(string name)
        {
            var center = structure.BoundsOf(name).center;
            Begin(name, center.x, center.y, center.z);
            var body = End();
            bakedMembers.Add(body);
            return body;
        }

        void BuildBakedSphinx()
        {
            // The long front paws reach past the original plaza edge. Each extension has
            // its own visible pier, and can fail independently of the main island.
            foreach (int side in new[] { -1, 1 })
            {
                Begin("Forepaw extension driven pier " + side, side * 6.2f, 0, -16.61f);
                Box(0, -.65f, 0, 2.8f, 4.3f, 2.58f, Shade);
                Box(0, .48f, 0, 2.94f, .35f, 2.7f, Teal, false);
                Box(0, 1.18f, 0, 3.65f, .64f, 2.94f, Honey);
                End(true);
                Begin("Forepaw extension paving " + side, side * 6.2f, 2, -16.61f);
                Box(0, 0, 0, 5.15f, 1, 3.18f, Sand);
                End();
            }

            var west = AddBakedMember("Sphinx shoulder bearing -1");
            var east = AddBakedMember("Sphinx shoulder bearing 1");
            var chest = AddBakedMember("Sphinx chest lintel");
            Fasten(chest, west);
            Fasten(chest, east);

            Rigidbody tailBearing = null;
            foreach (var name in structure.Names)
            {
                if (name.StartsWith("Sphinx torso bay", System.StringComparison.Ordinal) ||
                    name.StartsWith("Foreleg", System.StringComparison.Ordinal) ||
                    name.StartsWith("Hind ", System.StringComparison.Ordinal))
                {
                    var member = AddBakedMember(name);
                    if (name == "Sphinx torso bay 13") tailBearing = member;
                }
                else if (name.StartsWith("Tail", System.StringComparison.Ordinal))
                {
                    var segment = AddBakedMember(name);
                    if (tailBearing) Fasten(segment, tailBearing);
                    tailBearing = segment;
                }
            }
            AddBakedMember("Sphinx left forepaw");
            AddBakedMember("Sphinx right forepaw");
            AddBakedMember("Sphinx west stairs");
            AddBakedMember("Sphinx east stairs");

            var crown = structure.BoundsOf("Sphinx carved crown");
            Begin("Sphinx carved crown", crown.center.x, crown.center.y, crown.center.z);
            Vector3 size = crown.size;
            float baseHeight = 11.58f;
            float height = crown.max.y - baseHeight;
            model.BearingBox(Vector3.up * (baseHeight + height * .5f - crown.center.y),
                new Vector3(size.x * .72f, height, size.z * .72f));
            var head = End();
            bakedMembers.Add(head);
            Fasten(head, chest);
        }

        // The whole town, pyramid and sphinx come from the Blender export, member by member, with the
        // same bearing colliders the Blender stand and pull tests use. Only the railway is built in code.
        const string TownMarker = "Pyramid podium and hall floor";

        void BuildBakedTown()
        {
            var byName = new Dictionary<string, Rigidbody>();
            foreach (var name in structure.Names)
            {
                if (name.StartsWith("Rail bridge ", System.StringComparison.Ordinal)) continue;   // placed by Railway()
                if (name.StartsWith("@", System.StringComparison.Ordinal)) continue;              // export notes, not members
                var bounds = structure.SolidBoundsOf(name);
                Begin(name, bounds.center.x, bounds.center.y, bounds.center.z);
                // The Blender physics export has proxy-only boxes for these four members.
                // Draw the sandstone to the exact bearing dimensions; End adds their existing colliders.
                if (name.StartsWith("Forepaw extension ", System.StringComparison.Ordinal))
                {
                    bool pier = name.StartsWith("Forepaw extension driven pier ", System.StringComparison.Ordinal);
                    var size = bounds.size;
                    Box(0,0,0,size.x,size.y,size.z,pier ? Shade : Sand,false);
                    if (pier) Box(0,size.y*.26f,0,size.x+.06f,.28f,size.z+.06f,Teal,false);
                }
                var body = End();
                if (bounds.min.y < .40f || name == TownMarker)
                {
                    body.GetComponent<JunctionMember>().Seat(null);
                }
                bakedMembers.Add(body);
                byName[name] = body;
                if (name.StartsWith("Plaza paving ", System.StringComparison.Ordinal) && name.EndsWith(",-2", System.StringComparison.Ordinal))
                    plazas.Add(body);
            }
            void Pin(string member, string bearing)
            {
                if (byName.TryGetValue(member, out var a) && byName.TryGetValue(bearing, out var b) && a != b) Fasten(a, b);
            }
            Mortar(byName, .054f, "Great pyramid | course", "Great pyramid | front railway", "Great pyramid | rear railway",
                "Great pyramid | teal band");
            Mortar(byName, .27f, "Sphinx", "Tail", "Hind", "Foreleg");   // looser sculpt joints (15 cm Blender)
            Pin("Plaza paving 0,0", "Driven sandstone pier 0,0");
            Pin("Sphinx chest lintel", "Sphinx shoulder bearing -1");
            Pin("Sphinx chest lintel", "Sphinx shoulder bearing 1");
            Pin("Sphinx carved crown", "Sphinx chest lintel");
            string previous = "Sphinx torso bay 13";
            foreach (var name in structure.Names)
            {
                if (!name.StartsWith("Tail", System.StringComparison.Ordinal)) continue;
                Pin(name, previous);
                previous = name;
            }
        }

        // Masonry: every stone of the pyramid shell (or piece of the carved sphinx) is fastened to each stone it
        // touches, the lighter stone's joint carrying the bond. The hollow stepped shell then stands as one
        // body until a pull, an impact or a disaster breaks the joints (matching the Blender stand test).
        void Mortar(Dictionary<string, Rigidbody> byName, float reach, params string[] prefixes)
        {
            var stones = new List<(Rigidbody body, Bounds box)>();
            foreach (var pair in byName)
                foreach (var prefix in prefixes)
                    if (pair.Key.StartsWith(prefix, System.StringComparison.Ordinal))
                    {
                        var box = structure.SolidBoundsOf(pair.Key);
                        box.Expand(reach);   // touching within reach/2 on every side
                        stones.Add((pair.Value, box));
                        break;
                    }
            stones.Sort((a, b) => a.box.min.x.CompareTo(b.box.min.x));
            for (int i = 0; i < stones.Count; i++)
                for (int j = i + 1; j < stones.Count && stones[j].box.min.x <= stones[i].box.max.x; j++)
                {
                    if (!stones[i].box.Intersects(stones[j].box)) continue;
                    var (light, heavy) = stones[i].body.mass <= stones[j].body.mass
                        ? (stones[i].body, stones[j].body) : (stones[j].body, stones[i].body);
                    var joint = light.gameObject.AddComponent<FixedJoint>();
                    joint.connectedBody = heavy;
                    joint.breakForce = light.mass * 190;
                    joint.breakTorque = light.mass * 260;
                }
        }

        void BuildBakedLandmarkAdditions()
        {
            var shop = AddBakedMember("Tack shop frame");
            Fasten(AddBakedMember("Tack shop roof"), shop);
            AddBakedMember("Copper Canyon ticket room");
            AddBakedMember("Pyramid broad exterior stair");
        }

        void ExcludeAuthoredOverlaps()
        {
            // Sculpted silhouette sections can overlap in Blender. Exclude only those
            // exact collider pairs at the authored pose, then restore their contacts
            // when the pieces pull apart. Players still collide with every member.
            var colliders = built.GetComponentsInChildren<Collider>();
            bool town = structure.Has(TownMarker);
            var boundsByCollider = new Bounds[colliders.Length];
            var bodyByCollider = new Rigidbody[colliders.Length];
            for (int i = 0; i < colliders.Length; i++)
            {
                boundsByCollider[i] = colliders[i].bounds;
                bodyByCollider[i] = colliders[i].attachedRigidbody;
            }
            var pairs = FindAuthoredOverlapPairs(boundsByCollider, bodyByCollider);
            // Pair processing still uses original collider order so the round-robin restoration is unchanged.
            foreach (var (i, j) in pairs)
            {
                var firstBody = bodyByCollider[i];
                var secondBody = bodyByCollider[j];
                var bounds = boundsByCollider[i];
                var otherBounds = boundsByCollider[j];
                // Keep shallow top bearings and kinematic baked foundations in contact.
                if (town && (bounds.min.y > otherBounds.max.y - .14f || otherBounds.min.y > bounds.max.y - .14f)) continue;
                if (town && (firstBody && firstBody.isKinematic && bakedMembers.Contains(firstBody) ||
                             secondBody && secondBody.isKinematic && bakedMembers.Contains(secondBody))) continue;
                var first = colliders[i];
                var second = colliders[j];
                if (!Penetration(first, second, out float depth) || depth < .021f) continue;
                Physics.IgnoreCollision(first, second);
                authoredSeams.Add((first, second));
            }
        }

        List<(int first, int second)> FindAuthoredOverlapPairs(Bounds[] bounds, Rigidbody[] owners)
        {
            int count = bounds.Length;
            var order = new int[count];
            var minX = new float[count];
            var maxX = new float[count];
            var isBaked = new bool[count];
            for (int i = 0; i < count; i++)
            {
                order[i] = i;
                minX[i] = bounds[i].min.x;
                maxX[i] = bounds[i].max.x;
                isBaked[i] = bakedMembers.Contains(owners[i]);
            }
            System.Array.Sort(minX, order);

            var active = new List<int>();
            var pairs = new List<(int first, int second)>();
            for (int sorted = 0; sorted < count; sorted++)
            {
                int i = order[sorted];
                for (int k = active.Count - 1; k >= 0; k--)
                {
                    int j = active[k];
                    if (maxX[j] < minX[sorted])
                    {
                        active[k] = active[^1];
                        active.RemoveAt(active.Count - 1);
                        continue;
                    }
                    if (owners[i] == owners[j] || !isBaked[i] && !isBaked[j] || !bounds[i].Intersects(bounds[j])) continue;
                    pairs.Add((Mathf.Max(i, j), Mathf.Min(i, j)));
                }
                active.Add(i);
            }
            pairs.Sort();
            return pairs;
        }

        static bool Penetration(Collider first, Collider second, out float depth)
        {
            return Physics.ComputePenetration(first, first.transform.position, first.transform.rotation,
                second, second.transform.position, second.transform.rotation, out _, out depth);
        }

        // A few seams per cleanup tick, round robin, so a big town never tests them all in one step (Q89).
        // A pair whose pieces are both still held or in their built pose has not pulled apart, so it skips the test.
        const int SeamChecksPerTick = 48;
        int seamCursor;
        void RestoreSeparatedContacts()
        {
            for (int k = 0; k < SeamChecksPerTick && authoredSeams.Count > 0; k++)
            {
                if (seamCursor >= authoredSeams.Count) seamCursor = 0;
                var (first, second) = authoredSeams[seamCursor];
                if (first && second && first.gameObject.activeInHierarchy && second.gameObject.activeInHierarchy)
                {
                    if (Resting(first) && Resting(second) || Penetration(first, second, out _)) { seamCursor++; continue; }
                    Physics.IgnoreCollision(first, second, false);
                }
                int last = authoredSeams.Count - 1;
                authoredSeams[seamCursor] = authoredSeams[last];
                authoredSeams.RemoveAt(last);
            }
        }

        bool Resting(Collider shape)
        {
            var body = shape.attachedRigidbody;
            return !body || body.isKinematic || !Loose(body);
        }

        float RailRise(float x, float z)
        {
            if (structure == null) return 0;
            float approach = Mathf.SmoothStep(0, 1, Mathf.Clamp01((x + 16f) / 10f));
            float exit = Mathf.SmoothStep(0, 1, Mathf.Clamp01((11.1f - x) / 9.6f));
            float distance = (z - 10.4f) / 9.2f;
            float squared = distance * distance;
            return .49f * approach * exit * Mathf.Exp(-squared * squared);
        }
    }
}
