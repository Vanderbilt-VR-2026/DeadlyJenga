using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandLobby
    {
        sealed class MarinaCompanion
        {
            public ISocialBot Bot;
            public Vector3 LookAt, Destination, LastStep;
            public float NextWave, NextWalk, FaceGuestUntil, LastStepAt;
            public int Stop, Detour;
            public bool Walking;
        }

        readonly Dictionary<GameObject, MarinaCompanion> marinaCompanions = new();
        readonly List<GameObject> retiredCompanions = new();
        float nextMarinaSocial;

        void TickMarinaSocial()
        {
            float now = Time.time;
            if (!UsesMarinaSpawns || lobbyBots == null || !NetworkActors.Alive(Player) || now < nextMarinaSocial) return;
            nextMarinaSocial = now + .5f;

            retiredCompanions.Clear();
            foreach (var companion in marinaCompanions)
                if (!companion.Key || !companion.Key.activeInHierarchy) retiredCompanions.Add(companion.Key);
            foreach (var retired in retiredCompanions) marinaCompanions.Remove(retired);

            int index = 0;
            foreach (var member in lobbyBots.Members)
            {
                if (!member || !member.activeInHierarchy) continue;
                int slot = index++;
                if (!marinaCompanions.TryGetValue(member, out var companion))
                {
                    var bot = SocialBots.Attach(member);
                    if (bot == null) continue;
                    companion = new MarinaCompanion
                    {
                        Bot = bot, NextWalk = now + 1 + (slot % 10) * .16f,
                        NextWave = now + 2 + (slot % 10) * .7f, Stop = 1 - (slot / 3) % 2,
                    };
                    marinaCompanions.Add(member, companion);
                    if (!Voice || !Voice.isActiveAndEnabled)
                    {
                        bot.Tune(new SocialBotTuning
                        {
                            bravery = .3f, goofiness = .78f, sociability = .9f,
                            exploration = .3f, survivalPriority = .7f, pace = .72f,
                            decisionInterval = .45f, journeyDrive = .35f, hidePreference = .1f,
                            restSeconds = 4.5f,
                        });
                        bot.LookTarget = () => companion.LookAt;
                        bot.EmoteFrequency = 1.6f;
                    }
                }

                var body = companion.Bot;
                if (!body.Grounded || body.Respawning || lobbyBots.ThreatCost(member.transform.position) > .2f) continue;

                var feet = member.transform.position;
                var player = Player.transform.position;
                bool nearby = (player - feet).sqrMagnitude < 16f;
                bool canSeePlayer = nearby && !Physics.Linecast(feet + Vector3.up * 1.1f,
                    player + Vector3.up * 1.1f, SocialBots.SightMask, QueryTriggerInteraction.Ignore);
                var gathering = companion.Stop == 0 ? MarinaBandGatheringPoints : MarinaRecoveryPoints;
                if (now >= companion.FaceGuestUntil)
                    companion.LookAt = canSeePlayer ? player : transform.TransformPoint(
                        gathering[Mathf.Min(slot % gathering.Length / 3 * 3 + 1, gathering.Length - 1)]);

                if (now >= companion.NextWave)
                {
                    var guest = player;
                    bool greet = canSeePlayer;
                    if (!greet)
                    {
                        float closest = 9f;
                        foreach (var other in marinaCompanions)
                        {
                            if (other.Key == member || !other.Key || !other.Key.activeInHierarchy ||
                                !other.Value.Bot.Grounded || other.Value.Bot.Respawning) continue;
                            var position = other.Key.transform.position;
                            float distance = (position - feet).sqrMagnitude;
                            if (distance >= closest || Physics.Linecast(feet + Vector3.up * 1.1f,
                                position + Vector3.up * 1.1f, SocialBots.SightMask, QueryTriggerInteraction.Ignore)) continue;
                            closest = distance;
                            guest = position;
                            greet = true;
                        }
                    }
                    if (greet)
                    {
                        companion.LookAt = guest;
                        companion.FaceGuestUntil = now + 1.5f;
                        body.HesitateUntil = now + 1.2f;
                        body.PlayEmote(SocialEmote.Friendly);
                    }
                    companion.NextWave = now + (greet ? 6 + slot % 4 : 1.5f);
                }

                if (companion.Walking)
                {
                    float remaining = FlatDistanceSquared(feet, companion.Destination);
                    if (FlatDistanceSquared(feet, companion.LastStep) >= .30f * .30f)
                    {
                        companion.LastStep = feet;
                        companion.LastStepAt = now;
                    }
                    if (remaining < .55f * .55f)
                    {
                        companion.Walking = false;
                        companion.NextWalk = now + .9f + (slot % 3) * .25f;
                    }
                    else if (now - companion.LastStepAt >= 2.2f && now >= companion.FaceGuestUntil)
                    {
                        var forward = Vector3.ProjectOnPlane(companion.Destination - feet, Vector3.up).normalized;
                        float angle = (companion.Detour++ % 4) switch { 0 => 80, 1 => -80, 2 => 150, _ => -150 };
                        BeginMarinaWalk(companion, feet, feet + Quaternion.Euler(0, angle, 0) * forward * 1.6f, now);
                    }
                    else if (now >= companion.NextWalk)
                    {
                        // Refresh long walks before the ground-only driver expires the route.
                        body.SeekPoint(companion.Destination, 8);
                        companion.NextWalk = now + 7;
                    }
                }
                else if (now >= companion.NextWalk && now >= companion.FaceGuestUntil)
                {
                    companion.Stop = 1 - companion.Stop;
                    gathering = companion.Stop == 0 ? MarinaBandGatheringPoints : MarinaRecoveryPoints;
                    int position = (slot + slot / gathering.Length * 3) % gathering.Length;
                    BeginMarinaWalk(companion, feet, transform.TransformPoint(gathering[position]), now);
                }
            }
        }

        static float FlatDistanceSquared(Vector3 first, Vector3 second)
        {
            var delta = first - second;
            return delta.x * delta.x + delta.z * delta.z;
        }

        static void BeginMarinaWalk(MarinaCompanion companion, Vector3 feet, Vector3 destination, float now)
        {
            companion.Walking = true;
            companion.Destination = destination;
            companion.LastStep = feet;
            companion.LastStepAt = now;
            companion.NextWalk = now + 7;
            companion.Bot.SeekPoint(destination, 8);
        }
    }
}
