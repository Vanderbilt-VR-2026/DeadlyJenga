using System.Collections.Generic;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.CastleSocial
{
    // Ambient gestures use the existing bot motor and emotes without a voice session.
    public sealed class MarinaSocialGestures : MonoBehaviour
    {
        const float GreetingRange = 3.5f;
        const float ApproachRange = 7f;
        const int SampleLimit = 12;
        readonly List<GameObject> members = new(SampleLimit);
        IslandLobby lobby;
        float nextSample;
        int cursor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen()
        {
            GameEvents.LobbyStarted -= Attach;
            GameEvents.LobbyStarted += Attach;
        }

        static void Attach(GameObject root)
        {
            if (SocialWorld.AiVoicesEnabled || !root.TryGetComponent<IslandLobby>(out var owner) ||
                !owner.UsesMarinaSpawns || root.GetComponent<MarinaSocialGestures>()) return;
            root.AddComponent<MarinaSocialGestures>().lobby = owner;
        }

        void Update()
        {
            if (Time.unscaledTime < nextSample) return;
            nextSample = Time.unscaledTime + .5f;
            if (!lobby || !ReferenceEquals(Services.Session, lobby) || lobby.MatchResident ||
                !lobby.Room || lobby.Room.Departing || lobby.Room.Busy ||
                lobby.Room.Connected && !lobby.Room.IsHost) return;

            var population = lobby.SurvivorBots;
            if (population?.Running != true) return;
            members.Clear();
            foreach (var member in population.Members)
            {
                if (members.Count == SampleLimit) break;
                members.Add(member);
            }
            if (members.Count == 0) return;
            cursor %= members.Count;
            var candidate = members[cursor++];
            if (!candidate || !candidate.activeInHierarchy || candidate.GetComponent<IModeActor>()?.Alive != true) return;

            var feet = candidate.transform.position;
            if (population.ThreatCost(feet) >= .2f) return;
            var physics = lobby.gameObject.scene.GetPhysicsScene();
            var closest = NearbyHuman(feet, physics);
            if (!closest)
            {
                float botRange = GreetingRange * GreetingRange;
                foreach (var member in members)
                {
                    if (!member || member == candidate || !member.activeInHierarchy ||
                        member.GetComponent<IModeActor>()?.Alive != true) continue;
                    Consider(member.transform, feet, physics, ref closest, ref botRange);
                }
            }
            if (!closest) return;
            var driver = SocialBots.Attach(candidate);
            if (driver == null || driver.Respawning || !driver.Grounded) return;

            var offset = Vector3.ProjectOnPlane(closest.position - feet, Vector3.up);
            if (offset.sqrMagnitude <= GreetingRange * GreetingRange)
            {
                driver.PlayEmote(SocialEmote.Friendly);
                nextSample = Time.unscaledTime + 7f;
                return;
            }
            var approach = closest.position - offset.normalized * 2.8f;
            if (!physics.Raycast(approach + Vector3.up * .55f, Vector3.down, out var floor, 1.1f,
                    1 << Layers.Surface, QueryTriggerInteraction.Ignore) || floor.normal.y < .85f ||
                floor.point.y <= lobby.WaterHeight(floor.point) || population.ThreatCost(floor.point) >= .2f) return;
            driver.SeekPoint(floor.point + Vector3.up * .05f, 7f);
            nextSample = Time.unscaledTime + 3f;
        }

        Transform NearbyHuman(Vector3 feet, PhysicsScene physics)
        {
            Transform closest = null;
            float range = ApproachRange * ApproachRange;
            Consider(lobby.Player?.transform, feet, physics, ref closest, ref range);
            if (!lobby.Room.Connected) return closest;
            foreach (var participant in lobby.Participants)
                Consider(lobby.ParticipantRoot(participant.id), feet, physics, ref closest, ref range);
            return closest;
        }

        static void Consider(Transform target, Vector3 feet, PhysicsScene physics, ref Transform closest, ref float range)
        {
            if (!target || !target.gameObject.activeInHierarchy) return;
            var delta = target.position - feet;
            float square = delta.sqrMagnitude;
            if (square <= .3f || square >= range || Mathf.Abs(delta.y) > 1.1f) return;
            if (physics.Raycast(feet + Vector3.up * 1.1f, delta.normalized, Mathf.Sqrt(square),
                    SocialBots.SightMask, QueryTriggerInteraction.Ignore)) return;
            closest = target;
            range = square;
        }
    }
}
