using DeadlyJenga.Core;

namespace DeadlyJenga.Modes
{
    // Q24: reload a weapon before its magazine is empty. The host checks the same rules
    // the automatic empty-magazine reload uses, then starts that same reload.
    public sealed partial class MatchModeRuntime : IReloadEquipmentRuntime
    {
        public bool RequestEquipmentReload() => SendEquipment(new EquipmentCommand { action = "reload" });

        internal static bool CanReloadManually(EquipmentState state)
        {
            if (state == null || !state.drawn || state.builtIn || state.reloadRemaining > 0) return false;
            if (state.kind == EquipmentKind.ChainGun || state.kind == EquipmentKind.Blaster) return false;
            var spec = EquipmentSpecifications.Get(state.kind);
            if (spec.magazine <= 0 || spec.melee && !state.shotgun) return false;
            int rounds = state.magazineInitialized ? state.rounds : spec.magazine;
            // The rocket launcher holds one lollipop, so it only reloads once fired.
            if (state.kind == EquipmentKind.RocketLauncher) return rounds <= 0;
            return rounds < spec.magazine;
        }

        bool ReloadEquipmentManually(string id, EquipmentState state, IModeActor actor)
        {
            if (!CanReloadManually(state) || simulation.CarriesFlag(id) ||
                !CanUseEquipmentDuringTraversal(actor, state.kind, state.leftHanded)) return false;
            StopArsenalTrigger(id);
            BeginMagazineReload(id, state);
            PublishEquipment();
            return true;
        }
    }
}
