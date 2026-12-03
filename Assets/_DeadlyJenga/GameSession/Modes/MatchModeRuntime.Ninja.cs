using System.Collections;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        readonly List<Vector3> lanternPerches = new List<Vector3>();
        readonly List<Vector3> raisedLanternPerches = new List<Vector3>();
        readonly List<(Vector3 point, float score, int index)> rankedLanternPerches =
            new List<(Vector3 point, float score, int index)>();
        readonly List<Vector3> lanternOpeningTorso = new List<Vector3>();
        bool lanternSearchActive;
        readonly RaycastHit[] lanternHits = new RaycastHit[8];
        System.Random lanternRandom = new System.Random(4271);
        bool lanternOpening = true;

        public readonly struct LanternPerchWork
        {
            public readonly bool opening;
            public readonly int bodies, ringRays, lowRays, raisedRays, validationRays, clearanceQueries;
            public readonly float elapsed, height;
            public readonly double milliseconds, maxSliceMilliseconds;
            public readonly int slices, maxSliceQueries;

            internal LanternPerchWork(bool opening, int bodies, int ringRays, int lowRays, int raisedRays, int validationRays,
                int clearanceQueries, float elapsed, float height, double milliseconds, double maxSliceMilliseconds,
                int slices, int maxSliceQueries)
            {
                this.opening = opening;
                this.bodies = bodies;
                this.ringRays = ringRays;
                this.lowRays = lowRays;
                this.raisedRays = raisedRays;
                this.validationRays = validationRays;
                this.clearanceQueries = clearanceQueries;
                this.elapsed = elapsed;
                this.height = height;
                this.milliseconds = milliseconds;
                this.maxSliceMilliseconds = maxSliceMilliseconds;
                this.slices = slices;
                this.maxSliceQueries = maxSliceQueries;
            }
        }

        public static event System.Action<LanternPerchWork> LanternPerchMeasured;

        struct LanternSearchCost
        {
            public int ring, low, raised, validation, clearance;
            public int Queries => ring + low + raised + validation + clearance;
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
            if (lanternSearchActive) return;
            if (simulation.LanternNeedsPerch)
            {
                if (lanternOpening && !WalkableLanternGround &&
                    (simulation.Phase != RoundPhase.Playing || simulation.Elapsed < .2f)) return;
                StartLanternSearch(world, simulation.Lantern.position, lanternOpening, true);
                return;
            }
            var l = simulation.Lantern; if (!string.IsNullOrEmpty(l.carrier)) return;
            var p = l.position; var bounds = world.PlayableBounds;
            p.x = Mathf.Clamp(p.x, bounds.min.x + .5f, bounds.max.x - .5f); p.z = Mathf.Clamp(p.z, bounds.min.z + .5f, bounds.max.z - .5f);
            int mask = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            if (Physics.Raycast(p + Vector3.up * .2f, Vector3.down, out var hit, 200, mask, QueryTriggerInteraction.Ignore) && hit.point.y > world.WaterHeight(hit.point) + .1f)
            { float floor = hit.point.y + .75f; p.y = p.y > floor ? Mathf.Max(floor, p.y - 2.2f) : floor; simulation.SettleLantern(p); }
            else StartLanternSearch(world, p, false, false);
        }

        bool WalkableLanternGround => Rules.island == IslandRule.Walkable &&
            AuthoredLayout() is not { sinkingGround:true };

        void StartLanternSearch(IWorldQuery world, Vector3 from, bool opening, bool requested)
        {
            lanternSearchActive = true;
            StartCoroutine(SearchLanternPerch(world, simulation, from, opening, requested));
        }

        // Keep the original candidate ordering while splitting queries across frames.
        IEnumerator SearchLanternPerch(IWorldQuery world, ModeSimulation match, Vector3 from,
            bool opening, bool requested)
        {
            const int sliceQueries = 16, sliceBodies = 72;
            var measure = LanternPerchMeasured;
            long sliceStarted = measure == null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            double totalMs = 0, maxSliceMs = 0;
            LanternSearchCost cost = default;
            int slices = 0, queriesAtStart = 0, maxSliceQueries = 0, scanned = 0;
            var synchronized = world as ISyncedWorld;
            int revision = synchronized?.Revision ?? 0;
            float roundTime = match.Elapsed;
            bool Current() => Authority && ReferenceEquals(match, simulation) &&
                (match.Phase == RoundPhase.Countdown || match.Phase == RoundPhase.Playing) &&
                match.NinjaRound && match.Elapsed >= roundTime && ReferenceEquals(Services.World, world) &&
                (synchronized?.Revision ?? 0) == revision && (!requested || match.LanternNeedsPerch) &&
                string.IsNullOrEmpty(match.Lantern.carrier);
            bool SpendSlice() => cost.Queries - queriesAtStart >= sliceQueries - 1 || scanned >= sliceBodies;
            void EndSlice()
            {
                if (measure != null)
                {
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - sliceStarted) *
                        1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    totalMs += ms;
                    maxSliceMs = System.Math.Max(maxSliceMs, ms);
                }
                maxSliceQueries = Mathf.Max(maxSliceQueries, cost.Queries - queriesAtStart);
                slices++;
                queriesAtStart = cost.Queries;
                scanned = 0;
            }
            void BeginSlice()
            {
                if (measure != null) sliceStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            }

            try
            {
                lanternPerches.Clear();
                raisedLanternPerches.Clear();
                rankedLanternPerches.Clear();
                bool walkableGround = WalkableLanternGround;
                if (opening && !walkableGround) SampleLanternOpeningTorso();
                var bounds = world.PlayableBounds;
                var center = world.Center;
                float water = world.WaterHeight(center);
                for (int i = 0; i < 24; i++)
                {
                    if (SpendSlice())
                    {
                        EndSlice();
                        yield return null;
                        if (!Current()) yield break;
                        BeginSlice();
                    }
                    float a = (float)lanternRandom.NextDouble() * Mathf.PI * 2;
                    float r = opening ? .3f : .25f + (float)lanternRandom.NextDouble() * .6f;
                    var probe = new Vector3(center.x + Mathf.Sin(a) * bounds.extents.x * r,
                        bounds.max.y + 5, center.z + Mathf.Cos(a) * bounds.extents.z * r);
                    cost.ring++;
                    if (!Physics.Raycast(probe, Vector3.down, out var hit, bounds.size.y + 40,
                        LanternSolidMask, QueryTriggerInteraction.Ignore)) continue;
                    var support = LootBody(hit.collider);
                    if (walkableGround ? support : !StableLootSupport(support)) continue;
                    if (hit.normal.y < .9f || hit.point.y < water + .2f || hit.point.y > bounds.min.y + 1.5f)
                        continue;
                    cost.clearance++;
                    if (!LanternStandingRoom(hit.point)) continue;
                    var candidate = hit.point + Vector3.up * .95f;
                    if (opening && !walkableGround && !LanternOpeningClear(candidate)) continue;
                    lanternPerches.Add(candidate);
                }

                var blocks = world.Blocks;
                bool sampleLow = !walkableGround && lanternPerches.Count == 0;
                for (int i = 0; i < blocks.Count && (sampleLow || !opening); i++)
                {
                    if (SpendSlice())
                    {
                        EndSlice();
                        yield return null;
                        if (!Current()) yield break;
                        BeginSlice();
                    }
                    scanned++;
                    var body = blocks[i];
                    if (!body || !body.gameObject.activeInHierarchy || !body.TryGetComponent<Collider>(out var shape))
                        continue;
                    var deck = shape.bounds;
                    if (sampleLow && deck.max.y >= water + .2f && deck.max.y <= bounds.min.y + 1.5f &&
                        deck.extents.x >= .8f && deck.extents.z >= .8f && StableLootSupport(body))
                    {
                        int sampleCount = opening ? 5 : 1;
                        for (int sample = 0; sample < sampleCount; sample++)
                        {
                            if (SpendSlice())
                            {
                                EndSlice();
                                yield return null;
                                if (!Current()) yield break;
                                BeginSlice();
                                if (!body || !shape) break;
                                deck = shape.bounds;
                            }
                            var above = new Vector3(deck.center.x, deck.max.y + 1.5f, deck.center.z);
                            if (sample > 0)
                            {
                                above.x += (sample <= 2 ? -1 : 1) * (deck.extents.x - .65f);
                                above.z += (sample % 2 == 0 ? -1 : 1) * (deck.extents.z - .65f);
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

                    if (opening || !body || deck.extents.x < 1.4f || deck.extents.z < 1.4f ||
                        deck.max.y > bounds.min.y + 13 || deck.max.y < water + 2 ||
                        body.linearVelocity.sqrMagnitude > .5f || Vector3.Dot(body.transform.up, Vector3.up) < .97f)
                        continue;
                    if (SpendSlice())
                    {
                        EndSlice();
                        yield return null;
                        if (!Current()) yield break;
                        BeginSlice();
                        if (!body || !shape) continue;
                        deck = shape.bounds;
                    }
                    cost.raised++;
                    var origin = new Vector3(deck.center.x, deck.max.y + 4, deck.center.z);
                    int n = Physics.RaycastNonAlloc(origin, Vector3.down, lanternHits, 6,
                        (1 << Layers.Block) | 1, QueryTriggerInteraction.Ignore);
                    float nearest = float.MaxValue;
                    Rigidbody first = null;
                    for (int ray = 0; ray < n; ray++)
                    {
                        if (lanternHits[ray].distance >= nearest) continue;
                        nearest = lanternHits[ray].distance;
                        first = lanternHits[ray].rigidbody;
                    }
                    if (first != body) continue;
                    var edge = new Vector3(
                        deck.center.x + Mathf.Sign(deck.center.x - center.x + .01f) * (deck.extents.x - .9f),
                        deck.max.y + .75f,
                        deck.center.z + Mathf.Sign(deck.center.z - center.z + .01f) * (deck.extents.z - .9f));
                    cost.clearance++;
                    if (RaisedLanternRoom(edge)) raisedLanternPerches.Add(edge);
                }

                int ground = lanternPerches.Count;
                lanternPerches.AddRange(raisedLanternPerches);
                bool high = !opening && raisedLanternPerches.Count > 0 && lanternRandom.NextDouble() < .4;
                for (int i = 0; i < lanternPerches.Count; i++)
                {
                    var perch = lanternPerches[i];
                    if (!opening && (i >= ground) != high) continue;
                    float score = opening
                        ? -Mathf.Abs(new Vector2(perch.x - center.x, perch.z - center.z).magnitude - 10)
                        : -Mathf.Abs(Vector3.Distance(perch, from) - 18) + (float)lanternRandom.NextDouble() * 10;
                    rankedLanternPerches.Add((perch, score, i));
                }
                if (rankedLanternPerches.Count == 0 && raisedLanternPerches.Count > 0)
                    rankedLanternPerches.Add((raisedLanternPerches[0], 0, ground));
                rankedLanternPerches.Sort((a,b) =>
                {
                    int score = b.score.CompareTo(a.score);
                    return score != 0 ? score : a.index.CompareTo(b.index);
                });

                if (opening && !walkableGround) SampleLanternOpeningTorso();
                Vector3 selected = default;
                bool found = false;
                foreach (var rank in rankedLanternPerches)
                {
                    if (SpendSlice())
                    {
                        EndSlice();
                        yield return null;
                        if (!Current()) yield break;
                        BeginSlice();
                    }
                    var perch = rank.point;
                    if (opening && !walkableGround && !LanternOpeningClear(perch)) continue;
                    bool raised = rank.index >= ground;
                    cost.validation++;
                    if (!Physics.Raycast(perch + Vector3.up * .2f, Vector3.down, out var landing, 1.5f,
                        LanternSolidMask, QueryTriggerInteraction.Ignore) ||
                        Mathf.Abs(perch.y - landing.point.y - .8f) > .25f || landing.normal.y < .65f ||
                        (raised || !walkableGround) && !StableLootSupport(LootBody(landing.collider))) continue;
                    cost.clearance++;
                    if (raised ? !RaisedLanternRoom(perch) : !LanternStandingRoom(landing.point)) continue;
                    selected = perch;
                    found = true;
                    break;
                }
                if (!Current()) yield break;
                if (!found) selected = world.SafeSpawnPoint() + Vector3.up * .75f;
                EndSlice();
                match.PerchLantern(selected);
                if (requested) lanternOpening = false;
                measure?.Invoke(new LanternPerchWork(opening, blocks.Count, cost.ring, cost.low, cost.raised,
                    cost.validation, cost.clearance, match.Elapsed, selected.y, totalMs, maxSliceMs, slices, maxSliceQueries));
            }
            finally { lanternSearchActive = false; }
        }

        void SampleLanternOpeningTorso()
        {
            lanternOpeningTorso.Clear();
            foreach (var participant in simulation.CombatParticipants)
            {
                var actor = participant.frame;
                if (participant.present && !participant.deferredParticipation && actor.alive && !actor.dying &&
                    actor.role == "survivor")
                    lanternOpeningTorso.Add(actor.position + Vector3.up * .9f);
            }
        }

        bool LanternOpeningClear(Vector3 perch)
        {
            const float minimum = ModeSimulation.LanternReach + .55f;
            foreach (var torso in lanternOpeningTorso)
                if ((torso - perch).sqrMagnitude < minimum * minimum) return false;
            return true;
        }

        static bool RaisedLanternRoom(Vector3 perch) => !Physics.CheckCapsule(
            perch + Vector3.up * .52f, perch + Vector3.up * 1.38f, .46f,
            LanternSolidMask, QueryTriggerInteraction.Ignore);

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
