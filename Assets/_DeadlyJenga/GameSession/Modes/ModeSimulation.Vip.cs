using DeadlyJenga.Core;

namespace DeadlyJenga.Modes
{
    public sealed partial class ModeSimulation
    {
        readonly Participant[] vipByTeam = new Participant[4];
        const float VipRotationSeconds = 60;
        bool RotatingVip => Rules.mode == GameModeKind.Vip && Rules.teamCount == 4;

        internal MatchPlayerFrame VipForTeam(int team)
            => team >= 0 && team < vipByTeam.Length ? vipByTeam[team]?.frame : null;

        static bool CanBeVip(Participant participant)
            => participant != null && participant.present && !participant.deferredParticipation &&
                participant.frame.alive && !participant.frame.dying && participant.frame.role == "survivor";

        void ClearVipDesignations()
        {
            foreach (var player in players.Values) player.frame.isVip = false;
            System.Array.Clear(vipByTeam, 0, vipByTeam.Length);
        }

        void BeginVipRound()
        {
            if (Rules.mode != GameModeKind.Vip) return;
            for (int team = 0; team < Rules.teamCount; team++)
            {
                var previous = vipByTeam[team];
                if (previous != null) previous.frame.isVip = false;
                vipByTeam[team] = null;
                SelectVip(team, previous?.frame.id);
            }
        }

        void TickVipRotation(float previousElapsed)
        {
            if (!RotatingVip || Rules.roundSeconds > 0 && Elapsed >= Rules.roundSeconds) return;
            if ((int)(Elapsed / VipRotationSeconds) > (int)(previousElapsed / VipRotationSeconds))
                BeginVipRound();
        }

        void SelectVip(int team, string successorTo = null)
        {
            if (team < 0 || team >= Rules.teamCount || vipByTeam[team] != null) return;

            Participant first = null, successor = null;
            foreach (var player in players.Values)
            {
                if (player.frame.team != team || !CanBeVip(player)) continue;
                string id = player.frame.id;
                if (first == null || string.CompareOrdinal(id, first.frame.id) < 0) first = player;
                if (successorTo != null && string.CompareOrdinal(id, successorTo) > 0 &&
                    (successor == null || string.CompareOrdinal(id, successor.frame.id) < 0)) successor = player;
            }

            var chosen = successor ?? first;
            if (chosen == null) return;
            vipByTeam[team] = chosen;
            chosen.frame.isVip = true;
        }

        void SelectVipForNewParticipant(Participant participant)
        {
            if (Rules.mode == GameModeKind.Vip && (Phase is RoundPhase.Countdown or RoundPhase.Playing))
                SelectVip(participant.frame.team);
        }

        void RelinquishVip(Participant participant, int team)
        {
            if (Rules.mode != GameModeKind.Vip || !participant.frame.isVip || team < 0 || team >= vipByTeam.Length)
                return;
            participant.frame.isVip = false;
            vipByTeam[team] = null;
            if (Phase is not (RoundPhase.Countdown or RoundPhase.Playing)) return;

            SelectVip(team, participant.frame.id);
            if (!RotatingVip && Phase == RoundPhase.Playing && vipByTeam[team] == null && CanBeVip(vipByTeam[1 - team]))
                Finish(teams[1 - team].name, 1 - team);
        }

        void RestoreVipDesignations()
        {
            if (Rules.mode != GameModeKind.Vip) return;
            foreach (var player in players.Values)
            {
                int team = player.frame.team;
                if (!player.frame.isVip) continue;
                if (team < 0 || team >= vipByTeam.Length || vipByTeam[team] != null)
                    player.frame.isVip = false;
                else
                    vipByTeam[team] = player;
            }
        }

        void ResolveVipElimination(Participant victim, Participant killer)
        {
            int team = victim.frame.team;
            if (team < 0 || team >= Rules.teamCount) return;
            if (RotatingVip)
            {
                teams[team].points--;
                if (killer != null && killer.frame.team >= 0 && killer.frame.team < Rules.teamCount &&
                    killer.frame.team != team)
                    teams[killer.frame.team].points++;
                victim.frame.isVip = false;
                vipByTeam[team] = null;
                return;
            }
            if (CanBeVip(vipByTeam[1 - team])) Finish(teams[1 - team].name, 1 - team);
            else Finish("Draw", -1);
        }

        float VipTeamScore(int team)
        {
            var vip = VipForTeam(team);
            return vip != null && vip.alive && !vip.dying ? vip.health * 100 : 0;
        }
    }
}
