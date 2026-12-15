using System;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyEquipment : ILobbyCombatPractice, ILobbyCombatPracticeActions, IEquipmentPickupSource
    {
        const EquipmentKind PracticeGun = EquipmentKind.Blaster;
        Practice practice;
        internal bool Practicing => practice != null;
        event Action<EquipmentActionFrame> practiceAction;
        event Action<EquipmentActionFrame> ILobbyCombatPracticeActions.EquipmentAction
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
                endpoints = endpoints ?? Array.Empty<Vector3>(),
                remaining = .6f
            });
        }

        EquipmentKind IEquipmentPickupSource.Kind => practice?.frame.pickups.Length == 1 ? PracticeGun : EquipmentKind.None;
        float IEquipmentPickupSource.Duration => 0;
        Vector3 IEquipmentPickupSource.Position => practice?.frame.pickups.Length == 1 ? practice.frame.pickups[0].position : transform.position;
        public bool BatHit => practice?.hit == true;
        public bool PistolEquipped => practice?.state.kind == PracticeGun;
        public int Hits => practice?.hits ?? 0;
        public int ScopedHits => practice?.aimed ?? 0;
        // The tutorial loans the self-venting PvP blaster, which has no magazine or manual reload.
        public int ManualReloads => 0;
        public int Rounds => 0;

        public bool Begin(Collider target)
        {
            if (!Local || !target || Services.Session is not ILobbyControls || Services.Session.Player != motor) return false;
            End();
            practice = new Practice(this, target);
            nextFire = 0;
            armed = handReady = false;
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
            if (!practice.target || Services.Session is not ILobbyControls || Services.Session.Player != motor || !motor.Alive)
            {
                End();
                return;
            }

            practice.CoolBlaster();
            if (motor.InputSuspended || !motor.HasInputFocus || Services.Session.MenuOpen ||
                !motor.WeaponAvailableDuringTraversal(practice.state, left))
                practice.CancelSwing();
        }

        sealed class Practice : IEquipmentRuntime, IPvpLoadoutRuntime
        {
            const float SwingWindow = .24f;
            const float VentSeconds = 1.45f;
            readonly CandyEquipment owner;
            public readonly Collider target;
            readonly EquipmentState bat;
            readonly EquipmentState blaster;
            public EquipmentState state { get; private set; }
            bool hasBlaster;
            float swingUntil = float.NegativeInfinity;
            float coolAfter;
            Pose previousBat;
            public readonly MatchFrame frame = new MatchFrame { phase = RoundPhase.Playing };
            public bool hit;
            public int hits, aimed;

            public Practice(CandyEquipment owner, Collider target)
            {
                this.owner = owner;
                this.target = target;
                bat = new EquipmentState { kind = EquipmentKind.BarbedBat, drawn = true, builtIn = true, actor = owner.motor.ActorId };
                blaster = new EquipmentState { kind = PracticeGun, actor = bat.actor };
                state = bat;
            }

            public EquipmentState EquipmentFor(string actor) => state;

            public bool RequestEquipment(bool drawn, bool leftHanded, bool shotgun)
            {
                bool changed = state.drawn != drawn;
                if (!drawn || state.leftHanded != leftHanded) CancelSwing();
                state.drawn = drawn;
                state.leftHanded = leftHanded;
                if (changed) owner.AnnouncePractice(drawn ? EquipmentAction.Draw :
                    EquipmentAction.Holster, owner.GripPose.position);
                return true;
            }

            public void CoolBlaster()
            {
                bool venting = blaster.reloadRemaining > 0;
                blaster.reloadRemaining = Mathf.Max(0, blaster.reloadRemaining - Time.deltaTime);
                if (venting || Time.time >= coolAfter)
                    blaster.charge = Mathf.MoveTowards(blaster.charge, 0, Time.deltaTime * (venting ? .44f : .32f));
            }

            public bool RequestEquipmentAttack(Pose muzzle)
            {
                if (!target || !state.drawn) return false;
                if (state.kind == EquipmentKind.BarbedBat)
                {
                    previousBat = muzzle;
                    swingUntil = owner.motor.IsVR ? Time.time + SwingWindow : float.NegativeInfinity;
                    Vector3 tip = muzzle.position + muzzle.rotation * Vector3.forward * BatReach;
                    owner.AnnouncePractice(EquipmentAction.Shot, muzzle.position,
                        new[] { muzzle.position + muzzle.rotation * Vector3.forward * (EquipmentSpecifications.Get(state.kind).range + .1f) });
                    if (TryContact(muzzle.position, tip, muzzle.position, out var point)) ReportBatContact(point);
                    return true;
                }
                if (state.reloadRemaining > 0) return false;

                var ray = new Ray(muzzle.position, muzzle.rotation * Vector3.forward);
                float range = EquipmentSpecifications.Get(PracticeGun).range;
                bool contactFound = TryContact(ray.origin, ray.GetPoint(range), ray.origin, out var contact, false);
                owner.AnnouncePractice(EquipmentAction.Shot, ray.origin,
                    new[] { contactFound ? contact : ray.GetPoint(range + .1f) });
                if (contactFound)
                {
                    owner.AnnouncePractice(EquipmentAction.Impact, contact, new[] { ray.origin });
                    hits++;
                    var eye = owner.avatar.viewCamera.transform;
                    bool sighted = owner.motor.IsVR ? Vector3.Angle(ray.direction, eye.forward) < 9 &&
                        Vector3.Cross(ray.origin - eye.position, eye.forward).magnitude < .16f :
                        Mouse.current?.rightButton.isPressed == true || DesktopGamepad.AimHeld;
                    if (sighted) aimed++;
                }

                state.charge = Mathf.Clamp01(state.charge + .1f);
                coolAfter = Time.time + EquipmentSpecifications.Get(PracticeGun).cooldown + .24f;
                if (state.charge >= 1)
                {
                    state.reloadRemaining = VentSeconds;
                    owner.AnnouncePractice(EquipmentAction.Reload, ray.origin);
                }
                return true;
            }

            internal bool HasBatContact(Pose muzzle) => TryContact(muzzle.position,
                muzzle.position + muzzle.rotation * Vector3.forward * BatReach, muzzle.position, out _);

            float BatReach => EquipmentSpecifications.Get(EquipmentKind.BarbedBat).range * owner.Scale;
            public bool SwingOpen => Time.time <= swingUntil;
            public void CancelSwing() => swingUntil = float.NegativeInfinity;

            public void ContinueSwing(Pose muzzle)
            {
                if (!SwingOpen || !target || state.kind != EquipmentKind.BarbedBat || !state.drawn) return;
                Vector3 current = muzzle.rotation * Vector3.forward * BatReach;
                Vector3 previous = previousBat.rotation * Vector3.forward * BatReach;
                for (int i = 1; i <= 3; i++)
                {
                    float shaft = i / 3f;
                    if (!TryContact(previousBat.position + previous * shaft, muzzle.position + current * shaft,
                            muzzle.position, out var point)) continue;
                    ReportBatContact(point);
                    return;
                }
                previousBat = muzzle;
                if (TryContact(muzzle.position, muzzle.position + current, muzzle.position, out var tipContact))
                    ReportBatContact(tipContact);
            }

            bool TryContact(Vector3 start, Vector3 end, Vector3 grip, out Vector3 point, bool melee = true)
            {
                point = default;
                Vector3 delta = end - start;
                float distance = delta.magnitude;
                if (distance > .001f && target.Raycast(new Ray(start, delta / distance), out var hitInfo, distance))
                    point = hitInfo.point;
                else if (melee)
                {
                    point = target.ClosestPoint(end);
                    float pad = EquipmentSpecifications.Get(EquipmentKind.BarbedBat).radius * owner.Scale;
                    if ((point - end).sqrMagnitude > pad * pad) return false;
                }
                else return false;

                Vector3 approach = point - grip;
                if (approach.sqrMagnitude < .0009f) return true;
                if (!Physics.Linecast(grip, point - approach.normalized * .03f, out var blocker,
                        (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore))
                    return true;

                // The solid climbing box can be a sibling of the visual target proxy.
                return (blocker.point - point).sqrMagnitude <= .045f * .045f;
            }

            void ReportBatContact(Vector3 point)
            {
                CancelSwing();
                owner.AnnouncePractice(EquipmentAction.Impact, point);
                if (hit) return;
                hit = true;
                Bounds bounds = target.bounds;
                Vector3 approach = point - bounds.center;
                Vector3 top = bounds.center + new Vector3(
                    Mathf.Clamp(approach.x, -bounds.extents.x * .55f, bounds.extents.x * .55f),
                    bounds.extents.y + .17f,
                    Mathf.Clamp(approach.z, -bounds.extents.z * .55f, bounds.extents.z * .55f));
                frame.pickups = new[] { new EquipmentPickup { id = 1, kind = PracticeGun, position = top } };
            }

            public bool RequestPickup(int id, bool swap)
            {
                if (!swap || frame.pickups.Length != 1 || id != frame.pickups[0].id) return false;
                hasBlaster = true;
                SelectSlot(false);
                Vector3 position = frame.pickups[0].position;
                frame.pickups = Array.Empty<EquipmentPickup>();
                owner.AnnouncePractice(EquipmentAction.Swap, position);
                return true;
            }

            public bool RequestPvpWeapon(bool secondary)
            {
                if (!hasBlaster || !owner.motor.WeaponAvailableDuringTraversal(secondary ? bat : blaster, owner.left))
                    return false;
                SelectSlot(secondary);
                owner.AnnouncePractice(EquipmentAction.Draw, owner.GripPose.position);
                return true;
            }

            void SelectSlot(bool secondary)
            {
                CancelSwing();
                state.drawn = false;
                state = secondary ? bat : blaster;
                state.leftHanded = owner.left;
                state.drawn = true;
            }

            public bool SpawnEquipment(EquipmentKind kind) => false;
            public int RegisterPickup(IEquipmentPickupSource source) => 0;
        }
    }
}
