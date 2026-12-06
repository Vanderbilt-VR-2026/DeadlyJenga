using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime : IPvpLoadoutRuntime
    {
        readonly Dictionary<string, int> pvpIssuedLife = new();
        readonly HashSet<string> pvpSecondary = new();
        readonly List<EquipmentState> pvpStored = new();

        bool PublicPvpLoadout => (Rules.mode is GameModeKind.TeamTickets or GameModeKind.Vip) &&
            session && session.Experience == GameExperience.Game;

        bool PvpKitOnly(EquipmentKind kind) => PublicPvpLoadout &&
            kind is EquipmentKind.CompactSidearm or EquipmentKind.Dagger;

        public bool RequestPvpWeapon(bool secondary) => PublicPvpLoadout &&
            SendEquipment(new EquipmentCommand { action = "pvp-slot", secondary = secondary });

        void TickPvpLoadout()
        {
            if (!PublicPvpLoadout || simulation.Phase != RoundPhase.Playing) return;
            foreach (var participant in simulation.Participants)
            {
                var player = participant.frame;
                if (pvpIssuedLife.TryGetValue(player.id, out int life) && life == player.deaths) continue;
                if (LoadoutRecipient(player.id) && GiveEquipmentTo(player.id, EquipmentKind.CompactSidearm, false, false))
                    pvpIssuedLife[player.id] = player.deaths;
            }
        }

        bool SelectPvpWeapon(string id, IModeActor actor, bool secondary)
        {
            if (!PublicPvpLoadout || !LoadoutRecipient(id) || simulation.CarriesFlag(id) ||
                !equipment.TryGetValue(id, out var primary) || primary.roleIssued ||
                !CanUseEquipmentDuringTraversal(actor, secondary ? EquipmentKind.Dagger : primary.kind, primary.leftHanded))
                return false;
            bool wasSecondary = pvpSecondary.Contains(id);
            if (wasSecondary == secondary && (secondary ? !holsteredDaggers.Contains(id) : primary.drawn))
                return true;

            StopArsenalTrigger(id);
            primary.triggerHeld = false;
            primary.charge = 0;
            primary.thrust = false;
            primary.drawn = !secondary;
            if (secondary) pvpSecondary.Add(id);
            else pvpSecondary.Remove(id);
            holsteredDaggers.Remove(id);
            weaponCooldown[id] = Mathf.Max(Time.time + .20f,
                weaponCooldown.TryGetValue(id, out float ready) ? ready : 0);
            AnnounceEquipment(id, EquipmentFor(id), EquipmentAction.Draw, actor.ViewPose.position);
            PublishEquipment();
            return true;
        }
    }
}
