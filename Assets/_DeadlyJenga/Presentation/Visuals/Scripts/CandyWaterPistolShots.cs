using DeadlyJenga.Core;
using DeadlyJenga.CandyAudio;
using UnityEngine;
using UnityEngine.Events;

namespace DeadlyJenga.Presentation
{
    // Opt-in skin on the existing stock pistol shot route.
    public sealed class CandyWaterPistolShots : MonoBehaviour
    {
        Transform muzzle;
        internal Vector3 ShotOrigin(Vector3 fallback)
        {
            if (!muzzle)
                foreach (var node in GetComponentsInChildren<Transform>(true))
                    if (node.name == "WaterMuzzle") { muzzle = node; break; }
            return muzzle ? muzzle.position : fallback;
        }

        float previousPhase, fill, nextSlosh;
        Vector3 previousPosition, previousVelocity;
        Quaternion previousRotation;
        bool motionReady;

        public void SampleReservoir(float phase, float amount)
        {
            fill = amount;
            if (!isActiveAndEnabled) return;
            // A seek into the pour should not replay the opening pop.
            float step = phase - previousPhase;
            if (step > 0 && step < .2f)
            {
                if (previousPhase < .16f && phase >= .16f) Play("open");
                if (previousPhase < .86f && phase >= .86f) Play("seat");
            }
            if (phase >= 33f/90 && phase < 61f/90)
                CandyWeaponSuite.Loop("water-pistol", "pour-loop", transform, .78f);
            previousPhase = phase;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 position = transform.position;
            Quaternion rotation = transform.rotation;
            Vector3 delta = position - previousPosition;
            if (dt > .0001f && dt < .15f && delta.sqrMagnitude < .25f && motionReady)
            {
                Vector3 velocity = delta / dt;
                bool jolt = (velocity - previousVelocity).magnitude > .7f;
                bool twist = Quaternion.Angle(previousRotation, rotation) / dt > 145f;
                if (previousPhase == 0 && fill > .025f && fill < .98f &&
                    (jolt || twist) && Time.time >= nextSlosh)
                {
                    Play(fill < .30f ? "slosh-low" : fill > .74f ? "slosh-high" : "slosh");
                    nextSlosh = Time.time + .44f;
                }
                previousVelocity = velocity;
            }
            else previousVelocity = Vector3.zero;
            previousPosition = position;
            previousRotation = rotation;
            motionReady = true;
        }

        void Play(string cue) => CandyWeaponSuite.PlayExtra("water-pistol", cue, transform.position, GetInstanceID());

        void OnDisable()
        {
            motionReady = false;
            previousPhase = 0;
            nextSlosh = 0;
        }

        public void PresentShot(CandyBulletTrails trails, Vector3 origin, Vector3[] endpoints, int owner)
        {
            if (!isActiveAndEnabled || !trails || endpoints == null || endpoints.Length == 0) return;
            CandyWeaponSuite.PlayExtra("water-pistol", "fire", origin, owner);
            trails.FireWaterPistol(origin, endpoints, owner);
        }

        internal static CandyWaterPistolShots Mounted(IMatchRuntime runtime, EquipmentActionFrame action)
        {
            if (action.kind != EquipmentKind.CompactSidearm ||
                action.action is not (EquipmentAction.Shot or EquipmentAction.Reload or EquipmentAction.Impact) ||
                string.IsNullOrEmpty(action.actor)) return null;
            return FindHeld(runtime?.FindParticipantRoot(action.actor));
        }

        internal static CandyWaterPistolShots FindHeld(Transform actor)
        {
            var held = actor ? actor.Find("Visual - CompactSidearm") : null;
            var skin = held ? held.GetComponentInChildren<CandyWaterPistolShots>() : null;
            return skin && skin.isActiveAndEnabled ? skin : null;
        }
    }
}
