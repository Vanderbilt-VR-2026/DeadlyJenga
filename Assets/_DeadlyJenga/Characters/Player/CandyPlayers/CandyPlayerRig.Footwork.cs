using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyPlayerRig
    {
        // An ankle stays in support space during stance. Only the swinging ankle
        // chases a predicted landing point, including when the stick changes sign.
        struct Step
        {
            public Vector3 position;
            public float yaw, lift, pitch;
        }

        readonly Step[] steps = new Step[2];
        bool adaptive, contactsReady, motionReady;
        int swingSide;
        float progress, stepDuration, turnLoad, brake, airTime, airSpeed, catchWeight;
        Vector3 travelVelocity, impulse, lastOrigin, hitLean;
        Transform floorSpace;
        float floorHeading, previousYaw, weightSide, flinch;
        bool legacyFootwork; // Matched capture control, set only by the editor fixture.

        // Sample the previous visual stride without advancing it on extra camera reads.
        internal float ArmCounterSwing(float fallback)
        {
            if (!adaptive || !contactsReady) return fallback;
            var separation = WorldStep(steps[0]) - WorldStep(steps[1]);
            return Mathf.Clamp(Vector3.Dot(separation, transform.forward) /
                (.42f * Mathf.Max(.1f, transform.lossyScale.y)), -1, 1);
        }

        internal Quaternion FreeArmFacing(Quaternion look)
        {
            if (!adaptive || !motionReady) return look;
            // Let the shoulders bring the wrists around instead of snapping behind the spine.
            return Quaternion.RotateTowards(transform.rotation, look, 24);
        }

        void ResetSteps()
        {
            contactsReady = motionReady = false;
            floorSpace = null;
            progress = turnLoad = brake = airTime = airSpeed = catchWeight = weightSide = flinch = 0;
            travelVelocity = impulse = hitLean = Vector3.zero;
        }

        internal void ReactToPush(Vector3 force)
        {
            hitLean = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(force, Vector3.up) * .14f, 1);
        }

        internal void ReactToDamage(float amount)
        {
            flinch = Mathf.Max(flinch, Mathf.Clamp01(amount * .05f));
        }

        void AdvanceSteps(Vector3 origin, Quaternion facing, Vector3 carry, Transform support,
            bool grounded, float scale, float dt)
        {
            if (dt <= 0) return;
            float yaw = facing.eulerAngles.y;
            Vector3 displacement = (origin - lastOrigin - carry) / scale;
            if (!motionReady || dt > .15f || displacement.sqrMagnitude > BodyTeleportDistance * BodyTeleportDistance)
            {
                ResetSteps();
                previousYaw = yaw;
                displacement = Vector3.zero;
                motionReady = true;
            }
            lastOrigin = origin;
            var velocity = Vector3.ClampMagnitude(new Vector3(displacement.x, 0, displacement.z) / dt, 10);
            float speed = velocity.magnitude;
            float turn = Mathf.DeltaAngle(previousYaw, yaw) / dt;
            previousYaw = yaw;
            float response = 1 - Mathf.Exp(-19 * dt);
            turnLoad = Mathf.Lerp(turnLoad, Mathf.Clamp(turn / 470, -1, 1), response);
            Vector3 change = velocity - travelVelocity;
            // Preserve the braking direction for a few frames after a digital reversal.
            impulse = Vector3.ClampMagnitude(impulse * Mathf.Exp(-10 * dt) + change * .19f, 1);
            brake = Mathf.Max(brake * Mathf.Exp(-9 * dt), Mathf.Clamp01(-Vector3.Dot(change, travelVelocity.normalized) / 5));
            travelVelocity = velocity;
            hitLean *= Mathf.Exp(-7 * dt);
            flinch *= Mathf.Exp(-10 * dt);
            catchWeight *= Mathf.Exp(-10 * dt);
            if (!grounded)
            {
                weightSide = Mathf.Lerp(weightSide, 0, response);
                contactsReady = false;
                airTime += dt;
                airSpeed = Mathf.Lerp(airSpeed, displacement.y / dt, response);
                return;
            }
            if (airTime > 0)
            {
                catchWeight = Mathf.InverseLerp(1.8f, 8, -airSpeed);
                airTime = airSpeed = 0;
            }

            if (support != floorSpace || !contactsReady)
            {
                // Rebase before switching blocks so the old block cannot drag the stance.
                for (int i = 0; i < 2; i++)
                {
                    ref Step step = ref steps[i];
                    var point = contactsReady ? WorldStep(step) : origin + facing * RestFoot(i) * scale;
                    step.position = support ? support.InverseTransformPoint(point) : point;
                    if (!contactsReady) step.yaw = yaw;
                }
                floorSpace = support;
                floorHeading = support ? support.eulerAngles.y : 0;
                if (!contactsReady)
                {
                    swingSide = Vector3.Dot(velocity, facing * Vector3.right) >= 0 ? 1 : 0;
                    progress = 0;
                    for (int i = 0; i < 2; i++) steps[i].lift = steps[i].pitch = 0;
                    contactsReady = true;
                }
            }
            if (support)
            {
                float heading = support.eulerAngles.y;
                float rotation = Mathf.DeltaAngle(floorHeading, heading);
                steps[0].yaw += rotation;
                steps[1].yaw += rotation;
                floorHeading = heading;
            }

            float speedBlend = Mathf.InverseLerp(.1f, 4.5f, speed);
            if (progress <= 0)
            {
                float left = StepError(0, origin, facing, yaw, scale);
                float right = StepError(1, origin, facing, yaw, scale);
                if (Mathf.Max(left, right) < .055f && speed < .14f)
                {
                    weightSide = Mathf.Lerp(weightSide, 0, response);
                    return;
                }
                if (speed < .14f || Mathf.Abs(left - right) > .24f) swingSide = left > right ? 0 : 1;
                if (Mathf.Abs(turn) > 100 && speed < .14f && Mathf.Abs(left - right) < .02f)
                    swingSide = turn > 0 ? 1 : 0;
                stepDuration = Mathf.Clamp(.51f / Mathf.Max(speed, .1f), .095f, .235f);
                stepDuration = Mathf.Lerp(stepDuration, .103f, Mathf.Abs(turnLoad));
            }
            float old = progress;
            progress = Mathf.Min(1, progress + dt / stepDuration);
            float smooth = Mathf.SmoothStep(0, 1, progress);
            float last = Mathf.SmoothStep(0, 1, old);
            float fraction = (smooth - last) / Mathf.Max(.00001f, 1 - last);
            float arc = Mathf.Sin(Mathf.PI * progress);
            ref Step moving = ref steps[swingSide];
            float sign = swingSide == 0 ? -1 : 1;
            Vector3 rest = RestFoot(swingSide);
            rest.x += sign * (.042f * brake + .026f * Mathf.Abs(turnLoad));
            var lead = Vector3.ClampMagnitude(velocity * stepDuration * (1.5f - progress), .42f);
            Vector3 goal = origin + (facing * rest + lead) * scale;
            moving.position = Vector3.Lerp(moving.position, support ? support.InverseTransformPoint(goal) : goal, fraction);
            moving.yaw = Mathf.LerpAngle(moving.yaw, yaw + sign * 5, fraction);
            moving.lift = arc * (.062f + .105f * speedBlend);
            moving.pitch = arc * Mathf.Lerp(28, -13, progress) * speedBlend;
            weightSide = Mathf.Lerp(weightSide, -sign * arc, response);
            if (progress >= 1)
            {
                moving.lift = moving.pitch = progress = 0;
                swingSide = 1 - swingSide;
            }
        }

        static Vector3 RestFoot(int side) => new Vector3(side == 0 ? -.12f : .12f, AnkleHeight, .025f);
        Vector3 WorldStep(Step step) => floorSpace ? floorSpace.TransformPoint(step.position) : step.position;

        float StepError(int side, Vector3 origin, Quaternion facing, float yaw, float scale)
        {
            Vector3 error = (WorldStep(steps[side]) - origin) / scale - facing * RestFoot(side);
            error.y = 0;
            return error.magnitude + Mathf.Abs(Mathf.DeltaAngle(steps[side].yaw, yaw)) * .0019f;
        }

        Vector3 AdaptiveFoot(int side, in Matrix4x4 worldToRig)
        {
            var step = steps[side];
            var local = worldToRig.MultiplyPoint3x4(WorldStep(step));
            local.y = 0;
            var home = RestFoot(side);
            home.y = 0;
            // Release a trailing contact when the motor outruns anatomical reach.
            local = home + Vector3.ClampMagnitude(local - home, .305f);
            local.y = AnkleHeight + step.lift;
            feetPitch[side] = step.pitch;
            return local;
        }

        float traversalPitch, traversalRoll, vaultPhase, climbBlend, climbCycle, leadSide = 1;
        bool vaultActive, climbActive;
        Vector3 climbOrigin;

        // Retimed from the Blender tuck and hang studies. Keep grip and root authority on the motor.
        void UpdateTraversal(bool vault, bool climb, float progress, float catchProgress,
            CandyAvatarFrame frame, float scale)
        {
            traversalPitch = traversalRoll = 0;
            if (vault)
            {
                if (!vaultActive) leadSide = contactsReady ? (swingSide == 0 ? -1 : 1) : -leadSide;
                vaultPhase = progress;
                float gather = Mathf.SmoothStep(0, 1, progress / .43f);
                float open = Mathf.SmoothStep(1, 0, (progress - .61f) / .32f);
                traversalPitch = 29 * gather * open;
                traversalRoll = 12 * leadSide * gather * open;
            }
            else if (climb)
            {
                if (!climbActive) climbOrigin = frame.feet;
                climbBlend = Mathf.SmoothStep(0, 1, catchProgress);
                var travel = Quaternion.Inverse(transform.rotation) * ((frame.feet - climbOrigin) / scale);
                climbCycle = Mathf.Sin((travel.y + travel.x) * 7);
                traversalPitch = -6 * climbBlend;
                traversalRoll = 7 * climbCycle * climbBlend;
            }
            vaultActive = vault;
            climbActive = climb;
        }

        Vector3 TraversalFoot(float sign)
        {
            if (vaultActive)
            {
                float t = vaultPhase - (sign == leadSide ? 0 : .065f);
                float tuck = Mathf.SmoothStep(0, 1, (t - .23f) / .26f) *
                    Mathf.SmoothStep(1, 0, (t - .66f) / .22f);
                float sweep = Mathf.SmoothStep(-.17f, .2f, (t - .40f) / .3f);
                return new Vector3(sign * .13f + leadSide * .095f * tuck,
                    AnkleHeight + .31f * tuck, .025f + sweep * tuck);
            }
            return new Vector3(sign * (.13f + .045f * climbBlend),
                AnkleHeight + (.24f + sign * (.035f + .09f * climbCycle)) * climbBlend, .095f * climbBlend);
        }

        Vector3 AirFoot(float sign)
        {
            float tuck = Mathf.SmoothStep(0, 1, airTime / .15f);
            float fall = Mathf.InverseLerp(1, 6, -airSpeed);
            return new Vector3(sign * (.12f + .035f * fall),
                .085f + tuck * (.135f + sign * .032f - fall * .09f),
                .025f + tuck * (sign * .1f - .065f));
        }
    }
}
