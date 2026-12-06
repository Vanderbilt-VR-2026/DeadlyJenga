using DeadlyJenga.Core;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace DeadlyJenga.CandyPlayers
{
    // VR: off-hand A/X with two controllers, or grip plus B/Y with one controller.
    // Desktop: R, or U on weapons where R switches mode. Gamepad: D-pad down.
    // The host decides; an empty magazine still reloads by itself.
    public sealed partial class CandyEquipment
    {
        internal static bool ReloadUseful(EquipmentState state)
        {
            if (state == null || !state.drawn || state.builtIn || state.reloadRemaining > 0) return false;
            if (state.kind == EquipmentKind.ChainGun || state.kind == EquipmentKind.Blaster) return false;
            var spec = EquipmentSpecifications.Get(state.kind);
            if (spec.magazine <= 0 || spec.melee && !state.shotgun) return false;
            int rounds = state.magazineInitialized ? state.rounds : spec.magazine;
            return state.kind == EquipmentKind.RocketLauncher ? rounds <= 0 : rounds < spec.magazine;
        }

        internal static bool ReloadPressed(bool vr, bool weaponLeft, EquipmentState state)
        {
            if (vr)
                return HybridXRInput.SingleController ? HybridXRInput.SingleReloadPressed :
                    HybridXRInput.DualControllers &&
                    HybridXRInput.Controller(!weaponLeft)?.TryGetChildControl<ButtonControl>("primaryButton")?.wasPressedThisFrame == true;
            var keyboard = Keyboard.current;
            bool modeKey = EquipmentSpecifications.Get(state.kind).modeSwitch;
            return keyboard?.uKey.wasPressedThisFrame == true || !modeKey && keyboard?.rKey.wasPressedThisFrame == true ||
                DesktopGamepad.ReloadPressed;
        }

        // True when a reload was asked for this frame, so the same press does not also bash.
        bool TryManualReload(EquipmentState state)
        {
            if (practice != null || !ReloadUseful(state) || !ReloadPressed(motor.IsVR, left, state)) return false;
            if ((Runtime as IReloadEquipmentRuntime)?.RequestEquipmentReload() != true) return false;
            ReleaseHeldArsenal();
            armed = false;
            return true;
        }
    }
}
