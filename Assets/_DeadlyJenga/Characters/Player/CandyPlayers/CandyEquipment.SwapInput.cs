using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeadlyJenga.CandyPlayers
{
    // Decides when the pickup button takes an item. With an empty slot a tap is enough.
    // With the slot full the press must be held for HoldSeconds, so a quick tap never swaps.
    // Pure logic (no input reads) so editor checks can drive it frame by frame.
    public sealed class PickupHoldGate
    {
        public const float HoldSeconds = .45f;
        int pickup;
        float started = -1;

        public float Progress { get; private set; }

        // A built-in dagger is not a carried item, so it never needs a hold. Neither is a running speed/jump
        // power (Q94): it rides beside the slot and a pickup never replaces it.
        public static bool NeedsHold(EquipmentState current) =>
            current != null && current.kind != EquipmentKind.None && !current.builtIn &&
            current.kind is not (EquipmentKind.Speed or EquipmentKind.Jump);

        public void Reset()
        {
            pickup = 0;
            started = -1;
            Progress = 0;
        }

        // pressed: the button went down this frame. held: the button is down now.
        // Returns true on the frame the focused pickup should be taken.
        public bool Step(int focused, bool needsHold, bool pressed, bool held, float now)
        {
            if (focused == 0) { Reset(); return false; }
            if (!needsHold) { Reset(); return pressed; }
            bool fresh = started < 0;
            // A hold has to begin with a press near the item, not a button held from before.
            if (fresh && !pressed || !fresh && !held) { Reset(); return false; }
            if (fresh || focused != pickup) { pickup = focused; started = now; }
            Progress = Mathf.Clamp01((now - started) / HoldSeconds);
            if (Progress < 1) return false;
            Reset();
            return true;
        }
    }

    public sealed partial class CandyEquipment : IEquipmentSwapHold
    {
        const float PickupRange = 1.65f;
        const float GripReach = .55f;
        const float AimFocus = .92f;
        const float XrAimFocus = .65f;
        const float XrBodyReach = .95f;
        // Q94: powers are collected by walking into them (feet within this distance).
        const float PowerTouch = .85f;
        const float GrabBuffer = .18f;
        const int PickupOccluders = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
        int pendingPickup;
        float nextPickupRequest, nextPowerRequest;
        float leftGrabUntil, rightGrabUntil;
        bool leftGripHeld, rightGripHeld;
        bool pickupNeedsHold;
        readonly PickupHoldGate holdGate = new PickupHoldGate();

        public int PendingPickup => pendingPickup;
        public bool PickupNeedsHold => pendingPickup != 0 && pickupNeedsHold;
        public float PickupHoldProgress => pendingPickup != 0 ? holdGate.Progress : 0;

        void ClearPickupFocus()
        {
            pendingPickup = 0;
            leftGrabUntil = rightGrabUntil = 0;
            leftGripHeld = rightGripHeld = false;
            holdGate.Reset();
        }

        public void ConfirmSwap(bool accept)
        {
            if (!accept) { ClearPickupFocus(); return; }
            if (Local && motor.Alive && motor.HasInputFocus && !motor.InputSuspended &&
                !motor.Climbing && !motor.Vaulting && Services.Session?.MenuOpen != true && !PickupFireHeld())
                TakeFocusedPickup();
        }

        bool TakeFocusedPickup()
        {
            if (pendingPickup == 0 || Time.unscaledTime < nextPickupRequest) return false;
            nextPickupRequest = Time.unscaledTime + .28f;
            // An explicit pickup also authorizes replacing the item in the single slot.
            if (Runtime?.RequestPickup(pendingPickup, true) != true) return false;
            ClearPickupFocus();
            return true;
        }

        bool UpdatePickupFocus(EquipmentState current)
        {
            int previousFocus = pendingPickup;
            pendingPickup = 0;
            var frame = practice?.frame ?? MatchRuntime.Current?.Frame;
            if (frame?.pickups == null || frame.phase != RoundPhase.Playing || !avatar.viewCamera)
            {
                ClearPickupFocus();
                return false;
            }

            var eye = avatar.viewCamera.transform;
            bool vr = motor.IsVR;
            bool fireHeld = PickupFireHeld();
            bool weaponInHand = !(practice != null && HybridXRInput.SingleController) && current.drawn && !current.builtIn && current.kind != EquipmentKind.Dagger;
            bool keepHolding = previousFocus != 0 && pickupNeedsHold;
            // Either hand can squeeze loot. A tracked weapon hand only swaps with a held controller
            // grip (no holster first); a bare weapon hand keeps its pinch for the weapon.
            var leftPoint = PickupHand(true, vr, !fireHeld && (!weaponInHand || !left || HybridXRInput.ControllerTracked(true)),
                ref leftGrabUntil, out leftGripHeld);
            var rightPoint = PickupHand(false, vr, !fireHeld && (!weaponInHand || left || HybridXRInput.ControllerTracked(false)),
                ref rightGrabUntil, out rightGripHeld);
            float now = Time.unscaledTime;
            // A hold keeps its hand in charge after the short press buffer ends.
            bool leftGrab = leftGrabUntil > now || keepHolding && leftGripHeld;
            bool rightGrab = rightGrabUntil > now || keepHolding && rightGripHeld;
            bool focusLeftReach = false, focusRightReach = false;
            EquipmentPickup focused = null, touchingPower = null;
            float best = float.NegativeInfinity;
            float powerDistance = PowerTouch * PowerTouch;
            float aimFocus = vr ? XrAimFocus : AimFocus;
            int bestPriority = -1;
            foreach (var pickup in frame.pickups)
            {
                if (pickup == null || pickup.availableIn > 0) continue;
                float feetDistance = (transform.position - pickup.position).sqrMagnitude;
                if (feetDistance > PickupRange * PickupRange) continue;
                var delta = pickup.position - eye.position;
                float depth = delta.magnitude;
                float alignment = depth > .01f ? Vector3.Dot(eye.forward, delta / depth) : 1;
                // Q94: speed/jump are never a weapon. They are walked into (armed or not) and never prompt.
                if (pickup.kind == EquipmentKind.Speed || pickup.kind == EquipmentKind.Jump)
                {
                    if (feetDistance < powerDistance && ClearPickupPath(eye.position, pickup.position))
                    {
                        touchingPower = pickup;
                        powerDistance = feetDistance;
                    }
                    continue;
                }
                float leftDistance = leftPoint.HasValue ? (leftPoint.Value - pickup.position).sqrMagnitude : float.PositiveInfinity;
                float rightDistance = rightPoint.HasValue ? (rightPoint.Value - pickup.position).sqrMagnitude : float.PositiveInfinity;
                if (leftDistance <= GripReach * GripReach && !ClearPickupPath(leftPoint.Value, pickup.position))
                    leftDistance = float.PositiveInfinity;
                if (rightDistance <= GripReach * GripReach && !ClearPickupPath(rightPoint.Value, pickup.position))
                    rightDistance = float.PositiveInfinity;
                float handDistance = Mathf.Min(leftDistance, rightDistance);
                float grabDistance = Mathf.Min(leftGrab ? leftDistance : float.PositiveInfinity,
                    rightGrab ? rightDistance : float.PositiveInfinity);
                bool reachable = handDistance <= GripReach * GripReach;
                bool grabbing = grabDistance <= GripReach * GripReach;
                bool closeXr = vr && feetDistance <= XrBodyReach * XrBodyReach;
                bool closeDesktop = !vr && feetDistance < .9f * .9f;
                if (!reachable && !closeXr && !closeDesktop && alignment < aimFocus) continue;
                bool visible = (!reachable || closeXr) && ClearPickupPath(eye.position, pickup.position);
                if (!reachable && !visible) continue;
                bool nearbyGrip = closeXr && visible;

                // A squeeze chooses the closest item to that hand, even when looking elsewhere.
                int priority = grabbing ? 2 : reachable ? 1 : 0;
                float score = grabbing ? -grabDistance : reachable ? -handDistance :
                    alignment - depth * .02f + (pickup.id == previousFocus ? .011f : 0);
                if (priority < bestPriority || priority == bestPriority && score <= best) continue;
                focused = pickup;
                best = score;
                bestPriority = priority;
                focusLeftReach = nearbyGrip || leftDistance <= GripReach * GripReach;
                focusRightReach = nearbyGrip || rightDistance <= GripReach * GripReach;
            }

            bool needsHold = focused != null && NeedsHoldForPickup(frame, current, focused.kind);
            pickupNeedsHold = needsHold;
            if (touchingPower != null && now >= nextPowerRequest)
            {
                nextPowerRequest = now + .45f;
                Runtime?.RequestPickup(touchingPower.id, false);
            }
            if (focused != null)
            {
                pendingPickup = focused.id;
                bool pressed, held;
                if (vr)
                {
                    // The press is buffered briefly so a squeeze just before arriving still counts.
                    pressed = leftGrabUntil > now && focusLeftReach || rightGrabUntil > now && focusRightReach;
                    held = leftGripHeld && focusLeftReach || rightGripHeld && focusRightReach;
                }
                else
                {
                    pressed = Keyboard.current?.eKey.wasPressedThisFrame == true || DesktopGamepad.InteractPressed;
                    held = Keyboard.current?.eKey.isPressed == true || DesktopGamepad.InteractHeld;
                }
                if (fireHeld) pressed = held = false;
                if (holdGate.Step(focused.id, needsHold, pressed, held, now)) return TakeFocusedPickup();
            }
            else holdGate.Reset();
            return false;
        }

        static bool NeedsHoldForPickup(MatchFrame frame, EquipmentState current, EquipmentKind pickup)
        {
            if (frame.rules?.mode is not (GameModeKind.TeamTickets or GameModeKind.Vip) ||
                Services.Session is not IGameExperienceControls { Experience: GameExperience.Game } ||
                !PvpSlotWeapon(current.kind) || !PvpSlotWeapon(pickup))
                return PickupHoldGate.NeedsHold(current);

            var replaced = current;
            if (EquipmentSpecifications.Get(current.kind).melee != EquipmentSpecifications.Get(pickup).melee)
            {
                replaced = null;
                foreach (var state in frame.pvpStoredPrimaries ?? System.Array.Empty<EquipmentState>())
                {
                    if (state.actor != current.actor) continue;
                    replaced = state;
                    break;
                }
            }

            return PickupHoldGate.NeedsHold(replaced) && replaced.kind is not
                (EquipmentKind.Blaster or EquipmentKind.BarbedBat or EquipmentKind.CompactSidearm or EquipmentKind.Dagger);
        }

        static bool PvpSlotWeapon(EquipmentKind kind) =>
            kind >= EquipmentKind.Blaster && kind <= EquipmentKind.CompactSidearm && kind != EquipmentKind.FlyingHand;

        static bool ClearPickupPath(Vector3 origin, Vector3 pickup)
        {
            var delta = pickup - origin;
            float distance = delta.magnitude;
            return distance < .01f || !Physics.Raycast(origin, delta / distance, distance * .92f,
                PickupOccluders, QueryTriggerInteraction.Ignore);
        }

        bool PickupFireHeld()
        {
            if (!motor.IsVR) return Mouse.current?.leftButton.isPressed == true || DesktopGamepad.FireHeld;
            if (trigger?.IsPressed() == true) return true;
            var state = Equipment;
            return state.kind == EquipmentKind.DualUzi && offTrigger?.IsPressed() == true ||
                UsesBareMatchTrigger(state) && (left ? avatar.tracking.LeftPinching : avatar.tracking.RightPinching);
        }

        Vector3? PickupHand(bool left, bool vr, bool canGrab, ref float grabUntil, out bool holding)
        {
            holding = false;
            var tracking = avatar.tracking;
            var hand = vr && tracking ? tracking.WorldHand(left) : default;
            bool controller = vr && HybridXRInput.ControllerTracked(left);
            Pose controllerAim = default;
            bool hasControllerAim = controller && tracking && tracking.TryControllerAim(left, out controllerAim);
            if (!hasControllerAim && (!hand.tracked || !controller && !hand.skeletonTracked))
            {
                grabUntil = 0;
                return null;
            }

            bool held = controller ? HybridXRInput.GripHeld(left) :
                left ? tracking.LeftPinching : tracking.RightPinching;
            bool pressed = controller ? HybridXRInput.GripPressed(left) :
                left ? tracking.LeftPinchPressed : tracking.RightPinchPressed;
            holding = held && canGrab;
            if (!held || !canGrab) grabUntil = 0;
            else if (pressed) grabUntil = Time.unscaledTime + GrabBuffer;

            if (hasControllerAim) return controllerAim.position;
            return !controller && tracking.TryIndexTip(left, out var tip) ? tip : hand.position;
        }
    }
}
