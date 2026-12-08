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
            public Vector3 LookAt;
            public float NextWave, NextWalk, FaceGuestUntil;
            public int Stop;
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
                if (!member || !member.activeInHierarchy || index >= 10) continue;
                int slot = index++;
                if (!marinaCompanions.TryGetValue(member, out var companion))
                {
                    var bot = SocialBots.Attach(member);
                    if (bot == null) continue;
                    companion = new MarinaCompanion
                    {
                        Bot = bot, NextWalk = now + 2 + (slot / 3) * 2,
                        NextWave = now + 2 + slot * .7f, Stop = 1 - (slot / 3) % 2,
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
                bool walk = now >= companion.NextWalk;
                if (walk) companion.Stop = 1 - companion.Stop;
                var gathering = companion.Stop == 0 ? MarinaBandGatheringPoints : MarinaRecoveryPoints;
                var destination = transform.TransformPoint(gathering[slot]);
                if (now >= companion.FaceGuestUntil)
                    companion.LookAt = canSeePlayer ? player : transform.TransformPoint(
                        gathering[Mathf.Min(slot / 3 * 3 + 1, gathering.Length - 1)]);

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
                        companion.FaceGuestUntil = now + 2;
                        body.PlayEmote(SocialEmote.Friendly);
                    }
                    companion.NextWave = now + (greet ? 6 + slot % 4 : 1.5f);
                }

                if (walk)
                {
                    // Neighbors share a destination group but get individual spaces to stand.
                    body.SeekPoint(destination, 10);
                    companion.NextWalk = now + 12 + slot % 3;
                }
            }
        }
    }
}
