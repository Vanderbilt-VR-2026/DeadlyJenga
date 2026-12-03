using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        readonly List<Vector3> lanternPerches = new List<Vector3>();
        readonly RaycastHit[] lanternHits = new RaycastHit[8];
        System.Random lanternRandom = new System.Random(4271);
        bool lanternOpening = true;

        public readonly struct LanternPerchWork
        {
            public readonly bool opening;
            public readonly int bodies, ringRays, lowRays, raisedRays, clearanceQueries;
            public readonly float elapsed, height;
            public readonly double milliseconds;

            internal LanternPerchWork(bool opening, int bodies, int ringRays, int lowRays, int raisedRays,
                int clearanceQueries, float elapsed, float height, double milliseconds)
            {
                this.opening = opening;
                this.bodies = bodies;
                this.ringRays = ringRays;
                this.lowRays = lowRays;
                this.raisedRays = raisedRays;
                this.clearanceQueries = clearanceQueries;
                this.elapsed = elapsed;
                this.height = height;
                this.milliseconds = milliseconds;
            }
        }

        public static event System.Action<LanternPerchWork> LanternPerchMeasured;

        struct LanternSearchCost
        {
            public int ring, low, raised, clearance;
        }


        const int LanternSolidMask=(1<<Layers.Block)|(1<<Layers.Surface)|1;
        static bool LanternPathClear(Vector3 from,Vector3 to) =>
            !Physics.Linecast(from,to,LanternSolidMask,QueryTriggerInteraction.Ignore);

        bool GongSurge => Authority ? simulation != null && simulation.GongActive : frame.lantern != null && frame.lantern.gongRemaining > 0;

        void TickLanternWorld()
        {
            if (!Authority || simulation == null || Rules.mode != GameModeKind.Ninja) return;
            if (simulation.Phase != RoundPhase.Playing && simulation.Phase != RoundPhase.Countdown) { lanternOpening = true; return; }
            var world = Services.World; if (world == null) return;
            simulation.LanternPathClear ??= LanternPathClear;
            if (simulation.LanternNeedsPerch)
            {
                if (lanternOpening && !WalkableLanternGround &&
                    (simulation.Phase != RoundPhase.Playing || simulation.Elapsed < .2f)) return;
                simulation.PerchLantern(LanternPerch(simulation.Lantern.position, lanternOpening));
                lanternOpening = false;
                return;
            }
            var l = simulation.Lantern; if (!string.IsNullOrEmpty(l.carrier)) return;
            var p = l.position; var bounds = world.PlayableBounds;
            p.x = Mathf.Clamp(p.x, bounds.min.x + .5f, bounds.max.x - .5f); p.z = Mathf.Clamp(p.z, bounds.min.z + .5f, bounds.max.z - .5f);
            int mask = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            if (Physics.Raycast(p + Vector3.up * .2f, Vector3.down, out var hit, 200, mask, QueryTriggerInteraction.Ignore) && hit.point.y > world.WaterHeight(hit.point) + .1f)
            { float floor = hit.point.y + .75f; p.y = p.y > floor ? Mathf.Max(floor, p.y - 2.2f) : floor; simulation.SettleLantern(p); }
            else simulation.PerchLantern(LanternPerch(p, false));
        }

        bool WalkableLanternGround => Rules.island == IslandRule.Walkable &&
            AuthoredLayout() is not { sinkingGround:true };

        // Courtyard spots and wide, exposed rooftops. The opening perch is on the ground; later perches flee far away.
        Vector3 LanternPerch(Vector3 from, bool opening)
        {
            var world = Services.World; lanternPerches.Clear();
            var measure = LanternPerchMeasured;
            long started = measure == null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            LanternSearchCost cost = default;
            float water = world.WaterHeight(world.Center); var bounds = world.PlayableBounds;
            int ground = 0;
            bool walkableGround = WalkableLanternGround;
            for (int i = 0; i < 24; i++)
            {
                float a = (float)lanternRandom.NextDouble() * Mathf.PI * 2, r = opening ? .3f : .25f + (float)lanternRandom.NextDouble() * .6f;
                var probe = new Vector3(world.Center.x + Mathf.Sin(a) * bounds.extents.x * r, bounds.max.y + 5, world.Center.z + Mathf.Cos(a) * bounds.extents.z * r);
                cost.ring++;
                if (!Physics.Raycast(probe, Vector3.down, out var hit, bounds.size.y + 40, (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore)) continue;
                var support = LootBody(hit.collider);
                if (walkableGround ? support : !StableLootSupport(support)) continue;
                if (hit.normal.y < .9f || hit.point.y < water + .2f || hit.point.y > bounds.min.y + 1.5f)
                    continue;
                cost.clearance++;
                if (!LanternStandingRoom(hit.point)) continue;
                var candidate = hit.point + Vector3.up * .95f;
                if (opening && !walkableGround && !LanternOpeningClear(candidate)) continue;
                lanternPerches.Add(candidate); ground++;
            }
            if (!walkableGround && ground == 0)
            {
                CollectLowLanternSupports(world, bounds, water, opening, ref cost);
                ground = lanternPerches.Count;
            }
            if (!opening) foreach (var body in world.Blocks)
            {
                if (!body || !body.gameObject.activeInHierarchy || body.linearVelocity.sqrMagnitude > .5f || Vector3.Dot(body.transform.up, Vector3.up) < .97f) continue;
                var collider = body.GetComponent<Collider>(); if (!collider) continue;
                var b = collider.bounds; if (b.extents.x < 1.4f || b.extents.z < 1.4f || b.max.y > bounds.min.y + 13 || b.max.y < water + 2) continue;
                var origin = new Vector3(b.center.x, b.max.y + 4, b.center.z);
                cost.raised++;
                int n = Physics.RaycastNonAlloc(origin, Vector3.down, lanternHits, 6, (1 << Layers.Block) | 1, QueryTriggerInteraction.Ignore);
                float nearest = float.MaxValue; Rigidbody first = null;
                for (int i = 0; i < n; i++) if (lanternHits[i].distance < nearest) { nearest = lanternHits[i].distance; first = lanternHits[i].rigidbody; }
                if (first != body) continue;
                var edge = new Vector3(b.center.x + Mathf.Sign(b.center.x - world.Center.x + .01f) * (b.extents.x - .9f), b.max.y + .75f, b.center.z + Mathf.Sign(b.center.z - world.Center.z + .01f) * (b.extents.z - .9f));
                cost.clearance++;
                if (!Physics.CheckCapsule(edge + Vector3.up * .52f, edge + Vector3.up * 1.38f, .46f,
                    LanternSolidMask, QueryTriggerInteraction.Ignore)) lanternPerches.Add(edge);
            }
            if (lanternPerches.Count == 0)
                return RecordPerch(world.SafeSpawnPoint() + Vector3.up * .75f);
            bool high = !opening && lanternPerches.Count > ground && lanternRandom.NextDouble() < .4;
            Vector3 best = lanternPerches[0]; float bestScore = float.MinValue;
            for (int i = 0; i < lanternPerches.Count; i++)
            {
                var perch = lanternPerches[i]; if (!opening && (i >= ground) != high) continue;
                float score = opening ? -Mathf.Abs(new Vector2(perch.x - world.Center.x, perch.z - world.Center.z).magnitude - 10)
                    : -Mathf.Abs(Vector3.Distance(perch, from) - 18) + (float)lanternRandom.NextDouble() * 10;
                if (score > bestScore) { bestScore = score; best = perch; }
            }
            return RecordPerch(best);

            Vector3 RecordPerch(Vector3 point)
            {
                if (measure != null)
                {
                    double milliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - started) *
                        1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    measure(new LanternPerchWork(opening, world.Blocks.Count, cost.ring, cost.low,
                        cost.raised, cost.clearance, simulation.Elapsed, point.y, milliseconds));
                }
                return point;
            }
        }

        void CollectLowLanternSupports(IWorldQuery world, Bounds bounds, float water, bool opening,
            ref LanternSearchCost cost)
        {
            foreach (var body in world.Blocks)
            {
                if (!StableLootSupport(body) || !body.TryGetComponent<Collider>(out var shape)) continue;
                var deck = shape.bounds;
                if (deck.max.y < water + .2f || deck.max.y > bounds.min.y + 1.5f ||
                    deck.extents.x < .8f || deck.extents.z < .8f) continue;
                Vector3 center = new Vector3(deck.center.x, deck.max.y + 1.5f, deck.center.z);
                int sampleCount = opening ? 5 : 1;
                for (int i = 0; i < sampleCount; i++)
                {
                    var above = center;
                    if (i > 0)
                    {
                        above.x += (i <= 2 ? -1 : 1) * (deck.extents.x - .65f);
                        above.z += (i % 2 == 0 ? -1 : 1) * (deck.extents.z - .65f);
                    }
                    cost.low++;
                    if (!Physics.Raycast(above, Vector3.down, out var hit, 2, LanternSolidMask, QueryTriggerInteraction.Ignore) ||
                        LootBody(hit.collider) != body || hit.normal.y < .9f ||
                        hit.point.y < world.WaterHeight(hit.point) + .2f) continue;
                    cost.clearance++;
                    if (!LanternStandingRoom(hit.point)) continue;
                    var candidate = hit.point + Vector3.up * .75f;
                    if (opening && !LanternOpeningClear(candidate)) continue;
                    lanternPerches.Add(candidate);
                    break;
                }
            }
        }

        bool LanternOpeningClear(Vector3 perch)
        {
            const float minimum = ModeSimulation.LanternReach + .55f;
            foreach (var participant in simulation.CombatParticipants)
            {
                var actor = participant.frame;
                if (!participant.present || participant.deferredParticipation || !actor.alive || actor.dying ||
                    actor.role != "survivor") continue;
                if ((actor.position + Vector3.up * .9f - perch).sqrMagnitude < minimum * minimum) return false;
            }
            return true;
        }

        static bool LanternStandingRoom(Vector3 feet) => !Physics.CheckCapsule(
            feet + Vector3.up * .64f, feet + Vector3.up * 1.35f, .58f, LanternSolidMask, QueryTriggerInteraction.Ignore);

        sealed partial class MatchBotFacts
        {
            static readonly string[] lanternQueries = { "lantern", "lantern-carrier", "lantern-escape" };
            bool LanternQuery(string name, BotDirectorActor actor, List<BotDirectorTarget> results)
            {
                if (System.Array.IndexOf(lanternQueries, name) < 0) return false;
                if (!Sim.NinjaRound) return true;
                var l = Sim.Lantern;
                if (name == "lantern") { if (string.IsNullOrEmpty(l.carrier) && !Sim.LanternNeedsPerch) Add(results, "lantern", l.position - Vector3.up * .75f, null, 0, 1.2f); return true; }
                if (name == "lantern-carrier")
                {
                    if (string.IsNullOrEmpty(l.carrier) || l.carrier == actor.id) return true;
                    var p = Sim.Find(l.carrier); if (p == null || !p.frame.alive || p.frame.dying) return true;
                    Add(results, p.frame.id, p.frame.position, owner.FindActor(p.frame.id)?.gameObject, 0, 1.1f); return true;
                }
                if (l.carrier != actor.id) return true;
                owner.RefreshSupportGoals(); Known(actor); ranked.Clear();
                foreach (var point in owner.supportCandidates)
                {
                    var delta = point - actor.position; if (delta.y > 8 || delta.y < -8 || delta.sqrMagnitude > 28 * 28 || delta.sqrMagnitude < 9) continue;
                    if ((owner.session.SurvivorBots?.ThreatCost(point) ?? 0) >= 1) continue;
                    float safest = 40; foreach (var h in knownHostiles) safest = Mathf.Min(safest, Vector3.Distance(h.position, point));
                    Rank(new BotDirectorTarget { id = PointId(point), position = point, radius = .7f, utility = Mathf.Clamp((safest - delta.magnitude * .35f) * .25f, -9, 9) }, 4);
                }
                results.AddRange(ranked); return true;
            }
        }
    }
}
