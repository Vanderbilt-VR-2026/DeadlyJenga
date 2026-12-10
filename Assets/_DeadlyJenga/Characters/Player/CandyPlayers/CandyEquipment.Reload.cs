using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyEquipment
    {
        static bool UsesWeaponSupportDuringReload(EquipmentState state, bool vr)
            => !vr || state.reloadRemaining <= 0;

        Pose PresentedReloadGrip(Pose pose, EquipmentState state, bool handLeft)
        {
            if (motor && motor.IsVR || !state.drawn || state.reloadRemaining <= 0 ||
                state.kind == EquipmentKind.WristLaser) return pose;
            var spec = EquipmentSpecifications.Get(state.kind);
            if (spec.reloadSeconds <= 0 || spec.melee && !state.shotgun) return pose;
            float phase = 1 - Mathf.Clamp01(state.reloadRemaining / spec.reloadSeconds);
            float tilt = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .18f, phase)) *
                (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.78f, 1, phase)));
            float side = handLeft ? -1 : 1;
            if (state.kind == EquipmentKind.RocketLauncher)
            {
                float stance = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 14f / 90, phase)) *
                    (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(70f / 90, 84f / 90, phase)));
                var yaw = Quaternion.Euler(0, pose.rotation.eulerAngles.y, 0);
                var forward = yaw * Vector3.forward;
                var direction = (Vector3.up + yaw * new Vector3(side * .13f, 0, .30f)).normalized;
                var upright = Quaternion.LookRotation(direction, forward);
                var basePoint = motor.transform.position + yaw * new Vector3(side * .25f, .055f, .57f) * Scale;
                float modelScale = CandyWeaponVisual.ModelScale(EquipmentKind.RocketLauncher, Scale);
                var planted = basePoint - upright * new Vector3(0, .205f, -.34f) * modelScale;
                return new Pose(Vector3.Lerp(pose.position, planted, stance),
                    Quaternion.Slerp(pose.rotation, upright, stance));
            }
            return new Pose(pose.position, pose.rotation * Quaternion.Euler(17 * tilt, 0, side * 23 * tilt));
        }
    }
}
