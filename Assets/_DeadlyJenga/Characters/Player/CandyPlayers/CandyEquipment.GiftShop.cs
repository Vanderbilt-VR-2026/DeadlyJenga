using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyEquipment : ILobbyCandyFocus
    {
        int candyFocus = -1;
        public int FocusedCandy => candyFocus;
        float candyLeftGrab, candyRightGrab;

        bool UpdateCandyFocus(EquipmentState equipment)
        {
            candyFocus = -1;
            bool occupiedHand = equipment.drawn && equipment.kind != EquipmentKind.None;
            bool bothHandsOccupied = occupiedHand && (EquipmentSpecifications.Get(equipment.kind).twoHanded ||
                equipment.kind is EquipmentKind.DualUzi or EquipmentKind.LaserClaws or EquipmentKind.FudgeTwins or EquipmentKind.BearKnuckles);
            if (Services.Session is not ILobbyCandyRuntime { CanTakeCandy: true } shelf ||
                !avatar.viewCamera || motor.Climbing || motor.Vaulting || bothHandsOccupied || PickupFireHeld())
            {
                candyLeftGrab = candyRightGrab = 0;
                return false;
            }

            var eye = avatar.viewCamera.transform;
            bool vr = motor.IsVR;
            var left = PickupHand(true, vr, !occupiedHand || !this.left, ref candyLeftGrab, out _);
            var right = PickupHand(false, vr, !occupiedHand || this.left, ref candyRightGrab, out _);
            float now = Time.unscaledTime;
            float best = float.NegativeInfinity;
            bool usingLeft = false, grabbing = false;
            var slots = shelf.CandySlots;
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (!shelf.CandyAvailable(slot.Id)) continue;
                var to = slot.WorldPosition - eye.position;
                float depthSquared = to.sqrMagnitude;
                if (depthSquared > 2.15f * 2.15f ||
                    (slot.WorldPosition - transform.position).sqrMagnitude > 2.15f * 2.15f ||
                    !ClearPickupPath(eye.position, slot.WorldPosition)) continue;
                float align = depthSquared > .0001f ? Vector3.Dot(eye.forward, to / Mathf.Sqrt(depthSquared)) : 1;
                float leftDistance = left.HasValue ? (left.Value - slot.WorldPosition).sqrMagnitude : float.PositiveInfinity;
                float rightDistance = right.HasValue ? (right.Value - slot.WorldPosition).sqrMagnitude : float.PositiveInfinity;
                bool leftGrab = candyLeftGrab > now && leftDistance <= .43f * .43f;
                bool rightGrab = candyRightGrab > now && rightDistance <= .43f * .43f;
                if (!leftGrab && !rightGrab && align < (vr ? .86f : .94f)) continue;
                float score = leftGrab || rightGrab ? 2 - Mathf.Min(leftGrab ? leftDistance : 1, rightGrab ? rightDistance : 1) :
                    align - Mathf.Sqrt(depthSquared) * .025f;
                if (score <= best) continue;
                best = score;
                candyFocus = slot.Id;
                usingLeft = leftGrab && (!rightGrab || leftDistance <= rightDistance);
                grabbing = leftGrab || rightGrab;
            }
            if (candyFocus < 0) return false;
            int id = candyFocus;
            bool pressed = vr ? grabbing : Keyboard.current?.eKey.wasPressedThisFrame == true || DesktopGamepad.InteractPressed;
            if (!pressed || !shelf.RequestTakeCandy(id, vr ? usingLeft : occupiedHand ? !this.left : this.left)) return false;
            candyLeftGrab = candyRightGrab = 0;
            candyFocus = -1;
            ClearPickupFocus();
            return true;
        }
    }
}
