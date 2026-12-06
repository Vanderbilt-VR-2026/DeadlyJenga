using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyEquipment : ILobbyCombatPractice, IEquipmentPickupSource
    {
        Practice practice;
        EquipmentKind IEquipmentPickupSource.Kind => practice?.frame.pickups.Length == 1 ? EquipmentKind.CompactSidearm : EquipmentKind.None;
        float IEquipmentPickupSource.Duration => 0;
        Vector3 IEquipmentPickupSource.Position => practice?.frame.pickups.Length == 1 ? practice.frame.pickups[0].position : transform.position;
        public bool BatHit => practice?.hit == true;
        public bool PistolEquipped => practice?.state.kind == EquipmentKind.CompactSidearm;
        public int Hits => practice?.hits ?? 0;
        public int ScopedHits => practice?.aimed ?? 0;
        public int ManualReloads => practice?.reloads ?? 0;
        public int Rounds => practice?.state.rounds ?? 0;

        public bool Begin(Collider target)
        {
            if (!Local || !target || !(Services.Session is ILobbyControls) || Services.Session.Player != motor) return false;
            End();
            practice = new Practice(this, target);
            armed = false;
            return true;
        }
        public void End()
        {
            if (practice == null) return;
            practice = null;
            ClearPickupFocus();
            armed = handReady = false;
            visual?.Hide();
        }
        void UpdatePractice()
        {
            if (practice == null) return;
            if (!practice.target || !(Services.Session is ILobbyControls) || Services.Session.Player != motor || !motor.Alive)
            { End(); return; }
            if (!PistolEquipped) return;
            bool gesture = motor.IsVR && avatar.tracking && !HybridXRInput.ControllerTracked(!left) &&
                (left ? avatar.tracking.RightPinching : avatar.tracking.LeftPinching);
            bool reloadHeld = HybridXRInput.PrimaryHeld(HybridXRInput.SingleController ? left : !left) || gesture;
            if(!motor.IsVR) reloadHeld=Keyboard.current?.rKey.isPressed==true || DesktopGamepad.Current?.buttonWest.isPressed==true;
            bool reload=reloadHeld && !practice.pinch;
            practice.pinch = reloadHeld;
            if (reload && Rounds < 3 && !motor.InputSuspended && !Services.Session.MenuOpen) { practice.state.rounds = 3; practice.reloads++; }
        }

        sealed class Practice : IEquipmentRuntime
        {
            readonly CandyEquipment owner;
            public readonly Collider target;
            public readonly EquipmentState state;
            public readonly MatchFrame frame = new MatchFrame { phase = RoundPhase.Playing };
            public bool hit, pinch;
            public int hits, aimed, reloads;
            public Practice(CandyEquipment owner, Collider target)
            {
                this.owner = owner;
                this.target = target;
                state = new EquipmentState { kind = EquipmentKind.BarbedBat, drawn = true, actor = owner.motor.ActorId };
            }
            public EquipmentState EquipmentFor(string actor) => state;
            public bool RequestEquipment(bool drawn, bool leftHanded, bool shotgun)
            { state.drawn = drawn; state.leftHanded = leftHanded; return true; }
            public bool RequestEquipmentAttack(Pose muzzle)
            {
                if (!target || !state.drawn) return false;
                bool bat = state.kind == EquipmentKind.BarbedBat;
                float range = bat ? 2f * owner.Scale : 24f;
                var ray = new Ray(muzzle.position, muzzle.rotation * Vector3.forward);
                if (!target.Raycast(ray, out var contact, range)) return false;
                if (Physics.Linecast(ray.origin, contact.point - ray.direction * .015f, out var blocker, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && blocker.collider != target) return false;
                if (bat)
                {
                    if (!hit)
                    {
                        hit = true;
                        var bounds = target.bounds;
                        var approach = contact.point - bounds.center;
                        var top = bounds.center + new Vector3(
                            Mathf.Clamp(approach.x, -bounds.extents.x * .55f, bounds.extents.x * .55f),
                            bounds.extents.y + .17f,
                            Mathf.Clamp(approach.z, -bounds.extents.z * .55f, bounds.extents.z * .55f));
                        frame.pickups = new[] { new EquipmentPickup { id = 1, kind = EquipmentKind.CompactSidearm,
                            position = top } };
                    }
                    return true;
                }
                if (state.rounds <= 0) return false;
                state.rounds--; hits++;
                var eye = owner.avatar.viewCamera.transform;
                bool sighted = owner.motor.IsVR ? Vector3.Angle(ray.direction, eye.forward)<9 &&
                    Vector3.Cross(ray.origin-eye.position,eye.forward).magnitude < .16f :
                    Mouse.current?.rightButton.isPressed == true || DesktopGamepad.AimHeld;
                if (sighted) aimed++;
                return true;
            }
            public bool RequestPickup(int id, bool swap)
            {
                if (!swap || frame.pickups.Length != 1 || id != frame.pickups[0].id) return false;
                state.kind = EquipmentKind.CompactSidearm; state.drawn = true; state.rounds = 3;
                state.magazineInitialized = true; frame.pickups = System.Array.Empty<EquipmentPickup>();
                return true;
            }
            public bool SpawnEquipment(EquipmentKind kind) => false;
            public int RegisterPickup(IEquipmentPickupSource source) => 0;
        }
    }
}
