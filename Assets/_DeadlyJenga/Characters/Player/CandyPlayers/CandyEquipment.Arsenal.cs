using DeadlyJenga.Core;
using UnityEngine;
namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyEquipment
    {
        sealed class TrackedSwing
        {
            internal EquipmentKind kind;
            internal bool hadPose, active, consumed;
            internal float lastMoving;
            internal Pose previous, latest;
            internal Vector3 relative, direction, velocity;
        }

        const int MeleeContactLayers = (1 << Layers.Block) | (1 << Layers.Surface) | (1 << Layers.Survivor) | 1;
        readonly TrackedSwing primarySwing = new(), offhandSwing = new();
        readonly Collider[] meleeOverlaps = new Collider[24];

        void TrackMeleeSwing(EquipmentState state, bool offhand, TrackedSwing swing, bool ready)
        {
            var hand = avatar.tracking.WorldHand(offhand ? !left : left);
            if (!hand.tracked)
            {
                swing.hadPose = swing.active = false;
                return;
            }

            var muzzle = offhand
                ? new Pose(hand.position + hand.rotation * Vector3.forward * .1f * Scale, hand.rotation)
                : MuzzlePose;
            var relative = hand.position - avatar.viewCamera.transform.position;
            var trackingOrigin = avatar.tracking.trackingOrigin;
            var direction = (trackingOrigin ? Quaternion.Inverse(trackingOrigin.rotation) : Quaternion.identity) *
                (hand.rotation * Vector3.forward);
            if (!ready || !swing.hadPose || swing.kind != state.kind || Time.deltaTime > .12f)
            {
                swing.kind = state.kind;
                swing.hadPose = true;
                swing.active = false;
                swing.previous = muzzle;
                swing.relative = relative;
                swing.direction = direction;
                swing.velocity = Vector3.zero;
                return;
            }

            float dt = Mathf.Max(.001f, Time.deltaTime);
            var velocity = (relative - swing.relative) / (dt * Scale);
            float speed = velocity.magnitude;
            if (state.kind is not (EquipmentKind.BoxingGlove or EquipmentKind.LaserClaws))
            {
                float angle = Vector3.Angle(swing.direction, direction);
                if (angle > 1.25f) speed += Mathf.Min(1.65f, angle * Mathf.Deg2Rad * .28f / dt);
            }

            float now = Time.time;
            bool reversed = velocity.sqrMagnitude > 2 && swing.velocity.sqrMagnitude > 2 &&
                Vector3.Dot(velocity.normalized, swing.velocity.normalized) < -.65f;
            if (swing.active && (reversed || now - swing.lastMoving > .075f))
            {
                if (!swing.consumed) FireAt(swing.latest, offhand, xrMelee: true);
                swing.active = false;
            }
            if (!swing.active && speed > 1.4f)
            {
                swing.active = true;
                swing.consumed = false;
                swing.lastMoving = now;
            }
            if (swing.active)
            {
                swing.latest = muzzle;
                if (speed > .55f) swing.lastMoving = now;
                if (!swing.consumed)
                {
                    // Sample between tracking updates so a fast wrist arc cannot skip a thin target.
                    for (int sample = 0; sample <= 4; sample++)
                    {
                        float fraction = sample * .25f;
                        var pose = new Pose(Vector3.Lerp(swing.previous.position, muzzle.position, fraction),
                            Quaternion.Slerp(swing.previous.rotation, muzzle.rotation, fraction));
                        if (!MeleeContactAt(state, pose) || !FireAt(pose, offhand, xrMelee: true)) continue;
                        swing.consumed = true;
                        break;
                    }
                }
            }
            swing.previous = muzzle;
            swing.relative = relative;
            swing.direction = direction;
            swing.velocity = velocity;
        }

        bool MeleeContactAt(EquipmentState state, Pose pose)
        {
            if (practice != null) return practice.HasBatContact(pose);
            var spec = EquipmentSpecifications.Get(state.kind);
            float radius = state.kind > EquipmentKind.PoweredArmor ? spec.radius : .16f;
            float range = state.kind > EquipmentKind.PoweredArmor ? spec.range : 1.4f;
            int overlap = Physics.OverlapSphereNonAlloc(pose.position, radius, meleeOverlaps,
                MeleeContactLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < overlap; i++)
                if (MeleeCandidate(meleeOverlaps[i])) return true;
            int count = Physics.SphereCastNonAlloc(pose.position, radius, pose.rotation * Vector3.forward,
                aimHits, range, MeleeContactLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
                if (MeleeCandidate(aimHits[i].collider)) return true;
            return false;
        }

        bool MeleeCandidate(Collider collider) => collider && !collider.transform.IsChildOf(transform) &&
            (!collider.isTrigger || collider.GetComponentInParent<IModeActor>() != null);
        bool sentHeld;float nextHeld;
        void ReleaseHeldArsenal(){offhandReady=false;if(sentHeld){(Runtime as IHeldEquipmentRuntime)?.RequestEquipmentTrigger(false,MuzzlePose);sentHeld=false;}}
        void UpdateHeldArsenal(bool held,EquipmentState state)
        {
            if(!held||motor.IsVR&&(!avatar.tracking||!avatar.tracking.WorldHand(left).tracked)){ReleaseHeldArsenal();return;}
            if(Time.unscaledTime<nextHeld&&sentHeld)return;
            bool starting = !sentHeld;
            var muzzle = AssistAim(MuzzlePose);
            nextHeld = Time.unscaledTime + .08f;
            sentHeld = (Runtime as IHeldEquipmentRuntime)?.RequestEquipmentTrigger(true, muzzle) == true;
            if (starting && sentHeld) PredictRecoil(state, muzzle, secondary: false);
        }
    }
}
