using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyEquipment : ILobbyCombatPractice, ILobbyCombatPracticeActions, IEquipmentPickupSource
    {
        Practice practice;
        event System.Action<EquipmentActionFrame> practiceAction;
        event System.Action<EquipmentActionFrame> ILobbyCombatPracticeActions.EquipmentAction
        {
            add => practiceAction += value;
            remove => practiceAction -= value;
        }

        void AnnouncePractice(EquipmentAction action, Vector3 position, Vector3[] endpoints = null)
        {
            if (practice == null) return;
            practiceAction?.Invoke(new EquipmentActionFrame
            {
                actor = practice.state.actor,
                kind = practice.state.kind,
                action = action,
                position = position,
                endpoints = endpoints ?? System.Array.Empty<Vector3>(),
                remaining = .6f
            });
        }
        EquipmentKind IEquipmentPickupSource.Kind => practice?.frame.pickups.Length == 1 ? EquipmentKind.CompactSidearm : EquipmentKind.None;
        float IEquipmentPickupSource.Duration => 0;
        Vector3 IEquipmentPickupSource.Position => practice?.frame.pickups.Length == 1 ? practice.frame.pickups[0].position : transform.position;
        public bool BatHit => practice?.hit == true;
        public bool PistolEquipped => practice?.state.kind == EquipmentKind.CompactSidearm;
        public int Hits => practice?.hits ?? 0;
        public int ScopedHits => practice?.aimed ?? 0;
        public int ManualReloads => practice?.reloads ?? 0;
        public int Rounds => practice?.pistol.rounds ?? 0;

        public bool Begin(Collider target)
        {
            if (!Local || !target || !(Services.Session is ILobbyControls) || Services.Session.Player != motor) return false;
            End();
            practice = new Practice(this, target);
            armed = false;
            AnnouncePractice(EquipmentAction.Draw, GripPose.position);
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
            if (reload && Rounds < 3 && !motor.InputSuspended && !Services.Session.MenuOpen)
            {
                practice.state.rounds = 3;
                practice.reloads++;
                AnnouncePractice(EquipmentAction.Reload, GripPose.position);
            }
        }

        sealed class Practice : IEquipmentRuntime, IPvpLoadoutRuntime
        {
            readonly CandyEquipment owner;
            public readonly Collider target;
            readonly EquipmentState bat;
            public readonly EquipmentState pistol;
            public EquipmentState state { get; private set; }
            bool hasPistol;
            public readonly MatchFrame frame = new MatchFrame { phase = RoundPhase.Playing };
            public bool hit, pinch;
            public int hits, aimed, reloads;
            public Practice(CandyEquipment owner, Collider target)
            {
                this.owner = owner;
                this.target = target;
                bat = new EquipmentState { kind = EquipmentKind.BarbedBat, drawn = true, actor = owner.motor.ActorId };
                pistol = new EquipmentState { kind = EquipmentKind.CompactSidearm, actor = bat.actor,
                    rounds = 3, magazineInitialized = true };
                state = bat;
            }
            public EquipmentState EquipmentFor(string actor) => state;
            public bool RequestEquipment(bool drawn, bool leftHanded, bool shotgun)
            {
                bool changed = state.drawn != drawn;
                state.drawn = drawn;
                state.leftHanded = leftHanded;
                if (changed) owner.AnnouncePractice(drawn ? EquipmentAction.Draw :
                    EquipmentAction.Holster, owner.GripPose.position);
                return true;
            }
            internal bool TryContact(Pose muzzle, out RaycastHit contact)
            {
                contact = default;
                if (!target || !state.drawn) return false;
                float range = state.kind == EquipmentKind.BarbedBat ? 2f * owner.Scale : 24f;
                var ray = new Ray(muzzle.position, muzzle.rotation * Vector3.forward);
                return target.Raycast(ray, out contact, range) &&
                    (!Physics.Linecast(ray.origin, contact.point - ray.direction * .015f, out var blocker,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || blocker.collider == target);
            }
            public bool RequestEquipmentAttack(Pose muzzle)
            {
                if (!target || !state.drawn) return false;
                bool bat = state.kind == EquipmentKind.BarbedBat;
                float range = bat ? 2f * owner.Scale : 24f;
                if (!bat && state.rounds <= 0) return false;
                var ray = new Ray(muzzle.position, muzzle.rotation * Vector3.forward);
                bool contactFound = TryContact(muzzle, out var contact);
                float missRange = Mathf.Max(range, EquipmentSpecifications.Get(state.kind).range) + .1f;
                owner.AnnouncePractice(EquipmentAction.Shot, muzzle.position,
                    new[] { contactFound ? contact.point : ray.GetPoint(missRange) });
                if (!contactFound) return true;
                owner.AnnouncePractice(EquipmentAction.Impact, contact.point);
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
                hasPistol = true;
                SelectSlot(false);
                var position = frame.pickups[0].position;
                frame.pickups = System.Array.Empty<EquipmentPickup>();
                owner.AnnouncePractice(EquipmentAction.Swap, position);
                return true;
            }
            public bool RequestPvpWeapon(bool secondary)
            {
                if (!hasPistol || !owner.motor.WeaponAvailableDuringTraversal(secondary ? bat : pistol, owner.left))
                    return false;
                SelectSlot(secondary);
                owner.AnnouncePractice(EquipmentAction.Draw, owner.GripPose.position);
                return true;
            }

            void SelectSlot(bool secondary)
            {
                state.drawn = false;
                state = secondary ? bat : pistol;
                state.leftHanded = owner.left;
                state.drawn = true;
            }

            public bool SpawnEquipment(EquipmentKind kind) => false;
            public int RegisterPickup(IEquipmentPickupSource source) => 0;
        }
    }
}
