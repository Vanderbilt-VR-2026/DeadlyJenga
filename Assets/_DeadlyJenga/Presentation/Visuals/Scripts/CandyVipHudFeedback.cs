using System.Collections.Generic;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    // The host already publishes assignments and elimination sequence numbers.
    internal sealed class CandyVipHudFeedback
    {
        const float FlashDuration = 1.75f;
        readonly Dictionary<int, string> assignments = new();
        readonly Dictionary<string, int> actorTeams = new();
        readonly Dictionary<int, (int amount, float until)> flashes = new();
        IMatchRuntime match;
        MatchFrame lastFrame;
        string epoch;
        int lastElimination;

        internal bool HasFlash
        {
            get
            {
                foreach (var flash in flashes.Values)
                    if (flash.until > Time.unscaledTime) return true;
                return false;
            }
        }

        internal int FlashFor(int team) => flashes.TryGetValue(team, out var flash) &&
            flash.until > Time.unscaledTime ? flash.amount : 0;

        internal void Clear()
        {
            if (match == null && lastFrame == null) return;
            match = null;
            lastFrame = null;
            epoch = null;
            lastElimination = 0;
            assignments.Clear();
            actorTeams.Clear();
            flashes.Clear();
        }

        internal void Observe(IMatchRuntime source, MatchFrame frame, MatchPlayerFrame local)
        {
            if (frame.rules.mode != GameModeKind.Vip || local == null || local.team < 0)
            {
                Clear();
                return;
            }

            bool newMatch = !ReferenceEquals(match, source);
            if (newMatch) Clear();
            if (ReferenceEquals(lastFrame, frame)) return;
            match = source;
            lastFrame = frame;

            if (epoch != frame.eliminationEpoch)
            {
                epoch = frame.eliminationEpoch;
                flashes.Clear();
                lastElimination = 0;
            }

            foreach (var player in frame.players)
                if (!string.IsNullOrEmpty(player.id)) actorTeams[player.id] = player.team;

            if (frame.eliminations != null)
                foreach (var entry in frame.eliminations)
                {
                    if (entry.sequence <= lastElimination) continue;
                    lastElimination = entry.sequence;
                    if (newMatch || string.IsNullOrEmpty(entry.victim) ||
                        !actorTeams.TryGetValue(entry.victim, out int victimTeam) || victimTeam < 0)
                        continue;

                    bool wasVip = assignments.TryGetValue(victimTeam, out var assigned) && assigned == entry.victim;
                    if (!wasVip)
                        foreach (var player in frame.players)
                            if (player.id == entry.victim && player.isVip) { wasVip = true; break; }
                    if (!wasVip) continue;

                    int killerTeam = -1;
                    if (!string.IsNullOrEmpty(entry.killer) && actorTeams.TryGetValue(entry.killer, out int credited))
                        killerTeam = credited;
                    float until = Time.unscaledTime + FlashDuration;
                    flashes[victimTeam] = (-1, until);
                    if (killerTeam >= 0 && killerTeam != victimTeam) flashes[killerTeam] = (+1, until);
                    CandySoundSuite.Local(EliminationCue(local.team, victimTeam, killerTeam));
                }

            if (frame.phase is not (RoundPhase.Countdown or RoundPhase.Playing)) return;
            bool changed = false;
            foreach (var player in frame.players)
            {
                if (!player.isVip || !player.alive || player.dying || player.team < 0) continue;
                if (assignments.TryGetValue(player.team, out var prior) && prior == player.id) continue;
                assignments[player.team] = player.id;
                changed = true;
            }
            if (changed) CandySoundSuite.Local(CandySound.VipDesignationChanged);
        }

        internal static CandySound EliminationCue(int localTeam, int victimTeam, int killerTeam)
        {
            if (victimTeam == localTeam) return CandySound.VipOwnEliminated;
            return killerTeam == localTeam ? CandySound.VipTeamEliminatedRival : CandySound.VipRivalEliminated;
        }
    }
}
