using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class SpawnSpreadChecks
    {
        sealed class RagnarokActor
        {
            public bool grounded, activeClimb, scopedClimb, supportedAscent;
            public float climbStart;
            public Vector3 climbTarget;
            public float targetRadius;
        }

        static IEnumerator RagnarokPlaySurvival()
        {
            const string map = "mode-twin-caldera";
            float deadline = Time.realtimeSinceStartup + 50;
            HomeSession home = null;
            bool ready = false;
            while (!ready && Time.realtimeSinceStartup < deadline)
            {
                home = Object.FindFirstObjectByType<HomeSession>();
                ready = home && !home.Busy && IslandRoomConnection.Instance && IslandRoomConnection.Instance.Catalog;
                if (!ready) yield return null;
            }
            if (!Check(ready, "Real Home has initialized the room catalog for the public Play lobby")) yield break;
            home.RandomLobby();
            IPlayMenuControls play = null;
            deadline = Time.realtimeSinceStartup + 100;
            while (Time.realtimeSinceStartup < deadline)
            {
                play = IslandLobby.Current as IPlayMenuControls;
                if (play != null && play.PlayMenuActive && play.CanChoosePlay) break;
                yield return null;
            }
            if (!Check(play != null && play.PlayMenuActive && play.CanChoosePlay &&
                play.PlayMaps("survival").Any(choice => choice.id == map),
                "Ragnarok is available through the actual public Disaster Survival roster")) yield break;

            var chosen = new Dictionary<string, (Vector3 feet, bool supported, string surface)>();
            void RecordFirst(string id, Vector3 feet)
            {
                if (MatchChoices.MapId != map || chosen.ContainsKey(id)) return;
                bool supported = RagnarokDryFooting(feet, out string surface);
                chosen.Add(id, (feet, supported, surface));
            }

            MatchModeRuntime.SpawnChosen += RecordFirst;
            try
            {
                play.StartPlay("survival", map);
                CastlePlaySession session = null;
                deadline = Time.realtimeSinceStartup + 150;
                while (Time.realtimeSinceStartup < deadline)
                {
                    session = Services.Session as CastlePlaySession;
                    if (session && session.Modes && session.Modes.Frame?.phase == RoundPhase.Playing) break;
                    yield return null;
                }
                if (!Check(session && session.Modes && session.HasWorldAuthority && MatchChoices.MapId == map &&
                    session.Modes.Frame?.phase == RoundPhase.Playing &&
                    session.Modes.Rules.mode == GameModeKind.Survival && session.Modes.Rules.automaticDisasters,
                    "The exact public profile starts normal authority Ragnarok Survival with automatic hazards enabled"))
                    yield break;
                session.SetMenu(false);
                var modes = session.Modes;
                var participants = Present(modes);
                if (!Check(participants.Any(p => !p.bot) && participants.Count(p => p.bot) >= 2,
                    $"The public match starts with a local survivor and a real roster ({participants.Count} players)"))
                    yield break;
                foreach (var participant in participants)
                {
                    bool recorded = chosen.TryGetValue(participant.id, out var spot);
                    Check(recorded && spot.supported,
                        $"{participant.name}: first chosen spawn is dry structure footing ({spot.feet:F2}, {spot.surface ?? "no event"})");
                }

                float closest = float.PositiveInfinity;
                var initialPositions = participants.Where(p => chosen.ContainsKey(p.id)).Select(p => chosen[p.id].feet).ToArray();
                for (int a = 0; a < initialPositions.Length; a++)
                for (int b = a + 1; b < initialPositions.Length; b++)
                    closest = Mathf.Min(closest, Vector3.Distance(initialPositions[a], initialPositions[b]));
                Check(initialPositions.Length == participants.Count && closest >= MinimumSpread,
                    $"Opening roles are spread at least {MinimumSpread:F1} m apart; measured {closest:F2} m");

                var samples = participants.ToDictionary(p => p.id, _ => new RagnarokActor());
                float before = Time.time;
                deadline = Time.realtimeSinceStartup + 90;
                while (Time.time - before < 25 && Time.realtimeSinceStartup < deadline && modes.Frame.phase == RoundPhase.Playing)
                {
                    foreach (var participant in participants)
                    {
                        var actor = modes.FindActor(participant.id);
                        if (actor is not { Alive: true }) continue;
                        var observed = samples[participant.id];
                        Vector3 feet = actor.transform.position;
                        bool supported = actor.Grounded && RagnarokDryFooting(feet, out _);
                        observed.grounded |= supported;
                        if (!participant.bot) continue;
                        ObserveNaturalClimb(modes, actor, observed, supported);
                    }
                    if (samples.Values.All(sample => sample.grounded) && samples.Values.Any(sample => sample.supportedAscent))
                        break;
                    yield return null;
                }
                foreach (var participant in participants)
                {
                    var sample = samples[participant.id];
                    Check(sample.grounded, $"{participant.name}: saw an actual grounded dry arrival");
                    if (participant.bot)
                        Note($"{participant.name}: natural supported ascent={sample.supportedAscent}; high-ground climb observed={sample.scopedClimb}");
                }
                Check(samples.Values.Any(sample => sample.supportedAscent),
                    "At least one unassisted bot climbs to its assigned higher objective and lands on dry support");
                yield return RagnarokLavaOutcome(modes, session);
                modes.ReturnToLobby();
                deadline = Time.realtimeSinceStartup + 55;
                while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Check(IslandLobby.Current && Services.Session is IslandLobby, "The live Survival session returns to Marina");
            }
            finally { MatchModeRuntime.SpawnChosen -= RecordFirst; }
        }

        static bool RagnarokDryFooting(Vector3 feet, out string name)
        {
            name = "no suitable collider";
            var world = Services.World;
            if (world == null || !Physics.Raycast(feet + Vector3.up * .3f, Vector3.down, out var hit, 1.3f,
                (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore)) return false;
            name = hit.collider.name;
            var body = hit.rigidbody;
            if (Climbables.TryGet(hit.collider, out var climb) && climb.Body) body = climb.Body;
            return hit.normal.y >= .55f && hit.point.y > world.WaterHeight(hit.point) + .25f &&
                (hit.collider.gameObject.layer == Layers.Block || body && body.gameObject.layer == Layers.Block);
        }

        static void ObserveNaturalClimb(MatchModeRuntime modes, IModeActor actor, RagnarokActor observed, bool supported)
        {
            if (observed.supportedAscent || !(actor.gameObject.GetComponent<IMovementState>() is { } movement)) return;
            Vector3 feet = actor.transform.position;
            if (movement.Climbing && !observed.activeClimb)
            {
                observed.activeClimb = true;
                observed.climbStart = feet.y;
                if (modes.ObjectiveDirector != null && modes.ObjectiveDirector.TryGet(actor.ActorId, out var goal, out _) &&
                    goal.id.StartsWith("high-ground/", StringComparison.Ordinal))
                {
                    observed.scopedClimb = true;
                    observed.climbTarget = goal.position;
                    observed.targetRadius = goal.radius;
                }
                else observed.targetRadius = 0;
            }
            if (movement.Climbing || !observed.activeClimb || !supported) return;
            observed.activeClimb = false;
            if (observed.targetRadius <= 0 || feet.y - observed.climbStart < 1 ||
                Vector3.Distance(feet, observed.climbTarget) > observed.targetRadius) return;
            observed.supportedAscent = true;
            Note($"Natural high-ground climb: {actor.DisplayName} gained {feet.y - observed.climbStart:F2} m and landed at {feet:F2}");
        }

        static IEnumerator RagnarokLavaOutcome(MatchModeRuntime modes, CastlePlaySession session)
        {
            GameObject subject = null;
            string id = null;
            yield return WaitForSubject(modes, session, (who, actorId) => { subject = who; id = actorId; }, localOnly: true);
            if (!Check(subject && modes.Frame.phase == RoundPhase.Playing, "Live local player is available for the bounded lava case"))
                yield break;
            var world = Services.World;
            var point = world.Center;
            point.y = world.WaterHeight(point) - 1.3f;
            bool eliminated = false;
            yield return PlaceAndWatch(modes, subject, id, point, 8, (result, seconds, _) => eliminated = result);
            if (!Check(eliminated, $"The actual map's lava surface eliminates the local player at {point:F2}"))
                yield break;
            float until = Time.realtimeSinceStartup + 14;
            bool spectating = false;
            while (!spectating && Time.realtimeSinceStartup < until)
            {
                spectating = modes.Frame.players.Any(player => player is { alive: false, role: "spectator" } && player.id == id);
                if (!spectating) yield return null;
            }
            Check(spectating, "Ragnarok Survival uses its real spectator outcome after lava elimination");
        }
    }
}
