using DeadlyJenga.Core;
using DeadlyJenga.CandyAudio;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    // Opt-in skin on the existing stock pistol shot route.
    public sealed class CandyWaterPistolShots : MonoBehaviour
    {
        public void PresentShot(CandyBulletTrails trails, Vector3 origin, Vector3[] endpoints, int owner)
        {
            if (!isActiveAndEnabled || !trails || endpoints == null || endpoints.Length == 0) return;
            CandyWeaponSuite.PlayExtra("sheriff", "fire", origin, owner);
            trails.FireWaterPistol(origin, endpoints, owner);
        }

        internal static CandyWaterPistolShots Mounted(IMatchRuntime runtime, EquipmentActionFrame action)
        {
            if (action.kind != EquipmentKind.StockPistol || action.action != EquipmentAction.Shot ||
                string.IsNullOrEmpty(action.actor)) return null;
            var actor = runtime?.FindParticipantRoot(action.actor);
            var held = actor ? actor.Find("Visual - StockPistol") : null;
            var skin = held ? held.GetComponentInChildren<CandyWaterPistolShots>() : null;
            return skin && skin.isActiveAndEnabled ? skin : null;
        }
    }
}
