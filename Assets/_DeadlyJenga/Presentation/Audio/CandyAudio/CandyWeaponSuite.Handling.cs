using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public static partial class CandyWeaponSuite
    {
        internal static string HandlingWeapon(EquipmentKind kind) => kind switch
        {
            EquipmentKind.Blaster => "alien-blaster",
            EquipmentKind.ChainGun => "chaingun",
            EquipmentKind.CompactSidearm => "compact-sidearm",
            EquipmentKind.DualRifle => "duplex",
            EquipmentKind.NeedleDrill => "needle-drill",
            EquipmentKind.RocketLauncher => "rpg",
            EquipmentKind.Chainsaw => "saw-shooter",
            EquipmentKind.SheriffHammer => "sheriff",
            EquipmentKind.DualUzi => "spikers",
            EquipmentKind.StockPistol => "stock-pistol",
            EquipmentKind.LaserAxe => "storm-axe",
            EquipmentKind.GrenadeLauncher => "sugar-corps",
            EquipmentKind.WristLaser => "wrist-laser",
            _ => null
        };

        public static CandyAudioCue DescribeHandling(string weapon, string cue) => Cue(weapon, cue);

        internal static bool PlayHandling(EquipmentActionFrame action)
        {
            string weapon = "weapon";
            string cue;
            switch (action.action)
            {
                case EquipmentAction.Reload:
                    weapon = HandlingWeapon(action.kind);
                    cue = "reload";
                    break;
                case EquipmentAction.ModeSwitch:
                    weapon = HandlingWeapon(action.kind);
                    cue = "mode";
                    break;
                case EquipmentAction.Draw:
                case EquipmentAction.Holster:
                    bool drawing = action.action == EquipmentAction.Draw;
                    if (action.kind == EquipmentKind.PoweredArmor)
                    {
                        weapon = "iron-suit";
                        cue = drawing ? "ignition" : "shutdown";
                    }
                    else cue = drawing ? "draw" : "holster";
                    break;
                case EquipmentAction.Swap:
                    cue = "swap";
                    break;
                case EquipmentAction.Drop:
                    if (DiedHolding(action.actor)) return false;
                    cue = "drop";
                    break;
                case EquipmentAction.Bash:
                    cue = action.endpoints?.Length == 1 ? "bash-hit" : "bash-whiff";
                    break;
                default:
                    return false;
            }
            var position = cue == "bash-hit" ? action.endpoints[0] : action.position;
            return weapon != null && TryHandlingSound(weapon, cue, position, action.actor?.GetHashCode() ?? 0);
        }

        public static bool TryHandlingSound(string weapon, string cue, Vector3 position, int owner, bool local = false)
        {
            var engine = CandyAudioEngine.Instance;
            if (!engine) return false;
            var sound = Cue(weapon, cue);
            if (sound == null) return false;
            engine.PlayCue(sound, position, 1, owner, 1, local);
            return true;
        }

        public static bool TryHandlingLoop(string weapon, string cue, Transform owner, float intensity, bool local = false)
        {
            var engine = CandyAudioEngine.Instance;
            if (!engine) return false;
            var sound = Cue(weapon, cue);
            if (sound == null) return false;
            engine.LoopCue(sound, owner, intensity, local);
            return true;
        }
    }
}
