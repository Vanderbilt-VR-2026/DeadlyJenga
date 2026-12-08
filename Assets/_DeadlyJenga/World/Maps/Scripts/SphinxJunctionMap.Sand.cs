using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    // Q75: debris that falls onto the open sand is caught by it and sinks slowly, like the island
    // maps' quicksand (CastleDebris), instead of dropping straight through.
    // Cheap on Quest: a reach test every cleanup tick, and per-step work only for pieces near or in the sand.
    public sealed partial class SphinxJunctionMap
    {
        public const float SandSurface = -.74f;        // map height of the drawn sand disc
        const float SinkPace = .35f, SinkSeconds = 25f;

        struct Sinking { public Rigidbody body; public float began, entry, top; }

        readonly Dictionary<Rigidbody, float> reach = new();
        readonly Dictionary<Rigidbody, Vector3> authored = new();
        readonly Dictionary<Rigidbody, Collider[]> shapesOf = new();
        readonly List<Rigidbody> nearSand = new();
        readonly List<Sinking> sinking = new();
        readonly HashSet<Rigidbody> caught = new();

        public int SunkInSand { get; private set; }
        public int SinkingInSand => sinking.Count;
        public float SandHeight => transform.TransformPoint(0, SandSurface, 0).y;
        public bool IsSinkingInSand(Rigidbody body) => caught.Contains(body);

        void ResetSand()
        {
            reach.Clear(); authored.Clear(); shapesOf.Clear(); nearSand.Clear(); sinking.Clear(); caught.Clear();
            links.Clear(); stiff.Clear(); stiff.AddRange(bodies); stiffCursor = 0; RelaxedDebris = 0;
            foreach (var joint in built.GetComponentsInChildren<Joint>())
            {
                Link(joint.GetComponent<Rigidbody>(), joint);
                if (joint.connectedBody) Link(joint.connectedBody, joint);
            }
            foreach (var rb in bodies)
            {
                rb.solverIterations = StructureIterations;
                rb.solverVelocityIterations = StructureVelocityIterations;
            }
            foreach (var rb in bodies)
            {
                float r = 0;
                var shapes = rb.GetComponentsInChildren<Collider>();
                shapesOf[rb] = shapes;
                foreach (var shape in shapes)
                {
                    if (shape.isTrigger) continue;
                    var b = shape.bounds;
                    r = Mathf.Max(r, Vector3.Distance(rb.position, b.center) + b.extents.magnitude);
                }
                reach[rb] = Mathf.Max(r, .5f);
                authored[rb] = transform.InverseTransformPoint(rb.position);
            }
        }

        // Every cleanup tick: list the loose pieces close enough to reach the sand soon.
        // Pieces still in their built pose (driven piers reach below the sand) are skipped here, so the
        // per-step catch below only looks at real debris (Q89: it tested the whole town every step).
        void ScanSand()
        {
            nearSand.Clear();
            float sand = SandHeight;
            foreach (var rb in bodies)
            {
                if (!rb.gameObject.activeSelf || rb.isKinematic || caught.Contains(rb) || !Loose(rb)) continue;
                if (rb.position.y - reach[rb] < sand + 3 + Mathf.Max(0, -rb.linearVelocity.y) * .25f) nearSand.Add(rb);
            }
        }

        static readonly ProfilerMarker SandCatchMarker = new("DJ.Sphinx.SandCatch");
        static readonly ProfilerMarker SandMoveMarker = new("DJ.Sphinx.SandMove");

        // Every physics step: catch pieces as they touch the sand, then sink them.
        void SinkInSand()
        {
            float sand = SandHeight;
            float now = Time.time;
            using (SandCatchMarker.Auto()) CatchSandDebris(sand, now);
            using (SandMoveMarker.Auto()) MoveSinkingDebris(sand, now);
        }

        void CatchSandDebris(float sand, float now)
        {
            for (int i = nearSand.Count - 1; i >= 0; i--)
            {
                var rb = nearSand[i];
                if (!rb || !rb.gameObject.activeSelf || rb.isKinematic) { nearSand.RemoveAt(i); continue; }

                Vector3 position = rb.position;
                if (position.y - reach[rb] > sand || !Loose(rb, position)) continue;
                SandBoundsY(position.y, shapesOf[rb], out float bottom, out float highest);
                if (bottom > sand) continue;

                nearSand.RemoveAt(i);
                caught.Add(rb);
                sinking.Add(new Sinking
                {
                    body = rb,
                    began = now,
                    entry = Mathf.Min(3, Mathf.Max(SinkPace, -rb.linearVelocity.y)),
                    top = highest - position.y
                });
                rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                rb.isKinematic = true;
            }
        }

        void MoveSinkingDebris(float sand, float now)
        {
            float step = Time.fixedDeltaTime;
            for (int i = sinking.Count - 1; i >= 0; i--)
            {
                var piece = sinking[i];
                var rb = piece.body;
                if (!rb || !rb.gameObject.activeSelf) { sinking.RemoveAt(i); continue; }
                float age = now - piece.began;

                // Submit translation and rotation as one kinematic target for the next step.
                float pace = Mathf.Lerp(piece.entry, SinkPace, Mathf.Clamp01(age * 2)) * (.8f + .2f * Mathf.Sin(age * 2.3f + i));
                Quaternion rotation = Quaternion.Euler(Mathf.Sin(age * 1.7f) * .3f, 0, Mathf.Cos(age * 1.3f) * .3f) * rb.rotation;
                rb.Move(rb.position + Vector3.down * pace * step, rotation);
                if (rb.position.y + piece.top < sand - .2f || age > SinkSeconds)
                {
                    rb.gameObject.SetActive(false);
                    sinking.RemoveAt(i);
                    SunkInSand++;
                }
            }
        }

        // Q89: a disaster wakes the whole glued town at once, and every member solved 18 + 5 passes per step.
        // Members standing in the town use 10 + 2. A piece whose joints have all broken and that has left its
        // built pose is plain debris and uses the project default. A few pieces are looked at per cleanup tick,
        // so this never scans the whole town in one step.
        const int StructureIterations = 10, StructureVelocityIterations = 2;
        readonly Dictionary<Rigidbody, List<Joint>> links = new();
        readonly List<Rigidbody> stiff = new();
        int stiffCursor;
        public int RelaxedDebris { get; private set; }

        void Link(Rigidbody body, Joint joint)
        {
            if (!body) return;
            if (!links.TryGetValue(body, out var list)) links[body] = list = new List<Joint>(2);
            list.Add(joint);
        }

        bool Bound(Rigidbody rb)
        {
            if (!links.TryGetValue(rb, out var list)) return false;
            foreach (var joint in list) if (joint) return true;
            return false;
        }

        void RelaxFreeDebris()
        {
            for (int k = 0; k < 64 && stiff.Count > 0; k++)
            {
                if (stiffCursor >= stiff.Count) stiffCursor = 0;
                var rb = stiff[stiffCursor];
                if (rb && rb.gameObject.activeSelf && (rb.isKinematic || Bound(rb) || !Loose(rb))) { stiffCursor++; continue; }
                if (rb && rb.gameObject.activeSelf)
                {
                    rb.solverIterations = Physics.defaultSolverIterations;
                    rb.solverVelocityIterations = Physics.defaultSolverVelocityIterations;
                    RelaxedDebris++;
                }
                int last = stiff.Count - 1;
                stiff[stiffCursor] = stiff[last];
                stiff.RemoveAt(last);
            }
        }

        // Pieces still standing where they were built (such as driven piles) are not debris.
        bool Loose(Rigidbody rb) => Loose(rb, rb.position);

        bool Loose(Rigidbody rb, Vector3 position)
        {
            if (!authored.TryGetValue(rb, out var start)) return true;
            var now = transform.InverseTransformPoint(position);
            var moved = now - start;
            return start.y - now.y > .3f || moved.x * moved.x + moved.z * moved.z > 1 || rb.linearVelocity.y < -.5f;
        }

        // Sand only reads Y. Retain Bounds.Encapsulate's min-point, then max-point rounding.
        static void SandBoundsY(float bodyY, Collider[] shapes, out float bottom, out float top)
        {
            bool any = false;
            float center = bodyY, extent = 0;
            foreach (var shape in shapes)
            {
                if (!shape || shape.isTrigger || !shape.enabled) continue;
                var bounds = shape.bounds;
                float shapeCenter = bounds.center.y;
                float shapeExtent = bounds.extents.y;
                if (!any)
                {
                    center = shapeCenter;
                    extent = shapeExtent;
                    any = true;
                    continue;
                }
                EncapsulateSandY(ref center, ref extent, shapeCenter - shapeExtent);
                EncapsulateSandY(ref center, ref extent, shapeCenter + shapeExtent);
            }
            bottom = center - extent;
            top = center + extent;
        }

        static void EncapsulateSandY(ref float center, ref float extent, float point)
        {
            float min = Mathf.Min(center - extent, point);
            float max = Mathf.Max(center + extent, point);
            extent = (max - min) * .5f;
            center = min + extent;
        }
    }
}
