using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime : IPvpLoadoutRuntime, IBotPvpEquipmentRuntime
    {
        readonly Dictionary<string, int> pvpIssuedLife = new();
        readonly Dictionary<string, EquipmentState> pvpOtherSlot = new();
        readonly List<EquipmentState> pvpStored = new();

        bool PublicPvpLoadout => (Rules.mode is GameModeKind.TeamTickets or GameModeKind.Vip) &&
            session && session.Experience == GameExperience.Game;

        static bool ReservedLoadoutWeapon(EquipmentKind kind) => kind is
            EquipmentKind.Blaster or EquipmentKind.BarbedBat or EquipmentKind.CompactSidearm or EquipmentKind.Dagger;

        internal static bool PvpSlotWeapon(EquipmentKind kind) =>
            kind >= EquipmentKind.Blaster && kind <= EquipmentKind.CompactSidearm && kind != EquipmentKind.FlyingHand;

        static bool PvpMelee(EquipmentKind kind) => EquipmentSpecifications.Get(kind).melee;

        bool PvpPickupReplacesOther(EquipmentState active, EquipmentKind pickup) =>
            PublicPvpLoadout && active != null && PvpSlotWeapon(active.kind) &&
            PvpSlotWeapon(pickup) && PvpMelee(active.kind) != PvpMelee(pickup);

        void StorePvpWeapon(string id, EquipmentState active)
        {
            active.drawn = active.triggerHeld = active.thrust = false;
            if (active.kind != EquipmentKind.Blaster) active.charge = 0;
            pvpOtherSlot[id] = active;
        }

        static EquipmentState PvpStarter(string id, bool melee, bool left, bool drawn) => new()
        {
            actor = id, kind = melee ? EquipmentKind.BarbedBat : EquipmentKind.Blaster,
            remaining = 20, leftHanded = left, drawn = drawn, builtIn = melee
        };

        public bool RequestPvpWeapon(bool secondary) => PublicPvpLoadout &&
            SendEquipment(new EquipmentCommand { action = "pvp-slot", secondary = secondary });

        public bool SelectBotPvpWeapon(GameObject bot, bool secondary) =>
            ValidEquipmentBot(bot, out string id) && SelectPvpWeapon(id, FindActor(id), secondary);

        void TickPvpLoadout()
        {
            if (!PublicPvpLoadout || simulation.Phase != RoundPhase.Playing) return;
            foreach (var participant in simulation.Participants)
            {
                var player = participant.frame;
                if (pvpIssuedLife.TryGetValue(player.id, out int life) && life == player.deaths) continue;
                if (!LoadoutRecipient(player.id) || !GiveEquipmentTo(player.id, EquipmentKind.Blaster, false, false, announce: false))
                    continue;
                if (player.bot) pvpOtherSlot[player.id] = PvpStarter(player.id, true, equipment[player.id].leftHanded, false);
                else pvpOtherSlot.Remove(player.id);
                pvpIssuedLife[player.id] = player.deaths;
            }
        }

        EquipmentState BotPickupComparison(string id, EquipmentState current, EquipmentKind pickup)
        {
            return PvpPickupReplacesOther(current, pickup) && pvpOtherSlot.TryGetValue(id, out var other)
                ? other : current;
        }

        void RefreshPvpBotSlots()
        {
            if (!PublicPvpLoadout) return;
            foreach (var bot in directorActors)
            {
                if (!botDirector.TryGet(bot.id, out var objective, out _) ||
                    objective.kind != BotObjectiveKind.Attack || !objective.subject ||
                    !equipment.TryGetValue(bot.id, out var active) || !pvpOtherSlot.TryGetValue(bot.id, out var other))
                    continue;

                var actor = FindActor(bot.id);
                var target = objective.subject.GetComponent<IModeActor>();
                if (actor == null || target?.Alive != true || RelationshipFor(bot.body, target.gameObject) != BotRelationship.Hostile) continue;
                bool meleeDrawn = PvpMelee(active.kind);
                var gun = meleeDrawn ? other : active;
                var melee = meleeDrawn ? active : other;
                if (PvpMelee(gun.kind) || !PvpMelee(melee.kind)) continue;
                var delta = target.transform.position + Vector3.up * EquipmentSpecifications.PlasmaDamageHeight -
                    actor.ViewPose.position;
                float distance = delta.magnitude;
                float splash = gun.kind == EquipmentKind.Blaster ? 3.5f : EquipmentSpecifications.Get(gun.kind).blastRadius;
                float meleeReach = Mathf.Max(1.2f, EquipmentSpecifications.Get(melee.kind).range);
                // Small hysteresis avoids switching back and forth while the target edges in and out of reach.
                bool useMelee = distance <= meleeReach * (meleeDrawn ? 1.03f : .88f) &&
                    (splash > 0 || gun.reloadRemaining > .3f) &&
                    !Physics.Raycast(actor.ViewPose.position, delta.normalized, distance,
                        (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore);
                if (meleeDrawn != useMelee && (useMelee || distance >= Mathf.Max(2.3f, splash + 1.3f)))
                    SelectPvpWeapon(bot.id, actor, useMelee);
            }
        }

        bool SelectPvpWeapon(string id, IModeActor actor, bool secondary)
        {
            if (!PublicPvpLoadout || !LoadoutRecipient(id) || simulation.CarriesFlag(id) ||
                !equipment.TryGetValue(id, out var active) || active.roleIssued || !PvpSlotWeapon(active.kind))
                return false;
            bool changeSlot = PvpMelee(active.kind) != secondary;
            var next = active;
            if (changeSlot && !pvpOtherSlot.TryGetValue(id, out next))
            {
                if (secondary && !actor.IsBot) return false;
                next = PvpStarter(id, secondary, active.leftHanded, false);
            }
            if (!CanUseEquipmentDuringTraversal(actor, next.kind, active.leftHanded)) return false;
            if (!changeSlot && next.drawn) return true;

            StopArsenalTrigger(id);
            if (changeSlot)
            {
                StorePvpWeapon(id, active);
                equipment[id] = next;
            }
            next.leftHanded = active.leftHanded;
            next.drawn = true;
            holsteredDaggers.Remove(id);
            weaponCooldown[id] = Mathf.Max(Time.time + .20f,
                weaponCooldown.TryGetValue(id, out float ready) ? ready : 0);
            AnnounceEquipment(id, next, EquipmentAction.Draw, actor.ViewPose.position);
            PublishEquipment();
            return true;
        }
    }
}
